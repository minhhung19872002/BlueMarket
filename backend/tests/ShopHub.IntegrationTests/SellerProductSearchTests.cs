using System.Net;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>Phase 17 item 7 (UC09 "Tìm kiếm" of the seller's goods): searched in SQL, without diacritics, only in the shop's own goods.</summary>
[Collection(ApiCollection.Name)]
public class SellerProductSearchTests(ApiFactory factory)
{
    [Fact]
    public async Task The_seller_finds_goods_by_name_without_diacritics_and_by_sku_in_their_shop_only()
    {
        var mine = await factory.CreateStoreAsync("79", products: [new("Áo Thun Cổ Tròn", "Áo thun", 120_000, 10, "Việt Nam"), new("Mứt Gừng Đà Lạt", "Đèn Bàn", 60_000, 5, "Việt Nam")]);
        var other = await factory.CreateStoreAsync("79", products: [new("Áo Thun Cổ Tròn", "Áo thun", 120_000, 10, "Việt Nam")]);
        var manager = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(mine.ShopId, manager.Id, ShopStaffRole.Manager, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });

        async Task<List<string>> Find(string q)
        {
            var res = await manager.Client.GetAsync($"/api/seller/shops/{mine.ShopId}/products?tab=All&pageSize=50&q={Uri.EscapeDataString(q)}");
            res.StatusCode.Should().Be(HttpStatusCode.OK);
            return (await res.ReadEnvelopeAsync()).Data.GetProperty("items").EnumerateArray().Select(p => p.Str("id")).ToList();
        }

        var shirt = mine.Products["Áo Thun Cổ Tròn"].ToString();
        (await Find("ao thun co tron")).Should().BeEquivalentTo([shirt], "tìm không dấu, chỉ trong hàng của shop mình");
        (await Find("MUT GUNG")).Should().BeEquivalentTo([mine.Products["Mứt Gừng Đà Lạt"].ToString()]);
        (await Find("khong co hang nay")).Should().BeEmpty();
        // The seller's own SKU code finds the product too
        var code = $"SKU-{mine.Marker}".ToUpperInvariant();
        await factory.WithDbAsync(db => db.Skus.Where(s => s.Id == mine.Skus["Áo Thun Cổ Tròn"])
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.SellerSku, code)));
        (await Find(code.ToLowerInvariant())).Should().BeEquivalentTo([shirt]);
        other.ShopId.Should().NotBe(mine.ShopId);
    }
}
