namespace ShopHub.Application.Abstractions;

public record ExternalIdentity(string Subject, string Email, bool EmailVerified, string? Name);

/// <summary>
/// Đăng nhập Google (spec I.1, tuỳ chọn): checks a Google ID token — RS256 signature against Google's published keys, issuer,
/// audience = the configured client id, expiry. Off (<see cref="ClientIdAsync"/> null) until the client id is set on the
/// "Khoá bí mật" screen (GOOGLE.CLIENT_ID) or in SH_GOOGLE_CLIENT_ID — read at run time (ATTT 4.4).
/// Throws AuthenticationFailedException for any token that does not pass.
/// </summary>
public interface IGoogleTokenVerifier
{
    Task<string?> ClientIdAsync(CancellationToken ct = default);

    Task<ExternalIdentity> VerifyAsync(string idToken, CancellationToken ct);
}
