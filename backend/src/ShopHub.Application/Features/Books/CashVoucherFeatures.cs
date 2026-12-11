using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Seller;
using ShopHub.Application.Security;
using ShopHub.Domain.Books;
using ShopHub.Domain.Common;

namespace ShopHub.Application.Features.Books;

// UC20 phiếu thu, UC21 phiếu chi

public record CashVoucherInput(CashVoucherKind Kind, DateOnly? VoucherDate, Guid? PartnerId, string? PersonName, string Reason, long Amount, CashMethod Method,
    string? SourceRef, string? AttachmentUrl, string? Note);

public record CashVoucherDto(Guid Id, CashVoucherKind Kind, string Number, DateOnly VoucherDate, Guid? PartnerId, string? PartnerName, string? PersonName,
    string Reason, long Amount, CashMethod Method, string? SourceRef, string? AttachmentUrl, string? Note, DocumentStatus Status, string? CreatedByName,
    DateTimeOffset CreatedAt, string? ApprovedByName, DateTimeOffset? ApprovedAt, string? CancelledByName = null, DateTimeOffset? CancelledAt = null,
    string? CancelReason = null);

public sealed class CashVoucherInputValidator : AbstractValidator<CashVoucherInput>
{
    public CashVoucherInputValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Method).IsInEnum();
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Vui lòng nhập lý do.").MaximumLength(300).WithMessage("Lý do tối đa 300 ký tự.");
        RuleFor(x => x.Amount).InclusiveBetween(1, 100_000_000_000).WithMessage("Số tiền phải lớn hơn 0.");
        RuleFor(x => x.PersonName).MaximumLength(150);
        RuleFor(x => x.SourceRef).MaximumLength(50);
        RuleFor(x => x.AttachmentUrl).MaximumLength(1000);
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public record CashVouchersQuery(Guid ShopId, CashVoucherKind? Kind = null, DocumentStatus? Status = null, string? Q = null, DateOnly? From = null,
    DateOnly? To = null, CashMethod? Method = null, Guid? PartnerId = null, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<CashVoucherDto>>, IPagedRequest;

public sealed class CashVouchersValidator : AbstractValidator<CashVouchersQuery>
{
    public CashVouchersValidator() => this.ApplyPagingRules();
}

public sealed class CashVouchersHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<CashVouchersQuery, PagedResult<CashVoucherDto>>
{
    internal static IQueryable<CashVoucher> Filter(IApplicationDbContext db, CashVouchersQuery r)
    {
// IgnoreQueryFilters() anywhere in a query switches the soft-delete filter off for the whole query (EF Core 8), its root included:
        // the root states it itself (L255)
        var q = db.CashVouchers.AsNoTracking().Where(v => v.ShopId == r.ShopId && v.DeletedAt == null);
        if (r.Kind is { } kind) q = q.Where(v => v.Kind == kind);
        if (r.Status is { } status) q = q.Where(v => v.Status == status);
        if (r.Method is { } method) q = q.Where(v => v.Method == method);
        if (r.PartnerId is { } p) q = q.Where(v => v.PartnerId == p);
        if (r.From is { } from) q = q.Where(v => v.VoucherDate >= from);
        if (r.To is { } to) q = q.Where(v => v.VoucherDate <= to);
        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var k = r.Q.Trim().ToLower();
            q = q.Where(v => v.Number.ToLower().Contains(k) || DbText.Unaccent(v.Reason.ToLower()).Contains(DbText.Unaccent(k))
                             || (v.SourceRef != null && v.SourceRef.ToLower().Contains(k))
                             || db.Partners.Any(x => x.Id == v.PartnerId && DbText.Unaccent(x.Name.ToLower()).Contains(DbText.Unaccent(k))));
        }
        return q;
    }

    internal static System.Linq.Expressions.Expression<Func<CashVoucher, CashVoucherDto>> Row(IApplicationDbContext db) => v =>
        new CashVoucherDto(v.Id, v.Kind, v.Number, v.VoucherDate, v.PartnerId,
            db.Partners.IgnoreQueryFilters().Where(p => p.Id == v.PartnerId).Select(p => p.Name).FirstOrDefault(), v.PersonName, v.Reason, v.Amount,
            v.Method, v.SourceRef, v.AttachmentUrl, v.Note, v.Status, db.Users.IgnoreQueryFilters().Where(u => u.Id == v.CreatedBy).Select(u => u.FullName).FirstOrDefault(),
            v.CreatedAt, db.Users.IgnoreQueryFilters().Where(u => u.Id == v.ApprovedBy).Select(u => u.FullName).FirstOrDefault(), v.ApprovedAt,
            db.Users.IgnoreQueryFilters().Where(u => u.Id == v.CancelledBy).Select(u => u.FullName).FirstOrDefault(), v.CancelledAt, v.CancelReason);

    public async Task<PagedResult<CashVoucherDto>> Handle(CashVouchersQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.CashManage, ct);
        return await Filter(db, request).OrderByDescending(x => x.VoucherDate).ThenByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .ToPagedResultAsync(Row(db), request, ct);
    }
}

public record CashVoucherQuery(Guid ShopId, Guid Id) : IRequest<CashVoucherDto>;

public sealed class CashVoucherHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<CashVoucherQuery, CashVoucherDto>
{
    internal static async Task<CashVoucherDto> LoadAsync(IApplicationDbContext db, Guid shopId, Guid id, CancellationToken ct) =>
        await db.CashVouchers.AsNoTracking().Where(v => v.Id == id && v.ShopId == shopId && v.DeletedAt == null).Select(CashVouchersHandler.Row(db)).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Không tìm thấy phiếu.");

    public async Task<CashVoucherDto> Handle(CashVoucherQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.CashManage, ct);
        return await LoadAsync(db, request.ShopId, request.Id, ct);
    }
}

public record SaveCashVoucherCommand(Guid ShopId, Guid? Id, CashVoucherInput Input) : IRequest<Guid>;

public sealed class SaveCashVoucherValidator : AbstractValidator<SaveCashVoucherCommand>
{
    public SaveCashVoucherValidator() => RuleFor(x => x.Input).NotNull().SetValidator(new CashVoucherInputValidator());
}

public sealed class SaveCashVoucherHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<SaveCashVoucherCommand, Guid>
{
    public async Task<Guid> Handle(SaveCashVoucherCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.CashManage, ct);
        var i = request.Input;
        if (i.PartnerId is { } p && !await db.Partners.AnyAsync(x => x.Id == p && x.ShopId == request.ShopId, ct))
            throw new NotFoundException("Không tìm thấy khách hàng / nhà cung cấp.");
        var date = i.VoucherDate ?? VietnamTime.Today(clock.UtcNow);
        for (var attempt = 1; ; attempt++)
        {
            CashVoucher v;
            if (request.Id is { } id)
            {
                v = await db.CashVouchers.FirstOrDefaultAsync(x => x.Id == id && x.ShopId == request.ShopId, ct) ?? throw new NotFoundException("Không tìm thấy phiếu.");
                if (v.Kind != i.Kind) throw new BusinessRuleException("Không đổi được loại phiếu.");
            }
            else
            {
                v = new CashVoucher(request.ShopId, i.Kind, await BookNumbers.NextAsync(
                    db.CashVouchers.IgnoreQueryFilters().Where(x => x.ShopId == request.ShopId).Select(x => x.Number), BookNumbers.Prefix(i.Kind), date, ct));
                db.CashVouchers.Add(v);
            }
            v.Edit(date, i.PartnerId, i.PersonName, i.Reason, i.Amount, i.Method, i.SourceRef, i.AttachmentUrl, i.Note);
            try
            {
                await db.SaveChangesAsync(ct);
                return v.Id;
            }
            catch (ConflictException ce) when (ce.Constraint == "ux_cash_vouchers_number" && request.Id is null && attempt < 3)
            {
                db.CashVouchers.Remove(v);
            }
        }
    }
}

public record DeleteCashVoucherCommand(Guid ShopId, Guid Id) : IRequest<Unit>;

public sealed class DeleteCashVoucherHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<DeleteCashVoucherCommand, Unit>
{
    public async Task<Unit> Handle(DeleteCashVoucherCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.CashManage, ct);
        var v = await db.CashVouchers.FirstOrDefaultAsync(x => x.Id == request.Id && x.ShopId == request.ShopId, ct) ?? throw new NotFoundException("Không tìm thấy phiếu.");
        if (v.Status == DocumentStatus.Approved) throw new BusinessRuleException("Phiếu đã duyệt (đã ghi công nợ) không xoá được.");
        // A cancelled voucher stays on file with its reversing entry
        if (v.Status != DocumentStatus.Pending) throw new BusinessRuleException("Phiếu đã huỷ được giữ lại để đối chiếu, không xoá được.");
        v.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record ApproveCashVoucherCommand(Guid ShopId, Guid Id) : IRequest<Unit>;

public sealed class ApproveCashVoucherHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<ApproveCashVoucherCommand, Unit>
{
    public async Task<Unit> Handle(ApproveCashVoucherCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.CashApprove, ct);
        var v = await db.CashVouchers.FirstOrDefaultAsync(x => x.Id == request.Id && x.ShopId == request.ShopId, ct) ?? throw new NotFoundException("Không tìm thấy phiếu.");
        var now = clock.UtcNow;
        v.Approve(access.UserId, now);
        if (v.PartnerId is { } partnerId)
            db.DebtEntries.Add(new DebtEntry(v.ShopId, partnerId, v.VoucherDate, nameof(CashVoucher), v.Id, v.Number,
                (v.Kind == CashVoucherKind.Receipt ? "Phiếu thu: " : "Phiếu chi: ") + v.Reason, v.DebtAmount, now));
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

/// <summary>
/// Phase 17 item 12: an approved voucher is cancelled, not edited — the voucher stays on file as "Đã huỷ" with the reason, and the
/// partner's debt gets a reversing entry dated the day of the cancellation, so earlier periods keep what was posted then.
/// </summary>
public record CancelCashVoucherCommand(Guid ShopId, Guid Id, string Reason) : IRequest<Unit>;

public sealed class CancelCashVoucherValidator : AbstractValidator<CancelCashVoucherCommand>
{
    public CancelCashVoucherValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Vui lòng nhập lý do huỷ phiếu.")
            .MaximumLength(CashVoucher.MaxCancelReasonLength).WithMessage($"Lý do huỷ tối đa {CashVoucher.MaxCancelReasonLength} ký tự.");
    }
}

public sealed class CancelCashVoucherHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<CancelCashVoucherCommand, Unit>
{
    public const string ReversalSource = "CashVoucherCancel";

    public async Task<Unit> Handle(CancelCashVoucherCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.CashCancel, ct);
        var v = await db.CashVouchers.FirstOrDefaultAsync(x => x.Id == request.Id && x.ShopId == request.ShopId, ct) ?? throw new NotFoundException("Không tìm thấy phiếu.");
        var now = clock.UtcNow;
        v.CancelApproved(access.UserId, request.Reason, now);
        // Reverse exactly what approval posted (ux_debt_entries_source keeps it to one reversal; xmin keeps two cancels from both winning)
        var posted = await db.DebtEntries.Where(d => d.SourceType == nameof(CashVoucher) && d.SourceId == v.Id)
            .Select(d => new { d.PartnerId, d.Amount }).FirstOrDefaultAsync(ct);
        if (posted is not null)
            db.DebtEntries.Add(new DebtEntry(v.ShopId, posted.PartnerId, VietnamTime.Today(now), ReversalSource, v.Id, v.Number,
                (v.Kind == CashVoucherKind.Receipt ? "Huỷ phiếu thu: " : "Huỷ phiếu chi: ") + v.CancelReason, -posted.Amount, now));
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record PrintCashVoucherQuery(Guid ShopId, Guid Id) : IRequest<byte[]>;

public sealed class PrintCashVoucherHandler(IApplicationDbContext db, SellerAccess access, IBookDocuments documents) : IRequestHandler<PrintCashVoucherQuery, byte[]>
{
    public async Task<byte[]> Handle(PrintCashVoucherQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.CashManage, ct);
        var v = await CashVoucherHandler.LoadAsync(db, request.ShopId, request.Id, ct);
        return documents.CashVoucherPdf(await BookShop.LoadAsync(db, request.ShopId, ct), v);
    }
}

public record CashStatPointDto(string Period, long Receipts, long Payments);

public record CashMethodStatDto(CashMethod Method, long Receipts, long Payments);

public record CashStatsDto(long TotalReceipts, long TotalPayments, long Net, IReadOnlyList<CashStatPointDto> Points, IReadOnlyList<CashMethodStatDto> ByMethod);

/// <summary>UC20 / UC21 thống kê: approved vouchers by day (≤ 62 days) or month, and by method.</summary>
public record CashStatsQuery(Guid ShopId, DateOnly From, DateOnly To) : IRequest<CashStatsDto>;

public sealed class CashStatsValidator : AbstractValidator<CashStatsQuery>
{
    public CashStatsValidator() => RuleFor(x => x).Must(x => x.To >= x.From && x.To.DayNumber - x.From.DayNumber <= 3660)
        .WithName("to").WithMessage("Khoảng thời gian không hợp lệ (tối đa 10 năm).");
}

public sealed class CashStatsHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<CashStatsQuery, CashStatsDto>
{
    public async Task<CashStatsDto> Handle(CashStatsQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.CashManage, ct);
        var rows = await db.CashVouchers.AsNoTracking()
            .Where(v => v.ShopId == request.ShopId && v.Status == DocumentStatus.Approved && v.VoucherDate >= request.From && v.VoucherDate <= request.To)
            .Select(v => new { v.VoucherDate, v.Kind, v.Method, v.Amount }).ToListAsync(ct);
        var daily = request.To.DayNumber - request.From.DayNumber <= 62;
        var points = rows.GroupBy(r => daily ? r.VoucherDate : new DateOnly(r.VoucherDate.Year, r.VoucherDate.Month, 1)).OrderBy(g => g.Key)
            .Select(g => new CashStatPointDto(g.Key.ToString(daily ? "dd/MM" : "MM/yyyy"), g.Where(r => r.Kind == CashVoucherKind.Receipt).Sum(r => r.Amount),
                g.Where(r => r.Kind == CashVoucherKind.Payment).Sum(r => r.Amount)))
            .ToList();
        var byMethod = rows.GroupBy(r => r.Method).OrderBy(g => g.Key).Select(g => new CashMethodStatDto(g.Key,
            g.Where(r => r.Kind == CashVoucherKind.Receipt).Sum(r => r.Amount), g.Where(r => r.Kind == CashVoucherKind.Payment).Sum(r => r.Amount))).ToList();
        var receipts = rows.Where(r => r.Kind == CashVoucherKind.Receipt).Sum(r => r.Amount);
        var payments = rows.Where(r => r.Kind == CashVoucherKind.Payment).Sum(r => r.Amount);
        return new CashStatsDto(receipts, payments, receipts - payments, points, byMethod);
    }
}
