using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.SystemConfig;
using ShopHub.Infrastructure.Commerce;
using ShopHub.Application.Security;
using ShopHub.Domain.Books;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Phase 17 item 17 (UC24 / UC25): once a market order has its phiếu xuất bán copy, every way the sale is undone books an approved
/// reversing copy (TH + code, linked to the PX): cancelled while waiting for pickup, sent back by the carrier, refunded without the
/// goods. Goods that came back reverse the cost of the sale; a refund without the goods lowers revenue only.
/// </summary>
[Collection(ApiCollection.Name)]
public class OnlineBookReversalTests(ApiFactory factory)
{
    private sealed record Placed(TestUser Buyer, Guid ShopId, HttpClient Seller, Guid OrderId, string Code, Guid ItemId);

    private async Task SetParameterAsync(string key, string value)
    {
        await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == key).ExecuteUpdateAsync(u => u.SetProperty(p => p.Value, value)));
        factory.Services.GetRequiredService<ISystemParameters>().Invalidate(key);
    }

    private async Task CarrierStepsAsync(int times, int failPercent = 0)
    {
        var oldFail = await factory.WithDbAsync(db => db.SystemParameters.Where(p => p.Key == ParameterKeys.LogisticsSimFailPercent).Select(p => p.Value).SingleAsync());
        await SetParameterAsync(ParameterKeys.LogisticsSimStepSeconds, "0");
        await SetParameterAsync(ParameterKeys.LogisticsSimFailPercent, failPercent.ToString());
        try
        {
            for (var i = 0; i < times; i++)
            {
                using var scope = factory.Services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<CarrierSimulator>().RunAsync(CancellationToken.None);
            }
        }
        finally
        {
            await SetParameterAsync(ParameterKeys.LogisticsSimStepSeconds, "120");
            await SetParameterAsync(ParameterKeys.LogisticsSimFailPercent, oldFail);
        }
    }

    /// <summary>A COD order of 3 boxes, confirmed by the shop (its PX copy is booked then).</summary>
    private async Task<Placed> ConfirmedAsync()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Hộp trà sen Tây Hồ", "Đèn Bàn", 150_000, 20, "Việt Nam")]);
        var buyer = await factory.CreateUserAsync();
        var addressId = await factory.AddAddressAsync(buyer.Id, "01");
        (await buyer.Client.PostAsJsonAsync("/api/cart/items", new { skuId = store.Skus["Hộp trà sen Tây Hồ"], quantity = 3 })).EnsureSuccessStatusCode();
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
        var order = (await (await buyer.Client.SendAsync(msg)).ReadEnvelopeAsync()).Data.GetProperty("orders")[0];
        var orderId = Guid.Parse(order.Str("id"));
        var staff = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new Domain.Shops.ShopStaff(store.ShopId, staff.Id, Domain.Shops.ShopStaffRole.Manager, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });
        (await staff.Client.PostAsJsonAsync($"/api/seller/shops/{store.ShopId}/orders/prepare",
            new { orderIds = new[] { orderId }, pickupMethod = "DropOff", pickupSlot = (string?)null })).EnsureSuccessStatusCode();
        var itemId = await factory.WithDbAsync(db => db.OrderItems.Where(i => i.OrderId == orderId).Select(i => i.Id).SingleAsync());
        return new Placed(buyer, store.ShopId, staff.Client, orderId, order.Str("code"), itemId);
    }

    private Task<List<StockDocument>> CopiesAsync(Guid orderId) => factory.WithDbAsync(db =>
        db.StockDocuments.AsNoTracking().Include(d => d.Lines).Where(d => d.OrderId == orderId).OrderBy(d => d.CreatedAt).ToListAsync());

    private static StockDocument Reversal(List<StockDocument> copies, StockDocumentKind kind = StockDocumentKind.CustomerReturn)
    {
        copies.Should().HaveCount(2, "phiếu xuất bán và chứng từ đảo");
        var sale = copies.Single(d => d.Kind == StockDocumentKind.SalesInvoice);
        var back = copies.Single(d => d.Kind == kind);
        back.Status.Should().Be(DocumentStatus.Approved);
        back.IsOnline.Should().BeTrue();
        back.SourceDocumentId.Should().Be(sale.Id);
        // UC27 doanh thu nhân viên (Phase 17 item 23): the reversal counts against the staff of the sale, not "Không xác định"
        sale.StaffId.Should().NotBeNull();
        back.StaffId.Should().Be(sale.StaffId);
        return back;
    }

    [Fact]
    public async Task An_order_cancelled_while_waiting_for_pickup_reverses_its_sales_invoice()
    {
        var p = await ConfirmedAsync();
        (await CopiesAsync(p.OrderId)).Should().ContainSingle(d => d.Kind == StockDocumentKind.SalesInvoice);

        var cancel = await p.Seller.PostAsJsonAsync($"/api/seller/shops/{p.ShopId}/orders/{p.OrderId}/cancel", new { reason = "Hết hàng" });
        cancel.StatusCode.Should().Be(HttpStatusCode.OK, await cancel.Content.ReadAsStringAsync());

        var copies = await CopiesAsync(p.OrderId);
        var back = Reversal(copies);
        var sale = copies.Single(d => d.Kind == StockDocumentKind.SalesInvoice);
        back.Number.Should().Be("TH" + p.Code);
        back.Lines.Sum(l => l.Quantity).Should().Be(3);
        back.Total.Should().Be(sale.Total);
        back.Lines.Single().UnitCost.Should().Be(sale.Lines.Single().UnitCost, "hàng chưa đi: giá vốn đảo đúng bằng lúc bán");
    }

    [Fact]
    public async Task A_parcel_the_carrier_brings_back_reverses_the_sales_invoice()
    {
        var p = await ConfirmedAsync();

        await CarrierStepsAsync(6, failPercent: 100);

        (await factory.WithDbAsync(db => db.Orders.Where(o => o.Id == p.OrderId).Select(o => o.Status).SingleAsync()))
            .Should().Be(Domain.Sales.OrderStatus.Returned);
        var back = Reversal(await CopiesAsync(p.OrderId));
        back.Lines.Sum(l => l.Quantity).Should().Be(3);
        // A carrier event delivered twice books nothing more
        await CarrierStepsAsync(2, failPercent: 100);
        (await CopiesAsync(p.OrderId)).Should().HaveCount(2);
    }

    [Fact]
    public async Task A_refund_without_the_goods_lowers_revenue_but_not_the_cost()
    {
        var p = await ConfirmedAsync();
        await CarrierStepsAsync(4);
        (await p.Buyer.Client.PostAsync($"/api/orders/{p.Code}/received", null)).EnsureSuccessStatusCode();
        var evidence = await UploadAsync(p.Buyer.Client);
        var asked = await p.Buyer.Client.PostAsJsonAsync($"/api/orders/{p.Code}/returns", new
        {
            type = "RefundOnly", reason = "Damaged", description = "Hộp trà bị móp, có ảnh đính kèm",
            lines = new[] { new { orderItemId = p.ItemId, quantity = 1 } }, evidenceAssetIds = new[] { evidence },
        });
        asked.StatusCode.Should().Be(HttpStatusCode.OK, await asked.Content.ReadAsStringAsync());
        var returnId = Guid.Parse((await asked.ReadEnvelopeAsync()).Data.Str("id"));

        (await p.Seller.PostAsJsonAsync($"/api/seller/shops/{p.ShopId}/returns/{returnId}/actions", new { action = "Approve" })).EnsureSuccessStatusCode();

        (await factory.WithDbAsync(db => db.ReturnRequests.Where(r => r.Id == returnId).Select(r => r.Status).SingleAsync()))
            .Should().Be(Domain.Sales.ReturnStatus.Refunded);
        var back = Reversal(await CopiesAsync(p.OrderId));
        back.ReturnRequestId.Should().Be(returnId);
        back.Lines.Single().Quantity.Should().Be(1);
        back.Total.Should().BeGreaterThan(0);
        back.Lines.Single().UnitCost.Should().Be(0, "hàng không về kho: giá vốn không đảo");
    }

    private async Task<Guid> UploadAsync(HttpClient client)
    {
        using var form = new MultipartFormDataContent();
        using var bmp = new SkiaSharp.SKBitmap(400, 300);
        using (var canvas = new SkiaSharp.SKCanvas(bmp)) canvas.Clear(new SkiaSharp.SKColor(90, 140, 60));
        using var encoded = bmp.Encode(SkiaSharp.SKEncodedImageFormat.Png, 90);
        var png = new ByteArrayContent(encoded.ToArray());
        png.Headers.ContentType = new("image/png");
        form.Add(png, "file", "evidence.png");
        var res = await client.PostAsync("/api/media/evidence", form);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return Guid.Parse((await res.ReadEnvelopeAsync()).Data.Str("id"));
    }
}
