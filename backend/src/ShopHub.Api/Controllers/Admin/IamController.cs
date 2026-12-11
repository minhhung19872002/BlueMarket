using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Admin;
using ShopHub.Application.Security;

namespace ShopHub.Api.Controllers.Admin;

[Route("api/admin")]
public sealed class IamController : ApiControllerBase
{
    [HttpGet("permissions")]
    [RequirePermission(Permissions.RoleView)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<PermissionDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Permissions_(CancellationToken ct) => OkData(await Sender.Send(new ListPermissionsQuery(), ct));

    [HttpGet("roles")]
    [RequirePermission(Permissions.RoleView)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<RoleDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Roles([FromQuery] string? q, CancellationToken ct) => OkData(await Sender.Send(new ListRolesQuery(q), ct));

    public record RoleRequest(string Code, string Name, string Description, IReadOnlyList<string> Permissions);

    [HttpPost("roles")]
    [RequirePermission(Permissions.RoleManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateRole([FromBody] RoleRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveRoleCommand(null, body.Code, body.Name, body.Description, body.Permissions), ct), "Đã tạo vai trò.");

    [HttpPut("roles/{id:guid}")]
    [RequirePermission(Permissions.RoleManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateRole(Guid id, [FromBody] RoleRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveRoleCommand(id, body.Code, body.Name, body.Description, body.Permissions), ct), "Đã lưu vai trò.");

    [HttpDelete("roles/{id:guid}")]
    [RequirePermission(Permissions.RoleManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteRole(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteRoleCommand(id), ct);
        return OkData<object?>(null, "Đã xoá vai trò.");
    }

    [HttpGet("users")]
    [RequirePermission(Permissions.UserView)]
    [ProducesResponseType<ApiResponse<PagedResult<AdminUserDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Users([FromQuery] ListUsersQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    /// <summary>UC03: a staff account with its roles and a temporary password (changed at first sign-in), sent by e-mail / SMS.</summary>
    [HttpPost("users/staff")]
    [RequirePermission(Permissions.UserAssignRole)]
    [ProducesResponseType<ApiResponse<CreateStaffResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateStaff([FromBody] CreateStaffCommand body, CancellationToken ct) =>
        OkData(await Sender.Send(body, ct), "Đã tạo tài khoản nhân viên.");

    public record StaffProfileRequest(string? Department, string? Position);

    [HttpPut("users/{id:guid}/staff-profile")]
    [RequirePermission(Permissions.UserAssignRole)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateStaffProfile(Guid id, [FromBody] StaffProfileRequest body, CancellationToken ct)
    {
        await Sender.Send(new UpdateStaffProfileCommand(id, body.Department, body.Position), ct);
        return OkData<object?>(null, "Đã cập nhật thông tin công việc.");
    }

    public record StaffRequest(string FullName, string? Phone, string? Email, string? Username, string? Department, string? Position);

    /// <summary>UC03 "Sửa": name, contact, sign-in name and work details of a staff account.</summary>
    [HttpPut("users/{id:guid}/staff")]
    [RequirePermission(Permissions.UserAssignRole)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateStaff(Guid id, [FromBody] StaffRequest body, CancellationToken ct)
    {
        await Sender.Send(new UpdateStaffCommand(id, body.FullName, body.Phone, body.Email, body.Username, body.Department, body.Position), ct);
        return OkData<object?>(null, "Đã cập nhật thông tin nhân viên.");
    }

    /// <summary>UC03 "Xoá": soft delete of a staff account; refused while business is still attached to it.</summary>
    [HttpDelete("users/{id:guid}")]
    [RequirePermission(Permissions.UserAssignRole)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteStaff(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteStaffCommand(id), ct);
        return OkData<object?>(null, "Đã xoá tài khoản nhân viên.");
    }

    public record UserRolesRequest(IReadOnlyList<Guid> RoleIds);

    [HttpPut("users/{id:guid}/roles")]
    [RequirePermission(Permissions.UserAssignRole)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetRoles(Guid id, [FromBody] UserRolesRequest body, CancellationToken ct)
    {
        await Sender.Send(new SetUserRolesCommand(id, body.RoleIds), ct);
        return OkData<object?>(null, "Đã cập nhật vai trò.");
    }

    public record LockRequest(string Reason);

    /// <summary>Lock an account. Its open sessions stop working on the very next request.</summary>
    [HttpPost("users/{id:guid}/lock")]
    [RequirePermission(Permissions.UserLock)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Lock(Guid id, [FromBody] LockRequest body, CancellationToken ct)
    {
        await Sender.Send(new LockUserCommand(id, body.Reason), ct);
        return OkData<object?>(null, "Đã khoá tài khoản.");
    }

    [HttpPost("users/{id:guid}/unlock")]
    [RequirePermission(Permissions.UserLock)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Unlock(Guid id, CancellationToken ct)
    {
        await Sender.Send(new UnlockUserCommand(id), ct);
        return OkData<object?>(null, "Đã mở khoá tài khoản.");
    }
}
