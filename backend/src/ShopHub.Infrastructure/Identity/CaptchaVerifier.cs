using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using ShopHub.Application.Abstractions;
using ShopHub.Infrastructure.Configuration;

namespace ShopHub.Infrastructure.Identity;

/// <summary>
/// Server-side check of a captcha answer. Cloudflare Turnstile and Google reCAPTCHA v2 share the same "siteverify"
/// form (secret, response, remoteip → { success }). Off unless SH_CAPTCHA_PROVIDER, the site key and the secret are set.
/// </summary>
public sealed class CaptchaVerifier(IHttpClientFactory factory, ShopHubSettings settings, ILogger<CaptchaVerifier> logger) : ICaptchaVerifier
{
    public const string HttpClientName = "captcha";

    private static readonly Dictionary<string, string> Endpoints = new()
    {
        ["turnstile"] = "https://challenges.cloudflare.com/turnstile/v0/siteverify",
        ["recaptcha"] = "https://www.google.com/recaptcha/api/siteverify",
    };

    public string Provider => Enabled ? settings.CaptchaProvider : "none";
    public string? SiteKey => Enabled ? settings.CaptchaSiteKey : null;

    public bool Enabled => Endpoints.ContainsKey(settings.CaptchaProvider)
                           && settings.CaptchaSiteKey is not null && settings.CaptchaSecret is not null;

    public async Task<bool> VerifyAsync(string? token, string? remoteIp, CancellationToken ct)
    {
        if (!Enabled) return true;
        if (string.IsNullOrWhiteSpace(token) || token.Length > 4096) return false;

        var form = new Dictionary<string, string> { ["secret"] = settings.CaptchaSecret!, ["response"] = token };
        if (!string.IsNullOrEmpty(remoteIp)) form["remoteip"] = remoteIp;
        try
        {
            using var response = await factory.CreateClient(HttpClientName)
                .PostAsync(Endpoints[settings.CaptchaProvider], new FormUrlEncodedContent(form), ct);
            var body = await response.Content.ReadFromJsonAsync<SiteVerifyResponse>(ct);
            return response.IsSuccessStatusCode && body?.Success == true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            // The provider is unreachable: refuse (fail closed) — the account stays protected, the user can retry
            logger.LogWarning(ex, "Captcha verification with {Provider} failed", settings.CaptchaProvider);
            return false;
        }
    }

    private sealed record SiteVerifyResponse([property: JsonPropertyName("success")] bool Success);
}
