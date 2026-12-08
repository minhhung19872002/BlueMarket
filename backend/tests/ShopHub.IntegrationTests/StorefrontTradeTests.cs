using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC28: bộ lọc "Hàng Việt Nam" (facet + filter); UC31: mã hàng, Hàng Việt Nam, bảo hành on the product page.</summary>
[Collection(ApiCollection.Name)]
public class StorefrontTradeTests(ApiFactory factory)
{
    [Fact]
    public async Task Buyers_filter_vietnamese_goods_and_see_the_warranty()
    {
        var store = await factory.CreateStoreAsync("01", products:
        [
            new("Bánh Chưng Tết", "Đèn Bàn", 80_000, 10, "Việt Nam"),
            new("Đèn Nhập Khẩu", "Đèn Bàn", 90_000, 10, "Trung Quốc"),
        ]);
        var vn = store.Products["Bánh Chưng Tết"];
        await factory.WithDbAsync(db => db.Products.Where(p => p.Id == vn).ExecuteUpdateAsync(s => s
            .SetProperty(p => p.IsVietnamese, true).SetProperty(p => p.WarrantyMonths, 12).SetProperty(p => p.WarrantyNote, "Đổi mới 7 ngày")));
        // The SQL update bypassed EF; resync the search index like a product save does
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ISearchIndexer>().SyncProductsAsync([vn], CancellationToken.None);
        await factory.DispatchOutboxAsync();
        var client = factory.CreateClient();

        var all = (await (await client.GetAsync($"/api/search/products?shopId={store.ShopId}")).ReadEnvelopeAsync()).Data;
        all.GetProperty("items").GetArrayLength().Should().Be(2);
        all.GetProperty("facets").GetProperty("services").EnumerateArray()
            .Should().Contain(f => f.GetProperty("value").GetString() == "vietnam" && f.GetProperty("count").GetInt32() == 1);

        var onlyVn = (await (await client.GetAsync($"/api/search/products?shopId={store.ShopId}&vietnam=true")).ReadEnvelopeAsync()).Data;
        onlyVn.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).Should().Equal(vn);

        var page = (await (await client.GetAsync($"/api/products/{vn}")).ReadEnvelopeAsync()).Data.GetProperty("trade");
        page.GetProperty("isVietnamese").GetBoolean().Should().BeTrue();
        page.GetProperty("warrantyMonths").GetInt32().Should().Be(12);
        page.Str("warrantyNote").Should().Be("Đổi mới 7 ngày");
    }
}
