using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Bodies with missing or null fields must come back as a Vietnamese 4xx, never a 500 (a validator rule running on a
/// null list used to throw).
/// </summary>
[Collection(ApiCollection.Name)]
public class MalformedInputTests(ApiFactory factory)
{
    [Fact]
    public async Task Empty_and_null_bodies_never_cause_a_server_error()
    {
        var store = await factory.CreateStoreAsync(products: [new("Bút Chì", "Đèn Bàn", 10_000, 5, "Việt Nam")]);
        var user = await factory.CreateUserAsync(Permissions.All);
        var shop = store.ShopId;
        var product = store.Products["Bút Chì"];
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new Domain.Shops.ShopStaff(shop, user.Id, Domain.Shops.ShopStaffRole.Manager, ShopPermissions.All));
            await db.SaveChangesAsync();
        });

        (HttpMethod Method, string Path)[] endpoints =
        [
            (HttpMethod.Post, $"/api/seller/shops/{shop}/products"),
            (HttpMethod.Put, $"/api/seller/shops/{shop}/products/{product}"),
            (HttpMethod.Post, "/api/seller/shops"),
            (HttpMethod.Post, $"/api/seller/shops/{shop}/vouchers"),
            (HttpMethod.Post, $"/api/seller/shops/{shop}/orders/prepare"),
            (HttpMethod.Post, "/api/cart/items"),
            (HttpMethod.Post, "/api/cart/items/remove"),
            (HttpMethod.Post, "/api/checkout/quote"),
            (HttpMethod.Post, "/api/checkout"),
            (HttpMethod.Post, "/api/account/addresses"),
            (HttpMethod.Post, "/api/admin/vouchers"),
            (HttpMethod.Post, "/api/admin/categories"),
            (HttpMethod.Post, $"/api/admin/users/{user.Id}/coins"),
            (HttpMethod.Post, "/api/auth/register"),
        ];
        string[] bodies = ["{}", """{"input":{},"version":0}""", """{"checkout":{},"expectedGrandTotal":0}""", "null"];

        var failures = new List<string>();
        foreach (var (method, path) in endpoints)
            foreach (var body in bodies)
            {
                var msg = new HttpRequestMessage(method, path) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
                msg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
                var res = await user.Client.SendAsync(msg);
                if ((int)res.StatusCode >= 500) failures.Add($"{method} {path} {body} → {(int)res.StatusCode}");
            }

        failures.Should().BeEmpty(string.Join(" | ", failures));
    }

    [Fact]
    public async Task A_null_code_with_an_otherwise_valid_body_is_a_400_not_a_500()
    {
        var user = await factory.CreateUserAsync(Permissions.All);
        // A code exists for each target, so the handler would reach the comparison with the (missing) code
        var newcomer = ApiFactory.NewPhone();
        var newContact = ApiFactory.NewPhone();
        (await factory.CreateClient().PostAsJsonAsync("/api/auth/otp/send", new { target = newcomer, purpose = "Register" })).EnsureSuccessStatusCode();
        (await factory.CreateClient().PostAsJsonAsync("/api/auth/otp/send", new { target = user.Phone, purpose = "Login" })).EnsureSuccessStatusCode();
        (await user.Client.PostAsJsonAsync("/api/account/contact/otp", new { newValue = newContact })).EnsureSuccessStatusCode();
        (HttpMethod Method, string Path, string Body, bool Signed)[] cases =
        [
            (HttpMethod.Post, "/api/auth/otp/verify", $$"""{"target":"{{newcomer}}","purpose":"Register","code":null}""", false),
            (HttpMethod.Post, "/api/auth/login-otp", $$"""{"phone":"{{user.Phone}}","code":null}""", false),
            (HttpMethod.Put, "/api/account/contact", $$"""{"newValue":"{{newContact}}","code":null}""", true),
            (HttpMethod.Post, "/api/admin/roles", """{"code":null,"name":"Vai trò thử","description":"x","permissions":[]}""", true),
        ];
        var failures = new List<string>();
        foreach (var (method, path, body, signed) in cases)
        {
            var msg = new HttpRequestMessage(method, path) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
            var res = await (signed ? user.Client : factory.CreateClient()).SendAsync(msg);
            if (res.StatusCode != System.Net.HttpStatusCode.BadRequest) failures.Add($"{method} {path} → {(int)res.StatusCode}");
        }
        failures.Should().BeEmpty(string.Join(" | ", failures));
    }
    // L301 (round F of the deep test): a null inside a list of the body reached code that read every element — a 500 on
    // seven endpoints. One filter answers every endpoint with a 400 naming the list.
    [Fact]
    public async Task A_null_inside_a_list_is_a_400_naming_the_list_on_every_endpoint()
    {
        var store = await factory.CreateStoreAsync(products: [new("Bút Bi", "Đèn Bàn", 10_000, 5, "Việt Nam")]);
        var user = await factory.CreateUserAsync(Permissions.All);
        var shop = store.ShopId;
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new Domain.Shops.ShopStaff(shop, user.Id, Domain.Shops.ShopStaffRole.Manager, ShopPermissions.All));
            await db.SaveChangesAsync();
        });
        var someId = Guid.NewGuid();
        (HttpMethod Method, string Path, string Body, string Field)[] cases =
        [
            (HttpMethod.Put, $"/api/admin/crm/customers/{someId}", """{"statusId":null,"note":"x","tags":[null]}""", "tags"),
            (HttpMethod.Put, "/api/notifications/prefs", """{"prefs":[null]}""", "prefs"),
            (HttpMethod.Post, "/api/admin/orders/SH000000000000/manual-refund", """{"lines":[null],"amount":1,"platformBorne":false,"reason":"x"}""", "lines"),
            (HttpMethod.Put, $"/api/seller/shops/{shop}/decoration", """{"blocks":[null]}""", "blocks"),
            (HttpMethod.Post, $"/api/seller/shops/{shop}/products", """{"name":"x","skus":[null],"media":[],"attributes":[],"tiers":[]}""", "skus"),
            (HttpMethod.Post, $"/api/seller/shops/{shop}/marketing/promotions",
                """{"type":"Discount","name":"x","startAt":"2027-01-01T00:00:00Z","endAt":"2027-01-02T00:00:00Z","productIds":[],"skus":[null]}""", "skus"),
            (HttpMethod.Post, "/api/cart/items/remove", """{"skuIds":[null]}""", "skuIds"),
        ];
        var failures = new List<string>();
        foreach (var (method, path, body, field) in cases)
        {
            var msg = new HttpRequestMessage(method, path) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
            var res = await user.Client.SendAsync(msg);
            var text = await res.Content.ReadAsStringAsync();
            if (res.StatusCode != HttpStatusCode.BadRequest || !text.Contains($"\"field\":\"{field}", StringComparison.Ordinal))
                failures.Add($"{method} {path} → {(int)res.StatusCode} {text[..Math.Min(160, text.Length)]}");
        }
        failures.Should().BeEmpty(string.Join(" | ", failures));
    }

    // L301: the same attribute twice (fuzz sent 50,000 copies) reached a ToDictionary in the product writer — a 500
    [Fact]
    public async Task A_product_naming_the_same_attribute_twice_is_a_400()
    {
        var store = await factory.CreateStoreAsync(products: [new("Bút Lông", "Đèn Bàn", 10_000, 5, "Việt Nam")]);
        var user = await factory.CreateUserAsync(Permissions.All);
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new Domain.Shops.ShopStaff(store.ShopId, user.Id, Domain.Shops.ShopStaffRole.Manager, ShopPermissions.All));
            await db.SaveChangesAsync();
        });
        var attribute = Guid.NewGuid();
        var res = await user.Client.PostAsJsonAsync($"/api/seller/shops/{store.ShopId}/products", new
        {
            categoryId = Guid.NewGuid(), name = "Bút thử", description = "x", condition = "New", weightG = 100,
            media = new[] { new { assetId = Guid.NewGuid(), optionValue = (string?)null } }, tiers = Array.Empty<object>(),
            attributes = new[] { new { attributeId = attribute, values = new[] { "A" } }, new { attributeId = attribute, values = new[] { "B" } } },
            skus = new[] { new { price = 10_000, originalPrice = 10_000, stock = 1, isActive = true } },
        });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await res.Content.ReadAsStringAsync()).Should().Contain("\"field\":\"attributes\"");
    }

    // L301: removing from the wishlist a product the shop has since deleted (hidden by the query filter) was a 500
    [Fact]
    public async Task Removing_a_deleted_product_from_the_wishlist_is_not_an_error()
    {
        var store = await factory.CreateStoreAsync(products: [new("Ấm Trà Gốm", "Đèn Bàn", 90_000, 5, "Việt Nam")]);
        var product = store.Products["Ấm Trà Gốm"];
        var buyer = await factory.CreateUserAsync();
        (await buyer.Client.PostAsync($"/api/account/wishlist/{product}", null)).EnsureSuccessStatusCode();
        await factory.WithDbAsync(async db =>
        {
            var p = await db.Products.SingleAsync(x => x.Id == product);
            p.MarkDeleted(DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        });

        var removed = await buyer.Client.DeleteAsync($"/api/account/wishlist/{product}");
        removed.StatusCode.Should().Be(HttpStatusCode.OK);
        var never = await buyer.Client.DeleteAsync($"/api/account/wishlist/{Guid.NewGuid()}");
        never.StatusCode.Should().Be(HttpStatusCode.OK, "bỏ một sản phẩm không có trong danh sách yêu thích là việc vô hại");
        (await factory.WithDbAsync(db => db.Wishlists.CountAsync(w => w.UserId == buyer.Id))).Should().Be(0);
    }
}
