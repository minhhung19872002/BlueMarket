namespace ShopHub.Application.SystemConfig;

/// <summary>One provider credential that can be typed in the admin screen (ATTT 4.4) instead of an environment variable.</summary>
public sealed record SecretDefinition(string Key, string Group, string Label, string Description, string EnvironmentVariable);

/// <summary>The credentials the "Khoá bí mật" screen manages. A value saved there wins over the environment variable.</summary>
public static class SecretKeys
{
    public const string EsmsApiKey = "SMS.ESMS_API_KEY";
    public const string EsmsSecretKey = "SMS.ESMS_SECRET_KEY";
    public const string SmtpUsername = "SMTP.USERNAME";
    public const string SmtpPassword = "SMTP.PASSWORD";
    public const string SmsCallbackToken = "SMS.CALLBACK_TOKEN";

    public static readonly IReadOnlyList<SecretDefinition> All =
    [
        new(EsmsApiKey, "SMS", "eSMS — API key", "Khoá API do eSMS cấp (dùng khi SH_SMS_PROVIDER=esms).", "SH_ESMS_API_KEY"),
        new(EsmsSecretKey, "SMS", "eSMS — Secret key", "Khoá bí mật do eSMS cấp.", "SH_ESMS_SECRET_KEY"),
        new(SmsCallbackToken, "SMS", "Mã xác thực báo cáo gửi tin",
            "Chuỗi bí mật nhà cung cấp SMS gửi kèm khi báo trạng thái tin (webhook /api/sms/callback/{nhà cung cấp}?token=…). Bỏ trống: tắt webhook.",
            "SH_SMS_CALLBACK_TOKEN"),
        new(SmtpUsername, "EMAIL", "SMTP — tên đăng nhập", "Tài khoản gửi thư của máy chủ SMTP (bỏ trống nếu máy chủ không yêu cầu đăng nhập).", "SH_SMTP_USER"),
        new(SmtpPassword, "EMAIL", "SMTP — mật khẩu", "Mật khẩu / mã ứng dụng của tài khoản gửi thư.", "SH_SMTP_PASSWORD"),
    ];

    public static SecretDefinition? Find(string key) => All.FirstOrDefault(d => d.Key == key);
}
