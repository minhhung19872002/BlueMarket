using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Sales;
using ShopHub.Infrastructure.Configuration;

namespace ShopHub.Infrastructure.Commerce.Providers;

/// <summary>
/// ATTT 4.4 (Phase 17 item 38): a payment gateway's merchant keys are read when a payment needs them — from the
/// "Khoá bí mật" screen (encrypted), else the SH_* variable — so a key typed by the administrator works within a minute,
/// without a redeploy. Endpoints and contract codes stay in <see cref="ProviderSettings"/>.
/// </summary>
public sealed class PaymentGatewayKeys(ISecretStore secrets, ProviderSettings settings)
{
    public async Task<VnPayOptions?> VnPayAsync(CancellationToken ct) =>
        await secrets.GetAsync(SecretKeys.VnPayTmnCode, ct) is { Length: > 0 } tmn
        && await secrets.GetAsync(SecretKeys.VnPayHashSecret, ct) is { Length: > 0 } secret
            ? settings.VnPay with { TmnCode = tmn, HashSecret = secret }
            : null;

    public async Task<MoMoOptions?> MoMoAsync(CancellationToken ct) =>
        await secrets.GetAsync(SecretKeys.MoMoPartnerCode, ct) is { Length: > 0 } partner
        && await secrets.GetAsync(SecretKeys.MoMoAccessKey, ct) is { Length: > 0 } access
        && await secrets.GetAsync(SecretKeys.MoMoSecretKey, ct) is { Length: > 0 } secret
            ? settings.MoMo with { PartnerCode = partner, AccessKey = access, SecretKey = secret }
            : null;

    public async Task<ZaloPayOptions?> ZaloPayAsync(CancellationToken ct) =>
        await secrets.GetAsync(SecretKeys.ZaloPayAppId, ct) is { Length: > 0 } appId
        && await secrets.GetAsync(SecretKeys.ZaloPayKey1, ct) is { Length: > 0 } key1
        && await secrets.GetAsync(SecretKeys.ZaloPayKey2, ct) is { Length: > 0 } key2
            ? settings.ZaloPay with { AppId = appId, Key1 = key1, Key2 = key2 }
            : null;
}

/// <summary>
/// Wraps a gateway built from its options: each call reads the keys, then builds the gateway with them. Without keys the
/// gateway reports itself unconfigured (not offered at checkout) and refuses every notification.
/// </summary>
public abstract class KeyedGateway<TOptions>(IServiceProvider services, TOptions endpoints) : IPaymentGateway where TOptions : class
{
    private IPaymentGateway? _shape;

    protected abstract Task<TOptions?> KeysAsync(CancellationToken ct);

    private IPaymentGateway Build(TOptions options) => (IPaymentGateway)ActivatorUtilities.CreateInstance(services, GatewayType, options);

    protected abstract Type GatewayType { get; }

    // Name, options and replies do not depend on the keys: a gateway built on the endpoints alone answers them
    private IPaymentGateway Shape => _shape ??= Build(endpoints);

    private async Task<IPaymentGateway> LiveAsync(CancellationToken ct) => Build(await KeysAsync(ct)
        ?? throw new GatewayUnavailableException($"Cổng {Shape.DisplayName} chưa được cấu hình khoá (Chính sách bảo mật → Khoá bí mật)."));

    public PaymentMethod Method => Shape.Method;
    public string Provider => Shape.Provider;
    public string DisplayName => Shape.DisplayName;
    public IReadOnlyList<PaymentOption> Options => Shape.Options;

    public async Task<bool> IsConfiguredAsync(CancellationToken ct) => await KeysAsync(ct) is not null;

    public async Task<GatewayPaymentStart> CreatePaymentAsync(GatewayPaymentRequest request, CancellationToken ct) =>
        await (await LiveAsync(ct)).CreatePaymentAsync(request, ct);

    // Signatures need the keys: only the asynchronous check is meaningful
    public GatewayCallback? VerifyCallback(InboundWebhook webhook) => null;

    public async Task<GatewayCallback?> VerifyCallbackAsync(InboundWebhook webhook, CancellationToken ct) =>
        await KeysAsync(ct) is { } options ? Build(options).VerifyCallback(webhook) : null;

    public async Task<GatewayQueryResult> QueryAsync(Payment payment, CancellationToken ct) => await (await LiveAsync(ct)).QueryAsync(payment, ct);

    public async Task<bool> RefundAsync(Payment payment, long amount, string reason, CancellationToken ct) =>
        await (await LiveAsync(ct)).RefundAsync(payment, amount, reason, ct);

    public string Acknowledge(bool accepted) => Shape.Acknowledge(accepted);
    public string Acknowledge(bool accepted, string result) => Shape.Acknowledge(accepted, result);
    public int AcknowledgeStatus(bool accepted) => Shape.AcknowledgeStatus(accepted);
}

public sealed class KeyedVnPayGateway(IServiceProvider services, ProviderSettings settings, PaymentGatewayKeys keys)
    : KeyedGateway<VnPayOptions>(services, settings.VnPay)
{
    protected override Type GatewayType => typeof(VnPayGateway);
    protected override Task<VnPayOptions?> KeysAsync(CancellationToken ct) => keys.VnPayAsync(ct);
}

public sealed class KeyedMoMoGateway(IServiceProvider services, ProviderSettings settings, PaymentGatewayKeys keys)
    : KeyedGateway<MoMoOptions>(services, settings.MoMo)
{
    protected override Type GatewayType => typeof(MoMoGateway);
    protected override Task<MoMoOptions?> KeysAsync(CancellationToken ct) => keys.MoMoAsync(ct);
}

public sealed class KeyedZaloPayGateway(IServiceProvider services, ProviderSettings settings, PaymentGatewayKeys keys)
    : KeyedGateway<ZaloPayOptions>(services, settings.ZaloPay)
{
    protected override Type GatewayType => typeof(ZaloPayGateway);
    protected override Task<ZaloPayOptions?> KeysAsync(CancellationToken ct) => keys.ZaloPayAsync(ct);
}
