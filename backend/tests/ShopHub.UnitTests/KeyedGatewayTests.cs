using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Sales;
using ShopHub.Infrastructure.Commerce.Providers;
using ShopHub.Infrastructure.Configuration;
using ShopHub.Infrastructure.Services;

namespace ShopHub.UnitTests;

/// <summary>ATTT 4.4 (Phase 17 item 38): a payment gateway works from the keys of the "Khoá bí mật" screen, read at each use.</summary>
public class KeyedGatewayTests
{
    private sealed class Secrets : ISecretStore
    {
        public Dictionary<string, string> Values { get; } = [];
        public Task<string?> GetAsync(string key, CancellationToken ct = default) => Task.FromResult(Values.GetValueOrDefault(key));
        public void Invalidate(string? key = null) { }
    }

    private sealed class Parameters : ISystemParameters
    {
        public Task<string> GetStringAsync(string key, CancellationToken ct = default) => Task.FromResult("https://chotet.test");
        public Task<long> GetIntAsync(string key, CancellationToken ct = default) => Task.FromResult(0L);
        public Task<bool> GetBoolAsync(string key, CancellationToken ct = default) => Task.FromResult(false);
        public void Invalidate(string? key = null) { }
    }

    private static (IPaymentGateway Gateway, Secrets Secrets) VnPay()
    {
        var secrets = new Secrets();
        var services = new ServiceCollection().AddLogging().AddHttpClient()
            .AddSingleton<ISecretStore>(secrets)
            .AddSingleton<ISystemParameters, Parameters>()
            .AddSingleton<IClock, SystemClock>()
            .AddSingleton(new ProviderSettings())
            .AddScoped<PaymentGatewayKeys>()
            .AddScoped<KeyedVnPayGateway>()
            .BuildServiceProvider();
        return (services.CreateScope().ServiceProvider.GetRequiredService<KeyedVnPayGateway>(), secrets);
    }

    private static InboundWebhook Ipn(string secret)
    {
        var fields = new Dictionary<string, string>
        {
            ["vnp_Amount"] = "10000000", ["vnp_ResponseCode"] = "00", ["vnp_TmnCode"] = "TMN01", ["vnp_TransactionNo"] = "1",
            ["vnp_TransactionStatus"] = "00", ["vnp_TxnRef"] = Guid.NewGuid().ToString("N"),
        };
        var hash = ShopHub.Infrastructure.Commerce.Providers.ProviderText.HmacSha512Hex(secret,
            ShopHub.Infrastructure.Commerce.Providers.ProviderText.VnPayCanonical(fields));
        return new InboundWebhook(new Dictionary<string, string>(), fields.Append(new("vnp_SecureHash", hash)).ToDictionary(f => f.Key, f => f.Value), "");
    }

    [Fact]
    public async Task Without_keys_the_gateway_is_unconfigured_refuses_notifications_and_takes_no_payment()
    {
        var (gateway, _) = VnPay();

        gateway.Method.Should().Be(PaymentMethod.VnPay, "tên, phương thức, câu trả lời không cần khoá");
        (await gateway.IsConfiguredAsync(default)).Should().BeFalse();
        (await gateway.VerifyCallbackAsync(Ipn("bat-ky"), default)).Should().BeNull();
        await FluentActions.Awaiting(() => gateway.CreatePaymentAsync(
                new GatewayPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), 100_000, "Don hang", DateTimeOffset.UtcNow.AddMinutes(15), "/thanh-toan"), default))
            .Should().ThrowAsync<GatewayUnavailableException>().WithMessage("*Khoá bí mật*");
    }

    [Fact]
    public async Task Keys_typed_later_take_effect_on_the_next_call()
    {
        var (gateway, secrets) = VnPay();
        secrets.Values[SecretKeys.VnPayTmnCode] = "TMN01";
        secrets.Values[SecretKeys.VnPayHashSecret] = "SECRET-1";

        (await gateway.IsConfiguredAsync(default)).Should().BeTrue();
        (await gateway.VerifyCallbackAsync(Ipn("SECRET-1"), default)).Should().NotBeNull();

        secrets.Values[SecretKeys.VnPayHashSecret] = "SECRET-2";
        (await gateway.VerifyCallbackAsync(Ipn("SECRET-1"), default)).Should().BeNull("khoá cũ không còn hiệu lực");
        (await gateway.VerifyCallbackAsync(Ipn("SECRET-2"), default)).Should().NotBeNull();

        var start = await gateway.CreatePaymentAsync(
            new GatewayPaymentRequest(Guid.NewGuid(), Guid.NewGuid(), 100_000, "Don hang", DateTimeOffset.UtcNow.AddMinutes(15), "/thanh-toan"), default);
        start.RedirectUrl.Should().Contain("vnp_TmnCode=TMN01");
    }
}
