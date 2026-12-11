using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Domain.Gift;
using ShopHub.Domain.Iam;
using ShopHub.Infrastructure.Seed;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// Phase 15 (demo for UC53 and SPEC 7.1): the sample-data seed adds a union tree slice, members, a union officer and an issued
/// gift batch; running it again adds nothing, and the officer sees the members of their union.
/// </summary>
[Collection(ApiCollection.Name)]
public class UnionDemoSeedTests(ApiFactory factory)
{
    private async Task SeedAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<UnionDemoSeeder>().SeedAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Demo_union_officer_members_and_gift_batch_are_seeded_once()
    {
        // The sample buyers (sample data is off in the test host): created here when missing
        await factory.WithDbAsync(async db =>
        {
            var hasher = factory.Services.GetRequiredService<IPasswordHasher>();
            for (var i = 0; i < UnionDemoSeeder.Members; i++)
            {
                var phone = IdentitySeeder.BuyerPhone(i);
                if (!await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Phone == phone))
                    db.Users.Add(User.Register(phone, null, hasher.Hash(ApiFactory.DefaultPassword), $"Người mua mẫu {i + 1}", DateTimeOffset.UtcNow));
            }
            return await db.SaveChangesAsync();
        });

        await SeedAsync();
        await SeedAsync();

        var (orgs, officer, members, batches, vouchers) = await factory.WithDbAsync(async db =>
        {
            var o = await db.UnionOrganizations.Where(x => x.Code == UnionDemoSeeder.ConfederationCode || x.Code == UnionDemoSeeder.ProvincialCode
                                                            || x.Code == UnionDemoSeeder.GrassrootsCode).ToListAsync();
            var grassroots = o.Single(x => x.Code == UnionDemoSeeder.GrassrootsCode).Id;
            var off = await db.Users.Where(u => u.Phone == UnionDemoSeeder.OfficerPhone)
                .Join(db.MemberProfiles, u => u.Id, m => m.UserId, (u, m) => new { u.Id, m.IsUnionOfficer, m.UnionOrganizationId }).SingleAsync();
            var m = await db.MemberProfiles.CountAsync(x => x.UnionOrganizationId == grassroots && !x.IsUnionOfficer);
            var b = await db.GiftVoucherBatches.Where(x => x.Name == UnionDemoSeeder.BatchName).ToListAsync();
            var v = await db.GiftVouchers.CountAsync(x => x.BatchId == b[0].Id);
            return (o, off, m, b, v);
        });
        orgs.Should().HaveCount(3);
        orgs.Single(x => x.Code == UnionDemoSeeder.GrassrootsCode).ParentId.Should().Be(orgs.Single(x => x.Code == UnionDemoSeeder.ProvincialCode).Id);
        officer.IsUnionOfficer.Should().BeTrue();
        officer.UnionOrganizationId.Should().Be(orgs.Single(x => x.Code == UnionDemoSeeder.GrassrootsCode).Id);
        members.Should().BeGreaterThanOrEqualTo(UnionDemoSeeder.GiftHolders);
        batches.Should().ContainSingle("gieo lại không tạo đợt thứ hai");
        batches[0].Status.Should().Be(GiftBatchStatus.Issued);
        batches[0].ValidTo.Should().BeAfter(DateTimeOffset.UtcNow.AddDays(60));
        vouchers.Should().Be(UnionDemoSeeder.GiftHolders);

        // The officer (password reset here: the seed prints a random one) sees the demo members to buy for
        await factory.WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(u => u.Id == officer.Id);
            // ATTT 1.3a (Phase 17 item 32): the printed password is changed at the first sign-in
            user.MustChangePassword.Should().BeTrue();
            user.ChangePassword(factory.Services.GetRequiredService<IPasswordHasher>().Hash(ApiFactory.DefaultPassword), DateTimeOffset.UtcNow);
            return await db.SaveChangesAsync();
        });
        var client = factory.Authorized((await factory.LoginAsync(UnionDemoSeeder.OfficerPhone, ApiFactory.DefaultPassword)).AccessToken);
        var me = (await (await client.GetAsync("/api/union/me")).ReadEnvelopeAsync()).Data;
        me.GetProperty("isOfficer").GetBoolean().Should().BeTrue();
        var list = (await (await client.GetAsync("/api/union/members")).ReadEnvelopeAsync()).Data;
        list.GetProperty("totalCount").GetInt32().Should().BeGreaterThanOrEqualTo(UnionDemoSeeder.GiftHolders);
    }
}
