using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Domain.Iam;
using ShopHub.Infrastructure.Seed;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>ATTT 1.3a (Phase 17 item 32): every account that signs in with a password the system issued changes it first.</summary>
[Collection(ApiCollection.Name)]
public class IssuedPasswordTests(ApiFactory factory)
{
    [Fact]
    public async Task Sample_accounts_seeded_with_a_printed_password_must_change_it_at_the_first_sign_in()
    {
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync(sampleData: true, CancellationToken.None);

        var sample = await factory.WithDbAsync(db => db.Users.AsNoTracking()
            .Where(u => u.Phone != null && (u.Phone.StartsWith("09000000") || u.Phone.StartsWith("09000001") || u.Phone.StartsWith("09000002")))
            .Select(u => new { u.Phone, u.MustChangePassword }).ToListAsync());
        sample.Should().HaveCountGreaterThanOrEqualTo(8);
        sample.Should().OnlyContain(u => u.MustChangePassword, "the seed prints a generated password");
    }

    [Fact]
    public async Task Accounts_still_on_an_issued_password_are_flagged_by_the_backfill_and_chosen_passwords_are_left_alone()
    {
        var hasher = factory.Services.GetRequiredService<IPasswordHasher>();
        var admin = await factory.CreateUserAsync();
        var now = DateTimeOffset.UtcNow;
        User New(string phone) => User.Register(phone, null, hasher.Hash(ApiFactory.DefaultPassword), "Tài khoản cũ", now);
        var demo = New("0900000998");            // demo range, never changed
        var demoChanged = New("0900000997");     // demo range, owner chose a password later
        var byAdmin = New(ApiFactory.NewPhone()); // created by an administrator, never changed
        var self = New(ApiFactory.NewPhone());    // registered with the owner's own password
        await factory.WithDbAsync(async db =>
        {
            db.Users.AddRange(demo, demoChanged, byAdmin, self);
            await db.SaveChangesAsync();
            await db.Users.Where(u => u.Id == byAdmin.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.CreatedBy, admin.Id));
            await db.Users.Where(u => u.Id == demoChanged.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordChangedAt, now.AddDays(2)));
            return 0;
        });

        // Run the migration's statement in a transaction that is rolled back: other tests' accounts stay as they were
        var flags = await factory.WithDbAsync(async db =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlRawAsync(IssuedPasswordBackfill.Sql);
            var ids = new[] { demo.Id, demoChanged.Id, byAdmin.Id, self.Id };
            var result = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.MustChangePassword);
            await tx.RollbackAsync();
            return result;
        });
        flags[demo.Id].Should().BeTrue();
        flags[byAdmin.Id].Should().BeTrue();
        flags[demoChanged.Id].Should().BeFalse();
        flags[self.Id].Should().BeFalse();
    }
}
