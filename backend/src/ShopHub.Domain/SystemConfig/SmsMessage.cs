using System.Text.RegularExpressions;
using ShopHub.Domain.Common;

namespace ShopHub.Domain.SystemConfig;

public enum SmsStatus
{
    Queued = 0,
    Sent = 1,
    Delivered = 2,
    Failed = 3,
}

/// <summary>Why an SMS went out — the SMS monitor groups by it (SPEC 7.2: đăng nhập, đăng ký, voucher…).</summary>
public static class SmsPurposes
{
    public const string OtpPrefix = "OTP.";
    public const string GiftIssued = "GIFT.ISSUED";
    public const string AccountCredentials = "ACCOUNT.CREDENTIALS";
    public const string Notification = "NOTIFY";
    public const string Campaign = "CRM.CAMPAIGN";
    public const string Other = "OTHER";

    public static string Otp(string otpPurpose) => OtpPrefix + otpPurpose;
}

/// <summary>
/// SPEC 7.2: one SMS sent through the provider — phone, purpose, text with the OTP masked, provider request id (for the delivery report),
/// status and latency. The id doubles as the client id sent to the provider; the OTP itself is never stored.
/// </summary>
public class SmsMessage : Entity
{
    public const int MaxError = 500;

    private SmsMessage() { }

    public SmsMessage(Guid id, string provider, string phone, string purpose, string text, DateTimeOffset queuedAt)
    {
        Id = id;
        Provider = provider;
        Phone = phone;
        Purpose = purpose;
        Content = MaskSecrets(text);
        QueuedAt = queuedAt;
        Status = SmsStatus.Queued;
    }

    public string Provider { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public string Purpose { get; private set; } = SmsPurposes.Other;
    public string Content { get; private set; } = string.Empty;
    public string? RequestId { get; private set; }
    public SmsStatus Status { get; private set; }
    public string? Error { get; private set; }
    public int Attempts { get; private set; }
    public DateTimeOffset QueuedAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public DateTimeOffset? DeliveredAt { get; private set; }
    /// <summary>Queued → accepted by the provider.</summary>
    public int? SendLatencyMs { get; private set; }
    /// <summary>Queued → delivery report from the carrier.</summary>
    public int? DeliveryLatencyMs { get; private set; }

    /// <summary>The provider accepted the message; a provider without delivery reports (the simulated one) counts it delivered.</summary>
    public void MarkSent(string? requestId, bool delivered, DateTimeOffset now)
    {
        Attempts++;
        RequestId = requestId ?? RequestId;
        SentAt = now;
        SendLatencyMs = Millis(now);
        Error = null;
        Status = SmsStatus.Sent;
        if (delivered) MarkDelivered(now);
    }

    public void MarkAttemptFailed(string error)
    {
        Attempts++;
        Error = Trim(error);
        // A later retry that goes through moves it back to Sent
        if (Status is SmsStatus.Queued or SmsStatus.Failed) Status = SmsStatus.Failed;
    }

    /// <summary>Delivery report from the carrier (callback). A late "failed" never overrides a delivered message.</summary>
    public void ApplyReport(bool delivered, string? error, DateTimeOffset now)
    {
        if (Status == SmsStatus.Delivered) return;
        if (delivered) MarkDelivered(now);
        else
        {
            Status = SmsStatus.Failed;
            Error = Trim(error ?? "Nhà mạng báo gửi không thành công.");
        }
    }

    private void MarkDelivered(DateTimeOffset now)
    {
        Status = SmsStatus.Delivered;
        DeliveredAt = now;
        DeliveryLatencyMs = Millis(now);
    }

    private int Millis(DateTimeOffset now) => (int)Math.Clamp((now - QueuedAt).TotalMilliseconds, 0, int.MaxValue);

    private static string Trim(string value) => value.Length <= MaxError ? value : value[..MaxError];

    private static readonly Regex Code = new(@"(?<!\d)\d{6}(?!\d)", RegexOptions.Compiled);

    /// <summary>Hide one-time codes (6 digits standing alone — dates, amounts and phone numbers stay readable). A sender with other secrets (a temporary password) logs its own masked text.</summary>
    public static string MaskSecrets(string text)
    {
        var masked = Code.Replace(text, m => new string('*', m.Length));
        return masked.Length <= 1000 ? masked : masked[..1000];
    }
}
