using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Catalog;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;
using SkiaSharp;

namespace ShopHub.IntegrationTests;

/// <summary>UC09: product code, "Hàng Việt Nam", unit / shelf from the shop's lists, barcode, automatic SKU codes, QR codes.</summary>
[Collection(ApiCollection.Name)]
public class ProductTradeTests(ApiFactory factory)
{
    private static async Task<string> UploadSquareAsync(HttpClient client)
    {
        using var bmp = new SKBitmap(400, 400);
        using (var canvas = new SKCanvas(bmp)) canvas.Clear(new SKColor((byte)Random.Shared.Next(256), 120, 60));
        using var img = SKImage.FromBitmap(bmp);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(img.Encode(SKEncodedImageFormat.Png, 90).ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", "sp.png");
        var res = await client.PostAsync("/api/media/product", form);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.ReadEnvelopeAsync()).Data.Str("id");
    }

    private async Task<object> InputAsync(HttpClient client, object? trade, string[] sizes, string? barcode = null)
    {
        var (leaf, attrs) = await factory.WithDbAsync(async db =>
        {
            var id = await db.Categories.Where(c => c.Name == "Áo thun" && c.Level == 3).Select(c => c.Id).SingleAsync();
            return (id, await db.CategoryAttributes.Where(a => a.CategoryId == id).ToDictionaryAsync(a => a.Name, a => a.Id));
        });
        return new
        {
            categoryId = leaf, brandId = (Guid?)null, name = "Áo Thun Công Đoàn", description = "<p>Áo</p>", condition = "New",
            weightG = 300, lengthMm = 300, widthMm = 200, heightMm = 30, isPreorder = false, preorderDays = 0,
            attributes = new[]
            {
                new { attributeId = attrs["Xuất xứ"], values = new[] { "Việt Nam" } },
                new { attributeId = attrs["Chất liệu"], values = new[] { "Cotton" } },
            },
            media = new[] { new { assetId = await UploadSquareAsync(client), optionValue = (string?)null } },
            tiers = new object[] { new { name = "Size", options = sizes.Select(s => new { value = s, imageAssetId = (Guid?)null }) } },
            skus = sizes.Select(s => new { option1 = s, option2 = (string?)null, sellerSku = (string?)null, price = 99000L, originalPrice = 120000L,
                stock = 5, weightG = (int?)null, barcode }).ToArray(),
            trade,
        };
    }

    [Fact]
    public async Task Trade_fields_auto_codes_and_qr_codes()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Mứt Gừng", "Đèn Bàn", 50_000, 5, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        (Guid unit, Guid shelf, Guid otherShopUnit) = await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            var u = new ShopMasterItem(store.ShopId, MasterDataKind.Unit);
            u.Update("CAI", "Cái", null, null, null, null, null, null, true, 0);
            var s = new ShopMasterItem(store.ShopId, MasterDataKind.Shelf);
            s.Update("K01", "Kệ 1", null, null, null, null, null, "Lối 1", true, 0);
            var foreign = new ShopMasterItem(Guid.NewGuid(), MasterDataKind.Unit);
            foreign.Update("HOP", "Hộp", null, null, null, null, null, null, true, 0);
            db.AddRange(u, s, foreign);
            await db.SaveChangesAsync();
            return (u.Id, s.Id, foreign.Id);
        });
        var basePath = $"/api/seller/shops/{store.ShopId}/products";

        // A product saved without trade fields still gets a code and the Việt Nam flag from its Xuất xứ attribute
        var plainId = (await (await user.Client.PostAsJsonAsync(basePath, await InputAsync(user.Client, null, ["M"]))).ReadEnvelopeAsync<Guid>()).Data;
        var plain = await factory.WithDbAsync(db => db.Products.SingleAsync(p => p.Id == plainId));
        plain.Code.Should().StartWith("SP");
        plain.IsVietnamese.Should().BeTrue();

        var code = $"AT{Random.Shared.Next(100000, 999999)}";
        var trade = new { code, isVietnamese = true, unitItemId = unit, shelfItemId = shelf, minStock = 3, warrantyMonths = 6, warrantyNote = "Đổi size 7 ngày" };
        var res = await user.Client.PostAsJsonAsync(basePath, await InputAsync(user.Client, trade, ["S", "M"], barcode: ""));
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var id = (await res.ReadEnvelopeAsync<Guid>()).Data;
        var detail = (await (await user.Client.GetAsync($"{basePath}/{id}")).ReadEnvelopeAsync()).Data;
        detail.GetProperty("trade").Str("code").Should().Be(code);
        detail.GetProperty("trade").GetProperty("minStock").GetInt32().Should().Be(3);
        detail.GetProperty("skus").EnumerateArray().Select(s => s.Str("sellerSku")).Should().BeEquivalentTo($"{code}-01", $"{code}-02");

        // Same code twice in one shop, a unit from another shop → refused
        (await user.Client.PostAsJsonAsync(basePath, await InputAsync(user.Client, trade, ["L"]))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var foreignTrade = new { code = (string?)null, isVietnamese = false, unitItemId = otherShopUnit, shelfItemId = (Guid?)null,
            minStock = (int?)null, warrantyMonths = (int?)null, warrantyNote = (string?)null };
        (await user.Client.PostAsJsonAsync(basePath, await InputAsync(user.Client, foreignTrade, ["L"]))).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Barcode is kept when an edit leaves it out, set when given
        (await user.Client.PutAsJsonAsync($"{basePath}/{id}", new { input = await InputAsync(user.Client, trade, ["S", "M"], barcode: "8931234567890") }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await user.Client.PutAsJsonAsync($"{basePath}/{id}", new { input = await InputAsync(user.Client, trade, ["S", "M"]) }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.WithDbAsync(db => db.Skus.Where(s => s.ProductId == id && s.IsActive).Select(s => s.Barcode).ToListAsync()))
            .Should().OnlyContain(b => b == "8931234567890");

        // QR: PNG for one, PDF sheet for several; another shop's product is not found
        var png = await user.Client.GetAsync($"{basePath}/{id}/qr");
        png.StatusCode.Should().Be(HttpStatusCode.OK);
        png.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        (await png.Content.ReadAsByteArrayAsync())[..4].Should().Equal(0x89, (byte)'P', (byte)'N', (byte)'G');
        var pdf = await user.Client.PostAsJsonAsync($"{basePath}/qr-sheet", new { productIds = new[] { id, plainId, store.Products["Mứt Gừng"] } });
        pdf.StatusCode.Should().Be(HttpStatusCode.OK, await pdf.Content.ReadAsStringAsync());
        System.Text.Encoding.ASCII.GetString((await pdf.Content.ReadAsByteArrayAsync())[..4]).Should().Be("%PDF");
        var other = await factory.CreateStoreAsync("01", products: [new("Bánh", "Đèn Bàn", 10_000, 1, "Việt Nam")]);
        (await user.Client.PostAsJsonAsync($"{basePath}/qr-sheet", new { productIds = new[] { other.Products["Bánh"] } }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
