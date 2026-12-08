using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC05: linked shops show each other on their shop page; a shop sits in one group at most.</summary>
[Collection(ApiCollection.Name)]
public class ShopLinkTests(ApiFactory factory)
{
    [Fact]
    public async Task Linked_shops_list_each_other_in_order_until_the_group_is_turned_off()
    {
        var a = await factory.CreateStoreAsync("79", products: [new("Bánh A", "Đèn Bàn", 10_000, 1, "Việt Nam")]);
        var b = await factory.CreateStoreAsync("79", products: [new("Bánh B", "Đèn Bàn", 10_000, 1, "Việt Nam")]);
        var c = await factory.CreateStoreAsync("79", products: [new("Bánh C", "Đèn Bàn", 10_000, 1, "Việt Nam")]);
        var admin = await factory.CreateUserAsync(Permissions.ShopLabel, Permissions.ShopView);
        var name = $"Tập đoàn {Guid.NewGuid():N}"[..20];

        (await admin.Client.PostAsJsonAsync("/api/admin/shop-links", new { name, isActive = true, shopIds = new[] { a.ShopId } }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest, "cần ít nhất 2 cửa hàng");
        var groupId = (await (await admin.Client.PostAsJsonAsync("/api/admin/shop-links",
            new { name, isActive = true, shopIds = new[] { a.ShopId, c.ShopId, b.ShopId } })).ReadEnvelopeAsync<Guid>()).Data;

        async Task<List<string>> LinkedOf(TestStore s)
        {
            var slug = await factory.WithDbAsync(db => db.Shops.Where(x => x.Id == s.ShopId).Select(x => x.Slug).SingleAsync());
            var page = (await (await factory.CreateClient().GetAsync($"/api/shops/{slug}")).ReadEnvelopeAsync()).Data;
            return page.GetProperty("linkedShops").EnumerateArray().Select(x => x.Str("id")).ToList();
        }
        (await LinkedOf(a)).Should().Equal(c.ShopId.ToString(), b.ShopId.ToString());
        (await LinkedOf(b)).Should().Equal(a.ShopId.ToString(), c.ShopId.ToString());

        // A shop cannot join a second group
        var d = await factory.CreateStoreAsync("79", products: [new("Bánh D", "Đèn Bàn", 10_000, 1, "Việt Nam")]);
        (await admin.Client.PostAsJsonAsync("/api/admin/shop-links", new { name = name + "2", isActive = true, shopIds = new[] { a.ShopId, d.ShopId } }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        var listed = (await (await admin.Client.GetAsync($"/api/admin/shop-links?q={Uri.EscapeDataString(name)}")).ReadEnvelopeAsync()).Data;
        listed.GetProperty("items")[0].GetProperty("shops").GetArrayLength().Should().Be(3);

        (await admin.Client.PutAsJsonAsync($"/api/admin/shop-links/{groupId}", new { name, isActive = false, shopIds = new[] { a.ShopId, b.ShopId } }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await LinkedOf(a)).Should().BeEmpty("nhóm đã tắt");
        (await admin.Client.DeleteAsync($"/api/admin/shop-links/{groupId}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await admin.Client.PostAsJsonAsync("/api/admin/shop-links", new { name = name + "3", isActive = true, shopIds = new[] { a.ShopId, d.ShopId } }))
            .StatusCode.Should().Be(HttpStatusCode.OK, "xoá nhóm thì shop được vào nhóm khác");
    }
}
