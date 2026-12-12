using System.Collections.Concurrent;
using ShopHub.Application.Abstractions;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Identity;

/// <summary>
/// HSMT 3.2.5 d: an OTP request refused as abuse goes to the security log (iam.audit_logs, action OTP_ABUSE) with the
/// number / address masked, and the SMS monitor screens are told. A burst against one number for one reason is one
/// line per window, so a bot cannot flood the log.
/// </summary>
public sealed class OtpAbuseLog(SecurityAudit audit, ICurrentUser currentUser, ISmsMonitorFeed feed, IClock clock)
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
    private static readonly ConcurrentDictionary<string, DateTimeOffset> LastLogged = new();

    // OTP_COOLDOWN (wait before resending) is ordinary impatience, not abuse
    public static readonly IReadOnlySet<string> AbuseCodes = new HashSet<string>
    {
        "OTP_HOURLY_LIMIT", "OTP_DAILY_LIMIT", "OTP_IP_LIMIT", "OTP_SYSTEM_LIMIT", "OTP_IP_BLOCKED", "OTP_REGION_BLOCKED",
    };

    public static string Mask(string target) =>
        Identifiers.IsPhone(target) ? Identifiers.MaskPhone(target)
        : target.IndexOf('@') is > 0 and var at ? $"{target[0]}***{target[at..]}" : "***";

    public async Task RecordAsync(string code, string target, OtpPurpose purpose, CancellationToken ct)
    {
        if (!AbuseCodes.Contains(code)) return;
        var now = clock.UtcNow;
        var key = $"{target}|{code}|{currentUser.IpAddress}";
        if (LastLogged.TryGetValue(key, out var last) && now - last < Window) return;
        LastLogged[key] = now;
        if (LastLogged.Count > 10_000)
            foreach (var old in LastLogged.Where(e => now - e.Value >= Window).Select(e => e.Key).ToList()) LastLogged.TryRemove(old, out _);

        await audit.RecordAsync(SecurityAuditActions.OtpAbuse, null,
            new { reason = code, target = Mask(target), purpose = purpose.ToString() }, CancellationToken.None);
        feed.Changed(abuse: true);
    }
}
