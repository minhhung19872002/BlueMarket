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
    // ATTT 4.4: business keys on the screen (Phase 17 item 38) — Google sign-in, the payment gateways' merchant keys.
    // Infrastructure (database, Redis, MinIO, JWT signing, data-protection) stays in environment variables, see docs/ATTT_CAP_DO_2.md
    public const string GoogleClientId = "GOOGLE.CLIENT_ID";
    public const string VnPayTmnCode = "VNPAY.TMN_CODE";
    public const string VnPayHashSecret = "VNPAY.HASH_SECRET";
    public const string MoMoPartnerCode = "MOMO.PARTNER_CODE";
    public const string MoMoAccessKey = "MOMO.ACCESS_KEY";
    public const string MoMoSecretKey = "MOMO.SECRET_KEY";
    public const string ZaloPayAppId = "ZALOPAY.APP_ID";
    public const string ZaloPayKey1 = "ZALOPAY.KEY1";
    public const string ZaloPayKey2 = "ZALOPAY.KEY2";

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
        new(GoogleClientId, "GOOGLE", "Đăng nhập Google — Client ID",
            "OAuth client ID (…apps.googleusercontent.com) do Google Cloud Console cấp. Có giá trị: hiện nút \"Đăng nhập bằng Google\" và chỉ nhận ID token cấp cho client này. Bỏ trống: tắt.",
            "SH_GOOGLE_CLIENT_ID"),
        new(VnPayTmnCode, "PAYMENT", "VNPay — mã website (TmnCode)", "Mã website VNPay cấp cho cửa hàng. Cần cả mã và chuỗi bí mật thì cổng VNPay mới bật.",
            "SH_VNPAY_TMN_CODE"),
        new(VnPayHashSecret, "PAYMENT", "VNPay — chuỗi bí mật (HashSecret)", "Khoá ký HMAC-SHA512 các giao dịch và thông báo IPN của VNPay.",
            "SH_VNPAY_HASH_SECRET"),
        new(MoMoPartnerCode, "PAYMENT", "MoMo — Partner code", "Mã đối tác MoMo cấp. Cần đủ ba khoá MoMo thì cổng mới bật.", "SH_MOMO_PARTNER_CODE"),
        new(MoMoAccessKey, "PAYMENT", "MoMo — Access key", "Access key của tài khoản doanh nghiệp MoMo.", "SH_MOMO_ACCESS_KEY"),
        new(MoMoSecretKey, "PAYMENT", "MoMo — Secret key", "Khoá ký HMAC-SHA256 yêu cầu và thông báo IPN của MoMo.", "SH_MOMO_SECRET_KEY"),
        new(ZaloPayAppId, "PAYMENT", "ZaloPay — App ID", "Mã ứng dụng ZaloPay cấp. Cần đủ App ID, Key1, Key2 thì cổng mới bật.", "SH_ZALOPAY_APP_ID"),
        new(ZaloPayKey1, "PAYMENT", "ZaloPay — Key1", "Khoá ký yêu cầu tạo / tra cứu / hoàn tiền gửi ZaloPay.", "SH_ZALOPAY_KEY1"),
        new(ZaloPayKey2, "PAYMENT", "ZaloPay — Key2", "Khoá kiểm tra chữ ký thông báo (callback) của ZaloPay.", "SH_ZALOPAY_KEY2"),
        new(SmtpUsername, "EMAIL", "SMTP — tên đăng nhập", "Tài khoản gửi thư của máy chủ SMTP (bỏ trống nếu máy chủ không yêu cầu đăng nhập).", "SH_SMTP_USER"),
        new(SmtpPassword, "EMAIL", "SMTP — mật khẩu", "Mật khẩu / mã ứng dụng của tài khoản gửi thư.", "SH_SMTP_PASSWORD"),
    ];

    public static SecretDefinition? Find(string key) => All.FirstOrDefault(d => d.Key == key);
}
