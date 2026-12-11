using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Common;
using ShopHub.Application.Security;
using ShopHub.Domain.Logistics;
using ShopHub.Domain.Sales;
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

    [Fact]
    public async Task Each_order_is_warned_once_under_its_most_urgent_kind_and_every_kind_is_counted_without_a_cap()
    {
        // Phase 17 item 24: an order both unconfirmed and late to ship was listed twice, and every list stopped silently at 200
        var store = await factory.CreateStoreAsync("79", products: [new("Hộp mứt sen", "Đèn Bàn", 100_000, 50, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });
        var buyer = await factory.CreateUserAsync();
        var addressId = await factory.AddAddressAsync(buyer.Id, "01");
        async Task<Guid> PlaceAsync()
        {
            (await buyer.Client.PostAsJsonAsync("/api/cart/items", new { skuId = store.Skus["Hộp mứt sen"], quantity = 1 })).EnsureSuccessStatusCode();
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
            return Guid.Parse((await (await buyer.Client.SendAsync(msg)).ReadEnvelopeAsync()).Data.GetProperty("orders")[0].Str("id"));
        }
        var now = DateTimeOffset.UtcNow;
        var confirm = await PlaceAsync();     // waiting 25 hours: only "quá hạn xác nhận" (2 working days to ship)
        var ship = await PlaceAsync();        // waiting 20 days: unconfirmed AND late to ship → "quá hạn gửi"
        var delivery = await PlaceAsync();    // shipping past the promised day
        var cancel = await PlaceAsync();      // ready, 20 days old, the buyer asks to cancel → "yêu cầu huỷ"
        var complaint = await PlaceAsync();   // delivered, return requested → "khiếu nại"
        await factory.WithDbAsync(async db =>
        {
            async Task SetAsync(Guid id, OrderStatus status, DateTimeOffset created) =>
                await db.Orders.Where(o => o.Id == id).ExecuteUpdateAsync(u => u.SetProperty(o => o.Status, status).SetProperty(o => o.CreatedAt, created)
                    .SetProperty(o => o.PaidAt, (DateTimeOffset?)null));
            await SetAsync(confirm, OrderStatus.PendingConfirmation, now.AddHours(-25));
            await SetAsync(ship, OrderStatus.PendingConfirmation, now.AddDays(-20));
            await SetAsync(delivery, OrderStatus.Shipping, now.AddDays(-5));
            await SetAsync(cancel, OrderStatus.ReadyToShip, now.AddDays(-20));
            await SetAsync(complaint, OrderStatus.Delivered, now.AddDays(-6));
            db.Shipments.Add(new Shipment(delivery, "GHN", $"GHN{Random.Shared.Next(1_000_000, 9_999_999)}", ShipmentDirection.Outbound, 20_000, 0, 300,
                PickupMethod.DropOff, null, now.AddDays(-1), now.AddDays(-4)));
            db.OrderCancelRequests.Add(new OrderCancelRequest(cancel, buyer.Id, "Đặt nhầm địa chỉ", now.AddDays(1), now.AddHours(-2)));
            db.ReturnRequests.Add(new ReturnRequest(complaint, buyer.Id, store.ShopId, $"RT{Random.Shared.Next(1_000_000, 9_999_999)}", ReturnType.RefundOnly,
                ReturnReason.Damaged, "Hộp mứt bị móp méo khi nhận", now.AddDays(2), now.AddHours(-3)));
            return await db.SaveChangesAsync();
        });

        var b = $"/api/seller/shops/{store.ShopId}/books/order-warnings";
        var all = (await (await user.Client.GetAsync(b)).ReadEnvelopeAsync()).Data;
        var counts = all.GetProperty("counts");
        foreach (var k in new[] { "ConfirmOverdue", "ShipOverdue", "DeliveryOverdue", "CancelRequested", "Complaint" })
            counts.GetProperty(k).GetInt32().Should().Be(1, k);
        all.GetProperty("total").GetInt32().Should().Be(5);
        var kinds = all.GetProperty("items").EnumerateArray().ToDictionary(i => Guid.Parse(i.Str("orderId")), i => i.Str("kind"));
        kinds.Should().BeEquivalentTo(new Dictionary<Guid, string>
        {
            [confirm] = "ConfirmOverdue", [ship] = "ShipOverdue", [delivery] = "DeliveryOverdue", [cancel] = "CancelRequested", [complaint] = "Complaint",
        }, "each order once, under its most urgent warning");

        // Paged, not cut: the page holds 2, the total still says 5
        var page = (await (await user.Client.GetAsync($"{b}?page=3&pageSize=2")).ReadEnvelopeAsync()).Data;
        page.GetProperty("total").GetInt32().Should().Be(5);
        page.GetProperty("items").GetArrayLength().Should().Be(1);
        var filtered = (await (await user.Client.GetAsync($"{b}?kind=ShipOverdue")).ReadEnvelopeAsync()).Data;
        filtered.GetProperty("items").EnumerateArray().Select(i => Guid.Parse(i.Str("orderId"))).Should().Equal(ship);
    }
}
