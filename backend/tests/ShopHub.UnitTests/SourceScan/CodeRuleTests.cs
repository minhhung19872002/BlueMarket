using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ShopHub.Application.SystemConfig;
using ShopHub.Infrastructure.Outbox;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.UnitTests.SourceScan;

// Source-scanning rules from spec section 8 — each one blocks a whole class of bugs
public class OrderStatusWriteTests
{
    [Fact]
    public void Order_status_is_only_assigned_inside_OrderStateMachine()
    {
        var pattern = new Regex(@"\b\w*[Oo]rder\w*\.Status\s*=[^=]");
        var offenders = RepoFiles.AllSourceFiles()
            .Where(f => !f.EndsWith("OrderStateMachine.cs", StringComparison.Ordinal))
            .Where(f => pattern.IsMatch(RepoFiles.WithoutComments(File.ReadAllText(f))))
            .Select(RepoFiles.Relative)
            .ToList();

        offenders.Should().BeEmpty("trạng thái đơn chỉ được đổi qua OrderStateMachine");
    }

    /// <summary>
    /// The name-based scan above misses a variable not called "order" (L083); the compiler-level rule: Order.Status has
    /// a private setter, and the one internal door to it (TransitionTo) is used only by OrderStateMachine.
    /// </summary>
    [Fact]
    public void Order_status_has_no_public_or_internal_setter_and_only_the_state_machine_moves_it()
    {
        var status = typeof(ShopHub.Domain.Sales.Order).GetProperty(nameof(ShopHub.Domain.Sales.Order.Status))!;
        status.SetMethod.Should().NotBeNull();
        status.SetMethod!.IsPrivate.Should().BeTrue("không setter public / internal");
        var callers = RepoFiles.AllSourceFiles()
            .Where(f => !f.EndsWith("OrderStateMachine.cs", StringComparison.Ordinal) && !f.EndsWith($"{Path.DirectorySeparatorChar}Order.cs", StringComparison.Ordinal))
            .Where(f => RepoFiles.WithoutComments(File.ReadAllText(f)).Contains(".TransitionTo(", StringComparison.Ordinal))
            .Select(RepoFiles.Relative).ToList();
        callers.Should().BeEmpty("chỉ OrderStateMachine gọi TransitionTo");
    }
}

public class MoneyTypeTests
{
    // C5 / L083: every price is computed in PricingEngine; arithmetic on a unit price or a shipping fee anywhere else
    // must be one of these, with its reason (an order's settlement, a parcel's declared value…)
    private static readonly Dictionary<string, string> PriceArithmeticAllowed = new()
    {
        ["PricingEngine.cs"] = "the price itself",
        ["SettlementCalculator.cs"] = "what a completed order is worth to the shop, from the prices PricingEngine fixed",
        ["LoyaltyFeatures.cs"] = "member spending: what was paid for goods (grand total less the shipping paid)",
        ["Deals.cs"] = "free-gift threshold on the already-priced lines (feeds PricingEngine)",
        ["ReturnFeatures.cs"] = "declared value of a return parcel for the carrier",
        ["SellerOrderFeatures.cs"] = "COD amount split between the parcels of one order",
        ["StockDocument.cs"] = "shop book documents (UC23–UC25): line and document totals from the prices the shop typed in",
        ["StockDocumentFeatures.cs"] = "net unit cost of an approved receipt (weighted average cost)",
        ["OnlineBookCopies.cs"] = "discount of a market order line copied into the shop's books",
    };

    private static readonly Regex PriceArithmetic = new(@"\b(UnitPrice|ShippingFee)\s*[-+*]\s*[\w(]|[\w)]\s*[-+*]\s*\(?\s*[\w.]*\b(UnitPrice|ShippingFee)\b");

    [Fact]
    public void Unit_prices_and_shipping_fees_are_only_computed_in_the_allowed_places()
    {
        var offenders = RepoFiles.SourceFiles("ShopHub.Domain", "ShopHub.Application")
            .Where(f => !PriceArithmeticAllowed.ContainsKey(Path.GetFileName(f)))
            .SelectMany(f => RepoFiles.WithoutComments(File.ReadAllText(f)).Split('\n').Select((line, i) => (f, line, i)))
            .Where(x => PriceArithmetic.IsMatch(x.line))
            .Select(x => $"{RepoFiles.Relative(x.f)}:{x.i + 1}: {x.line.Trim()}")
            .ToList();

        offenders.Should().BeEmpty("mọi tính giá đi qua PricingEngine (mục 8: MoneyTypeTests)");
    }

    // decimal/double/float with a money-like name is forbidden in Domain/Application (use Money / long VND)
    private static readonly Regex MoneyFloat = new(
        @"\b(decimal|double|float)\??\s+\w*(Price|Amount|Total|Fee|Discount|Balance|Cost|Money|Subtotal|Refund|Payout)\w*\b",
        RegexOptions.IgnoreCase);

    // The one exception: the per-unit cost of goods (giá vốn bình quân) keeps 4 decimals — 3 units for 100.000 đ cost 33.333,3333 đ
    // each, rounding them lost đồng of stock value (Phase 17 item 14, L263). Amounts paid, charged or refunded stay whole đồng.
    private static readonly Regex UnitCostDecimal = new(@"\bdecimal\??\s+(AverageCost|UnitCost|unitCost)\b|\bSetUnitCost\(\s*decimal\s+cost\s*\)");

    [Fact]
    public void No_floating_point_money_in_domain_or_application()
    {
        var offenders = RepoFiles.SourceFiles("ShopHub.Domain", "ShopHub.Application")
            .SelectMany(f => RepoFiles.WithoutComments(File.ReadAllText(f)).Split('\n')
                .Select((line, i) => (f, line, i))
                .Where(x => MoneyFloat.IsMatch(x.line) && !UnitCostDecimal.IsMatch(x.line))
                .Select(x => $"{RepoFiles.Relative(x.f)}:{x.i + 1}: {x.line.Trim()}"))
            .ToList();

        offenders.Should().BeEmpty("tiền lưu số nguyên VND (Money/long), không decimal/double");
    }
}

public class StablePagingOrderTests
{
    // The ordering chain right before ToPagedResultAsync must end with a unique key (…ThenBy(x => x.Id))
    private static readonly Regex PagedCall = new(@"\.ToPagedResultAsync\s*\(", RegexOptions.Multiline);
    private static readonly Regex LastOrdering = new(
        @"\.(OrderBy|OrderByDescending|ThenBy|ThenByDescending)\s*\(\s*(\w+)\s*=>\s*\2\.(\w+)\s*\)\s*$",
        RegexOptions.Singleline);

    [Fact]
    public void Every_paged_query_ends_its_ordering_with_a_unique_key()
    {
        var problems = new List<string>();
        var files = RepoFiles.AllSourceFiles().Where(f => !f.EndsWith("Paging.cs", StringComparison.Ordinal));
        foreach (var file in files)
        {
            var src = RepoFiles.WithoutComments(File.ReadAllText(file));
            foreach (Match call in PagedCall.Matches(src))
            {
                var before = src[..call.Index].TrimEnd();
                var ordering = LastOrdering.Match(before);
                if (!ordering.Success || ordering.Groups[3].Value != "Id")
                    problems.Add($"{RepoFiles.Relative(file)}: chuỗi sắp xếp trước ToPagedResultAsync không kết thúc bằng khoá duy nhất (Id)");
            }
        }

        problems.Should().BeEmpty();
    }

    // L291: pages cut by hand (.Skip(page…).Take(…) on a database query) follow the same rule. The admin ledger was sorted by
    // (posted at, transaction, debit/credit); a transaction has several credits, so a row sat on two pages and another on none.
    private static readonly Regex HandPagedCall = new(@"\.Skip\(\s*\(\s*(Math\.Max\()?\s*(request\.|q\.)?[Pp]age\b[^;]*?Async\s*\(", RegexOptions.Singleline);
    private static readonly Regex AnyOrdering = new(
        @"\.(OrderBy|OrderByDescending|ThenBy|ThenByDescending)\s*\(\s*(\w+)\s*=>\s*\2\.(\w+)\s*\)|\borderby\s+([^\n]+?)\s*(\n|select\b)",
        RegexOptions.Singleline);

    /// <summary>Hand-paged queries whose ordering is built elsewhere (why the key is unique).</summary>
    private static readonly Dictionary<string, string> HandPagedElsewhere = new()
    {
        ["BreakGlassFeatures.cs"] = "BreakGlassRows.Query orders by RequestedAt, then Id",
    };

    [Fact]
    public void Every_hand_paged_database_query_ends_its_ordering_with_a_unique_key()
    {
        var problems = new List<string>();
        foreach (var file in RepoFiles.AllSourceFiles().Where(f => !HandPagedElsewhere.ContainsKey(Path.GetFileName(f)) && !f.EndsWith("Paging.cs", StringComparison.Ordinal)))
        {
            var src = RepoFiles.WithoutComments(File.ReadAllText(file));
            foreach (Match call in HandPagedCall.Matches(src))
            {
                var before = src[Math.Max(0, call.Index - 1500)..call.Index];
                var last = AnyOrdering.Matches(before).LastOrDefault();
                var key = last is null ? "" : last.Groups[3].Success && last.Groups[3].Value.Length > 0 ? last.Groups[3].Value
                    : last.Groups[4].Value.Split(',').Last().Trim().Split(' ')[0].Split('.').Last();
                if (key != "Id")
                    problems.Add($"{RepoFiles.Relative(file)}: trang cắt tay (.Skip) sắp xếp không kết thúc bằng khoá duy nhất (Id) — khoá cuối: '{key}'");
            }
        }

        problems.Should().BeEmpty(string.Join("\n", problems));
    }
}

public class SystemParameterReadersTests
{
    [Fact]
    public void Every_seeded_parameter_key_is_read_somewhere_in_code()
    {
        var keyFields = typeof(ParameterKeys).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral).Select(f => f.Name).ToList();
        var seeded = ParameterCatalog.All.Select(d => d.Key).ToHashSet();

        // Code outside the key/catalog definition file
        var code = string.Join("\n", RepoFiles.AllSourceFiles()
            .Where(f => !f.EndsWith("ParameterKeys.cs", StringComparison.Ordinal))
            .Select(f => RepoFiles.WithoutComments(File.ReadAllText(f))));

        var dead = keyFields
            .Where(name => seeded.Contains((string)typeof(ParameterKeys).GetField(name)!.GetValue(null)!))
            .Where(name => !code.Contains($"ParameterKeys.{name}", StringComparison.Ordinal))
            .ToList();

        dead.Should().BeEmpty("tham số được gieo mà không ai đọc là công tắc chết");
    }

    [Fact]
    public void Catalog_covers_every_key_exactly_once()
    {
        var keys = typeof(ParameterKeys).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral).Select(f => (string)f.GetValue(null)!).ToList();

        ParameterCatalog.All.Select(d => d.Key).Should().BeEquivalentTo(keys).And.OnlyHaveUniqueItems();
    }
}

public class OutboxHandlerRegistrationTests
{
    [Fact]
    public void Every_outbox_type_has_a_handler()
    {
        var types = typeof(OutboxTypes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral).Select(f => (string)f.GetValue(null)!).ToList();

        var handled = typeof(IOutboxHandler).Assembly.GetTypes()
            .Where(t => typeof(IOutboxHandler).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .Select(t => (string)t.GetProperty(nameof(IOutboxHandler.Type))!.GetValue(
                System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(t))!)
            .ToList();

        types.Should().BeSubsetOf(handled, "tin outbox không có bộ xử lý sẽ nằm chờ mãi");
    }
}

public class MigrationRegistrationTests
{
    [Fact]
    public void Every_migration_carries_the_Migration_attribute_and_DbContext()
    {
        var migrations = typeof(ShopHubDbContext).Assembly.GetTypes()
            .Where(t => typeof(Migration).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();

        migrations.Should().NotBeEmpty();
        foreach (var m in migrations)
        {
            m.GetCustomAttribute<MigrationAttribute>().Should().NotBeNull($"{m.Name} thiếu [Migration] — EF sẽ bỏ qua trong im lặng");
            m.GetCustomAttribute<DbContextAttribute>()?.ContextType.Should().Be(typeof(ShopHubDbContext));
        }
    }
}

public class NginxConfigParityTests
{
    private const string Include = "include /etc/nginx/snippets/security-headers.inc;";

    private static readonly string[] Headers =
        ["X-Content-Type-Options", "Strict-Transport-Security", "X-Frame-Options", "Content-Security-Policy", "Referrer-Policy"];

    private static readonly string[] Required =
    [
        Include,
        "limit_req_status 429",
        "resolver ",
        "default_type application/json",
        "error_page 429",
    ];

    // Server-block configs; deploy/nginx/nginx.conf is the gateway's main config (events / http) and has its own test
    public static IEnumerable<object[]> Configs() =>
        Directory.EnumerateFiles(Path.Combine(RepoFiles.RepoRoot, "deploy", "nginx"), "*.conf", SearchOption.AllDirectories)
            .Where(f => Path.GetFileName(f) != "nginx.conf")
            .Select(f => new object[] { RepoFiles.Relative(f) });

    /// <summary>
    /// The gateway's main config: enough connections for the peak load model (the image default of 1024 per worker made
    /// the gateway itself answer 500 at ~500 req/s), and no http-level log format that could write the query string.
    /// </summary>
    [Fact]
    public void The_gateway_main_config_has_room_for_peak_load_and_no_query_string_log()
    {
        var lines = File.ReadAllLines(Path.Combine(RepoFiles.RepoRoot, "deploy", "nginx", "nginx.conf"));
        var text = string.Join(Environment.NewLine, lines.Select(l => l.Split('#')[0]));
        var connections = Regex.Match(text, @"worker_connections\s+(\d+);");
        connections.Success.Should().BeTrue();
        int.Parse(connections.Groups[1].Value).Should().BeGreaterThanOrEqualTo(8192);
        text.Should().Contain("include /etc/nginx/conf.d/*.conf;");
        text.Should().NotContain("log_format").And.NotContain("$request");
    }

    [Theory]
    [MemberData(nameof(Configs))]
    public void Every_nginx_config_carries_the_shared_security_baseline(string relativePath)
    {
        var text = File.ReadAllText(Path.Combine(RepoFiles.RepoRoot, relativePath));

        Required.Where(r => !text.Contains(r, StringComparison.Ordinal)).Should().BeEmpty($"{relativePath} thiếu cấu hình chung");
    }

    /// <summary>
    /// L129 (6.1): access logs never carry the query string — SignalR sends the JWT as <c>?access_token=</c> and the
    /// private files are <c>/s3/…?X-Amz-Signature=</c>. Nor the referer's (HSMT 3.1, the logs go to Loki for TLĐ): a page
    /// opened with <c>?ticket=</c> / <c>?token=</c> sends that URL as the referer of its assets, so the format logs
    /// <c>$sh_referer_noquery</c> instead of <c>$http_referer</c>. Every server block logs with <c>sh_noquery</c> (a server-level
    /// access_log replaces the image's default http-level one), and that format has no request line / args.
    /// </summary>
    [Theory]
    [MemberData(nameof(Configs))]
    public void Access_logs_never_write_the_query_string(string relativePath)
    {
        var text = string.Join('\n', File.ReadAllText(Path.Combine(RepoFiles.RepoRoot, relativePath)).Replace("\r\n", "\n").Split('\n')
            .Select(l => l.Split('#')[0]));
        // The whole directive, up to its ';' — a format written over several lines is checked on every line
        var start = text.IndexOf("log_format sh_noquery ", StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, $"{relativePath} khai log_format sh_noquery");
        var format = text[start..(text.IndexOf(';', start) + 1)];
        new[] { "$request ", "$request\"", "$request_uri", "$args", "$query_string", "$arg_", "$http_referer" }.Where(v => format!.Contains(v, StringComparison.Ordinal))
            .Should().BeEmpty("định dạng log không chứa chuỗi truy vấn");
        Blocks(text).Where(b => b.Header.StartsWith("server", StringComparison.Ordinal))
            .Where(b => !Direct(b.Body).Contains("access_log /var/log/nginx/access.log sh_noquery;", StringComparison.Ordinal))
            .Select(b => b.Header).Should().BeEmpty($"{relativePath}: mỗi server ghi log bằng sh_noquery");
    }

    [Fact]
    public void The_shared_security_header_file_carries_every_header()
    {
        var text = File.ReadAllText(Path.Combine(RepoFiles.RepoRoot, "deploy", "nginx", "security-headers.inc"));
        Headers.Where(h => !text.Contains($"add_header {h} ", StringComparison.Ordinal)).Should().BeEmpty();
    }

    /// <summary>
    /// nginx does not inherit add_header into a block that has its own (L076): every location (and the server) that
    /// sets any add_header must include the shared file, and no config writes a security header by hand.
    /// </summary>
    [Theory]
    [MemberData(nameof(Configs))]
    public void Every_block_with_its_own_add_header_includes_the_security_headers(string relativePath)
    {
        var text = string.Join('\n', File.ReadAllText(Path.Combine(RepoFiles.RepoRoot, relativePath)).Replace("\r\n", "\n").Split('\n')
            .Select(l => l.Split('#')[0]));
        var offenders = new List<string>();
        foreach (var (header, body) in Blocks(text).Where(b => b.Header.StartsWith("location", StringComparison.Ordinal) || b.Header.StartsWith("server", StringComparison.Ordinal)))
        {
            var own = Direct(body);
            if (own.Contains("add_header", StringComparison.Ordinal) && !own.Contains(Include, StringComparison.Ordinal)) offenders.Add(header);
            if (Headers.Any(h => own.Contains($"add_header {h}", StringComparison.Ordinal))) offenders.Add($"{header}: viết tay tiêu đề bảo mật");
        }
        offenders.Should().BeEmpty($"{relativePath}: khối có add_header riêng phải include security-headers.inc");
    }

    /// <summary>(header, body) of every { } block, nested ones included.</summary>
    private static IEnumerable<(string Header, string Body)> Blocks(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '{') continue;
            var start = text.LastIndexOfAny([';', '}', '{'], Math.Max(0, i - 1)) + 1;
            var header = text[start..i].Trim();
            var depth = 0;
            var j = i;
            for (; j < text.Length; j++)
            {
                if (text[j] == '{') depth++;
                else if (text[j] == '}' && --depth == 0) break;
            }
            yield return (header, text[(i + 1)..j]);
        }
    }

    /// <summary>A block's own directives (nested blocks cut out).</summary>
    private static string Direct(string body)
    {
        var sb = new System.Text.StringBuilder();
        var depth = 0;
        foreach (var c in body)
        {
            if (c == '{') depth++;
            if (depth == 0) sb.Append(c);
            if (c == '}') depth--;
        }
        return sb.ToString();
    }

    /// <summary>The production HTTPS gateway serves the same routes as the dev gateway: everything from the first location on is identical.</summary>
    [Fact]
    public void The_https_gateway_routes_exactly_like_the_dev_gateway()
    {
        static string Routes(string file)
        {
            var text = File.ReadAllText(Path.Combine(RepoFiles.RepoRoot, "deploy", "nginx", file)).Replace("\r\n", "\n");
            var server = text.LastIndexOf("server {", StringComparison.Ordinal);
            return text[text.IndexOf("    proxy_set_header Host $host;", server, StringComparison.Ordinal)..];
        }

        Routes("gateway-https.conf").Should().Be(Routes("gateway.conf"), "sửa gateway.conf thì sửa cả gateway-https.conf");
    }
}

public class ReservedRouteTokenTests
{
    // MVC fills {action}/{controller}/{area}/{handler}/{page} itself: a route parameter with that name never binds (sổ lỗi L016, L029)
    private static readonly Regex Reserved = new(@"\[(Http\w+|Route)\(""[^""]*\{(action|controller|area|handler|page)(:[^}]*)?\}", RegexOptions.IgnoreCase);

    [Fact]
    public void No_route_template_uses_a_reserved_parameter_name()
    {
        var offenders = RepoFiles.SourceFiles("ShopHub.Api")
            .SelectMany(f => RepoFiles.WithoutComments(File.ReadAllText(f)).Split('\n')
                .Select((line, i) => (f, line, i))
                .Where(x => Reserved.IsMatch(x.line))
                .Select(x => $"{RepoFiles.Relative(x.f)}:{x.i + 1}: {x.line.Trim()}"))
            .ToList();

        offenders.Should().BeEmpty("tên tham số route dành riêng của MVC không bao giờ nhận giá trị");
    }
}

public class ValidatorNullTests
{
    // FluentValidation skips Matches / EmailAddress / Length on null: a rule that starts with one of them lets null reach the handler (L055)
    private static readonly Regex StartsWithNullTolerant = new(@"RuleFor\(\w+\s*=>\s*[\w.!]+\)\s*\.(Matches|EmailAddress|Length)\(");

    [Fact]
    public void No_validation_rule_starts_with_a_check_that_lets_null_through()
    {
        var offenders = RepoFiles.AllSourceFiles()
            .Where(f => StartsWithNullTolerant.IsMatch(RepoFiles.WithoutComments(File.ReadAllText(f))))
            .Select(RepoFiles.Relative)
            .ToList();

        offenders.Should().BeEmpty("Matches / EmailAddress / Length bỏ qua null — đặt NotEmpty (hoặc When) trước, kèm Cascade(CascadeMode.Stop)");
    }
}

public class WorkingDayTests
{
    // A2 / L064: every working-day sum reads the configured holidays and weekly days off — never an empty set
    private static readonly Regex EmptyDateSet = new(@"HashSet<(System\.)?(DateOnly|DayOfWeek)>\s*(\(\s*\)|\{\s*\})|Array\.Empty<(System\.)?DateOnly>|ImmutableHashSet<(System\.)?DateOnly>\.Empty");
    private static readonly Regex PureRule = new(@"WorkingCalendar\.Add\s*\(|VietnamTime\.AddWorkingDays\s*\(");

    [Fact]
    public void Working_days_are_only_added_through_the_working_calendar()
    {
        var offenders = RepoFiles.AllSourceFiles()
            .Where(f => !f.EndsWith("WorkingCalendar.cs", StringComparison.Ordinal))
            .Where(f => RepoFiles.WithoutComments(File.ReadAllText(f)) is var code && (EmptyDateSet.IsMatch(code) || PureRule.IsMatch(code)))
            .Select(RepoFiles.Relative)
            .ToList();

        offenders.Should().BeEmpty("ngày làm việc chỉ được cộng qua IWorkingCalendar (đọc LOGISTICS.HOLIDAYS và LOGISTICS.WEEKLY_OFF_DAYS)");
    }
}

public class InventoryWriteTests
{
    // A6 / L068: stock and reserved change only through InventoryWriter (one conditional UPDATE + its movement row, in a transaction)
    private static readonly Regex RawStockWrite = new(
        @"skus\s+SET[^;""]*\b(stock|reserved)\s*=|SetProperty\(\s*\w+\s*=>\s*\w+\.(Stock|Reserved)\b", RegexOptions.IgnoreCase);

    [Fact]
    public void Stock_and_reserved_are_only_changed_through_the_inventory_writer()
    {
        var offenders = RepoFiles.AllSourceFiles()
            .Where(f => !f.EndsWith("InventoryWriter.cs", StringComparison.Ordinal) && !f.Contains("Migrations", StringComparison.Ordinal))
            .Where(f => RawStockWrite.IsMatch(RepoFiles.WithoutComments(File.ReadAllText(f))))
            .Select(RepoFiles.Relative)
            .ToList();

        offenders.Should().BeEmpty("tồn kho chỉ đổi qua InventoryWriter: UPDATE có điều kiện + dòng inventory_movements trong cùng giao dịch");
    }
}

public class GiftRefundRecordTests
{
    // Q60: an order paid with e-gift vouchers was recorded as refunded in full onto the vouchers even when a voucher had been
    // revoked and took nothing back. Only GiftWallet.RefundOrderAsync may give a voucher-paid order money back: it writes what
    // the vouchers took and what stayed with the TLĐ fund as separate refunds and tells the buyer.
    private static readonly Regex DirectGiftRefund = new(
        @"RefundDestination\.(GiftVoucher|GiftFundRetained)\b|\b[gG]iftWallet\.RefundAsync\(");

    [Fact]
    public void A_voucher_paid_order_is_refunded_only_through_the_recording_helper()
    {
        var offenders = RepoFiles.AllSourceFiles()
            .Where(f => !f.EndsWith("GiftCore.cs", StringComparison.Ordinal) && !f.EndsWith("OrderLedger.cs", StringComparison.Ordinal)
                && !f.Contains("Migrations", StringComparison.Ordinal))
            .Where(f => DirectGiftRefund.IsMatch(RepoFiles.WithoutComments(File.ReadAllText(f))))
            .Select(RepoFiles.Relative)
            .ToList();

        offenders.Should().BeEmpty("hoàn tiền đơn trả bằng phiếu quà tặng phải qua GiftWallet.RefundOrderAsync: phiếu đã thu hồi không nhận lại, phần quỹ giữ lại được ghi riêng và báo người mua");
    }
}

public class UnorderedTakeTests
{
    // L300: a capped database read (Take) without an ordering returns any rows — a batch job then read the same 5,000 every run
    // and never reached the rest; a search re-sync kept an arbitrary 10,000. Every statement that reads the database with Take
    // orders it (the integration tests also turn EF's RowLimitingOperationWithoutOrderBy warning into an error).
    private static readonly Regex Take = new(@"\.Take\(");
    private static readonly Regex Reads = new(@"\b(ToListAsync|ToArrayAsync|ToDictionaryAsync|ToHashSetAsync)\(");
    private static readonly Regex DbRoot = new(@"\bdb\.\w+|\bcontext\.\w+");
    private static readonly Regex Ordered = new(@"\bOrderBy|\bThenBy|\borderby\b");
    // Statement whose ordering lives in a helper it calls
    private static readonly Dictionary<string, string> OrderedElsewhere = new() { ["BreakGlassFeatures.cs"] = "BreakGlassRows.Query orders by RequestedAt, Id" };

    [Fact]
    public void Every_capped_database_read_is_ordered()
    {
        var problems = new List<string>();
        foreach (var file in RepoFiles.AllSourceFiles().Where(f => !f.Contains("Migrations", StringComparison.Ordinal)
                     && !OrderedElsewhere.ContainsKey(Path.GetFileName(f))))
        {
            var src = RepoFiles.WithoutComments(File.ReadAllText(file));
            foreach (var statement in src.Split(';'))
                if (Take.IsMatch(statement) && Reads.IsMatch(statement) && DbRoot.IsMatch(statement) && !Ordered.IsMatch(statement))
                    problems.Add($"{RepoFiles.Relative(file)}: {statement.Trim()[..Math.Min(120, statement.Trim().Length)]}");
        }
        problems.Should().BeEmpty("Take trên truy vấn CSDL phải có OrderBy — không thì mỗi lần lấy ra một tập dòng bất kỳ");
    }
}

public class SeedDateTests
{
    // C4 / L082: sample data is dated from the day it is loaded — a date written in a seeder ages and breaks (fees "not yet valid", orders in the future)
    private static readonly Regex FixedDate = new(@"new\s+(System\.)?(DateTime|DateOnly|DateTimeOffset)\s*\(\s*20\d{2}|""20\d{2}-\d{2}-\d{2}|DateTime(Offset)?\.Parse\(\s*""20\d{2}");

    [Fact]
    public void Seeders_never_write_a_fixed_calendar_date()
    {
        var offenders = RepoFiles.SourceFiles("ShopHub.Infrastructure")
            .Where(f => f.Contains($"{Path.DirectorySeparatorChar}Seed{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => RepoFiles.WithoutComments(File.ReadAllText(f)).Split('\n').Select((line, i) => (f, line, i)))
            .Where(x => FixedDate.IsMatch(x.line))
            .Select(x => $"{RepoFiles.Relative(x.f)}:{x.i + 1}: {x.line.Trim()}")
            .ToList();

        offenders.Should().BeEmpty("mọi mốc thời gian của dữ liệu gieo tính từ ngày nạp (đặc tả mục 7)");
    }
}

/// <summary>
/// L093: with <c>LangVersion=latest</c> a newer SDK (the CI runner ships .NET 10) compiles C# 14, whose first-class spans
/// bind <c>array.Contains(x)</c> inside EF queries to <c>MemoryExtensions.Contains(ReadOnlySpan)</c> — EF Core 8 cannot
/// evaluate that and every such query answers 500. The language is pinned to what the .NET 8 SDK of the API image speaks.
/// </summary>
public class LanguageVersionTests
{
    [Fact]
    public void The_csharp_language_version_is_pinned_to_the_one_the_net8_sdk_compiles()
    {
        var props = File.ReadAllText(Path.Combine(RepoFiles.BackendRoot, "Directory.Build.props"));
        Regex.Match(props, @"<LangVersion>([^<]+)</LangVersion>").Groups[1].Value.Should().Be("12",
            "C# 14 (SDK .NET 10) đổi cách gọi Contains trong truy vấn EF Core 8 — phải ghim phiên bản ngôn ngữ");
    }
}

/// <summary>
/// F7 (VI.8): what a notification says is an editable message template — no fixed Vietnamese title / body handed to a
/// <c>new Notification(...)</c> (the one row type every channel is delivered from), a promotion notice or an admin alert,
/// and no "ShopHub: " glued onto SMS.
/// </summary>
public class NotificationTextTests
{
    private static readonly Regex VietnameseLiteral = new(@"\$?""[^""\n]*[À-ỹĐđ][^""\n]*""");

    [Fact]
    public void Notifications_take_their_title_and_body_from_message_templates()
    {
        var offenders = RepoFiles.AllSourceFiles()
            .SelectMany(f => Regex.Matches(RepoFiles.WithoutComments(File.ReadAllText(f)),
                    @"(?:new Notification|new PromoNotice|\.RaiseAsync)\((?<args>[^;]*?)\);", RegexOptions.Singleline)
                .Where(m => VietnameseLiteral.IsMatch(m.Groups["args"].Value))
                .Select(m => $"{RepoFiles.Relative(f)}: {m.Value[..Math.Min(90, m.Value.Length)]}"))
            .ToList();
        offenders.Should().BeEmpty("nội dung thông báo lấy từ bảng mẫu (Nội dung & mẫu tin), không viết cứng trong mã");
    }

    [Fact]
    public void Sms_never_hard_codes_the_platform_name()
    {
        var offenders = RepoFiles.AllSourceFiles().Where(f => RepoFiles.WithoutComments(File.ReadAllText(f)).Contains("\"ShopHub: ", StringComparison.Ordinal))
            .Select(RepoFiles.Relative).ToList();
        offenders.Should().BeEmpty("tin SMS dùng tên sàn từ tham số SITE.PLATFORM_NAME");
    }
}

public class ProxyBeneficiaryTests
{
    // L250: a UC53 order (bought for a member by a union officer) counts for the member in every per-person limit. At checkout
    // the limits take `beneficiary` (ProxyFor ?? buyer), a release takes `ProxyForUserId ?? BuyerId`; the cart alone is the
    // payer's own (CartFeatures). Passing the payer (`userId`, `order.BuyerId`) to one of them brings the bug back.
    private static readonly Regex PayerAsPerson = new(
        @"purchaseLimits\.ForAsync\(\s*userId\b|TakeInRedisAsync\([^;()]*,\s*userId\s*,|discountQuota\.TakeAsync\([^;()]*,\s*userId\s*,"
        + @"|purchase-limit:\{userId\}|\.ReleaseAsync\(\s*order\.BuyerId\b|\bo\.BuyerId\s*==\s*uid\b"
        // L259: a once-per-person voucher too, at the quote and when its use is taken
        + @"|voucherLedger\.ConsumeAsync\(\s*\w+\s*,\s*userId\b|\bvouchers\.ProblemAsync\(\s*\w+\s*,\s*userId\b");

    [Fact]
    public void Per_person_limits_count_for_the_member_a_proxy_order_was_placed_for()
    {
        var offenders = RepoFiles.AllSourceFiles()
            .Where(f => !f.EndsWith("CartFeatures.cs", StringComparison.Ordinal))
            .Where(f => PayerAsPerson.IsMatch(RepoFiles.WithoutComments(File.ReadAllText(f))))
            .Select(RepoFiles.Relative)
            .ToList();

        offenders.Should().BeEmpty("hạn mức theo người của đơn mua hộ (UC53) tính cho đoàn viên được mua hộ, không cho cán bộ đặt đơn");
    }
}

public class TestWaitingTests
{
    // L254: a fixed wait in a test is either too short on a busy runner (flaky) or longer than it needs (slow). Integration
    // tests poll a condition through Infrastructure/Eventually.cs; Playwright specs wait for a locator, a response or expect.poll.
    // A Task.Delay as the timeout of a Task.WhenAny is not a wait for time to pass and is allowed.
    private static readonly System.Text.RegularExpressions.Regex FixedDelay = new(@"await\s+Task\.Delay\(|Thread\.Sleep\(");
    private static readonly System.Text.RegularExpressions.Regex WaitForTimeout = new(@"\.waitForTimeout\(");

    [Fact]
    public void Integration_tests_wait_for_a_condition_not_for_a_fixed_time()
    {
        var root = Path.Combine(RepoFiles.BackendRoot, "tests", "ShopHub.IntegrationTests");
        var offenders = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => !f.EndsWith("Eventually.cs", StringComparison.Ordinal))
            .Where(f => FixedDelay.IsMatch(RepoFiles.WithoutComments(File.ReadAllText(f))))
            .Select(RepoFiles.Relative)
            .ToList();

        offenders.Should().BeEmpty("phép thử tích hợp chờ một điều kiện qua Eventually, không chờ một khoảng thời gian cố định");
    }

    [Fact]
    public void E2e_specs_wait_for_the_page_not_for_a_fixed_time()
    {
        var offenders = Directory.EnumerateFiles(Path.Combine(RepoFiles.RepoRoot, "e2e"), "*.spec.cjs", SearchOption.TopDirectoryOnly)
            .Where(f => WaitForTimeout.IsMatch(RepoFiles.WithoutComments(File.ReadAllText(f))))
            .Select(RepoFiles.Relative)
            .ToList();

        offenders.Should().BeEmpty("phép thử e2e chờ phần tử / phản hồi / expect.poll, không chờ waitForTimeout");
    }
}

public class SoftDeleteFilterTests
{
    // L255: in EF Core 8, IgnoreQueryFilters() anywhere in a query (a join, a name lookup in the projection) switches the
    // soft-delete filter off for the WHOLE query: deleted cash vouchers and stock documents stayed in their lists, a deleted shop
    // in the admin list, a removed staff member in the shop's staff. In a query that ignores filters, every soft-deletable set
    // read without IgnoreQueryFilters() states `DeletedAt == null` itself — or ignores the filter on purpose, in so many words.
    // A projection written apart from its query (Expression<Func<T, …>> Row) counts its root T too.
    private static readonly Regex SetRef = new(@"db\.(\w+)((?:\s*\.AsNoTracking\(\))?\s*\.IgnoreQueryFilters\(\))?");
    private static readonly Regex Projection = new(@"Expression<Func<(\w+),");
    private static readonly Regex Query = new(@";|\bawait\b|\)\s*\{");

    private static readonly Dictionary<string, Type> Sets = typeof(ShopHub.Application.Abstractions.IApplicationDbContext).GetProperties()
        .Where(p => p.PropertyType.IsGenericType && p.PropertyType.GetGenericTypeDefinition() == typeof(Microsoft.EntityFrameworkCore.DbSet<>))
        .ToDictionary(p => p.Name, p => p.PropertyType.GetGenericArguments()[0]);

    private static bool Soft(Type t) => typeof(ShopHub.Domain.Common.ISoftDeletable).IsAssignableFrom(t);

    [Fact]
    public void A_query_that_ignores_filters_states_the_soft_delete_of_every_other_set()
    {
        var types = Sets.Values.Distinct().ToDictionary(t => t.Name, t => t, StringComparer.Ordinal);
        var offenders = new List<string>();
        foreach (var file in RepoFiles.AllSourceFiles().Where(f => !f.Contains("Migrations", StringComparison.Ordinal)))
        {
            var code = RepoFiles.WithoutComments(File.ReadAllText(file));
            foreach (var query in Query.Split(code))
            {
                var refs = SetRef.Matches(query).Where(m => Sets.ContainsKey(m.Groups[1].Value)).ToList();
                if (!refs.Any(m => m.Groups[2].Success)) continue;
                var unfiltered = refs.Count(m => !m.Groups[2].Success && Soft(Sets[m.Groups[1].Value]));
                // A projection's root is filtered by the queries that use it: one of them in this file states it
                if (Projection.Match(query) is { Success: true } p && types.TryGetValue(p.Groups[1].Value, out var root) && Soft(root)
                    && !Sets.Where(x => x.Value == root).Any(x => Regex.IsMatch(code, $@"db\.{x.Key}\b[^;]*DeletedAt\s*==\s*null")))
                    unfiltered++;
                if (unfiltered > Regex.Matches(query, @"DeletedAt\s*==\s*null").Count)
                    offenders.Add($"{RepoFiles.Relative(file)}: {string.Join(' ', query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Truncate(160)}");
            }
        }

        offenders.Should().BeEmpty("IgnoreQueryFilters() tắt bộ lọc xoá mềm của CẢ câu truy vấn: các bảng còn lại phải tự ghi DeletedAt == null");
    }
}

internal static class TextExtensions
{
    public static string Truncate(this string s, int max) => s.Length <= max ? s : s[..max];
}

public class DiacriticFreeSearchTests
{
    // L260 (Phase 17 item 7): spec 4 — every search box finds text without diacritics ("ao thun" finds "Áo thun"). A name or a title
    // searched with ToLower().Contains(...) alone is accent-sensitive in PostgreSQL; wrap both sides in DbText.Unaccent.
    private static readonly System.Text.RegularExpressions.Regex AccentSensitive =
        new(@"(?<![\w.])(?<!Unaccent\()\w+\.\w*(?:Name|Title)\.ToLower\(\)\.Contains\(");

    [Fact]
    public void Names_and_titles_are_searched_without_diacritics()
    {
        var offenders = RepoFiles.SourceFiles("ShopHub.Application", "ShopHub.Infrastructure")
            .SelectMany(f => AccentSensitive.Matches(RepoFiles.WithoutComments(File.ReadAllText(f))).Select(m => $"{RepoFiles.Relative(f)}: {m.Value}"))
            .ToList();

        offenders.Should().BeEmpty("tìm kiếm không dấu (SPEC mục 4): bọc cả hai vế bằng DbText.Unaccent");
    }
}

public class OnlyOneRuleTests
{
    // L304 (deep test, round D): "one tax code, one shop" was an AnyAsync check before the insert with nothing holding it — six
    // registrations sent at once made six shops. A handler that checks an "only one" rule (conflict code *_TAKEN, *_EXISTS,
    // *_RUNNING, ALREADY_*) with AnyAsync either holds an advisory lock for it or names the unique index that backs it here.
    private static readonly Regex Handler = new(@"(?=public async Task<[^\n]*> Handle\()");
    private static readonly Regex Check = new(@"AnyAsync\(");
    private static readonly Regex OnlyOne = new(@"ConflictException\([^;]*""(\w*_TAKEN|\w*_EXISTS|\w*_RUNNING|ALREADY_\w*)""");
    private static readonly Regex Locked = new(@"\bLockAsync\(|InLockedTransactionAsync\(|LockIdentityAsync\(|locks\.LockAsync\(");
    private static readonly Dictionary<string, string> IndexBacked = new()
    {
        ["AccountFeatures.cs"] = "iam.users (email), (phone) unique — the check only stops an OTP being sent for a taken contact",
        ["AuthCommands.cs"] = "iam.users (phone), (email), (username) unique",
        ["DivisionAdminFeatures.cs"] = "pk_admin_divisions (code)",
        ["IamAdminFeatures.cs"] = "iam.roles (code) unique",
        ["PlatformAdminFeatures.cs"] = "catalog.brands (slug), catalog.product_reports (product_id, reporter_id) open — unique",
        ["SecurityAdminFeatures.cs"] = "iam.admin_ip_rules (cidr) unique",
        ["SystemMasterDataFeatures.cs"] = "catalog.system_master_items (kind, name) unique",
        ["CrmCatalogFeatures.cs"] = "crm.customer_statuses / customer_tiers (code) unique",
        ["MemberAdminFeatures.cs"] = "iam.union_organizations (code) unique",
        ["MemberFeatures.cs"] = "iam.member_profiles (member_code) unique",
        ["ReviewFeatures.cs"] = "engage.reviews (order_item_id) unique",
        ["PartnerFeatures.cs"] = "shop.partners (shop_id, code) unique",
        ["StaffFeatures.cs"] = "shop.shop_staff (shop_id, user_id); operator staff: iam.users (phone), (email), (username) — unique",
        ["CrmCustomerFeatures.cs"] = "iam.users (phone), (email) unique",
        ["MasterDataFeatures.cs"] = "catalog.shop_master_items (shop_id, kind, name), (shop_id, kind, code) unique",
        ["LegalDocumentFeatures.cs"] = "only files a request; the approval re-checks the tax code under the tax-code lock",
        ["EngageFeatures.cs"] = "shop.shop_followers (shop_id, user_id) unique",
        ["ContentFeatures.cs"] = "sys.cms_pages (slug) unique",
        ["PostFeatures.cs"] = "content.posts (slug) unique",
        ["SellerOrderFeatures.cs"] = "sales.order_cancel_requests (order_id) pending — unique",
        ["BuyerOrderActions.cs"] = "sales.order_cancel_requests (order_id) pending — unique",
    };

    [Fact]
    public void Every_only_one_rule_checked_in_code_is_locked_or_backed_by_a_unique_index()
    {
        var problems = new List<string>();
        foreach (var file in RepoFiles.SourceFiles("ShopHub.Application").Where(f => !IndexBacked.ContainsKey(Path.GetFileName(f))))
        {
            var src = RepoFiles.WithoutComments(File.ReadAllText(file));
            foreach (var handler in Handler.Split(src).Skip(1))
                if (Check.IsMatch(handler) && OnlyOne.Match(handler) is { Success: true } m && !Locked.IsMatch(handler))
                    problems.Add($"{RepoFiles.Relative(file)}: {m.Groups[1].Value}");
        }
        problems.Should().BeEmpty("luật \"chỉ một\" kiểm bằng AnyAsync phải chạy dưới khoá (LockAsync) hoặc có chỉ mục duy nhất — không thì hai yêu cầu cùng lúc đều qua");
    }
}

public class JobQueueTests
{
    // Deep test round I: image-index calls (slow when the image service hangs) shared the default queue with payment expiry and
    // the outbox. They run on their own queue — and a queue named by [Queue] that no server listens on would never run.
    [Fact]
    public void Slow_image_jobs_have_their_own_queue_and_every_named_queue_has_a_server()
    {
        var jobs = typeof(ShopHub.Infrastructure.ImageSearch.ImageIndexJob);
        jobs.GetMethods().Where(m => m.DeclaringType == jobs)
            .Should().OnlyContain(m => m.GetCustomAttribute<Hangfire.QueueAttribute>()!.Queue == ShopHub.Infrastructure.ImageSearch.ImageIndexJob.QueueName);
        var named = typeof(ShopHub.Infrastructure.ImageSearch.ImageIndexJob).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Select(m => m.GetCustomAttribute<Hangfire.QueueAttribute>()?.Queue).OfType<string>().Distinct().ToList();
        var di = File.ReadAllText(RepoFiles.AllSourceFiles().Single(f => f.EndsWith(Path.Combine("ShopHub.Infrastructure", "DependencyInjection.cs"))));
        foreach (var queue in named)
            di.Should().Contain(queue == ShopHub.Infrastructure.ImageSearch.ImageIndexJob.QueueName ? "o.Queues = [ImageSearch.ImageIndexJob.QueueName]" : $"\"{queue}\"",
                $"hàng đợi \"{queue}\" phải có máy chủ Hangfire lắng nghe");
    }
}
