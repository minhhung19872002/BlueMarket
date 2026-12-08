using System.Net;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Identity;
using ShopHub.Application.Security;
using ShopHub.Domain.Common;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Features.Admin;

/// <summary>
/// The active admin address list (ATTT 2.2), cached per instance. Empty = no restriction.
/// </summary>
public interface IAdminIpAllowList
{
    Task<bool> IsAllowedAsync(IPAddress? address, CancellationToken ct = default);
    void Invalidate();
}

// =====================================================================================================================
// UC02 — per-user permissions on top of roles
// =====================================================================================================================

public record UserPermissionsDto(
    Guid UserId,
    IReadOnlyList<string> RoleCodes,
    IReadOnlyList<string> FromRoles,
    IReadOnlyList<string> Granted,
    IReadOnlyList<string> Denied,
    IReadOnlyCollection<string> Effective);

public record GetUserPermissionsQuery(Guid UserId) : IRequest<UserPermissionsDto>;

public sealed class GetUserPermissionsHandler(IApplicationDbContext db, SessionService sessions)
    : IRequestHandler<GetUserPermissionsQuery, UserPermissionsDto>
{
    public async Task<UserPermissionsDto> Handle(GetUserPermissionsQuery request, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == request.UserId, ct)) throw new NotFoundException("Không tìm thấy người dùng.");
        var roles = await (from ur in db.UserRoles
                           join r in db.Roles.Include(x => x.Permissions) on ur.RoleId equals r.Id
                           where ur.UserId == request.UserId
                           select r).AsNoTracking().ToListAsync(ct);
        var overrides = await db.UserPermissions.AsNoTracking().Where(p => p.UserId == request.UserId).ToListAsync(ct);
        return new UserPermissionsDto(
            request.UserId,
            roles.Select(r => r.Code).Order().ToList(),
            roles.SelectMany(r => r.Permissions).Select(p => p.PermissionCode).Distinct().Order().ToList(),
            overrides.Where(o => o.IsGranted).Select(o => o.PermissionCode).Order().ToList(),
            overrides.Where(o => !o.IsGranted).Select(o => o.PermissionCode).Order().ToList(),
            await sessions.GetPermissionsAsync(request.UserId, ct));
    }
}

public record SetUserPermissionsCommand(Guid UserId, IReadOnlyList<string> Granted, IReadOnlyList<string> Denied) : IRequest<Unit>;

public sealed class SetUserPermissionsValidator : AbstractValidator<SetUserPermissionsCommand>
{
    public SetUserPermissionsValidator()
    {
        RuleFor(x => x.Granted).NotNull().WithMessage("Thiếu danh sách quyền cấp thêm.");
        RuleFor(x => x.Denied).NotNull().WithMessage("Thiếu danh sách quyền loại trừ.");
        RuleFor(x => x).Must(x => x.Granted is null || x.Denied is null || !x.Granted.Intersect(x.Denied).Any())
            .WithMessage("Một quyền không thể vừa được cấp thêm vừa bị loại trừ.");
        RuleFor(x => x.Granted).Must(g => g is null || !g.Contains(Permissions.All))
            .WithMessage("Toàn quyền chỉ cấp qua vai trò Quản trị cao nhất.");
    }
}

public sealed class SetUserPermissionsHandler(IApplicationDbContext db, ICurrentUser currentUser, SessionService sessions)
    : IRequestHandler<SetUserPermissionsCommand, Unit>
{
    public async Task<Unit> Handle(SetUserPermissionsCommand request, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == request.UserId, ct)) throw new NotFoundException("Không tìm thấy người dùng.");
        if (request.UserId == currentUser.UserId)
            throw new ConflictException("Bạn không thể tự phân quyền cho chính mình.", "SELF_PERMISSION");

        var wanted = request.Granted.Distinct().Select(c => (Code: c, Granted: true))
            .Concat(request.Denied.Distinct().Select(c => (Code: c, Granted: false))).ToList();
        var codes = wanted.Select(w => w.Code).ToList();
        var known = await db.Permissions.CountAsync(p => codes.Contains(p.Code), ct);
        if (known != codes.Count) throw new NotFoundException("Có quyền không tồn tại.");

        var current = await db.UserPermissions.Where(p => p.UserId == request.UserId).ToListAsync(ct);
        db.UserPermissions.RemoveRange(current);
        db.UserPermissions.AddRange(wanted.Select(w => new UserPermission(request.UserId, w.Code, w.Granted)));
        await db.SaveChangesAsync(ct);

        // Permissions live in the access token: the user must fetch a new one
        await sessions.RevokeAllAsync(request.UserId, RevokeReasons.RemoteLogout, keepFamilyId: null, ct);
        return Unit.Value;
    }
}

// =====================================================================================================================
// ATTT 2.2 — admin address whitelist
// =====================================================================================================================

public record AdminIpRuleDto(Guid Id, string Cidr, string? Note, bool IsActive, DateTimeOffset CreatedAt);

public record AdminIpRulesDto(string? YourIp, bool YourIpAllowed, IReadOnlyList<AdminIpRuleDto> Items);

public record ListAdminIpRulesQuery : IRequest<AdminIpRulesDto>;

public sealed class ListAdminIpRulesHandler(IApplicationDbContext db, ICurrentUser currentUser)
    : IRequestHandler<ListAdminIpRulesQuery, AdminIpRulesDto>
{
    public async Task<AdminIpRulesDto> Handle(ListAdminIpRulesQuery request, CancellationToken ct)
    {
        var rules = await db.AdminIpRules.AsNoTracking().OrderBy(r => r.Cidr).ToListAsync(ct);
        return new AdminIpRulesDto(currentUser.IpAddress, AdminIpRules.Allows(rules, currentUser.IpAddress),
            rules.Select(r => new AdminIpRuleDto(r.Id, r.Cidr, r.Note, r.IsActive, r.CreatedAt)).ToList());
    }
}

public record SaveAdminIpRuleCommand(Guid? Id, string Cidr, string? Note, bool IsActive) : IRequest<Guid>;

public sealed class SaveAdminIpRuleValidator : AbstractValidator<SaveAdminIpRuleCommand>
{
    public SaveAdminIpRuleValidator()
    {
        RuleFor(x => x.Cidr).NotEmpty().WithMessage("Vui lòng nhập địa chỉ IP hoặc dải mạng (CIDR).")
            .Must(BeCidr).WithMessage("Địa chỉ không hợp lệ. Ví dụ: 203.113.10.5 hoặc 10.0.0.0/8.");
        RuleFor(x => x.Note).MaximumLength(200).WithMessage("Ghi chú tối đa 200 ký tự.");
    }

    private static bool BeCidr(string value)
    {
        try
        {
            CidrRange.Parse(value);
            return true;
        }
        catch (BusinessRuleException)
        {
            return false;
        }
    }
}

public sealed class SaveAdminIpRuleHandler(IApplicationDbContext db, ICurrentUser currentUser, IAdminIpAllowList allowList)
    : IRequestHandler<SaveAdminIpRuleCommand, Guid>
{
    public async Task<Guid> Handle(SaveAdminIpRuleCommand request, CancellationToken ct)
    {
        AdminIpRule rule;
        if (request.Id is { } id)
        {
            rule = await db.AdminIpRules.FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw new NotFoundException("Không tìm thấy địa chỉ.");
            rule.Update(request.Cidr, request.Note, request.IsActive);
        }
        else
        {
            rule = new AdminIpRule(request.Cidr, request.Note);
            if (!request.IsActive) rule.Update(request.Cidr, request.Note, false);
            db.AdminIpRules.Add(rule);
        }

        var cidr = rule.Cidr;
        if (await db.AdminIpRules.AnyAsync(r => r.Cidr == cidr && r.Id != rule.Id, ct))
            throw new ConflictException("Địa chỉ này đã có trong danh sách.", "DUPLICATE");

        var others = await db.AdminIpRules.AsNoTracking().Where(r => r.Id != rule.Id).ToListAsync(ct);
        AdminIpRules.EnsureNotLockingOut([.. others, rule], currentUser);
        await db.SaveChangesAsync(ct);
        allowList.Invalidate();
        return rule.Id;
    }
}

public record DeleteAdminIpRuleCommand(Guid Id) : IRequest<Unit>;

public sealed class DeleteAdminIpRuleHandler(IApplicationDbContext db, ICurrentUser currentUser, IAdminIpAllowList allowList)
    : IRequestHandler<DeleteAdminIpRuleCommand, Unit>
{
    public async Task<Unit> Handle(DeleteAdminIpRuleCommand request, CancellationToken ct)
    {
        var rule = await db.AdminIpRules.FirstOrDefaultAsync(r => r.Id == request.Id, ct) ?? throw new NotFoundException("Không tìm thấy địa chỉ.");
        var others = await db.AdminIpRules.AsNoTracking().Where(r => r.Id != rule.Id).ToListAsync(ct);
        AdminIpRules.EnsureNotLockingOut(others, currentUser);
        db.AdminIpRules.Remove(rule);
        await db.SaveChangesAsync(ct);
        allowList.Invalidate();
        return Unit.Value;
    }
}

public static class AdminIpRules
{
    public static bool Allows(IEnumerable<AdminIpRule> rules, string? ip)
    {
        var active = rules.Where(r => r.IsActive).ToList();
        if (active.Count == 0) return true;
        return IPAddress.TryParse(ip, out var address) && active.Any(r => r.Matches(address));
    }

    /// <summary>
    /// The list as it will be after the pending change must still let the admin who makes it in — otherwise nobody
    /// could undo it from the screen.
    /// </summary>
    public static void EnsureNotLockingOut(IReadOnlyCollection<AdminIpRule> after, ICurrentUser currentUser)
    {
        if (!Allows(after, currentUser.IpAddress))
            throw new ConflictException(
                $"Thay đổi này sẽ chặn chính địa chỉ bạn đang dùng ({currentUser.IpAddress ?? "không rõ"}). Hãy thêm địa chỉ của bạn vào danh sách trước.",
                "SELF_LOCKOUT");
    }
}

// ---------- Two-step sign-in reset (lost phone) ----------

/// <summary>An administrator turns off a user's two-step sign-in (lost or replaced phone); the user's sessions end.</summary>
public record AdminResetTwoFactorCommand(Guid UserId, string Reason) : IRequest<Unit>;

public sealed class AdminResetTwoFactorValidator : AbstractValidator<AdminResetTwoFactorCommand>
{
    public AdminResetTwoFactorValidator() =>
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Vui lòng nhập lý do.").MaximumLength(500);
}

public sealed class AdminResetTwoFactorHandler(IApplicationDbContext db, ICurrentUser currentUser, SessionService sessions, SecurityAudit audit)
    : IRequestHandler<AdminResetTwoFactorCommand, Unit>
{
    public async Task<Unit> Handle(AdminResetTwoFactorCommand request, CancellationToken ct)
    {
        if (request.UserId == currentUser.UserId)
            throw new ConflictException("Tự tắt xác thực 2 lớp ở trang Tài khoản của bạn.", "SELF_TWO_FACTOR");
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId, ct) ?? throw new NotFoundException();
        if (!user.TwoFactorEnabled) return Unit.Value;
        user.DisableTotp();
        await db.SaveChangesAsync(ct);
        await sessions.RevokeAllAsync(user.Id, RevokeReasons.RemoteLogout, keepFamilyId: null, ct);
        await audit.RecordAsync(SecurityAuditActions.TwoFactorDisabled, user.Id, new { by = currentUser.UserId, reason = request.Reason }, ct);
        return Unit.Value;
    }
}
