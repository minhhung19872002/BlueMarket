namespace ShopHub.Application.Abstractions;

/// <summary>Event names pushed to browsers over SignalR (spec 1: chat, notifications, order status).</summary>
public static class RealtimeEvents
{
    public const string ChatMessage = "chat.message";
    public const string ChatRead = "chat.read";
    public const string ChatTyping = "chat.typing";
    public const string Notification = "notification";
    // To the SMS monitor screens: the figures changed ({ abuse: true } when an OTP was refused as abuse)
    public const string SmsChanged = "sms.changed";
    // To the admin screens of whoever may see them (HSMT 3.2.6, Phase 17 item 40): new orders ({ count }, coalesced) and a shop
    // registration waiting for review ({ shopId, name })
    public const string AdminOrdersPlaced = "admin.orders.placed";
    public const string AdminShopSubmitted = "admin.shop.submitted";
}

/// <summary>Live events for the admin console: new orders (coalesced) and shops waiting for review. Best effort.</summary>
public interface IAdminFeed
{
    void OrderPlaced();

    Task ShopSubmittedAsync(Guid shopId, string name, CancellationToken ct);
}

/// <summary>Tells open SMS monitor screens that the figures changed; coalesced, so a burst of messages is one push.</summary>
public interface ISmsMonitorFeed
{
    void Changed(bool abuse = false);
}

/// <summary>Pushes an event to every open connection of the given users (all their tabs and devices).</summary>
public interface IRealtime
{
    Task ToUsersAsync(IReadOnlyCollection<Guid> userIds, string eventName, object payload, CancellationToken ct);
}
