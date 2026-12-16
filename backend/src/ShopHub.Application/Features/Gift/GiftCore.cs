using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Common;
using ShopHub.Domain.Engage;
using ShopHub.Domain.Gift;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Sales;

namespace ShopHub.Application.Features.Gift;

/// <summary>Voucher codes: "CD" + 13 random characters + 1 check character (no 0/O/1/I), hard to guess, typos caught.</summary>
public static class GiftCodes
{
    public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const string Prefix = "CD";

    public static string New()
    {
        Span<char> body = stackalloc char[13];
        for (var i = 0; i < body.Length; i++) body[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        var core = Prefix + new string(body);
        return core + Check(core);
    }

    public static bool IsValid(string? code) =>
        code is { Length: GiftVoucher.CodeLength } && code.StartsWith(Prefix, StringComparison.Ordinal)
        && code.Skip(2).All(c => Alphabet.Contains(c)) && code[^1] == Check(code[..^1]);

    /// <summary>Weighted sum (position-dependent) mod 32: catches any single wrong character and most swaps.</summary>
    public static char Check(string core)
    {
        var sum = 0;
        for (var i = 0; i < core.Length; i++)
        {
            var v = Alphabet.IndexOf(core[i]);
            sum += (v < 0 ? core[i] : v) * (i % 2 == 0 ? 3 : 1) + i;
        }
        return Alphabet[sum % Alphabet.Length];
    }

    public static string Mask(string code) => code.Length < 8 ? code : code[..4] + new string('•', code.Length - 8) + code[^4..];
}

public record GiftFunds(Guid VoucherId, string Code, long Balance, DateTimeOffset ExpiresAt, IReadOnlyCollection<Guid> ShopIds);
public record GiftNeed(Guid ShopId, long Amount);
public record GiftTake(Guid VoucherId, Guid ShopId, long Amount);
public record GiftAllocation(IReadOnlyList<GiftTake> Takes, long Covered, long Uncovered);

/// <summary>
/// Splits what each shop's order costs over the member's vouchers (pure function). The most constrained orders go
/// first (fewest vouchers valid at that shop), and within an order the most restricted, soonest-expiring vouchers are
/// spent first so the broad ones stay free for the rest.
/// </summary>
public static class GiftAllocator
{
    public static GiftAllocation Allocate(IReadOnlyList<GiftFunds> funds, IReadOnlyList<GiftNeed> needs)
    {
        var left = funds.ToDictionary(f => f.VoucherId, f => f.Balance);
        bool Fits(GiftFunds f, Guid shopId) => f.ShopIds.Count == 0 || f.ShopIds.Contains(shopId);
        var takes = new List<GiftTake>();
        long uncovered = 0;
        foreach (var need in needs.Where(n => n.Amount > 0)
                     .OrderBy(n => funds.Count(f => Fits(f, n.ShopId))).ThenByDescending(n => n.Amount).ThenBy(n => n.ShopId))
        {
            var rest = need.Amount;
            foreach (var f in funds.Where(f => Fits(f, need.ShopId))
                         .OrderBy(f => f.ShopIds.Count == 0 ? 1 : 0).ThenBy(f => f.ExpiresAt).ThenBy(f => f.Code))
            {
                if (rest == 0) break;
                var take = Math.Min(rest, left[f.VoucherId]);
                if (take <= 0) continue;
                left[f.VoucherId] -= take;
                rest -= take;
                takes.Add(new GiftTake(f.VoucherId, need.ShopId, take));
            }
            uncovered += rest;
        }
        return new GiftAllocation(takes, takes.Sum(t => t.Amount), uncovered);
    }
}

/// <summary>Reads, spends and refunds e-gift voucher balances (SPEC 7.1). Spending and refunds run in the caller's transaction.</summary>
public sealed class GiftWallet(IApplicationDbContext db, ISystemParameters parameters)
{
    /// <summary>The owner's vouchers that can pay now (optionally only <paramref name="ids"/>).</summary>
    public async Task<List<GiftFunds>> UsableAsync(Guid ownerId, IReadOnlyCollection<Guid>? ids, DateTimeOffset now, CancellationToken ct)
    {
        var rows = await (from v in db.GiftVouchers.AsNoTracking()
                          join b in db.GiftVoucherBatches.AsNoTracking() on v.BatchId equals b.Id
                          where v.OwnerUserId == ownerId && v.Status == GiftVoucherStatus.Active && v.Balance > 0 && v.ExpiresAt > now
                                && b.Status == GiftBatchStatus.Issued && b.ValidFrom <= now
                          select new { v.Id, v.Code, v.Balance, v.ExpiresAt, b.ShopIds }).ToListAsync(ct);
        if (ids is { Count: > 0 }) rows = rows.Where(r => ids.Contains(r.Id)).ToList();
        return rows.Select(r => new GiftFunds(r.Id, r.Code, r.Balance, r.ExpiresAt, r.ShopIds)).ToList();
    }

    /// <summary>
    /// Pays <paramref name="orders"/> (each its whole grand total) from the owner's chosen vouchers. Each voucher row is
    /// locked first (in id order), re-read and checked, so two checkouts can never spend the same balance twice.
    /// </summary>
    public async Task SpendAsync(Guid ownerId, IReadOnlyCollection<Guid> voucherIds, IReadOnlyList<Order> orders, Guid actorUserId,
        Guid? placedBy, DateTimeOffset now, CancellationToken ct)
    {
        if (voucherIds.Count == 0) throw new BusinessRuleException("Vui lòng chọn phiếu quà tặng để thanh toán.");
        foreach (var id in voucherIds.Distinct().OrderBy(x => x)) await db.LockAsync($"gift:{id}", ct);
        var funds = await UsableAsync(ownerId, voucherIds, now, ct);
        var allocation = GiftAllocator.Allocate(funds, orders.Select(o => new GiftNeed(o.ShopId, o.GrandTotal)).ToList());
        if (allocation.Uncovered > 0)
            throw new ConflictException($"Số dư phiếu quà tặng áp dụng được còn thiếu {Money.Vnd(allocation.Uncovered)} cho đơn này.", "GIFT_INSUFFICIENT");

        var ids = allocation.Takes.Select(t => t.VoucherId).Distinct().ToList();
        var vouchers = await db.GiftVouchers.Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var batchIds = vouchers.Values.Select(v => v.BatchId).Distinct().ToList();
        var multiUse = await db.GiftVoucherBatches.Where(b => batchIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, b => b.MultiUse, ct);
        foreach (var take in allocation.Takes)
        {
            var voucher = vouchers[take.VoucherId];
            var order = orders.First(o => o.ShopId == take.ShopId);
            // A single-use voucher gives up what is left with this payment: recorded, so a cancelled order gets it back (L247)
            var forfeited = multiUse[voucher.BatchId] ? 0 : voucher.Balance - take.Amount;
            voucher.Spend(take.Amount, multiUse[voucher.BatchId], now);
            db.GiftVoucherTransactions.Add(new GiftVoucherTransaction(voucher.Id, GiftTransactionKind.Spend, take.Amount, order.Id, order.ShopId,
                actorUserId, placedBy, $"Thanh toán đơn {order.Code}", now, Math.Max(0, forfeited)));
        }
    }

    /// <summary>
    /// Gives <paramref name="amount"/> of an order back to the vouchers that paid it (the last spent first), never more
    /// than each one paid. Returns what was given back.
    /// </summary>
    public async Task<long> RefundAsync(Order order, long amount, Guid actorUserId, string note, DateTimeOffset now, CancellationToken ct)
    {
        if (amount <= 0) return 0;
        // Serialised per order BEFORE reading what is still open: two returns of one order refunded at the same time each
        // read the same open amounts and gave one voucher back more than it paid (L246)
        await db.LockAsync($"gift-refund:{order.Id}", ct);
        var moves = await db.GiftVoucherTransactions.AsNoTracking().Where(t => t.OrderId == order.Id).ToListAsync(ct);
        var open = moves.GroupBy(t => t.VoucherId)
            .Select(g => (VoucherId: g.Key, Last: g.Where(t => t.Kind == GiftTransactionKind.Spend).Select(t => t.CreatedAt).DefaultIfEmpty().Max(),
                Open: g.Where(t => t.Kind == GiftTransactionKind.Spend).Sum(t => t.Amount) - g.Where(t => t.Kind == GiftTransactionKind.Refund).Sum(t => t.Amount),
                Forfeit: g.Where(t => t.Kind == GiftTransactionKind.Spend).Sum(t => t.Forfeited) - g.Where(t => t.Kind == GiftTransactionKind.Refund).Sum(t => t.Forfeited)))
            .Where(x => x.Open > 0).OrderByDescending(x => x.Last).ThenBy(x => x.VoucherId).ToList();
        foreach (var id in open.Select(o => o.VoucherId).OrderBy(x => x)) await db.LockAsync($"gift:{id}", ct);
        var grace = (int)await parameters.GetIntAsync(ParameterKeys.GiftRefundGraceDays, ct);
        long given = 0;
        foreach (var (voucherId, _, openAmount, forfeit) in open)
        {
            var back = Math.Min(openAmount, amount - given);
            if (back <= 0) break;
            var voucher = await db.GiftVouchers.SingleAsync(v => v.Id == voucherId, ct);
            // A revoked voucher (or batch) takes nothing back: the money stays with the fund
            if (voucher.Status == GiftVoucherStatus.Revoked) continue;
            // Given back whole (a cancel, a full return): a single-use voucher also gets back what it gave up (L247)
            var restored = back == openAmount ? Math.Max(0, forfeit) : 0;
            voucher.Refund(back + restored, grace, now);
            db.GiftVoucherTransactions.Add(new GiftVoucherTransaction(voucherId, GiftTransactionKind.Refund, back, order.Id, order.ShopId,
                actorUserId, null, note, now, restored));
            given += back;
        }
        return given;
    }

    /// <summary>
    /// Refunds <paramref name="amount"/> of a voucher-paid order and records where it went (Q60, the Shopee rule: money goes back to
    /// what paid it, and a voucher that is no longer valid takes nothing back). What the vouchers took is a GiftVoucher refund;
    /// what a revoked voucher could not take stays with the TLĐ fund as a GiftFundRetained refund, and the buyer is told so.
    /// </summary>
    public async Task<IReadOnlyList<Refund>> RefundOrderAsync(Order order, long amount, Guid actorUserId, string note, string reason,
        Guid? returnId, DateTimeOffset now, CancellationToken ct)
    {
        var given = await RefundAsync(order, amount, actorUserId, note, now, ct);
        var rows = new List<Refund>();
        if (given > 0)
        {
            var back = new Refund(order.Id, null, given, RefundDestination.GiftVoucher, reason, now);
            back.Complete(true, "PHIEU-QUA-TANG", now);
            rows.Add(back);
        }
        var kept = amount - given;
        if (kept > 0)
        {
            var why = $"{reason} — phiếu quà tặng đã thu hồi, không hoàn";
            var retained = new Refund(order.Id, null, kept, RefundDestination.GiftFundRetained, why.Length > 300 ? why[..300] : why, now);
            retained.Complete(true, "PHIEU-DA-THU-HOI", now);
            rows.Add(retained);
            db.Notifications.Add(new Notification(order.BuyerId, NotificationCategory.Wallet, "Phiếu quà tặng đã thu hồi — không hoàn tiền",
                $"Đơn {order.Code}: {Money.Vnd(kept)} trả bằng phiếu quà tặng Công đoàn không được hoàn vì phiếu đã bị thu hồi"
                + (given > 0 ? $"; {Money.Vnd(given)} đã hoàn về phiếu còn hiệu lực." : "."),
                $"/tai-khoan/don-mua/{order.Code}", "order", order.Id, now, $"gift-retained:{order.Id}:{returnId?.ToString() ?? "cancel"}"));
        }
        foreach (var row in rows)
        {
            if (returnId is { } id) row.LinkReturn(id);
            db.Refunds.Add(row);
        }
        return rows;
    }
}

/// <summary>UC53: which members a union officer may buy for — their own organisation and every one below it (Q8).</summary>
public sealed class UnionScope(IApplicationDbContext db)
{
    public async Task<HashSet<Guid>> ManagedOrgsAsync(Guid officerId, CancellationToken ct)
    {
        var profile = await db.MemberProfiles.AsNoTracking().FirstOrDefaultAsync(m => m.UserId == officerId, ct);
        if (profile is not { IsUnionOfficer: true, UnionOrganizationId: { } root })
            throw new ForbiddenException("Chỉ cán bộ công đoàn cơ sở mới được mua hộ, nhận hộ cho đoàn viên.");
        var tree = await db.UnionOrganizations.AsNoTracking().Select(o => new { o.Id, o.ParentId }).ToListAsync(ct);
        var children = tree.Where(o => o.ParentId != null).ToLookup(o => o.ParentId!.Value, o => o.Id);
        var result = new HashSet<Guid> { root };
        var queue = new Queue<Guid>([root]);
        while (queue.Count > 0)
            foreach (var child in children[queue.Dequeue()])
                if (result.Add(child)) queue.Enqueue(child);
        return result;
    }

    /// <summary>The member the officer is buying for, or 404: a member outside the officer's unions (or a caller who is no officer) is not
    /// told the member exists — the same answer as any other buyer's data.</summary>
    public async Task<(User User, MemberProfile Profile)> RequireMemberAsync(Guid officerId, Guid memberId, CancellationToken ct)
    {
        if (memberId == officerId) throw new BusinessRuleException("Không thể mua hộ cho chính mình.");
        HashSet<Guid> orgs;
        try { orgs = await ManagedOrgsAsync(officerId, ct); }
        catch (ForbiddenException) { throw new NotFoundException("Không tìm thấy đoàn viên."); }
        var row = await (from p in db.MemberProfiles.AsNoTracking()
                         join u in db.Users.AsNoTracking() on p.UserId equals u.Id
                         where p.UserId == memberId
                         select new { u, p }).FirstOrDefaultAsync(ct)
                  ?? throw new NotFoundException("Không tìm thấy đoàn viên.");
        if (row.p.UnionOrganizationId is not { } org || !orgs.Contains(org))
            throw new NotFoundException("Không tìm thấy đoàn viên.");
        return (row.u, row.p);
    }
}
