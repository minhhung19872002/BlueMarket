using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Seller;
using ShopHub.Domain.Shops;

namespace ShopHub.Api.Controllers;

/// <summary>UC10 Danh mục khách hàng / nhà cung cấp of a shop.</summary>
[Route("api/seller/shops/{shopId:guid}/partners")]
[OwnerGuarded("Kênh Người Bán: mọi truy vấn lọc theo shop mà người gọi là nhân viên (shop_staff), shop của người khác trả 404.")]
public sealed class SellerPartnersController : ApiControllerBase
{
    private const int MaxFileBytes = 5 * 1024 * 1024;
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet]
    [ProducesResponseType<ApiResponse<PagedResult<PartnerRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid shopId, [FromQuery] string? keyword, [FromQuery] PartnerType? type, [FromQuery] bool? isActive,
        [FromQuery] string? group, [FromQuery] string? sort, [FromQuery] int page = 1, [FromQuery] int pageSize = PagingLimits.DefaultPageSize,
        CancellationToken ct = default) =>
        OkData(await Sender.Send(new ListPartnersQuery(shopId, keyword, type, isActive, group, page, pageSize, sort), ct));

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ApiResponse<PartnerDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid shopId, Guid id, CancellationToken ct) => OkData(await Sender.Send(new GetPartnerQuery(shopId, id), ct));

    [HttpPost]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(Guid shopId, [FromBody] PartnerInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SavePartnerCommand(shopId, null, body), ct), "Đã thêm đối tác.");

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid shopId, Guid id, [FromBody] PartnerInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SavePartnerCommand(shopId, id, body), ct), "Đã lưu đối tác.");

    public record IdsRequest(IReadOnlyList<Guid> Ids);
    public record StatusRequest(IReadOnlyList<Guid> Ids, bool IsActive);

    [HttpPost("status")]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetStatus(Guid shopId, [FromBody] StatusRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new SetPartnersActiveCommand(shopId, body.Ids ?? [], body.IsActive), ct), "Đã đổi trạng thái.");

    [HttpPost("delete")]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid shopId, [FromBody] IdsRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new DeletePartnersCommand(shopId, body.Ids ?? []), ct), "Đã xoá.");

    [HttpPost("{id:guid}/addresses")]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AddAddress(Guid shopId, Guid id, [FromBody] PartnerAddressInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SavePartnerAddressCommand(shopId, id, null, body), ct), "Đã thêm địa chỉ.");

    [HttpPut("{id:guid}/addresses/{addressId:guid}")]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateAddress(Guid shopId, Guid id, Guid addressId, [FromBody] PartnerAddressInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SavePartnerAddressCommand(shopId, id, addressId, body), ct), "Đã lưu địa chỉ.");

    [HttpPost("{id:guid}/addresses/{addressId:guid}/default")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DefaultAddress(Guid shopId, Guid id, Guid addressId, CancellationToken ct)
    {
        await Sender.Send(new SetDefaultPartnerAddressCommand(shopId, id, addressId), ct);
        return OkData<object?>(null, "Đã đặt làm địa chỉ mặc định.");
    }

    [HttpDelete("{id:guid}/addresses/{addressId:guid}")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteAddress(Guid shopId, Guid id, Guid addressId, CancellationToken ct)
    {
        await Sender.Send(new DeletePartnerAddressCommand(shopId, id, addressId), ct);
        return OkData<object?>(null, "Đã xoá địa chỉ.");
    }

    [HttpGet("template")]
    public async Task<IActionResult> Template(Guid shopId, CancellationToken ct) =>
        File(await Sender.Send(new PartnerTemplateQuery(shopId), ct), Xlsx, "mau-khach-hang-nha-cung-cap.xlsx");

    [HttpPost("import")]
    [RequestSizeLimit(MaxFileBytes + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileBytes + 64 * 1024)]
    [ProducesResponseType<ApiResponse<PartnerImportResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Import(Guid shopId, IFormFile? file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest(ApiResponse.Fail("Vui lòng chọn tệp Excel.", [new ApiError("file", "Vui lòng chọn tệp Excel.")]));
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var result = await Sender.Send(new ImportPartnersCommand(shopId, buffer.ToArray()), ct);
        return OkData(result, $"Đã thêm {result.Created}, cập nhật {result.Updated}; {result.Errors.Select(e => e.Row).Distinct().Count()} dòng lỗi.");
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(Guid shopId, [FromQuery] string? keyword, [FromQuery] PartnerType? type, [FromQuery] bool? isActive,
        [FromQuery] string? group, CancellationToken ct) =>
        File(await Sender.Send(new ExportPartnersQuery(shopId, keyword, type, isActive, group), ct), Xlsx, "khach-hang-nha-cung-cap.xlsx");
}
