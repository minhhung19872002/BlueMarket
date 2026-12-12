using MediatR;
using ShopHub.Application.Abstractions;
using ShopHub.Application.SystemConfig;

namespace ShopHub.Application.Features.AppConfig;

public record PasswordRulesDto(int MinLength, bool RequireUpper, bool RequireLower, bool RequireDigit, bool RequireSpecial);

public record CaptchaConfigDto(string Provider, string? SiteKey);

/// <summary>
/// SPEC_MOBILE 3: what the mobile app reads at start-up — update gate, idle timeout (ATTT 2.1), password rules for the
/// sign-up form, captcha, hotline and which features / home blocks are on. Public: the app calls it before sign-in.
/// </summary>
public record AppConfigDto(
    string MinVersion, string LatestVersion, string? AppStoreUrl, string? GooglePlayUrl,
    int IdleTimeoutMinutes, PasswordRulesDto PasswordRules, CaptchaConfigDto Captcha,
    string Hotline, string SupportEmail, string? ZaloOaId,
    IReadOnlyList<string> Features, IReadOnlyList<string> HomeBlocks);

public record AppConfigQuery : IRequest<AppConfigDto>;

public sealed class AppConfigHandler(ISystemParameters parameters, ICaptchaVerifier captcha) : IRequestHandler<AppConfigQuery, AppConfigDto>
{
    /// <summary>"a, b ,,c" → [a, b, c], lower-case, duplicates dropped, order kept.</summary>
    public static IReadOnlyList<string> SplitList(string value) =>
        value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(v => v.ToLowerInvariant()).Distinct().ToList();

    private async Task<CaptchaConfigDto> CaptchaAsync(CancellationToken ct)
    {
        var config = await captcha.GetConfigAsync(ct);
        return new CaptchaConfigDto(config.Provider, config.SiteKey);
    }

    private async Task<string?> HttpsAsync(string key, CancellationToken ct)
    {
        var url = (await parameters.GetStringAsync(key, ct)).Trim();
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? uri.ToString() : null;
    }

    private async Task<string> VersionAsync(string key, CancellationToken ct)
    {
        // A malformed value must never lock every user out: fall back to "0.0.0" (no gate)
        var value = (await parameters.GetStringAsync(key, ct)).Trim();
        return Version.TryParse(value, out _) ? value : "0.0.0";
    }

    public async Task<AppConfigDto> Handle(AppConfigQuery request, CancellationToken ct)
    {
        var rules = new PasswordRulesDto(
            Math.Max(8, (int)await parameters.GetIntAsync(ParameterKeys.SecurityPasswordMinLength, ct)),
            await parameters.GetBoolAsync(ParameterKeys.SecurityPasswordRequireUpper, ct),
            await parameters.GetBoolAsync(ParameterKeys.SecurityPasswordRequireLower, ct),
            await parameters.GetBoolAsync(ParameterKeys.SecurityPasswordRequireDigit, ct),
            await parameters.GetBoolAsync(ParameterKeys.SecurityPasswordRequireSpecial, ct));
        var zalo = (await parameters.GetStringAsync(ParameterKeys.SiteZaloOaId, ct)).Trim();
        return new AppConfigDto(
            await VersionAsync(ParameterKeys.AppMinVersion, ct),
            await VersionAsync(ParameterKeys.AppLatestVersion, ct),
            await HttpsAsync(ParameterKeys.SiteAppStoreUrl, ct),
            await HttpsAsync(ParameterKeys.SiteGooglePlayUrl, ct),
            (int)await parameters.GetIntAsync(ParameterKeys.SecurityIdleTimeoutMinutes, ct),
            rules,
            await CaptchaAsync(ct),
            await parameters.GetStringAsync(ParameterKeys.SiteHotline, ct),
            await parameters.GetStringAsync(ParameterKeys.SiteSupportEmail, ct),
            zalo.Length > 0 ? zalo : null,
            SplitList(await parameters.GetStringAsync(ParameterKeys.AppFeatures, ct)),
            SplitList(await parameters.GetStringAsync(ParameterKeys.AppHomeBlocks, ct)));
    }
}
