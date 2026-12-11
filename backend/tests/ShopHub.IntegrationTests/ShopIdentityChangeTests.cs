using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Phase 17 item 5 (UC08): what a shop edits about itself is live at once; its legal name and tax code change only after an
/// operator approves the request, and two shops cannot end up with the same tax code.
/// </summary>
[Collection(ApiCollection.Name)]
public class ShopIdentityChangeTests(ApiFactory factory)
{
    private static string NewTaxCode() => string.Concat(Enumerable.Range(0, 10).Select(_ => Random.Shared.Next(10)));

    /// <summary>A shop with an approved legal identity and a manager account.</summary>
    private async Task<(TestStore Store, TestUser Manager, string TaxCode)> ShopAsync()
    {
        var store = await factory.CreateStoreAsync("79");
        var manager = await factory.CreateUserAsync();
        var taxCode = NewTaxCode();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, manager.Id, ShopStaffRole.Manager, ShopPermissions.All));
            var kyc = new ShopKyc(store.ShopId);
            kyc.RecordByOperator("Công ty TNHH Thử Ban Đầu", taxCode, Guid.Empty, DateTimeOffset.UtcNow);
            db.ShopKycs.Add(kyc);
            return await db.SaveChangesAsync();
        });
        return (store, manager, taxCode);
    }

    [Fact]
    public async Task The_shops_own_description_is_live_at_once_and_stays_active()
    {
        var (store, manager, _) = await ShopAsync();
        (await manager.Client.PutAsJsonAsync($"/api/seller/shops/{store.ShopId}/profile", new { description = "Đặc sản Tết ba miền" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var slug = await factory.WithDbAsync(db => db.Shops.Where(s => s.Id == store.ShopId).Select(s => s.Slug).SingleAsync());
        var page = (await (await factory.CreateClient().GetAsync($"/api/shops/{slug}")).ReadEnvelopeAsync()).Data;
        page.Str("description").Should().Be("Đặc sản Tết ba miền");
        (await factory.WithDbAsync(db => db.Shops.Where(s => s.Id == store.ShopId).Select(s => s.Status).SingleAsync())).Should().Be(ShopStatus.Active);
    }

    [Fact]
    public async Task A_new_legal_name_and_tax_code_wait_for_an_operator_who_approves_or_rejects_them()
    {
        var (store, manager, oldTax) = await ShopAsync();
        var reviewer = await factory.CreateUserAsync(Permissions.ShopReview, Permissions.ShopView);
        var newTax = NewTaxCode();

        var asked = await manager.Client.PutAsJsonAsync($"/api/seller/shops/{store.ShopId}/legal-identity",
            new { legalName = "Công ty Cổ phần Thử Mới", taxCode = newTax });
        asked.StatusCode.Should().Be(HttpStatusCode.OK, await asked.Content.ReadAsStringAsync());

        // Until approved, the shop's legal identity is still the old one; the operator sees both
        var mine = (await (await manager.Client.GetAsync($"/api/seller/shops/{store.ShopId}/legal-identity")).ReadEnvelopeAsync()).Data;
        mine.Str("taxCode").Should().Be(oldTax);
        mine.Str("pendingTaxCode").Should().Be(newTax);
        var detail = (await (await reviewer.Client.GetAsync($"/api/admin/shops/{store.ShopId}")).ReadEnvelopeAsync()).Data.GetProperty("kyc");
        detail.Str("taxCode").Should().Be(oldTax);
        detail.Str("pendingLegalName").Should().Be("Công ty Cổ phần Thử Mới");

        // Rejected: nothing changes, the shop reads the reason
        (await reviewer.Client.PostAsJsonAsync($"/api/admin/shops/{store.ShopId}/legal-identity/review", new { approve = false, reason = "MST không khớp GPKD" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        mine = (await (await manager.Client.GetAsync($"/api/seller/shops/{store.ShopId}/legal-identity")).ReadEnvelopeAsync()).Data;
        mine.Str("taxCode").Should().Be(oldTax);
        mine.Str("rejectReason").Should().Be("MST không khớp GPKD");
        mine.GetProperty("pendingTaxCode").ValueKind.Should().Be(System.Text.Json.JsonValueKind.Null);

        // Asked again and approved: the new identity applies
        (await manager.Client.PutAsJsonAsync($"/api/seller/shops/{store.ShopId}/legal-identity", new { legalName = "Công ty Cổ phần Thử Mới", taxCode = newTax }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await reviewer.Client.PostAsJsonAsync($"/api/admin/shops/{store.ShopId}/legal-identity/review", new { approve = true }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var kyc = await factory.WithDbAsync(db => db.ShopKycs.SingleAsync(k => k.ShopId == store.ShopId));
        (kyc.LegalName, kyc.TaxCode, kyc.PendingTaxCode, kyc.IdentityChangeRequestedAt).Should().Be(("Công ty Cổ phần Thử Mới", newTax, (string?)null, (DateTimeOffset?)null));

        // Nothing left to review
        (await reviewer.Client.PostAsJsonAsync($"/api/admin/shops/{store.ShopId}/legal-identity/review", new { approve = true }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Three_shops_asking_for_one_tax_code_at_once_only_one_is_approved()
    {
        var shops = new List<(TestStore Store, TestUser Manager, string TaxCode)>();
        for (var i = 0; i < 3; i++) shops.Add(await ShopAsync());
        var reviewer = await factory.CreateUserAsync(Permissions.ShopReview, Permissions.ShopView);
        var wanted = NewTaxCode();
        foreach (var (store, manager, _) in shops)
            (await manager.Client.PutAsJsonAsync($"/api/seller/shops/{store.ShopId}/legal-identity", new { legalName = $"Công ty {store.Marker}", taxCode = wanted }))
                .StatusCode.Should().Be(HttpStatusCode.OK);

        var results = await Task.WhenAll(shops.Select(s =>
            reviewer.Client.PostAsJsonAsync($"/api/admin/shops/{s.Store.ShopId}/legal-identity/review", new { approve = true })));

        results.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        results.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(2);
        (await factory.WithDbAsync(db => db.ShopKycs.CountAsync(k => k.TaxCode == wanted))).Should().Be(1);
    }
}
