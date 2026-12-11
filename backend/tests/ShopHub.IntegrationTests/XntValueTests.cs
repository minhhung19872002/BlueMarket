using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Common;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Phase 17 item 19 (UC26 báo cáo xuất nhập tồn): values are what the documents of the period really moved — a month bought at
/// 100.000 đ stays at 100.000 đ after the next month's goods at 200.000 đ change the average — and they agree with an independent
/// query over the approved documents.
/// </summary>
[Collection(ApiCollection.Name)]
public class XntValueTests(ApiFactory factory)
{
    [Fact]
    public async Task Two_months_bought_at_different_prices_keep_each_months_own_values()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Hộp mứt gừng", "Đèn Bàn", 300_000, 0, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });
        var c = user.Client;
        var b = $"/api/seller/shops/{store.ShopId}";
        var sku = store.Skus["Hộp mứt gừng"];
        var supplier = (await (await c.PostAsJsonAsync($"{b}/partners", new { name = "NCC Mứt gừng", type = "Supplier" })).ReadEnvelopeAsync<Guid>()).Data;
        async Task<Guid> ApprovedAsync(object body)
        {
            var id = (await (await c.PostAsJsonAsync($"{b}/stock-documents", body)).ReadEnvelopeAsync<Guid>()).Data;
            var res = await c.PostAsync($"{b}/stock-documents/{id}/approve", null);
            res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
            return id;
        }

        var today = VietnamTime.Today(DateTimeOffset.UtcNow);
        var thisMonth = new DateOnly(today.Year, today.Month, 1);
        var lastMonth = thisMonth.AddMonths(-1);
        var lastMonthDay = lastMonth.AddDays(14);

        // Last month: 10 at 100.000 (approved then — its document and its stock movement are dated back)
        var first = await ApprovedAsync(new { kind = "Receipt", partnerId = supplier, lines = new[] { new { skuId = sku, quantity = 10, unitPrice = 100_000L } } });
        var then = VietnamTime.StartOf(lastMonthDay).AddHours(10);
        await factory.WithDbAsync(async db =>
        {
            await db.StockDocuments.Where(d => d.Id == first).ExecuteUpdateAsync(u => u.SetProperty(d => d.DocumentDate, lastMonthDay).SetProperty(d => d.ApprovedAt, then));
            return await db.InventoryMovements.Where(m => m.RefId == first).ExecuteUpdateAsync(u => u.SetProperty(m => m.OccurredAt, then));
        });
        // This month: 10 at 200.000 (average 150.000), then 5 sold
        await ApprovedAsync(new { kind = "Receipt", partnerId = supplier, lines = new[] { new { skuId = sku, quantity = 10, unitPrice = 200_000L } } });
        await ApprovedAsync(new { kind = "SalesInvoice", lines = new[] { new { skuId = sku, quantity = 5, unitPrice = 300_000L } } });

        async Task<JsonElement> XntAsync(DateOnly from, DateOnly to) =>
            (await (await c.GetAsync($"{b}/books/xnt?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}")).ReadEnvelopeAsync()).Data.GetProperty("totals");
        static long[] Row(JsonElement r) => new[] { "openingQty", "openingValue", "inQty", "inValue", "outQty", "outValue", "closingQty", "closingValue" }
            .Select(k => r.GetProperty(k).GetInt64()).ToArray();

        // Last month keeps its own price — with today's average it read 10 × 150.000
        Row(await XntAsync(lastMonth, thisMonth.AddDays(-1))).Should().Equal(0, 0, 10, 1_000_000, 0, 0, 10, 1_000_000);
        // This month: opens at last month's value, buys at 200.000, sells at the 150.000 average
        var now = Row(await XntAsync(thisMonth, today));
        now.Should().Equal(10, 1_000_000, 10, 2_000_000, 5, 750_000, 15, 2_250_000);

        // Independent check: the approved documents of each period, line by line
        async Task<decimal> DocumentsAsync(string kind, DateOnly from, DateOnly to) => await factory.WithDbAsync(db => db.Database.SqlQuery<decimal>($"""
            SELECT coalesce(sum(l.quantity * l.unit_cost), 0) AS "Value"
            FROM books.stock_document_lines l JOIN books.stock_documents d ON d.id = l.document_id
            WHERE d.shop_id = {store.ShopId} AND d.kind = {kind} AND d.status = 'Approved' AND d.deleted_at IS NULL
              AND d.document_date BETWEEN {from} AND {to}
            """).SingleAsync());
        (await DocumentsAsync("Receipt", lastMonth, thisMonth.AddDays(-1))).Should().Be(1_000_000m);
        (await DocumentsAsync("Receipt", thisMonth, today)).Should().Be(now[3]);
        (await DocumentsAsync("SalesInvoice", thisMonth, today)).Should().Be(now[5]);
    }

    [Fact]
    public async Task A_sku_bought_from_two_suppliers_is_split_between_them_by_their_own_documents()
    {
        // Phase 17 item 20: the whole SKU went to the supplier of its latest receipt
        var store = await factory.CreateStoreAsync("79", products: [new("Hộp bánh in", "Đèn Bàn", 200_000, 0, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });
        var c = user.Client;
        var b = $"/api/seller/shops/{store.ShopId}";
        var sku = store.Skus["Hộp bánh in"];
        async Task<Guid> SupplierAsync(string name) => (await (await c.PostAsJsonAsync($"{b}/partners", new { name, type = "Supplier" })).ReadEnvelopeAsync<Guid>()).Data;
        var a = await SupplierAsync("NCC Bánh in An Phú");
        var bb = await SupplierAsync("NCC Bánh in Bảo Long");
        async Task ApproveAsync(object body)
        {
            var id = (await (await c.PostAsJsonAsync($"{b}/stock-documents", body)).ReadEnvelopeAsync<Guid>()).Data;
            (await c.PostAsync($"{b}/stock-documents/{id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        }
        await ApproveAsync(new { kind = "Receipt", partnerId = a, lines = new[] { new { skuId = sku, quantity = 10, unitPrice = 100_000L } } });
        await ApproveAsync(new { kind = "Receipt", partnerId = bb, lines = new[] { new { skuId = sku, quantity = 5, unitPrice = 120_000L } } });
        await ApproveAsync(new { kind = "SalesInvoice", lines = new[] { new { skuId = sku, quantity = 3, unitPrice = 200_000L } } });
        var today = VietnamTime.Today(DateTimeOffset.UtcNow);

        var data = (await (await c.GetAsync($"{b}/books/xnt?from={today.AddDays(-1):yyyy-MM-dd}&to={today:yyyy-MM-dd}&grouping=Supplier")).ReadEnvelopeAsync()).Data;
        var rows = data.GetProperty("rows").GetProperty("items").EnumerateArray().ToDictionary(r => r.Str("name"));
        rows.Keys.Should().BeEquivalentTo("NCC Bánh in An Phú", "NCC Bánh in Bảo Long");
        var ra = rows["NCC Bánh in An Phú"];
        var rb = rows["NCC Bánh in Bảo Long"];
        // Each supplier's receipt is its own; the 3 sold are shared 10 : 5 at the average cost (1.600.000 / 15)
        (ra.GetProperty("inQty").GetInt64(), ra.GetProperty("inValue").GetInt64()).Should().Be((10L, 1_000_000L));
        (rb.GetProperty("inQty").GetInt64(), rb.GetProperty("inValue").GetInt64()).Should().Be((5L, 600_000L));
        (ra.GetProperty("outQty").GetInt64(), rb.GetProperty("outQty").GetInt64()).Should().Be((2L, 1L));
        (ra.GetProperty("closingQty").GetInt64(), rb.GetProperty("closingQty").GetInt64()).Should().Be((8L, 4L));
        // The supplier split adds up to the plain report
        var total = data.GetProperty("totals");
        var plain = (await (await c.GetAsync($"{b}/books/xnt?from={today.AddDays(-1):yyyy-MM-dd}&to={today:yyyy-MM-dd}")).ReadEnvelopeAsync()).Data.GetProperty("totals");
        foreach (var k in new[] { "inQty", "inValue", "outQty", "outValue", "closingQty", "closingValue" })
            total.GetProperty(k).GetInt64().Should().Be(plain.GetProperty(k).GetInt64(), k);
        plain.GetProperty("outValue").GetInt64().Should().Be(320_000);
    }

    [Fact]
    public async Task The_excel_file_by_category_and_by_product_holds_the_rows_and_the_totals_of_the_screen()
    {
        // Phase 17 item 21: the export was only checked for a 200, never opened
        var store = await factory.CreateStoreAsync("79", products:
        [
            new("Đèn lồng đỏ", "Đèn Bàn", 120_000, 0, "Việt Nam"),
            new("Bình trà men lam", "Bình Giữ Nhiệt", 250_000, 0, "Việt Nam"),
        ]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });
        var c = user.Client;
        var b = $"/api/seller/shops/{store.ShopId}";
        var lamp = store.Skus["Đèn lồng đỏ"];
        var pot = store.Skus["Bình trà men lam"];
        var supplier = (await (await c.PostAsJsonAsync($"{b}/partners", new { name = "NCC Quà Tết", type = "Supplier" })).ReadEnvelopeAsync<Guid>()).Data;
        async Task ApproveAsync(object body)
        {
            var id = (await (await c.PostAsJsonAsync($"{b}/stock-documents", body)).ReadEnvelopeAsync<Guid>()).Data;
            (await c.PostAsync($"{b}/stock-documents/{id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        }
        await ApproveAsync(new { kind = "Receipt", partnerId = supplier, lines = new[]
        {
            new { skuId = lamp, quantity = 6, unitPrice = 50_000L }, new { skuId = pot, quantity = 4, unitPrice = 150_000L },
        } });
        await ApproveAsync(new { kind = "SalesInvoice", lines = new[] { new { skuId = lamp, quantity = 2, unitPrice = 120_000L } } });
        var today = VietnamTime.Today(DateTimeOffset.UtcNow);
        var range = $"from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}";

        foreach (var grouping in new[] { "Category", "Product" })
        {
            var screen = (await (await c.GetAsync($"{b}/books/xnt?{range}&grouping={grouping}")).ReadEnvelopeAsync()).Data;
            var rows = screen.GetProperty("rows").GetProperty("items").EnumerateArray().ToList();
            rows.Should().HaveCount(2, grouping);

            var res = await c.GetAsync($"{b}/books/xnt/export?{range}&grouping={grouping}&format=Xlsx");
            res.StatusCode.Should().Be(HttpStatusCode.OK);
            res.Content.Headers.ContentType!.MediaType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
            using var book = new XLWorkbook(await res.Content.ReadAsStreamAsync());
            var sheet = book.Worksheet(1);
            sheet.Cell(1, 1).GetString().Should().Contain(grouping == "Category" ? "loại hàng" : "hàng hoá", "the title names the grouping");
            var cells = sheet.RowsUsed().Select(r => Enumerable.Range(1, 10).Select(i => r.Cell(i).GetString()).ToArray()).ToList();
            foreach (var row in rows)
            {
                var line = cells.Single(x => x[1] == row.Str("name"));
                new[] { "openingQty", "openingValue", "inQty", "inValue", "outQty", "outValue", "closingQty", "closingValue" }
                    .Select(k => row.GetProperty(k).GetInt64().ToString()).Should().Equal(line.Skip(2), $"{grouping} {row.Str("name")}");
            }
            var total = cells.Single(x => x[1] == "Tổng cộng");
            total.Skip(2).Should().Equal("0", "0", "10", "900000", "2", "100000", "8", "800000");
        }
    }
}
