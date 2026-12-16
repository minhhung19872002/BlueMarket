using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using ShopHub.Domain.Shops;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Features.Finance;
using ShopHub.Application.Security;
using ShopHub.Domain.Finance;
using ShopHub.Domain.Gift;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Sales;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>SPEC 7.1 phiếu quà tặng Công đoàn + UC43 kho voucher + UC53 mua hộ.</summary>
[Collection(ApiCollection.Name)]
public class GiftVoucherTests(ApiFactory factory)
{
    private const string Product = "Hộp Quà Tết Truyền Thống";
    private const long Price = 120_000;

    private async Task DrainOutboxAsync()
    {
        for (var i = 0; i < 50 && (await factory.DispatchOutboxAsync()).Processed > 0; i++) { }
    }

    private async Task<Guid> OrgAsync(Guid? parentId = null) => await factory.WithDbAsync(async db =>
    {
        var org = new UnionOrganization($"CD{Guid.NewGuid():N}"[..12].ToUpperInvariant(), $"Công đoàn thử {Guid.NewGuid():N}"[..30],
            parentId is null ? UnionLevel.Provincial : UnionLevel.Grassroots, parentId, "01");
        db.UnionOrganizations.Add(org);
        await db.SaveChangesAsync();
        return org.Id;
    });

    private async Task<TestUser> MemberAsync(Guid orgId, bool officer = false)
    {
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            var p = new MemberProfile(user.Id, MemberSource.Imported);
            p.SetUnion(orgId, "01", null);
            p.SetUnionOfficer(officer);
            db.MemberProfiles.Add(p);
            return await db.SaveChangesAsync();
        });
        return user;
    }

    private static object Request(Guid addressId, Guid shopId, string method, Guid? proxy = null, Guid[]? gifts = null) => new
    {
        addressId,
        shops = new[] { new { shopId, voucherCode = (string?)null, carrierCode = (string?)null, note = (string?)null } },
        platformVoucherCode = (string?)null, freeshipVoucherCode = (string?)null, useCoins = false, paymentMethod = method,
        giftVoucherIds = gifts, proxyForUserId = proxy,
    };

    private static HttpRequestMessage Place(object request, long total, string? ticket)
    {
        var msg = new HttpRequestMessage(HttpMethod.Post, "/api/checkout")
        {
            Content = JsonContent.Create(new { checkout = request, expectedGrandTotal = total, giftTicket = ticket }),
        };
        msg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return msg;
    }

    private async Task<Guid> BatchAsync(HttpClient admin, long face, Guid[]? shops = null, bool multiUse = true)
    {
        var res = await admin.PostAsJsonAsync("/api/admin/gift/batches", new
        {
            name = "Quà Tết đoàn viên 2027", description = "Phiếu thử", faceValue = face, validFrom = DateTimeOffset.UtcNow.AddMinutes(-5),
            validTo = DateTimeOffset.UtcNow.AddDays(30), multiUse, shopIds = shops, notifySms = true,
        });
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return Guid.Parse((await res.ReadEnvelopeAsync()).Data.GetString()!);
    }

    private async Task<string> TicketAsync(TestUser payer, string ownerPhone, Guid? forMember = null)
    {
        (await payer.Client.PostAsJsonAsync("/api/account/gift-vouchers/otp", new { forMemberId = forMember })).StatusCode.Should().Be(HttpStatusCode.OK);
        var code = await factory.LatestOtpAsync(ownerPhone);
        var res = await payer.Client.PostAsJsonAsync("/api/account/gift-vouchers/otp/verify", new { forMemberId = forMember, code });
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.ReadEnvelopeAsync()).Data.Str("ticket");
    }

    private async Task<long> FundBalanceAsync()
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<Ledger>().BalanceAsync(AccountKey.Platform(LedgerAccountType.GiftVoucherFund), CancellationToken.None);
    }

    [Fact]
    public async Task Member_pays_with_gift_vouchers_after_otp_and_gets_the_balance_back_on_cancel()
    {
        var store = await factory.CreateStoreAsync("79", products: [new(Product, "Bình Giữ Nhiệt", Price, 50, "Việt Nam")]);
        var org = await OrgAsync();
        var member = await MemberAsync(org);
        var outsider = await factory.CreateUserAsync();
        var admin = await factory.ClientWithPermissionsAsync(Permissions.GiftManage, Permissions.GiftView);

        // Batch: draft → issued by phone list (unknown numbers reported), only members get one, once
        var batchId = await BatchAsync(admin, 200_000);
        var issue = await admin.PostAsJsonAsync($"/api/admin/gift/batches/{batchId}/issue",
            new { target = "List", identifiers = new[] { member.Phone, outsider.Phone, "0999999999" } });
        issue.StatusCode.Should().Be(HttpStatusCode.OK, await issue.Content.ReadAsStringAsync());
        var issued = (await issue.ReadEnvelopeAsync()).Data;
        issued.GetProperty("issued").GetInt32().Should().Be(1);
        issued.GetProperty("notFound").EnumerateArray().Select(x => x.GetString()).Should().Contain("0999999999");
        var again = (await (await admin.PostAsJsonAsync($"/api/admin/gift/batches/{batchId}/issue", new { target = "List", identifiers = new[] { member.Phone } }))
            .ReadEnvelopeAsync()).Data;
        again.GetProperty("issued").GetInt32().Should().Be(0);
        again.GetProperty("alreadyHad").GetInt32().Should().Be(1);
        // An issued batch keeps its value
        (await admin.PutAsJsonAsync($"/api/admin/gift/batches/{batchId}", new
        {
            name = "Đổi", faceValue = 300_000, validFrom = DateTimeOffset.UtcNow.AddMinutes(-5), validTo = DateTimeOffset.UtcNow.AddDays(30), multiUse = true,
        })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await admin.DeleteAsync($"/api/admin/gift/batches/{batchId}")).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // UC43: the member's wallet shows it, with a valid code and an in-app notification
        var wallet = (await (await member.Client.GetAsync("/api/account/gift-vouchers")).ReadEnvelopeAsync()).Data;
        wallet.GetProperty("usableBalance").GetInt64().Should().Be(200_000);
        var voucher = wallet.GetProperty("items")[0];
        Application.Features.Gift.GiftCodes.IsValid(voucher.Str("code")).Should().BeTrue();
        (await factory.WithDbAsync(db => db.Notifications.CountAsync(n => n.UserId == member.Id && n.RefType == "gift-voucher"))).Should().Be(1);

        // Checkout: the method is offered; without an OTP ticket nothing is placed
        var addressId = await factory.AddAddressAsync(member.Id, "01");
        (await member.Client.PostAsJsonAsync("/api/cart/items", new { skuId = store.Skus[Product], quantity = 1 })).EnsureSuccessStatusCode();
        var request = Request(addressId, store.ShopId, "GiftVoucher");
        var quote = (await (await member.Client.PostAsJsonAsync("/api/checkout/quote", request)).ReadEnvelopeAsync()).Data;
        quote.GetProperty("canPlace").GetBoolean().Should().BeTrue(quote.GetProperty("problems").ToString());
        var total = quote.GetProperty("grandTotal").GetInt64();
        total.Should().BeLessThanOrEqualTo(200_000);
        quote.GetProperty("gift").GetProperty("missing").GetInt64().Should().Be(0);
        var noTicket = await member.Client.SendAsync(Place(request, total, null));
        noTicket.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await noTicket.Content.ReadAsStringAsync()).Should().Contain("xác thực mã OTP");

        var ticket = await TicketAsync(member, member.Phone);
        var placed = await member.Client.SendAsync(Place(request, total, ticket));
        placed.StatusCode.Should().Be(HttpStatusCode.OK, await placed.Content.ReadAsStringAsync());
        var code = (await placed.ReadEnvelopeAsync()).Data.GetProperty("orders")[0].Str("code");
        var order = await factory.WithDbAsync(db => db.Orders.AsNoTracking().SingleAsync(o => o.Code == code));
        order.Status.Should().Be(OrderStatus.PendingConfirmation);
        order.PaymentStatus.Should().Be(OrderPaymentStatus.Paid);
        var left = await factory.WithDbAsync(db => db.GiftVouchers.Where(v => v.OwnerUserId == member.Id).Select(v => v.Balance).SingleAsync());
        left.Should().Be(200_000 - total);
        // The ticket is single-use
        (await member.Client.PostAsJsonAsync("/api/cart/items", new { skuId = store.Skus[Product], quantity = 1 })).EnsureSuccessStatusCode();
        (await member.Client.SendAsync(Place(request, total, ticket))).StatusCode.Should().Be(HttpStatusCode.Conflict);

        await DrainOutboxAsync();
        var fundBefore = await FundBalanceAsync();

        // Cancel → the voucher gets its money back, the fund too
        (await member.Client.PostAsJsonAsync($"/api/orders/{code}/cancel", new { reason = "Đổi ý" })).EnsureSuccessStatusCode();
        await DrainOutboxAsync();
        (await factory.WithDbAsync(db => db.GiftVouchers.Where(v => v.OwnerUserId == member.Id).Select(v => v.Balance).SingleAsync())).Should().Be(200_000);
        (await FundBalanceAsync()).Should().Be(fundBefore - total);
        var history = (await (await member.Client.GetAsync($"/api/account/gift-vouchers/{voucher.Str("id")}/history")).ReadEnvelopeAsync()).Data;
        history.GetArrayLength().Should().Be(2);

        // Another member cannot read this voucher's history
        (await outsider.Client.GetAsync($"/api/account/gift-vouchers/{voucher.Str("id")}/history")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Reconciliation: spend and refund of the period net to zero for this shop
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var report = (await (await admin.GetAsync($"/api/admin/gift/shops?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}")).ReadEnvelopeAsync()).Data;
        var row = report.GetProperty("rows").EnumerateArray().Single(r => r.Str("shopId") == store.ShopId.ToString());
        row.GetProperty("spent").GetInt64().Should().Be(total);
        row.GetProperty("net").GetInt64().Should().Be(0);
        (await admin.GetAsync($"/api/admin/gift/shops/export?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}")).StatusCode.Should().Be(HttpStatusCode.OK);
        var stats = (await (await admin.GetAsync($"/api/admin/gift/stats?batchId={batchId}")).ReadEnvelopeAsync()).Data;
        stats.GetProperty("vouchers").GetInt32().Should().Be(1);
        stats.GetProperty("remaining").GetInt64().Should().Be(200_000);

        // 7.1 seller side: staff with FINANCE.VIEW see their shop's gift-voucher takings and the settlements TLĐ made
        var accountant = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, accountant.Id, ShopStaffRole.Manager, [ShopPermissions.FinanceView]));
            await db.SaveChangesAsync();
        });
        var period = $"from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}";
        var mine = (await (await accountant.Client.GetAsync($"/api/seller/shops/{store.ShopId}/finance/gift-vouchers?{period}")).ReadEnvelopeAsync()).Data;
        mine.GetProperty("spent").GetInt64().Should().Be(total);
        mine.GetProperty("refunded").GetInt64().Should().Be(total);
        mine.GetProperty("orders").GetInt32().Should().Be(1);
        mine.GetProperty("settlementId").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);
        (await outsider.Client.GetAsync($"/api/seller/shops/{store.ShopId}/finance/gift-vouchers?{period}")).IsSuccessStatusCode.Should().BeFalse();

        // A settlement period TLĐ closed last week (periods are made for finished days only)
        var lastWeek = (From: today.AddDays(-7), To: today.AddDays(-1));
        await factory.WithDbAsync(async db =>
        {
            db.GiftSettlements.Add(new GiftSettlement(store.ShopId, lastWeek.From, lastWeek.To, 450_000, 50_000, 3, member.Id, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        });
        var periods = (await (await accountant.Client.GetAsync($"/api/seller/shops/{store.ShopId}/finance/gift-vouchers/settlements")).ReadEnvelopeAsync()).Data;
        var settlement = periods.GetProperty("items").EnumerateArray().Single();
        settlement.GetProperty("isPaid").GetBoolean().Should().BeFalse();
        (await admin.PostAsJsonAsync($"/api/admin/gift/settlements/{settlement.Str("id")}/paid", new { reference = "UNC-0001" })).EnsureSuccessStatusCode();
        var paid = (await (await accountant.Client.GetAsync($"/api/seller/shops/{store.ShopId}/finance/gift-vouchers/settlements?isPaid=true")).ReadEnvelopeAsync()).Data;
        paid.GetProperty("items")[0].Str("paymentReference").Should().Be("UNC-0001");
        settlement.GetProperty("net").GetInt64().Should().Be(400_000);
        (await (await accountant.Client.GetAsync($"/api/seller/shops/{store.ShopId}/finance/gift-vouchers?from={lastWeek.From:yyyy-MM-dd}&to={lastWeek.To:yyyy-MM-dd}"))
            .ReadEnvelopeAsync()).Data.GetProperty("settlementPaid").GetBoolean().Should().BeTrue();

        // Revoking the batch voids the voucher: the method is no longer available
        (await admin.PostAsJsonAsync($"/api/admin/gift/batches/{batchId}/revoke", new { reason = "Phát nhầm" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var after = (await (await member.Client.PostAsJsonAsync("/api/checkout/quote", request)).ReadEnvelopeAsync()).Data;
        after.GetProperty("canPlace").GetBoolean().Should().BeFalse();
    }

    /// <summary>
    /// Q60 (the Shopee rule): money goes back to what paid it, and a voucher that is no longer valid takes nothing back. A refund of
    /// an order paid partly by a voucher since revoked gives the live voucher its share, keeps the revoked share with the TLĐ fund,
    /// records both, and tells the buyer.
    /// </summary>
    [Fact]
    public async Task A_refund_never_goes_back_onto_a_revoked_gift_voucher_and_the_buyer_is_told()
    {
        var store = await factory.CreateStoreAsync("79", products: [new(Product, "Bình Giữ Nhiệt", Price, 50, "Việt Nam")]);
        var member = await MemberAsync(await OrgAsync());
        var admin = await factory.ClientWithPermissionsAsync(Permissions.GiftManage, Permissions.GiftView);
        var addressId = await factory.AddAddressAsync(member.Id, "01");

        async Task<Guid> VoucherAsync()
        {
            var batch = await BatchAsync(admin, 100_000);
            (await admin.PostAsJsonAsync($"/api/admin/gift/batches/{batch}/issue", new { target = "List", identifiers = new[] { member.Phone } })).EnsureSuccessStatusCode();
            return await factory.WithDbAsync(db => db.GiftVouchers.Where(v => v.BatchId == batch).Select(v => v.Id).SingleAsync());
        }
        async Task<Order> PayAsync(Guid[] gifts)
        {
            (await member.Client.PostAsJsonAsync("/api/cart/items", new { skuId = store.Skus[Product], quantity = 1 })).EnsureSuccessStatusCode();
            var request = Request(addressId, store.ShopId, "GiftVoucher", gifts: gifts);
            var quote = (await (await member.Client.PostAsJsonAsync("/api/checkout/quote", request)).ReadEnvelopeAsync()).Data;
            quote.GetProperty("canPlace").GetBoolean().Should().BeTrue(quote.GetProperty("problems").ToString());
            // A second payment in the same minute: the earlier code is aged past the resend wait
            await factory.WithDbAsync(db => db.OtpCodes.Where(o => o.Target == member.Phone)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, o => o.CreatedAt.AddMinutes(-2))));
            var placed = await member.Client.SendAsync(Place(request, quote.GetProperty("grandTotal").GetInt64(), await TicketAsync(member, member.Phone)));
            placed.StatusCode.Should().Be(HttpStatusCode.OK, await placed.Content.ReadAsStringAsync());
            var code = (await placed.ReadEnvelopeAsync()).Data.GetProperty("orders")[0].Str("code");
            return await factory.WithDbAsync(db => db.Orders.AsNoTracking().SingleAsync(o => o.Code == code));
        }
        Task<Dictionary<Guid, long>> PaidByAsync(Guid orderId) => factory.WithDbAsync(db => db.GiftVoucherTransactions.AsNoTracking()
            .Where(t => t.OrderId == orderId && t.Kind == GiftTransactionKind.Spend).GroupBy(t => t.VoucherId)
            .ToDictionaryAsync(g => g.Key, g => g.Sum(t => t.Amount)));
        Task<long> BalanceAsync(Guid id) => factory.WithDbAsync(db => db.GiftVouchers.AsNoTracking().Where(v => v.Id == id).Select(v => v.Balance).SingleAsync());
        Task<List<Refund>> RefundsAsync(Guid orderId) => factory.WithDbAsync(db => db.Refunds.AsNoTracking().Where(r => r.OrderId == orderId).ToListAsync());

        // 1) Two vouchers pay one order; one is revoked; the order is cancelled
        var live = await VoucherAsync();
        var revoked = await VoucherAsync();
        var order = await PayAsync([live, revoked]);
        var paid = await PaidByAsync(order.Id);
        paid.Keys.Should().BeEquivalentTo([live, revoked], "the order needs both vouchers (one is too small)");
        var revokedLeft = await BalanceAsync(revoked);
        (await admin.PostAsync($"/api/admin/gift/vouchers/{revoked}/revoke", null)).EnsureSuccessStatusCode();
        await DrainOutboxAsync();
        var fundBefore = await FundBalanceAsync();

        (await member.Client.PostAsJsonAsync($"/api/orders/{order.Code}/cancel", new { reason = "Đổi ý" })).EnsureSuccessStatusCode();
        await DrainOutboxAsync();

        (await BalanceAsync(live)).Should().Be(100_000, "the live voucher gets back all it paid");
        (await BalanceAsync(revoked)).Should().Be(revokedLeft, "a revoked voucher takes nothing back");
        var refunds = await RefundsAsync(order.Id);
        refunds.Should().OnlyContain(r => r.Status == RefundStatus.Succeeded);
        refunds.Should().ContainSingle(r => r.Destination == RefundDestination.GiftVoucher).Which.Amount.Should().Be(paid[live]);
        refunds.Should().ContainSingle(r => r.Destination == RefundDestination.GiftFundRetained).Which.Amount.Should().Be(paid[revoked]);
        refunds.Sum(r => r.Amount).Should().Be(order.GrandTotal);
        (await FundBalanceAsync()).Should().Be(fundBefore - order.GrandTotal, "what is not given back stays with the TLĐ fund");
        (await factory.WithDbAsync(db => db.Orders.AsNoTracking().SingleAsync(o => o.Id == order.Id))).PaymentStatus.Should().Be(OrderPaymentStatus.Refunded);
        var told = await factory.WithDbAsync(db => db.Notifications.AsNoTracking().SingleAsync(n => n.UserId == member.Id && n.DedupeKey == $"gift-retained:{order.Id}:cancel"));
        told.Body.Should().Contain(order.Code).And.Contain("thu hồi");
        told.Link.Should().Be($"/tai-khoan/don-mua/{order.Code}");

        // 2) A whole batch revoked, then part of the order refunded for a return: nothing goes back, all of it is recorded as kept
        var gone = await VoucherAsync();
        var other = await VoucherAsync();
        var second = await PayAsync([gone, other]);
        var goneBatch = await factory.WithDbAsync(db => db.GiftVouchers.AsNoTracking().Where(v => v.Id == gone).Select(v => v.BatchId).SingleAsync());
        var otherBatch = await factory.WithDbAsync(db => db.GiftVouchers.AsNoTracking().Where(v => v.Id == other).Select(v => v.BatchId).SingleAsync());
        foreach (var b in new[] { goneBatch, otherBatch })
            (await admin.PostAsJsonAsync($"/api/admin/gift/batches/{b}/revoke", new { reason = "Phát nhầm" })).EnsureSuccessStatusCode();
        var before = (await BalanceAsync(gone), await BalanceAsync(other));
        var returnId = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<Application.Abstractions.IApplicationDbContext>();
            var tracked = await db.Orders.SingleAsync(o => o.Id == second.Id);
            await using var tx = await db.BeginTransactionAsync(CancellationToken.None);
            var rows = await scope.ServiceProvider.GetRequiredService<Application.Features.Gift.GiftWallet>()
                .RefundOrderAsync(tracked, 30_000, member.Id, "Hoàn trả hàng thử", "Hoàn tiền trả hàng thử", returnId, DateTimeOffset.UtcNow, CancellationToken.None);
            await db.SaveChangesAsync(CancellationToken.None);
            await tx.CommitAsync(CancellationToken.None);
            rows.Should().ContainSingle().Which.Destination.Should().Be(RefundDestination.GiftFundRetained);
        }
        (await BalanceAsync(gone), await BalanceAsync(other)).Should().Be(before);
        var kept = (await RefundsAsync(second.Id)).Should().ContainSingle().Subject;
        (kept.Amount, kept.ReturnId, kept.Destination).Should().Be((30_000L, (Guid?)returnId, RefundDestination.GiftFundRetained));
        (await factory.WithDbAsync(db => db.Notifications.CountAsync(n => n.UserId == member.Id && n.DedupeKey == $"gift-retained:{second.Id}:{returnId}")))
            .Should().Be(1);
    }

    [Fact]
    public async Task Officer_buys_for_a_member_of_their_union_with_the_members_otp_and_vouchers()
    {
        var store = await factory.CreateStoreAsync("79", products: [new(Product, "Bình Giữ Nhiệt", Price, 50, "Việt Nam")]);
        var province = await OrgAsync();
        var grassroots = await OrgAsync(province);
        var other = await OrgAsync();
        var officer = await MemberAsync(province, officer: true);
        var member = await MemberAsync(grassroots);
        var stranger = await MemberAsync(other);
        var plain = await MemberAsync(grassroots);
        var admin = await factory.ClientWithPermissionsAsync(Permissions.GiftManage, Permissions.GiftView);
        // Two vouchers: one only for this shop (spent first), one for every shop
        var scoped = await BatchAsync(admin, 50_000, [store.ShopId]);
        var broad = await BatchAsync(admin, 150_000);
        foreach (var b in new[] { scoped, broad })
            (await admin.PostAsJsonAsync($"/api/admin/gift/batches/{b}/issue", new { target = "Organizations", organizationIds = new[] { grassroots } }))
                .StatusCode.Should().Be(HttpStatusCode.OK);

        // Scope: the officer sees members below their organisation, not others; a plain member is not an officer
        var me = (await (await officer.Client.GetAsync("/api/union/me")).ReadEnvelopeAsync()).Data;
        me.GetProperty("isOfficer").GetBoolean().Should().BeTrue();
        var list = (await (await officer.Client.GetAsync("/api/union/members?pageSize=50")).ReadEnvelopeAsync()).Data;
        var ids = list.GetProperty("items").EnumerateArray().Select(i => i.Str("userId")).ToList();
        ids.Should().Contain(member.Id.ToString()).And.NotContain(stranger.Id.ToString());
        list.GetProperty("items").EnumerateArray().Single(i => i.Str("userId") == member.Id.ToString()).GetProperty("giftBalance").GetInt64().Should().Be(200_000);
        (await officer.Client.GetAsync($"/api/union/members/{stranger.Id}/gift-vouchers")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await plain.Client.GetAsync($"/api/union/members/{member.Id}/gift-vouchers")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Officer orders 1 unit for the member, shipped to the member's address, paid with the member's vouchers
        var memberAddress = await factory.AddAddressAsync(member.Id, "01");
        (await officer.Client.GetAsync($"/api/union/members/{member.Id}/addresses")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await officer.Client.PostAsJsonAsync("/api/cart/items", new { skuId = store.Skus[Product], quantity = 1 })).EnsureSuccessStatusCode();
        var request = Request(memberAddress, store.ShopId, "GiftVoucher", proxy: member.Id);
        var quote = (await (await officer.Client.PostAsJsonAsync("/api/checkout/quote", request)).ReadEnvelopeAsync()).Data;
        quote.GetProperty("canPlace").GetBoolean().Should().BeTrue(quote.GetProperty("problems").ToString());
        quote.GetProperty("proxyFor").Str("userId").Should().Be(member.Id.ToString());
        var total = quote.GetProperty("grandTotal").GetInt64();
        // The OTP goes to the member's phone, not the officer's
        var ticket = await TicketAsync(officer, member.Phone, member.Id);
        var placed = await officer.Client.SendAsync(Place(request, total, ticket));
        placed.StatusCode.Should().Be(HttpStatusCode.OK, await placed.Content.ReadAsStringAsync());
        var code = (await placed.ReadEnvelopeAsync()).Data.GetProperty("orders")[0].Str("code");
        var order = await factory.WithDbAsync(db => db.Orders.AsNoTracking().SingleAsync(o => o.Code == code));
        order.BuyerId.Should().Be(officer.Id);
        order.ProxyForUserId.Should().Be(member.Id);
        var balances = await factory.WithDbAsync(db => db.GiftVouchers.Where(v => v.OwnerUserId == member.Id).ToDictionaryAsync(v => v.BatchId, v => v.Balance));
        balances[scoped].Should().Be(0);
        balances[broad].Should().Be(200_000 - total);
        (await factory.WithDbAsync(db => db.GiftVoucherTransactions.CountAsync(t => t.OrderId == order.Id && t.PlacedByUserId == officer.Id))).Should().Be(2);
        var orders = (await (await officer.Client.GetAsync("/api/union/orders")).ReadEnvelopeAsync()).Data;
        orders.GetProperty("items").EnumerateArray().Select(i => i.Str("code")).Should().Contain(code);

        // Not for someone outside the officer's scope
        var strangerAddress = await factory.AddAddressAsync(stranger.Id, "01");
        (await officer.Client.PostAsJsonAsync("/api/checkout/quote", Request(strangerAddress, store.ShopId, "Cod", proxy: stranger.Id)))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
