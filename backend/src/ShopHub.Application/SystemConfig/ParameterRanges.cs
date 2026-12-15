using System.Globalization;

namespace ShopHub.Application.SystemConfig;

/// <summary>
/// L296: the values an integer parameter may take. The admin screen only checked "is it a whole number", so
/// AUTH.MAX_FAILED_LOGIN = 0, ACCOUNT.MAX_ADDRESSES = -1 or SECURITY.PASSWORD_MIN_LENGTH = 99999999999 were saved and
/// broke sign-in, the address book or every password change. Every integer is 0…int.MaxValue (readers cast to int);
/// the keys below are narrower.
/// </summary>
public static class ParameterRanges
{
    private static readonly Dictionary<string, (long Min, long Max)> Ranges = new()
    {
        [ParameterKeys.SecurityPasswordMinLength] = (8, 128),
        [ParameterKeys.SecurityAuditRetentionMonths] = (12, 1200),   // ATTT 3.1: at least 12 months
        [ParameterKeys.AuthAccessTokenMinutes] = (1, 1440),
        [ParameterKeys.AuthRefreshTokenDays] = (1, 365),
        [ParameterKeys.AuthMaxFailedLogin] = (1, 100),
        [ParameterKeys.AuthLockoutMinutes] = (1, 10080),
        [ParameterKeys.AuthOtpTtlSeconds] = (30, 3600),
        [ParameterKeys.AuthOtpMaxAttempts] = (1, 20),
        [ParameterKeys.AuthOtpMaxPerHour] = (1, int.MaxValue),
        [ParameterKeys.AuthOtpMaxPerDay] = (1, int.MaxValue),
        [ParameterKeys.AuthOtpMaxPerIpHour] = (1, int.MaxValue),
        [ParameterKeys.AuthOtpMaxSystemPerMinute] = (1, int.MaxValue),
        [ParameterKeys.SecurityFailedLoginWindowMinutes] = (1, 10080),
        [ParameterKeys.SecurityIdleTimeoutMinutes] = (1, 1440),
        [ParameterKeys.AccountMaxAddresses] = (1, 100),
        [ParameterKeys.CartMaxLines] = (1, 1000),
        [ParameterKeys.MediaMaxImageMb] = (1, 15),
        [ParameterKeys.MediaMaxVideoMb] = (1, 500),
        [ParameterKeys.MediaMaxVideoSeconds] = (1, 600),
        [ParameterKeys.PaymentTimeoutMinutes] = (1, 1440),
        [ParameterKeys.JobOutboxBatchSize] = (1, 10000),
        [ParameterKeys.JobOutboxMaxAttempts] = (1, 100),
        [ParameterKeys.BackupKeepCount] = (1, 365),
        [ParameterKeys.SmsRequestTimeoutSeconds] = (1, 120),
        [ParameterKeys.FlashSlotLengthHours] = (1, 24),
        [ParameterKeys.SmsAlertFailedPercent] = (0, 100),
        [ParameterKeys.SmsAlertPackagePercent] = (0, 100),
        [ParameterKeys.LogisticsSimFailPercent] = (0, 100),
        [ParameterKeys.CoinMaxPercentBp] = (0, 10000),
        [ParameterKeys.FlashAutoMinDiscountBp] = (0, 10000),
    };

    /// <summary>Null when the value is allowed; otherwise the Vietnamese reason. Only integer parameters are checked.</summary>
    public static string? Validate(string key, string value)
    {
        if (!long.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return null;
        var (min, max) = Ranges.TryGetValue(key, out var r) ? r : (0, int.MaxValue);
        return n < min || n > max
            ? $"Giá trị phải từ {min.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))} đến {max.ToString("N0", CultureInfo.GetCultureInfo("vi-VN"))}."
            : null;
    }
}
