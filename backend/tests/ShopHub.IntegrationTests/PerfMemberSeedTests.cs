using System.Diagnostics;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Domain.Iam;
using ShopHub.Infrastructure.Persistence;
using ShopHub.Infrastructure.Seed;
using ShopHub.IntegrationTests.Infrastructure;
using Xunit.Abstractions;

namespace ShopHub.IntegrationTests;

/// <summary>
/// HSMT 3.2.6 (Phase 17 item 41): the perf seeder creates member accounts through the real import pipeline (COPY + merge)
/// and deploy/db/check-member-import.sql finds no duplicate, no missing field, no wrong relation. 2.000 rows by default
/// (every CI run); SH_PERF_MEMBERS_IT=300000 measures the spec's 300.000 (docs/06-kich-ban-kiem-thu.md).
/// </summary>
[Collection(ApiCollection.Name)]
public class PerfMemberSeedTests(ApiFactory factory, ITestOutputHelper output)
{
    private static string CheckScript()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "deploy", "db", "check-member-import.sql");
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new FileNotFoundException("deploy/db/check-member-import.sql");
    }

    [Fact]
    public async Task Seeded_members_have_no_duplicate_no_missing_field_and_right_relations()
    {
        var target = int.TryParse(Environment.GetEnvironmentVariable("SH_PERF_MEMBERS_IT"), out var n) && n > 0 ? n : 2_000;
        // A few grassroots unions of its own; the members go only there (other tests leave units without a parent behind)
        var codes = new List<string>();
        await factory.WithDbAsync(async db =>
        {
            // What another test may leave behind: a grassroots unit with no parent and no member
            db.UnionOrganizations.Add(new UnionOrganization($"PX{Guid.NewGuid():N}"[..12], "CĐCS lẻ của phép thử khác", UnionLevel.Grassroots, null, "01"));
            var province = new UnionOrganization($"PP{Guid.NewGuid():N}"[..12], "LĐLĐ đo tải", UnionLevel.Provincial, null, "01");
            db.UnionOrganizations.Add(province);
            for (var i = 0; i < 20; i++)
            {
                var unit = new UnionOrganization($"PG{Guid.NewGuid():N}"[..12], $"CĐCS đo tải {i}", UnionLevel.Grassroots, province.Id, "01");
                db.UnionOrganizations.Add(unit);
                codes.Add(unit.Code);
            }
            return await db.SaveChangesAsync();
        });

        var clock = Stopwatch.StartNew();
        using (var services = factory.Services.CreateScope())
            await services.ServiceProvider.GetRequiredService<PerfMemberSeeder>().SeedAsync(target, CancellationToken.None, codes);
        clock.Stop();

        var seeded = await factory.WithDbAsync(db => db.Users.CountAsync(u => u.Email != null && u.Email.EndsWith("@perf.chotet.vn")));
        output.WriteLine($"PerfMemberSeeder: {seeded:N0} tài khoản trong {clock.Elapsed.TotalSeconds:N1} s ({seeded / Math.Max(clock.Elapsed.TotalSeconds, 0.001):N0} dòng/s)");
        seeded.Should().Be(target);

        // The check script, limited to the seeded members (other tests share the database)
        var sql = CheckScript();
        const string scope = "WHERE m.deleted_at IS NULL";
        sql.Should().Contain(scope);
        var index = sql.IndexOf(scope, StringComparison.Ordinal);
        sql = sql[..index] + scope + " AND u.email LIKE '%@perf.chotet.vn'" + sql[(index + scope.Length)..];

        var rows = new List<(string Kind, string Name, long Value)>();
        clock.Restart();
        await factory.WithDbAsync(async db =>
        {
            var connection = db.Database.GetDbConnection();
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 600;
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync()) rows.Add((reader.GetString(0), reader.GetString(1), reader.GetInt64(2)));
        });
        output.WriteLine($"check-member-import.sql: {clock.Elapsed.TotalSeconds:N1} s");
        foreach (var r in rows) output.WriteLine($"  [{r.Kind}] {r.Name}: {r.Value:N0}");

        rows.Where(r => r.Kind == "problems").Should().NotBeEmpty().And.OnlyContain(r => r.Value == 0);
        long Info(string name) => rows.Single(r => r.Kind == "info" && r.Name == name).Value;
        Info("Hồ sơ đoàn viên").Should().Be(target);
        Info("Trong đó nhập từ tệp").Should().Be(target);
        Info("Chờ kích hoạt").Should().Be(target);
        Info("Có CCCD (mã hoá)").Should().Be(target);
        Info("Có ngày sinh (mã hoá)").Should().Be(target);
    }
}
