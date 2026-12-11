using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Books;
using ShopHub.Application.Features.Reports;
using ShopHub.Domain.Books;

namespace ShopHub.Api.Controllers;

internal static class BookFiles
{
    public const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public const string Pdf = "application/pdf";
}

/// <summary>UC23 nhập hàng, UC24 xuất bán, UC25 trả hàng — the shop's stock documents.</summary>
[Route("api/seller/shops/{shopId:guid}/stock-documents")]
[OwnerGuarded("Kênh Người Bán: mọi truy vấn lọc theo shop mà người gọi là nhân viên (shop_staff), shop của người khác trả 404.")]
public sealed class SellerStockDocumentsController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiResponse<PagedResult<StockDocumentRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid shopId, [FromQuery] StockDocumentKind? kind, [FromQuery] DocumentStatus? status, [FromQuery] string? q,
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? branchId, [FromQuery] Guid? partnerId, [FromQuery] bool? online,
        [FromQuery] int page = 1, [FromQuery] int pageSize = PagingLimits.DefaultPageSize, [FromQuery] StockDocumentKind[]? kinds = null,
        CancellationToken ct = default) =>
        OkData(await Sender.Send(new StockDocumentsQuery(shopId, kind, status, q, from, to, branchId, partnerId, online, page, pageSize, kinds), ct));

    [HttpGet("sellers")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<StockSellerDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Sellers(Guid shopId, CancellationToken ct) => OkData(await Sender.Send(new StockSellersQuery(shopId), ct));

    [HttpGet("export")]
    public async Task<IActionResult> Export(Guid shopId, [FromQuery] StockDocumentKind? kind, [FromQuery] DocumentStatus? status, [FromQuery] string? q,
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] Guid? branchId, [FromQuery] Guid? partnerId, [FromQuery] bool? online,
        [FromQuery] StockDocumentKind[]? kinds = null, CancellationToken ct = default) =>
        File(await Sender.Send(new ExportStockDocumentsQuery(new StockDocumentsQuery(shopId, kind, status, q, from, to, branchId, partnerId, online, Kinds: kinds)), ct),
            BookFiles.Xlsx, "phieu-kho.xlsx");

    [HttpGet("skus")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<SkuLookupDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Skus(Guid shopId, [FromQuery] string? q, CancellationToken ct) => OkData(await Sender.Send(new SkuLookupQuery(shopId, q), ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ApiResponse<StockDocumentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid shopId, Guid id, CancellationToken ct) => OkData(await Sender.Send(new StockDocumentQuery(shopId, id), ct));

    [HttpPost]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(Guid shopId, [FromBody] StockDocumentInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveStockDocumentCommand(shopId, null, body), ct), "Đã lập phiếu.");

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid shopId, Guid id, [FromBody] StockDocumentInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveStockDocumentCommand(shopId, id, body), ct), "Đã lưu phiếu.");

    [HttpDelete("{id:guid}")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid shopId, Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteStockDocumentCommand(shopId, id), ct);
        return OkData<object?>(null, "Đã xoá phiếu.");
    }

    [HttpPost("{id:guid}/approve")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Approve(Guid shopId, Guid id, CancellationToken ct)
    {
        await Sender.Send(new ApproveStockDocumentCommand(shopId, id), ct);
        return OkData<object?>(null, "Đã duyệt phiếu.");
    }

    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Cancel(Guid shopId, Guid id, CancellationToken ct)
    {
        await Sender.Send(new CancelStockDocumentCommand(shopId, id), ct);
        return OkData<object?>(null, "Đã huỷ phiếu.");
    }

    [HttpGet("{id:guid}/print")]
    public async Task<IActionResult> Print(Guid shopId, Guid id, CancellationToken ct) =>
        File(await Sender.Send(new PrintStockDocumentQuery(shopId, id), ct), BookFiles.Pdf, "phieu.pdf");

    [HttpGet("{id:guid}/labels")]
    public async Task<IActionResult> Labels(Guid shopId, Guid id, CancellationToken ct) =>
        File(await Sender.Send(new StockDocumentLabelsQuery(shopId, id), ct), BookFiles.Pdf, "tem-ma-vach.pdf");
}

/// <summary>UC20 phiếu thu, UC21 phiếu chi.</summary>
[Route("api/seller/shops/{shopId:guid}/cash-vouchers")]
[OwnerGuarded("Kênh Người Bán: mọi truy vấn lọc theo shop mà người gọi là nhân viên (shop_staff), shop của người khác trả 404.")]
public sealed class SellerCashVouchersController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiResponse<PagedResult<CashVoucherDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid shopId, [FromQuery] CashVoucherKind? kind, [FromQuery] DocumentStatus? status, [FromQuery] string? q,
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] CashMethod? method, [FromQuery] Guid? partnerId, [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagingLimits.DefaultPageSize, CancellationToken ct = default) =>
        OkData(await Sender.Send(new CashVouchersQuery(shopId, kind, status, q, from, to, method, partnerId, page, pageSize), ct));

    [HttpGet("stats")]
    [ProducesResponseType<ApiResponse<CashStatsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Stats(Guid shopId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct) =>
        OkData(await Sender.Send(new CashStatsQuery(shopId, from, to), ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ApiResponse<CashVoucherDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid shopId, Guid id, CancellationToken ct) => OkData(await Sender.Send(new CashVoucherQuery(shopId, id), ct));

    [HttpPost]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(Guid shopId, [FromBody] CashVoucherInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveCashVoucherCommand(shopId, null, body), ct), "Đã lập phiếu.");

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid shopId, Guid id, [FromBody] CashVoucherInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveCashVoucherCommand(shopId, id, body), ct), "Đã lưu phiếu.");

    [HttpDelete("{id:guid}")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid shopId, Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteCashVoucherCommand(shopId, id), ct);
        return OkData<object?>(null, "Đã xoá phiếu.");
    }

    [HttpPost("{id:guid}/approve")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Approve(Guid shopId, Guid id, CancellationToken ct)
    {
        await Sender.Send(new ApproveCashVoucherCommand(shopId, id), ct);
        return OkData<object?>(null, "Đã duyệt phiếu.");
    }

    /// <summary>Huỷ phiếu thu / chi đã duyệt (quyền CASH.CANCEL): ghi bút toán đảo công nợ, giữ phiếu ở trạng thái "Đã huỷ" kèm lý do.</summary>
    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Cancel(Guid shopId, Guid id, [FromBody] CancelCashVoucherRequest body, CancellationToken ct)
    {
        await Sender.Send(new CancelCashVoucherCommand(shopId, id, body.Reason), ct);
        return OkData<object?>(null, "Đã huỷ phiếu.");
    }

    [HttpGet("{id:guid}/print")]
    public async Task<IActionResult> Print(Guid shopId, Guid id, CancellationToken ct) =>
        File(await Sender.Send(new PrintCashVoucherQuery(shopId, id), ct), BookFiles.Pdf, "phieu-thu-chi.pdf");
}

/// <summary>UC22 công nợ, UC26 xuất nhập tồn, UC27 doanh thu nhân viên + đơn cảnh báo.</summary>
[Route("api/seller/shops/{shopId:guid}/books")]
[OwnerGuarded("Kênh Người Bán: mọi truy vấn lọc theo shop mà người gọi là nhân viên (shop_staff), shop của người khác trả 404.")]
public sealed class SellerBookReportsController : ApiControllerBase
{
    [HttpGet("debts")]
    [ProducesResponseType<ApiResponse<DebtSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Debts(Guid shopId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] string? q,
        [FromQuery] DebtSide side = DebtSide.All, [FromQuery] int page = 1, [FromQuery] int pageSize = PagingLimits.DefaultPageSize,
        CancellationToken ct = default) =>
        OkData(await Sender.Send(new DebtSummaryQuery(shopId, from, to, q, side, page, pageSize), ct));

    [HttpGet("debts/export")]
    public async Task<IActionResult> ExportDebts(Guid shopId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] string? q,
        [FromQuery] DebtSide side = DebtSide.All, CancellationToken ct = default) =>
        File(await Sender.Send(new ExportDebtsQuery(new DebtSummaryQuery(shopId, from, to, q, side)), ct), BookFiles.Xlsx, "cong-no.xlsx");

    [HttpGet("debts/stats")]
    [ProducesResponseType<ApiResponse<DebtStatsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DebtStats(Guid shopId, CancellationToken ct) => OkData(await Sender.Send(new DebtStatsQuery(shopId), ct));

    [HttpGet("debts/{partnerId:guid}")]
    [ProducesResponseType<ApiResponse<DebtDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DebtDetail(Guid shopId, Guid partnerId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct) =>
        OkData(await Sender.Send(new DebtDetailQuery(shopId, partnerId, from, to), ct));

    [HttpGet("xnt")]
    [ProducesResponseType<ApiResponse<XntReportDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Xnt(Guid shopId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] XntGrouping grouping = XntGrouping.Total,
        [FromQuery] string? q = null, [FromQuery] int page = 1, [FromQuery] int pageSize = PagingLimits.DefaultPageSize, CancellationToken ct = default) =>
        OkData(await Sender.Send(new XntReportQuery(shopId, from, to, grouping, q, page, pageSize), ct));

    [HttpGet("xnt/export")]
    public async Task<IActionResult> XntExport(Guid shopId, [FromQuery] DateOnly from, [FromQuery] DateOnly to, [FromQuery] XntGrouping grouping = XntGrouping.Total,
        [FromQuery] string? q = null, [FromQuery] ExportFormat format = ExportFormat.Xlsx, CancellationToken ct = default)
    {
        var file = await Sender.Send(new XntExportQuery(shopId, from, to, grouping, q, format), ct);
        return File(file.Content, file.ContentType, file.FileName);
    }

    [HttpGet("staff-revenue")]
    [ProducesResponseType<ApiResponse<StaffRevenueDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StaffRevenue(Guid shopId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] Granularity granularity = Granularity.Day, [FromQuery] Guid? branchId = null, CancellationToken ct = default) =>
        OkData(await Sender.Send(new StaffRevenueQuery(shopId, from, to, granularity, branchId), ct));

    [HttpGet("order-warnings")]
    [ProducesResponseType<ApiResponse<OrderWarningsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> OrderWarnings(Guid shopId, [FromQuery] OrderWarningKind? kind, [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagingLimits.DefaultPageSize, CancellationToken ct = default) =>
        OkData(await Sender.Send(new OrderWarningsQuery(shopId, kind, page, pageSize), ct));
}

public record CancelCashVoucherRequest(string Reason);
