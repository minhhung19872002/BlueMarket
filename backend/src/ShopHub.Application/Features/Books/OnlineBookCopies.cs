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

    public async Task CustomerReturnAsync(ReturnRequest r, Order order, DateTimeOffset now, CancellationToken ct)
    {
        if (await db.StockDocuments.IgnoreQueryFilters().AnyAsync(d => d.ReturnRequestId == r.Id, ct)) return;
        var lines = r.Items.Select(ri =>
        {
            var i = order.Items.Single(x => x.Id == ri.OrderItemId);
            return (i.SkuId, i.ProductId, i.NameSnapshot, i.VariantSnapshot, ri.Quantity, i.UnitPrice, Paid: ri.RefundAmount);
        }).Where(l => l.Quantity > 0).ToList();
        var source = await db.StockDocuments.Where(d => d.OrderId == order.Id && d.Kind == StockDocumentKind.SalesInvoice).Select(d => (Guid?)d.Id)
            .FirstOrDefaultAsync(ct);
        await AddAsync(order.ShopId, StockDocumentKind.CustomerReturn, $"TH{r.Code}", order, r.Id, null, $"Trả hàng {r.Code} của đơn {order.Code}", lines, now,
            ct, source);
    }

    private async Task AddAsync(Guid shopId, StockDocumentKind kind, string number, Order order, Guid? returnId, Guid? staffId, string note,
        List<(Guid SkuId, Guid ProductId, string Name, string? Variant, int Quantity, long UnitPrice, long Paid)> lines, DateTimeOffset now,
        CancellationToken ct, Guid? sourceId = null)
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
            line.SetUnitCost(skus.GetValueOrDefault(l.SkuId)?.AverageCost ?? 0);
            return line;
        }).ToList();
        doc.Edit(VietnamTime.Today(now), null, null, null, sourceId, staffId, note, docLines);
        doc.MarkOnline(order.Id, returnId, now);
        db.StockDocuments.Add(doc);
    }
}
