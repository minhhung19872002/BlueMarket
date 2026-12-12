using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Members;
using ShopHub.Domain.Iam;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Seed;

/// <summary>
/// SH_SEED=perf + SH_PERF_MEMBERS=300000 (spec 8): fake member accounts with Vietnamese names spread over every
/// grassroots union, written as an import file and run through the real import pipeline (COPY + merge), so the
/// seed also measures the import. Deterministic phones (05xxxxxxxx); re-running only adds what is missing.
/// </summary>
public sealed class PerfMemberSeeder(ShopHubDbContext db, IMemberImporter importer, IClock clock, ILogger<PerfMemberSeeder> logger)
{
    private static readonly string[] Families = ["Nguyễn", "Trần", "Lê", "Phạm", "Hoàng", "Huỳnh", "Phan", "Vũ", "Võ", "Đặng", "Bùi", "Đỗ", "Hồ", "Ngô", "Dương", "Lý"];
    private static readonly string[] Middles = ["Văn", "Thị", "Hữu", "Đức", "Minh", "Ngọc", "Thanh", "Quang", "Thu", "Xuân", "Hoài", "Gia"];
    private static readonly string[] Givens = ["An", "Bình", "Châu", "Dũng", "Giang", "Hà", "Hải", "Hạnh", "Hiếu", "Hoa", "Hùng", "Hương", "Khoa", "Lan", "Linh",
        "Long", "Mai", "Nam", "Nga", "Phúc", "Quân", "Sơn", "Tâm", "Thảo", "Trang", "Tuấn", "Vy", "Yến"];
    private static readonly string[] Ethnicities = ["Kinh", "Kinh", "Kinh", "Kinh", "Tày", "Thái", "Mường", "Khmer", "Hoa", "Nùng", "H'Mông"];

    /// <param name="unionCodes">Grassroots unions to spread the members over; null = every active grassroots union.</param>
    public async Task SeedAsync(int target, CancellationToken ct, IReadOnlyList<string>? unionCodes = null)
    {
        var have = await db.Users.CountAsync(u => u.Phone != null && u.Phone.StartsWith("05") && u.Email != null && u.Email.EndsWith("@perf.chotet.vn"), ct);
        if (have >= target)
        {
            logger.LogInformation("PERF members already seeded ({Count})", have);
            return;
        }
        var unions = unionCodes?.ToList() ?? await db.UnionOrganizations.AsNoTracking().Where(u => u.IsActive && u.Level == UnionLevel.Grassroots).Select(u => u.Code).ToListAsync(ct);
        if (unions.Count == 0) throw new InvalidOperationException("SH_PERF_MEMBERS cần cây tổ chức công đoàn (chạy cùng dữ liệu mẫu).");
        var rng = new Random(20270101);
        var sb = new StringBuilder("Họ tên*,Số điện thoại*,Email,CCCD,Ngày sinh,Giới tính,Mã đơn vị công đoàn*,Mã tỉnh,Mã xã,Mã đoàn viên,Dân tộc\n");
        for (var i = 0; i < target; i++)
        {
            var female = rng.Next(2) == 0;
            var name = $"{Families[rng.Next(Families.Length)]} {(female ? "Thị" : Middles[rng.Next(Middles.Length)])} {Givens[rng.Next(Givens.Length)]}";
            sb.Append(name).Append(",05").Append((10_000_000 + i).ToString("D8")).Append(",dv").Append(i).Append("@perf.chotet.vn,")
              .Append(200_000_000_000L + i).Append(',').Append($"{rng.Next(1, 29):D2}/{rng.Next(1, 13):D2}/{rng.Next(1965, 2005)}").Append(',')
              .Append(female ? "Nữ" : "Nam").Append(',').Append(unions[i % unions.Count]).Append(",,,PERF").Append(i.ToString("D7")).Append(',')
              .Append(Ethnicities[rng.Next(Ethnicities.Length)]).Append('\n');
        }
        // Rows already there come back as "đã có tài khoản" errors: only the missing ones are added
        var job = new ImportJob(ImportJobKinds.Members, "perf-members.csv", Encoding.UTF8.GetBytes(sb.ToString()), false, null, clock.UtcNow);
        db.ImportJobs.Add(job);
        await db.SaveChangesAsync(ct);
        await importer.RunAsync(job.Id, ct);
        var done = await db.ImportJobs.AsNoTracking().FirstAsync(j => j.Id == job.Id, ct);
        logger.LogInformation("PERF members: {Ok} created, {Failed} skipped ({Status})", done.Succeeded, done.Failed, done.Status);
    }
}
