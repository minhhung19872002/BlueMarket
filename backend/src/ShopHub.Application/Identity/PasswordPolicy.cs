using FluentValidation;
using FluentValidation.Results;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Identity;

/// <summary>Password expiry seen by the user (ATTT 1.3c-d): null when passwords never expire for them.</summary>
public record PasswordExpiryDto(DateTimeOffset ExpiresAt, int DaysLeft, bool ShouldWarn);

/// <summary>
/// ATTT cấp độ 2, mục 1.3: password rules, history and expiry, all read from the SECURITY parameters (screen
/// "Chính sách bảo mật"). The static <c>StrongPassword()</c> validator stays as the floor (8+ chars, letter + digit);
/// this adds the configurable rules on top. Every password change goes through <see cref="ChangeAsync"/>.
/// </summary>
public sealed class PasswordPolicy(IApplicationDbContext db, ISystemParameters parameters, IPasswordHasher hasher, IClock clock)
{
    /// <summary>Configurable composition rules; throws a field validation error in Vietnamese.</summary>
    public async Task EnsureRulesAsync(string password, string field, CancellationToken ct)
    {
        var errors = new List<string>();
        var minLength = Math.Max(8, (int)await parameters.GetIntAsync(ParameterKeys.SecurityPasswordMinLength, ct));
        if (password.Length < minLength) errors.Add($"ít nhất {minLength} ký tự");
        if (await parameters.GetBoolAsync(ParameterKeys.SecurityPasswordRequireUpper, ct) && !password.Any(char.IsUpper))
            errors.Add("một chữ in hoa");
        if (await parameters.GetBoolAsync(ParameterKeys.SecurityPasswordRequireLower, ct) && !password.Any(char.IsLower))
            errors.Add("một chữ thường");
        if (await parameters.GetBoolAsync(ParameterKeys.SecurityPasswordRequireDigit, ct) && !password.Any(char.IsDigit))
            errors.Add("một chữ số");
        if (await parameters.GetBoolAsync(ParameterKeys.SecurityPasswordRequireSpecial, ct) && password.All(char.IsLetterOrDigit))
            errors.Add("một ký tự đặc biệt");

        if (errors.Count > 0)
            throw new ValidationException([new ValidationFailure(field, $"Mật khẩu phải có {string.Join(", ", errors)}.")]);
    }

    /// <summary>
    /// Sets a new password chosen by the user: composition rules, not one of the last N, old hash kept in history.
    /// The caller saves the changes.
    /// </summary>
    public async Task ChangeAsync(User user, string newPassword, string field, CancellationToken ct)
    {
        await EnsureRulesAsync(newPassword, field, ct);

        var historyCount = (int)await parameters.GetIntAsync(ParameterKeys.SecurityPasswordHistoryCount, ct);
        if (historyCount > 0)
        {
            // The current password counts as the most recent one
            var recent = await db.PasswordHistories.AsNoTracking()
                .Where(h => h.UserId == user.Id)
                .OrderByDescending(h => h.CreatedAt)
                .Select(h => h.PasswordHash)
                .Take(historyCount - 1)
                .ToListAsync(ct);
            recent.Insert(0, user.PasswordHash);
            if (recent.Any(h => hasher.Verify(newPassword, h)))
                throw new ValidationException([new ValidationFailure(field,
                    $"Mật khẩu mới không được trùng {historyCount} mật khẩu gần nhất.")]);
        }

        SetPassword(user, hasher.Hash(newPassword));
    }

    /// <summary>A password the user did not choose (temporary password from an admin): history kept, no rule check.</summary>
    public void SetGenerated(User user, string password) => SetPassword(user, hasher.Hash(password));

    private void SetPassword(User user, string newHash)
    {
        var now = clock.UtcNow;
        if (!string.IsNullOrEmpty(user.PasswordHash))
            db.PasswordHistories.Add(new PasswordHistory(user.Id, user.PasswordHash, now));
        user.ChangePassword(newHash, now);
    }

    /// <summary>Days a password lives for this user: staff (any admin role) and other accounts have separate settings.</summary>
    public async Task<int> MaxAgeDaysAsync(Guid userId, CancellationToken ct)
    {
        var isStaff = await db.UserRoles.AnyAsync(r => r.UserId == userId, ct);
        return (int)await parameters.GetIntAsync(isStaff
            ? ParameterKeys.SecurityPasswordMaxAgeDaysStaff
            : ParameterKeys.SecurityPasswordMaxAgeDaysMember, ct);
    }

    public async Task<PasswordExpiryDto?> GetExpiryAsync(User user, CancellationToken ct)
    {
        var maxAge = await MaxAgeDaysAsync(user.Id, ct);
        if (maxAge <= 0) return null;
        var expiresAt = (user.PasswordChangedAt ?? user.CreatedAt).AddDays(maxAge);
        var daysLeft = (int)Math.Floor((expiresAt - clock.UtcNow).TotalDays);
        var warnDays = (int)await parameters.GetIntAsync(ParameterKeys.SecurityPasswordExpiryWarnDays, ct);
        return new PasswordExpiryDto(expiresAt, Math.Max(daysLeft, 0), daysLeft < warnDays);
    }
}
