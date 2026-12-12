using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using ShopHub.Application.Abstractions;
using ShopHub.Application.SystemConfig;

namespace ShopHub.Infrastructure.Identity;

/// <summary>
/// Server-side check of a captcha answer. Cloudflare Turnstile and Google reCAPTCHA v2 share the same "siteverify"
/// form (secret, response, remoteip → { success }). The provider and keys come from the "Khoá bí mật" screen (CAPTCHA.*)
/// or the SH_CAPTCHA_* variables (ISecretStore); off until all three are set.
/// </summary>
public sealed class CaptchaVerifier(IHttpClientFactory factory, ISecretStore secrets, ILogger<CaptchaVerifier> logger) : ICaptchaVerifier
{
    public const string HttpClientName = "captcha";

    private static readonly Dictionary<string, string> Endpoints = new()
    {
        ["turnstile"] = "https://challenges.cloudflare.com/turnstile/v0/siteverify",
        ["recaptcha"] = "https://www.google.com/recaptcha/api/siteverify",
    };

    public async Task<CaptchaConfig> GetConfigAsync(CancellationToken ct = default) => (await ReadAsync(ct)).Config;

    private async Task<(CaptchaConfig Config, string? Secret)> ReadAsync(CancellationToken ct)
    {
        var provider = (await secrets.GetAsync(SecretKeys.CaptchaProvider, ct))?.Trim().ToLowerInvariant();
        var siteKey = await secrets.GetAsync(SecretKeys.CaptchaSiteKey, ct);
        var secret = await secrets.GetAsync(SecretKeys.CaptchaSecret, ct);
        return provider is not null && Endpoints.ContainsKey(provider) && !string.IsNullOrWhiteSpace(siteKey) && !string.IsNullOrWhiteSpace(secret)
            ? (new CaptchaConfig(provider, siteKey), secret)
            : (CaptchaConfig.Off, null);
    }

    public async Task<bool> VerifyAsync(string? token, string? remoteIp, CancellationToken ct)
    {
        var (config, secret) = await ReadAsync(ct);
        if (!config.Enabled) return true;
        if (string.IsNullOrWhiteSpace(token) || token.Length > 4096) return false;

        var form = new Dictionary<string, string> { ["secret"] = secret!, ["response"] = token };
        if (!string.IsNullOrEmpty(remoteIp)) form["remoteip"] = remoteIp;
        try
        {
            using var response = await factory.CreateClient(HttpClientName)
                .PostAsync(Endpoints[config.Provider], new FormUrlEncodedContent(form), ct);
            var body = await response.Content.ReadFromJsonAsync<SiteVerifyResponse>(ct);
            return response.IsSuccessStatusCode && body?.Success == true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            // The provider is unreachable: refuse (fail closed) — the account stays protected, the user can retry
            logger.LogWarning(ex, "Captcha verification with {Provider} failed", config.Provider);
            return false;
        }
    }

    private sealed record SiteVerifyResponse([property: JsonPropertyName("success")] bool Success);
}
