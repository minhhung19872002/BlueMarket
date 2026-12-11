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
    public async Task An_upcoming_programme_moves_to_another_hour_with_its_prices_a_running_one_is_refused_with_the_reason()
    {
        // Phase 17 item 28 (UC59 Sửa): there was no way to change the hour of a programme
        var store = await factory.CreateStoreAsync("79", products: [new("Hộp Trà Flash Dời Giờ", "Đèn Bàn", 100_000, 50, "Việt Nam")]);
        var sku = store.Skus["Hộp Trà Flash Dời Giờ"];
        var crm = await factory.CreateUserAsync(Permissions.MarketingManage);
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(Random.Shared.Next(400, 3000));
        var created = await crm.Client.PostAsJsonAsync("/api/admin/marketing/flash-slots",
            new { date = day, hour = 15, minDiscountBp = 0, minRating = 0.0, name = $"Flash dời giờ {store.Marker}" });
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var id = Guid.Parse((await created.ReadEnvelopeAsync()).Data.GetString()!);
        (await crm.Client.PostAsJsonAsync($"/api/admin/marketing/flash-programs/{id}/items",
            new { items = new[] { new { skuId = sku, flashPrice = 59_000, quota = 20, perUserLimit = 2 } } })).EnsureSuccessStatusCode();
        var before = await factory.WithDbAsync(db => db.FlashSaleSlots.AsNoTracking().SingleAsync(x => x.Id == id));

        // Upcoming: moved a day later at 21:00, same length; the flash price of its product moves with it
        var moved = await crm.Client.PutAsJsonAsync($"/api/admin/marketing/flash-programs/{id}/time", new { date = day.AddDays(1), hour = 21 });
        moved.StatusCode.Should().Be(HttpStatusCode.OK, await moved.Content.ReadAsStringAsync());
        var after = await factory.WithDbAsync(db => db.FlashSaleSlots.AsNoTracking().SingleAsync(x => x.Id == id));
        after.StartAt.Should().Be(new DateTimeOffset(day.AddDays(1).ToDateTime(new TimeOnly(21, 0)), TimeSpan.FromHours(7)));
        (after.EndAt - after.StartAt).Should().Be(before.EndAt - before.StartAt);
        var prices = await factory.WithDbAsync(db => (from p in db.PricePrograms.AsNoTracking()
                                                       join i in db.FlashSaleItems.AsNoTracking() on p.RefId equals i.Id
                                                       where i.SlotId == id && p.IsActive
                                                       select new { p.StartAt, p.EndAt }).ToListAsync());
        prices.Should().ContainSingle().Which.Should().Be(new { after.StartAt, after.EndAt });

        // Running: refused, with why. Windows here last 2 hours and are not whole hours, so FlashAutoOpenTests (1-hour
        // platform slots from yesterday on) never counts them
        await factory.WithDbAsync(db => db.FlashSaleSlots.Where(x => x.Id == id).ExecuteUpdateAsync(u => u
            .SetProperty(x => x.StartAt, DateTimeOffset.UtcNow.AddMinutes(-30)).SetProperty(x => x.EndAt, DateTimeOffset.UtcNow.AddMinutes(90))));
        var refused = await crm.Client.PutAsJsonAsync($"/api/admin/marketing/flash-programs/{id}/time", new { date = day.AddDays(2), hour = 21 });
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("đang diễn ra");
        // Ended: refused too
        await factory.WithDbAsync(db => db.FlashSaleSlots.Where(x => x.Id == id).ExecuteUpdateAsync(u => u
            .SetProperty(x => x.StartAt, DateTimeOffset.UtcNow.AddHours(-4)).SetProperty(x => x.EndAt, DateTimeOffset.UtcNow.AddHours(-2))));
        var ended = await crm.Client.PutAsJsonAsync($"/api/admin/marketing/flash-programs/{id}/time", new { date = day.AddDays(2), hour = 21 });
        ended.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ended.Content.ReadAsStringAsync()).Should().Contain("đã kết thúc");
    }

    [Fact]
    public async Task Three_programmes_moved_to_the_same_hour_at_once_leave_one_programme_there()
    {
        var crm = await factory.CreateUserAsync(Permissions.MarketingManage);
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(Random.Shared.Next(400, 3000));
        var ids = new List<Guid>();
        foreach (var hour in new[] { 9, 12, 15 })
        {
            var created = await crm.Client.PostAsJsonAsync("/api/admin/marketing/flash-slots",
                new { date = day, hour, minDiscountBp = 0, minRating = 0.0, name = $"Flash cùng giờ {hour}" });
            created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
            ids.Add(Guid.Parse((await created.ReadEnvelopeAsync()).Data.GetString()!));
        }
        var target = day.AddDays(1);
        var results = await Task.WhenAll(ids.Select(id => crm.Client.PutAsJsonAsync($"/api/admin/marketing/flash-programs/{id}/time", new { date = target, hour = 21 })));
        results.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        results.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(2);
        var start = new DateTimeOffset(target.ToDateTime(new TimeOnly(21, 0)), TimeSpan.FromHours(7)).ToUniversalTime();
        (await factory.WithDbAsync(db => db.FlashSaleSlots.CountAsync(x => ids.Contains(x.Id) && x.StartAt == start))).Should().Be(1);
    }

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
