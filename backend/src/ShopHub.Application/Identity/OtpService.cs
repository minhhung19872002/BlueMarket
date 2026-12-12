using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.SystemConfig;
using Microsoft.Extensions.Logging;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Identity;

public record OtpIssued(int ExpiresInSeconds, int ResendAfterSeconds);

/// <summary>
/// OTP lifecycle: 6 digits, stored hashed, TTL / resend cooldown / hourly cap / wrong-attempt cap from parameters.
/// Delivery goes through the outbox (SMS for phones, email otherwise) and the dispatcher is kicked right away.
/// </summary>
public sealed class OtpService(
    IApplicationDbContext db,
    ISecretGenerator secrets,
    ISystemParameters parameters,
    IOutbox outbox,
    IOutboxSignal outboxSignal,
    ICurrentUser currentUser,
    Features.Admin.MessageTemplates templates,
    IClock clock,
    Microsoft.Extensions.Logging.ILogger<OtpService>? logger = null,
    ISecretStore? secretStore = null,
    OtpAbuseLog? abuseLog = null)
{
    public async Task<OtpIssued> IssueAsync(string target, OtpPurpose purpose, bool deliver, CancellationToken ct)
    {
        // One target at a time: two requests at the same moment cannot both pass the cooldown and send two codes (L079)
        OtpIssued issued;
        try
        {
            issued = db.InTransaction
                ? await LockThenIssueAsync(target, purpose, deliver, ct)
                : await db.InLockedTransactionAsync($"otp:{target}", () => IssueLockedAsync(target, purpose, deliver, ct), ct);
        }
        catch (ConflictException e)
        {
            Common.AppMetrics.OtpRefused(e.Code ?? "LIMIT");
            if (abuseLog is not null && e.Code is not null) await abuseLog.RecordAsync(e.Code, target, purpose, ct);
            throw;
        }
        Common.AppMetrics.OtpIssuedFor(purpose.ToString());
        // After the commit, so the dispatcher finds the message
        if (deliver) outboxSignal.Kick();
        return issued;
    }

    private async Task<OtpIssued> LockThenIssueAsync(string target, OtpPurpose purpose, bool deliver, CancellationToken ct)
    {
        await db.LockAsync($"otp:{target}", ct);
        return await IssueLockedAsync(target, purpose, deliver, ct);
    }

    private async Task<OtpIssued> IssueLockedAsync(string target, OtpPurpose purpose, bool deliver, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var ttl = (int)await parameters.GetIntAsync(ParameterKeys.AuthOtpTtlSeconds, ct);
        var resend = (int)await parameters.GetIntAsync(ParameterKeys.AuthOtpResendSeconds, ct);
        var perHour = (int)await parameters.GetIntAsync(ParameterKeys.AuthOtpMaxPerHour, ct);

        var recent = await db.OtpCodes
            .Where(o => o.Target == target && o.CreatedAt > now.AddHours(-1))
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Select(o => o.CreatedAt)
            .ToListAsync(ct);

        if (recent.Count > 0 && recent[0] > now.AddSeconds(-resend))
        {
            var wait = (int)Math.Ceiling((recent[0].AddSeconds(resend) - now).TotalSeconds);
            throw new ConflictException($"Vui lòng đợi {wait} giây trước khi gửi lại mã.", "OTP_COOLDOWN");
        }
        if (recent.Count >= perHour)
            throw new ConflictException("Bạn đã yêu cầu quá nhiều mã trong một giờ. Vui lòng thử lại sau.", "OTP_HOURLY_LIMIT");
        await CheckWiderLimitsAsync(target, now, ct);

        var code = secrets.NewOtpCode();
        if (await StoreReviewCodeAsync(target, ct) is { } fixedCode)
        {
            // App Store / Google Play reviewers cannot receive our SMS: their numbers get the configured code, never an SMS
            logger?.LogWarning("Fixed store-review OTP issued for {Target} ({Purpose})", Identifiers.MaskPhone(target), purpose);
            code = fixedCode;
            deliver = false;
        }
        db.OtpCodes.Add(new OtpCode(target, purpose, secrets.Hash(code), currentUser.IpAddress, now, now.AddSeconds(ttl)));

        // When the target must not receive a code (e.g. reset for an unknown number) the row is still written so the
        // cooldown/limits behave identically — the response never reveals whether an account exists.
        if (deliver) await EnqueueDeliveryAsync(target, purpose, code, ttl, ct);

        await db.SaveChangesAsync(ct);
        return new OtpIssued(ttl, resend);
    }

    /// <summary>The fixed review code when <paramref name="target"/> is one of AUTH.STORE_REVIEW_PHONES and the secret is 6 digits.</summary>
    private async Task<string?> StoreReviewCodeAsync(string target, CancellationToken ct)
    {
        if (secretStore is null || !Identifiers.IsPhone(target)) return null;
        var phones = await parameters.GetStringAsync(ParameterKeys.AuthStoreReviewPhones, ct);
        if (string.IsNullOrWhiteSpace(phones)) return null;
        var listed = phones.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(p => Identifiers.NormalisePhone(p) == target);
        if (!listed) return null;
        var code = (await secretStore.GetAsync(SecretKeys.StoreReviewOtp, ct))?.Trim();
        return code is { Length: 6 } && code.All(char.IsDigit) ? code : null;
    }

    /// <summary>
    /// SPEC 7.2 limits beyond the hourly cap of one target: per target per day, per IP per hour and for the whole system per minute.
    /// Hitting the IP or system limit is logged as a warning (Loki alert) — someone may be pumping SMS.
    /// </summary>
    private async Task CheckWiderLimitsAsync(string target, DateTimeOffset now, CancellationToken ct)
    {
        var perDay = (int)await parameters.GetIntAsync(ParameterKeys.AuthOtpMaxPerDay, ct);
        // "Trong ngày" is the Vietnam calendar day (from 00:00 UTC+7), not the last 24 hours: "thử lại vào ngày mai" holds (L252)
        var today = VietnamTime.StartOf(VietnamTime.Today(now));
        if (perDay > 0 && await db.OtpCodes.CountAsync(o => o.Target == target && o.CreatedAt >= today, ct) >= perDay)
            throw new ConflictException("Bạn đã yêu cầu quá nhiều mã trong ngày. Vui lòng thử lại vào ngày mai.", "OTP_DAILY_LIMIT");

        var ip = currentUser.IpAddress;
        await CheckOriginAsync(ip, ct);
        var perIp = (int)await parameters.GetIntAsync(ParameterKeys.AuthOtpMaxPerIpHour, ct);
        if (ip is not null && perIp > 0 && await db.OtpCodes.CountAsync(o => o.Ip == ip && o.CreatedAt > now.AddHours(-1), ct) >= perIp)
        {
            logger?.LogWarning("OTP limit per IP reached for {Ip}", ip);
            throw new ConflictException("Thiết bị / mạng của bạn đã yêu cầu quá nhiều mã. Vui lòng thử lại sau.", "OTP_IP_LIMIT");
        }

        var perMinute = (int)await parameters.GetIntAsync(ParameterKeys.AuthOtpMaxSystemPerMinute, ct);
        if (perMinute > 0 && await db.OtpCodes.CountAsync(o => o.CreatedAt > now.AddMinutes(-1), ct) >= perMinute)
        {
            logger?.LogWarning("OTP system limit of {PerMinute} per minute reached", perMinute);
            throw new ConflictException("Hệ thống đang quá tải gửi mã xác thực. Vui lòng thử lại sau ít phút.", "OTP_SYSTEM_LIMIT");
        }
    }

    /// <summary>
    /// SPEC 7.2 "chặn toàn bộ các request từ IP / region không hợp lệ": a blocked network or a country outside the allowed list
    /// gets no code. Both lists are system parameters (empty = off); each refusal is logged and counted for the alerts.
    /// </summary>
    private async Task CheckOriginAsync(string? ip, CancellationToken ct)
    {
        var blocked = await parameters.GetStringAsync(ParameterKeys.SecurityOtpBlockedIps, ct);
        if (ip is not null && !string.IsNullOrWhiteSpace(blocked) && System.Net.IPAddress.TryParse(ip, out var address)
            && OtpOrigin.IsBlocked(address, blocked))
        {
            logger?.LogWarning("OTP refused for blocked IP {Ip}", ip);
            throw new ConflictException("Không thể gửi mã xác thực từ mạng này.", "OTP_IP_BLOCKED");
        }
        var countries = await parameters.GetStringAsync(ParameterKeys.SecurityOtpAllowedCountries, ct);
        if (!OtpOrigin.CountryAllowed(currentUser.Country, countries))
        {
            logger?.LogWarning("OTP refused for country {Country} from {Ip}", currentUser.Country, ip);
            throw new ConflictException("Dịch vụ gửi mã xác thực chỉ phục vụ trong khu vực được phép.", "OTP_REGION_BLOCKED");
        }
    }

    /// <summary>Checks a code; on success marks it verified and returns the newest matching OTP row.</summary>
    public async Task<OtpCode> VerifyAsync(string target, OtpPurpose purpose, string code, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var maxAttempts = (int)await parameters.GetIntAsync(ParameterKeys.AuthOtpMaxAttempts, ct);

        var otp = await db.OtpCodes
            .Where(o => o.Target == target && o.Purpose == purpose && o.ConsumedAt == null && o.VerifiedAt == null)
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .FirstOrDefaultAsync(ct)
            ?? throw new ConflictException("Mã xác thực không đúng hoặc đã hết hạn.", "OTP_INVALID");

        if (otp.ExpiresAt <= now) throw new ConflictException("Mã xác thực đã hết hạn. Vui lòng gửi lại mã.", "OTP_EXPIRED");

        if (!string.Equals(otp.CodeHash, secrets.Hash(code.Trim()), StringComparison.Ordinal))
        {
            // Atomic, conditional increment: parallel guesses cannot exceed the cap
            var counted = await db.OtpCodes
                .Where(o => o.Id == otp.Id && o.Attempts < maxAttempts)
                .ExecuteUpdateAsync(s => s.SetProperty(o => o.Attempts, o => o.Attempts + 1), ct);
            throw counted == 0 || otp.Attempts + 1 >= maxAttempts
                ? new ConflictException("Bạn đã nhập sai quá số lần cho phép. Vui lòng gửi lại mã.", "OTP_LOCKED")
                : new ConflictException("Mã xác thực không đúng.", "OTP_INVALID");
        }

        if (otp.Attempts >= maxAttempts)
            throw new ConflictException("Bạn đã nhập sai quá số lần cho phép. Vui lòng gửi lại mã.", "OTP_LOCKED");

        return otp;
    }

    /// <summary>Verify, then hand out a one-time ticket for the next step (register / reset password).</summary>
    public async Task<string> VerifyForTicketAsync(string target, OtpPurpose purpose, string code, CancellationToken ct)
    {
        var otp = await VerifyAsync(target, purpose, code, ct);
        var ticket = secrets.NewOpaqueToken();

        // Conditional update: two parallel correct submissions yield one ticket
        var marked = await db.OtpCodes
            .Where(o => o.Id == otp.Id && o.VerifiedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.VerifiedAt, clock.UtcNow)
                .SetProperty(o => o.VerificationTokenHash, secrets.Hash(ticket)), ct);
        if (marked == 0) throw new ConflictException("Mã xác thực đã được sử dụng.", "OTP_USED");
        return ticket;
    }

    /// <summary>True while a ticket could still be redeemed — read-only, for a step that shows data before the final one.</summary>
    public async Task<bool> IsTicketValidAsync(string target, OtpPurpose purpose, string ticket, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var ttl = (int)await parameters.GetIntAsync(ParameterKeys.AuthOtpTtlSeconds, ct);
        var hash = secrets.Hash(ticket);
        return await db.OtpCodes.AnyAsync(o => o.Target == target && o.Purpose == purpose && o.VerificationTokenHash == hash
                                               && o.ConsumedAt == null && o.VerifiedAt > now.AddSeconds(-ttl), ct);
    }

    /// <summary>Redeem a ticket exactly once (it must be recent: within the OTP TTL of verification).</summary>
    public async Task RedeemTicketAsync(string target, OtpPurpose purpose, string ticket, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var ttl = (int)await parameters.GetIntAsync(ParameterKeys.AuthOtpTtlSeconds, ct);
        var hash = secrets.Hash(ticket);

        var redeemed = await db.OtpCodes
            .Where(o => o.Target == target && o.Purpose == purpose && o.VerificationTokenHash == hash
                        && o.ConsumedAt == null && o.VerifiedAt > now.AddSeconds(-ttl))
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ConsumedAt, now), ct);
        if (redeemed == 0)
            throw new ConflictException("Phiên xác thực đã hết hạn. Vui lòng xác thực lại.", "TICKET_INVALID");
    }

    public async Task ConsumeAsync(OtpCode otp, CancellationToken ct)
    {
        var consumed = await db.OtpCodes
            .Where(o => o.Id == otp.Id && o.ConsumedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.ConsumedAt, clock.UtcNow), ct);
        if (consumed == 0) throw new ConflictException("Mã xác thực đã được sử dụng.", "OTP_USED");
    }

    private async Task EnqueueDeliveryAsync(string target, OtpPurpose purpose, string code, int ttlSeconds, CancellationToken ct)
    {
        var minutes = Math.Max(1, ttlSeconds / 60);
        var action = purpose switch
        {
            OtpPurpose.Register => "đăng ký tài khoản",
            OtpPurpose.Login => "đăng nhập",
            OtpPurpose.ResetPassword => "đặt lại mật khẩu",
            OtpPurpose.ChangePhone => "đổi số điện thoại",
            OtpPurpose.ChangeEmail => "đổi email",
            OtpPurpose.Finance => "xác thực tài khoản ngân hàng / mật khẩu ví",
            OtpPurpose.Activate => "kích hoạt tài khoản",
            OtpPurpose.DeleteAccount => "xoá tài khoản",
            _ => "xác thực",
        };
        var sms = Identifiers.IsPhone(target);
        // Editable texts (spec VI.8); SMS go without tones
        var (subject, body) = await templates.RenderAsync(Features.Admin.TemplateCatalog.Otp, sms ? Domain.SystemConfig.TemplateChannel.Sms : Domain.SystemConfig.TemplateChannel.Email,
            new Dictionary<string, string>
            {
                ["platform"] = sms ? Slug.Fold(await parameters.GetStringAsync(SystemConfig.ParameterKeys.SitePlatformName, ct))
                    : System.Net.WebUtility.HtmlEncode(await parameters.GetStringAsync(SystemConfig.ParameterKeys.SitePlatformName, ct)),
                ["code"] = code, ["minutes"] = minutes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["action"] = sms ? Slug.Fold(action) : System.Net.WebUtility.HtmlEncode(action),
            }, ct);
        if (sms) outbox.Enqueue(OutboxTypes.NotifySms, new SmsPayload(target, body, Domain.SystemConfig.SmsPurposes.Otp(purpose.ToString())));
        else outbox.Enqueue(OutboxTypes.NotifyEmail, new EmailPayload(target, subject ?? code, body));
    }
}

/// <summary>Where an OTP request may come from (SPEC 7.2): blocked networks and allowed countries, both as comma lists.</summary>
public static class OtpOrigin
{
    public static bool IsBlocked(System.Net.IPAddress address, string blockedList)
    {
        foreach (var item in blockedList.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try
            {
                if (Domain.Iam.CidrRange.Parse(item).Contains(address)) return true;
            }
            catch (Domain.Common.BusinessRuleException)
            {
                // A mistyped entry must not open or close the door for everybody: skip it
            }
        }
        return false;
    }

    /// <summary>No list = everybody; an unknown country (no edge header) is let through — the IP limits still apply.</summary>
    public static bool CountryAllowed(string? country, string allowedList)
    {
        var allowed = allowedList.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return allowed.Length == 0 || country is null || allowed.Contains(country, StringComparer.OrdinalIgnoreCase);
    }
}
