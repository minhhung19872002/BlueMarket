using Microsoft.AspNetCore.Mvc;
using ShopHub.Api.Common;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Admin;
using ShopHub.Application.Security;
using ShopHub.Domain.Iam;

namespace ShopHub.Api.Controllers.Admin;

// HSMT 3.1: the operator runs the platform without reaching TLĐ's data; TLĐ watches through the logs.

/// <summary>"Nhật ký hệ thống" — database and server logs from Loki (the software log tab uses /api/admin/audit-logs).</summary>
[Route("api/admin/system-logs")]
public sealed class SystemLogsController : ApiControllerBase
{
    /// <summary>
    /// Search one log source by time range, user, level and keyword. The LogQL is built by the server from these filters
    /// (shown back in <c>query</c>); at most 7 days and 1000 lines per search. Every search is journaled.
    /// </summary>
    [HttpGet("{source}")]
    [RequirePermission(Permissions.SystemLogView)]
    [ProducesResponseType<ApiResponse<SystemLogResultDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Search(SystemLogSource source, [FromQuery] DateTimeOffset? from, [FromQuery] DateTimeOffset? to,
        [FromQuery] string? user, [FromQuery] SystemLogLevel? level, [FromQuery] string? keyword, [FromQuery] int limit = SystemLogLimits.DefaultLines,
        CancellationToken ct = default) =>
        OkData(await Sender.Send(new SearchSystemLogQuery(source, from, to, user, level, keyword, limit), ct));
}

/// <summary>Truy cập khẩn cấp (break-glass): TECH_OPS asks with a reason and a duration (≤ 4 h), TLĐ approves, it ends by itself.</summary>
[Route("api/admin/break-glass")]
public sealed class BreakGlassController : ApiControllerBase
{
    public record RequestBody(string Reason, IReadOnlyList<string> Permissions, int Minutes);

    public record DecisionBody(string? Note);

    [HttpGet("permissions")]
    [RequirePermission(Permissions.BreakGlassRequest)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<BreakGlassPermissionDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Grantable(CancellationToken ct) => OkData(await Sender.Send(new BreakGlassGrantableQuery(), ct));

    [HttpGet("mine")]
    [RequirePermission(Permissions.BreakGlassRequest)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<BreakGlassRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Mine(CancellationToken ct) => OkData(await Sender.Send(new MyBreakGlassQuery(), ct));

    [HttpPost]
    [RequirePermission(Permissions.BreakGlassRequest)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create([FromBody] RequestBody body, CancellationToken ct) =>
        OkData(await Sender.Send(new RequestBreakGlassCommand(body.Reason, body.Permissions ?? [], body.Minutes), ct),
            "Đã gửi yêu cầu, chờ cán bộ TLĐ duyệt.");

    [HttpGet]
    [RequirePermission(Permissions.BreakGlassApprove)]
    [ProducesResponseType<ApiResponse<PagedResult<BreakGlassRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] ListBreakGlassQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [HttpPost("{id:guid}/approve")]
    [RequirePermission(Permissions.BreakGlassApprove)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public Task<IActionResult> Approve(Guid id, [FromBody] DecisionBody? body, CancellationToken ct) =>
        Decide(id, BreakGlassDecision.Approve, body, "Đã duyệt, quyền tạm có hiệu lực ngay.", ct);

    [HttpPost("{id:guid}/reject")]
    [RequirePermission(Permissions.BreakGlassApprove)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public Task<IActionResult> Reject(Guid id, [FromBody] DecisionBody? body, CancellationToken ct) =>
        Decide(id, BreakGlassDecision.Reject, body, "Đã từ chối yêu cầu.", ct);

    [HttpPost("{id:guid}/revoke")]
    [RequirePermission(Permissions.BreakGlassApprove)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public Task<IActionResult> Revoke(Guid id, [FromBody] DecisionBody? body, CancellationToken ct) =>
        Decide(id, BreakGlassDecision.Revoke, body, "Đã thu hồi quyền tạm.", ct);

    private async Task<IActionResult> Decide(Guid id, BreakGlassDecision decision, DecisionBody? body, string message, CancellationToken ct)
    {
        await Sender.Send(new DecideBreakGlassCommand(id, decision, body?.Note), ct);
        return OkData<object?>(null, message);
    }
}
