using System.Collections.Concurrent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Chat;
using ShopHub.Application.Security;

namespace ShopHub.Api.Hubs;

/// <summary>
/// One SignalR hub for everything live (spec 1): chat messages, read receipts, typing, notifications. Each connection
/// joins the group of its user, so every tab and device of the user gets the event; the Redis backplane carries the
/// events between API instances. Clients only send "Typing" — writing goes through the REST API (validation, rate
/// limit, storage).
/// </summary>
[Authorize]
public sealed class RealtimeHub(ChatTyping typing, HubConnections connections) : Hub
{
    public static string UserGroup(Guid userId) => $"user:{userId:N}";
    // Connections whose token may read the SMS monitor (HSMT 3.2.5 d)
    public const string SmsMonitorGroup = "sms-monitor";
    // Admin consoles told about new orders / shops waiting for review (HSMT 3.2.6, Phase 17 item 40)
    public const string AdminOrdersGroup = "admin-orders";
    public const string AdminShopsGroup = "admin-shops";

    public override async Task OnConnectedAsync()
    {
        if (Guid.TryParse(Context.User?.FindFirst("sub")?.Value, out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
            if (Guid.TryParse(Context.User?.FindFirst("sid")?.Value, out var sessionId)) connections.Add(Context, userId, sessionId);
            var granted = Context.User!.FindAll(Permissions.ClaimType).Select(c => c.Value).ToHashSet();
            bool Has(string permission) => granted.Contains(permission) || granted.Contains(Permissions.All);
            if (Has(Permissions.SmsStats) || Has(Permissions.SmsMonitor)) await Groups.AddToGroupAsync(Context.ConnectionId, SmsMonitorGroup);
            if (Has(Permissions.OrderView)) await Groups.AddToGroupAsync(Context.ConnectionId, AdminOrdersGroup);
            if (Has(Permissions.ShopReview)) await Groups.AddToGroupAsync(Context.ConnectionId, AdminShopsGroup);
        }
        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        connections.Remove(Context.ConnectionId);
        return base.OnDisconnectedAsync(exception);
    }

    /// <summary>"Đang gõ…": relayed to the other side of the conversation if the caller takes part in it.</summary>
    public async Task Typing(Guid conversationId)
    {
        if (Guid.TryParse(Context.User?.FindFirst("sub")?.Value, out var userId))
            await typing.RelayAsync(userId, conversationId, Context.ConnectionAborted);
    }
}

/// <summary>
/// The hub connections open on this instance with the session behind each. The token is only checked at the handshake,
/// so when a session or a user is invalidated (lock, logout, password change — on any instance, through the
/// "iam.sessions.changed" outbox message) the affected connections are re-checked and the ones no longer allowed are
/// closed at once (L128).
/// </summary>
public sealed class HubConnections(IServiceProvider services, ILogger<HubConnections> logger) : ISessionEndListener
{
    private readonly ConcurrentDictionary<string, (Guid UserId, Guid SessionId, HubCallerContext Context)> _open = new();

    public void Add(HubCallerContext context, Guid userId, Guid sessionId) => _open[context.ConnectionId] = (userId, sessionId, context);

    public void Remove(string connectionId) => _open.TryRemove(connectionId, out _);

    public void SessionsChanged(Guid? userId, Guid? sessionId)
    {
        var affected = _open.Values.Where(c => c.UserId == userId || c.SessionId == sessionId).ToList();
        if (affected.Count == 0) return;
        _ = Task.Run(async () =>
        {
            // Resolved here: the validator itself depends on this listener
            var validator = services.GetRequiredService<ISessionValidator>();
            foreach (var c in affected)
            {
                try
                {
                    if (!await validator.IsValidAsync(c.UserId, c.SessionId)) c.Context.Abort();
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Could not re-check realtime connection {ConnectionId}", c.Context.ConnectionId);
                }
            }
        });
    }
}

public sealed class SignalRRealtime(IHubContext<RealtimeHub> hub, ILogger<SignalRRealtime> logger) : IRealtime
{
    public async Task ToUsersAsync(IReadOnlyCollection<Guid> userIds, string eventName, object payload, CancellationToken ct)
    {
        if (userIds.Count == 0) return;
        try
        {
            await hub.Clients.Groups(userIds.Select(RealtimeHub.UserGroup).ToList()).SendAsync(eventName, payload, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            // Live delivery is best effort: the data is stored and the clients re-read it
            logger.LogWarning(ex, "Realtime {Event} could not be sent", eventName);
        }
    }
}

/// <summary>
/// HSMT 3.2.5 d: "sms.changed" to the SMS monitor screens. Changes are coalesced over a short window (one push for a
/// burst of 200 OTP a second); the screen re-reads its figures. Best effort — the screen also re-reads on its own.
/// </summary>
public sealed class SmsMonitorFeed(IHubContext<RealtimeHub> hub, ILogger<SmsMonitorFeed> logger) : ISmsMonitorFeed
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(2);
    private int _pending;
    private int _abuse;

    public void Changed(bool abuse = false)
    {
        if (abuse) Interlocked.Exchange(ref _abuse, 1);
        if (Interlocked.Exchange(ref _pending, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(Window);
            Interlocked.Exchange(ref _pending, 0);
            var wasAbuse = Interlocked.Exchange(ref _abuse, 0) == 1;
            try
            {
                await hub.Clients.Group(RealtimeHub.SmsMonitorGroup).SendAsync(RealtimeEvents.SmsChanged, new { abuse = wasAbuse });
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Realtime {Event} could not be sent", RealtimeEvents.SmsChanged);
            }
        });
    }
}

/// <summary>
/// HSMT 3.2.6 (Phase 17 item 40): new orders and shop registrations to the admin consoles allowed to see them. Orders are
/// coalesced over a short window (peak 5 orders a second is one push with the count); the console re-reads its lists.
/// </summary>
public sealed class AdminFeed(IHubContext<RealtimeHub> hub, ILogger<AdminFeed> logger) : IAdminFeed
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(2);
    private int _orders;

    public void OrderPlaced()
    {
        if (Interlocked.Increment(ref _orders) != 1) return;
        _ = Task.Run(async () =>
        {
            await Task.Delay(Window);
            var count = Interlocked.Exchange(ref _orders, 0);
            await SendAsync(RealtimeHub.AdminOrdersGroup, RealtimeEvents.AdminOrdersPlaced, new { count }, CancellationToken.None);
        });
    }

    public Task ShopSubmittedAsync(Guid shopId, string name, CancellationToken ct) =>
        SendAsync(RealtimeHub.AdminShopsGroup, RealtimeEvents.AdminShopSubmitted, new { shopId, name }, ct);

    private async Task SendAsync(string group, string eventName, object payload, CancellationToken ct)
    {
        try
        {
            await hub.Clients.Group(group).SendAsync(eventName, payload, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Realtime {Event} could not be sent", eventName);
        }
    }
}
