using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC17–UC19 phía cửa hàng: bài tin tức, bài viết hàng hoá (chỉ sản phẩm của shop), bài chân trang của trang shop.</summary>
[Collection(ApiCollection.Name)]
public class SellerPostTests(ApiFactory factory)
{
    private async Task<(TestUser User, TestStore Store)> SellerAsync(params string[] permissions)
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Bánh Chưng Thử", "Đèn Bàn", 50_000, 5, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, permissions.Length == 0 ? ShopPermissions.All : permissions));
            await db.SaveChangesAsync();
        });
        return (user, store);
    }

    private static object Input(string kind, string title, Guid[]? products = null, bool featured = false) => new
    {
        kind, title, slug = (string?)null, coverUrl = (string?)null, summary = "Tóm tắt", contentHtml = "<p>Nội dung <script>alert(1)</script></p>",
        authorName = "Shop", category = (string?)null, tags = new[] { "tet" }, productIds = products ?? [], status = "Published",
        publishAt = (DateTimeOffset?)null, isFeatured = featured, isBanner = featured, sortOrder = 1, metaTitle = (string?)null,
        metaDescription = (string?)null, commentsEnabled = true,
    };

    [Fact]
    public async Task A_shop_writes_its_own_articles_shown_on_its_page()
    {
        var (seller, store) = await SellerAsync();
        var path = $"/api/seller/shops/{store.ShopId}/posts";
        var productId = store.Products["Bánh Chưng Thử"];

        // A product article links the shop's products; the platform's home-page slots are not the shop's to set
        var created = await seller.Client.PostAsJsonAsync(path, Input("ProductArticle", $"Bánh chưng ngày Tết {store.Marker}", [productId], featured: true));
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var id = (await created.ReadEnvelopeAsync<Guid>()).Data;
        var edit = (await (await seller.Client.GetAsync($"{path}/{id}")).ReadEnvelopeAsync()).Data.GetProperty("input");
        edit.GetProperty("isFeatured").GetBoolean().Should().BeFalse();
        edit.Str("contentHtml").Should().NotContain("<script");
        edit.GetProperty("productIds").EnumerateArray().Select(x => x.GetGuid()).Should().Equal(productId);

        // Another shop's product cannot be linked
        var other = await factory.CreateStoreAsync("01", products: [new("Giỏ Quà Khác", "Đèn Bàn", 90_000, 5, "Việt Nam")]);
        (await seller.Client.PostAsJsonAsync(path, Input("ProductArticle", "Sai", [other.Products["Giỏ Quà Khác"]])))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await seller.Client.PostAsJsonAsync(path, Input("Footer", $"Chính sách đổi trả {store.Marker}"))).EnsureSuccessStatusCode();

        // Market: the shop's articles (tab Tin tức) and footer pages
        var anon = factory.CreateClient();
        var news = (await (await anon.GetAsync($"/api/posts?shopId={store.ShopId}")).ReadEnvelopeAsync()).Data;
        news.GetProperty("items").EnumerateArray().Select(p => p.Str("title")).Should().Equal($"Bánh chưng ngày Tết {store.Marker}");
        var footer = (await (await anon.GetAsync($"/api/posts?shopId={store.ShopId}&kind=Footer")).ReadEnvelopeAsync()).Data;
        footer.GetProperty("items").GetArrayLength().Should().Be(1);
        // The platform's footer stays the platform's
        (await (await anon.GetAsync("/api/posts/footer")).Content.ReadAsStringAsync()).Should().NotContain(store.Marker);

        var list = (await (await seller.Client.GetAsync($"{path}?kind=Footer")).ReadEnvelopeAsync()).Data;
        list.GetProperty("totalCount").GetInt32().Should().Be(1);

        (await seller.Client.DeleteAsync($"{path}/{id}")).EnsureSuccessStatusCode();
        (await (await anon.GetAsync($"/api/posts?shopId={store.ShopId}")).Content.ReadAsStringAsync()).Should().NotContain("Bánh chưng ngày Tết");
    }

    [Theory]
    [InlineData("News")]
    [InlineData("ProductArticle")]
    [InlineData("Footer")]
    public async Task Each_kind_of_shop_article_is_edited_and_found_without_diacritics(string kind)
    {
        // Phase 17 item 10: UC17 / UC18 / UC19 "Sửa" and "Tìm kiếm" on the seller side
        var (seller, store) = await SellerAsync();
        var path = $"/api/seller/shops/{store.ShopId}/posts";
        var products = kind == "ProductArticle" ? new[] { store.Products["Bánh Chưng Thử"] } : null;
        var id = (await (await seller.Client.PostAsJsonAsync(path, Input(kind, $"Bài nháp {store.Marker}", products))).ReadEnvelopeAsync<Guid>()).Data;
        await seller.Client.PostAsJsonAsync(path, Input(kind, $"Bài khác {store.Marker}", products));

        var put = await seller.Client.PutAsJsonAsync($"{path}/{id}", Input(kind, $"Chương trình Tết Đoàn Viên {store.Marker}", products));
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        var edit = (await (await seller.Client.GetAsync($"{path}/{id}")).ReadEnvelopeAsync()).Data.GetProperty("input");
        edit.Str("title").Should().Be($"Chương trình Tết Đoàn Viên {store.Marker}");

        var found = (await (await seller.Client.GetAsync($"{path}?kind={kind}&q={Uri.EscapeDataString("chuong trinh tet doan vien")}")).ReadEnvelopeAsync()).Data;
        found.GetProperty("items").EnumerateArray().Select(p => p.Str("id")).Should().Equal(id.ToString());
        var all = (await (await seller.Client.GetAsync($"{path}?kind={kind}")).ReadEnvelopeAsync()).Data;
        all.GetProperty("totalCount").GetInt32().Should().Be(2);
    }

    [Fact]
    public async Task Other_shops_and_staff_without_marketing_get_not_found()
    {
        var (seller, store) = await SellerAsync();
        var id = (await (await seller.Client.PostAsJsonAsync($"/api/seller/shops/{store.ShopId}/posts", Input("News", "Tin riêng")))
            .ReadEnvelopeAsync<Guid>()).Data;

        var (stranger, strangerStore) = await SellerAsync();
        (await stranger.Client.GetAsync($"/api/seller/shops/{store.ShopId}/posts/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await stranger.Client.GetAsync($"/api/seller/shops/{strangerStore.ShopId}/posts/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await stranger.Client.DeleteAsync($"/api/seller/shops/{strangerStore.ShopId}/posts/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Staff of the same shop without the marketing permission
        var warehouse = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, warehouse.Id, ShopStaffRole.Warehouse, [ShopPermissions.ProductView, ShopPermissions.InventoryManage]));
            await db.SaveChangesAsync();
        });
        var forbidden = await warehouse.Client.GetAsync($"/api/seller/shops/{store.ShopId}/posts");
        forbidden.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);
    }
}
