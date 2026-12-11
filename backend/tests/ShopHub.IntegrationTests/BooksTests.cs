using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Common;
using ShopHub.Application.Security;
using ShopHub.Domain.Books;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC20–UC27: the shop's books — stock documents with approval, cash vouchers, debts, XNT, staff revenue, market orders copied in.</summary>
[Collection(ApiCollection.Name)]
public class BooksTests(ApiFactory factory)
{
    private static readonly string Today = VietnamTime.Today(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd");
    private static readonly string MonthAgo = VietnamTime.Today(DateTimeOffset.UtcNow).AddDays(-30).ToString("yyyy-MM-dd");

    private async Task<(TestUser User, TestStore Store, string Base)> SellerAsync(int stock = 5)
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Giỏ quà Tết", "Đèn Bàn", 300_000, stock, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            await db.SaveChangesAsync();
        });
        return (user, store, $"/api/seller/shops/{store.ShopId}");
    }

    private static async Task<Guid> PartnerAsync(HttpClient c, string b, string name, string type) =>
        (await (await c.PostAsJsonAsync($"{b}/partners", new { name, type })).ReadEnvelopeAsync<Guid>()).Data;

    private static async Task<Guid> DocumentAsync(HttpClient c, string b, object body)
    {
        var res = await c.PostAsJsonAsync($"{b}/stock-documents", body);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.ReadEnvelopeAsync<Guid>()).Data;
    }

    private Task<Domain.Catalog.Sku> SkuAsync(Guid id) => factory.WithDbAsync(db => db.Skus.AsNoTracking().SingleAsync(s => s.Id == id));

    [Fact]
    public async Task Receipt_and_sale_move_stock_cost_and_debt_only_when_approved()
    {
        var (user, store, b) = await SellerAsync(stock: 5);
        var c = user.Client;
        var sku = store.Skus["Giỏ quà Tết"];
        var supplier = await PartnerAsync(c, b, "Công ty Bánh kẹo Hải Hà", "Supplier");
        var customer = await PartnerAsync(c, b, "Công đoàn cơ sở Nhà máy A", "Customer");

        // Receipt: 10 × 200.000, discount 100.000, VAT 10% → net cost 190.000 / unit, total 2.090.000
        var receipt = await DocumentAsync(c, b, new
        {
            kind = "Receipt", partnerId = supplier, note = "Nhập hàng Tết",
            lines = new[] { new { skuId = sku, quantity = 10, unitPrice = 200_000L, discountAmount = 100_000L, vatRateBp = 1000 } },
        });
        var doc = (await (await c.GetAsync($"{b}/stock-documents/{receipt}")).ReadEnvelopeAsync()).Data;
        doc.Str("number").Should().MatchRegex(@"^PN\d{4}-0001$");
        doc.GetProperty("total").GetInt64().Should().Be(2_090_000);
        doc.Str("status").Should().Be("Pending");
        (await SkuAsync(sku)).Stock.Should().Be(5, "a pending receipt does not move stock");

        // A receipt needs a supplier; a customer is refused on a receipt
        (await c.PostAsJsonAsync($"{b}/stock-documents", new
        {
            kind = "Receipt", partnerId = customer, lines = new[] { new { skuId = sku, quantity = 1, unitPrice = 1L } },
        })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await c.PostAsync($"{b}/stock-documents/{receipt}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var s = await SkuAsync(sku);
        s.Stock.Should().Be(15);
        // (5 × 0 + 10 × 190.000) / 15 — the opening stock had no cost
        s.AverageCost.Should().Be(126_666.6667m, "4 decimals (Phase 17 item 14)");
        (await c.PutAsJsonAsync($"{b}/stock-documents/{receipt}", new { kind = "Receipt", partnerId = supplier, lines = new[] { new { skuId = sku, quantity = 1, unitPrice = 1L } } }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict, "approved documents are frozen");
        (await c.DeleteAsync($"{b}/stock-documents/{receipt}")).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Sale above what is available is refused at approval and nothing moves
        var tooMuch = await DocumentAsync(c, b, new { kind = "SalesInvoice", partnerId = customer, lines = new[] { new { skuId = sku, quantity = 99, unitPrice = 300_000L } } });
        var refused = await c.PostAsync($"{b}/stock-documents/{tooMuch}/approve", null);
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await SkuAsync(sku)).Stock.Should().Be(15);

        var sale = await DocumentAsync(c, b, new { kind = "SalesInvoice", partnerId = customer, lines = new[] { new { skuId = sku, quantity = 4, unitPrice = 300_000L } } });
        (await c.PostAsync($"{b}/stock-documents/{sale}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SkuAsync(sku)).Stock.Should().Be(11);
        var saleDoc = (await (await c.GetAsync($"{b}/stock-documents/{sale}")).ReadEnvelopeAsync()).Data;
        saleDoc.GetProperty("lines")[0].GetProperty("unitCost").GetDecimal().Should().Be(126_666.6667m);

        // Cash: the customer pays 500.000, the shop pays the supplier 1.000.000
        var receiptCash = (await (await c.PostAsJsonAsync($"{b}/cash-vouchers", new
        {
            kind = "Receipt", partnerId = customer, reason = "Thu tiền hàng", amount = 500_000L, method = "Cash", sourceRef = saleDoc.Str("number"),
        })).ReadEnvelopeAsync<Guid>()).Data;
        var payment = (await (await c.PostAsJsonAsync($"{b}/cash-vouchers", new
        {
            kind = "Payment", partnerId = supplier, reason = "Trả tiền hàng", amount = 1_000_000L, method = "BankTransfer",
        })).ReadEnvelopeAsync<Guid>()).Data;
        foreach (var id in new[] { receiptCash, payment })
            (await c.PostAsync($"{b}/cash-vouchers/{id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsync($"{b}/cash-vouchers/{payment}/approve", null)).StatusCode.Should().Be(HttpStatusCode.Conflict, "approved once");
        var print = await c.GetAsync($"{b}/cash-vouchers/{payment}/print");
        print.StatusCode.Should().Be(HttpStatusCode.OK);
        (await print.Content.ReadAsByteArrayAsync()).Take(4).Should().Equal("%PDF"u8.ToArray());

        var stats = (await (await c.GetAsync($"{b}/cash-vouchers/stats?from={MonthAgo}&to={Today}")).ReadEnvelopeAsync()).Data;
        stats.GetProperty("totalReceipts").GetInt64().Should().Be(500_000);
        stats.GetProperty("totalPayments").GetInt64().Should().Be(1_000_000);

        // Debts: customer owes 1.200.000 − 500.000; the shop owes the supplier 2.090.000 − 1.000.000
        var debtRes = await c.GetAsync($"{b}/books/debts?from={Today}&to={Today}");
        debtRes.StatusCode.Should().Be(HttpStatusCode.OK, await debtRes.Content.ReadAsStringAsync());
        var debts = (await debtRes.ReadEnvelopeAsync()).Data;
        var rows = debts.GetProperty("rows").GetProperty("items").EnumerateArray().ToDictionary(r => r.Str("name"), r => r.GetProperty("closing").GetInt64());
        rows["Công đoàn cơ sở Nhà máy A"].Should().Be(700_000);
        rows["Công ty Bánh kẹo Hải Hà"].Should().Be(-1_090_000);
        debts.GetProperty("totalReceivable").GetInt64().Should().Be(700_000);
        debts.GetProperty("totalPayable").GetInt64().Should().Be(1_090_000);
        var ledger = (await (await c.GetAsync($"{b}/books/debts/{customer}?from={Today}&to={Today}")).ReadEnvelopeAsync()).Data;
        ledger.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("balance").GetInt64()).Should().Equal(1_200_000, 700_000);
        (await c.GetAsync($"{b}/books/debts/export?from={Today}&to={Today}")).StatusCode.Should().Be(HttpStatusCode.OK);

        // XNT: in 10 (receipt), out 4 (sale); the opening 5 came from the fixture's seed
        var xnt = (await (await c.GetAsync($"{b}/books/xnt?from={Today}&to={Today}&grouping=Supplier")).ReadEnvelopeAsync()).Data;
        var row = xnt.GetProperty("rows").GetProperty("items")[0];
        row.Str("name").Should().Be("Công ty Bánh kẹo Hải Hà");
        row.GetProperty("openingQty").GetInt64().Should().Be(5);
        row.GetProperty("inQty").GetInt64().Should().Be(10);
        row.GetProperty("outQty").GetInt64().Should().Be(4);
        row.GetProperty("closingQty").GetInt64().Should().Be(11);
        (await c.GetAsync($"{b}/books/xnt/export?from={Today}&to={Today}&format=Pdf")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Staff revenue: the sale (net of VAT, none here) counted for the staff who wrote it
        var staff = (await (await c.GetAsync($"{b}/books/staff-revenue?from={Today}&to={Today}")).ReadEnvelopeAsync()).Data;
        staff.GetProperty("rows")[0].GetProperty("net").GetInt64().Should().Be(1_200_000);
        // UC27 "doanh thu theo biểu đồ": the shop's total per bucket, every staff included (L227)
        staff.GetProperty("series").EnumerateArray().Sum(p => p.GetProperty("total").GetInt64()).Should().Be(1_200_000);

        // Q19: a partner with documents cannot be deleted
        (await c.PostAsJsonAsync($"{b}/partners/delete", new { ids = new[] { supplier } })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Printouts and the export
        (await c.GetAsync($"{b}/stock-documents/{receipt}/print")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetAsync($"{b}/stock-documents/export?kind=Receipt")).StatusCode.Should().Be(HttpStatusCode.OK);

        // Several kinds filtered by the server, so the page and its total agree ("Phiếu trả hàng" shows two kinds)
        var both = (await (await c.GetAsync($"{b}/stock-documents?kinds=Receipt&kinds=CustomerReturn")).ReadEnvelopeAsync()).Data;
        both.GetProperty("totalCount").GetInt32().Should().Be(1);
        both.GetProperty("items").EnumerateArray().Select(r => r.Str("kind")).Should().Equal("Receipt");
        (await (await c.GetAsync($"{b}/stock-documents?kinds=SalesInvoice&kinds=Receipt")).ReadEnvelopeAsync()).Data
            .GetProperty("totalCount").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task Barcode_labels_need_a_code_and_other_shops_see_nothing()
    {
        var (user, store, b) = await SellerAsync();
        var sku = store.Skus["Giỏ quà Tết"];
        await factory.WithDbAsync(db => db.Skus.Where(x => x.Id == sku).ExecuteUpdateAsync(u => u.SetProperty(x => x.SellerSku, "GQT-01")));
        var supplier = await PartnerAsync(user.Client, b, "NCC Tết", "Supplier");
        var doc = await DocumentAsync(user.Client, b, new { kind = "Receipt", partnerId = supplier, lines = new[] { new { skuId = sku, quantity = 3, unitPrice = 1000L } } });
        var labels = await user.Client.GetAsync($"{b}/stock-documents/{doc}/labels");
        labels.StatusCode.Should().Be(HttpStatusCode.OK, await labels.Content.ReadAsStringAsync());
        System.Text.Encoding.ASCII.GetString((await labels.Content.ReadAsByteArrayAsync())[..5]).Should().Be("%PDF-");

        var (other, _, otherBase) = await SellerAsync();
        (await other.Client.GetAsync($"{b}/stock-documents/{doc}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await other.Client.GetAsync($"{otherBase}/stock-documents/{doc}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        // A SKU of another shop cannot go on this shop's document
        (await other.Client.PostAsJsonAsync($"{otherBase}/stock-documents", new
        {
            kind = "SalesInvoice", lines = new[] { new { skuId = sku, quantity = 1, unitPrice = 1L } },
        })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Labels_of_a_sku_code_with_diacritics_print_it_without_them_and_a_code_that_cannot_be_printed_is_named()
    {
        // Phase 17 item 18: Code 128 takes ASCII only — "Bánh-Pía-đỏ" was a 500
        var (user, store, b) = await SellerAsync();
        var sku = store.Skus["Giỏ quà Tết"];
        await factory.WithDbAsync(db => db.Skus.Where(x => x.Id == sku).ExecuteUpdateAsync(u => u.SetProperty(x => x.SellerSku, "Bánh-Pía-đỏ")));
        var supplier = await PartnerAsync(user.Client, b, "NCC Bánh pía", "Supplier");
        var doc = await DocumentAsync(user.Client, b, new { kind = "Receipt", partnerId = supplier, lines = new[] { new { skuId = sku, quantity = 2, unitPrice = 1000L } } });

        var labels = await user.Client.GetAsync($"{b}/stock-documents/{doc}/labels");
        labels.StatusCode.Should().Be(HttpStatusCode.OK, await labels.Content.ReadAsStringAsync());
        labels.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        var pdf = await labels.Content.ReadAsByteArrayAsync();
        System.Text.Encoding.ASCII.GetString(pdf[..5]).Should().Be("%PDF-");
        // Scanning the printed label (the code without diacritics) finds the goods again
        var found = (await (await user.Client.GetAsync($"{b}/stock-documents/skus?q=Banh-Pia-do")).ReadEnvelopeAsync()).Data;
        found.EnumerateArray().Select(x => x.GetProperty("skuId").GetGuid()).Should().Contain(sku);

        // Left with a character Code 128 has no bars for: refused by name, not a server error
        await factory.WithDbAsync(db => db.Skus.Where(x => x.Id == sku).ExecuteUpdateAsync(u => u.SetProperty(x => x.SellerSku, "QUÀ★01")));
        var odd = await DocumentAsync(user.Client, b, new { kind = "Receipt", partnerId = supplier, lines = new[] { new { skuId = sku, quantity = 1, unitPrice = 1000L } } });
        var refused = await user.Client.GetAsync($"{b}/stock-documents/{odd}/labels");
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("Giỏ quà Tết");
    }

    [Fact]
    public async Task Confirmed_market_order_becomes_an_approved_online_sales_invoice()
    {
        var (user, store, b) = await SellerAsync(stock: 10);
        var buyer = await factory.CreateUserAsync();
        var addressId = await factory.AddAddressAsync(buyer.Id, "01");
        var sku = store.Skus["Giỏ quà Tết"];
        (await buyer.Client.PostAsJsonAsync("/api/cart/items", new { skuId = sku, quantity = 2 })).EnsureSuccessStatusCode();
        var request = new
        {
            addressId,
            shops = new[] { new { shopId = store.ShopId, voucherCode = (string?)null, carrierCode = (string?)null, note = (string?)null } },
            platformVoucherCode = (string?)null, freeshipVoucherCode = (string?)null, useCoins = false, paymentMethod = "Cod",
        };
        var quote = (await (await buyer.Client.PostAsJsonAsync("/api/checkout/quote", request)).ReadEnvelopeAsync()).Data;
        var msg = new HttpRequestMessage(HttpMethod.Post, "/api/checkout")
        {
            Content = JsonContent.Create(new { checkout = request, expectedGrandTotal = quote.GetProperty("grandTotal").GetInt64() }),
        };
        msg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var placed = (await (await buyer.Client.SendAsync(msg)).ReadEnvelopeAsync()).Data.GetProperty("orders")[0];
        var orderId = Guid.Parse(placed.Str("id"));
        var stockBefore = (await SkuAsync(sku)).Stock;

        var prepare = await user.Client.PostAsJsonAsync($"{b}/orders/prepare", new { orderIds = new[] { orderId }, pickupMethod = "Pickup", pickupSlot = "08:00 - 12:00" });
        (await prepare.ReadEnvelopeAsync()).Data[0].GetProperty("ok").GetBoolean().Should().BeTrue(await prepare.Content.ReadAsStringAsync());

        var list = (await (await user.Client.GetAsync($"{b}/stock-documents?online=true")).ReadEnvelopeAsync()).Data.GetProperty("items");
        list.GetArrayLength().Should().Be(1);
        var row = list[0];
        row.Str("number").Should().Be("PX" + placed.Str("code"));
        row.Str("status").Should().Be("Approved");
        row.Str("orderCode").Should().Be(placed.Str("code"));
        row.GetProperty("total").GetInt64().Should().Be(600_000);
        (await SkuAsync(sku)).Stock.Should().Be(stockBefore, "the order flow moves the stock, not the copy");
        (await user.Client.PutAsJsonAsync($"{b}/stock-documents/{row.Str("id")}", new
        {
            kind = "SalesInvoice", lines = new[] { new { skuId = sku, quantity = 1, unitPrice = 1L } },
        })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var warnings = (await (await user.Client.GetAsync($"{b}/books/order-warnings")).ReadEnvelopeAsync()).Data;
        warnings.GetProperty("counts").ValueKind.Should().Be(JsonValueKind.Object);

        // Phase 17 item 13 (UC22 vs UC24): a market buyer is not a partner — the online copy writes no debt
        (await factory.WithDbAsync(db => db.DebtEntries.CountAsync(d => d.ShopId == store.ShopId))).Should().Be(0);
    }

    [Fact]
    public async Task A_retail_sale_writes_no_debt_a_sale_to_a_partner_does()
    {
        // Phase 17 item 13: UC22 công nợ follows partners only — bán lẻ (no partner) moves stock but no debt; bán sỉ for a customer does
        var (user, store, b) = await SellerAsync(stock: 10);
        var c = user.Client;
        var sku = store.Skus["Giỏ quà Tết"];
        var customer = await PartnerAsync(c, b, "Công đoàn cơ sở Nhà máy B", "Customer");

        var retail = await DocumentAsync(c, b, new { kind = "SalesInvoice", lines = new[] { new { skuId = sku, quantity = 2, unitPrice = 300_000L } } });
        var wholesale = await DocumentAsync(c, b, new { kind = "SalesInvoice", partnerId = customer, lines = new[] { new { skuId = sku, quantity = 3, unitPrice = 280_000L } } });
        foreach (var id in new[] { retail, wholesale })
            (await c.PostAsync($"{b}/stock-documents/{id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await SkuAsync(sku)).Stock.Should().Be(5);
        var debts = await factory.WithDbAsync(db => db.DebtEntries.Where(d => d.ShopId == store.ShopId).Select(d => new { d.SourceId, d.PartnerId, d.Amount }).ToListAsync());
        debts.Should().ContainSingle();
        debts[0].SourceId.Should().Be(wholesale);
        debts[0].PartnerId.Should().Be(customer);
        debts[0].Amount.Should().Be(840_000);
        var summary = (await (await c.GetAsync($"{b}/books/debts?from={MonthAgo}&to={Today}")).ReadEnvelopeAsync()).Data.GetProperty("rows").GetProperty("items");
        summary.GetArrayLength().Should().Be(1);
        summary[0].GetProperty("id").GetGuid().Should().Be(customer);
    }
}
