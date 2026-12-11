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
    public async Task The_cover_image_a_shop_chooses_is_the_one_its_public_page_shows()
    {
        // Phase 17 item 6 (UC08 "Chọn ảnh đầu trang")
        var store = await factory.CreateStoreAsync("79");
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });
        var cover = await UploadShopImageAsync(user.Client);
        (await user.Client.PutAsJsonAsync($"/api/seller/shops/{store.ShopId}/profile", new { description = "Có ảnh bìa", coverAssetId = cover }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var (slug, stored) = await factory.WithDbAsync(async db =>
        {
            var s = await db.Shops.SingleAsync(x => x.Id == store.ShopId);
            return (s.Slug, s.CoverUrl);
        });
        stored.Should().NotBeNullOrEmpty().And.EndWith("_1200.webp", "ảnh bìa dùng bản lớn 1200 px");
        var page = (await (await factory.CreateClient().GetAsync($"/api/shops/{slug}")).ReadEnvelopeAsync()).Data;
        page.Str("coverUrl").Should().Be(stored);

        // Saving without a new cover keeps it
        (await user.Client.PutAsJsonAsync($"/api/seller/shops/{store.ShopId}/profile", new { description = "Sửa mô tả" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.WithDbAsync(db => db.Shops.Where(s => s.Id == store.ShopId).Select(s => s.CoverUrl).SingleAsync())).Should().Be(stored);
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

    [Fact]
    public async Task Shop_owner_edits_their_own_name_avatar_and_phone_with_the_account_endpoints()
    {
        // UC08 (Phase 15): the seller app's "Thông tin tài khoản" reuses /api/account/* — a shop owner is an ordinary account
        var store = await factory.CreateStoreAsync("79");
        var owner = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            var row = await db.ShopStaff.SingleAsync(s => s.ShopId == store.ShopId && s.Role == ShopStaffRole.Owner);
            db.ShopStaff.Remove(row);
            db.ShopStaff.Add(new ShopStaff(store.ShopId, owner.Id, ShopStaffRole.Owner, ShopPermissions.All));
            return await db.SaveChangesAsync();
        });

        (await owner.Client.PutAsJsonAsync("/api/account/profile", new { fullName = "Chủ Shop Đã Sửa", gender = "Male", dateOfBirth = (string?)null }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        using (var bmp = new SKBitmap(300, 300))
        {
            using (var canvas = new SKCanvas(bmp)) canvas.Clear(new SKColor(30, 120, 200));
            using var img = SKImage.FromBitmap(bmp);
            using var form = new MultipartFormDataContent();
            var file = new ByteArrayContent(img.Encode(SKEncodedImageFormat.Png, 90).ToArray());
            file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(file, "file", "anh-dai-dien.png");
            var asset = (await (await owner.Client.PostAsync("/api/media/avatar", form)).ReadEnvelopeAsync()).Data.Str("id");
            (await owner.Client.PutAsJsonAsync("/api/account/avatar", new { assetId = asset })).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // A new phone needs the code texted to that number; a wrong code changes nothing
        var newPhone = ApiFactory.NewPhone();
        (await owner.Client.PostAsJsonAsync("/api/account/contact/otp", new { newValue = newPhone })).StatusCode.Should().Be(HttpStatusCode.OK);
        var code = await factory.LatestOtpAsync(newPhone);
        var wrong = code == "000000" ? "111111" : "000000";
        (await owner.Client.PutAsJsonAsync("/api/account/contact", new { newValue = newPhone, code = wrong })).IsSuccessStatusCode.Should().BeFalse();
        (await (await owner.Client.GetAsync("/api/account/me")).ReadEnvelopeAsync()).Data.Str("phone").Should().Be(owner.Phone);
        (await owner.Client.PutAsJsonAsync("/api/account/contact", new { newValue = newPhone, code })).StatusCode.Should().Be(HttpStatusCode.OK);

        var me = (await (await owner.Client.GetAsync("/api/account/me")).ReadEnvelopeAsync()).Data;
        me.Str("fullName").Should().Be("Chủ Shop Đã Sửa");
        me.Str("phone").Should().Be(newPhone);
        me.Str("avatarUrl").Should().EndWith("_600.webp");
        // Still the owner of the shop
        (await (await owner.Client.GetAsync("/api/seller/shops")).ReadEnvelopeAsync()).Data.EnumerateArray()
            .Select(x => x.Str("id")).Should().Contain(store.ShopId.ToString());
    }
}
