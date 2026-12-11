using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Domain.Common;
using ShopHub.Domain.Gift;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Features.Gift;

// ---------- SPEC 7.1: đối soát với cửa hàng ----------

public record GiftShopRowDto(Guid ShopId, string ShopName, string? TaxCode, long Spent, long Refunded, long Net, int Orders, Guid? SettlementId,
    bool? SettlementPaid);

public record GiftShopReportDto(DateOnly From, DateOnly To, long Spent, long Refunded, long Net, int Orders, IReadOnlyList<GiftShopRowDto> Rows);

public record GiftShopReportQuery(DateOnly From, DateOnly To, string? Keyword) : IRequest<GiftShopReportDto>;

public sealed class GiftShopReportValidator : AbstractValidator<GiftShopReportQuery>
{
    public GiftShopReportValidator() =>
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage("Ngày kết thúc phải sau ngày bắt đầu.")
            .Must((x, to) => to.DayNumber - x.From.DayNumber <= 366).WithMessage("Kỳ đối soát tối đa 1 năm.");
}

public sealed class GiftShopReportHandler(IApplicationDbContext db) : IRequestHandler<GiftShopReportQuery, GiftShopReportDto>
{
    public async Task<GiftShopReportDto> Handle(GiftShopReportQuery q, CancellationToken ct)
    {
        var rows = await RowsAsync(db, q.From, q.To, ct);
        if (!string.IsNullOrWhiteSpace(q.Keyword))
        {
            var k = Slug.Fold(q.Keyword.Trim()).ToLowerInvariant();
            rows = rows.Where(r => Slug.Fold(r.ShopName).ToLowerInvariant().Contains(k) || r.TaxCode == q.Keyword.Trim()).ToList();
        }
        return new GiftShopReportDto(q.From, q.To, rows.Sum(r => r.Spent), rows.Sum(r => r.Refunded), rows.Sum(r => r.Net), rows.Sum(r => r.Orders), rows);
    }

    /// <summary>Spends and refunds of the period by shop (Vietnam days), the matching settlement if one was made.</summary>
    public static async Task<List<GiftShopRowDto>> RowsAsync(IApplicationDbContext db, DateOnly from, DateOnly to, CancellationToken ct, Guid? shopId = null)
    {
        var start = VietnamTime.StartOf(from);
        var end = VietnamTime.StartOf(to.AddDays(1));
        var transactions = db.GiftVoucherTransactions.AsNoTracking().Where(t => t.CreatedAt >= start && t.CreatedAt < end);
        if (shopId is { } only) transactions = transactions.Where(t => t.ShopId == only);
        var sums = await transactions
            .GroupBy(t => new { t.ShopId, t.Kind })
            .Select(g => new { g.Key.ShopId, g.Key.Kind, Amount = g.Sum(t => t.Amount), Orders = g.Select(t => t.OrderId).Distinct().Count() })
            .ToListAsync(ct);
        var shopIds = sums.Select(s => s.ShopId).Distinct().ToList();
        var shops = await db.Shops.AsNoTracking().IgnoreQueryFilters().Where(s => shopIds.Contains(s.Id))
            .Select(s => new { s.Id, s.Name, TaxCode = db.ShopKycs.Where(k => k.ShopId == s.Id && k.DeletedAt == null).Select(k => k.TaxCode).FirstOrDefault() })
            .ToDictionaryAsync(s => s.Id, s => new { s.Name, s.TaxCode }, ct);
        var settlements = await db.GiftSettlements.AsNoTracking().Where(s => s.PeriodFrom == from && s.PeriodTo == to)
            .ToDictionaryAsync(s => s.ShopId, ct);
        return shopIds.Select(id =>
        {
            var spent = sums.Where(s => s.ShopId == id && s.Kind == GiftTransactionKind.Spend).Sum(s => s.Amount);
            var refunded = sums.Where(s => s.ShopId == id && s.Kind == GiftTransactionKind.Refund).Sum(s => s.Amount);
            var orders = sums.Where(s => s.ShopId == id && s.Kind == GiftTransactionKind.Spend).Sum(s => s.Orders);
            var settlement = settlements.GetValueOrDefault(id);
            return new GiftShopRowDto(id, shops.GetValueOrDefault(id)?.Name ?? "(đã xoá)", shops.GetValueOrDefault(id)?.TaxCode, spent, refunded, spent - refunded,
                orders, settlement?.Id, settlement?.IsPaid);
        }).OrderByDescending(r => r.Net).ThenBy(r => r.ShopName).ToList();
    }
}

public record ExportGiftShopReportQuery(DateOnly From, DateOnly To) : IRequest<byte[]>;

public sealed class ExportGiftShopReportHandler(IApplicationDbContext db, IReportDocuments documents) : IRequestHandler<ExportGiftShopReportQuery, byte[]>
{
    public async Task<byte[]> Handle(ExportGiftShopReportQuery q, CancellationToken ct)
    {
        var rows = await GiftShopReportHandler.RowsAsync(db, q.From, q.To, ct);
        return documents.Excel(new ReportTable("Đối soát phiếu quà tặng Công đoàn theo cửa hàng", $"Từ {q.From:dd/MM/yyyy} đến {q.To:dd/MM/yyyy}",
            [
                new ReportColumn("Cửa hàng", ReportCellKind.Text), new ReportColumn("Mã số thuế", ReportCellKind.Text),
                new ReportColumn("Số đơn", ReportCellKind.Integer), new ReportColumn("Đã thanh toán bằng phiếu", ReportCellKind.Money),
                new ReportColumn("Đã hoàn lại phiếu", ReportCellKind.Money), new ReportColumn("Giá trị đối soát", ReportCellKind.Money),
                new ReportColumn("Trạng thái", ReportCellKind.Text),
            ],
            rows.Select(r => (IReadOnlyList<object>)[r.ShopName, r.TaxCode ?? "", (long)r.Orders, r.Spent, r.Refunded, r.Net,
                r.SettlementPaid == true ? "Đã thanh toán" : r.SettlementId is null ? "Chưa lập kỳ" : "Chờ thanh toán"]).ToList(),
            ["Tổng cộng", "", (long)rows.Sum(r => r.Orders), rows.Sum(r => r.Spent), rows.Sum(r => r.Refunded), rows.Sum(r => r.Net), ""]));
    }
}

public record CreateGiftSettlementsCommand(DateOnly From, DateOnly To) : IRequest<int>;

public sealed class CreateGiftSettlementsValidator : AbstractValidator<CreateGiftSettlementsCommand>
{
    public CreateGiftSettlementsValidator() => RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage("Ngày kết thúc phải sau ngày bắt đầu.");
}

/// <summary>Freezes the period's figures per shop (one settlement per shop and period; shops already settled are left as they are).</summary>
public sealed class CreateGiftSettlementsHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock) : IRequestHandler<CreateGiftSettlementsCommand, int>
{
    public async Task<int> Handle(CreateGiftSettlementsCommand r, CancellationToken ct)
    {
        var by = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        var now = clock.UtcNow;
        if (r.To >= VietnamTime.Today(now)) throw new BusinessRuleException("Chỉ lập kỳ đối soát cho các ngày đã kết thúc (đến hết hôm qua).");
        // The overlap check and the inserts run under one lock held to the commit: two overlapping periods made at the same
        // time can no longer both settle the shared days (L245)
        return await db.InLockedTransactionAsync("gift-settlement", async () =>
        {
            var overlapping = await db.GiftSettlements.AsNoTracking().Where(s => s.PeriodFrom <= r.To && s.PeriodTo >= r.From)
                .Select(s => s.ShopId).Distinct().ToListAsync(ct);
            var rows = await GiftShopReportHandler.RowsAsync(db, r.From, r.To, ct);
            var created = 0;
            foreach (var row in rows.Where(x => x.Net != 0 && !overlapping.Contains(x.ShopId)))
            {
                db.GiftSettlements.Add(new GiftSettlement(row.ShopId, r.From, r.To, row.Spent, row.Refunded, row.Orders, by, now));
                created++;
            }
            await db.SaveChangesAsync(ct);
            return created;
        }, ct);
    }
}

public record GiftSettlementDto(Guid Id, Guid ShopId, string ShopName, DateOnly PeriodFrom, DateOnly PeriodTo, long Spent, long Refunded, long Net, int Orders,
    bool IsPaid, DateTimeOffset? PaidAt, string? PaymentReference, DateTimeOffset CreatedAt);

public record GiftSettlementListQuery(bool? IsPaid, Guid? ShopId, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<GiftSettlementDto>>, IPagedRequest;

public sealed class GiftSettlementListValidator : AbstractValidator<GiftSettlementListQuery>
{
    public GiftSettlementListValidator() => this.ApplyPagingRules();
}

public sealed class GiftSettlementListHandler(IApplicationDbContext db) : IRequestHandler<GiftSettlementListQuery, PagedResult<GiftSettlementDto>>
{
    public Task<PagedResult<GiftSettlementDto>> Handle(GiftSettlementListQuery r, CancellationToken ct)
    {
        var q = db.GiftSettlements.AsNoTracking();
        if (r.IsPaid is { } paid) q = q.Where(s => s.IsPaid == paid);
        if (r.ShopId is { } shopId) q = q.Where(s => s.ShopId == shopId);
        return q.OrderByDescending(s => s.PeriodTo).ThenBy(s => s.Id)
            .ToPagedResultAsync(s => new GiftSettlementDto(s.Id, s.ShopId,
                db.Shops.IgnoreQueryFilters().Where(x => x.Id == s.ShopId).Select(x => x.Name).FirstOrDefault() ?? "", s.PeriodFrom, s.PeriodTo,
                s.Spent, s.Refunded, s.Spent - s.Refunded, s.Orders, s.IsPaid, s.PaidAt, s.PaymentReference, s.CreatedAt), r, ct);
    }
}

public record MarkGiftSettlementPaidCommand(Guid Id, string Reference) : IRequest<Unit>;

public sealed class MarkGiftSettlementPaidHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock) : IRequestHandler<MarkGiftSettlementPaidCommand, Unit>
{
    public async Task<Unit> Handle(MarkGiftSettlementPaidCommand request, CancellationToken ct)
    {
        var by = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        var s = await db.GiftSettlements.FirstOrDefaultAsync(x => x.Id == request.Id, ct) ?? throw new NotFoundException("Không tìm thấy kỳ đối soát.");
        s.MarkPaid(request.Reference, by, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ---------- SPEC 7.1 / 11: báo cáo phiếu quà tặng cho TLĐ ----------

public record GiftBreakdownDto(string Key, string Label, int Vouchers, long IssuedValue, int UsedVouchers, long SpentNet, long Remaining);
public record GiftDayDto(DateOnly Day, long Spent, long Refunded, int Orders);

public record GiftStatsDto(int Batches, int Vouchers, long IssuedValue, int Members, int ActivatedMembers, int UsedVouchers, long SpentNet, long Remaining,
    long Expired, IReadOnlyList<GiftBreakdownDto> ByProvince, IReadOnlyList<GiftBreakdownDto> ByUnion, IReadOnlyList<GiftShopRowDto> TopShops,
    IReadOnlyList<GiftDayDto> Days);

public record GiftStatsQuery(Guid? BatchId, DateOnly? From, DateOnly? To) : IRequest<GiftStatsDto>;

/// <summary>
/// Phát hành / đã kích hoạt (tài khoản đã kích hoạt) / đã dùng / còn lại, by province and union organisation, top shops
/// and spending per day. Aggregated in SQL by voucher owner, then grouped in memory by the owner's member profile.
/// </summary>
public sealed class GiftStatsHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<GiftStatsQuery, GiftStatsDto>
{
    public async Task<GiftStatsDto> Handle(GiftStatsQuery q, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var to = q.To ?? VietnamTime.Today(now);
        var from = q.From ?? to.AddDays(-29);
        var vouchers = db.GiftVouchers.AsNoTracking();
        if (q.BatchId is { } batchId) vouchers = vouchers.Where(v => v.BatchId == batchId);
        var revokedBatches = await db.GiftVoucherBatches.AsNoTracking().Where(b => b.Status == GiftBatchStatus.Revoked).Select(b => b.Id).ToListAsync(ct);

        var perOwner = await vouchers.GroupBy(v => v.OwnerUserId).Select(g => new
        {
            OwnerId = g.Key,
            Count = g.Count(),
            Face = g.Sum(v => v.FaceValue),
            Used = g.Count(v => v.FirstUsedAt != null),
            Live = g.Where(v => v.Status == GiftVoucherStatus.Active && v.ExpiresAt > now && !revokedBatches.Contains(v.BatchId)).Sum(v => (long?)v.Balance) ?? 0,
            Expired = g.Where(v => v.Status == GiftVoucherStatus.Active && v.ExpiresAt <= now).Sum(v => (long?)v.Balance) ?? 0,
        }).ToListAsync(ct);
        var voucherIds = vouchers.Select(v => v.Id);
        var spentByOwner = await (from t in db.GiftVoucherTransactions.AsNoTracking()
                                  join v in vouchers on t.VoucherId equals v.Id
                                  group t by v.OwnerUserId into g
                                  select new
                                  {
                                      OwnerId = g.Key,
                                      Net = g.Sum(t => t.Kind == GiftTransactionKind.Spend ? t.Amount : -t.Amount),
                                  }).ToDictionaryAsync(x => x.OwnerId, x => x.Net, ct);
        var ownerIds = perOwner.Select(o => o.OwnerId).ToList();
        var profiles = await (from u in db.Users.AsNoTracking()
                              join m in db.MemberProfiles.AsNoTracking() on u.Id equals m.UserId into mm
                              from m in mm.DefaultIfEmpty()
                              where ownerIds.Contains(u.Id)
                              select new { u.Id, u.Status, Province = m == null ? null : m.ProvinceCode, Org = m == null ? null : m.UnionOrganizationId })
            .ToDictionaryAsync(x => x.Id, ct);
        var provinceNames = await db.AdminDivisions.AsNoTracking().Where(d => d.ParentCode == null).ToDictionaryAsync(d => d.Code, d => d.Name, ct);
        var orgNames = await db.UnionOrganizations.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.Name, ct);

        List<GiftBreakdownDto> Breakdown(Func<Guid, string?> keyOf, Func<string, string> labelOf, int take) =>
            perOwner.GroupBy(o => keyOf(o.OwnerId) ?? "").Select(g => new GiftBreakdownDto(g.Key, g.Key == "" ? "(chưa xác định)" : labelOf(g.Key),
                    g.Sum(x => x.Count), g.Sum(x => x.Face), g.Sum(x => x.Used), g.Sum(x => spentByOwner.GetValueOrDefault(x.OwnerId)), g.Sum(x => x.Live)))
                .OrderByDescending(b => b.IssuedValue).ThenBy(b => b.Label).Take(take).ToList();

        var byProvince = Breakdown(id => profiles.GetValueOrDefault(id)?.Province, k => provinceNames.GetValueOrDefault(k, k), 100);
        var byUnion = Breakdown(id => profiles.GetValueOrDefault(id)?.Org?.ToString(), k => orgNames.GetValueOrDefault(Guid.Parse(k), k), 30);

        var start = VietnamTime.StartOf(from);
        var end = VietnamTime.StartOf(to.AddDays(1));
        var moves = await (from t in db.GiftVoucherTransactions.AsNoTracking()
                           join v in vouchers on t.VoucherId equals v.Id
                           where t.CreatedAt >= start && t.CreatedAt < end
                           select new { t.CreatedAt, t.Kind, t.Amount, t.OrderId }).ToListAsync(ct);
        var days = Enumerable.Range(0, to.DayNumber - from.DayNumber + 1).Select(i => from.AddDays(i)).Select(d =>
        {
            var of = moves.Where(m => VietnamTime.Today(m.CreatedAt) == d).ToList();
            return new GiftDayDto(d, of.Where(m => m.Kind == GiftTransactionKind.Spend).Sum(m => m.Amount),
                of.Where(m => m.Kind == GiftTransactionKind.Refund).Sum(m => m.Amount),
                of.Where(m => m.Kind == GiftTransactionKind.Spend).Select(m => m.OrderId).Distinct().Count());
        }).ToList();
        var topShops = (await GiftShopReportHandler.RowsAsync(db, from, to, ct)).Take(10).ToList();

        return new GiftStatsDto(
            q.BatchId is null ? await db.GiftVoucherBatches.CountAsync(b => b.Status != GiftBatchStatus.Draft, ct) : 1,
            perOwner.Sum(o => o.Count), perOwner.Sum(o => o.Face), perOwner.Count,
            perOwner.Count(o => profiles.GetValueOrDefault(o.OwnerId)?.Status == UserStatus.Active),
            perOwner.Sum(o => o.Used), spentByOwner.Values.Sum(), perOwner.Sum(o => o.Live), perOwner.Sum(o => o.Expired),
            byProvince, byUnion, topShops, days);
    }
}

// ---------- 7.1 phía người bán: shop xem tiền nhận qua phiếu quà tặng và các kỳ TLĐ đã đối soát cho mình ----------

public record SellerGiftSummaryDto(DateOnly From, DateOnly To, long Spent, long Refunded, long Net, int Orders, Guid? SettlementId, bool? SettlementPaid);

public record SellerGiftSummaryQuery(Guid ShopId, DateOnly From, DateOnly To) : IRequest<SellerGiftSummaryDto>;

public sealed class SellerGiftSummaryValidator : AbstractValidator<SellerGiftSummaryQuery>
{
    public SellerGiftSummaryValidator() =>
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage("Ngày kết thúc phải sau ngày bắt đầu.")
            .Must((x, to) => to.DayNumber - x.From.DayNumber <= 366).WithMessage("Kỳ xem tối đa 1 năm.");
}

public sealed class SellerGiftSummaryHandler(IApplicationDbContext db, Seller.SellerAccess access) : IRequestHandler<SellerGiftSummaryQuery, SellerGiftSummaryDto>
{
    public async Task<SellerGiftSummaryDto> Handle(SellerGiftSummaryQuery q, CancellationToken ct)
    {
        await access.RequireAsync(q.ShopId, Security.ShopPermissions.FinanceView, ct);
        var row = (await GiftShopReportHandler.RowsAsync(db, q.From, q.To, ct, q.ShopId)).FirstOrDefault();
        if (row is not null)
            return new SellerGiftSummaryDto(q.From, q.To, row.Spent, row.Refunded, row.Net, row.Orders, row.SettlementId, row.SettlementPaid);
        // No voucher movement in the period, but TLĐ may still have closed a settlement for exactly these days
        var settlement = await db.GiftSettlements.AsNoTracking()
            .Where(x => x.ShopId == q.ShopId && x.PeriodFrom == q.From && x.PeriodTo == q.To)
            .Select(x => new { x.Id, x.IsPaid }).FirstOrDefaultAsync(ct);
        return new SellerGiftSummaryDto(q.From, q.To, 0, 0, 0, 0, settlement?.Id, settlement?.IsPaid);
    }
}

public record SellerGiftSettlementListQuery(Guid ShopId, bool? IsPaid, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<GiftSettlementDto>>, IPagedRequest;

public sealed class SellerGiftSettlementListValidator : AbstractValidator<SellerGiftSettlementListQuery>
{
    public SellerGiftSettlementListValidator() => this.ApplyPagingRules();
}

public sealed class SellerGiftSettlementListHandler(IApplicationDbContext db, Seller.SellerAccess access)
    : IRequestHandler<SellerGiftSettlementListQuery, PagedResult<GiftSettlementDto>>
{
    public async Task<PagedResult<GiftSettlementDto>> Handle(SellerGiftSettlementListQuery q, CancellationToken ct)
    {
        await access.RequireAsync(q.ShopId, Security.ShopPermissions.FinanceView, ct);
        return await new GiftSettlementListHandler(db).Handle(new GiftSettlementListQuery(q.IsPaid, q.ShopId, q.Page, q.PageSize), ct);
    }
}
