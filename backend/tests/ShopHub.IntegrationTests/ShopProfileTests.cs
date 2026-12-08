using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;
using SkiaSharp;

namespace ShopHub.IntegrationTests;

/// <summary>UC08: the shop's rich-text introduction (sanitised) and footer image reach the buyer's shop page.</summary>
[Collection(ApiCollection.Name)]
public class ShopProfileTests(ApiFactory factory)
{
    private static async Task<string> UploadShopImageAsync(HttpClient client)
    {
        using var bmp = new SKBitmap(1200, 300);
        using (var canvas = new SKCanvas(bmp)) canvas.Clear(new SKColor(200, 30, 30));
        using var img = SKImage.FromBitmap(bmp);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(img.Encode(SKEncodedImageFormat.Png, 90).ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(file, "file", "chan-trang.png");
        var res = await client.PostAsync("/api/media/shop", form);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return (await res.ReadEnvelopeAsync()).Data.Str("id");
    }

    [Fact]
    public async Task Introduction_is_sanitised_and_the_footer_image_shows_on_the_shop_page()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Mứt Tết", "Đèn Bàn", 50_000, 5, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            await db.SaveChangesAsync();
        });
        var footer = await UploadShopImageAsync(user.Client);
        (await user.Client.PutAsJsonAsync($"/api/seller/shops/{store.ShopId}/profile", new
        {
            description = "Đặc sản ba miền",
            introHtml = "<h2>Về chúng tôi</h2><p><b>30 năm</b> làm mứt</p><script>alert(1)</script><img src=x onerror=alert(2)>",
            footerAssetId = footer,
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        var slug = await factory.WithDbAsync(db => db.Shops.Where(s => s.Id == store.ShopId).Select(s => s.Slug).SingleAsync());
        var page = (await (await factory.CreateClient().GetAsync($"/api/shops/{slug}")).ReadEnvelopeAsync()).Data;
        var intro = page.Str("introHtml");
        intro.Should().Contain("<b>30 năm</b>").And.NotContain("<script").And.NotContain("onerror");
        page.Str("footerImageUrl").Should().NotBeNullOrEmpty();

        // Saving the short description alone keeps the introduction and the footer
        (await user.Client.PutAsJsonAsync($"/api/seller/shops/{store.ShopId}/profile", new { description = "Mới" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var shop = await factory.WithDbAsync(db => db.Shops.SingleAsync(s => s.Id == store.ShopId));
        shop.IntroHtml.Should().Be(intro);
        shop.FooterImageUrl.Should().NotBeNull();
        (await user.Client.PutAsJsonAsync($"/api/seller/shops/{store.ShopId}/profile", new { description = "Mới", removeFooter = true }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.WithDbAsync(db => db.Shops.Where(s => s.Id == store.ShopId).Select(s => s.FooterImageUrl).SingleAsync())).Should().BeNull();
    }
}
