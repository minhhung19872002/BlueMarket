namespace ShopHub.Application.SystemConfig;

/// <summary>One provider credential that can be typed in the admin screen (ATTT 4.4) instead of an environment variable.</summary>
/// <param name="AllowedValues">When set, the only values the screen accepts (case-insensitive)</param>
public sealed record SecretDefinition(string Key, string Group, string Label, string Description, string EnvironmentVariable,
    IReadOnlyList<string>? AllowedValues = null);

/// <summary>The credentials the "Khoá bí mật" screen manages. A value saved there wins over the environment variable.</summary>
public static class SecretKeys
{
    public const string EsmsApiKey = "SMS.ESMS_API_KEY";
    public const string EsmsSecretKey = "SMS.ESMS_SECRET_KEY";
    public const string SpeedSmsAccessToken = "SMS.SPEEDSMS_ACCESS_TOKEN";
    public const string SmtpUsername = "SMTP.USERNAME";
    public const string SmtpPassword = "SMTP.PASSWORD";
    public const string SmsCallbackToken = "SMS.CALLBACK_TOKEN";
    public const string StoreReviewOtp = "AUTH.STORE_REVIEW_OTP";
    // HSMT 3.2.5 d / ATTT 1.4: the captcha before an OTP and after failed sign-ins (Phase 17 item 36)
    public const string CaptchaProvider = "CAPTCHA.PROVIDER";
    public const string CaptchaSiteKey = "CAPTCHA.SITE_KEY";
    public const string CaptchaSecret = "CAPTCHA.SECRET";

    public static readonly IReadOnlyList<SecretDefinition> All =
    [
        new(EsmsApiKey, "SMS", "eSMS — API key", "Khoá API do eSMS cấp (dùng khi SH_SMS_PROVIDER=esms).", "SH_ESMS_API_KEY"),
        new(EsmsSecretKey, "SMS", "eSMS — Secret key", "Khoá bí mật do eSMS cấp.", "SH_ESMS_SECRET_KEY"),
        new(SpeedSmsAccessToken, "SMS", "SpeedSMS — Access token", "Khoá truy cập do SpeedSMS cấp (dùng khi SH_SMS_PROVIDER=speedsms).",
            "SH_SPEEDSMS_ACCESS_TOKEN"),
        new(SmsCallbackToken, "SMS", "Mã xác thực báo cáo gửi tin",
            "Chuỗi bí mật nhà cung cấp SMS gửi kèm khi báo trạng thái tin (webhook /api/sms/callback/{nhà cung cấp}?token=…). Bỏ trống: tắt webhook.",
            "SH_SMS_CALLBACK_TOKEN"),
        new(StoreReviewOtp, "AUTH", "Mã OTP tài khoản duyệt app",
            "6 chữ số cố định cho các SĐT trong tham số AUTH.STORE_REVIEW_PHONES (bộ phận duyệt App Store / Google Play). Bỏ trống: tắt.",
            "SH_STORE_REVIEW_OTP"),
        new(CaptchaProvider, "CAPTCHA", "Captcha — nhà cung cấp",
            "turnstile (Cloudflare Turnstile) hoặc recaptcha (Google reCAPTCHA v2). Cần đủ cả ba khoá captcha thì mới bật: hỏi captcha trước khi gửi OTP (theo SECURITY.OTP_CAPTCHA_AFTER) và sau nhiều lần đăng nhập sai.",
            "SH_CAPTCHA_PROVIDER", ["turnstile", "recaptcha"]),
        new(CaptchaSiteKey, "CAPTCHA", "Captcha — site key", "Khoá công khai của trang (hiện ở trình duyệt / app), do nhà cung cấp captcha cấp.",
            "SH_CAPTCHA_SITE_KEY"),
        new(CaptchaSecret, "CAPTCHA", "Captcha — secret key", "Khoá bí mật máy chủ dùng để kiểm tra câu trả lời captcha.", "SH_CAPTCHA_SECRET"),
        new(SmtpUsername, "EMAIL", "SMTP — tên đăng nhập", "Tài khoản gửi thư của máy chủ SMTP (bỏ trống nếu máy chủ không yêu cầu đăng nhập).", "SH_SMTP_USER"),
        new(SmtpPassword, "EMAIL", "SMTP — mật khẩu", "Mật khẩu / mã ứng dụng của tài khoản gửi thư.", "SH_SMTP_PASSWORD"),
    ];

    public static SecretDefinition? Find(string key) => All.FirstOrDefault(d => d.Key == key);
}
