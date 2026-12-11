using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Phase 17 items 15–16 (UC25 trả hàng): a return names the approved document it returns from (khách trả ← phiếu xuất bán, trả NCC ←
/// phiếu nhập), takes back at most what that document moved less what earlier returns took, keeps the partner of that document and
/// keeps the link when it is edited. Approving it moves stock and debt the other way.
/// </summary>
[Collection(ApiCollection.Name)]
public class StockReturnTests(ApiFactory factory)
{
    private sealed record Shop(HttpClient Client, string Base, Guid ShopId, Guid Sku, Guid OtherSku, Guid Supplier, Guid Customer);

    private async Task<Shop> ShopAsync(int stock = 20)
    {
        var store = await factory.CreateStoreAsync("79", products:
        [
            new("Bánh pía Sóc Trăng", "Đèn Bàn", 80_000, stock, "Việt Nam"),
            new("Kẹo dừa Bến Tre", "Đèn Bàn", 50_000, stock, "Việt Nam"),
        ]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });
        var b = $"/api/seller/shops/{store.ShopId}";
        async Task<Guid> PartnerAsync(string name, string type) =>
            (await (await user.Client.PostAsJsonAsync($"{b}/partners", new { name, type })).ReadEnvelopeAsync<Guid>()).Data;
        return new Shop(user.Client, b, store.ShopId, store.Skus["Bánh pía Sóc Trăng"], store.Skus["Kẹo dừa Bến Tre"],
            await PartnerAsync("NCC Bánh pía", "Supplier"), await PartnerAsync("CĐCS Nhà máy C", "Customer"));
    }

    private static object Doc(string kind, Guid? partner, Guid? source, params (Guid Sku, int Qty, long Price)[] lines) => new
    {
        kind, partnerId = partner, sourceDocumentId = source,
        lines = lines.Select(l => new { skuId = l.Sku, quantity = l.Qty, unitPrice = l.Price }).ToArray(),
    };

    private static async Task<Guid> CreateAsync(Shop s, object body)
    {
        var res = await s.Client.PostAsJsonAsync($"{s.Base}/stock-documents", body);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.ReadEnvelopeAsync<Guid>()).Data;
    }

    private static async Task<Guid> ApprovedAsync(Shop s, object body)
    {
        var id = await CreateAsync(s, body);
        var res = await s.Client.PostAsync($"{s.Base}/stock-documents/{id}/approve", null);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return id;
    }

    private Task<int> StockAsync(Guid sku) => factory.WithDbAsync(db => db.Skus.Where(x => x.Id == sku).Select(x => x.Stock).SingleAsync());

    private Task<long> DebtAsync(Guid partner) => factory.WithDbAsync(db => db.DebtEntries.Where(d => d.PartnerId == partner).SumAsync(d => d.Amount));

    [Fact]
    public async Task A_supplier_return_takes_the_goods_out_and_lowers_what_the_shop_owes()
    {
        var s = await ShopAsync(stock: 0);
        var receipt = await ApprovedAsync(s, Doc("Receipt", s.Supplier, null, (s.Sku, 10, 60_000)));
        (await DebtAsync(s.Supplier)).Should().Be(-600_000);

        await ApprovedAsync(s, Doc("SupplierReturn", s.Supplier, receipt, (s.Sku, 4, 60_000)));

        (await StockAsync(s.Sku)).Should().Be(6);
        (await DebtAsync(s.Supplier)).Should().Be(-360_000);
    }

    [Fact]
    public async Task A_customer_return_puts_the_goods_back_at_their_cost_and_lowers_what_the_customer_owes()
    {
        var s = await ShopAsync(stock: 20);
        var sale = await ApprovedAsync(s, Doc("SalesInvoice", s.Customer, null, (s.Sku, 5, 80_000)));
        (await DebtAsync(s.Customer)).Should().Be(400_000);

        var back = await ApprovedAsync(s, Doc("CustomerReturn", s.Customer, sale, (s.Sku, 2, 80_000)));

        (await StockAsync(s.Sku)).Should().Be(17);
        (await DebtAsync(s.Customer)).Should().Be(240_000);
        var doc = (await (await s.Client.GetAsync($"{s.Base}/stock-documents/{back}")).ReadEnvelopeAsync()).Data;
        doc.GetProperty("sourceDocumentId").GetGuid().Should().Be(sale);
        doc.Str("sourceNumber").Should().StartWith("PX");
    }

    [Fact]
    public async Task A_return_needs_an_approved_document_of_the_matching_kind_with_the_goods_and_the_partner_of_that_document()
    {
        var s = await ShopAsync(stock: 20);
        var sale = await ApprovedAsync(s, Doc("SalesInvoice", s.Customer, null, (s.Sku, 5, 80_000)));
        var receipt = await ApprovedAsync(s, Doc("Receipt", s.Supplier, null, (s.Sku, 5, 60_000)));
        var pendingSale = await CreateAsync(s, Doc("SalesInvoice", s.Customer, null, (s.Sku, 1, 80_000)));
        var other = await ShopAsync();
        var foreignSale = await ApprovedAsync(other, Doc("SalesInvoice", null, null, (other.Sku, 1, 80_000)));
        async Task<int> TryAsync(object body) => (int)(await s.Client.PostAsJsonAsync($"{s.Base}/stock-documents", body)).StatusCode;

        (await TryAsync(Doc("CustomerReturn", s.Customer, null, (s.Sku, 1, 80_000)))).Should().Be(400, "phiếu gốc bắt buộc");
        (await TryAsync(Doc("SupplierReturn", s.Supplier, null, (s.Sku, 1, 60_000)))).Should().Be(400);
        (await TryAsync(Doc("CustomerReturn", s.Customer, receipt, (s.Sku, 1, 80_000)))).Should().Be(409, "khách trả từ phiếu xuất bán");
        (await TryAsync(Doc("SupplierReturn", s.Supplier, sale, (s.Sku, 1, 60_000)))).Should().Be(409, "trả NCC từ phiếu nhập");
        (await TryAsync(Doc("CustomerReturn", s.Customer, pendingSale, (s.Sku, 1, 80_000)))).Should().Be(409, "phiếu gốc phải đã duyệt");
        (await TryAsync(Doc("CustomerReturn", null, foreignSale, (s.Sku, 1, 80_000)))).Should().Be(404, "phiếu của shop khác");
        (await TryAsync(Doc("CustomerReturn", s.Customer, sale, (s.OtherSku, 1, 50_000)))).Should().Be(409, "hàng không có trong phiếu gốc");
        (await TryAsync(Doc("CustomerReturn", s.Customer, sale, (s.Sku, 6, 80_000)))).Should().Be(409, "trả quá số đã xuất");
        var stranger = (await (await s.Client.PostAsJsonAsync($"{s.Base}/partners", new { name = "Khách khác", type = "Customer" })).ReadEnvelopeAsync<Guid>()).Data;
        (await TryAsync(Doc("CustomerReturn", stranger, sale, (s.Sku, 1, 80_000)))).Should().Be(409, "đối tác phải là đối tác của phiếu gốc");

        // Without a partner the return takes the source document's
        var back = await CreateAsync(s, Doc("CustomerReturn", null, sale, (s.Sku, 1, 80_000)));
        (await (await s.Client.GetAsync($"{s.Base}/stock-documents/{back}")).ReadEnvelopeAsync()).Data.GetProperty("partnerId").GetGuid().Should().Be(s.Customer);
    }

    [Fact]
    public async Task Earlier_returns_count_and_an_edit_keeps_the_link_to_the_source_document()
    {
        var s = await ShopAsync(stock: 20);
        var sale = await ApprovedAsync(s, Doc("SalesInvoice", s.Customer, null, (s.Sku, 5, 80_000)));
        await ApprovedAsync(s, Doc("CustomerReturn", s.Customer, sale, (s.Sku, 2, 80_000)));
        var pending = await CreateAsync(s, Doc("CustomerReturn", s.Customer, sale, (s.Sku, 2, 80_000)));

        // 5 sold − 2 returned − 2 waiting = 1 left
        (await s.Client.PostAsJsonAsync($"{s.Base}/stock-documents", Doc("CustomerReturn", s.Customer, sale, (s.Sku, 2, 80_000))))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        // The waiting return itself may grow to 3, not 4; its own quantity is not counted against it
        (await s.Client.PutAsJsonAsync($"{s.Base}/stock-documents/{pending}", Doc("CustomerReturn", s.Customer, sale, (s.Sku, 4, 80_000))))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
        var edited = await s.Client.PutAsJsonAsync($"{s.Base}/stock-documents/{pending}", Doc("CustomerReturn", s.Customer, sale, (s.Sku, 3, 80_000)));
        edited.StatusCode.Should().Be(HttpStatusCode.OK, await edited.Content.ReadAsStringAsync());
        // An edit without the source is refused, not saved unlinked
        (await s.Client.PutAsJsonAsync($"{s.Base}/stock-documents/{pending}", Doc("CustomerReturn", s.Customer, null, (s.Sku, 1, 80_000))))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var doc = (await (await s.Client.GetAsync($"{s.Base}/stock-documents/{pending}")).ReadEnvelopeAsync()).Data;
        doc.GetProperty("sourceDocumentId").GetGuid().Should().Be(sale);
        doc.GetProperty("lines")[0].GetProperty("quantity").GetInt32().Should().Be(3);
    }

    [Fact]
    public async Task Three_returns_of_one_sale_saved_at_once_take_back_no_more_than_was_sold()
    {
        var s = await ShopAsync(stock: 20);
        var sale = await ApprovedAsync(s, Doc("SalesInvoice", s.Customer, null, (s.Sku, 5, 80_000)));

        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
            s.Client.PostAsJsonAsync($"{s.Base}/stock-documents", Doc("CustomerReturn", s.Customer, sale, (s.Sku, 2, 80_000)))));

        results.Should().OnlyContain(r => (int)r.StatusCode < 500);
        results.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(2);
        (await factory.WithDbAsync(db => db.StockDocuments.Where(d => d.SourceDocumentId == sale).SelectMany(d => d.Lines).SumAsync(l => l.Quantity)))
            .Should().Be(4);
    }
}
