using MediatR;
using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Features.Admin;
using ShopHub.Application.Features.Seller;
using ShopHub.Application.Security;
using ShopHub.Domain.Catalog;

namespace ShopHub.Api.Controllers.Admin;

/// <summary>The platform's shared colour / size / unit / shelf lists that shops copy from — {kind} = color | size | unit | shelf.</summary>
[Route("api/admin/master/{kind}")]
public sealed class SystemMasterDataController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.CategoryManage)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<SystemMasterItemDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(MasterDataKind kind, [FromQuery] string? keyword, CancellationToken ct) =>
        OkData(await Sender.Send(new ListSystemMasterItemsQuery(kind, keyword), ct));

    [HttpPost]
    [RequirePermission(Permissions.CategoryManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(MasterDataKind kind, [FromBody] MasterItemInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveSystemMasterItemCommand(kind, null, body), ct), "Đã thêm.");

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.CategoryManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(MasterDataKind kind, Guid id, [FromBody] MasterItemInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveSystemMasterItemCommand(kind, id, body), ct), "Đã lưu.");

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.CategoryManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(MasterDataKind kind, Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteSystemMasterItemCommand(kind, id), ct);
        return OkData<object?>(null, "Đã xoá.");
    }
}
