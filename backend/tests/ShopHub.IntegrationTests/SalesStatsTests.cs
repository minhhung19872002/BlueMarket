using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Common;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC27 thống kê (Phase 17 items 22–24): doanh số and doanh thu from one source, revenue by the staff who sold.</summary>
[Collection(ApiCollection.Name)]
public class SalesStatsTests(ApiFactory factory)
{
    private sealed record Shop(Guid ShopId, HttpClient Client, string Base, Guid Sku, Guid Customer);

    private async Task<Shop> ShopAsync(string product)
    {
        var store = await factory.CreateStoreAsync("79", products: [new(product, "Đèn Bàn", 200_000, 0, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });
        var b = $"/api/seller/shops/{store.ShopId}";
        var c = user.Client;
        var supplier = (await (await c.PostAsJsonAsync($"{b}/partners", new { name = $"NCC {product}", type = "Supplier" })).ReadEnvelopeAsync<Guid>()).Data;
        var customer = (await (await c.PostAsJsonAsync($"{b}/partners", new { name = $"Khách {product}", type = "Customer" })).ReadEnvelopeAsync<Guid>()).Data;
        var shop = new Shop(store.ShopId, c, b, store.Skus[product], customer);
        await ApproveAsync(shop, new { kind = "Receipt", partnerId = supplier, lines = new[] { new { skuId = shop.Sku, quantity = 50, unitPrice = 100_000L } } });
        return shop;
    }

    private static async Task<Guid> ApproveAsync(Shop s, object body, HttpClient? as_ = null)
    {
        var c = as_ ?? s.Client;
        var created = await c.PostAsJsonAsync($"{s.Base}/stock-documents", body);
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var id = (await created.ReadEnvelopeAsync<Guid>()).Data;
        var res = await c.PostAsync($"{s.Base}/stock-documents/{id}/approve", null);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return id;
    }

    private static string Today => VietnamTime.Today(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd");

    [Fact]
    public async Task Doanh_so_and_doanh_thu_come_from_the_same_documents_and_match_an_independent_query()
    {
        var s = await ShopAsync("Giỏ quà Tết lộc");
        // Two counter sales (3 + 2 units, VAT 10% on the second), one customer return of 1 unit
        var sale = await ApproveAsync(s, new { kind = "SalesInvoice", partnerId = s.Customer, lines = new[] { new { skuId = s.Sku, quantity = 3, unitPrice = 200_000L } } });
        await ApproveAsync(s, new { kind = "SalesInvoice", lines = new[] { new { skuId = s.Sku, quantity = 2, unitPrice = 200_000L, vatRateBp = 1000 } } });
        await ApproveAsync(s, new { kind = "CustomerReturn", partnerId = s.Customer, sourceDocumentId = sale, lines = new[] { new { skuId = s.Sku, quantity = 1, unitPrice = 200_000L } } });

        var data = (await (await s.Client.GetAsync($"{s.Base}/books/staff-revenue?from={Today}&to={Today}&granularity=Day")).ReadEnvelopeAsync()).Data;
        var point = data.GetProperty("series").EnumerateArray().Single();
        var shown = (Invoices: point.GetProperty("invoices").GetInt64(), Units: point.GetProperty("units").GetInt64(), Revenue: point.GetProperty("total").GetInt64());
        shown.Should().Be((2L, 4L, 800_000L), "doanh số = 2 phiếu bán, 5 − 1 = 4 đơn vị; doanh thu = 1.000.000 − 200.000, chưa VAT");

        var check = await factory.WithDbAsync(db => db.Database.SqlQuery<Check>($"""
            SELECT count(DISTINCT d.id) FILTER (WHERE d.kind = 'SalesInvoice') AS invoices,
                   coalesce(sum(CASE WHEN d.kind = 'SalesInvoice' THEN l.quantity ELSE -l.quantity END), 0)::bigint AS units
            FROM books.stock_documents d JOIN books.stock_document_lines l ON l.document_id = d.id
            WHERE d.shop_id = {s.ShopId} AND d.status = 'Approved' AND d.deleted_at IS NULL AND d.kind IN ('SalesInvoice', 'CustomerReturn')
            """).SingleAsync());
        var money = await factory.WithDbAsync(db => db.Database.SqlQuery<long>($"""
            SELECT coalesce(sum(CASE WHEN kind = 'SalesInvoice' THEN 1 ELSE -1 END * (total - vat_total)), 0)::bigint AS "Value"
            FROM books.stock_documents
            WHERE shop_id = {s.ShopId} AND status = 'Approved' AND deleted_at IS NULL AND kind IN ('SalesInvoice', 'CustomerReturn')
            """).SingleAsync());
        shown.Should().Be((check.Invoices, check.Units, money));
        data.GetProperty("rows").EnumerateArray().Sum(r => r.GetProperty("net").GetInt64()).Should().Be(money, "the staff table adds up to the same revenue");
    }

    private sealed record Check(long Invoices, long Units);

    [Fact]
    public async Task The_seller_is_chosen_on_the_invoice_and_a_return_counts_against_the_seller_of_the_sale()
    {
        // Phase 17 item 23: the document always went to whoever typed it, and a return entered by someone else hit that person
        var s = await ShopAsync("Hộp trà sen Tây Hồ");
        var seller = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(s.ShopId, seller.Id, ShopStaffRole.CustomerService, [ShopPermissions.OrderView]));
            return await db.SaveChangesAsync();
        });
        var names = (await (await s.Client.GetAsync($"{s.Base}/stock-documents/sellers")).ReadEnvelopeAsync()).Data.EnumerateArray()
            .Select(x => x.Str("userId")).ToList();
        names.Should().Contain(seller.Id.ToString(), "the picker lists the shop's staff");

        var sale = await ApproveAsync(s, new { kind = "SalesInvoice", partnerId = s.Customer, staffId = seller.Id,
            lines = new[] { new { skuId = s.Sku, quantity = 3, unitPrice = 200_000L } } });
        // The manager enters the return without choosing anyone — and even naming himself
        var back = await ApproveAsync(s, new { kind = "CustomerReturn", partnerId = s.Customer, sourceDocumentId = sale,
            lines = new[] { new { skuId = s.Sku, quantity = 1, unitPrice = 200_000L } } });
        (await factory.WithDbAsync(db => db.StockDocuments.Where(d => d.Id == back).Select(d => d.StaffId).SingleAsync())).Should().Be(seller.Id);

        var rows = (await (await s.Client.GetAsync($"{s.Base}/books/staff-revenue?from={Today}&to={Today}")).ReadEnvelopeAsync()).Data
            .GetProperty("rows").EnumerateArray().ToList();
        var row = rows.Should().ContainSingle(r => r.Str("staffId") == seller.Id.ToString()).Subject;
        (row.GetProperty("revenue").GetInt64(), row.GetProperty("returns").GetInt64(), row.GetProperty("net").GetInt64())
            .Should().Be((600_000L, 200_000L, 400_000L));
        rows.Should().HaveCount(1, "nobody else sold or took a return");

        // A staff id outside the shop is refused
        var stranger = await factory.CreateUserAsync();
        (await s.Client.PostAsJsonAsync($"{s.Base}/stock-documents", new { kind = "SalesInvoice", staffId = stranger.Id,
            lines = new[] { new { skuId = s.Sku, quantity = 1, unitPrice = 200_000L } } })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
