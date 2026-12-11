using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Domain.Shops;

namespace ShopHub.Application.Features.Admin;

// ---------- UC05: shop liên kết ----------

public record LinkedShopRefDto(Guid Id, string Name, string Slug, string? LogoUrl, ShopStatus Status);

public record ShopLinkGroupDto(Guid Id, string Name, bool IsActive, IReadOnlyList<LinkedShopRefDto> Shops, DateTimeOffset CreatedAt);

public record ListShopLinkGroupsQuery(string? Q = null, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<ShopLinkGroupDto>>, IPagedRequest;

public sealed class ListShopLinkGroupsValidator : AbstractValidator<ListShopLinkGroupsQuery>
{
    public ListShopLinkGroupsValidator() => this.ApplyPagingRules();
}

public sealed class ListShopLinkGroupsHandler(IApplicationDbContext db) : IRequestHandler<ListShopLinkGroupsQuery, PagedResult<ShopLinkGroupDto>>
{
    public async Task<PagedResult<ShopLinkGroupDto>> Handle(ListShopLinkGroupsQuery request, CancellationToken ct)
    {
        var groups = db.ShopLinkGroups.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            // Group name or the name of a shop in it
            var q = request.Q.Trim().ToLower();
            groups = groups.Where(g => DbText.Unaccent(g.Name.ToLower()).Contains(DbText.Unaccent(q))
                || db.ShopLinkMembers.Any(m => m.GroupId == g.Id && db.Shops.Any(s => s.Id == m.ShopId && DbText.Unaccent(s.Name.ToLower()).Contains(DbText.Unaccent(q)))));
        }
        var page = await groups.OrderByDescending(g => g.CreatedAt).ThenBy(g => g.Id)
            .ToPagedResultAsync(g => new { g.Id, g.Name, g.IsActive, g.CreatedAt }, request, ct);
        var ids = page.Items.Select(g => g.Id).ToList();
        var members = await (from m in db.ShopLinkMembers.AsNoTracking()
                             join s in db.Shops.AsNoTracking() on m.ShopId equals s.Id
                             where ids.Contains(m.GroupId)
                             orderby m.SortOrder
                             select new { m.GroupId, Shop = new LinkedShopRefDto(s.Id, s.Name, s.Slug, s.LogoUrl, s.Status) })
            .ToListAsync(ct);
        return new PagedResult<ShopLinkGroupDto>(
            page.Items.Select(g => new ShopLinkGroupDto(g.Id, g.Name, g.IsActive,
                members.Where(m => m.GroupId == g.Id).Select(m => m.Shop).ToList(), g.CreatedAt)).ToList(),
            page.TotalCount, page.Page, page.PageSize);
    }
}

/// <summary>ShopIds in display order; at least two shops, none already in another group.</summary>
public record SaveShopLinkGroupCommand(Guid? Id, string Name, bool IsActive, IReadOnlyList<Guid> ShopIds) : IRequest<Guid>;

public sealed class SaveShopLinkGroupValidator : AbstractValidator<SaveShopLinkGroupCommand>
{
    public SaveShopLinkGroupValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Vui lòng nhập tên nhóm.").MaximumLength(100).WithMessage("Tên nhóm tối đa 100 ký tự.");
        RuleFor(x => x.ShopIds).NotNull().Must(ids => ids.Distinct().Count() >= 2).WithMessage("Chọn ít nhất 2 cửa hàng để liên kết.")
            .Must(ids => ids.Count <= ShopLinkGroup.MaxMembers).WithMessage($"Một nhóm tối đa {ShopLinkGroup.MaxMembers} cửa hàng.");
    }
}

public sealed class SaveShopLinkGroupHandler(IApplicationDbContext db) : IRequestHandler<SaveShopLinkGroupCommand, Guid>
{
    public async Task<Guid> Handle(SaveShopLinkGroupCommand request, CancellationToken ct)
    {
        var shopIds = request.ShopIds.Distinct().ToList();
        if (await db.Shops.CountAsync(s => shopIds.Contains(s.Id), ct) != shopIds.Count) throw new NotFoundException("Có cửa hàng không tồn tại.");
        var taken = await db.ShopLinkMembers.Where(m => shopIds.Contains(m.ShopId) && m.GroupId != request.Id)
            .Join(db.Shops, m => m.ShopId, s => s.Id, (m, s) => s.Name).ToListAsync(ct);
        if (taken.Count > 0)
            throw new ConflictException($"Đã thuộc nhóm liên kết khác: {string.Join(", ", taken)}.", "SHOP_ALREADY_LINKED");

        await using var tx = await db.BeginTransactionAsync(ct);
        ShopLinkGroup group;
        if (request.Id is { } id)
        {
            group = await db.ShopLinkGroups.FirstOrDefaultAsync(g => g.Id == id, ct) ?? throw new NotFoundException("Không tìm thấy nhóm liên kết.");
            group.Update(request.Name, request.IsActive);
            await db.ShopLinkMembers.Where(m => m.GroupId == id).ExecuteDeleteAsync(ct);
        }
        else
        {
            group = new ShopLinkGroup(request.Name);
            group.Update(request.Name, request.IsActive);
            db.ShopLinkGroups.Add(group);
        }
        db.ShopLinkMembers.AddRange(shopIds.Select((s, i) => new ShopLinkMember(group.Id, s, i)));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return group.Id;
    }
}

public record DeleteShopLinkGroupCommand(Guid Id) : IRequest<Unit>;

public sealed class DeleteShopLinkGroupHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<DeleteShopLinkGroupCommand, Unit>
{
    public async Task<Unit> Handle(DeleteShopLinkGroupCommand request, CancellationToken ct)
    {
        var group = await db.ShopLinkGroups.FirstOrDefaultAsync(g => g.Id == request.Id, ct) ?? throw new NotFoundException("Không tìm thấy nhóm liên kết.");
        await using var tx = await db.BeginTransactionAsync(ct);
        // The shops become free to join another group
        await db.ShopLinkMembers.Where(m => m.GroupId == group.Id).ExecuteDeleteAsync(ct);
        group.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Unit.Value;
    }
}
