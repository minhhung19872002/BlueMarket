using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ShopHub.Api.Common;
using ShopHub.Api.Hosting;
using ShopHub.Api.Security;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Content;
using ShopHub.Application.Security;
using ShopHub.Domain.Content;

namespace ShopHub.Api.Controllers;

/// <summary>UC36–UC38, UC19 on the market: news, product articles, featured / banner posts, footer pages, comments.</summary>
[Route("api/posts")]
public sealed class PostsController : ApiControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType<ApiResponse<PagedResult<PostCardDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] PublicPostsQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [HttpGet("footer")]
    [AllowAnonymous]
    [ProducesResponseType<ApiResponse<IReadOnlyList<FooterPostDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Footer(CancellationToken ct) => OkData(await Sender.Send(new FooterPostsQuery(), ct));

    [HttpGet("{slug}")]
    [AllowAnonymous]
    [ProducesResponseType<ApiResponse<PostDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Detail(string slug, CancellationToken ct) => OkData(await Sender.Send(new PostBySlugQuery(slug), ct));

    [HttpPost("{id:guid}/views")]
    [AllowAnonymous]
    [EnableRateLimiting(ApiServiceExtensions.SearchRateLimit)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> View(Guid id, CancellationToken ct)
    {
        await Sender.Send(new RecordPostViewCommand(id), ct);
        return OkData<object?>(null);
    }

    [HttpGet("{id:guid}/comments")]
    [AllowAnonymous]
    [ProducesResponseType<ApiResponse<PagedResult<PostCommentDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Comments(Guid id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        OkData(await Sender.Send(new PostCommentsQuery(id, page, pageSize), ct));

    public record CommentRequest(string Body);

    [HttpPost("{id:guid}/comments")]
    [OwnerGuarded("Bình luận được ghi dưới tên chính người gọi (user id từ token).")]
    [EnableRateLimiting(ApiServiceExtensions.ChatRateLimit)]
    [ProducesResponseType<ApiResponse<PostCommentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Comment(Guid id, [FromBody] CommentRequest body, CancellationToken ct) =>
        OkData(await Sender.Send(new AddPostCommentCommand(id, body.Body), ct), "Đã gửi bình luận.");
}

/// <summary>UC17–UC19 for the platform (QTHT / TLĐ): news, product articles, footer pages; comment moderation (UC36).</summary>
[Route("api/admin/posts")]
public sealed class PostsAdminController : ApiControllerBase
{
    [HttpGet]
    [RequirePermission(Permissions.ContentManage)]
    [ProducesResponseType<ApiResponse<PagedResult<PostAdminRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] AdminPostsQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.ContentManage)]
    [ProducesResponseType<ApiResponse<PostEditDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct) => OkData(await Sender.Send(new GetPostQuery(id), ct));

    [HttpPost]
    [RequirePermission(Permissions.ContentManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create([FromBody] PostInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SavePostCommand(null, body), ct), "Đã tạo bài viết.");

    [HttpPut("{id:guid}")]
    [RequirePermission(Permissions.ContentManage)]
    [ProducesResponseType<ApiResponse<Guid>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(Guid id, [FromBody] PostInput body, CancellationToken ct) =>
        OkData(await Sender.Send(new SavePostCommand(id, body), ct), "Đã lưu bài viết.");

    [HttpDelete("{id:guid}")]
    [RequirePermission(Permissions.ContentManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await Sender.Send(new DeletePostCommand(id), ct);
        return OkData<object?>(null, "Đã xoá bài viết.");
    }

    [HttpGet("comments")]
    [RequirePermission(Permissions.ContentManage)]
    [ProducesResponseType<ApiResponse<PagedResult<CommentAdminRowDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Comments([FromQuery] AdminCommentsQuery query, CancellationToken ct) => OkData(await Sender.Send(query, ct));

    public record ModerateRequest(bool? Hidden, bool Delete = false);

    [HttpPost("comments/{id:guid}")]
    [RequirePermission(Permissions.ContentManage)]
    [ProducesResponseType<ApiResponse<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Moderate(Guid id, [FromBody] ModerateRequest body, CancellationToken ct)
    {
        await Sender.Send(new ModerateCommentCommand(id, body.Hidden, body.Delete), ct);
        return OkData<object?>(null, body.Delete ? "Đã xoá bình luận." : body.Hidden == true ? "Đã ẩn bình luận." : "Đã hiện bình luận.");
    }
}
