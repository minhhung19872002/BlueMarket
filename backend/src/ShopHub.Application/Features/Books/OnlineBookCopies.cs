using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Domain.Books;
using ShopHub.Domain.Sales;

namespace ShopHub.Application.Features.Books;

/// <summary>
/// UC24 / UC25: market orders land in the shop's books as approved documents — a sales invoice when the shop confirms
/// the order, a customer return when a return with goods is refunded. Stock already moved through the order flow,
/// so these copies only record quantities, prices and cost; buyers on the market are not partners, so no debt row.
/// Numbers are PX / TH + the order / return code (unique without a counter). Idempotent.
/// Every way a confirmed sale is undone books a reversing TH copy linked to the PX (Phase 17 item 17): the order cancelled while
/// waiting for pickup, the parcel sent back by the carrier, a return refunded with or without the goods. Goods that came back reverse
/// the cost of the sale (the PX line's cost); a refund without the goods lowers revenue only (cost 0).
/// </summary>
public sealed class OnlineBookCopies(IApplicationDbContext db)
{
    public async Task SalesInvoiceAsync(Order order, Guid? staffId, DateTimeOffset now, CancellationToken ct)
    {
        if (await db.StockDocuments.IgnoreQueryFilters().AnyAsync(d => d.OrderId == order.Id && d.Kind == StockDocumentKind.SalesInvoice, ct)) return;
        var lines = order.Items.Where(i => i.Quantity > 0).Select(i => (i.SkuId, i.ProductId, i.NameSnapshot, i.VariantSnapshot, i.Quantity, i.UnitPrice,
            Paid: i.LineTotal)).ToList();
        await AddAsync(order.ShopId, StockDocumentKind.SalesInvoice, $"PX{order.Code}", order, null, staffId, $"Đơn hàng trên sàn {order.Code}", lines, now, ct);
    }

    /// <param name="goodsBack">The goods are back in stock (cost reversed) — false for a refund without the goods.</param>
    public async Task CustomerReturnAsync(ReturnRequest r, Order order, DateTimeOffset now, CancellationToken ct, bool goodsBack = true)
    {
        if (await db.StockDocuments.IgnoreQueryFilters().AnyAsync(d => d.ReturnRequestId == r.Id, ct)) return;
        var lines = r.Items.Select(ri =>
        {
            var i = order.Items.Single(x => x.Id == ri.OrderItemId);
            return (i.SkuId, i.ProductId, i.NameSnapshot, i.VariantSnapshot, ri.Quantity, i.UnitPrice, Paid: ri.RefundAmount);
        }).Where(l => l.Quantity > 0).ToList();
        var sale = await SaleCopyAsync(order.Id, ct);
        await AddAsync(order.ShopId, StockDocumentKind.CustomerReturn, $"TH{r.Code}", order, r.Id, sale?.StaffId,
            goodsBack ? $"Trả hàng {r.Code} của đơn {order.Code}" : $"Hoàn tiền không nhận lại hàng {r.Code} của đơn {order.Code}", lines, now,
            ct, sale?.Id, goodsBack ? sale?.Costs : NoCost);
    }

    /// <summary>The whole confirmed sale is undone (cancelled before pickup, or the parcel came back): TH + order code, cost reversed.</summary>
    public async Task ReverseSaleAsync(Order order, string why, DateTimeOffset now, CancellationToken ct)
    {
        var sale = await SaleCopyAsync(order.Id, ct);
        if (sale is null) return;
        var number = $"TH{order.Code}";
        if (await db.StockDocuments.IgnoreQueryFilters().AnyAsync(d => d.ShopId == order.ShopId && d.Number == number, ct)) return;
        var lines = order.Items.Where(i => i.Quantity > 0).Select(i => (i.SkuId, i.ProductId, i.NameSnapshot, i.VariantSnapshot, i.Quantity, i.UnitPrice,
            Paid: i.LineTotal)).ToList();
        await AddAsync(order.ShopId, StockDocumentKind.CustomerReturn, number, order, null, sale.StaffId, $"{why} — đơn {order.Code}", lines, now, ct, sale.Id,
            sale.Costs);
    }

    private static readonly IReadOnlyDictionary<Guid, decimal> NoCost = new Dictionary<Guid, decimal>();

    // StaffId: returns count against the staff of the sale (UC27 doanh thu nhân viên, Phase 17 item 23)
    private sealed record SaleCopy(Guid Id, Guid? StaffId, IReadOnlyDictionary<Guid, decimal> Costs);

    private async Task<SaleCopy?> SaleCopyAsync(Guid orderId, CancellationToken ct)
    {
        var sale = await db.StockDocuments.AsNoTracking().Where(d => d.OrderId == orderId && d.Kind == StockDocumentKind.SalesInvoice)
            .Select(d => new { d.Id, d.StaffId, Lines = d.Lines.Select(l => new { l.SkuId, l.UnitCost }).ToList() }).FirstOrDefaultAsync(ct);
        if (sale is null) return null;
        return new SaleCopy(sale.Id, sale.StaffId, sale.Lines.GroupBy(l => l.SkuId).ToDictionary(g => g.Key, g => g.First().UnitCost));
    }

    private async Task AddAsync(Guid shopId, StockDocumentKind kind, string number, Order order, Guid? returnId, Guid? staffId, string note,
        List<(Guid SkuId, Guid ProductId, string Name, string? Variant, int Quantity, long UnitPrice, long Paid)> lines, DateTimeOffset now,
        CancellationToken ct, Guid? sourceId = null, IReadOnlyDictionary<Guid, decimal>? costs = null)
    {
        if (lines.Count == 0) return;
        var skuIds = lines.Select(l => l.SkuId).Distinct().ToList();
        var skus = await db.Skus.IgnoreQueryFilters().AsNoTracking().Where(s => skuIds.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, s => new { s.SellerSku, s.AverageCost }, ct);
        var doc = new StockDocument(shopId, kind, number);
        var docLines = lines.Take(StockDocument.MaxLines).Select(l =>
        {
            var gross = l.Quantity * l.UnitPrice;
            var line = new StockDocumentLine(l.SkuId, l.ProductId, l.Name.Length > 200 ? l.Name[..200] : l.Name, skus.GetValueOrDefault(l.SkuId)?.SellerSku,
                l.Variant is { Length: > 100 } v ? v[..100] : l.Variant, l.Quantity, l.UnitPrice, Math.Clamp(gross - l.Paid, 0, gross), 0);
            // The sale's own cost when reversing it (0 when no goods come back); otherwise today's average cost
            line.SetUnitCost(costs is not null ? costs.GetValueOrDefault(l.SkuId) : skus.GetValueOrDefault(l.SkuId)?.AverageCost ?? 0);
            return line;
        }).ToList();
        doc.Edit(VietnamTime.Today(now), null, null, null, sourceId, staffId, note, docLines);
        doc.MarkOnline(order.Id, returnId, now);
        db.StockDocuments.Add(doc);
    }
}
