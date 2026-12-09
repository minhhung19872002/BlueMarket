using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ShopHub.Api.Common;
using ShopHub.Api.Hosting;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Engage;
using ShopHub.Application.Security;

namespace ShopHub.Api.Controllers;

/// <summary>UC55: the buyer's chat with the platform's customer service.</summary>
[Route("api/support/chat")]
[OwnerGuarded("Hội thoại CSKH của chính người gọi (user id từ token).")]
public sealed class SupportChatController : ApiControllerBase
{
    public record MessageRequest(string Body);

    [HttpGet]
    [ProducesResponseType<ApiResponse<MySupportChatDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Mine(CancellationToken ct) => OkData(await Sender.Send(new MySupportChatQuery(), ct));

    [HttpPost("messages")]
    [EnableRateLimiting(ApiServiceExtensions.ChatRateLimit)]
    [ProducesResponseType<ApiResponse<SupportMessageDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Send([FromBody] MessageRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new SendSupportMessageCommand(body.Body), ct));

    [HttpPost("read")]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Read(CancellationToken ct)
    {
        await Sender.Send(new MarkSupportReadCommand(), ct);
        return OkData<object?>(null);
    }
}

/// <summary>UC55: the operators' inbox (ENGAGE.SUPPORT.CHAT).</summary>
[Route("api/admin/support/conversations")]
public sealed class SupportInboxController : ApiControllerBase
{
    public record ReplyRequest(string Body);
    public record UpdateRequest(bool? Close, bool? AssignToMe);

    [HttpGet]
    [RequirePermission(Permissions.SupportChat)]
    [ProducesResponseType<ApiResponse<PagedResult<SupportConversationRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] SupportInboxQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [PersonalData(PersonalDataUse.View, "support_conversations", "id")]
    [HttpGet("{id:guid}/messages")]
    [RequirePermission(Permissions.SupportChat)]
    [ProducesResponseType<ApiResponse<IReadOnlyList<SupportMessageDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Messages(Guid id, CancellationToken ct) => OkData(await Sender.Send(new SupportConversationMessagesQuery(id), ct));

    [HttpPost("{id:guid}/messages")]
    [RequirePermission(Permissions.SupportChat)]
    [ProducesResponseType<ApiResponse<SupportMessageDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reply(Guid id, [FromBody] ReplyRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new ReplySupportCommand(id, body.Body), ct));

    [HttpPost("{id:guid}")]
    [RequirePermission(Permissions.SupportChat)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateRequest body, CancellationToken ct)
    {
        await Sender.Send(new UpdateSupportConversationCommand(id, body.Close, body.AssignToMe), ct);
        return OkData<object?>(null, body.Close == true ? "Đã đóng hội thoại." : "Đã cập nhật.");
    }
}
