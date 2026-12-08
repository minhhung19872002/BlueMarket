using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Identity;
using ShopHub.Domain.Common;
using ShopHub.Domain.Promo;

namespace ShopHub.Application.Features.Promo;

// UC58 khuyến mãi (CRM): người dùng đã sử dụng voucher, xoá, bật lại

public record VoucherUsageRowDto(Guid Id, Guid UserId, string FullName, string? PhoneMasked, Guid? OrderId, string? OrderCode, long Amount,
    DateTimeOffset UsedAt, bool Reverted);

public record VoucherUsagesQuery(Guid VoucherId, string? Q, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<VoucherUsageRowDto>>, IPagedRequest;

public sealed class VoucherUsagesValidator : AbstractValidator<VoucherUsagesQuery>
{
    public VoucherUsagesValidator() => this.ApplyPagingRules();
}

/// <summary>UC58 Xem chi tiết người dùng đã sử dụng voucher (platform vouchers; phone masked).</summary>
public sealed class VoucherUsagesHandler(IApplicationDbContext db) : IRequestHandler<VoucherUsagesQuery, PagedResult<VoucherUsageRowDto>>
{
    public async Task<PagedResult<VoucherUsageRowDto>> Handle(VoucherUsagesQuery r, CancellationToken ct)
    {
        if (!await db.Vouchers.AnyAsync(v => v.Id == r.VoucherId && v.Owner == VoucherOwner.Platform, ct))
            throw new NotFoundException("Không tìm thấy voucher.");
        var q = from u in db.VoucherUsages.AsNoTracking()
                join user in db.Users.AsNoTracking() on u.UserId equals user.Id
                where u.VoucherId == r.VoucherId
                select new { u, user, u.Id };
        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var k = r.Q.Trim().ToLower();
            var phone = Identifiers.NormalisePhone(r.Q);
            q = q.Where(x => DbText.Unaccent(x.user.FullName.ToLower()).Contains(DbText.Unaccent(k)) || (phone != null && x.user.Phone == phone));
        }
        var page = await q.OrderByDescending(x => x.u.UsedAt).ThenBy(x => x.Id).ToPagedResultAsync(x => new
        {
            x.u.Id, x.u.UserId, x.user.FullName, x.user.Phone, x.u.OrderId,
            OrderCode = db.Orders.Where(o => o.Id == x.u.OrderId).Select(o => o.Code).FirstOrDefault(), x.u.Amount, x.u.UsedAt, x.u.RevertedAt,
        }, r, ct);
        return new PagedResult<VoucherUsageRowDto>(page.Items.Select(x => new VoucherUsageRowDto(x.Id, x.UserId, x.FullName, Identifiers.MaskPhone(x.Phone),
            x.OrderId, x.OrderCode, x.Amount, x.UsedAt, x.RevertedAt != null)).ToList(), page.TotalCount, page.Page, page.PageSize);
    }
}

public record DeletePlatformVoucherCommand(Guid Id) : IRequest<Unit>;

/// <summary>UC58 Xoá: only a voucher nobody has used (spec 4: không xoá khi đã phát sinh nghiệp vụ); saved copies leave the wallets.</summary>
public sealed class DeletePlatformVoucherHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<DeletePlatformVoucherCommand, Unit>
{
    public async Task<Unit> Handle(DeletePlatformVoucherCommand r, CancellationToken ct)
    {
        var voucher = await db.Vouchers.FirstOrDefaultAsync(v => v.Id == r.Id && v.Owner == VoucherOwner.Platform, ct)
                      ?? throw new NotFoundException("Không tìm thấy voucher.");
        if (voucher.UsedCount > 0 || await db.VoucherUsages.AnyAsync(u => u.VoucherId == r.Id, ct))
            throw new BusinessRuleException("Voucher đã có lượt dùng — chỉ dừng được, không xoá.");
        voucher.DeletedAt = clock.UtcNow;
        await db.VoucherClaims.Where(c => c.VoucherId == r.Id).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record ResumePlatformVoucherCommand(Guid Id) : IRequest<VoucherDto>;

public sealed class ResumePlatformVoucherHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<ResumePlatformVoucherCommand, VoucherDto>
{
    public async Task<VoucherDto> Handle(ResumePlatformVoucherCommand r, CancellationToken ct)
    {
        var voucher = await db.Vouchers.FirstOrDefaultAsync(v => v.Id == r.Id && v.Owner == VoucherOwner.Platform, ct)
                      ?? throw new NotFoundException("Không tìm thấy voucher.");
        voucher.Resume(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return VoucherMapping.ToDto(voucher, null, clock.UtcNow);
    }
}
