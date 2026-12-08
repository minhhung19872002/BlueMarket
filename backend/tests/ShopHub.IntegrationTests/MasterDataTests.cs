using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Catalog;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC13–UC16: a shop's colour / size / unit / shelf lists and copying from the platform's shared lists.</summary>
[Collection(ApiCollection.Name)]
public class MasterDataTests(ApiFactory factory)
{
    [Fact]
    public async Task A_shop_keeps_its_own_colours_and_copies_from_the_platform_list_skipping_what_it_has()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Áo Thun Tết", "Đèn Bàn", 99_000, 10, "Việt Nam")]);
        var seller = await OwnerAsync(store);
        var basePath = $"/api/seller/shops/{store.ShopId}/master/color";

        // Manual entry: HEX is required and normalised; names are unique per shop, whatever the case
        (await seller.PostAsJsonAsync(basePath, new { name = "Đỏ son", hex = "zz" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var redId = (await (await seller.PostAsJsonAsync(basePath, new { name = "Đỏ son", hex = "#c62828", code = "ds" })).ReadEnvelopeAsync<Guid>()).Data;
        (await seller.PostAsJsonAsync(basePath, new { name = "đỏ SON", hex = "#C62828" })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var red = await factory.WithDbAsync(db => db.ShopMasterItems.SingleAsync(x => x.Id == redId));
        red.Hex.Should().Be("#C62828");
        red.Code.Should().Be("DS");

        // The platform list marks what the shop already has; copying skips it
        var system = (await (await seller.GetAsync($"{basePath}/system")).ReadEnvelopeAsync()).Data.EnumerateArray().ToList();
        system.Should().Contain(x => x.Str("name") == "Đỏ");
        var pick = system.Where(x => x.Str("name") is "Đỏ" or "Đen" or "Trắng").Select(x => Guid.Parse(x.Str("id"))).ToList();
        var first = (await (await seller.PostAsJsonAsync($"{basePath}/from-system", new { ids = pick })).ReadEnvelopeAsync()).Data;
        first.GetProperty("added").GetInt32().Should().Be(3);
        var again = (await (await seller.PostAsJsonAsync($"{basePath}/from-system", new { ids = pick })).ReadEnvelopeAsync()).Data;
        again.GetProperty("added").GetInt32().Should().Be(0);
        again.GetProperty("skipped").GetInt32().Should().Be(3);
        (await (await seller.GetAsync($"{basePath}/system")).ReadEnvelopeAsync()).Data.EnumerateArray()
            .Single(x => x.Str("name") == "Đen").GetProperty("alreadyAdded").GetBoolean().Should().BeTrue();

        // List: search, status filter, paging; bulk status + delete
        var page = (await (await seller.GetAsync($"{basePath}?keyword=đ&pageSize=10")).ReadEnvelopeAsync()).Data;
        page.GetProperty("totalCount").GetInt32().Should().Be(3, "Đỏ son, Đỏ, Đen");
        (await seller.PostAsJsonAsync($"{basePath}/status", new { ids = new[] { redId }, isActive = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await (await seller.GetAsync($"{basePath}?isActive=false")).ReadEnvelopeAsync()).Data.GetProperty("totalCount").GetInt32().Should().Be(1);
        (await seller.PostAsJsonAsync($"{basePath}/delete", new { ids = new[] { redId } })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await (await seller.GetAsync(basePath)).ReadEnvelopeAsync()).Data.GetProperty("totalCount").GetInt32().Should().Be(3);

        // Another shop's staff cannot see or touch this list
        var other = await factory.CreateStoreAsync("79", products: [new("Khác", "Đèn Bàn", 50_000, 1, "Việt Nam")]);
        var stranger = await OwnerAsync(other);
        (await stranger.GetAsync(basePath)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Units_convert_shelves_sit_in_a_branch_of_the_shop_and_the_admin_edits_the_shared_lists()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Bia Tết", "Đèn Bàn", 300_000, 10, "Việt Nam")]);
        var seller = await OwnerAsync(store);
        var units = $"/api/seller/shops/{store.ShopId}/master/unit";
        (await seller.PostAsJsonAsync(units, new { name = "Thùng", conversionFactor = 24 })).StatusCode.Should().Be(HttpStatusCode.BadRequest,
            "quy đổi cần đơn vị gốc");
        var thungId = (await (await seller.PostAsJsonAsync(units, new { name = "Thùng", baseUnit = "Lon", conversionFactor = 24 })).ReadEnvelopeAsync<Guid>()).Data;
        var thung = await factory.WithDbAsync(db => db.ShopMasterItems.SingleAsync(x => x.Id == thungId));
        (thung.BaseUnit, thung.ConversionFactor, thung.Hex).Should().Be(("Lon", 24m, (string?)null));

        var shelves = $"/api/seller/shops/{store.ShopId}/master/shelf";
        var warehouseId = await factory.WithDbAsync(db => db.ShopWarehouses.Where(w => w.ShopId == store.ShopId).Select(w => w.Id).FirstAsync());
        var foreignWarehouse = await factory.WithDbAsync(db => db.ShopWarehouses.Where(w => w.ShopId != store.ShopId).Select(w => w.Id).FirstAsync());
        (await seller.PostAsJsonAsync(shelves, new { code = "K1", name = "Kệ 1", warehouseId = foreignWarehouse })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await seller.PostAsJsonAsync(shelves, new { code = "K1", name = "Kệ 1", warehouseId, location = "Dãy 1" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await seller.PostAsJsonAsync(shelves, new { code = "k1", name = "Kệ khác" })).StatusCode.Should().Be(HttpStatusCode.Conflict, "mã kệ không trùng");
        var listed = (await (await seller.GetAsync(shelves)).ReadEnvelopeAsync()).Data.GetProperty("items").EnumerateArray().Single();
        listed.Str("warehouseName").Should().NotBeNullOrEmpty();
        listed.Str("location").Should().Be("Dãy 1");

        // Admin: the shared list, behind the category permission
        var admin = await factory.CreateUserAsync(Permissions.CategoryManage);
        var name = $"Size thử {Guid.NewGuid():N}"[..20];
        var id = (await (await admin.Client.PostAsJsonAsync("/api/admin/master/size", new { name, group = "Quần áo" })).ReadEnvelopeAsync<Guid>()).Data;
        (await (await seller.GetAsync($"/api/seller/shops/{store.ShopId}/master/size/system")).ReadEnvelopeAsync()).Data.EnumerateArray()
            .Should().Contain(x => x.Str("name") == name);
        (await admin.Client.DeleteAsync($"/api/admin/master/size/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await (await seller.GetAsync($"/api/seller/shops/{store.ShopId}/master/size/system")).ReadEnvelopeAsync()).Data.EnumerateArray()
            .Should().NotContain(x => x.Str("name") == name);
        var nobody = await factory.CreateUserAsync();
        (await nobody.Client.GetAsync("/api/admin/master/size")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private async Task<HttpClient> OwnerAsync(TestStore store)
    {
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, user.Id, ShopStaffRole.Manager, ShopPermissions.All));
            await db.SaveChangesAsync();
        });
        return user.Client;
    }
}
