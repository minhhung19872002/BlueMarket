using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Promo;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC59 chương trình Flash Sale (CRM): tạo + thêm sản phẩm, tìm kiếm, sao chép, huỷ / mở lại, xoá.</summary>
[Collection(ApiCollection.Name)]
public class CrmFlashSaleTests(ApiFactory factory)
{
    [Fact]
    public async Task The_crm_runs_a_flash_sale_programme_end_to_end()
    {
        var store = await factory.CreateStoreAsync("79", products: [new("Hộp Mứt Tết Flash", "Đèn Bàn", 100_000, 50, "Việt Nam")]);
        var sku = store.Skus["Hộp Mứt Tết Flash"];
        var crm = await factory.CreateUserAsync(Permissions.MarketingManage);
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(Random.Shared.Next(40, 400));
        var name = $"Flash Tết {store.Marker}";

        var created = await crm.Client.PostAsJsonAsync("/api/admin/marketing/flash-slots",
            new { date = day, hour = 15, minDiscountBp = 0, minRating = 0.0, name });
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var id = Guid.Parse((await created.ReadEnvelopeAsync()).Data.GetString()!);

        // Products of any shop straight in, live at once; the price must be below the normal price
        (await crm.Client.PostAsJsonAsync($"/api/admin/marketing/flash-programs/{id}/items",
            new { items = new[] { new { skuId = sku, flashPrice = 120_000, quota = 5, perUserLimit = 1 } } })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var added = await crm.Client.PostAsJsonAsync($"/api/admin/marketing/flash-programs/{id}/items",
            new { items = new[] { new { skuId = sku, flashPrice = 59_000, quota = 20, perUserLimit = 2 } } });
        added.StatusCode.Should().Be(HttpStatusCode.OK, await added.Content.ReadAsStringAsync());
        (await ActivePricesAsync(id)).Should().Be(1);

        // SKU picker across shops, search by name without accents
        var skus = (await (await crm.Client.GetAsync("/api/admin/marketing/skus?q=hop mut tet flash")).ReadEnvelopeAsync()).Data;
        skus.EnumerateArray().Select(s => s.Str("skuId")).Should().Contain(sku.ToString());

        var found = (await (await crm.Client.GetAsync($"/api/admin/marketing/flash-programs?q={Uri.EscapeDataString(name.ToLowerInvariant())}&state=Upcoming"))
            .ReadEnvelopeAsync()).Data;
        found.GetProperty("totalCount").GetInt32().Should().Be(1);
        var row = found.GetProperty("items")[0];
        row.GetProperty("items").GetInt32().Should().Be(1);
        row.GetProperty("quota").GetInt32().Should().Be(20);
        var detail = (await (await crm.Client.GetAsync($"/api/admin/marketing/flash-programs/{id}")).ReadEnvelopeAsync()).Data;
        detail.Str("name").Should().Be(name);

        // Copy to another hour: same products, waiting for approval
        var copied = await crm.Client.PostAsJsonAsync($"/api/admin/marketing/flash-programs/{id}/copy", new { date = day, hour = 21 });
        copied.StatusCode.Should().Be(HttpStatusCode.OK, await copied.Content.ReadAsStringAsync());
        var copyId = Guid.Parse((await copied.ReadEnvelopeAsync()).Data.GetString()!);
        var copy = (await (await crm.Client.GetAsync($"/api/admin/marketing/flash-programs/{copyId}")).ReadEnvelopeAsync()).Data;
        copy.Str("name").Should().Be($"{name} (bản sao)");
        copy.GetProperty("items").EnumerateArray().Select(i => i.Str("status")).Should().Equal("Pending");

        // Cancel ends the flash prices, reopen brings them back
        (await crm.Client.PutAsJsonAsync($"/api/admin/marketing/flash-programs/{id}/status", new { open = false })).EnsureSuccessStatusCode();
        (await ActivePricesAsync(id)).Should().Be(0);
        (await crm.Client.PutAsJsonAsync($"/api/admin/marketing/flash-programs/{id}/status", new { open = true })).EnsureSuccessStatusCode();
        (await ActivePricesAsync(id)).Should().Be(1);

        // Delete: the copy (nothing sold) goes; a programme with sales only cancels
        (await crm.Client.DeleteAsync($"/api/admin/marketing/flash-programs/{copyId}")).EnsureSuccessStatusCode();
        (await factory.WithDbAsync(db => db.FlashSaleSlots.AnyAsync(s => s.Id == copyId))).Should().BeFalse();
        await factory.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE promo.flash_sale_items SET sold = 1 WHERE slot_id = {id}"));
        (await crm.Client.DeleteAsync($"/api/admin/marketing/flash-programs/{id}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        await factory.WithDbAsync(db => db.Database.ExecuteSqlInterpolatedAsync($"UPDATE promo.flash_sale_items SET sold = 0 WHERE slot_id = {id}"));
        (await crm.Client.DeleteAsync($"/api/admin/marketing/flash-programs/{id}")).EnsureSuccessStatusCode();
        (await ActivePricesAsync(id)).Should().Be(0);
    }

    private List<Guid> _items = [];

    private Task<int> ActivePricesAsync(Guid slotId) => factory.WithDbAsync(async db =>
    {
        // Remember the slot's items so the count still means something once they are deleted
        var ids = await db.FlashSaleItems.Where(i => i.SlotId == slotId).Select(i => i.Id).ToListAsync();
        if (ids.Count > 0) _items = ids;
        return await db.PricePrograms.CountAsync(p => p.IsActive && p.Kind == PriceProgramKind.PlatformFlash && _items.Contains(p.RefId));
    });
}
