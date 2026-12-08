using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Account;
using ShopHub.Application.Identity;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;
using ValidationException = FluentValidation.ValidationException;

namespace ShopHub.Application.Features.Auth;

/// <summary>
/// UC01 "Tùy chọn bật 2FA": an account with two-step sign-in on gets, instead of a session, a ticket standing for
/// "first factor checked"; the session comes from <see cref="LoginTwoFactorCommand"/> with the authenticator code.
/// </summary>
public sealed class TwoFactorGate(ITwoFactorChallengeStore challenges)
{
    public static readonly TimeSpan TicketLifetime = TimeSpan.FromMinutes(5);
    public const int MaxWrongCodes = 5;

    public async Task<AuthenticationFailedException> ChallengeAsync(User user, CancellationToken ct) =>
        new("Nhập mã 6 số trong ứng dụng xác thực để hoàn tất đăng nhập.", "TWO_FACTOR_REQUIRED")
        {
            Details = new { twoFactorRequired = true, twoFactorTicket = await challenges.CreateAsync(user.Id, TicketLifetime, ct) },
        };
}

public record LoginTwoFactorCommand(string Ticket, string Code, string? Device) : IRequest<AuthResult>;

public sealed class LoginTwoFactorValidator : AbstractValidator<LoginTwoFactorCommand>
{
    public LoginTwoFactorValidator()
    {
        RuleFor(x => x.Ticket).NotEmpty().WithMessage("Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.");
        RuleFor(x => x.Code).NotEmpty().WithMessage("Vui lòng nhập mã xác thực.");
    }
}

public sealed class LoginTwoFactorHandler(
    IApplicationDbContext db, ITwoFactorChallengeStore challenges, IDataEncryptor encryptor, SessionService sessions,
    PasswordPolicy passwordPolicy, SecurityAudit audit, IClock clock)
    : IRequestHandler<LoginTwoFactorCommand, AuthResult>
{
    public async Task<AuthResult> Handle(LoginTwoFactorCommand request, CancellationToken ct)
    {
        var expired = new AuthenticationFailedException("Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.", "TWO_FACTOR_EXPIRED");
        var userId = await challenges.FindAsync(request.Ticket, ct) ?? throw expired;
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is not { Status: UserStatus.Active, TotpSecret: not null, TotpEnabledAt: not null })
        {
            await challenges.RemoveAsync(request.Ticket, ct);
            throw expired;
        }

        var now = clock.UtcNow;
        var step = Totp.Verify(encryptor.Decrypt(user.TotpSecret), request.Code, now, user.TotpLastStep);
        // The step is claimed with a conditional UPDATE: the same code used twice in parallel wins only once
        var claimed = step is { } s && await db.Users
            .Where(u => u.Id == user.Id && u.TotpLastStep < s)
            .ExecuteUpdateAsync(x => x.SetProperty(u => u.TotpLastStep, s), ct) == 1;
        if (!claimed)
        {
            var wrong = await challenges.RegisterFailureAsync(request.Ticket, ct);
            await audit.RecordAsync(SecurityAuditActions.LoginFailed, user.Id, new { method = "TOTP", reason = "WRONG_CODE" }, ct);
            if (wrong >= TwoFactorGate.MaxWrongCodes)
            {
                await challenges.RemoveAsync(request.Ticket, ct);
                throw new AuthenticationFailedException("Nhập sai mã quá nhiều lần. Vui lòng đăng nhập lại.", "TWO_FACTOR_EXPIRED");
            }
            throw new AuthenticationFailedException(
                $"Mã xác thực không đúng hoặc đã dùng. Bạn còn {TwoFactorGate.MaxWrongCodes - wrong} lần thử.", "TWO_FACTOR_WRONG_CODE");
        }

        await challenges.RemoveAsync(request.Ticket, ct);
        await PasswordExpiry.ApplyAsync(db, passwordPolicy, audit, user, now, ct);
        await LoginStamp.RecordAsync(db, user, now, ct);
        await audit.RecordAsync(SecurityAuditActions.Login, user.Id, new { method = "PASSWORD+TOTP" }, ct);
        return await sessions.StartAsync(user, request.Device, ct);
    }
}

// ---------- Turning it on and off (own account) ----------

public record TwoFactorStatusDto(bool Enabled, DateTimeOffset? EnabledAt);

public record TwoFactorSetupDto(string Secret, string OtpAuthUri);

public record GetTwoFactorStatusQuery : IRequest<TwoFactorStatusDto>;

public sealed class GetTwoFactorStatusHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<GetTwoFactorStatusQuery, TwoFactorStatusDto>
{
    public async Task<TwoFactorStatusDto> Handle(GetTwoFactorStatusQuery request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var enabledAt = await db.Users.Where(u => u.Id == userId).Select(u => u.TotpEnabledAt).FirstAsync(ct);
        return new(enabledAt is not null, enabledAt);
    }
}

/// <summary>Step 1: a new secret for the authenticator app (shown once, as text and as a QR code).</summary>
public record BeginTwoFactorSetupCommand(string Password) : IRequest<TwoFactorSetupDto>;

public sealed class BeginTwoFactorSetupHandler(
    IApplicationDbContext db, ICurrentUser currentUser, IPasswordHasher hasher, IDataEncryptor encryptor, ISystemParameters parameters)
    : IRequestHandler<BeginTwoFactorSetupCommand, TwoFactorSetupDto>
{
    public async Task<TwoFactorSetupDto> Handle(BeginTwoFactorSetupCommand request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        TwoFactorChecks.RequirePassword(hasher, request.Password, user);
        if (user.TwoFactorEnabled) throw new ConflictException("Xác thực 2 lớp đang bật.", "TWO_FACTOR_ON");

        var secret = Totp.NewSecret();
        user.BeginTotp(encryptor.Encrypt(secret));
        await db.SaveChangesAsync(ct);
        var issuer = await parameters.GetStringAsync(ParameterKeys.SitePlatformName, ct);
        var account = user.Email ?? user.Phone ?? user.Username ?? user.Id.ToString();
        return new(secret, Totp.ProvisioningUri(issuer, account, secret));
    }
}

/// <summary>Step 2: the first code from the app proves it holds the secret; from then on sign-in asks for a code.</summary>
public record EnableTwoFactorCommand(string Code) : IRequest<Unit>;

public sealed class EnableTwoFactorHandler(
    IApplicationDbContext db, ICurrentUser currentUser, IDataEncryptor encryptor, SecurityAudit audit, IClock clock)
    : IRequestHandler<EnableTwoFactorCommand, Unit>
{
    public async Task<Unit> Handle(EnableTwoFactorCommand request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        if (user.TwoFactorEnabled) throw new ConflictException("Xác thực 2 lớp đang bật.", "TWO_FACTOR_ON");
        if (user.TotpSecret is null) throw new ConflictException("Vui lòng bắt đầu lại bước thiết lập.", "TWO_FACTOR_NO_SETUP");

        var now = clock.UtcNow;
        var step = Totp.Verify(encryptor.Decrypt(user.TotpSecret), request.Code, now, 0)
            ?? throw new ValidationException([new ValidationFailure("code", "Mã xác thực không đúng. Kiểm tra giờ trên điện thoại rồi thử lại.")]);
        user.EnableTotp(step, now);
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync(SecurityAuditActions.TwoFactorEnabled, user.Id, null, ct);
        return Unit.Value;
    }
}

/// <summary>Turning it off needs the password and a current code (a stolen session alone cannot remove it).</summary>
public record DisableTwoFactorCommand(string Password, string Code) : IRequest<Unit>;

public sealed class DisableTwoFactorHandler(
    IApplicationDbContext db, ICurrentUser currentUser, IPasswordHasher hasher, IDataEncryptor encryptor, SecurityAudit audit, IClock clock)
    : IRequestHandler<DisableTwoFactorCommand, Unit>
{
    public async Task<Unit> Handle(DisableTwoFactorCommand request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var user = await db.Users.FirstAsync(u => u.Id == userId, ct);
        TwoFactorChecks.RequirePassword(hasher, request.Password, user);
        if (!user.TwoFactorEnabled || user.TotpSecret is null) return Unit.Value;
        if (Totp.Verify(encryptor.Decrypt(user.TotpSecret), request.Code, clock.UtcNow, user.TotpLastStep) is null)
            throw new ValidationException([new ValidationFailure("code", "Mã xác thực không đúng hoặc đã dùng.")]);

        user.DisableTotp();
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync(SecurityAuditActions.TwoFactorDisabled, user.Id, new { by = "self" }, ct);
        return Unit.Value;
    }
}

internal static class TwoFactorChecks
{
    public static void RequirePassword(IPasswordHasher hasher, string password, User user)
    {
        if (!hasher.Verify(password ?? "", user.PasswordHash))
            throw new ValidationException([new ValidationFailure("password", "Mật khẩu không đúng.")]);
    }
}
