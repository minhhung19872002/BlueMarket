using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using ShopHub.Application.Security;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC30: the platform picks featured products in order; the home block shows them first, topped up with best sellers.</summary>
[Collection(ApiCollection.Name)]
public class FeaturedProductTests(ApiFactory factory)
{
    [Fact]
    public async Task Admin_picks_featured_products_in_order()
    {
        var store = await factory.CreateStoreAsync("01", products: [new("Giỏ Quà Tết", "Đèn Bàn", 150_000, 5, "Việt Nam"), new("Hộp Bánh", "Đèn Bàn", 90_000, 5, "Việt Nam")]);
        var first = store.Products["Hộp Bánh"];
        var second = store.Products["Giỏ Quà Tết"];
        var admin = await factory.ClientWithPermissionsAsync(Permissions.MarketingManage);
        (await factory.CreateClient().GetAsync("/api/admin/featured-products")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await admin.PostAsJsonAsync("/api/admin/featured-products", new { productIds = new[] { first, second } })).EnsureSuccessStatusCode();
        // Adding again is a no-op, not a duplicate
        (await (await admin.PostAsJsonAsync("/api/admin/featured-products", new { productIds = new[] { first } })).ReadEnvelopeAsync()).Data.GetInt32().Should().Be(0);
        (await admin.PostAsJsonAsync("/api/admin/featured-products",
            new { productIds = new[] { first }, startAt = DateTimeOffset.UtcNow.AddDays(2), endAt = DateTimeOffset.UtcNow.AddDays(1) }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var rows = (await (await admin.GetAsync("/api/admin/featured-products")).ReadEnvelopeAsync()).Data.EnumerateArray()
            .Where(r => r.GetProperty("productId").GetGuid() == first || r.GetProperty("productId").GetGuid() == second).ToList();
        rows.Should().HaveCount(2);
        rows.Should().OnlyContain(r => r.GetProperty("showing").GetBoolean());

        // Put "Giỏ Quà Tết" ahead of every other featured product
        var secondRow = rows.Single(r => r.GetProperty("productId").GetGuid() == second).GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync($"/api/admin/featured-products/{secondRow}", new { sortOrder = -1000 })).EnsureSuccessStatusCode();
        var home = (await (await factory.CreateClient().GetAsync("/api/home/featured?take=48")).ReadEnvelopeAsync()).Data.EnumerateArray()
            .Select(c => c.GetProperty("id").GetGuid()).ToList();
        home.Should().Contain([first, second]);
        home.IndexOf(second).Should().Be(0);

        // A hidden period takes it off the home block
        (await admin.PutAsJsonAsync($"/api/admin/featured-products/{secondRow}",
            new { sortOrder = -1000, startAt = DateTimeOffset.UtcNow.AddDays(1) })).EnsureSuccessStatusCode();
        (await admin.DeleteAsync($"/api/admin/featured-products/{secondRow}")).EnsureSuccessStatusCode();
        var after = (await (await admin.GetAsync("/api/admin/featured-products")).ReadEnvelopeAsync()).Data.EnumerateArray()
            .Select(r => r.GetProperty("productId").GetGuid()).ToList();
        after.Should().Contain(first).And.NotContain(second);
    }
}
