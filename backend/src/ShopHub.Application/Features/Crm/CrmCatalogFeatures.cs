using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Domain.Common;
using ShopHub.Domain.Crm;

namespace ShopHub.Application.Features.Crm;

// UC61 trạng thái khách hàng, UC62 hạng khách hàng

public record CustomerStatusDto(Guid Id, string Code, string Name, string Color, string? Description, int SortOrder, bool IsActive, int CustomerCount);

public record CustomerStatusesQuery(string? Q, bool? IsActive, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<CustomerStatusDto>>, IPagedRequest;

public sealed class CustomerStatusesValidator : AbstractValidator<CustomerStatusesQuery>
{
    public CustomerStatusesValidator() => this.ApplyPagingRules();
}

public sealed class CustomerStatusesHandler(IApplicationDbContext db) : IRequestHandler<CustomerStatusesQuery, PagedResult<CustomerStatusDto>>
{
    public async Task<PagedResult<CustomerStatusDto>> Handle(CustomerStatusesQuery r, CancellationToken ct)
    {
        var q = db.CustomerStatuses.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var k = r.Q.Trim().ToLower();
            q = q.Where(s => DbText.Unaccent(s.Name.ToLower()).Contains(DbText.Unaccent(k)) || s.Code.ToLower().Contains(k));
        }
        if (r.IsActive is { } active) q = q.Where(s => s.IsActive == active);
        return await q.OrderBy(s => s.SortOrder).ThenBy(s => s.Name).ThenBy(s => s.Id).ToPagedResultAsync(s => new CustomerStatusDto(
            s.Id, s.Code, s.Name, s.Color, s.Description, s.SortOrder, s.IsActive, db.CustomerProfiles.Count(p => p.StatusId == s.Id)), r, ct);
    }
}

public record CustomerStatusInput(string Code, string Name, string Color, string? Description, int SortOrder, bool IsActive);

public record SaveCustomerStatusCommand(Guid? Id, CustomerStatusInput Input) : IRequest<Guid>;

public sealed class SaveCustomerStatusValidator : AbstractValidator<SaveCustomerStatusCommand>
{
    public SaveCustomerStatusValidator()
    {
        RuleFor(x => x.Input.Code).NotEmpty().WithMessage("Vui lòng nhập mã.").MaximumLength(30)
            .Matches("^[A-Za-z0-9_-]+$").WithMessage("Mã chỉ gồm chữ không dấu, số, gạch ngang, gạch dưới.");
        RuleFor(x => x.Input.Name).NotEmpty().WithMessage("Vui lòng nhập tên.").MaximumLength(100);
        RuleFor(x => x.Input.Color).Must(c => CrmColors.All.Contains(c)).WithMessage("Màu không hợp lệ.");
        RuleFor(x => x.Input.Description).MaximumLength(500);
    }
}

public sealed class SaveCustomerStatusHandler(IApplicationDbContext db) : IRequestHandler<SaveCustomerStatusCommand, Guid>
{
    public async Task<Guid> Handle(SaveCustomerStatusCommand r, CancellationToken ct)
    {
        var i = r.Input;
        var code = i.Code.Trim().ToUpperInvariant();
        if (await db.CustomerStatuses.AnyAsync(s => s.Code == code && s.Id != r.Id, ct))
            throw new ConflictException("Mã trạng thái đã tồn tại.", "CRM_STATUS_CODE_TAKEN");
        CustomerStatus status;
        if (r.Id is { } id)
        {
            status = await db.CustomerStatuses.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw new NotFoundException("Không tìm thấy trạng thái.");
            status.Edit(i.Name, i.Color, i.Description, i.SortOrder, i.IsActive);
        }
        else
        {
            status = new CustomerStatus(code, i.Name, i.Color, i.Description, i.SortOrder, i.IsActive);
            db.CustomerStatuses.Add(status);
        }
        await db.SaveChangesAsync(ct);
        return status.Id;
    }
}

public record DeleteCustomerStatusCommand(Guid Id) : IRequest<Unit>;

public sealed class DeleteCustomerStatusHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<DeleteCustomerStatusCommand, Unit>
{
    public async Task<Unit> Handle(DeleteCustomerStatusCommand r, CancellationToken ct)
    {
        var status = await db.CustomerStatuses.FirstOrDefaultAsync(s => s.Id == r.Id, ct) ?? throw new NotFoundException("Không tìm thấy trạng thái.");
        var used = await db.CustomerProfiles.CountAsync(p => p.StatusId == r.Id, ct);
        if (used > 0) throw new BusinessRuleException($"Đang có {used} khách hàng ở trạng thái này — đổi trạng thái của họ hoặc ngừng dùng trạng thái thay vì xoá.");
        status.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record CustomerTierDto(Guid Id, string Code, string Name, long MinSpend, int MinOrders, string? Benefits, string? IconUrl, string Color,
    int SortOrder, bool IsActive, int CustomerCount, int VoucherCount = 0);

public record CustomerTiersQuery(string? Q, bool? IsActive, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<CustomerTierDto>>, IPagedRequest;

public sealed class CustomerTiersValidator : AbstractValidator<CustomerTiersQuery>
{
    public CustomerTiersValidator() => this.ApplyPagingRules();
}

public sealed class CustomerTiersHandler(IApplicationDbContext db) : IRequestHandler<CustomerTiersQuery, PagedResult<CustomerTierDto>>
{
    public async Task<PagedResult<CustomerTierDto>> Handle(CustomerTiersQuery r, CancellationToken ct)
    {
        var q = db.CustomerTiers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var k = r.Q.Trim().ToLower();
            q = q.Where(t => DbText.Unaccent(t.Name.ToLower()).Contains(DbText.Unaccent(k)) || t.Code.ToLower().Contains(k));
        }
        if (r.IsActive is { } active) q = q.Where(t => t.IsActive == active);
        return await q.OrderBy(t => t.MinSpend).ThenBy(t => t.MinOrders).ThenBy(t => t.Id).ToPagedResultAsync(t => new CustomerTierDto(
            t.Id, t.Code, t.Name, t.MinSpend, t.MinOrders, t.Benefits, t.IconUrl, t.Color, t.SortOrder, t.IsActive,
            db.CustomerProfiles.Count(p => p.TierId == t.Id), db.Vouchers.Count(v => v.TargetTierIds.Contains(t.Id))), r, ct);
    }
}

public record CustomerTierInput(string Code, string Name, long MinSpend, int MinOrders, string? Benefits, string? IconUrl, string Color, int SortOrder,
    bool IsActive);

public record SaveCustomerTierCommand(Guid? Id, CustomerTierInput Input) : IRequest<Guid>;

public sealed class SaveCustomerTierValidator : AbstractValidator<SaveCustomerTierCommand>
{
    public SaveCustomerTierValidator()
    {
        RuleFor(x => x.Input.Code).NotEmpty().WithMessage("Vui lòng nhập mã.").MaximumLength(30)
            .Matches("^[A-Za-z0-9_-]+$").WithMessage("Mã chỉ gồm chữ không dấu, số, gạch ngang, gạch dưới.");
        RuleFor(x => x.Input.Name).NotEmpty().WithMessage("Vui lòng nhập tên hạng.").MaximumLength(100);
        RuleFor(x => x.Input.MinSpend).GreaterThanOrEqualTo(0).WithMessage("Chi tiêu tối thiểu không âm.");
        RuleFor(x => x.Input.MinOrders).GreaterThanOrEqualTo(0).WithMessage("Số đơn tối thiểu không âm.");
        RuleFor(x => x.Input.Benefits).MaximumLength(2000);
        RuleFor(x => x.Input.IconUrl).MaximumLength(500)
            .Must(u => u is null || Uri.TryCreate(u, UriKind.Absolute, out var x) && (x.Scheme == "https" || x.Scheme == "http") || u.StartsWith('/'))
            .WithMessage("Biểu tượng là một đường dẫn ảnh.");
        RuleFor(x => x.Input.Color).Must(c => CrmColors.All.Contains(c)).WithMessage("Màu không hợp lệ.");
    }
}

public sealed class SaveCustomerTierHandler(IApplicationDbContext db) : IRequestHandler<SaveCustomerTierCommand, Guid>
{
    public async Task<Guid> Handle(SaveCustomerTierCommand r, CancellationToken ct)
    {
        var i = r.Input;
        var code = i.Code.Trim().ToUpperInvariant();
        if (await db.CustomerTiers.AnyAsync(t => t.Code == code && t.Id != r.Id, ct))
            throw new ConflictException("Mã hạng đã tồn tại.", "CRM_TIER_CODE_TAKEN");
        if (await db.CustomerTiers.AnyAsync(t => t.Id != r.Id && t.MinSpend == i.MinSpend && t.MinOrders == i.MinOrders, ct))
            throw new BusinessRuleException("Đã có hạng cùng điều kiện chi tiêu và số đơn.");
        CustomerTier tier;
        if (r.Id is { } id)
        {
            tier = await db.CustomerTiers.FirstOrDefaultAsync(t => t.Id == id, ct) ?? throw new NotFoundException("Không tìm thấy hạng.");
            tier.Edit(i.Name, i.MinSpend, i.MinOrders, i.Benefits, i.IconUrl, i.Color, i.SortOrder, i.IsActive);
        }
        else
        {
            tier = new CustomerTier(code, i.Name, i.MinSpend, i.MinOrders, i.Benefits, i.IconUrl, i.Color, i.SortOrder, i.IsActive);
            db.CustomerTiers.Add(tier);
        }
        await db.SaveChangesAsync(ct);
        return tier.Id;
    }
}

public record DeleteCustomerTierCommand(Guid Id) : IRequest<Unit>;

/// <summary>Customers of a deleted tier lose it now; the nightly ranking places them again.</summary>
public sealed class DeleteCustomerTierHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<DeleteCustomerTierCommand, Unit>
{
    public async Task<Unit> Handle(DeleteCustomerTierCommand r, CancellationToken ct)
    {
        var tier = await db.CustomerTiers.FirstOrDefaultAsync(t => t.Id == r.Id, ct) ?? throw new NotFoundException("Không tìm thấy hạng.");
        var now = clock.UtcNow;
        foreach (var p in await db.CustomerProfiles.Where(p => p.TierId == r.Id).ToListAsync(ct))
            p.Rank(p.TotalSpend, p.OrderCount, p.LastOrderAt, null, now);
        tier.DeletedAt = now;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
