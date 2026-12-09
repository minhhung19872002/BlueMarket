using MediatR;
using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Crm;
using ShopHub.Application.Security;
using ShopHub.Domain.Sales;

namespace ShopHub.Api.Controllers.Admin;

// D. CRM: UC60 khách hàng, UC61 trạng thái khách hàng, UC62 hạng khách hàng

[Route("api/admin/crm/customers")]
public sealed class CrmCustomersController : ApiControllerBase
{
    private const int MaxFileBytes = 5 * 1024 * 1024;
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet]
    [RequirePermission(Permissions.CrmCustomerView)]
    [ProducesResponseType<ApiResponse<PagedResult<CustomerRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] CustomersQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [PersonalData(PersonalDataUse.Export, "crm_customers")]
    [HttpGet("export")]
    [RequirePermission(Permissions.CrmCustomerView)]
    public async Task<IActionResult> Export([FromQuery] CustomersQuery query, CancellationToken ct) =>
        File(await Sender.Send(new ExportCustomersQuery(query), ct), Xlsx, "khach-hang.xlsx");

    [HttpGet("template")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    public async Task<IActionResult> Template(CancellationToken ct) =>
        File(await Sender.Send(new CustomerTemplateQuery(), ct), Xlsx, "mau-khach-hang.xlsx");

    [HttpPost("import")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    [RequestSizeLimit(MaxFileBytes + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileBytes + 64 * 1024)]
    [ProducesResponseType<ApiResponse<CustomerImportResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Import(IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest(ApiResponse.Fail("Vui lòng chọn tệp Excel.", [new ApiError("file", "Vui lòng chọn tệp Excel.")]));
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var result = await Sender.Send(new ImportCustomersCommand(buffer.ToArray()), ct);
        return OkData(result, $"Đã thêm {result.Created}, cập nhật {result.Updated}; {result.Errors.Select(e => e.Row).Distinct().Count()} dòng lỗi.");
    }

    [HttpPost]
    [RequirePermission(Permissions.CrmCustomerManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] CreateCustomerCommand command, CancellationToken ct) =>
        OkData(await Sender.Send(command, ct), "Đã thêm khách hàng (tài khoản chờ kích hoạt).");

    [HttpPost("rank")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    [ProducesResponseType<ApiResponse<CustomerRankingService.Result>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Rank(CancellationToken ct)
    {
        var result = await Sender.Send(new RankCustomersCommand(), ct);
        return OkData(result, $"Đã xếp hạng {result.Ranked} khách hàng, {result.TierChanged} người đổi hạng.");
    }

    [PersonalData(PersonalDataUse.View, "crm_customers", "userId")]
    [HttpGet("{userId:guid}")]
    [RequirePermission(Permissions.CrmCustomerView)]
    [ProducesResponseType<ApiResponse<CustomerDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Detail(Guid userId, CancellationToken ct) => OkData(await Sender.Send(new CustomerDetailQuery(userId), ct));

    [PersonalData(PersonalDataUse.View, "crm_customers", "userId")]
    [HttpGet("{userId:guid}/orders")]
    [RequirePermission(Permissions.CrmCustomerView)]
    [ProducesResponseType<ApiResponse<PagedResult<CustomerOrderDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Orders(Guid userId, [FromQuery] OrderStatus? status, [FromQuery] int page = 1,
        [FromQuery] int pageSize = PagingLimits.DefaultPageSize, CancellationToken ct = default) =>
        OkData(await Sender.Send(new CustomerOrdersQuery(userId, status, page, pageSize), ct));

    [PersonalData(PersonalDataUse.View, "crm_customers", "userId")]
    [HttpGet("{userId:guid}/vouchers")]
    [RequirePermission(Permissions.CrmCustomerView)]
    [ProducesResponseType<ApiResponse<PagedResult<CustomerVoucherUseDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Vouchers(Guid userId, [FromQuery] int page = 1, [FromQuery] int pageSize = PagingLimits.DefaultPageSize,
        CancellationToken ct = default) =>
        OkData(await Sender.Send(new CustomerVouchersQuery(userId, page, pageSize), ct));

    public record UpdateCustomerBody(Guid? StatusId, string? Note, IReadOnlyList<string>? Tags);

    [HttpPut("{userId:guid}")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    public async Task<IActionResult> Update(Guid userId, [FromBody] UpdateCustomerBody body, CancellationToken ct)
    {
        await Sender.Send(new UpdateCustomerCommand(userId, body.StatusId, body.Note, body.Tags), ct);
        return OkData<object?>(null, "Đã lưu thông tin khách hàng.");
    }
}

[Route("api/admin/crm/statuses")]
public sealed class CrmStatusesController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.CrmCustomerView)]
    [ProducesResponseType<ApiResponse<PagedResult<CustomerStatusDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] CustomerStatusesQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [HttpPost]
    [RequirePermission(Permissions.CrmCustomerManage)]
    public async Task<IActionResult> Create([FromBody] CustomerStatusInput input, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveCustomerStatusCommand(null, input), ct), "Đã thêm trạng thái.");

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    public async Task<IActionResult> Update(Guid id, [FromBody] CustomerStatusInput input, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveCustomerStatusCommand(id, input), ct), "Đã lưu trạng thái.");

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteCustomerStatusCommand(id), ct);
        return OkData<object?>(null, "Đã xoá trạng thái.");
    }
}

[Route("api/admin/crm/tiers")]
public sealed class CrmTiersController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.CrmCustomerView)]
    [ProducesResponseType<ApiResponse<PagedResult<CustomerTierDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] CustomerTiersQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [HttpPost]
    [RequirePermission(Permissions.CrmCustomerManage)]
    public async Task<IActionResult> Create([FromBody] CustomerTierInput input, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveCustomerTierCommand(null, input), ct), "Đã thêm hạng.");

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    public async Task<IActionResult> Update(Guid id, [FromBody] CustomerTierInput input, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveCustomerTierCommand(id, input), ct), "Đã lưu hạng.");

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteCustomerTierCommand(id), ct);
        return OkData<object?>(null, "Đã xoá hạng.");
    }
}

/// <summary>UC63 danh sách chiến dịch.</summary>
[Route("api/admin/crm/campaigns")]
public sealed class CrmCampaignsController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.CrmCustomerView)]
    [ProducesResponseType<ApiResponse<PagedResult<MarketingCampaignRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] MarketingCampaignsQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.CrmCustomerView)]
    [ProducesResponseType<ApiResponse<MarketingCampaignDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) => OkData(await Sender.Send(new MarketingCampaignQuery(id), ct));

    [HttpPost("audience-count")]
    [RequirePermission(Permissions.CrmCustomerView)]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AudienceCount([FromBody] CampaignAudienceDto body, CancellationToken ct) =>
        OkData(await Sender.Send(new CampaignAudienceCountQuery(body), ct));

    [HttpPost]
    [RequirePermission(Permissions.CrmCustomerManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] SaveMarketingCampaignCommand body, CancellationToken ct) =>
        OkData(await Sender.Send(body with { Id = null }, ct), "Đã tạo chiến dịch.");

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] SaveMarketingCampaignCommand body, CancellationToken ct) =>
        OkData(await Sender.Send(body with { Id = id }, ct), "Đã lưu chiến dịch.");

    public record SendBody(DateTimeOffset? At);

    [HttpPost("{id:guid}/send")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    public async Task<IActionResult> Send(Guid id, [FromBody] SendBody body, CancellationToken ct)
    {
        await Sender.Send(new SendMarketingCampaignCommand(id, body.At), ct);
        return OkData<object?>(null, body.At is null ? "Đang gửi chiến dịch." : "Đã hẹn giờ gửi chiến dịch.");
    }

    [HttpPost("{id:guid}/cancel")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken ct)
    {
        await Sender.Send(new CancelMarketingCampaignCommand(id), ct);
        return OkData<object?>(null, "Đã huỷ chiến dịch.");
    }

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.CrmCustomerManage)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteMarketingCampaignCommand(id), ct);
        return OkData<object?>(null, "Đã xoá chiến dịch.");
    }
}
