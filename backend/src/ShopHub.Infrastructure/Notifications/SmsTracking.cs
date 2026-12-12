using System.Security.Cryptography;
using System.Text;
using ShopHub.Application.Abstractions;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.SystemConfig;
using ShopHub.Infrastructure.Outbox;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Notifications;

/// <summary>
/// What the SMS being sent is for, set by whoever sends it (the SMS outbox handler from the payload) and read by
/// <see cref="TrackedSmsSender"/>; a provider writes back the id it gave the message (request_id) for the delivery report.
/// </summary>
public sealed class SmsSendContext
{
    public string? Purpose { get; set; }
    public string? LogText { get; set; }
    /// <summary>Our id of the message (client_id) — a provider that accepts one passes it on.</summary>
    public Guid? ClientId { get; set; }
    public string? RequestId { get; set; }

    public void Reset()
    {
        Purpose = null;
        LogText = null;
        ClientId = null;
        RequestId = null;
    }
}

/// <summary>
/// SPEC 7.2: logs every SMS in sys.sms_messages (phone, purpose, text with the OTP masked, status, latency) around the real provider.
/// Inside an outbox message the row's id comes from the message and the phone, so a retry updates the same row.
/// </summary>
public sealed class TrackedSmsSender(
    ISmsSender inner,
    string provider,
    bool deliveredOnSend,
    ShopHubDbContext db,
    OutboxContext outbox,
    SmsSendContext context,
    ISmsMonitorFeed feed,
    IClock clock) : ISmsSender
{
    public async Task SendAsync(string to, string text, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var id = outbox.MessageId is { } messageId ? StableId(messageId, to) : Guid.NewGuid();
        var message = await db.SmsMessages.FindAsync([id], ct);
        if (message is null)
        {
            message = new SmsMessage(id, provider, to, context.Purpose ?? SmsPurposes.Notification, context.LogText ?? text, outbox.OccurredAt ?? now);
            db.SmsMessages.Add(message);
        }
        context.ClientId = id;
        context.RequestId = null;
        try
        {
            await inner.SendAsync(to, text, ct);
            message.MarkSent(context.RequestId, deliveredOnSend, clock.UtcNow);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            message.MarkAttemptFailed(ex.Message);
            await db.SaveChangesAsync(CancellationToken.None);
            feed.Changed();
            throw;
        }
        finally
        {
            context.Reset();
        }
        await db.SaveChangesAsync(ct);
        feed.Changed();
    }

    /// <summary>A uuid fixed by (outbox message, phone): handlers of one message sending to two phones get two rows.</summary>
    public static Guid StableId(Guid messageId, string phone)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{messageId:N}|{phone}"));
        return new Guid(hash.AsSpan(0, 16));
    }
}

/// <summary>Where no realtime hub runs (tools, tests without the API host).</summary>
public sealed class NullSmsMonitorFeed : ISmsMonitorFeed
{
    public void Changed(bool abuse = false) { }
}
