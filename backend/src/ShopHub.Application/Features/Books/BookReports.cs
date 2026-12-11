using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Reports;
using ShopHub.Application.Features.Seller;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Books;
using ShopHub.Domain.Logistics;
using ShopHub.Domain.Sales;

namespace ShopHub.Application.Features.Books;

// ---------- UC26 báo cáo xuất nhập tồn ----------

public enum XntGrouping
{
    // Tổng hợp: one row per SKU
    Total,
    Supplier,
    Category,
    Product,
}

public record XntRowDto(string Key, string Name, string? Code, long OpeningQty, long OpeningValue, long InQty, long InValue, long OutQty, long OutValue,
    long ClosingQty, long ClosingValue);

public record XntReportDto(string Period, XntGrouping Grouping, PagedResult<XntRowDto> Rows, XntRowDto Totals);

/// <summary>
/// Xuất nhập tồn from the inventory trace (every stock change: documents, market orders, edits), anchored on the current stock;
/// values use each SKU's current weighted average cost (TODO-CONFIRM Q21: giá trị theo giá vốn bình quân hiện tại).
/// Supplier = the supplier of the SKU's latest approved receipt.
/// </summary>
public record XntReportQuery(Guid ShopId, DateOnly From, DateOnly To, XntGrouping Grouping = XntGrouping.Total, string? Q = null, int Page = 1,
    int PageSize = PagingLimits.DefaultPageSize) : IRequest<XntReportDto>, IPagedRequest;

public sealed class XntReportValidator : AbstractValidator<XntReportQuery>
{
    public XntReportValidator()
    {
        this.ApplyPagingRules();
        RuleFor(x => x.Grouping).IsInEnum();
        RuleFor(x => x).Must(x => x.To >= x.From && x.To.DayNumber - x.From.DayNumber <= 3660).WithName("to")
            .WithMessage("Khoảng thời gian không hợp lệ (tối đa 10 năm).");
    }
}

public sealed class XntReport(IApplicationDbContext db)
{
    public const int MaxRows = 50_000;

    public async Task<List<XntRowDto>> RowsAsync(Guid shopId, DateOnly from, DateOnly to, XntGrouping grouping, string? q, CancellationToken ct)
    {
        var start = VietnamTime.StartOf(from);
        var end = VietnamTime.StartOf(to.AddDays(1));
        var skus = from s in db.Skus.IgnoreQueryFilters().AsNoTracking()
                   join p in db.Products.IgnoreQueryFilters().AsNoTracking() on s.ProductId equals p.Id
                   where p.ShopId == shopId
                   select new { s.Id, s.ProductId, s.SellerSku, s.AverageCost, s.Stock, p.Name, p.Code, p.CategoryId };
        if (!string.IsNullOrWhiteSpace(q))
        {
            var k = q.Trim().ToLower();
            skus = skus.Where(s => DbText.Unaccent(s.Name.ToLower()).Contains(DbText.Unaccent(k)) || (s.SellerSku != null && s.SellerSku.ToLower().Contains(k))
                                   || (s.Code != null && s.Code.ToLower().Contains(k)));
        }
        // Anchored on today's stock: closing = stock − what moved after the period, opening = closing − in + out. The report
        // then always ties out with the real stock, even for goods whose early history has no trace.
        var skuIds = skus.Select(s => s.Id);
        var sums = await db.InventoryMovements.AsNoTracking().Where(x => skuIds.Contains(x.SkuId) && x.DeltaStock != 0 && x.OccurredAt >= start)
            .GroupBy(x => x.SkuId).Select(g => new
            {
                SkuId = g.Key,
                In = g.Sum(x => x.OccurredAt < end && x.DeltaStock > 0 ? (long)x.DeltaStock : 0),
                Out = g.Sum(x => x.OccurredAt < end && x.DeltaStock < 0 ? -(long)x.DeltaStock : 0),
                After = g.Sum(x => x.OccurredAt >= end ? (long)x.DeltaStock : 0),
            }).ToDictionaryAsync(x => x.SkuId, ct);
        var ids = sums.Keys.ToList();
        var moves = (await skus.Where(s => s.Stock != 0 || ids.Contains(s.Id)).Take(MaxRows).ToListAsync(ct)).Select(s =>
        {
            var m = sums.GetValueOrDefault(s.Id);
            var closing = s.Stock - (m?.After ?? 0);
            var inQty = m?.In ?? 0;
            var outQty = m?.Out ?? 0;
            return new { s.Id, s.ProductId, s.SellerSku, s.AverageCost, s.Name, s.Code, s.CategoryId, Opening = closing - inQty + outQty, In = inQty, Out = outQty };
        }).Where(x => x.Opening != 0 || x.In != 0 || x.Out != 0).ToList();

        Dictionary<Guid, (string Key, string Name, string? Code)> groupOf;
        switch (grouping)
        {
            case XntGrouping.Supplier:
            {
                var ids2 = moves.Select(m => m.Id).ToList();
                var latest = await db.StockDocuments.AsNoTracking()
                    .Where(d => d.ShopId == shopId && d.Kind == StockDocumentKind.Receipt && d.Status == DocumentStatus.Approved)
                    .SelectMany(d => d.Lines.Where(l => ids2.Contains(l.SkuId)).Select(l => new { l.SkuId, d.PartnerId, d.ApprovedAt }))
                    .ToListAsync(ct);
                var bySku = latest.GroupBy(x => x.SkuId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.ApprovedAt).First().PartnerId);
                var partnerIds = bySku.Values.OfType<Guid>().Distinct().ToList();
                var partners = await db.Partners.IgnoreQueryFilters().AsNoTracking().Where(p => partnerIds.Contains(p.Id))
                    .ToDictionaryAsync(p => p.Id, p => new { p.Name, p.Code }, ct);
                groupOf = moves.ToDictionary(m => m.Id, m => bySku.GetValueOrDefault(m.Id) is { } pid && partners.TryGetValue(pid, out var p)
                    ? (pid.ToString(), p.Name, (string?)p.Code)
                    : ("none", "Chưa xác định nhà cung cấp", (string?)null));
                break;
            }
            case XntGrouping.Category:
            {
                var catIds = moves.Select(m => m.CategoryId).Distinct().ToList();
                var cats = await db.Categories.IgnoreQueryFilters().AsNoTracking().Where(c => catIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
                groupOf = moves.ToDictionary(m => m.Id, m => (m.CategoryId.ToString(), cats.GetValueOrDefault(m.CategoryId) ?? "Khác", (string?)null));
                break;
            }
            case XntGrouping.Product:
                groupOf = moves.ToDictionary(m => m.Id, m => (m.ProductId.ToString(), m.Name, (string?)m.Code));
                break;
            default:
                groupOf = moves.ToDictionary(m => m.Id, m => (m.Id.ToString(), m.Name, (string?)(m.SellerSku ?? m.Code)));
                break;
        }

        return moves.GroupBy(m => groupOf[m.Id]).Select(g =>
        {
            var oq = g.Sum(x => x.Opening);
            var iq = g.Sum(x => x.In);
            var xq = g.Sum(x => x.Out);
            // Values in decimal, rounded to whole đồng once per row (the average cost keeps 4 decimals)
            var ov = g.Sum(x => x.Opening * x.AverageCost);
            var iv = g.Sum(x => x.In * x.AverageCost);
            var xv = g.Sum(x => x.Out * x.AverageCost);
            return new XntRowDto(g.Key.Key, g.Key.Name, g.Key.Code, oq, Dong(ov), iq, Dong(iv), xq, Dong(xv), oq + iq - xq, Dong(ov + iv - xv));
        }).OrderBy(r => r.Name).ThenBy(r => r.Key).ToList();
    }

    private static long Dong(decimal value) => (long)Math.Round(value, MidpointRounding.AwayFromZero);

    public static XntRowDto Sum(IReadOnlyCollection<XntRowDto> rows) => new("total", "Tổng cộng", null, rows.Sum(r => r.OpeningQty),
        rows.Sum(r => r.OpeningValue), rows.Sum(r => r.InQty), rows.Sum(r => r.InValue), rows.Sum(r => r.OutQty), rows.Sum(r => r.OutValue),
        rows.Sum(r => r.ClosingQty), rows.Sum(r => r.ClosingValue));

    public static string Title(XntGrouping g) => g switch
    {
        XntGrouping.Supplier => "Xuất nhập tồn theo nhà cung cấp",
        XntGrouping.Category => "Xuất nhập tồn theo loại hàng",
        XntGrouping.Product => "Xuất nhập tồn theo hàng hoá",
        _ => "Báo cáo tổng hợp xuất nhập tồn",
    };
}

public sealed class XntReportHandler(SellerAccess access, XntReport report) : IRequestHandler<XntReportQuery, XntReportDto>
{
    public async Task<XntReportDto> Handle(XntReportQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.InventoryManage, ct);
        var rows = await report.RowsAsync(request.ShopId, request.From, request.To, request.Grouping, request.Q, ct);
        var page = rows.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToList();
        return new XntReportDto($"Từ {request.From:dd/MM/yyyy} đến {request.To:dd/MM/yyyy}", request.Grouping,
            new PagedResult<XntRowDto>(page, rows.Count, request.Page, request.PageSize), XntReport.Sum(rows));
    }
}

public record XntExportQuery(Guid ShopId, DateOnly From, DateOnly To, XntGrouping Grouping, string? Q, ExportFormat Format) : IRequest<ReportFile>;

public sealed class XntExportHandler(IApplicationDbContext db, SellerAccess access, XntReport report, IReportDocuments documents) : IRequestHandler<XntExportQuery, ReportFile>
{
    public async Task<ReportFile> Handle(XntExportQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.InventoryManage, ct);
        if (request.To < request.From) throw new Domain.Common.BusinessRuleException("Khoảng thời gian không hợp lệ.");
        var rows = await report.RowsAsync(request.ShopId, request.From, request.To, request.Grouping, request.Q, ct);
        var shop = await db.Shops.AsNoTracking().Where(s => s.Id == request.ShopId).Select(s => s.Name).SingleAsync(ct);
        var t = XntReport.Sum(rows);
        var table = new ReportTable($"{XntReport.Title(request.Grouping)} — {shop}", $"Từ {request.From:dd/MM/yyyy} đến {request.To:dd/MM/yyyy}",
            [
                new("Mã", ReportCellKind.Text), new("Tên", ReportCellKind.Text),
                new("Tồn đầu (SL)", ReportCellKind.Integer), new("Tồn đầu (GT)", ReportCellKind.Money),
                new("Nhập (SL)", ReportCellKind.Integer), new("Nhập (GT)", ReportCellKind.Money),
                new("Xuất (SL)", ReportCellKind.Integer), new("Xuất (GT)", ReportCellKind.Money),
                new("Tồn cuối (SL)", ReportCellKind.Integer), new("Tồn cuối (GT)", ReportCellKind.Money),
            ],
            rows.Select(r => (IReadOnlyList<object>)new object[]
            {
                r.Code ?? "", r.Name, r.OpeningQty, r.OpeningValue, r.InQty, r.InValue, r.OutQty, r.OutValue, r.ClosingQty, r.ClosingValue,
            }).ToList(),
            ["", "Tổng cộng", t.OpeningQty, t.OpeningValue, t.InQty, t.InValue, t.OutQty, t.OutValue, t.ClosingQty, t.ClosingValue]);
        return ReportFiles.Of(table, request.Format, $"xuat-nhap-ton-{request.From:yyyyMMdd}-{request.To:yyyyMMdd}", documents);
    }
}

// ---------- UC27 doanh thu nhân viên, đơn hàng cảnh báo ----------

public record StaffRevenueRowDto(Guid? StaffId, string Name, long Invoices, long Revenue, long Returns, long Net, long Cost, long GrossProfit);

public record StaffRevenueDto(string Period, IReadOnlyList<StaffRevenueRowDto> Rows, IReadOnlyList<string> SeriesNames,
    IReadOnlyList<StaffRevenuePointDto> Series);

// Values: one per SeriesNames (top staff); Total: the shop's net revenue in the bucket, every staff included (UC27, L227)
public record StaffRevenuePointDto(string Label, IReadOnlyList<long> Values, long Total);

/// <summary>Doanh thu nhân viên from approved sales invoices (counter and market) less customer returns, by the staff on the document.</summary>
public record StaffRevenueQuery(Guid ShopId, DateOnly? From, DateOnly? To, Granularity Granularity = Granularity.Day, Guid? BranchId = null)
    : IRequest<StaffRevenueDto>;

public sealed class StaffRevenueHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<StaffRevenueQuery, StaffRevenueDto>
{
    public const int ChartStaff = 5;

    public async Task<StaffRevenueDto> Handle(StaffRevenueQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.OrderView, ct);
        var range = ReportRange.Of(request.From, request.To, request.Granularity, clock.UtcNow);
        var q = db.StockDocuments.AsNoTracking().Where(d => d.ShopId == request.ShopId && d.Status == DocumentStatus.Approved
                                                           && d.DocumentDate >= range.From && d.DocumentDate <= range.To
                                                           && (d.Kind == StockDocumentKind.SalesInvoice || d.Kind == StockDocumentKind.CustomerReturn));
        if (request.BranchId is { } b) q = q.Where(d => d.BranchId == b);
        var docs = await q.Select(d => new
        {
            d.StaffId, d.Kind, d.DocumentDate, d.Total, d.VatTotal, Cost = d.Lines.Sum(l => l.Quantity * l.UnitCost),
        }).ToListAsync(ct);
        var staffIds = docs.Select(d => d.StaffId).OfType<Guid>().Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => staffIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        string Name(Guid? id) => id is { } x ? names.GetValueOrDefault(x) ?? "(đã xoá)" : "Không xác định";
        // Revenue excludes VAT (doanh thu thuần)
        var rows = docs.GroupBy(d => d.StaffId).Select(g =>
        {
            var sales = g.Where(d => d.Kind == StockDocumentKind.SalesInvoice).ToList();
            var returns = g.Where(d => d.Kind == StockDocumentKind.CustomerReturn).ToList();
            var revenue = sales.Sum(d => d.Total - d.VatTotal);
            var back = returns.Sum(d => d.Total - d.VatTotal);
            var cost = (long)Math.Round(sales.Sum(d => d.Cost) - returns.Sum(d => d.Cost), MidpointRounding.AwayFromZero);
            return new StaffRevenueRowDto(g.Key, Name(g.Key), sales.Count, revenue, back, revenue - back, cost, revenue - back - cost);
        }).OrderByDescending(r => r.Net).ThenBy(r => r.Name).ToList();
        var top = rows.Take(ChartStaff).Select(r => r.StaffId).ToList();
        long Signed(StockDocumentKind kind, long total, long vat) => (kind == StockDocumentKind.SalesInvoice ? 1 : -1) * (total - vat);
        var series = range.Buckets().Select(bucket => new StaffRevenuePointDto(range.Label(bucket), top.Select(s => docs
            .Where(d => d.StaffId == s && range.BucketOf(d.DocumentDate) == bucket)
            .Sum(d => Signed(d.Kind, d.Total, d.VatTotal))).ToList(),
            docs.Where(d => range.BucketOf(d.DocumentDate) == bucket).Sum(d => Signed(d.Kind, d.Total, d.VatTotal)))).ToList();
        return new StaffRevenueDto(range.Describe(), rows, top.Select(Name).ToList(), series);
    }
}

public enum OrderWarningKind
{
    // Chờ xác nhận quá 24 giờ
    ConfirmOverdue,
    // Quá hạn gửi hàng (ORDER.SHIP_DEADLINE_DAYS ngày làm việc)
    ShipOverdue,
    // Đang giao quá ngày dự kiến
    DeliveryOverdue,
    // Có yêu cầu trả hàng / khiếu nại đang mở
    Complaint,
    // Người mua yêu cầu huỷ đang chờ shop
    CancelRequested,
}

public record OrderWarningDto(OrderWarningKind Kind, Guid OrderId, string Code, OrderStatus Status, DateTimeOffset Since, string Detail);

public record CancelHotspotDto(Guid ProductId, string Name, long Cancelled, long Orders, long CancelRateBp);

public record OrderWarningsDto(IReadOnlyDictionary<OrderWarningKind, int> Counts, IReadOnlyList<OrderWarningDto> Items, IReadOnlyList<CancelHotspotDto> CancelHotspots);

/// <summary>UC27 thống kê đơn hàng cảnh báo: what needs the shop now, and products cancelled often in the last 30 days.</summary>
public record OrderWarningsQuery(Guid ShopId, OrderWarningKind? Kind = null) : IRequest<OrderWarningsDto>;

public sealed class OrderWarningsHandler(IApplicationDbContext db, SellerAccess access, ISystemParameters parameters, IWorkingCalendar calendar, IClock clock)
    : IRequestHandler<OrderWarningsQuery, OrderWarningsDto>
{
    public const int MaxItems = 200;

    public async Task<OrderWarningsDto> Handle(OrderWarningsQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.OrderView, ct);
        var now = clock.UtcNow;
        var today = VietnamTime.Today(now);
        var orders = db.Orders.AsNoTracking().Where(o => o.ShopId == request.ShopId);
        var items = new List<OrderWarningDto>();

        var pending = await orders.Where(o => o.Status == OrderStatus.PendingConfirmation || o.Status == OrderStatus.ReadyToShip)
            .Select(o => new { o.Id, o.Code, o.Status, o.CreatedAt, o.PaidAt }).Take(5000).ToListAsync(ct);
        foreach (var o in pending.Where(o => o.Status == OrderStatus.PendingConfirmation && (o.PaidAt ?? o.CreatedAt) < now.AddHours(-24)))
            items.Add(new(OrderWarningKind.ConfirmOverdue, o.Id, o.Code, o.Status, o.PaidAt ?? o.CreatedAt, "Chờ xác nhận quá 24 giờ"));
        var days = (int)await parameters.GetIntAsync(ParameterKeys.OrderShipDeadlineDays, ct);
        var deadlines = new Dictionary<DateOnly, DateOnly>();
        foreach (var o in pending)
        {
            var day = VietnamTime.Today(o.PaidAt ?? o.CreatedAt);
            if (!deadlines.TryGetValue(day, out var deadline)) deadlines[day] = deadline = await calendar.AddWorkingDaysAsync(day, days, ct);
            if (deadline < today)
                items.Add(new(OrderWarningKind.ShipOverdue, o.Id, o.Code, o.Status, o.PaidAt ?? o.CreatedAt, $"Quá hạn gửi hàng ({deadline:dd/MM/yyyy})"));
        }

        var late = await (from o in orders.Where(o => o.Status == OrderStatus.Shipping)
                          join s in db.Shipments.AsNoTracking() on o.Id equals s.OrderId
                          where s.Direction == ShipmentDirection.Outbound && s.ExpectedDeliveryAt < now
                          select new { o.Id, o.Code, o.Status, s.ExpectedDeliveryAt }).Take(MaxItems).ToListAsync(ct);
        items.AddRange(late.DistinctBy(x => x.Id).Select(x => new OrderWarningDto(OrderWarningKind.DeliveryOverdue, x.Id, x.Code, x.Status, x.ExpectedDeliveryAt,
            $"Dự kiến giao {VietnamTime.Format(x.ExpectedDeliveryAt)}")));

        var complaints = await (from r in db.ReturnRequests.AsNoTracking()
                                join o in orders on r.OrderId equals o.Id
                                where r.Status == ReturnStatus.Requested || r.Status == ReturnStatus.Disputed || r.Status == ReturnStatus.AwaitingShopCheck
                                select new { o.Id, o.Code, o.Status, r.CreatedAt, RStatus = r.Status, RCode = r.Code }).Take(MaxItems).ToListAsync(ct);
        items.AddRange(complaints.Select(x => new OrderWarningDto(OrderWarningKind.Complaint, x.Id, x.Code, x.Status, x.CreatedAt,
            x.RStatus == ReturnStatus.Disputed ? $"Khiếu nại {x.RCode} chờ sàn phân xử" : $"Yêu cầu trả hàng {x.RCode} chờ shop xử lý")));

        var cancels = await (from c in db.OrderCancelRequests.AsNoTracking()
                             join o in orders on c.OrderId equals o.Id
                             where c.Status == CancelRequestStatus.Pending
                             select new { o.Id, o.Code, o.Status, c.CreatedAt }).Take(MaxItems).ToListAsync(ct);
        items.AddRange(cancels.Select(x => new OrderWarningDto(OrderWarningKind.CancelRequested, x.Id, x.Code, x.Status, x.CreatedAt, "Người mua yêu cầu huỷ")));

        var since = now.AddDays(-30);
        var hotspots = await (from i in db.OrderItems.AsNoTracking()
                              join o in orders.Where(o => o.CreatedAt >= since && o.Status != OrderStatus.PendingPayment) on i.OrderId equals o.Id
                              group o by i.ProductId into g
                              select new { ProductId = g.Key, Orders = (long)g.Count(), Cancelled = (long)g.Count(o => o.Status == OrderStatus.Cancelled) })
            .Where(x => x.Cancelled >= 2).OrderByDescending(x => x.Cancelled).ThenBy(x => x.ProductId).Take(10).ToListAsync(ct);
        var ids = hotspots.Select(h => h.ProductId).ToList();
        var names = await db.Products.IgnoreQueryFilters().AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);

        var counts = Enum.GetValues<OrderWarningKind>().ToDictionary(k => k, k => items.Count(i => i.Kind == k));
        var shown = items.Where(i => request.Kind is null || i.Kind == request.Kind).OrderBy(i => i.Since).Take(MaxItems).ToList();
        return new OrderWarningsDto(counts, shown,
            hotspots.Select(h => new CancelHotspotDto(h.ProductId, names.GetValueOrDefault(h.ProductId) ?? "", h.Cancelled, h.Orders,
                ReportOrders.Bp(h.Cancelled, h.Orders))).ToList());
    }
}
