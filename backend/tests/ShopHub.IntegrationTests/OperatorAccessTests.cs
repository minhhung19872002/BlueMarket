using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Api.Security;
using ShopHub.Application.Features.Admin;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// HSMT Chương V 3.1 — the operator runs the platform without reaching TLĐ's data, and TLĐ watches through the logs:
/// TECH_OPS is refused on every business / personal-data route (discovered from routing), reads of personal data are
/// journaled, break-glass access is approved by TLĐ and ends by itself, log searches are bounded and journaled.
/// </summary>
[Collection(ApiCollection.Name)]
public class OperatorAccessTests(ApiFactory factory)
{
    private sealed record Route(string Method, string Template, IReadOnlyList<object> Metadata);

    private IReadOnlyList<Route> Routes() =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText is { } t && t.StartsWith("api/", StringComparison.Ordinal))
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(m => new Route(m, e.RoutePattern.RawText!, e.Metadata.ToList())))
            .OrderBy(r => r.Template, StringComparer.Ordinal).ThenBy(r => r.Method, StringComparer.Ordinal).ToList();

    private static readonly Regex Parameter = new(@"\{(\*?\*?)([A-Za-z]+)(:[^}]*)?\}");

    private static string Fill(string template, IReadOnlyDictionary<string, string> values) =>
        Parameter.Replace(template, m => values.TryGetValue(m.Groups[2].Value, out var v) ? v
            : m.Groups[3].Value.Contains("guid", StringComparison.Ordinal) ? Guid.NewGuid().ToString() : "x");

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, Route r, string url)
    {
        HttpRequestMessage Build(bool form)
        {
            var msg = new HttpRequestMessage(new HttpMethod(r.Method), "/" + url);
            if (r.Method is "POST" or "PUT" or "PATCH")
                msg.Content = form
                    ? new MultipartFormDataContent { { new ByteArrayContent("a,b"u8.ToArray()), "file", "tep.csv" } }
                    : new StringContent("{}", Encoding.UTF8, "application/json");
            return msg;
        }
        var res = await client.SendAsync(Build(false));
        return res.StatusCode == HttpStatusCode.UnsupportedMediaType ? await client.SendAsync(Build(true)) : res;
    }

    /// <summary>A user holding one seeded system role (as an admin would assign it), signed in after the assignment.</summary>
    private async Task<TestUser> WithRoleAsync(string roleCode, string? email = null)
    {
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            var role = await db.Roles.SingleAsync(r => r.Code == roleCode);
            db.UserRoles.Add(new UserRole(user.Id, role.Id));
            if (email is not null) (await db.Users.SingleAsync(u => u.Id == user.Id)).SetEmail(email, DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        });
        var login = await factory.LoginAsync(user.Phone, ApiFactory.DefaultPassword);
        return user with { AccessToken = login.AccessToken, RefreshToken = login.RefreshToken, Client = factory.Authorized(login.AccessToken) };
    }

    private Task<List<AuditLog>> AuditOfAsync(Guid userId, string action) =>
        factory.WithDbAsync(db => db.AuditLogs.AsNoTracking().Where(a => a.UserId == userId && a.Action == action).OrderBy(a => a.OccurredAt).ToListAsync());

    // ---------- 1. TECH_OPS is refused everywhere there is TLĐ data ----------

    [Fact]
    public async Task Tech_ops_is_refused_on_every_business_and_personal_data_route()
    {
        var ops = await WithRoleAsync(RoleCatalog.TechOps);
        var theirs = await factory.CreateStoreAsync("01", products: [new("Ấm Siêu Tốc Vận Hành", "Đèn Bàn", 90_000, 5, "Việt Nam")]);
        var allowed = RoleCatalog.All.Single(r => r.Code == RoleCatalog.TechOps).Permissions.ToHashSet();

        var leaks = new List<string>();
        var refused = 0;
        var operational = new List<string>();
        foreach (var r in Routes())
        {
            if (r.Metadata.OfType<IAllowAnonymous>().Any()) continue;
            var needed = r.Metadata.OfType<RequirePermissionAttribute>().Select(p => p.Permission).ToList();
            if (needed.Count == 0)
            {
                // Signed-in user's own data; a shop's back office is reached only by its staff — anyone else gets "not found"
                if (r.Template.StartsWith(ShopMemberFilter.Prefix, StringComparison.Ordinal))
                {
                    var res = await SendAsync(ops.Client, r, Fill(r.Template, new Dictionary<string, string> { ["shopId"] = theirs.ShopId.ToString() }));
                    if (res.StatusCode != HttpStatusCode.NotFound) leaks.Add($"{r.Method} {r.Template} → {(int)res.StatusCode}");
                    else refused++;
                }
                continue;
            }
            if (needed.All(allowed.Contains))
            {
                operational.Add($"{r.Method} {r.Template}");
                continue;
            }
            var answer = await SendAsync(ops.Client, r, Fill(r.Template, new Dictionary<string, string>()));
            if (answer.StatusCode != HttpStatusCode.Forbidden) leaks.Add($"{r.Method} {r.Template} → {(int)answer.StatusCode}");
            else refused++;
        }

        leaks.Should().BeEmpty("TECH_OPS không được chạm dữ liệu nghiệp vụ / cá nhân: " + string.Join("; ", leaks));
        refused.Should().BeGreaterThan(300, "mọi route quản trị và Kênh Người Bán được dò");
        // What TECH_OPS does reach is the operational surface only — reviewed here so a new route is a conscious choice
        operational.Should().BeEquivalentTo(
        [
            "GET api/admin/job-runs", "POST api/admin/job-runs/{id}", "GET api/admin/backups", "POST api/admin/jobs/ticket",
            "GET api/admin/system-parameters", "GET api/admin/launch-checklist", "GET api/admin/sms/monitor",
            "POST api/admin/search/reindex", "POST api/admin/search/image-reindex",
            "GET api/admin/break-glass/permissions", "GET api/admin/break-glass/mine", "POST api/admin/break-glass",
        ], "các route TECH_OPS vào được chỉ là việc vận hành: " + string.Join("; ", operational));
    }

    // ---------- 2. reading personal data is journaled through [PersonalData] ----------

    [Fact]
    public async Task Opening_or_exporting_personal_data_writes_an_audit_row_with_who_what_ip_and_reason()
    {
        var member = await factory.CreateUserAsync();
        var admin = await factory.CreateUserAsync(Permissions.UserView, Permissions.CrmCustomerView);
        var view = new HttpRequestMessage(HttpMethod.Get, $"/api/admin/users/{member.Id}");
        view.Headers.Add(AccessAuditFilter.ReasonHeader, Uri.EscapeDataString("Hỗ trợ đoàn viên quên mật khẩu"));
        (await admin.Client.SendAsync(view)).StatusCode.Should().Be(HttpStatusCode.OK);

        var viewed = (await AuditOfAsync(admin.Id, AuditActions.ViewPersonalData)).Should().ContainSingle().Subject;
        viewed.Entity.Should().Be("users");
        viewed.EntityId.Should().Be(member.Id.ToString());
        viewed.NewValue.Should().Contain("Hỗ trợ đoàn viên quên mật khẩu");

        // A refused or missing record is not a read
        (await admin.Client.GetAsync($"/api/admin/users/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await AuditOfAsync(admin.Id, AuditActions.ViewPersonalData)).Should().HaveCount(1);

        (await admin.Client.GetAsync("/api/admin/crm/customers/export?phone=0912345678")).StatusCode.Should().Be(HttpStatusCode.OK);
        var exported = (await AuditOfAsync(admin.Id, AuditActions.ExportPersonalData)).Should().ContainSingle().Subject;
        exported.Entity.Should().Be("crm_customers");
        exported.NewValue.Should().NotContain("0912345678", "số điện thoại trong bộ lọc không chép nguyên vào nhật ký");
    }

    // ---------- 3. break-glass: asked, approved by TLĐ, journaled, ends by itself ----------

    [Fact]
    public async Task Break_glass_needs_tld_approval_logs_every_request_and_is_revoked_automatically_at_expiry()
    {
        var member = await factory.CreateUserAsync();
        var ops = await WithRoleAsync(RoleCatalog.TechOps);
        var tldEmail = $"tld{Guid.NewGuid():N}"[..20] + "@congdoan.test";
        var tld = await WithRoleAsync(RoleCatalog.TldAdmin, tldEmail);

        // Without a grant the data stays closed
        (await ops.Client.GetAsync($"/api/admin/users/{member.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Nothing outside the grantable list, never longer than 4 hours
        (await ops.Client.PostAsJsonAsync("/api/admin/break-glass", new { reason = "Sự cố đơn hàng không thanh toán được", permissions = new[] { Permissions.RoleManage }, minutes = 60 }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ops.Client.PostAsJsonAsync("/api/admin/break-glass", new { reason = "Sự cố đơn hàng không thanh toán được", permissions = new[] { Permissions.UserView }, minutes = 241 }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var asked = await ops.Client.PostAsJsonAsync("/api/admin/break-glass",
            new { reason = "Sự cố: đoàn viên không đăng nhập được, cần xem tài khoản", permissions = new[] { Permissions.UserView }, minutes = 60 });
        asked.StatusCode.Should().Be(HttpStatusCode.OK);
        var grantId = (await asked.ReadEnvelopeAsync<Guid>()).Data;

        // TLĐ is told (in-app + e-mail); the requester can neither approve nor use it yet
        (await factory.WithDbAsync(db => db.Notifications.AnyAsync(n => n.UserId == tld.Id && n.RefId == grantId))).Should().BeTrue();
        (await ops.Client.PostAsJsonAsync($"/api/admin/break-glass/{grantId}/approve", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ops.Client.GetAsync($"/api/admin/users/{member.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await tld.Client.PostAsJsonAsync($"/api/admin/break-glass/{grantId}/approve", new { note = "Đồng ý trong 1 giờ" })).StatusCode.Should().Be(HttpStatusCode.OK);

        // The same access token now carries the grant: every request is journaled and TLĐ notified
        (await ops.Client.GetAsync($"/api/admin/users/{member.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ops.Client.GetAsync("/api/admin/orders")).StatusCode.Should().Be(HttpStatusCode.Forbidden, "chỉ đúng quyền được cấp");
        var uses = await AuditOfAsync(ops.Id, AuditActions.BreakGlassAccess);
        uses.Should().HaveCount(2);
        uses.Should().OnlyContain(a => a.EntityId == grantId.ToString());
        (await AuditOfAsync(ops.Id, AuditActions.ViewPersonalData)).Should().ContainSingle().Which.NewValue.Should().Contain(grantId.ToString());
        (await factory.WithDbAsync(db => db.Notifications.CountAsync(n => n.UserId == tld.Id && n.RefId == grantId))).Should().BeGreaterThanOrEqualTo(3);
        await factory.DispatchOutboxAsync();
        factory.Emails.Sent.Should().Contain(m => m.To == tldEmail && m.Subject == "Đang dùng quyền truy cập khẩn cấp");

        // Time is up (the clock moved on): refused at once, before any job ran
        await factory.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE iam.break_glass_grants SET expires_at = now() - interval '1 second' WHERE id = {grantId}"));
        (await ops.Client.GetAsync($"/api/admin/users/{member.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // The sweep records the expiry and tells TLĐ and the requester
        using (var scope = factory.Services.CreateScope())
            (await scope.ServiceProvider.GetRequiredService<BreakGlassRuntime>().ExpireAsync(CancellationToken.None)).Should().BeGreaterThanOrEqualTo(1);
        var grant = await factory.WithDbAsync(db => db.BreakGlassGrants.AsNoTracking().SingleAsync(g => g.Id == grantId));
        grant.Status.Should().Be(BreakGlassStatus.Expired);
        (await factory.WithDbAsync(db => db.AuditLogs.AnyAsync(a => a.Action == AuditActions.BreakGlassExpired && a.EntityId == grantId.ToString())))
            .Should().BeTrue();
        (await factory.WithDbAsync(db => db.Notifications.AnyAsync(n => n.UserId == ops.Id && n.RefId == grantId && n.Title == "Quyền truy cập khẩn cấp đã hết hạn")))
            .Should().BeTrue();

        var mine = (await (await ops.Client.GetAsync("/api/admin/break-glass/mine")).ReadEnvelopeAsync()).Data;
        mine.EnumerateArray().Single(g => g.GetProperty("id").GetGuid() == grantId).GetProperty("status").GetString().Should().Be("Expired");
    }

    [Fact]
    public async Task Tld_can_reject_or_revoke_and_a_revoked_grant_stops_at_once()
    {
        var ops = await WithRoleAsync(RoleCatalog.TechOps);
        var tld = await WithRoleAsync(RoleCatalog.TldAdmin);
        var body = new { reason = "Kiểm tra đơn hàng bị treo ở cổng thanh toán", permissions = new[] { Permissions.OrderView }, minutes = 30 };

        var first = (await (await ops.Client.PostAsJsonAsync("/api/admin/break-glass", body)).ReadEnvelopeAsync<Guid>()).Data;
        (await ops.Client.PostAsJsonAsync("/api/admin/break-glass", body)).StatusCode.Should().Be(HttpStatusCode.Conflict, "một yêu cầu mở tại một thời điểm");
        (await tld.Client.PostAsJsonAsync($"/api/admin/break-glass/{first}/reject", new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest, "từ chối phải có lý do");
        (await tld.Client.PostAsJsonAsync($"/api/admin/break-glass/{first}/reject", new { note = "Chưa đủ thông tin sự cố" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var second = (await (await ops.Client.PostAsJsonAsync("/api/admin/break-glass", body)).ReadEnvelopeAsync<Guid>()).Data;
        (await tld.Client.PostAsJsonAsync($"/api/admin/break-glass/{second}/approve", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ops.Client.GetAsync("/api/admin/orders")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await tld.Client.PostAsJsonAsync($"/api/admin/break-glass/{second}/revoke", new { note = "Đã xử lý xong sự cố" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ops.Client.GetAsync("/api/admin/orders")).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var list = (await (await tld.Client.GetAsync("/api/admin/break-glass?status=Revoked&pageSize=100")).ReadEnvelopeAsync()).Data;
        list.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Contain(second);
    }

    // ---------- 4. TLĐ searches the DB / server logs through a bounded, journaled proxy ----------

    [Fact]
    public async Task Log_search_builds_logql_from_filters_bounds_range_and_lines_and_is_journaled()
    {
        var tld = await WithRoleAsync(RoleCatalog.TldAdmin);
        var ops = await WithRoleAsync(RoleCatalog.TechOps);
        var now = DateTimeOffset.UtcNow;
        factory.Loki.Lines.Clear();
        factory.Loki.Lines.Add((new Dictionary<string, string> { ["source"] = "db", ["container"] = "chotet-postgres-1" },
            now.AddMinutes(-2).ToUnixTimeMilliseconds(), "2026-12-09 10:00:00 UTC [42] user=nguyenvana db=shophub LOG:  statement: SELECT 1"));

        // Free text stays a quoted literal: it cannot close the filter or add a selector
        var keyword = "x\"} |= \"\" or {source=\"host";
        var res = await tld.Client.GetAsync($"/api/admin/system-logs/db?user=nguyenvana&level=Error&keyword={Uri.EscapeDataString(keyword)}&limit=50");
        res.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = (await res.ReadEnvelopeAsync()).Data;
        data.GetProperty("entries").GetArrayLength().Should().Be(1);
        data.GetProperty("entries")[0].GetProperty("origin").GetString().Should().Be("chotet-postgres-1");

        var sent = factory.Loki.Requests.Last();
        var query = System.Web.HttpUtility.ParseQueryString(sent.Query);
        query["query"].Should().Be("{source=\"db\"} |= \"user=nguyenvana\" |~ \"(?i)(error|fatal|panic|crit|fail|denied|invalid)\" |= " + LogQl.Quote(keyword));
        query["limit"].Should().Be("50");
        (long.Parse(query["end"]!) - long.Parse(query["start"]!)).Should().Be((long)TimeSpan.FromHours(1).TotalMilliseconds * 1_000_000, "mặc định 1 giờ gần nhất");

        var searched = (await AuditOfAsync(tld.Id, AuditActions.SearchSystemLog)).Should().ContainSingle().Subject;
        searched.EntityId.Should().Be("db");
        JsonDocument.Parse(searched.NewValue!).RootElement.GetProperty("query").GetString().Should().Be(query["query"]);

        // Server tab: host + gateway
        (await tld.Client.GetAsync("/api/admin/system-logs/host")).StatusCode.Should().Be(HttpStatusCode.OK);
        System.Web.HttpUtility.ParseQueryString(factory.Loki.Requests.Last().Query)["query"].Should().Be("{source=~\"host|gateway\"}");

        // Bounds: 7 days, 1000 lines, no control characters
        var from = Uri.EscapeDataString(now.AddDays(-8).ToString("O"));
        var to = Uri.EscapeDataString(now.ToString("O"));
        (await tld.Client.GetAsync($"/api/admin/system-logs/db?from={from}&to={to}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await tld.Client.GetAsync("/api/admin/system-logs/db?limit=5000")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await tld.Client.GetAsync("/api/admin/system-logs/db?keyword=a%0Ab")).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // The software log tab (audit_logs) is journaled too; TECH_OPS sees none of it
        (await tld.Client.GetAsync("/api/admin/audit-logs")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await AuditOfAsync(tld.Id, AuditActions.SearchSystemLog)).Should().Contain(a => a.Entity == "audit_logs");
        (await ops.Client.GetAsync("/api/admin/system-logs/db")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ops.Client.GetAsync("/api/admin/audit-logs")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
