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
