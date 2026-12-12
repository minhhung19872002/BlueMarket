namespace ShopHub.Application.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);

    // Spend the same time as a real verification (unknown account) so timing reveals nothing
    void SimulateVerify(string password);

    // The stored hash uses an older algorithm or weaker parameters and should be replaced at the next sign-in
    bool NeedsRehash(string hash);
}

/// <summary>
/// ATTT 1.4 shows "còn x lần thử" after a wrong password. A sign-in with an identifier that has no account gets the
/// same countdown and the same temporary lock from this shared counter, so the answers never tell the two apart.
/// </summary>
public interface IUnknownLoginCounter
{
    /// <returns>Tries left in the window, or the lock end once the limit is reached.</returns>
    Task<(int Remaining, DateTimeOffset? LockedUntil)> RegisterFailureAsync(string identifier, int maxFailures, TimeSpan window,
        TimeSpan lockout, CancellationToken ct);

    /// <summary>Failures counted in the current window (0 when none).</summary>
    Task<int> FailuresAsync(string identifier, CancellationToken ct);
}

/// <summary>Provider "none" | "turnstile" | "recaptcha" and the site key the page shows.</summary>
public sealed record CaptchaConfig(string Provider, string? SiteKey)
{
    public static readonly CaptchaConfig Off = new("none", null);
    public bool Enabled => Provider != "none";
}

/// <summary>
/// ATTT 1.4 / HSMT 3.2.5 d: a captcha (Cloudflare Turnstile or Google reCAPTCHA v2) before an OTP and before a sign-in
/// that follows several failures. Configured on the "Khoá bí mật" screen (CAPTCHA.*), else SH_CAPTCHA_* variables;
/// off ("none") until the provider, the site key and the secret are all set.
/// </summary>
public interface ICaptchaVerifier
{
    Task<CaptchaConfig> GetConfigAsync(CancellationToken ct = default);
    Task<bool> VerifyAsync(string? token, string? remoteIp, CancellationToken ct);
}

/// <summary>
/// UC01 two-step sign-in: after the password is right, a short-lived ticket (Redis) stands for "password checked"
/// until the authenticator code is given. A ticket allows a handful of wrong codes, then is dropped.
/// </summary>
public interface ITwoFactorChallengeStore
{
    Task<string> CreateAsync(Guid userId, TimeSpan ttl, CancellationToken ct);
    Task<Guid?> FindAsync(string ticket, CancellationToken ct);
    /// <returns>Wrong codes so far on this ticket.</returns>
    Task<int> RegisterFailureAsync(string ticket, CancellationToken ct);
    Task RemoveAsync(string ticket, CancellationToken ct);
}

/// <summary>
/// ATTT 4.4: provider credentials entered in the admin screen (encrypted in the database), falling back to the
/// environment variable of the same credential. Values are cached briefly in each instance.
/// </summary>
public interface ISecretStore
{
    Task<string?> GetAsync(string key, CancellationToken ct = default);
    void Invalidate(string? key = null);
}

/// <summary>Random secrets and their one-way hashes (OTP codes, refresh tokens, one-time tickets).</summary>
public interface ISecretGenerator
{
    string NewOtpCode();
    string NewOpaqueToken();
    string Hash(string secret);
}

public record AccessToken(string Token, DateTimeOffset ExpiresAt);

public record AccessTokenRequest(
    Guid UserId,
    string FullName,
    Guid SessionId,
    IReadOnlyCollection<string> Permissions,
    bool MustChangePassword,
    TimeSpan Lifetime);

public interface IAccessTokenIssuer
{
    AccessToken Issue(AccessTokenRequest request);
}

/// <summary>
/// Is the user (and the session behind the access token) still allowed in? Checked on every authenticated request so
/// a lock or remote logout cuts open sessions immediately, without waiting for the 15-minute token to expire.
/// </summary>
public interface ISessionValidator
{
    Task<bool> IsValidAsync(Guid userId, Guid sessionId, CancellationToken ct = default);
    void InvalidateUser(Guid userId);
    void InvalidateSession(Guid sessionId);
}

/// <summary>
/// ATTT 2.1 on the server: every authenticated request is the session's activity. False (and the session closed) when
/// it had sent no request for SECURITY.IDLE_TIMEOUT_MINUTES — whatever the page or app did, or failed to do, meanwhile.
/// </summary>
public interface ISessionActivity
{
    Task<bool> TouchAsync(Guid userId, Guid sessionId, CancellationToken ct = default);
}

/// <summary>
/// Told whenever a user's or a session's access may have ended (lock, logout, password change…) on this instance, so
/// long-lived connections — the realtime hub — re-check and close instead of waiting for their token to expire (L128).
/// </summary>
public interface ISessionEndListener
{
    void SessionsChanged(Guid? userId, Guid? sessionId);
}

// Wakes the outbox dispatcher right after commit for latency-sensitive messages (OTP SMS/email)
public interface IOutboxSignal
{
    void Kick();
}

/// <summary>Blocks account deletion while something still depends on it (open orders, wallet balance…).</summary>
public interface IAccountDeletionGuard
{
    Task<string?> GetBlockingReasonAsync(Guid userId, CancellationToken ct);
}
