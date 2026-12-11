using System.Net.Http.Json;
using FluentAssertions;
using ShopHub.Domain.Promo;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC35: the voucher hub lists platform and shop vouchers together, searchable by shop name without accents.</summary>
[Collection(ApiCollection.Name)]
public class VoucherHubTests(ApiFactory factory)
{
    [Fact]
    public async Task Hub_lists_platform_and_shop_vouchers_and_searches_by_shop_name()
    {
        var store = await factory.CreateStoreAsync("01", products: [new("Giỏ Quà Tết", "Đèn Bàn", 150_000, 5, "Việt Nam")]);
        var platform = await factory.CreateVoucherAsync(VoucherOwner.Platform, null, VoucherType.Amount, value: 10_000);
        var shopVoucher = await factory.CreateVoucherAsync(VoucherOwner.Shop, store.ShopId, VoucherType.Amount, value: 5_000);
        var client = factory.CreateClient();

        // Each voucher looked up by its own code: the hub keeps 100 rows, and vouchers of other tests may fill them (L254)
        async Task<List<Guid>> IdsAsync(string query) => (await (await client.GetAsync($"/api/vouchers?{query}")).ReadEnvelopeAsync()).Data
            .EnumerateArray().Select(w => w.GetProperty("voucher").GetProperty("id").GetGuid()).ToList();
        (await IdsAsync($"all=true&q={platform.Code}")).Should().Contain(platform.Id);
        (await IdsAsync($"all=true&q={shopVoucher.Code}")).Should().Contain(shopVoucher.Id);
        // Without all=true the list stays the platform's only (ShopHub behaviour)
        (await IdsAsync($"q={platform.Code}")).Should().Contain(platform.Id);
        (await IdsAsync($"q={shopVoucher.Code}")).Should().NotContain(shopVoucher.Id);

        var shopName = await factory.WithDbAsync(db => Task.FromResult(db.Shops.Single(s => s.Id == store.ShopId).Name));
        var found = (await (await client.GetAsync($"/api/vouchers?all=true&q={Uri.EscapeDataString(ShopHub.Application.Common.Slug.Fold(shopName))}"))
            .ReadEnvelopeAsync()).Data.EnumerateArray().ToList();
        found.Should().ContainSingle(w => w.GetProperty("voucher").GetProperty("id").GetGuid() == shopVoucher.Id)
            .Which.Str("shopSlug").Should().NotBeNullOrEmpty();
        found.Select(w => w.GetProperty("voucher").GetProperty("id").GetGuid()).Should().NotContain(platform.Id);
    }
}
