using Microsoft.Extensions.Configuration;

namespace ShopHub.Infrastructure.Configuration;

/// <summary>
/// Real payment gateways and carriers (spec IV, V, Phase 11). Each one is switched on only when its keys are set (payment
/// gateways: "Khoá bí mật" screen or .env; carriers: .env); without keys the simulated gateway / carrier keep the whole flow working. Endpoints default to the sandboxes.
/// </summary>
public sealed class ProviderSettings
{
    // Payment gateways: endpoints and contract codes only — the merchant keys are read at run time from the "Khoá bí mật"
    // screen or the SH_VNPAY_* / SH_MOMO_* / SH_ZALOPAY_* variables (ATTT 4.4, PaymentGatewayKeys); empty here
    public VnPayOptions VnPay { get; init; } = new("", "", VnPayPayUrl, VnPayApiUrl);
    public MoMoOptions MoMo { get; init; } = new("", "", "", MoMoEndpoint);
    public ZaloPayOptions ZaloPay { get; init; } = new("", "", "", ZaloPayEndpoint);
    public GhnOptions? Ghn { get; init; }
    public GhtkOptions? Ghtk { get; init; }
    // Push (G2): Firebase Cloud Messaging HTTP v1 — on when the service-account key is set
    public FcmOptions? Fcm { get; init; }
    // SMS (G3): eSMS brandname — on when SH_SMS_PROVIDER=esms and its keys are set
    public EsmsOptions? Esms { get; init; }
    // SMS, second provider (SPEC 7.2): SpeedSMS brandname — on when SH_SMS_PROVIDER=speedsms
    public SpeedSmsOptions? SpeedSms { get; init; }

    // Public base URL the providers call back (IPN / webhooks), e.g. https://shophub.example.vn; null = SITE.PUBLIC_URL
    public string? CallbackBaseUrl { get; init; }

    private const string VnPayPayUrl = "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";
    private const string VnPayApiUrl = "https://sandbox.vnpayment.vn/merchant_webapi/api/transaction";
    private const string MoMoEndpoint = "https://test-payment.momo.vn";
    private const string ZaloPayEndpoint = "https://sb-openapi.zalopay.vn";

    public static ProviderSettings FromConfiguration(IConfiguration c)
    {
        static string? Value(IConfiguration c, string key) => string.IsNullOrWhiteSpace(c[key]) ? null : c[key]!.Trim();

        return new ProviderSettings
        {
            VnPay = new VnPayOptions("", "", Value(c, "SH_VNPAY_PAY_URL") ?? VnPayPayUrl, Value(c, "SH_VNPAY_API_URL") ?? VnPayApiUrl),
            MoMo = new MoMoOptions("", "", "", Value(c, "SH_MOMO_ENDPOINT") ?? MoMoEndpoint),
            ZaloPay = new ZaloPayOptions("", "", "", Value(c, "SH_ZALOPAY_ENDPOINT") ?? ZaloPayEndpoint,
                Value(c, "SH_ZALOPAY_INSTALLMENT_METHOD"), Value(c, "SH_ZALOPAY_PAYLATER_METHOD")),
            Ghn = Value(c, "SH_GHN_TOKEN") is { } ghnToken && int.TryParse(Value(c, "SH_GHN_SHOP_ID"), out var shopId)
                ? new GhnOptions(ghnToken, shopId, Value(c, "SH_GHN_ENDPOINT") ?? "https://dev-online-gateway.ghn.vn/shiip/public-api",
                    Value(c, "SH_GHN_WEBHOOK_TOKEN") ?? throw new InvalidOperationException("Bật GHN cần SH_GHN_WEBHOOK_TOKEN (chuỗi bí mật trong URL webhook)."))
                : null,
            Ghtk = Value(c, "SH_GHTK_TOKEN") is { } ghtkToken
                ? new GhtkOptions(ghtkToken, Value(c, "SH_GHTK_CLIENT_SOURCE"), Value(c, "SH_GHTK_ENDPOINT") ?? "https://services-staging.ghtklab.com",
                    Value(c, "SH_GHTK_WEBHOOK_TOKEN") ?? throw new InvalidOperationException("Bật GHTK cần SH_GHTK_WEBHOOK_TOKEN (chuỗi bí mật trong URL webhook)."))
                : null,
            CallbackBaseUrl = Value(c, "SH_CALLBACK_BASE_URL")?.TrimEnd('/'),
            Fcm = Value(c, "SH_FCM_SERVICE_ACCOUNT") is { } account ? FcmOptions.Parse(account, Value(c, "SH_FCM_API_BASE")) : null,
            // The keys may instead be typed in the admin screen (ATTT 4.4, ISecretStore); the brandname is not a secret
            Esms = (Value(c, "SH_ESMS_API_KEY"), Value(c, "SH_ESMS_SECRET_KEY"), Value(c, "SH_ESMS_BRANDNAME")) switch
            {
                (null, null, null) => null,
                (_, _, null) => throw new InvalidOperationException("Bật eSMS cần SH_ESMS_BRANDNAME (tên thương hiệu đã đăng ký với eSMS)."),
                var (esmsKey, esmsSecret, brandname) => new EsmsOptions(esmsKey ?? "", esmsSecret ?? "", brandname,
                    Value(c, "SH_ESMS_ENDPOINT") ?? "https://rest.esms.vn/MainService.svc/json/SendMultipleMessage_V4_post_json/",
                    Value(c, "SH_ESMS_SMS_TYPE") ?? "2"),
            },
            SpeedSms = (Value(c, "SH_SPEEDSMS_ACCESS_TOKEN"), Value(c, "SH_SPEEDSMS_BRANDNAME")) switch
            {
                (null, null) => null,
                (_, null) => throw new InvalidOperationException("Bật SpeedSMS cần SH_SPEEDSMS_BRANDNAME (tên thương hiệu đã đăng ký với SpeedSMS)."),
                var (speedToken, speedBrand) => new SpeedSmsOptions(speedToken ?? "", speedBrand,
                    Value(c, "SH_SPEEDSMS_ENDPOINT") ?? "https://api.speedsms.vn/index.php/sms/send",
                    int.TryParse(Value(c, "SH_SPEEDSMS_SMS_TYPE"), out var speedType) ? speedType : 3),
            },
        };
    }
}

public sealed record VnPayOptions(string TmnCode, string HashSecret, string PayUrl, string ApiUrl);

public sealed record MoMoOptions(string PartnerCode, string AccessKey, string SecretKey, string Endpoint);

// InstallmentMethod / PayLaterMethod: the "preferred_payment_method" codes ZaloPay gives the merchant for trả góp / mua trước trả sau
// (only in the contract, not public) — set → those ways are offered at checkout
public sealed record ZaloPayOptions(string AppId, string Key1, string Key2, string Endpoint, string? InstallmentMethod = null, string? PayLaterMethod = null);

public sealed record GhnOptions(string Token, int ShopId, string Endpoint, string WebhookToken);

// ClientSource: the partner code GHTK gives (X-Client-Source header), optional on older accounts
public sealed record GhtkOptions(string Token, string? ClientSource, string Endpoint, string WebhookToken);

/// <summary>
/// The Firebase service-account key (the JSON Google gives, raw, base64 or a file path) and where FCM lives —
/// <see cref="ApiBase"/> / <see cref="TokenUri"/> point at a fake server in tests.
/// </summary>
public sealed record FcmOptions(string ProjectId, string ClientEmail, string PrivateKey, string TokenUri, string ApiBase)
{
    public static FcmOptions Parse(string value, string? apiBase)
    {
        var json = value.TrimStart().StartsWith('{') ? value
            : File.Exists(value) ? File.ReadAllText(value)
            : System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(value));
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;
        string Field(string name) => root.TryGetProperty(name, out var v) && v.GetString() is { Length: > 0 } s
            ? s : throw new InvalidOperationException($"SH_FCM_SERVICE_ACCOUNT thiếu trường \"{name}\".");
        return new FcmOptions(Field("project_id"), Field("client_email"), Field("private_key"),
            root.TryGetProperty("token_uri", out var t) && t.GetString() is { Length: > 0 } uri ? uri : "https://oauth2.googleapis.com/token",
            apiBase ?? "https://fcm.googleapis.com");
    }
}

// SmsType "2" = brandname customer-care messages (OTP, order notices); the brandname must be registered with eSMS
public sealed record EsmsOptions(string ApiKey, string SecretKey, string Brandname, string Endpoint, string SmsType);

// SmsType 3 = brandname (TODO-CONFIRM Q11); the brandname must be registered with SpeedSMS
public sealed record SpeedSmsOptions(string AccessToken, string Brandname, string Endpoint, int SmsType);
