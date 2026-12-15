using ShopHub.Domain.Common;

namespace ShopHub.Domain.Iam;

public enum UserStatus
{
    Active,
    Locked,
    Deleted,
    // Imported member account (spec 8): no password yet, activated by the member with an SMS code (UC40)
    PendingActivation,
}

public enum Gender
{
    Male,
    Female,
    Other,
}

public class User : AuditableEntity
{
    private User() { }

    public static User Register(string? phone, string? email, string passwordHash, string fullName, DateTimeOffset now)
    {
        if (phone is null && email is null) throw new BusinessRuleException("Cần số điện thoại hoặc email để đăng ký.");
        return new User
        {
            Phone = phone,
            Email = email,
            PasswordHash = passwordHash,
            FullName = fullName.Trim(),
            Status = UserStatus.Active,
            PhoneVerifiedAt = phone is null ? null : now,
            EmailVerifiedAt = email is null ? null : now,
            ConsentedAt = now,
            PasswordChangedAt = now,
        };
    }

    /// <summary>Spec 8: a member account created by the import — no password, cannot sign in until activated.</summary>
    public static User Import(string phone, string? email, string fullName, Gender? gender, DateOnly? dateOfBirth)
    {
        if (string.IsNullOrWhiteSpace(fullName)) throw new BusinessRuleException("Thiếu họ tên.");
        return new User
        {
            Phone = phone,
            Email = email,
            FullName = fullName.Trim(),
            Gender = gender,
            DateOfBirth = dateOfBirth,
            Status = UserStatus.PendingActivation,
        };
    }

    /// <summary>UC40 kích hoạt: the member proved the phone with an SMS code, chose a password and accepted the data policy.</summary>
    public void Activate(string passwordHash, string? fullName, DateTimeOffset now)
    {
        if (Status != UserStatus.PendingActivation) throw new BusinessRuleException("Tài khoản đã được kích hoạt.");
        Status = UserStatus.Active;
        PasswordHash = passwordHash;
        if (!string.IsNullOrWhiteSpace(fullName)) FullName = fullName.Trim();
        PhoneVerifiedAt = now;
        ConsentedAt = now;
        PasswordChangedAt = now;
    }

    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? Username { get; private set; }
    public string PasswordHash { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string? AvatarUrl { get; private set; }
    public Gender? Gender { get; private set; }
    public DateOnly? DateOfBirth { get; private set; }
    public UserStatus Status { get; private set; }
    public string? LockReason { get; private set; }
    public DateTimeOffset? PhoneVerifiedAt { get; private set; }
    public DateTimeOffset? EmailVerifiedAt { get; private set; }
    public int FailedLoginCount { get; private set; }
    // Start of the current failed-login window (ATTT 1.4: N failures within M minutes)
    public DateTimeOffset? FirstFailedLoginAt { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    public DateTimeOffset? LastLoginAt { get; private set; }
    public bool MustChangePassword { get; private set; }

    // Last time the password was set by its owner or an admin (ATTT 1.3c-e: expiry); null = since CreatedAt
    public DateTimeOffset? PasswordChangedAt { get; private set; }

    // UC01 two-step sign-in (TOTP, RFC 6238): secret encrypted at rest; on once TotpEnabledAt is set.
    // TotpLastStep is the last accepted 30-second step, so a code can never be used twice.
    public string? TotpSecret { get; private set; }
    public DateTimeOffset? TotpEnabledAt { get; private set; }
    public long TotpLastStep { get; private set; }
    public bool TwoFactorEnabled => TotpEnabledAt is not null;

    // Consent to personal data processing (Decree 13/2023/NĐ-CP), captured at registration
    public DateTimeOffset? ConsentedAt { get; private set; }

    public uint Version { get; private set; }

    public bool IsTemporarilyLocked(DateTimeOffset now) => LockedUntil is { } until && until > now;

    public void SetUsername(string username) => Username = username.Trim().ToLowerInvariant();

    public void RequirePasswordChange() => MustChangePassword = true;

    public void ChangePassword(string newHash, DateTimeOffset now)
    {
        PasswordHash = newHash;
        PasswordChangedAt = now;
        MustChangePassword = false;
        FailedLoginCount = 0;
        FirstFailedLoginAt = null;
        LockedUntil = null;
    }

    /// <summary>The password is older than <paramref name="maxAgeDays"/> (0 = never expires).</summary>
    public bool IsPasswordExpired(DateTimeOffset now, int maxAgeDays) =>
        maxAgeDays > 0 && now - (PasswordChangedAt ?? CreatedAt) >= TimeSpan.FromDays(maxAgeDays);

    public void RecordSuccessfulLogin(DateTimeOffset now)
    {
        FailedLoginCount = 0;
        FirstFailedLoginAt = null;
        LockedUntil = null;
        LastLoginAt = now;
    }

    public void UpdateProfile(string fullName, Gender? gender, DateOnly? dateOfBirth)
    {
        FullName = fullName.Trim();
        Gender = gender;
        DateOfBirth = dateOfBirth;
    }

    public void ChangePhone(string phone, DateTimeOffset now)
    {
        Phone = phone;
        PhoneVerifiedAt = now;
    }

    public void ChangeEmail(string email, DateTimeOffset now)
    {
        Email = email;
        EmailVerifiedAt = now;
    }

    public void SetAvatar(string? url) => AvatarUrl = url;

    public void Lock(string reason)
    {
        if (Status == UserStatus.Deleted) throw new BusinessRuleException("Tài khoản đã bị xoá.");
        Status = UserStatus.Locked;
        LockReason = reason.Trim();
    }

    /// <summary>Starts (or restarts) enrolment with a new encrypted secret; sign-in is unchanged until confirmed.</summary>
    public void BeginTotp(string encryptedSecret)
    {
        if (TwoFactorEnabled) throw new InvalidOperationException("Two-step sign-in is already on.");
        TotpSecret = encryptedSecret;
        TotpLastStep = 0;
    }

    public void EnableTotp(long acceptedStep, DateTimeOffset now)
    {
        if (TotpSecret is null) throw new InvalidOperationException("No enrolment in progress.");
        TotpEnabledAt = now;
        TotpLastStep = acceptedStep;
    }

    public void DisableTotp()
    {
        TotpSecret = null;
        TotpEnabledAt = null;
        TotpLastStep = 0;
    }

    public void Unlock()
    {
        if (Status != UserStatus.Locked) throw new BusinessRuleException("Tài khoản không ở trạng thái bị khoá.");
        // L290: an imported member locked before activating (no password yet) goes back to waiting for activation
        Status = string.IsNullOrEmpty(PasswordHash) ? UserStatus.PendingActivation : UserStatus.Active;
        LockReason = null;
        FailedLoginCount = 0;
        FirstFailedLoginAt = null;
        LockedUntil = null;
    }

    /// <summary>
    /// UC03: an operator deletes a staff account. Unlike <see cref="Anonymise"/> the name stays, so the audit trail still
    /// says who did what; sign-in is gone (no password, soft-deleted) and phone / e-mail / username are free again
    /// (their unique indexes skip deleted rows).
    /// </summary>
    public void RemoveByOperator(DateTimeOffset now)
    {
        if (Status == UserStatus.Deleted) throw new BusinessRuleException("Tài khoản đã bị xoá.");
        PasswordHash = string.Empty;
        Status = UserStatus.Deleted;
        DeletedAt = now;
    }

    public void SetPhone(string? phone, DateTimeOffset now)
    {
        if (phone == Phone) return;
        Phone = phone;
        PhoneVerifiedAt = phone is null ? null : now;
    }

    public void SetEmail(string? email, DateTimeOffset now)
    {
        if (email == Email) return;
        Email = email;
        EmailVerifiedAt = email is null ? null : now;
    }

    public void ClearUsername() => Username = null;

    /// <summary>
    /// Account deletion keeps the row (orders reference it for accounting) but erases personal data.
    /// </summary>
    public void Anonymise(DateTimeOffset now)
    {
        Phone = null;
        Email = null;
        Username = null;
        FullName = "Người dùng đã xoá";
        AvatarUrl = null;
        Gender = null;
        DateOfBirth = null;
        PasswordHash = string.Empty;
        Status = UserStatus.Deleted;
        DeletedAt = now;
    }
}
