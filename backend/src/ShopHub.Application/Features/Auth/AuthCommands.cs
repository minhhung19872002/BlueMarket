using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Identity;
using ShopHub.Application.Features.Members;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Features.Auth;

// ---------- OTP ----------

// CaptchaToken: answer of the captcha widget once the IP has asked for SECURITY.OTP_CAPTCHA_AFTER codes in the hour (7.2)
public record SendOtpCommand(string Target, OtpPurpose Purpose, string? CaptchaToken = null) : IRequest<OtpIssued>;

public sealed class SendOtpValidator : AbstractValidator<SendOtpCommand>
{
    public SendOtpValidator()
    {
        RuleFor(x => x.Target).Must(t => Identifiers.NormaliseOtpTarget(t) is not null)
            .WithMessage("Số điện thoại hoặc email không hợp lệ.");
        RuleFor(x => x.Purpose).Must(p => p is OtpPurpose.Register or OtpPurpose.Login or OtpPurpose.ResetPassword or OtpPurpose.Activate)
            .WithMessage("Mục đích gửi mã không hợp lệ.");
    }
}

public sealed class SendOtpHandler(IApplicationDbContext db, OtpService otp, ICaptchaVerifier captcha, ICurrentUser currentUser,
    ISystemParameters parameters, IClock clock) : IRequestHandler<SendOtpCommand, OtpIssued>
{
    public async Task<OtpIssued> Handle(SendOtpCommand request, CancellationToken ct)
    {
        var target = Identifiers.NormaliseOtpTarget(request.Target)!;
        await RequireCaptchaAsync(request.CaptchaToken, ct);
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Phone == target || u.Email == target, ct);

        // UC40: the number is in the imported member list → the client switches to the activation flow
        if (request.Purpose == OtpPurpose.Register && user is { Status: UserStatus.PendingActivation })
            throw new ConflictException("Số điện thoại đã có trong danh sách đoàn viên. Vui lòng kích hoạt tài khoản.", "NEEDS_ACTIVATION");
        if (request.Purpose == OtpPurpose.Register && user is not null)
            throw new ConflictException(Identifiers.IsPhone(target)
                ? "Số điện thoại đã được đăng ký."
                : "Email đã được đăng ký.", "ALREADY_REGISTERED");

        // Login / reset: only deliver to an existing active account, but answer the same either way
        var deliver = request.Purpose == OtpPurpose.Register
                      || (request.Purpose == OtpPurpose.Activate ? user is { Status: UserStatus.PendingActivation } : user is { Status: UserStatus.Active });
        if (request.Purpose == OtpPurpose.Activate && !Identifiers.IsPhone(target))
            throw new ValidationException([new FluentValidation.Results.ValidationFailure("target", "Kích hoạt tài khoản bằng số điện thoại.")]);
        if (request.Purpose == OtpPurpose.Login && !Identifiers.IsPhone(target))
            throw new ValidationException([new FluentValidation.Results.ValidationFailure("target", "Đăng nhập bằng mã chỉ hỗ trợ số điện thoại.")]);

        return await otp.IssueAsync(target, request.Purpose, deliver, ct);
    }

    // 7.2: bots asking for codes in bulk meet a captcha; a person signing up asks for one or two and never sees it
    private async Task RequireCaptchaAsync(string? token, CancellationToken ct)
    {
        var config = await captcha.GetConfigAsync(ct);
        if (!config.Enabled) return;
        var after = (int)await parameters.GetIntAsync(ParameterKeys.SecurityOtpCaptchaAfter, ct);
        if (after > 0)
        {
            var ip = currentUser.IpAddress;
            var since = clock.UtcNow.AddHours(-1);
            if (ip is null || await db.OtpCodes.CountAsync(o => o.Ip == ip && o.CreatedAt > since, ct) < after) return;
        }
        if (await captcha.VerifyAsync(token, currentUser.IpAddress, ct)) return;
        AppMetrics.OtpRefused("CAPTCHA_REQUIRED");
        throw new AuthenticationFailedException(string.IsNullOrEmpty(token)
            ? "Vui lòng xác nhận bạn không phải là máy trước khi gửi mã."
            : "Xác nhận captcha không thành công. Vui lòng thử lại.", "CAPTCHA_REQUIRED")
        { Details = new { captchaRequired = true, captchaProvider = config.Provider, captchaSiteKey = config.SiteKey } };
    }
}

public record VerifyOtpCommand(string Target, OtpPurpose Purpose, string Code) : IRequest<OtpTicketDto>;

public record OtpTicketDto(string Ticket);

public sealed class VerifyOtpValidator : AbstractValidator<VerifyOtpCommand>
{
    public VerifyOtpValidator()
    {
        RuleFor(x => x.Target).Must(t => Identifiers.NormaliseOtpTarget(t) is not null)
            .WithMessage("Số điện thoại hoặc email không hợp lệ.");
        RuleFor(x => x.Code).Cascade(CascadeMode.Stop).NotEmpty().WithMessage("Vui lòng nhập mã xác thực.")
            .Matches(@"^\d{6}$").WithMessage("Mã xác thực gồm 6 chữ số.");
        RuleFor(x => x.Purpose).Must(p => p is OtpPurpose.Register or OtpPurpose.ResetPassword or OtpPurpose.Activate)
            .WithMessage("Mục đích xác thực không hợp lệ.");
    }
}

public sealed class VerifyOtpHandler(OtpService otp) : IRequestHandler<VerifyOtpCommand, OtpTicketDto>
{
    public async Task<OtpTicketDto> Handle(VerifyOtpCommand request, CancellationToken ct) =>
        new(await otp.VerifyForTicketAsync(Identifiers.NormaliseOtpTarget(request.Target)!, request.Purpose, request.Code, ct));
}

// ---------- Register ----------

// UC40: the union unit and the place are optional for the API (ShopHub clients) — the Chợ Tết site always sends them
public record RegisterCommand(string Target, string Ticket, string Password, string FullName, bool AcceptTerms, string? Device,
    MembershipInput? Member = null) : IRequest<AuthResult>;

public sealed class RegisterValidator : AbstractValidator<RegisterCommand>
{
    public RegisterValidator()
    {
        RuleFor(x => x.Target).Must(t => Identifiers.NormaliseOtpTarget(t) is not null)
            .WithMessage("Số điện thoại hoặc email không hợp lệ.");
        RuleFor(x => x.Ticket).NotEmpty().WithMessage("Thiếu mã xác thực. Vui lòng xác thực số điện thoại/email trước.");
        RuleFor(x => x.Password).StrongPassword();
        RuleFor(x => x.FullName).NotEmpty().WithMessage("Vui lòng nhập họ tên.")
            .MaximumLength(100).WithMessage("Họ tên tối đa 100 ký tự.");
        RuleFor(x => x.AcceptTerms).Equal(true)
            .WithMessage("Bạn cần đồng ý Điều khoản sử dụng và Chính sách xử lý dữ liệu cá nhân.");
    }
}

public sealed class RegisterHandler(
    IApplicationDbContext db,
    OtpService otp,
    SessionService sessions,
    IPasswordHasher hasher,
    PasswordPolicy passwordPolicy,
    MemberEnrolment enrolment,
    IClock clock) : IRequestHandler<RegisterCommand, AuthResult>
{
    public async Task<AuthResult> Handle(RegisterCommand request, CancellationToken ct)
    {
        var target = Identifiers.NormaliseOtpTarget(request.Target)!;
        var isPhone = Identifiers.IsPhone(target);
        await passwordPolicy.EnsureRulesAsync(request.Password, "password", ct);

        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Phone == target || u.Email == target, ct))
            throw new ConflictException(isPhone ? "Số điện thoại đã được đăng ký." : "Email đã được đăng ký.", "ALREADY_REGISTERED");

        if (request.Member is not null) await enrolment.ValidateAsync(request.Member, ct);
        await otp.RedeemTicketAsync(target, OtpPurpose.Register, request.Ticket, ct);

        var user = User.Register(isPhone ? target : null, isPhone ? null : target, hasher.Hash(request.Password),
            request.FullName, clock.UtcNow);
        user.RecordSuccessfulLogin(clock.UtcNow);
        db.Users.Add(user);
        await enrolment.EnrolAsync(user.Id, MemberSource.SelfRegistered, request.Member, ct);
        await enrolment.RecordConsentAsync(user.Id, ct);
        // The unique index is the real guard against two parallel registrations of one number
        await db.SaveChangesAsync(ct);

        return await sessions.StartAsync(user, request.Device, ct);
    }
}

// ---------- Login ----------

// CaptchaToken: answer of the captcha widget, required after SECURITY.CAPTCHA_AFTER_FAILURES failures (ATTT 1.4)
public record LoginCommand(string Identifier, string Password, string? Device, string? CaptchaToken = null) : IRequest<AuthResult>;

public sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(x => x.Identifier).NotEmpty().WithMessage("Vui lòng nhập số điện thoại, email hoặc tên đăng nhập.");
        RuleFor(x => x.Password).NotEmpty().WithMessage("Vui lòng nhập mật khẩu.");
    }
}

public sealed class LoginHandler(
    IApplicationDbContext db,
    SessionService sessions,
    IPasswordHasher hasher,
    ISystemParameters parameters,
    PasswordPolicy passwordPolicy,
    SecurityAudit audit,
    IUnknownLoginCounter unknownLogins,
    ICaptchaVerifier captcha,
    ICurrentUser currentUser,
    TwoFactorGate twoFactor,
    IClock clock) : IRequestHandler<LoginCommand, AuthResult>
{
    public async Task<AuthResult> Handle(LoginCommand request, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var user = await FindAsync(request.Identifier, ct);
        var key = Identifiers.Classify(request.Identifier)?.Value ?? request.Identifier;

        // ATTT 1.4: after N failures in the window a captcha answer is required — for unknown identifiers too
        var captchaConfig = await captcha.GetConfigAsync(ct);
        if (captchaConfig.Enabled)
        {
            var failures = user is null
                ? await unknownLogins.FailuresAsync(key, ct)
                : await RecentFailuresAsync(user, now, ct);
            if (failures >= await CaptchaThresholdAsync(ct) && !await captcha.VerifyAsync(request.CaptchaToken, currentUser.IpAddress, ct))
                throw new AuthenticationFailedException(
                    string.IsNullOrEmpty(request.CaptchaToken)
                        ? "Vui lòng xác nhận bạn không phải là máy trước khi đăng nhập."
                        : "Xác nhận captcha không thành công. Vui lòng thử lại.", "CAPTCHA_REQUIRED")
                { Details = CaptchaDetails(captchaConfig) };
        }

        if (user is null)
        {
            hasher.SimulateVerify(request.Password);
            // Same countdown and lock as a real account (ATTT 1.4) — the answer never reveals whether the account exists
            var (left, lockEnd) = await unknownLogins.RegisterFailureAsync(key,
                (int)await parameters.GetIntAsync(ParameterKeys.AuthMaxFailedLogin, ct),
                TimeSpan.FromMinutes(await parameters.GetIntAsync(ParameterKeys.SecurityFailedLoginWindowMinutes, ct)),
                TimeSpan.FromMinutes(await parameters.GetIntAsync(ParameterKeys.AuthLockoutMinutes, ct)), ct);
            await audit.RecordAsync(SecurityAuditActions.LoginFailed, null,
                new { identifier = MaskIdentifier(request.Identifier), reason = "UNKNOWN_ACCOUNT" }, ct);
            throw await WrongCredentialsAsync(left, lockEnd, now, ct);
        }

        // UC40: imported member without a password yet — TODO-CONFIRM Q20: telling the account exists eases activation
        if (user.Status == UserStatus.PendingActivation)
        {
            hasher.SimulateVerify(request.Password);
            throw new AuthenticationFailedException("Tài khoản đoàn viên chưa được kích hoạt. Vui lòng kích hoạt bằng mã OTP gửi tới số điện thoại.",
                "NEEDS_ACTIVATION");
        }

        if (user.IsTemporarilyLocked(now))
        {
            await audit.RecordAsync(SecurityAuditActions.LoginFailed, user.Id, new { reason = "TEMPORARILY_LOCKED" }, ct);
            throw TemporarilyLocked(user.LockedUntil!.Value, now);
        }

        if (!hasher.Verify(request.Password, user.PasswordHash))
        {
            var (remaining, lockedUntil) = await RegisterFailureAsync(user.Id, now, ct);
            await audit.RecordAsync(SecurityAuditActions.LoginFailed, user.Id, new { reason = "WRONG_PASSWORD", remaining }, ct);
            throw await WrongCredentialsAsync(remaining, lockedUntil, now, ct);
        }

        if (user.Status == UserStatus.Locked)
        {
            await audit.RecordAsync(SecurityAuditActions.LoginFailed, user.Id, new { reason = "ACCOUNT_LOCKED" }, ct);
            throw new AuthenticationFailedException("Tài khoản đã bị khoá. Vui lòng liên hệ bộ phận hỗ trợ.", "ACCOUNT_LOCKED");
        }

        // ATTT 1.2: hashes from before PBKDF2-SHA512 are replaced while the plain password is at hand
        if (hasher.NeedsRehash(user.PasswordHash))
        {
            var rehashed = hasher.Hash(request.Password);
            await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, rehashed), ct);
        }

        if (user.TwoFactorEnabled) throw await twoFactor.ChallengeAsync(user, ct);
        await PasswordExpiry.ApplyAsync(db, passwordPolicy, audit, user, now, ct);
        await LoginStamp.RecordAsync(db, user, now, ct);
        await audit.RecordAsync(SecurityAuditActions.Login, user.Id, new { method = "PASSWORD" }, ct);
        return await sessions.StartAsync(user, request.Device, ct);
    }

    private async Task<AuthenticationFailedException> WrongCredentialsAsync(int remaining, DateTimeOffset? lockedUntil,
        DateTimeOffset now, CancellationToken ct)
    {
        if (lockedUntil is { } until && until > now) return TemporarilyLocked(until, now);
        // Tell the form to show the captcha for the next try once the threshold is reached
        var max = (int)await parameters.GetIntAsync(ParameterKeys.AuthMaxFailedLogin, ct);
        var captchaConfig = await captcha.GetConfigAsync(ct);
        var details = captchaConfig.Enabled && max - remaining >= await CaptchaThresholdAsync(ct) ? CaptchaDetails(captchaConfig) : null;
        if (remaining > 0 && await parameters.GetBoolAsync(ParameterKeys.SecurityShowRemainingAttempts, ct))
            return new AuthenticationFailedException(
                $"Thông tin đăng nhập không đúng. Bạn còn {remaining} lần thử trước khi tài khoản bị khoá tạm.", "WRONG_PASSWORD")
            { Details = details };
        return new AuthenticationFailedException { Details = details };
    }

    private static object CaptchaDetails(CaptchaConfig config) =>
        new { captchaRequired = true, captchaProvider = config.Provider, captchaSiteKey = config.SiteKey };

    private async Task<int> CaptchaThresholdAsync(CancellationToken ct) =>
        (int)await parameters.GetIntAsync(ParameterKeys.SecurityCaptchaAfterFailures, ct);

    // Failures of a real account that still count (inside the window)
    private async Task<int> RecentFailuresAsync(User user, DateTimeOffset now, CancellationToken ct)
    {
        var windowStart = now.AddMinutes(-await parameters.GetIntAsync(ParameterKeys.SecurityFailedLoginWindowMinutes, ct));
        return user.FirstFailedLoginAt is { } first && first >= windowStart ? user.FailedLoginCount : 0;
    }

    private static AuthenticationFailedException TemporarilyLocked(DateTimeOffset until, DateTimeOffset now)
    {
        var minutes = (int)Math.Ceiling((until - now).TotalMinutes);
        return new AuthenticationFailedException(
            $"Tài khoản tạm khoá do đăng nhập sai nhiều lần. Vui lòng thử lại sau {minutes} phút.", "TEMPORARILY_LOCKED");
    }

    // The log keeps enough to spot a guessing run without storing a full phone number / email of a stranger
    private static string MaskIdentifier(string identifier)
    {
        var value = identifier.Trim();
        return value.Length <= 4 ? new string('*', value.Length) : value[..2] + new string('*', value.Length - 4) + value[^2..];
    }

    private async Task<User?> FindAsync(string identifier, CancellationToken ct)
    {
        if (Identifiers.Classify(identifier) is not var (kind, value)) return null;
        // Not tracked: sign-in writes the user row only with set-based UPDATEs (a tracked copy would hold a stale version)
        var users = db.Users.AsNoTracking();
        users = kind switch
        {
            IdentifierKind.Phone => users.Where(u => u.Phone == value),
            IdentifierKind.Email => users.Where(u => u.Email == value),
            // UC39: a username-shaped identifier may also be a mã đoàn viên
            _ => users.Where(u => u.Username == value
                                  || db.MemberProfiles.Any(m => m.UserId == u.Id && m.MemberCode == value.ToUpper())),
        };
        return await users.FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// ATTT 1.4: N wrong passwords within M minutes lock the account for T minutes. One atomic UPDATE (every SET reads
    /// the row as it was), so parallel wrong guesses cannot slip past the limit. Returns the tries left and the lock.
    /// </summary>
    private async Task<(int Remaining, DateTimeOffset? LockedUntil)> RegisterFailureAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var max = (int)await parameters.GetIntAsync(ParameterKeys.AuthMaxFailedLogin, ct);
        var lockUntil = now.AddMinutes(await parameters.GetIntAsync(ParameterKeys.AuthLockoutMinutes, ct));
        var windowStart = now.AddMinutes(-await parameters.GetIntAsync(ParameterKeys.SecurityFailedLoginWindowMinutes, ct));
        await db.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(u => u.LockedUntil, u =>
                    (u.FirstFailedLoginAt == null || u.FirstFailedLoginAt < windowStart ? 0 : u.FailedLoginCount) + 1 >= max
                        ? lockUntil : u.LockedUntil)
                .SetProperty(u => u.FirstFailedLoginAt, u =>
                    (u.FirstFailedLoginAt == null || u.FirstFailedLoginAt < windowStart ? 0 : u.FailedLoginCount) + 1 >= max
                        ? null
                        : u.FirstFailedLoginAt == null || u.FirstFailedLoginAt < windowStart ? now : u.FirstFailedLoginAt)
                .SetProperty(u => u.FailedLoginCount, u =>
                    (u.FirstFailedLoginAt == null || u.FirstFailedLoginAt < windowStart ? 0 : u.FailedLoginCount) + 1 >= max
                        ? 0
                        : (u.FirstFailedLoginAt == null || u.FirstFailedLoginAt < windowStart ? 0 : u.FailedLoginCount) + 1), ct);

        var state = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.FailedLoginCount, u.LockedUntil }).SingleAsync(ct);
        return (Math.Max(max - state.FailedLoginCount, 0), state.LockedUntil);
    }
}

/// <summary>
/// ATTT 1.3đ-e: a password past its age puts the account in "must change password" (the gate middleware then lets
/// it reach only the change-password endpoint); changing it clears the flag and the account is usable again.
/// </summary>
internal static class PasswordExpiry
{
    public static async Task ApplyAsync(IApplicationDbContext db, PasswordPolicy policy, SecurityAudit audit, User user,
        DateTimeOffset now, CancellationToken ct)
    {
        if (user.MustChangePassword) return;
        var maxAge = await policy.MaxAgeDaysAsync(user.Id, ct);
        if (!user.IsPasswordExpired(now, maxAge)) return;

        user.RequirePasswordChange();
        await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.MustChangePassword, true), ct);
        await audit.RecordAsync(SecurityAuditActions.PasswordExpired, user.Id, new { maxAgeDays = maxAge }, ct);
    }
}

public record LoginWithOtpCommand(string Phone, string Code, string? Device) : IRequest<AuthResult>;

public sealed class LoginWithOtpValidator : AbstractValidator<LoginWithOtpCommand>
{
    public LoginWithOtpValidator()
    {
        RuleFor(x => x.Phone).Must(p => Identifiers.NormalisePhone(p) is not null).WithMessage("Số điện thoại không hợp lệ.");
        RuleFor(x => x.Code).Cascade(CascadeMode.Stop).NotEmpty().WithMessage("Vui lòng nhập mã xác thực.")
            .Matches(@"^\d{6}$").WithMessage("Mã xác thực gồm 6 chữ số.");
    }
}

public sealed class LoginWithOtpHandler(
    IApplicationDbContext db, OtpService otp, SessionService sessions, PasswordPolicy passwordPolicy, SecurityAudit audit,
    TwoFactorGate twoFactor, IClock clock)
    : IRequestHandler<LoginWithOtpCommand, AuthResult>
{
    public async Task<AuthResult> Handle(LoginWithOtpCommand request, CancellationToken ct)
    {
        var phone = Identifiers.NormalisePhone(request.Phone)!;
        var code = await otp.VerifyAsync(phone, OtpPurpose.Login, request.Code, ct);
        await otp.ConsumeAsync(code, ct);

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Phone == phone, ct) ?? throw new AuthenticationFailedException();
        if (user.Status != UserStatus.Active)
        {
            await audit.RecordAsync(SecurityAuditActions.LoginFailed, user.Id, new { method = "OTP", reason = "ACCOUNT_LOCKED" }, ct);
            throw new AuthenticationFailedException("Tài khoản đã bị khoá. Vui lòng liên hệ bộ phận hỗ trợ.", "ACCOUNT_LOCKED");
        }

        if (user.TwoFactorEnabled) throw await twoFactor.ChallengeAsync(user, ct);
        var now = clock.UtcNow;
        await PasswordExpiry.ApplyAsync(db, passwordPolicy, audit, user, now, ct);
        await LoginStamp.RecordAsync(db, user, now, ct);
        await audit.RecordAsync(SecurityAuditActions.Login, user.Id, new { method = "OTP" }, ct);
        return await sessions.StartAsync(user, request.Device, ct);
    }
}

/// <summary>
/// A successful sign-in clears the failure counter and stamps last_login_at with one set-based statement: several
/// devices signing in to one account at the same moment would otherwise trip the user row's version (409, L061).
/// </summary>
internal static class LoginStamp
{
    public static async Task RecordAsync(IApplicationDbContext db, User user, DateTimeOffset now, CancellationToken ct)
    {
        await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(u => u
            .SetProperty(x => x.FailedLoginCount, 0)
            .SetProperty(x => x.LockedUntil, (DateTimeOffset?)null)
            .SetProperty(x => x.LastLoginAt, now), ct);
    }
}

// ---------- Refresh / logout ----------

/// <param name="Reauthenticated">The phone app unlocked the session with biometrics just before (ATTT 2.1)</param>
public record RefreshCommand(string RefreshToken, string? Device, bool Reauthenticated = false) : IRequest<AuthResult>;

public sealed class RefreshValidator : AbstractValidator<RefreshCommand>
{
    public RefreshValidator() =>
        RuleFor(x => x.RefreshToken).NotEmpty().WithMessage("Thiếu refresh token.");
}

public sealed class RefreshHandler(SessionService sessions) : IRequestHandler<RefreshCommand, AuthResult>
{
    public Task<AuthResult> Handle(RefreshCommand request, CancellationToken ct) =>
        sessions.RotateAsync(request.RefreshToken, request.Device, ct, request.Reauthenticated);
}

public record LogoutCommand(string? RefreshToken) : IRequest<Unit>;

public sealed class LogoutHandler(
    IApplicationDbContext db, SessionService sessions, ISecretGenerator secrets, ICurrentUser currentUser, SecurityAudit audit)
    : IRequestHandler<LogoutCommand, Unit>
{
    public async Task<Unit> Handle(LogoutCommand request, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(request.RefreshToken))
        {
            var hash = secrets.Hash(request.RefreshToken);
            var token = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
            if (token is not null)
            {
                await sessions.RevokeFamilyAsync(token.UserId, token.FamilyId, RevokeReasons.Logout, ct);
                await audit.RecordAsync(SecurityAuditActions.Logout, token.UserId, null, ct);
            }
        }
        else if (currentUser is { UserId: { } userId, SessionId: { } sessionId })
        {
            await sessions.RevokeFamilyAsync(userId, sessionId, RevokeReasons.Logout, ct);
            await audit.RecordAsync(SecurityAuditActions.Logout, userId, null, ct);
        }
        return Unit.Value;
    }
}

// ---------- Reset password ----------

public record ResetPasswordCommand(string Target, string Ticket, string NewPassword) : IRequest<Unit>;

public sealed class ResetPasswordValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordValidator()
    {
        RuleFor(x => x.Target).Must(t => Identifiers.NormaliseOtpTarget(t) is not null)
            .WithMessage("Số điện thoại hoặc email không hợp lệ.");
        RuleFor(x => x.Ticket).NotEmpty().WithMessage("Thiếu mã xác thực.");
        RuleFor(x => x.NewPassword).StrongPassword();
    }
}

public sealed class ResetPasswordHandler(
    IApplicationDbContext db, OtpService otp, SessionService sessions, PasswordPolicy passwordPolicy, SecurityAudit audit)
    : IRequestHandler<ResetPasswordCommand, Unit>
{
    public async Task<Unit> Handle(ResetPasswordCommand request, CancellationToken ct)
    {
        var target = Identifiers.NormaliseOtpTarget(request.Target)!;
        // Rules first: a rejected password must not burn the one-time ticket
        await passwordPolicy.EnsureRulesAsync(request.NewPassword, "newPassword", ct);
        await otp.RedeemTicketAsync(target, OtpPurpose.ResetPassword, request.Ticket, ct);

        var user = await db.Users.FirstOrDefaultAsync(u => u.Phone == target || u.Email == target, ct)
            ?? throw new ConflictException("Phiên xác thực đã hết hạn. Vui lòng xác thực lại.", "TICKET_INVALID");
        await passwordPolicy.ChangeAsync(user, request.NewPassword, "newPassword", ct);
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync(SecurityAuditActions.PasswordChanged, user.Id, new { method = "OTP_RESET" }, ct);

        // A reset means the old password may be known to someone else: end every session
        await sessions.RevokeAllAsync(user.Id, RevokeReasons.PasswordChanged, keepFamilyId: null, ct);
        return Unit.Value;
    }
}
