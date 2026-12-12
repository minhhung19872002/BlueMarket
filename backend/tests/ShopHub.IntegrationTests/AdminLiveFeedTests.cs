using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Infrastructure.Persistence;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>
/// HSMT 3.2.6 (Phase 17 item 40): the admin console is told live over SignalR about new orders (coalesced, with the count)
/// and shops waiting for review — only connections whose permissions see them.
/// </summary>
[Collection(ApiCollection.Name)]
public class AdminLiveFeedTests(ApiFactory factory)
{
    private const string Product = "Đèn Bàn Báo Đơn Mới";

    private async Task<HubConnection> ConnectAsync(TestUser user, ConcurrentQueue<(string Event, JsonElement Data)> events)
    {
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/realtime"), o =>
            {
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                o.AccessTokenProvider = () => Task.FromResult<string?>(user.AccessToken);
            })
            .Build();
        foreach (var name in new[] { RealtimeEvents.AdminOrdersPlaced, RealtimeEvents.AdminShopSubmitted })
            hub.On<JsonElement>(name, e => events.Enqueue((name, e)));
        await hub.StartAsync();
        return hub;
    }

    private static async Task<bool> EventuallyAsync(Func<bool> condition, int seconds = 15)
    {
        for (var i = 0; i < seconds * 10 && !condition(); i++) await Task.Delay(100);
        return condition();
    }

    private async Task PlaceCodOrderAsync(TestStore store)
    {
        var buyer = await factory.CreateUserAsync();
        var addressId = await factory.AddAddressAsync(buyer.Id, "01");
        (await buyer.Client.PostAsJsonAsync("/api/cart/items", new { skuId = store.Skus[Product], quantity = 1 })).EnsureSuccessStatusCode();
        var request = new
        {
            addressId,
            shops = new[] { new { shopId = store.ShopId, voucherCode = (string?)null, carrierCode = (string?)null, note = (string?)null } },
            platformVoucherCode = (string?)null, freeshipVoucherCode = (string?)null, useCoins = false, paymentMethod = "Cod",
            paymentOption = "Default",
        };
        var quote = (await (await buyer.Client.PostAsJsonAsync("/api/checkout/quote", request)).ReadEnvelopeAsync()).Data;
        var msg = new HttpRequestMessage(HttpMethod.Post, "/api/checkout")
        {
            Content = JsonContent.Create(new { checkout = request, expectedGrandTotal = quote.GetProperty("grandTotal").GetInt64() }),
        };
        msg.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        var res = await buyer.Client.SendAsync(msg);
        res.StatusCode.Should().Be(HttpStatusCode.OK, await res.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task New_orders_and_shops_waiting_for_review_reach_the_admin_consoles_allowed_to_see_them()
    {
        var orders = await factory.CreateUserAsync(Permissions.OrderView);
        var reviewer = await factory.CreateUserAsync(Permissions.ShopReview);
        var buyer = await factory.CreateUserAsync();
        var orderEvents = new ConcurrentQueue<(string Event, JsonElement Data)>();
        var reviewerEvents = new ConcurrentQueue<(string Event, JsonElement Data)>();
        var buyerEvents = new ConcurrentQueue<(string Event, JsonElement Data)>();
        await using var ordersHub = await ConnectAsync(orders, orderEvents);
        await using var reviewerHub = await ConnectAsync(reviewer, reviewerEvents);
        await using var buyerHub = await ConnectAsync(buyer, buyerEvents);

        // Two orders in a burst: one push with the count (coalesced over 2 seconds)
        var store = await factory.CreateStoreAsync("79", products: [new(Product, "Đèn Bàn", 150_000, 20, "Việt Nam")]);
        await PlaceCodOrderAsync(store);
        await PlaceCodOrderAsync(store);
        await factory.DispatchOutboxAsync();
        (await EventuallyAsync(() => orderEvents.Any(e => e.Event == RealtimeEvents.AdminOrdersPlaced))).Should().BeTrue("đơn mới tới màn quản trị");
        orderEvents.Where(e => e.Event == RealtimeEvents.AdminOrdersPlaced).Sum(e => e.Data.GetProperty("count").GetInt32())
            .Should().BeGreaterThanOrEqualTo(2);

        // A shop registration waiting for review (the event the register / resubmit commands write)
        using (var scope = factory.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<IOutbox>().Enqueue(OutboxTypes.ShopEvent, new ShopEventPayload(store.ShopId, "SUBMITTED", null));
            await scope.ServiceProvider.GetRequiredService<ShopHubDbContext>().SaveChangesAsync();
        }
        await factory.DispatchOutboxAsync();
        (await EventuallyAsync(() => reviewerEvents.Any(e => e.Event == RealtimeEvents.AdminShopSubmitted))).Should().BeTrue();
        var shop = reviewerEvents.First(e => e.Event == RealtimeEvents.AdminShopSubmitted).Data;
        shop.GetProperty("shopId").GetGuid().Should().Be(store.ShopId);
        shop.GetProperty("name").GetString().Should().NotBeNullOrEmpty();

        // Each console only hears what its permissions see; a buyer hears nothing of it
        orderEvents.Should().NotContain(e => e.Event == RealtimeEvents.AdminShopSubmitted);
        reviewerEvents.Should().NotContain(e => e.Event == RealtimeEvents.AdminOrdersPlaced);
        buyerEvents.Should().BeEmpty();
    }
}
