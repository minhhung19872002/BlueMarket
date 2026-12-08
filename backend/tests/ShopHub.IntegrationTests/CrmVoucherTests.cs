using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Promo;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC58 khuyến mãi (CRM): đối tượng theo tỉnh / đơn vị công đoàn, người đã dùng, khoá giá trị khi đã dùng, xoá, bật lại.</summary>
[Collection(ApiCollection.Name)]
public class CrmVoucherTests(ApiFactory factory)
{
    private static object Input(string code, long value, string[]? provinces = null, Guid[]? unions = null) => new
    {
        code, name = "Ưu đãi Chợ Tết", type = "Amount", discountValue = value, discountPercentBp = 0, maxDiscount = (long?)null, minOrder = 0,
        audience = "Everyone", categoryIds = Array.Empty<Guid>(), productIds = Array.Empty<Guid>(),
        startAt = DateTimeOffset.UtcNow.AddMinutes(-5), endAt = DateTimeOffset.UtcNow.AddDays(5), totalQuota = 100, perUserLimit = 1, isPublic = true,
        channel = "All", targetProvinceCodes = provinces ?? [], targetUnionIds = unions ?? [], targetTierIds = Array.Empty<Guid>(),
    };

    private async Task<TestUser> MemberAsync(string province, Guid? union = null)
    {
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            var m = new MemberProfile(user.Id, MemberSource.SelfRegistered);
            m.SetUnion(union, province, null);
            db.MemberProfiles.Add(m);
            return await db.SaveChangesAsync();
        });
        return user;
    }

    private static async Task<string?> ProblemAsync(TestUser user, string code)
    {
        var list = (await (await user.Client.GetAsync($"/api/vouchers?all=true&q={code}")).ReadEnvelopeAsync()).Data;
        var row = list.EnumerateArray().Single(x => x.GetProperty("voucher").Str("code") == code);
        return row.GetProperty("problem").ValueKind == JsonValueKind.Null ? null : row.Str("problem");
    }

    [Fact]
    public async Task Targeted_vouchers_apply_only_to_members_of_the_province_or_union()
    {
        var admin = await factory.CreateUserAsync(Permissions.VoucherManage);
        // Union tree: a provincial federation and one of its unions
        var (parent, child) = await factory.WithDbAsync(async db =>
        {
            var p = new UnionOrganization($"P{Guid.NewGuid():N}"[..10], "LĐLĐ thử", UnionLevel.Provincial, null, "01");
            db.UnionOrganizations.Add(p);
            await db.SaveChangesAsync();
            var c = new UnionOrganization($"C{Guid.NewGuid():N}"[..10], "CĐCS thử", UnionLevel.Grassroots, p.Id, "01");
            db.UnionOrganizations.Add(c);
            await db.SaveChangesAsync();
            return (p.Id, c.Id);
        });

        var byProvince = $"TP{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        (await admin.Client.PostAsJsonAsync("/api/admin/vouchers", Input(byProvince, 10_000, provinces: ["79"]))).EnsureSuccessStatusCode();
        var byUnion = $"TU{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        (await admin.Client.PostAsJsonAsync("/api/admin/vouchers", Input(byUnion, 10_000, unions: [parent]))).EnsureSuccessStatusCode();

        var hcm = await MemberAsync("79", child);
        var hanoi = await MemberAsync("01");
        (await ProblemAsync(hcm, byProvince)).Should().BeNull();
        (await ProblemAsync(hanoi, byProvince)).Should().Contain("tỉnh");
        // A union of the targeted federation is covered
        (await ProblemAsync(hcm, byUnion)).Should().BeNull();
        (await ProblemAsync(hanoi, byUnion)).Should().Contain("đơn vị công đoàn");
    }

    [Fact]
    public async Task Used_vouchers_keep_their_value_cannot_be_deleted_and_list_their_users()
    {
        var admin = await factory.CreateUserAsync(Permissions.VoucherManage);
        var code = $"TV{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        var created = await admin.Client.PostAsJsonAsync("/api/admin/vouchers", Input(code, 20_000));
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var id = Guid.Parse((await created.ReadEnvelopeAsync()).Data.Str("id")!);

        // Unused: the value may change
        (await admin.Client.PutAsJsonAsync($"/api/admin/vouchers/{id}", Input(code, 25_000))).EnsureSuccessStatusCode();

        // One use by a member
        var member = await MemberAsync("01");
        await factory.WithDbAsync(async db =>
        {
            // A use without a real checkout: foreign keys off for this connection only (test database, superuser)
            await db.Database.OpenConnectionAsync();
            await db.Database.ExecuteSqlRawAsync("SET session_replication_role = replica");
            db.VoucherUsages.Add(new VoucherUsage(id, member.Id, Guid.NewGuid(), null, 25_000, DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("SET session_replication_role = origin");
            return await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE promo.vouchers SET used_count = 1 WHERE id = {id}");
        });

        (await admin.Client.PutAsJsonAsync($"/api/admin/vouchers/{id}", Input(code, 30_000))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        // Other fields still editable
        (await admin.Client.PutAsJsonAsync($"/api/admin/vouchers/{id}", Input(code, 25_000, provinces: ["01"]))).EnsureSuccessStatusCode();
        (await admin.Client.DeleteAsync($"/api/admin/vouchers/{id}")).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var usages = (await (await admin.Client.GetAsync($"/api/admin/vouchers/{id}/usages")).ReadEnvelopeAsync()).Data;
        usages.GetProperty("totalCount").GetInt32().Should().Be(1);
        usages.GetProperty("items")[0].Str("phoneMasked").Should().NotBe(member.Phone);

        // Stop, then resume; filters by state
        (await admin.Client.PostAsync($"/api/admin/vouchers/{id}/stop", null)).EnsureSuccessStatusCode();
        var stopped = (await (await admin.Client.GetAsync($"/api/admin/vouchers?q={code}&state=Stopped")).ReadEnvelopeAsync()).Data;
        stopped.GetProperty("totalCount").GetInt32().Should().Be(1);
        // Stopping ends it now: resuming needs a later end time first
        (await admin.Client.PostAsync($"/api/admin/vouchers/{id}/resume", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await admin.Client.PutAsJsonAsync($"/api/admin/vouchers/{id}", Input(code, 25_000, provinces: ["01"]))).EnsureSuccessStatusCode();
        (await admin.Client.PostAsync($"/api/admin/vouchers/{id}/resume", null)).EnsureSuccessStatusCode();
        var running = (await (await admin.Client.GetAsync($"/api/admin/vouchers?q={code}&state=Running")).ReadEnvelopeAsync()).Data;
        running.GetProperty("totalCount").GetInt32().Should().Be(1);

        // An unused voucher can be deleted
        var spare = $"TD{Guid.NewGuid():N}"[..10].ToUpperInvariant();
        var spareId = Guid.Parse((await (await admin.Client.PostAsJsonAsync("/api/admin/vouchers", Input(spare, 5_000))).ReadEnvelopeAsync()).Data.Str("id")!);
        (await admin.Client.DeleteAsync($"/api/admin/vouchers/{spareId}")).EnsureSuccessStatusCode();
        (await factory.WithDbAsync(db => db.Vouchers.AnyAsync(v => v.Id == spareId))).Should().BeFalse();
    }
}
