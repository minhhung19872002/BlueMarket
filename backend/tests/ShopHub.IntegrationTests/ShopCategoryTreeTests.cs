using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC11: the shop's product types as a tree (3 levels), mapped to platform categories, searchable without accents.</summary>
[Collection(ApiCollection.Name)]
public class ShopCategoryTreeTests(ApiFactory factory)
{
    [Fact]
    public async Task Categories_form_a_three_level_tree_mapped_to_the_platform()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Giỏ quà", "Đèn Bàn", 300_000, 5, "Việt Nam")]);
        var user = await factory.CreateUserAsync();
        var leaf = await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            await db.SaveChangesAsync();
            return await db.Categories.Where(c => c.Level == 3 && c.IsActive).Select(c => c.Id).FirstAsync();
        });
        var path = $"/api/seller/shops/{store.ShopId}/shop-categories";
        async Task<HttpResponseMessage> Save(string name, Guid? parentId, Guid? id = null, Guid? platform = null) =>
            id is null
                ? await user.Client.PostAsJsonAsync(path, new { name, sortOrder = 1, isVisible = true, parentId, platformCategoryId = platform })
                : await user.Client.PutAsJsonAsync($"{path}/{id}", new { name, sortOrder = 1, isVisible = true, parentId, platformCategoryId = platform });
        async Task<Guid> Create(string name, Guid? parentId, Guid? platform = null)
        {
            var res = await Save(name, parentId, platform: platform);
            res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
            return (await res.ReadEnvelopeAsync<Guid>()).Data;
        }

        var food = await Create("Thực phẩm Tết", null, leaf);
        var candy = await Create("Bánh kẹo", food);
        var jam = await Create("Mứt", candy);
        (await Save("Mứt gừng", jam)).StatusCode.Should().Be(HttpStatusCode.Conflict, "tối đa 3 cấp");
        // A category cannot move under its own branch
        (await Save("Thực phẩm Tết", candy, food)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        // Another shop's category is not a parent here
        (await Save("Lạ", Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var list = (await (await user.Client.GetAsync(path)).ReadEnvelopeAsync()).Data.EnumerateArray().ToList();
        list.Single(c => c.Str("id") == jam.ToString()).Str("parentId").Should().Be(candy.ToString());
        list.Single(c => c.Str("id") == food.ToString()).Str("platformCategoryName").Should().NotBeNullOrEmpty();
        var found = (await (await user.Client.GetAsync($"{path}?q=banh keo")).ReadEnvelopeAsync()).Data.EnumerateArray().ToList();
        found.Should().ContainSingle(c => c.Str("id") == candy.ToString());

        // A parent with children is not deleted; the leaf is
        (await user.Client.DeleteAsync($"{path}/{candy}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await user.Client.DeleteAsync($"{path}/{jam}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await factory.WithDbAsync(db => db.ShopCategories.CountAsync(c => c.ShopId == store.ShopId))).Should().Be(2);
    }
}
