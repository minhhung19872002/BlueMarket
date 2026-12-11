using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Gift;
using ShopHub.Application.Security;
using ShopHub.Domain.Gift;
using ShopHub.Domain.Iam;
using ShopHub.Infrastructure.Persistence;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>Phase 16 A: money of the union gift vouchers under concurrent requests (L245).</summary>
[Collection(ApiCollection.Name)]
public class GiftConcurrencyTests(ApiFactory factory)
{
    private async Task<Guid> OrgAsync() => await factory.WithDbAsync(async db =>
    {
        var org = new UnionOrganization($"CD{Guid.NewGuid():N}"[..12].ToUpperInvariant(), $"Công đoàn song song {Guid.NewGuid():N}"[..30],
            UnionLevel.Grassroots, null, "01");
        db.UnionOrganizations.Add(org);
        await db.SaveChangesAsync();
        return org.Id;
    });

    private async Task MemberAsync(Guid orgId)
    {
        var user = await factory.CreateUserAsync();
        await factory.WithDbAsync(async db =>
        {
            var p = new MemberProfile(user.Id, MemberSource.Imported);
            p.SetUnion(orgId, "01", null);
            db.MemberProfiles.Add(p);
            return await db.SaveChangesAsync();
        });
    }

    /// <summary>A batch and one voucher of it, written straight to the database.</summary>
    private async Task<(Guid BatchId, Guid VoucherId)> VoucherAsync(long face = 100_000)
    {
        var owner = await factory.CreateUserAsync();
        return await factory.WithDbAsync(async db =>
        {
            var now = DateTimeOffset.UtcNow;
            var batch = new GiftVoucherBatch($"GB{Guid.NewGuid():N}"[..12].ToUpperInvariant(), now);
            batch.Edit("Đợt thử song song", null, face, now.AddDays(-60), now.AddDays(30), true, [], false, now);
            db.GiftVoucherBatches.Add(batch);
            var voucher = new GiftVoucher(batch.Id, GiftCodes.New(), owner.Id, face, now.AddDays(30), now);
            db.GiftVouchers.Add(voucher);
            await db.SaveChangesAsync();
            return (batch.Id, voucher.Id);
        });
    }

    /// <summary>Polls a condition until it holds (bounded): no fixed sleeps in these tests.</summary>
    private static async Task<bool> WaitUntilAsync(Func<Task<bool>> condition, TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < until)
        {
            if (await condition()) return true;
            await Task.Delay(50);
        }
        return await condition();
    }

    [Fact]
    public async Task An_advisory_lock_outside_a_transaction_is_refused()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var outside = () => db.LockAsync("phase16:no-transaction", CancellationToken.None);
        await outside.Should().ThrowAsync<InvalidOperationException>().WithMessage("*open transaction*");

        await using var tx = await db.BeginTransactionAsync(CancellationToken.None);
        await db.LockAsync("phase16:in-transaction", CancellationToken.None);
        await tx.CommitAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Issuing_a_batch_clicked_three_times_at_once_issues_each_member_once_and_counts_right()
    {
        var org = await OrgAsync();
        for (var i = 0; i < 5; i++) await MemberAsync(org);
        var admin = await factory.ClientWithPermissionsAsync(Permissions.GiftManage, Permissions.GiftView);
        var created = await admin.PostAsJsonAsync("/api/admin/gift/batches", new
        {
            name = "Phát hành song song", description = (string?)null, faceValue = 50_000, validFrom = DateTimeOffset.UtcNow.AddMinutes(-5),
            validTo = DateTimeOffset.UtcNow.AddDays(30), multiUse = true, shopIds = (Guid[]?)null, notifySms = false,
        });
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var batchId = Guid.Parse((await created.ReadEnvelopeAsync()).Data.GetString()!);

        var clicks = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ =>
            admin.PostAsJsonAsync($"/api/admin/gift/batches/{batchId}/issue", new { target = "Organizations", organizationIds = new[] { org } })));
        foreach (var c in clicks) c.StatusCode.Should().Be(HttpStatusCode.OK, await c.Content.ReadAsStringAsync());
        var issued = 0;
        foreach (var c in clicks) issued += (await c.ReadEnvelopeAsync()).Data.GetProperty("issued").GetInt32();
        issued.Should().Be(5, "the clicks after the first find every member already holding one");

        var (vouchers, batch) = await factory.WithDbAsync(async db => (
            await db.GiftVouchers.CountAsync(v => v.BatchId == batchId),
            await db.GiftVoucherBatches.AsNoTracking().SingleAsync(b => b.Id == batchId)));
        vouchers.Should().Be(5);
        batch.IssuedCount.Should().Be(5);
        batch.IssuedValue.Should().Be(5 * 50_000);
        batch.Status.Should().Be(GiftBatchStatus.Issued);
    }

    [Fact]
    public async Task Overlapping_settlement_periods_made_at_once_settle_the_shared_days_once()
    {
        var store = await factory.CreateStoreAsync();
        var (_, voucherId) = await VoucherAsync();
        var day0 = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(-40);
        await factory.WithDbAsync(async db =>
        {
            foreach (var d in new[] { 2, 7, 12 })
            {
                var at = new DateTimeOffset(day0.AddDays(d).ToDateTime(new TimeOnly(5, 0)), TimeSpan.Zero);
                db.GiftVoucherTransactions.Add(new GiftVoucherTransaction(voucherId, GiftTransactionKind.Spend, 10_000, Guid.NewGuid(), store.ShopId,
                    Guid.NewGuid(), null, "Thanh toán thử", at));
            }
            return await db.SaveChangesAsync();
        });
        var admin = await factory.ClientWithPermissionsAsync(Permissions.GiftManage, Permissions.GiftView);
        var periods = new[] { (1, 10), (5, 15), (6, 13) };
        var made = await Task.WhenAll(periods.Select(p =>
            admin.PostAsJsonAsync("/api/admin/gift/settlements", new { from = day0.AddDays(p.Item1), to = day0.AddDays(p.Item2) })));
        foreach (var m in made) m.StatusCode.Should().Be(HttpStatusCode.OK, await m.Content.ReadAsStringAsync());

        var settled = await factory.WithDbAsync(db => db.GiftSettlements.AsNoTracking().Where(s => s.ShopId == store.ShopId).ToListAsync());
        settled.Should().HaveCount(1, "the three periods overlap, so only the first one made may settle this shop");
    }

    [Fact]
    public async Task Revoking_a_voucher_waits_for_a_payment_that_holds_it()
    {
        var (_, voucherId) = await VoucherAsync();

        // A payment in progress: its transaction holds the voucher lock (as GiftWallet.SpendAsync does)
        using var paying = factory.Services.CreateScope();
        var payDb = paying.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var tx = await payDb.BeginTransactionAsync(CancellationToken.None);
        await payDb.LockAsync($"gift:{voucherId}", CancellationToken.None);

        var revoke = Task.Run(async () =>
        {
            using var scope = factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ISender>().Send(new RevokeGiftVoucherCommand(voucherId));
        });
        var waiting = await WaitUntilAsync(async () => await factory.WithDbAsync(db => db.Database
            .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND wait_event = 'advisory'")
            .SingleAsync()) > 0, TimeSpan.FromSeconds(10));
        waiting.Should().BeTrue("the revoke must queue behind the payment's lock");
        revoke.IsCompleted.Should().BeFalse();
        (await factory.WithDbAsync(db => db.GiftVouchers.AsNoTracking().SingleAsync(v => v.Id == voucherId))).Status.Should().Be(GiftVoucherStatus.Active);

        await tx.CommitAsync(CancellationToken.None);
        await tx.DisposeAsync();
        await revoke.WaitAsync(TimeSpan.FromSeconds(30));
        (await factory.WithDbAsync(db => db.GiftVouchers.AsNoTracking().SingleAsync(v => v.Id == voucherId))).Status.Should().Be(GiftVoucherStatus.Revoked);
    }

    [Fact]
    public async Task A_voucher_write_based_on_a_stale_read_is_refused()
    {
        var (batchId, voucherId) = await VoucherAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopHubDbContext>();
        var stale = await db.GiftVouchers.SingleAsync(v => v.Id == voucherId);
        // The batch is revoked in between (a set-based update, as RevokeGiftBatchHandler does)
        await factory.WithDbAsync(other => other.GiftVouchers.Where(v => v.BatchId == batchId)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Status, GiftVoucherStatus.Revoked)));
        stale.Spend(10_000, true, DateTimeOffset.UtcNow);
        var save = () => db.SaveChangesAsync();
        await save.Should().ThrowAsync<DbUpdateConcurrencyException>();
    }

    /// <summary>An order known only by id and shop: all GiftWallet.RefundAsync reads of it.</summary>
    private static Domain.Sales.Order FakeOrder(Guid id, Guid shopId)
    {
        var order = (Domain.Sales.Order)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Domain.Sales.Order));
        typeof(Domain.Common.Entity).GetProperty(nameof(Domain.Common.Entity.Id))!.SetValue(order, id);
        typeof(Domain.Sales.Order).GetProperty(nameof(Domain.Sales.Order.ShopId))!.SetValue(order, shopId);
        return order;
    }

    [Fact]
    public async Task Refunds_of_one_order_made_at_the_same_time_give_each_voucher_back_at_most_what_it_paid()
    {
        // V1 paid 70.000 and V2 paid 30.000 of one order; three returns refund 40.000 + 30.000 + 30.000 at once (L246)
        var (_, v1) = await VoucherAsync();
        var (_, v2) = await VoucherAsync();
        var orderId = Guid.NewGuid();
        var shopId = Guid.NewGuid();
        await factory.WithDbAsync(async db =>
        {
            var at = DateTimeOffset.UtcNow.AddMinutes(-10);
            foreach (var (id, paid) in new[] { (v1, 70_000L), (v2, 30_000L) })
            {
                var v = await db.GiftVouchers.SingleAsync(x => x.Id == id);
                v.Spend(paid, true, at);
                db.GiftVoucherTransactions.Add(new GiftVoucherTransaction(id, GiftTransactionKind.Spend, paid, orderId, shopId, Guid.NewGuid(), null, "Thanh toán thử", at));
                at = at.AddMinutes(1);
            }
            return await db.SaveChangesAsync();
        });

        var refunded = await Task.WhenAll(new[] { 40_000L, 30_000L, 30_000L }.Select(amount => Task.Run(async () =>
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            await using var tx = await db.BeginTransactionAsync(CancellationToken.None);
            var given = await scope.ServiceProvider.GetRequiredService<GiftWallet>()
                .RefundAsync(FakeOrder(orderId, shopId), amount, Guid.NewGuid(), "Hoàn trả hàng thử", DateTimeOffset.UtcNow, CancellationToken.None);
            await db.SaveChangesAsync(CancellationToken.None);
            await tx.CommitAsync(CancellationToken.None);
            return given;
        })));
        refunded.Sum().Should().Be(100_000);

        var back = await factory.WithDbAsync(db => db.GiftVoucherTransactions.AsNoTracking()
            .Where(t => t.OrderId == orderId && t.Kind == GiftTransactionKind.Refund)
            .GroupBy(t => t.VoucherId).Select(g => new { g.Key, Sum = g.Sum(t => t.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Sum));
        back.GetValueOrDefault(v1).Should().Be(70_000);
        back.GetValueOrDefault(v2).Should().Be(30_000);
        var balances = await factory.WithDbAsync(db => db.GiftVouchers.AsNoTracking().Where(v => v.Id == v1 || v.Id == v2).ToDictionaryAsync(v => v.Id, v => v.Balance));
        balances[v1].Should().Be(100_000);
        balances[v2].Should().Be(100_000);
    }

    private static Domain.Sales.Order PaidOrder(Guid shopId, long total)
    {
        var order = FakeOrder(Guid.NewGuid(), shopId);
        typeof(Domain.Sales.Order).GetProperty(nameof(Domain.Sales.Order.GrandTotal))!.SetValue(order, total);
        typeof(Domain.Sales.Order).GetProperty(nameof(Domain.Sales.Order.Code))!.SetValue(order, $"DH{Random.Shared.Next(100000, 999999)}");
        return order;
    }

    private async Task<(Guid Owner, Guid VoucherId)> SingleUseVoucherAsync(long face)
    {
        var owner = await factory.CreateUserAsync();
        return await factory.WithDbAsync(async db =>
        {
            var now = DateTimeOffset.UtcNow;
            var batch = new GiftVoucherBatch($"GB{Guid.NewGuid():N}"[..12].ToUpperInvariant(), now);
            batch.Edit("Đợt dùng một lần", null, face, now.AddDays(-1), now.AddDays(30), false, [], false, now);
            batch.RecordIssue(1, owner.Id, now);
            db.GiftVoucherBatches.Add(batch);
            var voucher = new GiftVoucher(batch.Id, GiftCodes.New(), owner.Id, face, now.AddDays(30), now);
            db.GiftVouchers.Add(voucher);
            await db.SaveChangesAsync();
            return (owner.Id, voucher.Id);
        });
    }

    private async Task InTransactionAsync(Func<IServiceProvider, Task> work)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        await using var tx = await db.BeginTransactionAsync(CancellationToken.None);
        await work(scope.ServiceProvider);
        await db.SaveChangesAsync(CancellationToken.None);
        await tx.CommitAsync(CancellationToken.None);
    }

    private async Task<GiftVoucher> ReadVoucherAsync(Guid id) => await factory.WithDbAsync(db => db.GiftVouchers.AsNoTracking().SingleAsync(v => v.Id == id));

    [Fact]
    public async Task A_cancelled_order_paid_with_a_single_use_voucher_gives_back_the_whole_face_value()
    {
        // L247: a 500.000 single-use voucher paid a 50.000 order; the order is cancelled → the member has 500.000 again, not 50.000
        var (owner, voucherId) = await SingleUseVoucherAsync(500_000);
        var order = PaidOrder(Guid.NewGuid(), 50_000);
        await InTransactionAsync(sp => sp.GetRequiredService<GiftWallet>().SpendAsync(owner, [voucherId], [order], owner, null, DateTimeOffset.UtcNow, CancellationToken.None));
        (await ReadVoucherAsync(voucherId)).Balance.Should().Be(0);

        await InTransactionAsync(sp => sp.GetRequiredService<GiftWallet>().RefundAsync(order, 50_000, owner, "Hoàn do huỷ đơn", DateTimeOffset.UtcNow, CancellationToken.None));
        var back = await ReadVoucherAsync(voucherId);
        back.Balance.Should().Be(500_000);
        back.Status.Should().Be(GiftVoucherStatus.Active);
    }

    [Fact]
    public async Task A_partial_return_of_a_single_use_payment_gives_back_only_what_was_returned()
    {
        var (owner, voucherId) = await SingleUseVoucherAsync(500_000);
        var order = PaidOrder(Guid.NewGuid(), 50_000);
        await InTransactionAsync(sp => sp.GetRequiredService<GiftWallet>().SpendAsync(owner, [voucherId], [order], owner, null, DateTimeOffset.UtcNow, CancellationToken.None));
        await InTransactionAsync(sp => sp.GetRequiredService<GiftWallet>().RefundAsync(order, 20_000, owner, "Trả một phần", DateTimeOffset.UtcNow, CancellationToken.None));
        (await ReadVoucherAsync(voucherId)).Balance.Should().Be(20_000, "the voucher was used: what it gave up stays given up while the order stands");
        // The rest of the order comes back later: now it is given back whole, with what the voucher gave up
        await InTransactionAsync(sp => sp.GetRequiredService<GiftWallet>().RefundAsync(order, 30_000, owner, "Trả nốt", DateTimeOffset.UtcNow, CancellationToken.None));
        (await ReadVoucherAsync(voucherId)).Balance.Should().Be(500_000);
    }

    [Fact]
    public async Task The_nightly_check_puts_a_drifted_voucher_balance_back_to_what_its_transactions_say_and_alerts()
    {
        // L248: a balance edited in place (bug, manual SQL) stayed wrong for ever: nothing compared it with the transactions
        var admin = await factory.CreateUserAsync(Permissions.GiftManage);
        var (owner, voucherId) = await SingleUseVoucherAsync(500_000);
        var order = PaidOrder(Guid.NewGuid(), 50_000);
        await InTransactionAsync(sp => sp.GetRequiredService<GiftWallet>().SpendAsync(owner, [voucherId], [order], owner, null, DateTimeOffset.UtcNow, CancellationToken.None));
        await InTransactionAsync(sp => sp.GetRequiredService<GiftWallet>().RefundAsync(order, 50_000, owner, "Hoàn do huỷ đơn", DateTimeOffset.UtcNow, CancellationToken.None));
        await factory.WithDbAsync(db => db.GiftVouchers.Where(v => v.Id == voucherId).ExecuteUpdateAsync(u => u.SetProperty(v => v.Balance, 123_000L)));

        using var scope = factory.Services.CreateScope();
        var check = scope.ServiceProvider.GetRequiredService<GiftBalanceCheckService>();
        (await check.RunAsync(CancellationToken.None)).Mismatches.Should().Contain(m => m.VoucherId == voucherId && m.Balance == 123_000 && m.FromTransactions == 500_000);
        var repaired = await check.RepairAsync(CancellationToken.None);
        repaired.Repaired.Should().BeGreaterThanOrEqualTo(1);

        (await ReadVoucherAsync(voucherId)).Balance.Should().Be(500_000);
        (await check.RunAsync(CancellationToken.None)).Mismatches.Should().NotContain(m => m.VoucherId == voucherId);
        (await factory.WithDbAsync(db => db.Notifications.CountAsync(n => n.UserId == admin.Id && n.Title.Contains("phiếu quà tặng")))).Should().Be(1);
    }

    [Fact]
    public async Task A_batch_never_issues_past_its_cap_and_the_cap_cannot_go_below_what_was_issued()
    {
        // L249: SPEC 7.1 "số lượng" — a batch had no cap: issuing to a wide target had no budget limit
        var org = await OrgAsync();
        for (var i = 0; i < 5; i++) await MemberAsync(org);
        var admin = await factory.ClientWithPermissionsAsync(Permissions.GiftManage, Permissions.GiftView);
        object Body(int? max) => new
        {
            name = "Đợt có trần", description = (string?)null, faceValue = 100_000, validFrom = DateTimeOffset.UtcNow.AddMinutes(-5),
            validTo = DateTimeOffset.UtcNow.AddDays(30), multiUse = true, shopIds = (Guid[]?)null, notifySms = false, maxVouchers = max,
        };
        var created = await admin.PostAsJsonAsync("/api/admin/gift/batches", Body(3));
        created.StatusCode.Should().Be(HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var batchId = Guid.Parse((await created.ReadEnvelopeAsync()).Data.GetString()!);
        var issueBody = new { target = "Organizations", organizationIds = new[] { org } };

        var over = await admin.PostAsJsonAsync($"/api/admin/gift/batches/{batchId}/issue", issueBody);
        over.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await over.Content.ReadAsStringAsync()).Should().Contain("chỉ còn phát được 3");
        (await factory.WithDbAsync(db => db.GiftVouchers.CountAsync(v => v.BatchId == batchId))).Should().Be(0, "nothing is issued past the cap");

        (await admin.PutAsJsonAsync($"/api/admin/gift/batches/{batchId}", Body(5))).StatusCode.Should().Be(HttpStatusCode.OK);
        var ok = await admin.PostAsJsonAsync($"/api/admin/gift/batches/{batchId}/issue", issueBody);
        ok.StatusCode.Should().Be(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        var detail = (await (await admin.GetAsync($"/api/admin/gift/batches/{batchId}")).ReadEnvelopeAsync()).Data;
        detail.GetProperty("issuedCount").GetInt32().Should().Be(5);
        detail.GetProperty("maxVouchers").GetInt32().Should().Be(5);

        var lower = await admin.PutAsJsonAsync($"/api/admin/gift/batches/{batchId}", Body(4));
        ((int)lower.StatusCode).Should().BeInRange(400, 409);
        (await lower.Content.ReadAsStringAsync()).Should().Contain("không được thấp hơn số đã phát");
    }
}
