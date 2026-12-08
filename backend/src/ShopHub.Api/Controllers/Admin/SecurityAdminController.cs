using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Features.Admin;
using ShopHub.Application.Security;

namespace ShopHub.Api.Controllers.Admin;

/// <summary>ATTT cấp độ 2: admin address whitelist (2.2) and per-user permissions (UC02).</summary>
[Route("api/admin")]
public sealed class SecurityAdminController : ApiControllerBase
{
    [HttpGet("security/ip-rules")]
    [RequirePermission(Permissions.SecurityManage)]
    [ProducesResponseType<ApiResponse<AdminIpRulesDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> IpRules(CancellationToken ct) => OkData(await Sender.Send(new ListAdminIpRulesQuery(), ct));

    public record IpRuleRequest(string Cidr, string? Note, bool IsActive = true);

    [HttpPost("security/ip-rules")]
    [RequirePermission(Permissions.SecurityManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateIpRule([FromBody] IpRuleRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveAdminIpRuleCommand(null, body.Cidr, body.Note, body.IsActive), ct), "Đã thêm địa chỉ.");

    [HttpPut("security/ip-rules/{id:guid}")]
    [RequirePermission(Permissions.SecurityManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateIpRule(Guid id, [FromBody] IpRuleRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new SaveAdminIpRuleCommand(id, body.Cidr, body.Note, body.IsActive), ct), "Đã lưu địa chỉ.");

    [HttpDelete("security/ip-rules/{id:guid}")]
    [RequirePermission(Permissions.SecurityManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DeleteIpRule(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeleteAdminIpRuleCommand(id), ct);
        return OkData<object?>(null, "Đã xoá địa chỉ.");
    }

    [HttpGet("users/{id:guid}/permissions")]
    [RequirePermission(Permissions.UserView)]
    [ProducesResponseType<ApiResponse<UserPermissionsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UserPermissions(Guid id, CancellationToken ct) =>
        OkData(await Sender.Send(new GetUserPermissionsQuery(id), ct));

    public record UserPermissionsRequest(IReadOnlyList<string> Granted, IReadOnlyList<string> Denied);

    /// <summary>Grant or withdraw single permissions on top of the user's roles. The user signs in again to get them.</summary>
    [HttpPut("users/{id:guid}/permissions")]
    [RequirePermission(Permissions.UserAssignRole)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetUserPermissions(Guid id, [FromBody] UserPermissionsRequest body, CancellationToken ct)
    {
        await Sender.Send(new SetUserPermissionsCommand(id, body.Granted, body.Denied), ct);
        return OkData<object?>(null, "Đã cập nhật quyền riêng của người dùng.");
    }

    // ---------- ATTT 4.4: provider credentials ----------

    /// <summary>Which credentials are set and where (screen or environment) — never their values.</summary>
    [HttpGet("security/secrets")]
    [RequirePermission(Permissions.SecurityManage)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<SecretSettingDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Secrets(CancellationToken ct) => OkData(await Sender.Send(new ListSecretSettingsQuery(), ct));

    public record SecretValueRequest(string Value);

    [HttpPut("security/secrets/{key}")]
    [RequirePermission(Permissions.SecurityManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetSecret(string key, [FromBody] SecretValueRequest body, CancellationToken ct)
    {
        await Sender.Send(new SetSecretSettingCommand(key, body.Value), ct);
        return OkData<object?>(null, "Đã lưu khoá (mã hoá).");
    }

    [HttpDelete("security/secrets/{key}")]
    [RequirePermission(Permissions.SecurityManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ClearSecret(string key, CancellationToken ct)
    {
        await Sender.Send(new ClearSecretSettingCommand(key), ct);
        return OkData<object?>(null, "Đã xoá khoá đã nhập. Hệ thống dùng biến môi trường (nếu có).");
    }

    public record ResetTwoFactorRequest(string Reason);

    /// <summary>Turn off a user's two-step sign-in (lost phone); every session of that user ends.</summary>
    [HttpPost("users/{id:guid}/two-factor/reset")]
    [RequirePermission(Permissions.UserLock)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetTwoFactor(Guid id, [FromBody] ResetTwoFactorRequest body, CancellationToken ct)
    {
        await Sender.Send(new AdminResetTwoFactorCommand(id, body.Reason), ct);
        return OkData<object?>(null, "Đã tắt xác thực 2 lớp của người dùng.");
    }
}
