using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Account;
using ShopHub.Application.Identity;
using ShopHub.Domain.Common;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Features.Members;

// QTHT: cây tổ chức công đoàn and xác minh đoàn viên (UC40)

public record UnionAdminRowDto(Guid Id, string Code, string Name, UnionLevel Level, Guid? ParentId, string? ParentName, string? ProvinceCode,
    bool IsActive, int SortOrder, int ChildCount, int MemberCount);

public record ListUnionOrganizationsQuery(string? Keyword, UnionLevel? Level, Guid? ParentId, string? ProvinceCode, bool? IsActive,
    int Page = 1, int PageSize = PagingLimits.DefaultPageSize) : IRequest<PagedResult<UnionAdminRowDto>>, IPagedRequest;

public sealed class ListUnionOrganizationsValidator : AbstractValidator<ListUnionOrganizationsQuery>
{
    public ListUnionOrganizationsValidator() => this.ApplyPagingRules();
}

public sealed class ListUnionOrganizationsHandler(IApplicationDbContext db) : IRequestHandler<ListUnionOrganizationsQuery, PagedResult<UnionAdminRowDto>>
{
    public async Task<PagedResult<UnionAdminRowDto>> Handle(ListUnionOrganizationsQuery r, CancellationToken ct)
    {
        var all = db.UnionOrganizations.AsNoTracking();
        var q = all;
        if (!string.IsNullOrWhiteSpace(r.Keyword))
        {
            var k = r.Keyword.Trim().ToLower();
            q = q.Where(u => DbText.Unaccent(u.Name.ToLower()).Contains(DbText.Unaccent(k)) || u.Code.ToLower().Contains(k));
        }
        if (r.Level is { } level) q = q.Where(u => u.Level == level);
        if (r.ParentId is { } parent) q = q.Where(u => u.ParentId == parent);
        if (!string.IsNullOrWhiteSpace(r.ProvinceCode)) q = q.Where(u => u.ProvinceCode == r.ProvinceCode);
        if (r.IsActive is { } active) q = q.Where(u => u.IsActive == active);
        return await q.OrderBy(u => u.Level).ThenBy(u => u.SortOrder).ThenBy(u => u.Code).ThenBy(u => u.Id)
            .ToPagedResultAsync(u => new UnionAdminRowDto(u.Id, u.Code, u.Name, u.Level, u.ParentId,
                all.Where(p => p.Id == u.ParentId).Select(p => p.Name).FirstOrDefault(), u.ProvinceCode, u.IsActive, u.SortOrder,
                all.Count(c => c.ParentId == u.Id), db.MemberProfiles.Count(m => m.UnionOrganizationId == u.Id)), r, ct);
    }
}

public record SaveUnionOrganizationCommand(Guid? Id, string Code, string Name, UnionLevel Level, Guid? ParentId, string? ProvinceCode,
    bool IsActive = true, int SortOrder = 0) : IRequest<Guid>;

public sealed class SaveUnionOrganizationValidator : AbstractValidator<SaveUnionOrganizationCommand>
{
    public SaveUnionOrganizationValidator()
    {
        RuleFor(x => x.Code).Must(c => !string.IsNullOrWhiteSpace(c) && c.Trim().Length <= UnionOrganization.MaxCodeLength)
            .WithMessage($"Mã đơn vị 1–{UnionOrganization.MaxCodeLength} ký tự.");
        RuleFor(x => x.Name).Must(n => !string.IsNullOrWhiteSpace(n) && n.Trim().Length <= UnionOrganization.MaxNameLength)
            .WithMessage($"Tên đơn vị 1–{UnionOrganization.MaxNameLength} ký tự.");
        RuleFor(x => x.Level).IsInEnum().WithMessage("Cấp đơn vị không hợp lệ.");
        RuleFor(x => x.ParentId).NotNull().When(x => x.Level != UnionLevel.Confederation).WithMessage("Vui lòng chọn đơn vị cấp trên.");
    }
}

public sealed class SaveUnionOrganizationHandler(IApplicationDbContext db) : IRequestHandler<SaveUnionOrganizationCommand, Guid>
{
    public async Task<Guid> Handle(SaveUnionOrganizationCommand r, CancellationToken ct)
    {
        var code = r.Code.Trim().ToUpperInvariant();
        if (await db.UnionOrganizations.AnyAsync(u => u.Code == code && u.Id != r.Id, ct))
            throw new ConflictException("Mã đơn vị đã tồn tại.", "CODE_TAKEN");
        if (r.ParentId is { } parentId)
        {
            var parent = await db.UnionOrganizations.AsNoTracking().FirstOrDefaultAsync(u => u.Id == parentId, ct)
                         ?? throw new NotFoundException("Không tìm thấy đơn vị cấp trên.");
            if (parent.Level >= r.Level) throw new BusinessRuleException("Đơn vị cấp trên phải ở cấp cao hơn.");
            // No cycles: walk up from the new parent
            for (Guid? up = parentId; up is { } cur && r.Id is not null;)
            {
                if (cur == r.Id) throw new BusinessRuleException("Không thể chọn đơn vị cấp dưới làm cấp trên.");
                up = await db.UnionOrganizations.Where(u => u.Id == cur).Select(u => u.ParentId).FirstOrDefaultAsync(ct);
            }
        }

        UnionOrganization unit;
        if (r.Id is { } id)
        {
            unit = await db.UnionOrganizations.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw new NotFoundException("Không tìm thấy đơn vị công đoàn.");
            unit.Update(code, r.Name, r.ProvinceCode, r.IsActive, r.SortOrder);
            unit.Move(r.ParentId, r.Level);
        }
        else
        {
            unit = new UnionOrganization(code, r.Name, r.Level, r.ParentId, r.ProvinceCode);
            unit.Update(code, r.Name, r.ProvinceCode, r.IsActive, r.SortOrder);
            db.UnionOrganizations.Add(unit);
        }
        await db.SaveChangesAsync(ct);
        return unit.Id;
    }
}

public record DeleteUnionOrganizationCommand(Guid Id) : IRequest<Unit>;

public sealed class DeleteUnionOrganizationHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<DeleteUnionOrganizationCommand, Unit>
{
    public async Task<Unit> Handle(DeleteUnionOrganizationCommand r, CancellationToken ct)
    {
        var unit = await db.UnionOrganizations.FirstOrDefaultAsync(u => u.Id == r.Id, ct) ?? throw new NotFoundException("Không tìm thấy đơn vị công đoàn.");
        if (await db.UnionOrganizations.AnyAsync(u => u.ParentId == r.Id, ct))
            throw new ConflictException("Đơn vị còn đơn vị cấp dưới, không xoá được.", "HAS_CHILDREN");
        if (await db.MemberProfiles.AnyAsync(m => m.UnionOrganizationId == r.Id, ct))
            throw new ConflictException("Đơn vị đã có đoàn viên, hãy chuyển sang ngừng hoạt động thay vì xoá.", "HAS_MEMBERS");
        unit.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ---------- Đoàn viên: danh sách, xác minh ----------

public record MemberRowDto(Guid UserId, string FullName, string? PhoneMasked, string? MemberCode, Guid? UnionOrganizationId, string? UnionName,
    string? ProvinceCode, MemberSource Source, MemberVerification Verification, string? RejectReason, UserStatus Status, DateTimeOffset CreatedAt,
    bool IsUnionOfficer = false);

public record ListMembersQuery(string? Keyword, MemberVerification? Verification, Guid? UnionOrganizationId, string? ProvinceCode,
    MemberSource? Source, UserStatus? Status, int Page = 1, int PageSize = PagingLimits.DefaultPageSize) : IRequest<PagedResult<MemberRowDto>>, IPagedRequest;

public sealed class ListMembersValidator : AbstractValidator<ListMembersQuery>
{
    public ListMembersValidator() => this.ApplyPagingRules();
}

public sealed class ListMembersHandler(IApplicationDbContext db) : IRequestHandler<ListMembersQuery, PagedResult<MemberRowDto>>
{
    public async Task<PagedResult<MemberRowDto>> Handle(ListMembersQuery r, CancellationToken ct)
    {
        var q = from m in db.MemberProfiles.AsNoTracking()
                join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                select new { m, u, u.Id };
        if (!string.IsNullOrWhiteSpace(r.Keyword))
        {
            var k = r.Keyword.Trim().ToLower();
            var phone = Identifiers.NormalisePhone(r.Keyword);
            var code = r.Keyword.Trim().ToUpper();
            q = q.Where(x => DbText.Unaccent(x.u.FullName.ToLower()).Contains(DbText.Unaccent(k)) || x.m.MemberCode == code
                             || (phone != null && x.u.Phone == phone));
        }
        if (r.Verification is { } v) q = q.Where(x => x.m.Verification == v);
        if (r.UnionOrganizationId is { } unionId) q = q.Where(x => x.m.UnionOrganizationId == unionId);
        if (!string.IsNullOrWhiteSpace(r.ProvinceCode)) q = q.Where(x => x.m.ProvinceCode == r.ProvinceCode);
        if (r.Source is { } source) q = q.Where(x => x.m.Source == source);
        if (r.Status is { } status) q = q.Where(x => x.u.Status == status);
        var page = await q.OrderByDescending(x => x.u.CreatedAt).ThenBy(x => x.Id)
            .ToPagedResultAsync(x => new
            {
                x.u.Id, x.u.FullName, x.u.Phone, x.m.MemberCode, x.m.UnionOrganizationId,
                UnionName = db.UnionOrganizations.Where(o => o.Id == x.m.UnionOrganizationId).Select(o => o.Name).FirstOrDefault(),
                x.m.ProvinceCode, x.m.Source, x.m.Verification, x.m.RejectReason, x.u.Status, x.u.CreatedAt, x.m.IsUnionOfficer,
            }, r, ct);
        // Phone numbers are masked in lists (Nghị định 13/2023)
        return new PagedResult<MemberRowDto>(page.Items.Select(x => new MemberRowDto(x.Id, x.FullName, Identifiers.MaskPhone(x.Phone), x.MemberCode,
            x.UnionOrganizationId, x.UnionName, x.ProvinceCode, x.Source, x.Verification, x.RejectReason, x.Status, x.CreatedAt, x.IsUnionOfficer)).ToList(),
            page.TotalCount, page.Page, page.PageSize);
    }
}

public record VerifyMembersCommand(IReadOnlyList<Guid> UserIds, bool Approve, string? Reason) : IRequest<int>;

public sealed class VerifyMembersValidator : AbstractValidator<VerifyMembersCommand>
{
    public VerifyMembersValidator()
    {
        RuleFor(x => x.UserIds).NotNull().Must(ids => ids.Count is > 0 and <= 500).WithMessage("Chọn từ 1 đến 500 đoàn viên.");
        RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).When(x => !x.Approve).WithMessage("Vui lòng nhập lý do từ chối.");
        RuleFor(x => x.Reason).MaximumLength(500).WithMessage("Lý do tối đa 500 ký tự.");
    }
}

public sealed class VerifyMembersHandler(IApplicationDbContext db, ICurrentUser currentUser, SecurityAudit audit, IClock clock)
    : IRequestHandler<VerifyMembersCommand, int>
{
    public async Task<int> Handle(VerifyMembersCommand r, CancellationToken ct)
    {
        var by = currentUser.RequireUserId();
        var now = clock.UtcNow;
        var ids = r.UserIds.Distinct().ToList();
        var profiles = await db.MemberProfiles.Where(m => ids.Contains(m.UserId)).ToListAsync(ct);
        foreach (var m in profiles)
        {
            if (r.Approve) m.MarkVerified(by, now);
            else m.Reject(by, r.Reason!, now);
        }
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync(r.Approve ? "MEMBER_VERIFIED" : "MEMBER_REJECTED", by, new { count = profiles.Count, users = ids.Take(50) }, ct);
        return profiles.Count;
    }
}
