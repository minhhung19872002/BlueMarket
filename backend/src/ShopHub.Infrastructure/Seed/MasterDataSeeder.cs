using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShopHub.Domain.Catalog;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Seed;

/// <summary>
/// Reference data, always: the platform's shared colours, sizes, units and shelf templates shops copy from
/// (UC13–UC16 "Thêm mới từ dữ liệu có sẵn của hệ thống"). Adds only the names still missing — idempotent.
/// </summary>
public sealed class MasterDataSeeder(ShopHubDbContext db, ILogger<MasterDataSeeder> logger)
{
    private static readonly (string Name, string Hex)[] Colors =
    [
        ("Đỏ", "#E53935"), ("Đỏ đô", "#8E1B1B"), ("Hồng", "#EC407A"), ("Cam", "#FB8C00"), ("Vàng", "#FDD835"), ("Vàng đồng", "#C9A227"),
        ("Xanh lá", "#43A047"), ("Xanh rêu", "#556B2F"), ("Xanh dương", "#1E88E5"), ("Xanh navy", "#1A237E"), ("Xanh ngọc", "#26A69A"),
        ("Tím", "#8E24AA"), ("Nâu", "#6D4C41"), ("Be", "#D7C4A3"), ("Kem", "#FFF8E1"), ("Trắng", "#FFFFFF"), ("Xám", "#9E9E9E"),
        ("Bạc", "#C0C0C0"), ("Đen", "#000000"),
    ];

    private static readonly (string Group, string[] Names)[] Sizes =
    [
        ("Quần áo", ["XS", "S", "M", "L", "XL", "XXL", "3XL", "Free size"]),
        ("Giày dép", ["35", "36", "37", "38", "39", "40", "41", "42", "43", "44"]),
        ("Trẻ em", ["1-2 tuổi", "3-4 tuổi", "5-6 tuổi", "7-8 tuổi", "9-10 tuổi"]),
    ];

    private static readonly (string Name, string? Base, decimal? Factor)[] Units =
    [
        ("Cái", null, null), ("Chiếc", null, null), ("Hộp", null, null), ("Gói", null, null), ("Chai", null, null), ("Lon", null, null),
        ("Túi", null, null), ("Kg", null, null), ("Gram", null, null), ("Lít", null, null), ("Bộ", null, null), ("Đôi", null, null),
        ("Thùng 24 lon", "Lon", 24), ("Thùng 12 chai", "Chai", 12), ("Lốc 6 lon", "Lon", 6), ("Hộp quà Tết", null, null),
    ];

    private static readonly (string Code, string Name, string Location)[] Shelves =
    [
        ("KE-A", "Kệ A", "Dãy A – hàng khô"), ("KE-B", "Kệ B", "Dãy B – đồ uống"), ("KE-C", "Kệ C", "Dãy C – quà Tết"),
        ("KE-LANH", "Tủ mát", "Khu hàng lạnh"), ("KE-TRUNGBAY", "Kệ trưng bày", "Khu trưng bày gần quầy"),
    ];

    public async Task SeedAsync(CancellationToken ct)
    {
        var existing = (await db.SystemMasterItems.IgnoreQueryFilters().Select(x => new { x.Kind, x.Name }).ToListAsync(ct))
            .Select(x => (x.Kind, x.Name.ToLowerInvariant())).ToHashSet();
        var added = 0;
        void Add(MasterDataKind kind, Action<SystemMasterItem> fill, string name)
        {
            if (!existing.Add((kind, name.ToLowerInvariant()))) return;
            var item = new SystemMasterItem(kind);
            fill(item);
            db.SystemMasterItems.Add(item);
            added++;
        }

        for (var i = 0; i < Colors.Length; i++)
        {
            var (name, hex) = Colors[i];
            var order = i;
            Add(MasterDataKind.Color, x => x.Update(null, name, hex, null, null, null, null, true, order), name);
        }
        foreach (var (group, names) in Sizes)
            for (var i = 0; i < names.Length; i++)
            {
                var (name, order) = (names[i], i);
                Add(MasterDataKind.Size, x => x.Update(null, name, null, group, null, null, null, true, order), name);
            }
        for (var i = 0; i < Units.Length; i++)
        {
            var (name, baseUnit, factor) = Units[i];
            var order = i;
            Add(MasterDataKind.Unit, x => x.Update(null, name, null, null, baseUnit, factor, null, true, order), name);
        }
        for (var i = 0; i < Shelves.Length; i++)
        {
            var (code, name, location) = Shelves[i];
            var order = i;
            Add(MasterDataKind.Shelf, x => x.Update(code, name, null, null, null, null, location, true, order), name);
        }

        if (added == 0) return;
        await db.SaveChangesAsync(ct);
        logger.LogInformation("SEED system master data: {Count} item(s)", added);
    }
}
