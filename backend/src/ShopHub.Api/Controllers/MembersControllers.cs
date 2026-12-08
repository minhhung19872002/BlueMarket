using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Members;
using ShopHub.Application.Security;

namespace ShopHub.Api.Controllers;

// UC40: cây tổ chức công đoàn (registration picker), hồ sơ đoàn viên của tôi, quản trị đơn vị / xác minh đoàn viên

[Route("api/union-organizations")]
public sealed class UnionOrganizationsController : ApiControllerBase
{
    /// <summary>Active units under a parent (top level without one), or a search by name / code (max 50).</summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType<ApiResponse<IReadOnlyList<UnionOrganizationDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] Guid? parentId, [FromQuery] string? q, [FromQuery] string? provinceCode, CancellationToken ct) =>
        OkData(await Sender.Send(new UnionOrganizationsQuery(parentId, q, provinceCode), ct));
}

[Route("api/account/union-membership")]
[OwnerGuarded("Hồ sơ đoàn viên của chính người gọi (user id lấy từ token).")]
public sealed class AccountMembershipController : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<ApiResponse<MyMembershipDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken ct) => OkData(await Sender.Send(new MyMembershipQuery(), ct));

    [HttpPut]
    [ProducesResponseType<ApiResponse<MyMembershipDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update([FromBody] MembershipInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new UpdateMyMembershipCommand(body), ct), "Đã cập nhật thông tin đoàn viên.");
}

[Route("api/admin/union-organizations")]
public sealed class AdminUnionOrganizationsController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<PagedResult<UnionAdminRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListUnionOrganizationsQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    public record UnionRequest(string Code, string Name, Domain.Iam.UnionLevel Level, Guid? ParentId, string? ProvinceCode, bool IsActive = true,
        int SortOrder = 0);

    [HttpPost]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] UnionRequest b, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveUnionOrganizationCommand(null, b.Code, b.Name, b.Level, b.ParentId, b.ProvinceCode, b.IsActive, b.SortOrder), ct),
            "Đã thêm đơn vị công đoàn.");

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UnionRequest b, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveUnionOrganizationCommand(id, b.Code, b.Name, b.Level, b.ParentId, b.ProvinceCode, b.IsActive, b.SortOrder), ct),
            "Đã lưu đơn vị công đoàn.");

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteUnionOrganizationCommand(id), ct);
        return OkData<object?>(null, "Đã xoá đơn vị công đoàn.");
    }
}

[Route("api/admin/members")]
public sealed class AdminMembersController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<PagedResult<MemberRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListMembersQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    /// <summary>Xác minh (approve) or từ chối (with a reason) up to 500 members at once.</summary>
    [HttpPost("verify")]
    [RequirePermission(Permissions.MemberManage)]
    [ProducesResponseType<ApiResponse<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Verify([FromBody] VerifyMembersCommand body, CancellationToken ct)
    {
        var n = await Sender.Send(body, ct);
        return OkData(n, body.Approve ? $"Đã xác minh {n} đoàn viên." : $"Đã từ chối {n} đoàn viên.");
    }
}
