using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Gift;
using ShopHub.Application.Security;
using ShopHub.Domain.Gift;

namespace ShopHub.Api.Controllers;

// SPEC 7.1 phiếu quà tặng Công đoàn: kho phiếu của đoàn viên (UC43), OTP trước khi thanh toán, quản trị đợt phát hành,
// đối soát với cửa hàng và báo cáo; UC53 cán bộ công đoàn mua hộ, nhận hộ.

[Route("api/account/gift-vouchers")]
[OwnerGuarded("Phiếu quà tặng của chính người gọi (lọc theo user id); OTP gửi tới SĐT của chủ phiếu, mua hộ kiểm tra phạm vi đơn vị công đoàn.")]
public sealed class MyGiftVouchersController : ApiControllerBase
{
    public record OtpRequest(Guid? ForMemberId);
    public record VerifyRequest(Guid? ForMemberId, string Code);

    [HttpGet]
    [ProducesResponseType<ApiResponse<MyGiftVouchersDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct) => OkData(await Sender.Send(new MyGiftVouchersQuery(), ct));

    /// <summary>M62: one voucher of the caller with its usage history.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<ApiResponse<MyGiftVoucherDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) => OkData(await Sender.Send(new MyGiftVoucherQuery(id), ct));

    [HttpGet("{id:guid}/history")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<GiftTransactionDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> History(Guid id, CancellationToken ct) => OkData(await Sender.Send(new GiftVoucherHistoryQuery(id), ct));

    /// <summary>Sends the OTP to the voucher owner's phone (the member's own, or the member an officer buys for).</summary>
    [HttpPost("otp")]
    [ProducesResponseType<ApiResponse<GiftOtpSentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SendOtp([FromBody] OtpRequest body, CancellationToken ct)
    {
        var sent = await Sender.Send(new SendGiftOtpCommand(body.ForMemberId), ct);
        return OkData(sent, $"Đã gửi mã xác thực tới số {sent.MaskedPhone}.");
    }

    /// <summary>Checks the code and returns the one-time ticket to send with the order (PlaceRequest.GiftTicket).</summary>
    [HttpPost("otp/verify")]
    [ProducesResponseType<ApiResponse<GiftTicketDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> VerifyOtp([FromBody] VerifyRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new VerifyGiftOtpCommand(body.ForMemberId, body.Code), ct));
}

[Route("api/union")]
[OwnerGuarded("Cán bộ công đoàn: chỉ đoàn viên thuộc đơn vị mình và đơn vị cấp dưới (UnionScope); đơn mua hộ lọc theo người đặt.")]
public sealed class UnionOfficerController : ApiControllerBase
{
    [HttpGet("me")]
    [ProducesResponseType<ApiResponse<UnionOfficerInfoDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken ct) => OkData(await Sender.Send(new UnionOfficerInfoQuery(), ct));

    [HttpGet("members")]
    [ProducesResponseType<ApiResponse<PagedResult<UnionMemberDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Members([FromQuery] UnionMembersQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [HttpGet("members/{memberId:guid}/addresses")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<UnionMemberAddressDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Addresses(Guid memberId, CancellationToken ct) => OkData(await Sender.Send(new UnionMemberAddressesQuery(memberId), ct));

    [HttpGet("members/{memberId:guid}/gift-vouchers")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<MyGiftVoucherDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GiftVouchers(Guid memberId, CancellationToken ct) =>
        OkData(await Sender.Send(new UnionMemberGiftVouchersQuery(memberId), ct));

    [HttpGet("orders")]
    [ProducesResponseType<ApiResponse<PagedResult<ProxyOrderDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Orders([FromQuery] ProxyOrdersQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));
}

[Route("api/admin/gift")]
public sealed class AdminGiftController : ApiControllerBase
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    public record RevokeRequest(string Reason);
    public record PeriodRequest(DateOnly From, DateOnly To);
    public record PaidRequest(string Reference);

    [HttpGet("batches")]
    [RequirePermission(Permissions.GiftView)]
    [ProducesResponseType<ApiResponse<PagedResult<GiftBatchRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Batches([FromQuery] GiftBatchListQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [PersonalData(PersonalDataUse.View, "gift_voucher_batches", "id")]
    [HttpGet("batches/{id:guid}")]
    [RequirePermission(Permissions.GiftView)]
    [ProducesResponseType<ApiResponse<GiftBatchDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Batch(Guid id, CancellationToken ct) => OkData(await Sender.Send(new GiftBatchGetQuery(id), ct));

    [HttpPost("batches")]
    [RequirePermission(Permissions.GiftManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] SaveGiftBatchCommand body, CancellationToken ct) =>
        OkData(await Sender.Send(body with { Id = null }, ct), "Đã tạo đợt phát hành.");

    [HttpPut("batches/{id:guid}")]
    [RequirePermission(Permissions.GiftManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] SaveGiftBatchCommand body, CancellationToken ct) =>
        OkData(await Sender.Send(body with { Id = id }, ct), "Đã lưu đợt phát hành.");

    [HttpDelete("batches/{id:guid}")]
    [RequirePermission(Permissions.GiftManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteGiftBatchCommand(id), ct);
        return OkData<object?>(null, "Đã xoá đợt phát hành.");
    }

    [HttpPost("batches/{id:guid}/issue")]
    [RequirePermission(Permissions.GiftManage)]
    [ProducesResponseType<ApiResponse<GiftIssueResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Issue(Guid id, [FromBody] IssueGiftBatchCommand body, CancellationToken ct)
    {
        var result = await Sender.Send(body with { BatchId = id }, ct);
        return OkData(result, $"Đã phát hành {result.Issued:N0} phiếu quà tặng.");
    }

    [HttpPost("batches/{id:guid}/revoke")]
    [RequirePermission(Permissions.GiftManage)]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RevokeBatch(Guid id, [FromBody] RevokeRequest body, CancellationToken ct)
    {
        var n = await Sender.Send(new RevokeGiftBatchCommand(id, body.Reason), ct);
        return OkData(n, $"Đã thu hồi đợt phát hành ({n:N0} phiếu).");
    }

    [HttpGet("vouchers")]
    [RequirePermission(Permissions.GiftView)]
    [ProducesResponseType<ApiResponse<PagedResult<GiftVoucherRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Vouchers([FromQuery] GiftVoucherListQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [PersonalData(PersonalDataUse.View, "gift_vouchers", "id")]
    [HttpGet("vouchers/{id:guid}/history")]
    [RequirePermission(Permissions.GiftView)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<GiftTransactionDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> VoucherHistory(Guid id, CancellationToken ct) => OkData(await Sender.Send(new AdminGiftVoucherHistoryQuery(id), ct));

    [HttpPost("vouchers/{id:guid}/revoke")]
    [RequirePermission(Permissions.GiftManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RevokeVoucher(Guid id, CancellationToken ct)
    {
        await Sender.Send(new RevokeGiftVoucherCommand(id), ct);
        return OkData<object?>(null, "Đã thu hồi phiếu quà tặng.");
    }

    [HttpGet("shops")]
    [RequirePermission(Permissions.GiftView)]
    [ProducesResponseType<ApiResponse<GiftShopReportDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ShopReport([FromQuery] GiftShopReportQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [PersonalData(PersonalDataUse.Export, "gift_shop_usage")]
    [HttpGet("shops/export")]
    [RequirePermission(Permissions.GiftView)]
    public async Task<IActionResult> ShopReportExport([FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct) =>
        File(await Sender.Send(new ExportGiftShopReportQuery(from, to), ct), Xlsx, $"doi-soat-phieu-qua-tang-{from:yyyyMMdd}-{to:yyyyMMdd}.xlsx");

    [HttpGet("settlements")]
    [RequirePermission(Permissions.GiftView)]
    [ProducesResponseType<ApiResponse<PagedResult<GiftSettlementDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Settlements([FromQuery] GiftSettlementListQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [HttpPost("settlements")]
    [RequirePermission(Permissions.GiftManage)]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateSettlements([FromBody] PeriodRequest body, CancellationToken ct)
    {
        var n = await Sender.Send(new CreateGiftSettlementsCommand(body.From, body.To), ct);
        return OkData(n, $"Đã lập {n} kỳ đối soát.");
    }

    [HttpPost("settlements/{id:guid}/paid")]
    [RequirePermission(Permissions.GiftManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> MarkPaid(Guid id, [FromBody] PaidRequest body, CancellationToken ct)
    {
        await Sender.Send(new MarkGiftSettlementPaidCommand(id, body.Reference), ct);
        return OkData<object?>(null, "Đã đánh dấu thanh toán.");
    }

    [HttpGet("stats")]
    [RequirePermission(Permissions.GiftView)]
    [ProducesResponseType<ApiResponse<GiftStatsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Stats([FromQuery] GiftStatsQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    /// <summary>UC53: chỉ định / bỏ chỉ định cán bộ công đoàn (mua hộ cho đoàn viên đơn vị mình).</summary>
    [HttpPost("union-officers/{userId:guid}")]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetOfficer(Guid userId, [FromQuery] bool value, CancellationToken ct)
    {
        await Sender.Send(new SetUnionOfficerCommand(userId, value), ct);
        return OkData<object?>(null, value ? "Đã chỉ định cán bộ công đoàn." : "Đã bỏ chỉ định cán bộ công đoàn.");
    }
}
