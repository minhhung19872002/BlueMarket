using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Seller;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Shops;

namespace ShopHub.Application.Features.Books;

// UC22 tổng hợp công nợ: balance = what the partner owes the shop (+ phải thu, − phải trả)

public enum DebtSide
{
    All,
    Receivable,
    Payable,
}

public record DebtRowDto(Guid Id, string Code, string Name, PartnerType Type, string? Phone, long? DebtLimit, long Opening, long Increase,
    long Decrease, long Closing, bool OverLimit);

public record DebtSummaryDto(PagedResult<DebtRowDto> Rows, long TotalOpening, long TotalIncrease, long TotalDecrease, long TotalReceivable, long TotalPayable);

public record DebtSummaryQuery(Guid ShopId, DateOnly From, DateOnly To, string? Q = null, DebtSide Side = DebtSide.All, int Page = 1,
    int PageSize = PagingLimits.DefaultPageSize) : IRequest<DebtSummaryDto>, IPagedRequest;

public sealed class DebtSummaryValidator : AbstractValidator<DebtSummaryQuery>
{
    public DebtSummaryValidator()
    {
        this.ApplyPagingRules();
        RuleFor(x => x).Must(x => x.To >= x.From).WithName("to").WithMessage("Ngày kết thúc phải sau ngày bắt đầu.");
    }
}

public sealed class DebtSummaryHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<DebtSummaryQuery, DebtSummaryDto>
{

    internal static async Task<List<DebtRowDto>> RowsAsync(IApplicationDbContext db, DebtSummaryQuery r, CancellationToken ct)
    {
        var sums = await db.DebtEntries.AsNoTracking().Where(x => x.ShopId == r.ShopId && x.EntryDate <= r.To).GroupBy(x => x.PartnerId).Select(g => new
        {
            PartnerId = g.Key,
            Opening = g.Sum(x => x.EntryDate < r.From ? x.Amount : 0),
            Increase = g.Sum(x => x.EntryDate >= r.From && x.Amount > 0 ? x.Amount : 0),
            Decrease = g.Sum(x => x.EntryDate >= r.From && x.Amount < 0 ? -x.Amount : 0),
        }).ToDictionaryAsync(x => x.PartnerId, ct);
        var ids = sums.Keys.ToList();
        var partners = db.Partners.IgnoreQueryFilters().AsNoTracking().Where(p => p.ShopId == r.ShopId && ids.Contains(p.Id));
        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var k = r.Q.Trim().ToLower();
            partners = partners.Where(p => DbText.Unaccent(p.Name.ToLower()).Contains(DbText.Unaccent(k)) || p.Code.ToLower().Contains(k)
                                           || (p.Phone != null && p.Phone.Contains(k)));
        }
        var rows = (await partners.Select(p => new { p.Id, p.Code, p.Name, p.Type, p.Phone, p.DebtLimit }).ToListAsync(ct)).Select(p =>
        {
            var a = sums[p.Id];
            var closing = a.Opening + a.Increase - a.Decrease;
            return new DebtRowDto(p.Id, p.Code, p.Name, p.Type, p.Phone, p.DebtLimit, a.Opening, a.Increase, a.Decrease, closing, closing > p.DebtLimit);
        });
        rows = r.Side switch
        {
            DebtSide.Receivable => rows.Where(x => x.Closing > 0),
            DebtSide.Payable => rows.Where(x => x.Closing < 0),
            _ => rows,
        };
        return rows.OrderBy(x => x.Code, StringComparer.Ordinal).ThenBy(x => x.Id).ToList();
    }

    public async Task<DebtSummaryDto> Handle(DebtSummaryQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.FinanceView, ct);
        // Partners with a ledger per shop are bounded (thousands): aggregated in SQL, joined and paged here
        var all = await RowsAsync(db, request, ct);
        var page = new PagedResult<DebtRowDto>(all.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToList(), all.Count, request.Page,
            request.PageSize);
        return new DebtSummaryDto(page, all.Sum(x => x.Opening), all.Sum(x => x.Increase), all.Sum(x => x.Decrease), all.Sum(x => Math.Max(0, x.Closing)),
            all.Sum(x => Math.Max(0, -x.Closing)));
    }
}

public record DebtEntryDto(Guid Id, DateOnly EntryDate, string Number, string Description, string SourceType, Guid SourceId, long Increase, long Decrease,
    long Balance);

public record DebtDetailDto(Guid PartnerId, string Code, string Name, PartnerType Type, long? DebtLimit, long Opening, long Closing,
    IReadOnlyList<DebtEntryDto> Entries);

/// <summary>Sổ chi tiết công nợ of one partner: every document in the period with the running balance.</summary>
public record DebtDetailQuery(Guid ShopId, Guid PartnerId, DateOnly From, DateOnly To) : IRequest<DebtDetailDto>;

public sealed class DebtDetailHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<DebtDetailQuery, DebtDetailDto>
{
    public const int MaxEntries = 5000;

    public async Task<DebtDetailDto> Handle(DebtDetailQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.FinanceView, ct);
        var p = await db.Partners.AsNoTracking().Where(x => x.Id == request.PartnerId && x.ShopId == request.ShopId)
                    .Select(x => new { x.Code, x.Name, x.Type, x.DebtLimit }).FirstOrDefaultAsync(ct)
                ?? throw new NotFoundException("Không tìm thấy khách hàng / nhà cung cấp.");
        var entries = db.DebtEntries.AsNoTracking().Where(x => x.ShopId == request.ShopId && x.PartnerId == request.PartnerId);
        var opening = await entries.Where(x => x.EntryDate < request.From).SumAsync(x => (long?)x.Amount, ct) ?? 0;
        var rows = await entries.Where(x => x.EntryDate >= request.From && x.EntryDate <= request.To)
            .OrderBy(x => x.EntryDate).ThenBy(x => x.CreatedAt).ThenBy(x => x.Id).Take(MaxEntries).ToListAsync(ct);
        var balance = opening;
        var list = rows.Select(e =>
        {
            balance += e.Amount;
            return new DebtEntryDto(e.Id, e.EntryDate, e.Number, e.Description, e.SourceType, e.SourceId, Math.Max(0, e.Amount), Math.Max(0, -e.Amount), balance);
        }).ToList();
        return new DebtDetailDto(request.PartnerId, p.Code, p.Name, p.Type, p.DebtLimit, opening, balance, list);
    }
}

public record DebtTopDto(Guid PartnerId, string Code, string Name, long Amount, long? DebtLimit);

public record DebtStatsDto(long TotalReceivable, long TotalPayable, long TotalOverdue, int DueDays, IReadOnlyList<DebtTopDto> TopReceivable,
    IReadOnlyList<DebtTopDto> TopPayable, IReadOnlyList<DebtTopDto> Overdue, IReadOnlyList<DebtTopDto> OverLimit);

/// <summary>
/// UC22 thống kê: biggest receivables / payables, partners over their limit, and overdue receivables — what was owed
/// SHOP.DEBT_DUE_DAYS ago and has not been paid down since (first in, first out).
/// </summary>
public record DebtStatsQuery(Guid ShopId) : IRequest<DebtStatsDto>;

public sealed class DebtStatsHandler(IApplicationDbContext db, SellerAccess access, ISystemParameters parameters, IClock clock)
    : IRequestHandler<DebtStatsQuery, DebtStatsDto>
{
    public async Task<DebtStatsDto> Handle(DebtStatsQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.FinanceView, ct);
        var dueDays = (int)await parameters.GetIntAsync(ParameterKeys.ShopDebtDueDays, ct);
        var cutoff = VietnamTime.Today(clock.UtcNow).AddDays(-dueDays);
        var rows = await (from e in db.DebtEntries.AsNoTracking().Where(x => x.ShopId == request.ShopId)
                          group e by e.PartnerId into g
                          select new
                          {
                              PartnerId = g.Key,
                              Balance = g.Sum(x => x.Amount),
                              AtCutoff = g.Sum(x => x.EntryDate <= cutoff ? x.Amount : 0),
                              PaidSince = g.Sum(x => x.EntryDate > cutoff && x.Amount < 0 ? -x.Amount : 0),
                          }).ToListAsync(ct);
        var ids = rows.Select(r => r.PartnerId).ToList();
        var partners = await db.Partners.IgnoreQueryFilters().AsNoTracking().Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => new { p.Code, p.Name, p.DebtLimit }, ct);
        DebtTopDto Dto(Guid id, long amount) => new(id, partners[id].Code, partners[id].Name, amount, partners[id].DebtLimit);
        var overdue = rows.Select(r => (r.PartnerId, Amount: Math.Min(r.Balance, Math.Max(0, r.AtCutoff - r.PaidSince)))).Where(x => x.Amount > 0).ToList();
        return new DebtStatsDto(
            rows.Where(r => r.Balance > 0).Sum(r => r.Balance), rows.Where(r => r.Balance < 0).Sum(r => -r.Balance), overdue.Sum(x => x.Amount), dueDays,
            rows.Where(r => r.Balance > 0).OrderByDescending(r => r.Balance).Take(10).Select(r => Dto(r.PartnerId, r.Balance)).ToList(),
            rows.Where(r => r.Balance < 0).OrderBy(r => r.Balance).Take(10).Select(r => Dto(r.PartnerId, -r.Balance)).ToList(),
            overdue.OrderByDescending(x => x.Amount).Take(20).Select(x => Dto(x.PartnerId, x.Amount)).ToList(),
            rows.Where(r => partners[r.PartnerId].DebtLimit is { } limit && r.Balance > limit).OrderByDescending(r => r.Balance).Take(20)
                .Select(r => Dto(r.PartnerId, r.Balance)).ToList());
    }
}

public record ExportDebtsQuery(DebtSummaryQuery Filter) : IRequest<byte[]>;

public sealed class ExportDebtsHandler(IApplicationDbContext db, SellerAccess access, IReportDocuments documents) : IRequestHandler<ExportDebtsQuery, byte[]>
{
    public async Task<byte[]> Handle(ExportDebtsQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.Filter.ShopId, ShopPermissions.FinanceView, ct);
        var rows = await DebtSummaryHandler.RowsAsync(db, request.Filter, ct);
        var f = request.Filter;
        return documents.Excel(new ReportTable("Tổng hợp công nợ", $"Từ {f.From:dd/MM/yyyy} đến {f.To:dd/MM/yyyy} · {rows.Count:N0} đối tác",
            [
                new("Mã", ReportCellKind.Text), new("Tên", ReportCellKind.Text), new("Loại", ReportCellKind.Text), new("Nợ đầu kỳ", ReportCellKind.Money),
                new("Phát sinh tăng", ReportCellKind.Money), new("Phát sinh giảm", ReportCellKind.Money), new("Phải thu cuối kỳ", ReportCellKind.Money),
                new("Phải trả cuối kỳ", ReportCellKind.Money), new("Hạn mức", ReportCellKind.Money),
            ],
            rows.Select(r => (IReadOnlyList<object>)new object[]
            {
                r.Code, r.Name, PartnerColumns.Label(r.Type), r.Opening, r.Increase, r.Decrease, Math.Max(0, r.Closing), Math.Max(0, -r.Closing), r.DebtLimit ?? 0L,
            }).ToList(),
            ["Tổng", "", "", rows.Sum(r => r.Opening), rows.Sum(r => r.Increase), rows.Sum(r => r.Decrease), rows.Sum(r => Math.Max(0, r.Closing)),
                rows.Sum(r => Math.Max(0, -r.Closing)), 0L]));
    }
}
