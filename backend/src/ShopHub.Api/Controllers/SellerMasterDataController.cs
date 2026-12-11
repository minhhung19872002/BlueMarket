using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Seller;
using ShopHub.Domain.Catalog;

namespace ShopHub.Api.Controllers;

/// <summary>UC13 màu / UC14 đơn vị tính / UC15 kệ hàng / UC16 size of a shop — {kind} = color | size | unit | shelf.</summary>
[Route("api/seller/shops/{shopId:guid}/master/{kind}")]
[OwnerGuarded("Kênh Người Bán: mọi truy vấn lọc theo shop mà người gọi là nhân viên (shop_staff), shop của người khác trả 404.")]
public sealed class SellerMasterDataController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiResponse<PagedResult<MasterItemDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(Guid shopId, MasterDataKind kind, [FromQuery] string? keyword, [FromQuery] bool? isActive,
        [FromQuery] int page = 1, [FromQuery] int pageSize = PagingLimits.DefaultPageSize, CancellationToken ct = default) =>
        OkData(await Sender.Send(new ListShopMasterItemsQuery(shopId, kind, keyword, isActive, page, pageSize), ct));

    [HttpPost]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(Guid shopId, MasterDataKind kind, [FromBody] MasterItemInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveShopMasterItemCommand(shopId, kind, null, body), ct), "Đã thêm.");

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid shopId, MasterDataKind kind, Guid id, [FromBody] MasterItemInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveShopMasterItemCommand(shopId, kind, id, body), ct), "Đã lưu.");

    public record IdsRequest(IReadOnlyList<Guid> Ids);

    /// <summary>Shelves (UC15) are copied into the shop's branch <c>WarehouseId</c>.</summary>
    public record FromSystemRequest(IReadOnlyList<Guid> Ids, Guid? WarehouseId = null);
    public record StatusRequest(IReadOnlyList<Guid> Ids, bool IsActive);

    [HttpPost("status")]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetStatus(Guid shopId, MasterDataKind kind, [FromBody] StatusRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new SetShopMasterItemsActiveCommand(shopId, kind, body.Ids, body.IsActive), ct), "Đã đổi trạng thái.");

    [HttpPost("delete")]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid shopId, MasterDataKind kind, [FromBody] IdsRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new DeleteShopMasterItemsCommand(shopId, kind, body.Ids), ct), "Đã xoá.");

    /// <summary>The platform list to pick from ("Thêm mới từ dữ liệu có sẵn của hệ thống").</summary>
    [HttpGet("system")]
    [ProducesResponseType<ApiResponse<IReadOnlyList<SystemMasterItemDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> System(Guid shopId, MasterDataKind kind, [FromQuery] string? keyword, CancellationToken ct) =>
        OkData(await Sender.Send(new ListSystemMasterItemsForShopQuery(shopId, kind, keyword), ct));

    [HttpPost("from-system")]
    [ProducesResponseType<ApiResponse<ImportSystemMasterItemsResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> FromSystem(Guid shopId, MasterDataKind kind, [FromBody] FromSystemRequest body, CancellationToken ct)
    {
        var result = await Sender.Send(new ImportSystemMasterItemsCommand(shopId, kind, body.Ids, body.WarehouseId), ct);
        return OkData(result, result.Skipped > 0 ? $"Đã thêm {result.Added} mục, bỏ qua {result.Skipped} mục đã có." : $"Đã thêm {result.Added} mục.");
    }
}
