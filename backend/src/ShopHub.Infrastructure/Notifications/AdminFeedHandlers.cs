using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.SystemConfig;
using ShopHub.Infrastructure.Outbox;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Notifications;

/// <summary>HSMT 3.2.6 (Phase 17 item 40): a placed order tells the open admin consoles (after the order committed).</summary>
public sealed class AdminOrderFeedHandler(IAdminFeed feed) : IOutboxHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Type => OutboxTypes.OrderEvent;

    public Task HandleAsync(string payload, CancellationToken ct)
    {
        var e = JsonSerializer.Deserialize<OrderEventPayload>(payload, Json);
        if (e?.Event == OrderEvents.Placed) feed.OrderPlaced();
        return Task.CompletedTask;
    }
}

/// <summary>HSMT 3.2.6 (Phase 17 item 40): a shop registration (new or sent again) tells the admin consoles that may review it.</summary>
public sealed class AdminShopFeedHandler(ShopHubDbContext db, IAdminFeed feed) : IOutboxHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Type => OutboxTypes.ShopEvent;

    public async Task HandleAsync(string payload, CancellationToken ct)
    {
        var e = JsonSerializer.Deserialize<ShopEventPayload>(payload, Json);
        if (e?.Event != "SUBMITTED") return;
        var name = await db.Shops.IgnoreQueryFilters().AsNoTracking().Where(s => s.Id == e.ShopId).Select(s => s.Name).FirstOrDefaultAsync(ct);
        if (name is not null) await feed.ShopSubmittedAsync(e.ShopId, name, ct);
    }
}

/// <summary>Where no realtime hub runs (tools, tests without the API host).</summary>
public sealed class NullAdminFeed : IAdminFeed
{
    public void OrderPlaced() { }

    public Task ShopSubmittedAsync(Guid shopId, string name, CancellationToken ct) => Task.CompletedTask;
}
