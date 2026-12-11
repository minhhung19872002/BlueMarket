using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Gift;
using ShopHub.Domain.Gift;
using ShopHub.Domain.Iam;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Seed;

/// <summary>
/// Demo data for UC53 (mua hộ, nhận hộ) and the e-gift vouchers Công đoàn (SPEC 7.1), sample-data path only: a slice of the
/// union tree (TLĐ → LĐLĐ TP Hà Nội → one công đoàn cơ sở), the first sample buyers as members of that grassroots union, a
/// union officer account (phone 0900000301, password printed once like the other sample accounts) and one issued gift batch
/// held by the first five members. Every part checks its own rows and only adds what is missing; nothing is ever overwritten.
/// </summary>
public sealed class UnionDemoSeeder(ShopHubDbContext db, IPasswordHasher hasher, IClock clock, ILogger<UnionDemoSeeder> logger)
{
    public const string ConfederationCode = "TLD";
    public const string ProvincialCode = "LDLD-HN";
    public const string GrassrootsCode = "CDCS-HN-DEMO";
    public const string OfficerPhone = "0900000301";
    public const string OfficerName = "Trần Thu Hương";
    public const string BatchName = "Phiếu quà tặng Tết 2027 (dữ liệu mẫu)";
    public const int Members = 10;
    public const int GiftHolders = 5;
    public const long FaceValue = 500_000;

    public async Task SeedAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var grassroots = await SeedTreeAsync(ct);
        var members = await SeedMembersAsync(grassroots, ct);
        await SeedOfficerAsync(grassroots, now, ct);
        await SeedGiftBatchAsync(members, now, ct);
    }

    private async Task<Guid> SeedTreeAsync(CancellationToken ct)
    {
        var codes = new[] { ConfederationCode, ProvincialCode, GrassrootsCode };
        var existing = await db.UnionOrganizations.IgnoreQueryFilters().Where(o => codes.Contains(o.Code)).ToDictionaryAsync(o => o.Code, ct);
        async Task<Guid> Ensure(string code, string name, UnionLevel level, Guid? parentId, string? province)
        {
            if (existing.TryGetValue(code, out var found)) return found.Id;
            var org = new UnionOrganization(code, name, level, parentId, province);
            db.UnionOrganizations.Add(org);
            await db.SaveChangesAsync(ct);
            return org.Id;
        }

        var root = await Ensure(ConfederationCode, "Tổng Liên đoàn Lao động Việt Nam", UnionLevel.Confederation, null, null);
        var province = await Ensure(ProvincialCode, "Liên đoàn Lao động Thành phố Hà Nội", UnionLevel.Provincial, root, "01");
        return await Ensure(GrassrootsCode, "Công đoàn cơ sở Công ty Dệt may Thăng Long (mẫu)", UnionLevel.Grassroots, province, "01");
    }

    /// <summary>The first sample buyers become imported members of the demo grassroots union (a buyer who already has a profile is left alone).</summary>
    private async Task<List<Guid>> SeedMembersAsync(Guid grassroots, CancellationToken ct)
    {
        var phones = Enumerable.Range(0, Members).Select(IdentitySeeder.BuyerPhone).ToList();
        var users = await db.Users.Where(u => u.Phone != null && phones.Contains(u.Phone)).Select(u => new { u.Id, u.Phone }).ToListAsync(ct);
        var ids = users.Select(u => u.Id).ToList();
        var withProfile = (await db.MemberProfiles.Where(m => ids.Contains(m.UserId)).Select(m => m.UserId).ToListAsync(ct)).ToHashSet();
        var added = 0;
        foreach (var u in users.Where(u => !withProfile.Contains(u.Id)))
        {
            var profile = new MemberProfile(u.Id, MemberSource.Imported);
            profile.SetUnion(grassroots, "01", null);
            profile.SetIdentity($"DVHN{phones.IndexOf(u.Phone!) + 1:D4}", null, null, null, true);
            db.MemberProfiles.Add(profile);
            added++;
        }
        if (added > 0)
        {
            await db.SaveChangesAsync(ct);
            logger.LogInformation("Seeded {Count} demo union member profile(s)", added);
        }
        // Members of the demo union, in phone order
        return await db.MemberProfiles.Where(m => m.UnionOrganizationId == grassroots && ids.Contains(m.UserId))
            .Join(db.Users, m => m.UserId, u => u.Id, (m, u) => new { u.Id, u.Phone })
            .OrderBy(x => x.Phone).Select(x => x.Id).ToListAsync(ct);
    }

    private async Task SeedOfficerAsync(Guid grassroots, DateTimeOffset now, CancellationToken ct)
    {
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Phone == OfficerPhone, ct)) return;
        var password = IdentitySeeder.NewPassword();
        var officer = User.Register(OfficerPhone, null, hasher.Hash(password), OfficerName, now);
        // ATTT 1.3a: the printed password is changed at the first sign-in
        officer.RequirePasswordChange();
        db.Users.Add(officer);
        var profile = new MemberProfile(officer.Id, MemberSource.Imported);
        profile.SetUnion(grassroots, "01", null);
        profile.SetIdentity("CBHN0001", null, null, null, true);
        profile.SetUnionOfficer(true);
        db.MemberProfiles.Add(profile);
        await db.SaveChangesAsync(ct);
        IdentitySeeder.PrintCredentials($"Tài khoản mẫu (cán bộ công đoàn, mua hộ UC53): {OfficerPhone} / {password}");
        logger.LogInformation("Seeded the demo union officer account");
    }

    private async Task SeedGiftBatchAsync(List<Guid> members, DateTimeOffset now, CancellationToken ct)
    {
        if (members.Count == 0 || await db.GiftVoucherBatches.IgnoreQueryFilters().AnyAsync(b => b.Name == BatchName, ct)) return;
        var adminId = await db.Users.Where(u => u.Username == IdentitySeeder.AdminUsername).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);
        var count = await db.GiftVoucherBatches.IgnoreQueryFilters().CountAsync(ct);
        var batch = new GiftVoucherBatch($"PQT-MAU-{count + 1:D4}", now);
        batch.Edit(BatchName, "Đợt phát hành mẫu để trình diễn thanh toán bằng phiếu quà tặng Công đoàn (xác thực OTP).", FaceValue,
            now.AddDays(-1), now.AddDays(120), true, [], false, now);
        db.GiftVoucherBatches.Add(batch);

        var holders = members.Take(GiftHolders).ToList();
        // No notification: the vouchers simply sit in the members' Kho voucher (notification texts come from message templates)
        foreach (var userId in holders) db.GiftVouchers.Add(new GiftVoucher(batch.Id, GiftCodes.New(), userId, FaceValue, batch.ValidTo, now));
        batch.RecordIssue(holders.Count, adminId ?? Guid.Empty, now);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded demo gift batch {Code} with {Count} voucher(s)", batch.Code, holders.Count);
    }
}
