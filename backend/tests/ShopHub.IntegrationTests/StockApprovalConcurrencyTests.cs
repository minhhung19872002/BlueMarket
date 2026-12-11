using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Phase 17 item 14 (UC23–UC25): approving a stock document moves stock, cost and debt once — whatever runs at the same time.
/// Documents without a partner (bán lẻ, khách trả lẻ) or with a zero total post no debt row, so nothing else stopped a second approval.
/// </summary>
[Collection(ApiCollection.Name)]
public class StockApprovalConcurrencyTests(ApiFactory factory)
{
    private async Task<(HttpClient Client, string Base, Guid Sku, Guid Supplier)> ShopAsync(int stock)
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Hộp mứt Tết", "Đèn Bàn", 120_000, stock, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });
        var b = $"/api/seller/shops/{store.ShopId}";
        var supplier = (await (await user.Client.PostAsJsonAsync($"{b}/partners", new { name = "NCC Mứt Tết", type = "Supplier" })).ReadEnvelopeAsync<Guid>()).Data;
        return (user.Client, b, store.Skus["Hộp mứt Tết"], supplier);
    }

    private static async Task<Guid> DocumentAsync(HttpClient c, string b, object body)
    {
        var res = await c.PostAsJsonAsync($"{b}/stock-documents", body);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.ReadEnvelopeAsync<Guid>()).Data;
    }

    private Task<(int Stock, decimal AverageCost)> SkuAsync(Guid id) => factory.WithDbAsync(db =>
        db.Skus.AsNoTracking().Where(s => s.Id == id).Select(s => new ValueTuple<int, decimal>(s.Stock, s.AverageCost)).SingleAsync());

    private static async Task<HttpResponseMessage[]> ApproveThriceAsync(HttpClient c, string b, Guid id)
    {
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => c.PostAsync($"{b}/stock-documents/{id}/approve", null)));
        results.Should().OnlyContain(r => (int)r.StatusCode < 500, "không lỗi máy chủ");
        results.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        return results;
    }

    [Fact]
    public async Task A_retail_sale_approved_three_times_at_once_takes_the_stock_once()
    {
        var (c, b, sku, _) = await ShopAsync(stock: 10);
        var sale = await DocumentAsync(c, b, new { kind = "SalesInvoice", lines = new[] { new { skuId = sku, quantity = 2, unitPrice = 120_000L } } });

        await ApproveThriceAsync(c, b, sale);

        (await SkuAsync(sku)).Stock.Should().Be(8);
    }

    [Fact]
    public async Task A_customer_return_without_a_partner_approved_three_times_at_once_puts_the_goods_back_once()
    {
        var (c, b, sku, _) = await ShopAsync(stock: 10);
        var sale = await DocumentAsync(c, b, new { kind = "SalesInvoice", lines = new[] { new { skuId = sku, quantity = 4, unitPrice = 120_000L } } });
        (await c.PostAsync($"{b}/stock-documents/{sale}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var back = await DocumentAsync(c, b, new
        {
            kind = "CustomerReturn", sourceDocumentId = sale, lines = new[] { new { skuId = sku, quantity = 3, unitPrice = 120_000L } },
        });

        await ApproveThriceAsync(c, b, back);

        (await SkuAsync(sku)).Stock.Should().Be(9);
    }

    [Fact]
    public async Task A_receipt_with_a_zero_total_approved_three_times_at_once_adds_the_stock_once()
    {
        var (c, b, sku, supplier) = await ShopAsync(stock: 0);
        var gift = await DocumentAsync(c, b, new { kind = "Receipt", partnerId = supplier, lines = new[] { new { skuId = sku, quantity = 5, unitPrice = 0L } } });

        await ApproveThriceAsync(c, b, gift);

        (await SkuAsync(sku)).Stock.Should().Be(5);
    }

    [Fact]
    public async Task Receipts_of_one_sku_approved_at_once_weigh_the_average_cost_over_all_of_them()
    {
        var (c, b, sku, supplier) = await ShopAsync(stock: 0);
        var ids = new List<Guid>();
        foreach (var price in new[] { 100_000L, 200_000L, 300_000L })
            ids.Add(await DocumentAsync(c, b, new { kind = "Receipt", partnerId = supplier, lines = new[] { new { skuId = sku, quantity = 10, unitPrice = price } } }));

        var results = await Task.WhenAll(ids.Select(id => c.PostAsync($"{b}/stock-documents/{id}/approve", null)));

        results.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        var (stock, average) = await SkuAsync(sku);
        stock.Should().Be(30);
        average.Should().Be(200_000m);
    }

    [Fact]
    public async Task The_average_cost_keeps_the_part_of_a_dong_a_receipt_divides_into()
    {
        // 3 hộp for 100.000 đ: each costs 33.333,3333 đ — rounding to whole đồng lost 1 đ of stock value per receipt
        var (c, b, sku, supplier) = await ShopAsync(stock: 0);
        var receipt = await DocumentAsync(c, b, new { kind = "Receipt", partnerId = supplier, lines = new[] { new { skuId = sku, quantity = 3, unitPrice = 33_334L, discountAmount = 2L } } });
        (await c.PostAsync($"{b}/stock-documents/{receipt}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var (stock, average) = await SkuAsync(sku);
        stock.Should().Be(3);
        (average * 3).Should().BeApproximately(100_000m, 0.001m);
    }
}
