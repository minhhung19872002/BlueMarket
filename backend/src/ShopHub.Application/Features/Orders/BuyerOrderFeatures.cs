using System.Text.Json;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Storefront;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Logistics;
using ShopHub.Domain.Sales;

namespace ShopHub.Application.Features.Orders;

public record OrderItemDto(Guid Id, Guid SkuId, Guid ProductId, string Name, string? Variant, string? ImageUrl, long UnitPrice, long OriginalPrice,
    int Quantity, long LineTotal, long ShopDiscount, long PlatformDiscount, long CoinDiscount, long PaidAmount);

public record OrderSummaryDto(Guid Id, string Code, Guid ShopId, string ShopName, string ShopSlug, OrderStatus Status, string StatusLabel,
    OrderPaymentStatus PaymentStatus, PaymentMethod PaymentMethod, long GrandTotal, int ItemCount, OrderItemDto? FirstItem, DateTimeOffset CreatedAt,
    Guid CheckoutId, OrderProxyDto? Proxy = null);

/// <summary>
/// UC53 mua hộ, nhận hộ: the union officer who placed the order and the member it was placed for. <see cref="PlacedForMe"/> = the caller
/// is that member: the order shows in their "Đơn mua" read-only (the officer who placed it acts on it, Q44).
/// </summary>
public record OrderProxyDto(string PlacedByName, string ForName, bool PlacedForMe);

public record OrderHistoryDto(OrderStatus? From, OrderStatus To, string ToLabel, OrderActor Actor, string? Reason, DateTimeOffset OccurredAt);

public record OrderAddressDto(string ReceiverName, string Phone, string FullAddress);

public record ShipmentEventDto(ShipmentStatus Status, string Label, string? Location, string Description, DateTimeOffset OccurredAt);

public record ShipmentDto(Guid Id, string TrackingNo, string CarrierCode, string? CarrierName, ShipmentStatus Status, string StatusLabel, PickupMethod PickupMethod,
    string? PickupSlot, long CodAmount, int WeightG, DateTimeOffset ExpectedDeliveryAt, IReadOnlyList<ShipmentEventDto> Events, int PackageNo = 1)
{
    public static ShipmentDto From(Shipment s, string? carrierName) => new(s.Id, s.TrackingNo, s.CarrierCode, carrierName, s.Status,
        Shipment.Label(s.Status), s.PickupMethod, s.PickupSlot, s.CodAmount, s.WeightG, s.ExpectedDeliveryAt,
        s.Events.OrderBy(e => e.OccurredAt).ThenBy(e => e.Id)
            .Select(e => new ShipmentEventDto(e.Status, Shipment.Label(e.Status), e.Location, e.Description, e.OccurredAt)).ToList(), s.PackageNo);
}

/// <summary>A parcel of the order (đa kho): where it leaves from, its lines, its shipment once booked.</summary>
public record OrderParcelDto(int No, string WarehouseName, string ProvinceName, IReadOnlyList<Guid> ItemIds, long ShippingFee, ShipmentDto? Shipment);

public record CancelRequestDto(Guid Id, string Reason, CancelRequestStatus Status, DateTimeOffset CreatedAt, DateTimeOffset DueAt, string? RejectReason);

/// <summary>What the buyer may do now (drives the buttons of "Đơn mua").</summary>
public record BuyerOrderActionsDto(bool Pay, bool Cancel, bool RequestCancel, bool ConfirmReceived, bool BuyAgain, bool Review, bool Return);

public record OrderDetailDto(
    Guid Id,
    string Code,
    Guid CheckoutId,
    Guid ShopId,
    string ShopName,
    string ShopSlug,
    OrderStatus Status,
    string StatusLabel,
    OrderPaymentStatus PaymentStatus,
    PaymentMethod PaymentMethod,
    string CarrierCode,
    string? CarrierName,
    int ExpectedDeliveryDays,
    OrderAddressDto Address,
    string? BuyerNote,
    IReadOnlyList<OrderItemDto> Items,
    long Subtotal,
    long ShopDiscount,
    long PlatformDiscount,
    long ShippingFee,
    long ShippingDiscount,
    long CoinUsed,
    long GrandTotal,
    string? CancelReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PaymentExpiresAt,
    IReadOnlyList<OrderHistoryDto> History,
    ShipmentDto? Shipment,
    CancelRequestDto? CancelRequest,
    BuyerOrderActionsDto Actions,
    DateTimeOffset? AutoCompleteAt,
    IReadOnlyList<OrderParcelDto>? Parcels = null,
    // Unpaid orders of the same checkout: one payment covers them all, so cancelling this one cancels them too (L127)
    IReadOnlyList<string>? CancelsWith = null,
    OrderProxyDto? Proxy = null,
    // SPEC 7.1: what the e-gift vouchers Công đoàn actually paid for this order, and what went back to them (cancel / return)
    long GiftVoucherPaid = 0,
    long GiftVoucherRefunded = 0);

/// <summary>Number of orders per tab of "Đơn mua" (badges), counted like <see cref="ListMyOrdersQuery"/>.
/// <c>Processing</c> = <c>PendingConfirm</c> + <c>AwaitingPickup</c>, kept for older app builds.</summary>
public record BuyerOrderCountsDto(int All, int AwaitingPayment, int Processing, int Shipping, int Completed, int Cancelled, int Returns,
    int PendingConfirm = 0, int AwaitingPickup = 0);

public record BuyerOrderCountsQuery : IRequest<BuyerOrderCountsDto>;

public sealed class BuyerOrderCountsHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<BuyerOrderCountsQuery, BuyerOrderCountsDto>
{
    public async Task<BuyerOrderCountsDto> Handle(BuyerOrderCountsQuery request, CancellationToken ct)
    {
        var userId = UserGuard.Require(currentUser);
        var mine = BuyerOrderScope.Visible(db, userId);
        var byStatus = await mine.GroupBy(o => o.Status).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        int Of(params OrderStatus[] statuses) => statuses.Sum(s => byStatus.GetValueOrDefault(s));
        var returns = await BuyerOrderScope.ForTab(db, mine, BuyerOrderTab.Returns).CountAsync(ct);
        return new BuyerOrderCountsDto(byStatus.Values.Sum(), Of(OrderStatus.PendingPayment), Of(OrderStatus.PendingConfirmation, OrderStatus.ReadyToShip),
            Of(OrderStatus.Shipping, OrderStatus.DeliveryFailed), Of(OrderStatus.Delivered, OrderStatus.Completed), Of(OrderStatus.Cancelled), returns,
            Of(OrderStatus.PendingConfirmation), Of(OrderStatus.ReadyToShip));
    }
}

/// <summary>UC44 / UC45: the reasons a buyer picks from when cancelling (or asking the shop to cancel); the web and the app show the same list.</summary>
public record BuyerCancelReasonsQuery : IRequest<IReadOnlyList<string>>;

public sealed class BuyerCancelReasonsHandler : IRequestHandler<BuyerCancelReasonsQuery, IReadOnlyList<string>>
{
    public static readonly IReadOnlyList<string> Reasons =
    [
        "Muốn thay đổi địa chỉ giao hàng",
        "Muốn thay đổi sản phẩm (kích cỡ, màu sắc, số lượng…)",
        "Tìm thấy giá rẻ hơn ở chỗ khác",
        "Đổi ý, không muốn mua nữa",
        "Thủ tục thanh toán rắc rối",
        "Lý do khác",
    ];

    public Task<IReadOnlyList<string>> Handle(BuyerCancelReasonsQuery request, CancellationToken ct) => Task.FromResult(Reasons);
}

internal static class BuyerOrderScope
{
    /// <summary>The caller's own orders and, since Q44, the proxy orders a union officer placed for them (UC53).</summary>
    public static IQueryable<Order> Visible(IApplicationDbContext db, Guid userId) =>
        db.Orders.AsNoTracking().Where(o => o.BuyerId == userId || o.ProxyForUserId == userId);

    public static IQueryable<Order> ForTab(IApplicationDbContext db, IQueryable<Order> q, BuyerOrderTab tab) => tab switch
    {
        BuyerOrderTab.AwaitingPayment => q.Where(o => o.Status == OrderStatus.PendingPayment),
        BuyerOrderTab.Processing => q.Where(o => o.Status == OrderStatus.PendingConfirmation || o.Status == OrderStatus.ReadyToShip),
        BuyerOrderTab.PendingConfirm => q.Where(o => o.Status == OrderStatus.PendingConfirmation),
        BuyerOrderTab.AwaitingPickup => q.Where(o => o.Status == OrderStatus.ReadyToShip),
        BuyerOrderTab.Shipping => q.Where(o => o.Status == OrderStatus.Shipping || o.Status == OrderStatus.DeliveryFailed),
        BuyerOrderTab.Completed => q.Where(o => o.Status == OrderStatus.Delivered || o.Status == OrderStatus.Completed),
        BuyerOrderTab.Cancelled => q.Where(o => o.Status == OrderStatus.Cancelled),
        BuyerOrderTab.Returns => q.Where(o => o.Status == OrderStatus.Returning || o.Status == OrderStatus.Returned
                                              || db.ReturnRequests.Any(r => r.OrderId == o.Id)),
        _ => q,
    };

    /// <summary>Proxy labels of the given orders: placed-by name (the officer) and for whom, seen from <paramref name="userId"/>.</summary>
    public static async Task<Dictionary<Guid, OrderProxyDto>> ProxiesAsync(IApplicationDbContext db, IReadOnlyCollection<Order> orders, Guid userId,
        CancellationToken ct)
    {
        var proxied = orders.Where(o => o.ProxyForUserId is not null).ToList();
        if (proxied.Count == 0) return [];
        var officerIds = proxied.Select(o => o.BuyerId).Distinct().ToList();
        var names = await db.Users.AsNoTracking().IgnoreQueryFilters().Where(u => officerIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return proxied.ToDictionary(o => o.Id, o => new OrderProxyDto(names.GetValueOrDefault(o.BuyerId) ?? "", o.ProxyForName ?? "",
            o.ProxyForUserId == userId && o.BuyerId != userId));
    }
}

/// <summary>Buyer's order tabs (spec II.8). Status groups map to the tabs; other buyers' orders never show (404).</summary>
public enum BuyerOrderTab
{
    All,
    AwaitingPayment,
    Processing,  // chờ xác nhận + chờ lấy hàng (older app builds; the apps show the two tabs below)
    Shipping,
    Completed,   // đã giao + hoàn thành
    Cancelled,
    Returns,
    PendingConfirm,  // UC44 chờ xác nhận
    AwaitingPickup,  // UC45 chờ lấy hàng
}

public record ListMyOrdersQuery(BuyerOrderTab Tab = BuyerOrderTab.All, string? Q = null, int Page = 1, int PageSize = 10)
    : IRequest<PagedResult<OrderSummaryDto>>, IPagedRequest;

public sealed class ListMyOrdersValidator : AbstractValidator<ListMyOrdersQuery>
{
    public ListMyOrdersValidator()
    {
        this.ApplyPagingRules();
        RuleFor(x => x.Q).MaximumLength(100).WithMessage("Từ khoá tối đa 100 ký tự.");
    }
}

internal static class OrderProjections
{
    public static OrderItemDto Item(OrderItem i) => new(i.Id, i.SkuId, i.ProductId, i.NameSnapshot, i.VariantSnapshot, i.ImageSnapshot, i.UnitPrice,
        i.OriginalPrice, i.Quantity, i.LineTotal,
        i.Discounts.Where(d => d.Source == DiscountSource.Shop).Sum(d => d.Amount),
        i.Discounts.Where(d => d.Source == DiscountSource.Platform).Sum(d => d.Amount),
        i.Discounts.Where(d => d.Source == DiscountSource.Coin).Sum(d => d.Amount),
        i.LineTotal - i.Discounts.Sum(d => d.Amount));
}

public sealed class ListMyOrdersHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<ListMyOrdersQuery, PagedResult<OrderSummaryDto>>
{
    public async Task<PagedResult<OrderSummaryDto>> Handle(ListMyOrdersQuery request, CancellationToken ct)
    {
        var userId = UserGuard.Require(currentUser);
        var q = BuyerOrderScope.ForTab(db, BuyerOrderScope.Visible(db, userId), request.Tab);
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var term = request.Q.Trim();
            q = q.Where(o => o.Code == term.ToUpper()
                             || db.Shops.Any(s => s.Id == o.ShopId && DbText.Unaccent(s.Name.ToLower()).Contains(DbText.Unaccent(term.ToLower())))
                             || o.Items.Any(i => i.NameSnapshot.ToLower().Contains(term.ToLower())));
        }

        var page = await q.OrderByDescending(o => o.CreatedAt).ThenBy(o => o.Id).ToPagedResultAsync(request, ct);
        var ids = page.Items.Select(o => o.Id).ToList();
        var shopIds = page.Items.Select(o => o.ShopId).Distinct().ToList();
        var shops = await db.Shops.AsNoTracking().Where(s => shopIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, ct);
        var items = await db.OrderItems.AsNoTracking().Include(i => i.Discounts).Where(i => ids.Contains(i.OrderId)).ToListAsync(ct);
        var proxies = await BuyerOrderScope.ProxiesAsync(db, page.Items, userId, ct);
        return new PagedResult<OrderSummaryDto>(page.Items.Select(o =>
        {
            var mine = items.Where(i => i.OrderId == o.Id).OrderBy(i => i.Id).ToList();
            var shop = shops[o.ShopId];
            return new OrderSummaryDto(o.Id, o.Code, o.ShopId, shop.Name, shop.Slug, o.Status, OrderStateMachine.Label(o.Status), o.PaymentStatus,
                o.PaymentMethod, o.GrandTotal, mine.Sum(i => i.Quantity), mine.Select(OrderProjections.Item).FirstOrDefault(), o.CreatedAt, o.CheckoutId,
                proxies.GetValueOrDefault(o.Id));
        }).ToList(), page.TotalCount, page.Page, page.PageSize);
    }
}

public record GetMyOrderQuery(string Code) : IRequest<OrderDetailDto>;

public sealed class GetMyOrderHandler(IApplicationDbContext db, ISystemParameters parameters, IClock clock, ICurrentUser currentUser)
    : IRequestHandler<GetMyOrderQuery, OrderDetailDto>
{
    public async Task<OrderDetailDto> Handle(GetMyOrderQuery request, CancellationToken ct)
    {
        var userId = UserGuard.Require(currentUser);
        var code = request.Code.Trim().ToUpperInvariant();
        // Owner filter in the query itself: someone else's order is "not found" (the member a proxy order was placed for sees it, Q44)
        var order = await db.Orders.AsNoTracking().Include(o => o.Items).ThenInclude(i => i.Discounts).Include(o => o.History)
            .FirstOrDefaultAsync(o => o.Code == code && (o.BuyerId == userId || o.ProxyForUserId == userId), ct)
            ?? throw new NotFoundException("Không tìm thấy đơn hàng.");
        return await OrderDetails.BuildAsync(db, parameters, clock, order, ct, userId);
    }
}

internal static class OrderDetails
{
    /// <param name="viewerId">The buyer looking at it; a member viewing a proxy order placed for them gets no actions (they belong to the officer).</param>
    public static async Task<OrderDetailDto> BuildAsync(IApplicationDbContext db, ISystemParameters parameters, IClock clock, Order order, CancellationToken ct,
        Guid? viewerId = null)
    {
        var now = clock.UtcNow;
        var reviewDeadline = order.CompletedAt?.AddDays(await parameters.GetIntAsync(ParameterKeys.ReviewWindowDays, ct));
        var returnDeadline = order.DeliveredAt?.AddDays(await parameters.GetIntAsync(ParameterKeys.ReturnWindowDays, ct));
        var lineIds = order.Items.Select(i => i.Id).ToList();
        var reviewed = await db.Reviews.CountAsync(r => lineIds.Contains(r.OrderItemId), ct);
        var openReturns = await db.ReturnItems.AnyAsync(i => lineIds.Contains(i.OrderItemId) && i.IsOpen, ct);
        var returnInProgress = await OpenReturns.AnyAsync(db, order.Id, ct);
        var shop = await db.Shops.AsNoTracking().SingleAsync(s => s.Id == order.ShopId, ct);
        var checkout = await db.CheckoutSessions.AsNoTracking().SingleAsync(c => c.Id == order.CheckoutId, ct);
        var carrier = await db.Carriers.AsNoTracking().Where(c => c.Code == order.CarrierCode).Select(c => c.Name).FirstOrDefaultAsync(ct);
        var address = JsonSerializer.Deserialize<OrderAddressDto>(checkout.AddressSnapshot, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                      ?? new OrderAddressDto("", "", "");
        var shipments = await db.Shipments.AsNoTracking().Include(s => s.Events)
            .Where(s => s.OrderId == order.Id && s.Direction == ShipmentDirection.Outbound && s.Status != ShipmentStatus.Cancelled)
            .OrderBy(s => s.PackageNo).ThenByDescending(s => s.CreatedAt).ThenBy(s => s.Id).ToListAsync(ct);
        var shipment = shipments.FirstOrDefault();
        var cancelsWith = order.Status == OrderStatus.PendingPayment
            ? await db.Orders.AsNoTracking().Where(o => o.CheckoutId == order.CheckoutId && o.Id != order.Id && o.Status == OrderStatus.PendingPayment)
                .OrderBy(o => o.Code).Select(o => o.Code).ToListAsync(ct)
            : [];
        // Several parcels (đa kho): each with its warehouse and its own tracking
        List<OrderParcelDto>? parcels = null;
        var packages = await db.OrderPackages.AsNoTracking().Where(p => p.OrderId == order.Id).OrderBy(p => p.No).ToListAsync(ct);
        if (packages.Count > 1)
        {
            var whIds = packages.Select(p => p.WarehouseId).ToList();
            var warehouses = await db.ShopWarehouses.AsNoTracking().IgnoreQueryFilters().Where(w => whIds.Contains(w.Id))
                .ToDictionaryAsync(w => w.Id, ct);
            var provinces = warehouses.Values.Select(w => w.ProvinceCode).Distinct().ToList();
            var provinceNames = await db.AdminDivisions.AsNoTracking().Where(d => provinces.Contains(d.Code)).ToDictionaryAsync(d => d.Code, d => d.Name, ct);
            parcels = packages.Select(p =>
            {
                var w = warehouses.GetValueOrDefault(p.WarehouseId);
                var s = shipments.FirstOrDefault(x => x.PackageNo == p.No);
                return new OrderParcelDto(p.No, w?.Name ?? "", w is null ? "" : provinceNames.GetValueOrDefault(w.ProvinceCode) ?? "",
                    order.Items.Where(i => i.PackageNo == p.No).OrderBy(i => i.Id).Select(i => i.Id).ToList(), p.ShippingFee,
                    s is null ? null : ShipmentDto.From(s, carrier));
            }).ToList();
        }
        var cancel = await db.OrderCancelRequests.AsNoTracking().Where(r => r.OrderId == order.Id).OrderByDescending(r => r.CreatedAt).FirstOrDefaultAsync(ct);
        var pendingRequest = cancel?.Status == CancelRequestStatus.Pending;
        var actions = new BuyerOrderActionsDto(
            Pay: order.Status == OrderStatus.PendingPayment,
            Cancel: order.Status is OrderStatus.PendingPayment or OrderStatus.PendingConfirmation,
            RequestCancel: order.Status == OrderStatus.ReadyToShip && !pendingRequest && cancel?.Status != CancelRequestStatus.Rejected,
            ConfirmReceived: order.Status == OrderStatus.Delivered && !returnInProgress,
            BuyAgain: order.Status is OrderStatus.Completed or OrderStatus.Cancelled or OrderStatus.Delivered or OrderStatus.Returned,
            Review: order.Status == OrderStatus.Completed && reviewDeadline > now && reviewed < order.Items.Count,
            Return: order.Status is OrderStatus.Delivered or OrderStatus.Completed && returnDeadline > now && !openReturns);
        var proxy = (await BuyerOrderScope.ProxiesAsync(db, [order], viewerId ?? Guid.Empty, ct)).GetValueOrDefault(order.Id);
        // Q44: the member it was placed for follows the order; paying, cancelling, receiving, reviewing, returning stay with the officer
        if (proxy?.PlacedForMe == true) actions = new BuyerOrderActionsDto(false, false, false, false, false, false, false);
        var gift = await db.GiftVoucherTransactions.AsNoTracking().Where(t => t.OrderId == order.Id)
            .GroupBy(t => t.Kind).Select(g => new { g.Key, Amount = g.Sum(t => t.Amount) }).ToDictionaryAsync(x => x.Key, x => x.Amount, ct);
        return new OrderDetailDto(order.Id, order.Code, order.CheckoutId, shop.Id, shop.Name, shop.Slug, order.Status, OrderStateMachine.Label(order.Status),
            order.PaymentStatus, order.PaymentMethod, order.CarrierCode, carrier, order.ExpectedDeliveryDays, address, order.BuyerNote,
            order.Items.OrderBy(i => i.Id).Select(OrderProjections.Item).ToList(),
            order.Subtotal, order.ShopDiscount, order.PlatformDiscount, order.ShippingFee, order.ShippingDiscount, order.CoinUsed, order.GrandTotal,
            order.CancelReason, order.CreatedAt, checkout.Status == CheckoutStatus.AwaitingPayment ? checkout.PaymentExpiresAt : null,
            order.History.OrderBy(h => h.OccurredAt).ThenBy(h => h.Id)
                .Select(h => new OrderHistoryDto(h.FromStatus, h.ToStatus, OrderStateMachine.Label(h.ToStatus), h.ActorType, h.Reason, h.OccurredAt)).ToList(),
            shipment is null ? null : ShipmentDto.From(shipment, carrier),
            cancel is null ? null : new CancelRequestDto(cancel.Id, cancel.Reason, cancel.Status, cancel.CreatedAt, cancel.DueAt, cancel.RejectReason),
            // L302: no auto-complete date while a return is handled
            actions, returnInProgress ? null : order.AutoCompleteAt, parcels, cancelsWith, proxy,
            gift.GetValueOrDefault(Domain.Gift.GiftTransactionKind.Spend), gift.GetValueOrDefault(Domain.Gift.GiftTransactionKind.Refund));
    }
}
