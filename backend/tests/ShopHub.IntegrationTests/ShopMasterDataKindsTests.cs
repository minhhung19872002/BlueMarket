using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Catalog;
using ShopHub.Domain.Shops;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Phase 17 items 8–9: UC13 màu / UC14 đơn vị tính / UC15 kệ hàng / UC16 size — "Sửa" and "Thêm mới từ dữ liệu có sẵn của hệ
/// thống" for each of the four kinds.
/// </summary>
[Collection(ApiCollection.Name)]
public class ShopMasterDataKindsTests(ApiFactory factory)
{
    public static TheoryData<string> Kinds => new() { "color", "size", "unit", "shelf" };

    private async Task<(TestStore Store, TestUser Manager, Guid Warehouse)> ShopAsync()
    {
        var store = await factory.CreateStoreAsync("79");
        var manager = await factory.CreateUserAsync();
        var warehouse = await factory.WithDbAsync(async db =>
        {
            db.ShopStaff.Add(new ShopStaff(store.ShopId, manager.Id, ShopStaffRole.Manager, ShopPermissions.All));
            await db.SaveChangesAsync();
            return await db.ShopWarehouses.Where(w => w.ShopId == store.ShopId).Select(w => w.Id).FirstAsync();
        });
        return (store, manager, warehouse);
    }

    private static object Item(string kind, string name, Guid warehouse) => new
    {
        code = (string?)null, name, hex = kind == "color" ? "#C62828" : null, group = kind == "size" ? "Quần áo" : null,
        baseUnit = kind == "unit" ? "lon" : null, conversionFactor = kind == "unit" ? 24m : (decimal?)null,
        warehouseId = kind == "shelf" ? warehouse : (Guid?)null, location = kind == "shelf" ? "Dãy A" : null, isActive = true, sortOrder = 0,
    };

    private static async Task<Guid> CreateAsync(TestUser user, Guid shopId, string kind, string name, Guid warehouse)
    {
        var res = await user.Client.PostAsJsonAsync($"/api/seller/shops/{shopId}/master/{kind}", Item(kind, name, warehouse));
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        return Guid.Parse((await res.ReadEnvelopeAsync()).Data.GetString()!);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task An_item_is_edited_a_taken_name_is_refused_and_another_shops_item_is_not_found(string kind)
    {
        var (store, manager, warehouse) = await ShopAsync();
        var first = await CreateAsync(manager, store.ShopId, kind, "Mục Một", warehouse);
        await CreateAsync(manager, store.ShopId, kind, "Mục Hai", warehouse);

        var renamed = await manager.Client.PutAsJsonAsync($"/api/seller/shops/{store.ShopId}/master/{kind}/{first}", Item(kind, "Mục Một Đã Sửa", warehouse));
        renamed.StatusCode.Should().Be(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync());
        (await factory.WithDbAsync(db => db.ShopMasterItems.Where(x => x.Id == first).Select(x => x.Name).SingleAsync())).Should().Be("Mục Một Đã Sửa");

        var taken = await manager.Client.PutAsJsonAsync($"/api/seller/shops/{store.ShopId}/master/{kind}/{first}", Item(kind, "mục hai", warehouse));
        taken.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Another shop's manager, through their own shop, cannot reach this item
        var (otherStore, otherManager, otherWarehouse) = await ShopAsync();
        var foreign = await otherManager.Client.PutAsJsonAsync($"/api/seller/shops/{otherStore.ShopId}/master/{kind}/{first}",
            Item(kind, "Chiếm Mục", otherWarehouse));
        foreign.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await factory.WithDbAsync(db => db.ShopMasterItems.Where(x => x.Id == first).Select(x => x.Name).SingleAsync())).Should().Be("Mục Một Đã Sửa");
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task Items_copied_from_the_system_list_skip_those_already_there(string kind)
    {
        var (store, manager, warehouse) = await ShopAsync();
        var parsed = Enum.Parse<MasterDataKind>(kind, ignoreCase: true);
        var marker = store.Marker;
        var ids = await factory.WithDbAsync(async db =>
        {
            var items = Enumerable.Range(1, 2).Select(i =>
            {
                var s = new SystemMasterItem(parsed);
                s.Update(null, $"Hệ Thống {i} {marker}", parsed == MasterDataKind.Color ? "#1565C0" : null, null,
                    parsed == MasterDataKind.Unit ? "chai" : null, parsed == MasterDataKind.Unit ? 6m : null, null, true, i);
                return s;
            }).ToList();
            db.SystemMasterItems.AddRange(items);
            await db.SaveChangesAsync();
            return items.Select(s => s.Id).ToList();
        });
        // The shop already has the first one under its own hand-typed name
        await CreateAsync(manager, store.ShopId, kind, $"Hệ Thống 1 {marker}", warehouse);

        var body = new { ids, warehouseId = kind == "shelf" ? warehouse : (Guid?)null };
        var res = await manager.Client.PostAsJsonAsync($"/api/seller/shops/{store.ShopId}/master/{kind}/from-system", body);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
        var result = (await res.ReadEnvelopeAsync()).Data;
        (result.GetProperty("added").GetInt32(), result.GetProperty("skipped").GetInt32()).Should().Be((1, 1));

        var again = (await (await manager.Client.PostAsJsonAsync($"/api/seller/shops/{store.ShopId}/master/{kind}/from-system", body)).ReadEnvelopeAsync()).Data;
        (again.GetProperty("added").GetInt32(), again.GetProperty("skipped").GetInt32()).Should().Be((0, 2));

        var copied = await factory.WithDbAsync(db => db.ShopMasterItems.SingleAsync(x => x.ShopId == store.ShopId && x.SystemItemId == ids[1]));
        copied.WarehouseId.Should().Be(kind == "shelf" ? warehouse : null, "kệ chép từ hệ thống thuộc chi nhánh shop đã chọn");
    }

    [Fact]
    public async Task Shelves_copied_from_the_system_need_a_branch_of_the_shop()
    {
        var (store, manager, _) = await ShopAsync();
        var (_, _, foreignWarehouse) = await ShopAsync();
        var id = await factory.WithDbAsync(async db =>
        {
            var s = new SystemMasterItem(MasterDataKind.Shelf);
            s.Update(null, $"Kệ Hệ Thống {store.Marker}", null, null, null, null, "Kho chính", true, 0);
            db.SystemMasterItems.Add(s);
            await db.SaveChangesAsync();
            return s.Id;
        });

        var none = await manager.Client.PostAsJsonAsync($"/api/seller/shops/{store.ShopId}/master/shelf/from-system", new { ids = new[] { id } });
        none.StatusCode.Should().Be(HttpStatusCode.BadRequest, "kệ phải thuộc một chi nhánh");
        var foreign = await manager.Client.PostAsJsonAsync($"/api/seller/shops/{store.ShopId}/master/shelf/from-system",
            new { ids = new[] { id }, warehouseId = foreignWarehouse });
        foreign.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await factory.WithDbAsync(db => db.ShopMasterItems.CountAsync(x => x.ShopId == store.ShopId && x.SystemItemId == id))).Should().Be(0);
    }
}
