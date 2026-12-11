using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Promo;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>Phase 16 D2: endpoints that had no test of their own — editing / deleting cash vouchers (UC20–21), editing CRM
/// statuses and tiers (UC61–62), the vouchers a customer used (UC60) — each with its refusals.</summary>
[Collection(ApiCollection.Name)]
public class BooksCrmEndpointTests(ApiFactory factory)
{
    private static string Code() => "D" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    [Fact]
    public async Task A_pending_cash_voucher_can_be_edited_and_deleted_an_approved_one_cannot()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Giỏ quà phiếu thu", "Đèn Bàn", 300_000, 5, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });
        var c = user.Client;
        var b = $"/api/seller/shops/{store.ShopId}/cash-vouchers";
        object Body(long amount, string reason = "Thu tiền hàng") => new { kind = "Receipt", personName = "Chị Hoa", reason, amount, method = "Cash" };
        async Task<Guid> CreateAsync(long amount) => (await (await c.PostAsJsonAsync(b, Body(amount))).ReadEnvelopeAsync<Guid>()).Data;

        // Edit while pending
        var id = await CreateAsync(100_000);
        var edited = await c.PutAsJsonAsync($"{b}/{id}", Body(150_000, "Thu tiền hàng (sửa)"));
        edited.StatusCode.Should().Be(HttpStatusCode.OK, await edited.Content.ReadAsStringAsync());
        var read = (await (await c.GetAsync($"{b}/{id}")).ReadEnvelopeAsync()).Data;
        read.GetProperty("amount").GetInt64().Should().Be(150_000);
        read.Str("reason").Should().Be("Thu tiền hàng (sửa)");
        // ... refused when the input is wrong or the voucher is not there
        (await c.PutAsJsonAsync($"{b}/{id}", Body(0))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync($"{b}/{id}", Body(10_000, ""))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync($"{b}/{Guid.NewGuid()}", Body(10_000))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Delete while pending: gone from the list and the detail
        var deleted = await CreateAsync(20_000);
        (await c.DeleteAsync($"{b}/{deleted}")).StatusCode.Should().Be(HttpStatusCode.OK);
        // L255: the projection's name lookups ignore query filters, which switched the soft-delete filter off for the whole query
        (await c.GetAsync($"{b}/{deleted}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await (await c.GetAsync($"{b}?pageSize=100")).ReadEnvelopeAsync()).Data.GetProperty("items").EnumerateArray()
            .Select(v => v.GetProperty("id").GetGuid()).Should().NotContain(deleted);
        (await c.DeleteAsync($"{b}/{deleted}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Approved (posted to the debts): neither edited nor deleted
        (await c.PostAsync($"{b}/{id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PutAsJsonAsync($"{b}/{id}", Body(1))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await c.DeleteAsync($"{b}/{id}")).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Another shop's staff and a stranger reach nothing
        var stranger = await factory.CreateUserAsync();
        (await stranger.Client.PutAsJsonAsync($"{b}/{id}", Body(1))).StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
        (await stranger.Client.DeleteAsync($"{b}/{id}")).StatusCode.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Crm_statuses_and_tiers_are_edited_with_their_refusals()
    {
        var crm = await factory.CreateUserAsync(Permissions.CrmCustomerView, Permissions.CrmCustomerManage);
        var viewer = await factory.CreateUserAsync(Permissions.CrmCustomerView);

        // Statuses
        object Status(string code, string name) => new { code, name, color = "blue", description = (string?)null, sortOrder = 1, isActive = true };
        var (codeA, codeB) = (Code(), Code());
        var a = (await (await crm.Client.PostAsJsonAsync("/api/admin/crm/statuses", Status(codeA, "Tiềm năng thử"))).ReadEnvelopeAsync<Guid>()).Data;
        (await crm.Client.PostAsJsonAsync("/api/admin/crm/statuses", Status(codeB, "Thân thiết thử"))).EnsureSuccessStatusCode();
        var renamed = await crm.Client.PutAsJsonAsync($"/api/admin/crm/statuses/{a}", Status(codeA, "Tiềm năng (đổi tên)"));
        renamed.StatusCode.Should().Be(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync());
        (await (await crm.Client.GetAsync($"/api/admin/crm/statuses?q={codeA}")).ReadEnvelopeAsync()).Data.GetProperty("items")[0]
            .Str("name").Should().Be("Tiềm năng (đổi tên)");
        (await crm.Client.PutAsJsonAsync($"/api/admin/crm/statuses/{a}", Status(codeB, "Trùng mã"))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await crm.Client.PutAsJsonAsync($"/api/admin/crm/statuses/{a}", Status(codeA, ""))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await crm.Client.PutAsJsonAsync($"/api/admin/crm/statuses/{Guid.NewGuid()}", Status(Code(), "Không có"))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await viewer.Client.PutAsJsonAsync($"/api/admin/crm/statuses/{a}", Status(codeA, "Chỉ xem"))).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Tiers
        object Tier(string code, string name, long minSpend) => new
        {
            code, name, minSpend, minOrders = 1, benefits = "Quà Tết", iconUrl = (string?)null, color = "gold", sortOrder = 1, isActive = true,
        };
        var (tierA, tierB) = (Code(), Code());
        var t = (await (await crm.Client.PostAsJsonAsync("/api/admin/crm/tiers", Tier(tierA, "Hạng Bạc thử", 1_000_000))).ReadEnvelopeAsync<Guid>()).Data;
        (await crm.Client.PostAsJsonAsync("/api/admin/crm/tiers", Tier(tierB, "Hạng Vàng thử", 5_000_000))).EnsureSuccessStatusCode();
        var changed = await crm.Client.PutAsJsonAsync($"/api/admin/crm/tiers/{t}", Tier(tierA, "Hạng Bạc (sửa)", 2_000_000));
        changed.StatusCode.Should().Be(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync());
        var row = (await (await crm.Client.GetAsync($"/api/admin/crm/tiers?q={tierA}")).ReadEnvelopeAsync()).Data.GetProperty("items")[0];
        row.Str("name").Should().Be("Hạng Bạc (sửa)");
        row.GetProperty("minSpend").GetInt64().Should().Be(2_000_000);
        (await crm.Client.PutAsJsonAsync($"/api/admin/crm/tiers/{t}", Tier(tierB, "Trùng mã", 1))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await crm.Client.PutAsJsonAsync($"/api/admin/crm/tiers/{t}", Tier(tierA, "Âm", -1))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await crm.Client.PutAsJsonAsync($"/api/admin/crm/tiers/{Guid.NewGuid()}", Tier(Code(), "Không có", 1))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await viewer.Client.PutAsJsonAsync($"/api/admin/crm/tiers/{t}", Tier(tierA, "Chỉ xem", 1))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_customers_used_vouchers_are_listed_for_crm_only()
    {
        var crm = await factory.CreateUserAsync(Permissions.CrmCustomerView);
        var member = await factory.CreateUserAsync();
        var voucher = await factory.CreateVoucherAsync(VoucherOwner.Platform, null, VoucherType.Amount, value: 20_000);
        await factory.WithDbAsync(async db =>
        {
            db.MemberProfiles.Add(new MemberProfile(member.Id, MemberSource.SelfRegistered));
            var checkout = new Domain.Sales.CheckoutSession(member.Id, Guid.NewGuid().ToString(), "{}", Domain.Sales.PaymentMethod.Cod, DateTimeOffset.UtcNow);
            db.CheckoutSessions.Add(checkout);
            db.VoucherUsages.Add(new VoucherUsage(voucher.Id, member.Id, checkout.Id, null, 20_000, DateTimeOffset.UtcNow));
            return await db.SaveChangesAsync();
        });

        var page = (await (await crm.Client.GetAsync($"/api/admin/crm/customers/{member.Id}/vouchers")).ReadEnvelopeAsync()).Data;
        page.GetProperty("totalCount").GetInt32().Should().Be(1);
        var use = page.GetProperty("items")[0];
        use.Str("code").Should().Be(voucher.Code);
        use.GetProperty("amount").GetInt64().Should().Be(20_000);

        // Not a member (no CRM customer), no permission, a page size out of range
        var plain = await factory.CreateUserAsync();
        (await crm.Client.GetAsync($"/api/admin/crm/customers/{plain.Id}/vouchers")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await member.Client.GetAsync($"/api/admin/crm/customers/{member.Id}/vouchers")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await crm.Client.GetAsync($"/api/admin/crm/customers/{member.Id}/vouchers?pageSize=1000")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
