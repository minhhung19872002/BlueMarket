using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Domain.Gift;

namespace ShopHub.Application.Features.Gift;

public record GiftBalanceMismatch(Guid VoucherId, string Code, long Balance, long FromTransactions);

public record GiftBalanceCheckResult(int Checked, IReadOnlyList<GiftBalanceMismatch> Mismatches, int Repaired);

/// <summary>
/// A voucher balance is kept in place on the voucher row; nothing compared it with its transactions (L248). The balance
/// must be the face value less what was spent (and given up), plus what came back — recomputed here, repaired under the
/// voucher's lock, and reported to the gift admins.
/// </summary>
public sealed class GiftBalanceCheckService(IApplicationDbContext db, AdminAlerts alerts, IClock clock, ILogger<GiftBalanceCheckService> logger)
{
    public async Task<GiftBalanceCheckResult> RunAsync(CancellationToken ct)
    {
        var moves = await db.GiftVoucherTransactions.AsNoTracking().GroupBy(t => t.VoucherId).Select(g => new
        {
            VoucherId = g.Key,
            Out = g.Where(t => t.Kind == GiftTransactionKind.Spend).Sum(t => t.Amount + t.Forfeited),
            In = g.Where(t => t.Kind == GiftTransactionKind.Refund).Sum(t => t.Amount + t.Forfeited),
        }).ToDictionaryAsync(x => x.VoucherId, ct);
        var vouchers = await db.GiftVouchers.AsNoTracking().Select(v => new { v.Id, v.Code, v.FaceValue, v.Balance }).ToListAsync(ct);
        var mismatches = new List<GiftBalanceMismatch>();
        foreach (var v in vouchers)
        {
            var m = moves.GetValueOrDefault(v.Id);
            var expected = Expected(v.FaceValue, m?.Out ?? 0, m?.In ?? 0);
            if (expected != v.Balance) mismatches.Add(new GiftBalanceMismatch(v.Id, v.Code, v.Balance, expected));
        }
        if (mismatches.Count > 0)
            logger.LogError("Gift voucher check: {Mismatches} balances differ from their transactions", mismatches.Count);
        return new GiftBalanceCheckResult(vouchers.Count, mismatches, 0);
    }

    // Refund caps the balance at the face value (GiftVoucher.Refund); a balance never goes below zero
    private static long Expected(long face, long spent, long back) => Math.Clamp(face - spent + back, 0, face);

    public async Task<GiftBalanceCheckResult> RepairAsync(CancellationToken ct)
    {
        var found = await RunAsync(ct);
        var repaired = 0;
        long difference = 0;
        foreach (var m in found.Mismatches)
        {
            // Under the voucher's lock (as a payment / refund takes it), then re-read: a spend in flight is not undone
            await using var tx = await db.BeginTransactionAsync(ct);
            await db.LockAsync($"gift:{m.VoucherId}", ct);
            var voucher = await db.GiftVouchers.SingleAsync(v => v.Id == m.VoucherId, ct);
            var spent = await db.GiftVoucherTransactions.Where(t => t.VoucherId == m.VoucherId && t.Kind == GiftTransactionKind.Spend)
                .SumAsync(t => (long?)(t.Amount + t.Forfeited), ct) ?? 0;
            var back = await db.GiftVoucherTransactions.Where(t => t.VoucherId == m.VoucherId && t.Kind == GiftTransactionKind.Refund)
                .SumAsync(t => (long?)(t.Amount + t.Forfeited), ct) ?? 0;
            var expected = Expected(voucher.FaceValue, spent, back);
            if (voucher.Balance != expected)
            {
                difference += expected - voucher.Balance;
                voucher.CorrectBalance(expected, clock.UtcNow);
                await db.SaveChangesAsync(ct);
                repaired++;
            }
            await tx.CommitAsync(ct);
        }
        if (found.Mismatches.Count > 0)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var day = VietnamTime.ToLocal(clock.UtcNow).ToString("yyyyMMdd", inv);
            await alerts.RaiseAsync(Security.Permissions.GiftManage, Admin.TemplateCatalog.AdminGiftMismatch, new Dictionary<string, string>
            {
                ["mismatches"] = found.Mismatches.Count.ToString(inv), ["repaired"] = repaired.ToString(inv),
                ["difference"] = Domain.Common.Money.Vnd(difference).ToString(),
            }, "/admin/phieu-qua-tang", $"gift-check:{day}", ct);
            await db.SaveChangesAsync(ct);
        }
        return found with { Repaired = repaired };
    }
}
