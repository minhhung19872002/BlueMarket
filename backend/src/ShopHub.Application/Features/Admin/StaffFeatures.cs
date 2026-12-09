using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Identity;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Features.Admin;

/// <summary>
/// Who may hand out which role: never one's own roles (no self-promotion), and a role holding "*" (full access) only
/// by someone who already has full access.
/// </summary>
public static class RoleGrantGuard
{
    public static async Task EnsureAsync(IApplicationDbContext db, ICurrentUser currentUser, Guid targetUserId,
        IReadOnlyCollection<Guid> roleIds, CancellationToken ct)
    {
        if (targetUserId == currentUser.UserId)
            throw new ConflictException("Bạn không thể tự thay đổi vai trò của chính mình.", "SELF_ROLE");
        if (currentUser.HasPermission(Permissions.All)) return;
        var alreadyHeld = await db.UserRoles.Where(ur => ur.UserId == targetUserId).Select(ur => ur.RoleId).ToListAsync(ct);
        var granted = roleIds.Except(alreadyHeld).ToList();
        var fullAccess = await db.Roles.AnyAsync(r => granted.Contains(r.Id) && r.Permissions.Any(p => p.PermissionCode == Permissions.All), ct);
        if (fullAccess) throw new ForbiddenException("Chỉ Quản trị cao nhất mới gán được vai trò toàn quyền.");
    }
}

public static class TemporaryPasswords
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

    // Letters + digits, 12 characters, at least one of each kind the password rules may require
    public static string New() =>
        new string(System.Security.Cryptography.RandomNumberGenerator.GetItems<char>(Alphabet, 8))
        + "Aa" + System.Security.Cryptography.RandomNumberGenerator.GetInt32(10, 100) + "!";
}

/// <summary>Sends a new account's sign-in name and temporary password — e-mail preferred, else SMS. Returns where it went.</summary>
public static class CredentialNotice
{
    public static async Task<string> EnqueueAsync(IOutbox outbox, ISystemParameters parameters, string fullName, string? email, string? phone,
        string login, string temporary, string purpose, CancellationToken ct)
    {
        var platform = await parameters.GetStringAsync(ParameterKeys.SitePlatformName, ct);
        // The outbox row is removed once sent; the password only works until the first sign-in changes it
        if (email is not null)
        {
            outbox.Enqueue(OutboxTypes.NotifyEmail, new EmailPayload(email, $"{purpose} {platform}",
                $"<p>Xin chào {System.Net.WebUtility.HtmlEncode(fullName)},</p>" +
                $"<p>Tài khoản của bạn trên {System.Net.WebUtility.HtmlEncode(platform)} đã được tạo.</p>" +
                $"<p>Tên đăng nhập: <b>{System.Net.WebUtility.HtmlEncode(login)}</b><br>Mật khẩu tạm: <b>{temporary}</b></p>" +
                "<p>Bạn sẽ được yêu cầu đổi mật khẩu ở lần đăng nhập đầu tiên.</p>"));
            return email;
        }
        outbox.Enqueue(OutboxTypes.NotifySms, new SmsPayload(phone!,
            $"{Slug.Fold(platform)}: tai khoan {login}, mat khau tam {temporary}. Doi mat khau khi dang nhap lan dau.",
            Domain.SystemConfig.SmsPurposes.AccountCredentials,
            $"{Slug.Fold(platform)}: tai khoan {login}, mat khau tam {new string('*', temporary.Length)}. Doi mat khau khi dang nhap lan dau."));
        return Identifiers.MaskPhone(phone);
    }
}

// ---------- UC03: create a staff account ----------

public record CreateStaffResult(Guid UserId, string TemporaryPassword, string? SentTo);

public record CreateStaffCommand(
    string FullName, string? Phone, string? Email, string? Username, string? Department, string? Position,
    IReadOnlyList<Guid> RoleIds, bool SendCredentials = true) : IRequest<CreateStaffResult>;

public sealed class CreateStaffValidator : AbstractValidator<CreateStaffCommand>
{
    public CreateStaffValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().WithMessage("Vui lòng nhập họ tên.").MaximumLength(100).WithMessage("Họ tên tối đa 100 ký tự.");
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Phone) || !string.IsNullOrWhiteSpace(x.Email))
            .WithName("phone").WithMessage("Cần ít nhất số điện thoại hoặc email.");
        RuleFor(x => x.Phone).Must(p => Identifiers.NormalisePhone(p) is not null).When(x => !string.IsNullOrWhiteSpace(x.Phone))
            .WithMessage("Số điện thoại không hợp lệ.");
        RuleFor(x => x.Email).Must(e => Identifiers.NormaliseEmail(e) is not null).When(x => !string.IsNullOrWhiteSpace(x.Email))
            .WithMessage("Email không hợp lệ.");
        RuleFor(x => x.Username).Must(u => Identifiers.Classify(u)?.Kind == IdentifierKind.Username)
            .When(x => !string.IsNullOrWhiteSpace(x.Username))
            .WithMessage("Tên đăng nhập gồm 4–30 ký tự a-z, 0-9, dấu chấm hoặc gạch dưới.");
        RuleFor(x => x.Department).MaximumLength(150);
        RuleFor(x => x.Position).MaximumLength(150);
        RuleFor(x => x.RoleIds).NotEmpty().WithMessage("Chọn ít nhất một vai trò.");
    }
}

/// <summary>
/// The account starts with a temporary password that must be changed at the first sign-in (ATTT 1.3a). It is shown
/// once to the operator and, when asked, sent to the person's e-mail (preferred) or phone.
/// </summary>
public sealed class CreateStaffHandler(
    IApplicationDbContext db, ICurrentUser currentUser, IPasswordHasher hasher, ISystemParameters parameters, IOutbox outbox,
    IOutboxSignal outboxSignal, SecurityAudit audit, IClock clock)
    : IRequestHandler<CreateStaffCommand, CreateStaffResult>
{
    public async Task<CreateStaffResult> Handle(CreateStaffCommand request, CancellationToken ct)
    {
        var phone = Identifiers.NormalisePhone(request.Phone);
        var email = Identifiers.NormaliseEmail(request.Email);
        var username = string.IsNullOrWhiteSpace(request.Username) ? null : request.Username.Trim().ToLowerInvariant();
        if (phone is not null && await db.Users.AnyAsync(u => u.Phone == phone, ct))
            throw new ConflictException("Số điện thoại đã được dùng cho tài khoản khác.", "PHONE_TAKEN");
        if (email is not null && await db.Users.AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("Email đã được dùng cho tài khoản khác.", "EMAIL_TAKEN");
        if (username is not null && await db.Users.AnyAsync(u => u.Username == username, ct))
            throw new ConflictException("Tên đăng nhập đã được dùng.", "USERNAME_TAKEN");

        var roleIds = request.RoleIds.Distinct().ToList();
        if (await db.Roles.CountAsync(r => roleIds.Contains(r.Id), ct) != roleIds.Count) throw new NotFoundException("Có vai trò không tồn tại.");

        var now = clock.UtcNow;
        var temporary = TemporaryPasswords.New();
        var user = User.Register(phone, email, hasher.Hash(temporary), request.FullName.Trim(), now);
        if (username is not null) user.SetUsername(username);
        user.RequirePasswordChange();
        await RoleGrantGuard.EnsureAsync(db, currentUser, user.Id, roleIds, ct);
        db.Users.Add(user);
        db.UserRoles.AddRange(roleIds.Select(r => new UserRole(user.Id, r)));
        db.StaffProfiles.Add(new StaffProfile(user.Id, request.Department, request.Position));

        var sentTo = request.SendCredentials
            ? await CredentialNotice.EnqueueAsync(outbox, parameters, user.FullName, email, phone, username ?? email ?? phone!, temporary,
                "Tài khoản quản trị", ct)
            : null;

        await db.SaveChangesAsync(ct);
        if (sentTo is not null) outboxSignal.Kick();
        await audit.RecordAsync(SecurityAuditActions.StaffCreated, user.Id, new { by = currentUser.UserId, roles = roleIds.Count, notified = sentTo is not null }, ct);
        return new CreateStaffResult(user.Id, temporary, sentTo);
    }
}

// ---------- UC03: work details ----------

public record StaffProfileDto(string? Department, string? Position);

public record UpdateStaffProfileCommand(Guid UserId, string? Department, string? Position) : IRequest<Unit>;

public sealed class UpdateStaffProfileValidator : AbstractValidator<UpdateStaffProfileCommand>
{
    public UpdateStaffProfileValidator()
    {
        RuleFor(x => x.Department).MaximumLength(150).WithMessage("Phòng ban tối đa 150 ký tự.");
        RuleFor(x => x.Position).MaximumLength(150).WithMessage("Chức vụ tối đa 150 ký tự.");
    }
}

public sealed class UpdateStaffProfileHandler(IApplicationDbContext db) : IRequestHandler<UpdateStaffProfileCommand, Unit>
{
    public async Task<Unit> Handle(UpdateStaffProfileCommand request, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == request.UserId, ct)) throw new NotFoundException("Không tìm thấy người dùng.");
        var profile = await db.StaffProfiles.FirstOrDefaultAsync(p => p.UserId == request.UserId, ct);
        if (profile is null) db.StaffProfiles.Add(new StaffProfile(request.UserId, request.Department, request.Position));
        else profile.Update(request.Department, request.Position);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ---------- UC03: edit a staff account ----------

public record UpdateStaffCommand(
    Guid UserId, string FullName, string? Phone, string? Email, string? Username, string? Department, string? Position) : IRequest<Unit>;

public sealed class UpdateStaffValidator : AbstractValidator<UpdateStaffCommand>
{
    public UpdateStaffValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().WithMessage("Vui lòng nhập họ tên.").MaximumLength(100).WithMessage("Họ tên tối đa 100 ký tự.");
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.Phone) || !string.IsNullOrWhiteSpace(x.Email))
            .WithName("phone").WithMessage("Cần ít nhất số điện thoại hoặc email.");
        RuleFor(x => x.Phone).Must(p => Identifiers.NormalisePhone(p) is not null).When(x => !string.IsNullOrWhiteSpace(x.Phone) && !PersonalDataMask.IsMaskedPhone(x.Phone))
            .WithMessage("Số điện thoại không hợp lệ.");
        RuleFor(x => x.Email).Must(e => Identifiers.NormaliseEmail(e) is not null).When(x => !string.IsNullOrWhiteSpace(x.Email))
            .WithMessage("Email không hợp lệ.");
        RuleFor(x => x.Username).Must(u => Identifiers.Classify(u)?.Kind == IdentifierKind.Username)
            .When(x => !string.IsNullOrWhiteSpace(x.Username))
            .WithMessage("Tên đăng nhập gồm 4–30 ký tự a-z, 0-9, dấu chấm hoặc gạch dưới.");
        RuleFor(x => x.Department).MaximumLength(150).WithMessage("Phòng ban tối đa 150 ký tự.");
        RuleFor(x => x.Position).MaximumLength(150).WithMessage("Chức vụ tối đa 150 ký tự.");
    }
}

/// <summary>Only staff accounts (a staff profile or an admin role) are edited here; buyers keep their own profile (UC41).</summary>
public sealed class UpdateStaffHandler(IApplicationDbContext db, ICurrentUser currentUser, ISessionValidator sessions, SecurityAudit audit, IClock clock)
    : IRequestHandler<UpdateStaffCommand, Unit>
{
    public async Task<Unit> Handle(UpdateStaffCommand request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId, ct) ?? throw new NotFoundException("Không tìm thấy người dùng.");
        await StaffRules.EnsureStaffAsync(db, user.Id, ct);
        await StaffRules.EnsureMayManageAsync(db, currentUser, user.Id, ct);

        // The form of someone without IAM.PII.VIEW_FULL shows (and sends back) the masked number: that means "unchanged"
        var phone = !PersonalDataMask.IsMaskedPhone(request.Phone) ? Identifiers.NormalisePhone(request.Phone)
            : Identifiers.MaskPhone(user.Phone) == request.Phone!.Trim() ? user.Phone
            : throw new ValidationException([new FluentValidation.Results.ValidationFailure("phone", "Số điện thoại không hợp lệ.")]);
        var email = Identifiers.NormaliseEmail(request.Email);
        var username = string.IsNullOrWhiteSpace(request.Username) ? null : request.Username.Trim().ToLowerInvariant();
        if (phone is not null && await db.Users.AnyAsync(u => u.Id != user.Id && u.Phone == phone, ct))
            throw new ConflictException("Số điện thoại đã được dùng cho tài khoản khác.", "PHONE_TAKEN");
        if (email is not null && await db.Users.AnyAsync(u => u.Id != user.Id && u.Email == email, ct))
            throw new ConflictException("Email đã được dùng cho tài khoản khác.", "EMAIL_TAKEN");
        if (username is not null && await db.Users.AnyAsync(u => u.Id != user.Id && u.Username == username, ct))
            throw new ConflictException("Tên đăng nhập đã được dùng.", "USERNAME_TAKEN");

        var now = clock.UtcNow;
        var changed = new List<string>();
        if (user.FullName != request.FullName.Trim()) changed.Add("fullName");
        if (user.Phone != phone) changed.Add("phone");
        if (user.Email != email) changed.Add("email");
        if (user.Username != username) changed.Add("username");
        user.UpdateProfile(request.FullName, user.Gender, user.DateOfBirth);
        user.SetPhone(phone, now);
        user.SetEmail(email, now);
        if (username is null) user.ClearUsername(); else user.SetUsername(username);

        var profile = await db.StaffProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id, ct);
        if (profile is null) db.StaffProfiles.Add(new StaffProfile(user.Id, request.Department, request.Position));
        else profile.Update(request.Department, request.Position);
        await db.SaveChangesAsync(ct);
        sessions.InvalidateUser(user.Id);
        // Field names only: the values are personal data (ATTT 3.1 "che trường nhạy cảm")
        await audit.RecordAsync(SecurityAuditActions.StaffUpdated, user.Id, new { by = currentUser.UserId, changed }, ct);
        return Unit.Value;
    }
}

// ---------- UC03: delete a staff account ----------

public record DeleteStaffCommand(Guid UserId) : IRequest<Unit>;

/// <summary>
/// Soft delete (spec 4): the row and the name stay for the audit trail, sign-in and roles go, sessions are cut. Refused for
/// oneself, for an account that still has business attached (open orders, wallet money, a shop it owns) and for the last
/// full-access administrator.
/// </summary>
public sealed class DeleteStaffHandler(
    IApplicationDbContext db, ICurrentUser currentUser, IEnumerable<IAccountDeletionGuard> guards, SessionService sessions, SecurityAudit audit, IClock clock)
    : IRequestHandler<DeleteStaffCommand, Unit>
{
    public async Task<Unit> Handle(DeleteStaffCommand request, CancellationToken ct)
    {
        if (request.UserId == currentUser.UserId) throw new ConflictException("Bạn không thể tự xoá tài khoản của mình.", "SELF_DELETE");
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId, ct) ?? throw new NotFoundException("Không tìm thấy người dùng.");
        await StaffRules.EnsureStaffAsync(db, user.Id, ct);
        await StaffRules.EnsureMayManageAsync(db, currentUser, user.Id, ct);

        foreach (var guard in guards)
            if (await guard.GetBlockingReasonAsync(user.Id, ct) is { } reason)
                throw new ConflictException(reason.Replace("Bạn ", "Tài khoản này ").Replace("bạn ", "tài khoản "), "STAFF_DELETE_BLOCKED");

        if (await StaffRules.HoldsFullAccessAsync(db, user.Id, ct))
        {
            var others = await db.UserRoles.Where(ur => ur.UserId != user.Id
                    && db.Roles.Any(r => r.Id == ur.RoleId && r.Permissions.Any(p => p.PermissionCode == Permissions.All))
                    && db.Users.Any(u => u.Id == ur.UserId && u.Status == UserStatus.Active))
                .Select(ur => ur.UserId).Distinct().CountAsync(ct);
            if (others == 0) throw new ConflictException("Không thể xoá quản trị viên toàn quyền cuối cùng.", "LAST_SUPER_ADMIN");
        }

        var now = clock.UtcNow;
        await using var tx = await db.BeginTransactionAsync(ct);
        user.RemoveByOperator(now);
        await db.UserRoles.Where(ur => ur.UserId == user.Id).ExecuteDeleteAsync(ct);
        await db.ShopStaff.Where(s => s.UserId == user.Id && s.DeletedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.DeletedAt, now), ct);
        await db.UserIdentities.Where(i => i.UserId == user.Id).ExecuteDeleteAsync(ct);
        await db.DeviceTokens.Where(d => d.UserId == user.Id).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await sessions.RevokeAllAsync(user.Id, RevokeReasons.AccountDeleted, keepFamilyId: null, ct);
        await audit.RecordAsync(SecurityAuditActions.StaffDeleted, user.Id, new { by = currentUser.UserId }, ct);
        return Unit.Value;
    }
}

internal static class StaffRules
{
    public static async Task EnsureStaffAsync(IApplicationDbContext db, Guid userId, CancellationToken ct)
    {
        var staff = await db.StaffProfiles.AnyAsync(p => p.UserId == userId, ct) || await db.UserRoles.AnyAsync(ur => ur.UserId == userId, ct);
        if (!staff) throw new ConflictException("Chỉ sửa / xoá được tài khoản nhân viên (có vai trò quản trị).", "NOT_STAFF");
    }

    public static Task<bool> HoldsFullAccessAsync(IApplicationDbContext db, Guid userId, CancellationToken ct) =>
        db.UserRoles.AnyAsync(ur => ur.UserId == userId
            && db.Roles.Any(r => r.Id == ur.RoleId && r.Permissions.Any(p => p.PermissionCode == Permissions.All)), ct);

    /// <summary>A full-access account is managed only by someone with full access (same rule as granting such a role).</summary>
    public static async Task EnsureMayManageAsync(IApplicationDbContext db, ICurrentUser currentUser, Guid userId, CancellationToken ct)
    {
        if (currentUser.HasPermission(Permissions.All)) return;
        if (await HoldsFullAccessAsync(db, userId, ct)) throw new ForbiddenException("Chỉ Quản trị cao nhất mới sửa / xoá được tài khoản toàn quyền.");
    }
}
