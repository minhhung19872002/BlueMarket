using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Account;
using ShopHub.Application.Features.Storefront;
using ShopHub.Domain.Common;
using ShopHub.Domain.Content;

namespace ShopHub.Application.Features.Content;

// Bản tin: UC17–UC19 (writing, platform side here) and UC36–UC38 (reading, commenting on the market)

public record PostCardDto(Guid Id, PostKind Kind, string Slug, string Title, string? CoverUrl, string? Summary, string? AuthorName,
    string? Category, DateTimeOffset? PublishedAt, long ViewCount, int CommentCount, bool IsFeatured, Guid? ShopId, string? ShopName);

public record PostDetailDto(PostCardDto Post, string ContentHtml, IReadOnlyList<string> Tags, IReadOnlyList<ProductCardDto> Products,
    string? MetaTitle, string? MetaDescription, bool CommentsEnabled);

public record PostCommentDto(Guid Id, string UserName, string? AvatarUrl, string Body, DateTimeOffset CreatedAt);

internal static class PostViews
{
    public static IQueryable<Post> Live(IApplicationDbContext db, DateTimeOffset now) =>
        db.Posts.AsNoTracking().Where(p => p.Status == PostStatus.Published || (p.Status == PostStatus.Scheduled && p.PublishAt <= now));

    public static System.Linq.Expressions.Expression<Func<Post, PostCardDto>> Card(IApplicationDbContext db) => p =>
        new PostCardDto(p.Id, p.Kind, p.Slug, p.Title, p.CoverUrl, p.Summary, p.AuthorName, p.Category, p.PublishAt, p.ViewCount, p.CommentCount,
            p.IsFeatured, p.ShopId, db.Shops.Where(s => s.Id == p.ShopId).Select(s => s.Name).FirstOrDefault());
}

// ---------- market (anonymous) ----------

/// <summary>Kind null = news and product articles together (footer pages are listed by <see cref="FooterPostsQuery"/>).</summary>
public record PublicPostsQuery(PostKind? Kind = null, bool? Featured = null, bool? Banner = null, string? Q = null, Guid? ShopId = null,
    string? Tag = null, int Page = 1, int PageSize = 12, string? Category = null) : IRequest<PagedResult<PostCardDto>>, IPagedRequest;

public sealed class PublicPostsValidator : AbstractValidator<PublicPostsQuery>
{
    public PublicPostsValidator()
    {
        this.ApplyPagingRules();
        RuleFor(x => x.Category).MaximumLength(100).WithMessage("Chuyên mục tối đa 100 ký tự.");
    }
}

/// <summary>UC36: a post category (free text set when writing) with how many live posts it holds.</summary>
public record PostCategoryDto(string Name, int Count);

/// <summary>Categories of the live news / product articles (footer pages excluded), most used first.</summary>
public record PostCategoriesQuery(PostKind? Kind = null) : IRequest<IReadOnlyList<PostCategoryDto>>;

public sealed class PostCategoriesHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<PostCategoriesQuery, IReadOnlyList<PostCategoryDto>>
{
    public async Task<IReadOnlyList<PostCategoryDto>> Handle(PostCategoriesQuery request, CancellationToken ct)
    {
        var q = PostViews.Live(db, clock.UtcNow);
        q = request.Kind is { } kind ? q.Where(p => p.Kind == kind) : q.Where(p => p.Kind != PostKind.Footer);
        var rows = await q.Where(p => p.Category != null).GroupBy(p => p.Category!)
            .Select(g => new { Name = g.Key, Count = g.Count() }).OrderByDescending(c => c.Count).ThenBy(c => c.Name).Take(50).ToListAsync(ct);
        return rows.Select(r => new PostCategoryDto(r.Name, r.Count)).ToList();
    }
}

public sealed class PublicPostsHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<PublicPostsQuery, PagedResult<PostCardDto>>
{
    public Task<PagedResult<PostCardDto>> Handle(PublicPostsQuery request, CancellationToken ct)
    {
        var q = PostViews.Live(db, clock.UtcNow);
        q = request.Kind is { } kind ? q.Where(p => p.Kind == kind) : q.Where(p => p.Kind != PostKind.Footer);
        if (request.Featured == true) q = q.Where(p => p.IsFeatured);
        if (request.Banner == true) q = q.Where(p => p.IsBanner);
        if (request.ShopId is { } shopId) q = q.Where(p => p.ShopId == shopId);
        if (!string.IsNullOrWhiteSpace(request.Tag)) q = q.Where(p => p.Tags.Contains(request.Tag.Trim()));
        if (!string.IsNullOrWhiteSpace(request.Category))
        {
            var category = request.Category.Trim();
            q = q.Where(p => p.Category == category);
        }
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var k = request.Q.Trim().ToLower();
            q = q.Where(p => DbText.Unaccent(p.Title.ToLower()).Contains(DbText.Unaccent(k))
                             || (p.Summary != null && DbText.Unaccent(p.Summary.ToLower()).Contains(DbText.Unaccent(k))));
        }
        var ordered = request.Featured == true || request.Banner == true
            ? q.OrderBy(x => x.SortOrder).ThenByDescending(x => x.PublishAt)
            : q.OrderByDescending(x => x.PublishAt);
        return ordered.ThenBy(x => x.Id).ToPagedResultAsync(PostViews.Card(db), request, ct);
    }
}

public record PostBySlugQuery(string Slug) : IRequest<PostDetailDto>;

public sealed class PostBySlugHandler(IApplicationDbContext db, CardPricing pricing, IClock clock) : IRequestHandler<PostBySlugQuery, PostDetailDto>
{
    public async Task<PostDetailDto> Handle(PostBySlugQuery request, CancellationToken ct)
    {
        var post = await PostViews.Live(db, clock.UtcNow).Where(p => p.Slug == request.Slug).FirstOrDefaultAsync(ct)
                   ?? throw new NotFoundException("Không tìm thấy bài viết.");
        var card = await db.Posts.AsNoTracking().Where(p => p.Id == post.Id).Select(PostViews.Card(db)).FirstAsync(ct);
        var products = new List<ProductCardDto>();
        if (post.ProductIds.Count > 0)
        {
            var ids = post.ProductIds;
            var rows = await ProductCards.Visible(db).AsNoTracking().Where(p => ids.Contains(p.Id)).Select(ProductCards.Row(db)).ToListAsync(ct);
            products = (await pricing.ApplyAsync(rows.Select(ProductCards.ToDto).OrderBy(c => ids.IndexOf(c.Id)).ToList(), ct)).ToList();
        }
        return new PostDetailDto(card, post.ContentHtml, post.Tags, products, post.MetaTitle, post.MetaDescription, post.CommentsEnabled);
    }
}

/// <summary>Counts a read (UC36 "số lượt xem"); called once per page view by the reader's browser.</summary>
public record RecordPostViewCommand(Guid PostId) : IRequest<Unit>;

public sealed class RecordPostViewHandler(IApplicationDbContext db) : IRequestHandler<RecordPostViewCommand, Unit>
{
    public async Task<Unit> Handle(RecordPostViewCommand request, CancellationToken ct)
    {
        await db.Posts.Where(p => p.Id == request.PostId).ExecuteUpdateAsync(u => u.SetProperty(p => p.ViewCount, p => p.ViewCount + 1), ct);
        return Unit.Value;
    }
}

public record FooterPostDto(string Slug, string Title);

/// <summary>UC19: the platform's footer pages, in order.</summary>
public record FooterPostsQuery : IRequest<IReadOnlyList<FooterPostDto>>;

public sealed class FooterPostsHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<FooterPostsQuery, IReadOnlyList<FooterPostDto>>
{
    public async Task<IReadOnlyList<FooterPostDto>> Handle(FooterPostsQuery request, CancellationToken ct) =>
        await PostViews.Live(db, clock.UtcNow).Where(p => p.Kind == PostKind.Footer && p.ShopId == null)
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Title).ThenBy(p => p.Id).Select(p => new FooterPostDto(p.Slug, p.Title)).ToListAsync(ct);
}

public record PostCommentsQuery(Guid PostId, int Page = 1, int PageSize = 20) : IRequest<PagedResult<PostCommentDto>>, IPagedRequest;

public sealed class PostCommentsValidator : AbstractValidator<PostCommentsQuery>
{
    public PostCommentsValidator() => this.ApplyPagingRules();
}

public sealed class PostCommentsHandler(IApplicationDbContext db) : IRequestHandler<PostCommentsQuery, PagedResult<PostCommentDto>>
{
    public Task<PagedResult<PostCommentDto>> Handle(PostCommentsQuery request, CancellationToken ct) =>
        (from c in db.PostComments.AsNoTracking()
         join u in db.Users.AsNoTracking() on c.UserId equals u.Id
         where c.PostId == request.PostId && !c.IsHidden
         select new { c.Id, c.CreatedAt, Dto = new PostCommentDto(c.Id, u.FullName, u.AvatarUrl, c.Body, c.CreatedAt) })
        .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
        .ToPagedResultAsync(x => x.Dto, request, ct);
}

public record AddPostCommentCommand(Guid PostId, string Body) : IRequest<PostCommentDto>;

public sealed class AddPostCommentValidator : AbstractValidator<AddPostCommentCommand>
{
    public AddPostCommentValidator() =>
        RuleFor(x => x.Body).NotEmpty().WithMessage("Vui lòng nhập bình luận.")
            .MaximumLength(PostComment.BodyMax).WithMessage($"Bình luận tối đa {PostComment.BodyMax} ký tự.");
}

public sealed class AddPostCommentHandler(IApplicationDbContext db, ICurrentUser currentUser, BannedWordFilter filter, IClock clock)
    : IRequestHandler<AddPostCommentCommand, PostCommentDto>
{
    public async Task<PostCommentDto> Handle(AddPostCommentCommand request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var post = await PostViews.Live(db, clock.UtcNow).Where(p => p.Id == request.PostId).Select(p => new { p.CommentsEnabled }).FirstOrDefaultAsync(ct)
                   ?? throw new NotFoundException("Không tìm thấy bài viết.");
        if (!post.CommentsEnabled) throw new BusinessRuleException("Bài viết này đã tắt bình luận.");
        var (body, masked) = await filter.MaskAsync(request.Body.Trim(), ct);
        var comment = new PostComment(request.PostId, userId, body, masked);
        db.PostComments.Add(comment);
        await db.SaveChangesAsync(ct);
        await db.Posts.Where(p => p.Id == request.PostId).ExecuteUpdateAsync(u => u.SetProperty(p => p.CommentCount, p => p.CommentCount + 1), ct);
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => new { u.FullName, u.AvatarUrl }).FirstAsync(ct);
        return new PostCommentDto(comment.Id, user.FullName, user.AvatarUrl, comment.Body, comment.CreatedAt);
    }
}

// ---------- platform posts (QTHT / TLĐ, SYS.CONTENT.MANAGE) ----------

public record PostInput(
    PostKind Kind,
    string Title,
    string? Slug,
    string? CoverUrl,
    string? Summary,
    string ContentHtml,
    string? AuthorName,
    string? Category,
    IReadOnlyList<string>? Tags,
    IReadOnlyList<Guid>? ProductIds,
    PostStatus Status,
    DateTimeOffset? PublishAt,
    bool IsFeatured,
    bool IsBanner,
    int SortOrder,
    string? MetaTitle,
    string? MetaDescription,
    bool CommentsEnabled = true);

public sealed class PostInputValidator : AbstractValidator<PostInput>
{
    public PostInputValidator()
    {
        RuleFor(x => x.Title).NotEmpty().WithMessage("Vui lòng nhập tiêu đề.").MaximumLength(Post.TitleMax).WithMessage("Tiêu đề tối đa 200 ký tự.");
        RuleFor(x => x.ContentHtml).NotEmpty().WithMessage("Vui lòng nhập nội dung.").MaximumLength(200_000).WithMessage("Nội dung quá dài.");
        RuleFor(x => x.Summary).MaximumLength(Post.SummaryMax).WithMessage("Tóm tắt tối đa 500 ký tự.");
        RuleFor(x => x.Slug).MaximumLength(120).Matches("^[a-z0-9]+(-[a-z0-9]+)*$").When(x => !string.IsNullOrWhiteSpace(x.Slug))
            .WithMessage("Đường dẫn chỉ gồm chữ thường không dấu, số và dấu gạch ngang.");
        RuleFor(x => x.PublishAt).NotNull().When(x => x.Status == PostStatus.Scheduled).WithMessage("Chọn thời điểm xuất bản cho bài hẹn giờ.");
        RuleFor(x => x.MetaTitle).MaximumLength(200);
        RuleFor(x => x.MetaDescription).MaximumLength(500);
        RuleFor(x => x.Tags).Must(t => t is null || t.Count <= 20).WithMessage("Tối đa 20 thẻ.");
        RuleFor(x => x.ProductIds).Must(t => t is null || t.Count <= 20).WithMessage("Tối đa 20 sản phẩm gắn kèm.");
    }
}

public record PostAdminRowDto(Guid Id, PostKind Kind, string Slug, string Title, PostStatus Status, DateTimeOffset? PublishAt, bool IsFeatured,
    bool IsBanner, int SortOrder, long ViewCount, int CommentCount, Guid? ShopId, string? ShopName, DateTimeOffset CreatedAt);

public record PostEditDto(Guid Id, Guid? ShopId, PostInput Input, long ViewCount, int CommentCount);

public record AdminPostsQuery(PostKind? Kind = null, PostStatus? Status = null, string? Q = null, bool ShopPosts = false, int Page = 1, int PageSize = 20)
    : IRequest<PagedResult<PostAdminRowDto>>, IPagedRequest;

public sealed class AdminPostsValidator : AbstractValidator<AdminPostsQuery>
{
    public AdminPostsValidator() => this.ApplyPagingRules();
}

public sealed class AdminPostsHandler(IApplicationDbContext db) : IRequestHandler<AdminPostsQuery, PagedResult<PostAdminRowDto>>
{
    public Task<PagedResult<PostAdminRowDto>> Handle(AdminPostsQuery request, CancellationToken ct)
    {
        var q = db.Posts.AsNoTracking().Where(p => request.ShopPosts ? p.ShopId != null : p.ShopId == null);
        if (request.Kind is { } kind) q = q.Where(p => p.Kind == kind);
        if (request.Status is { } status) q = q.Where(p => p.Status == status);
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var k = request.Q.Trim().ToLower();
            q = q.Where(p => DbText.Unaccent(p.Title.ToLower()).Contains(DbText.Unaccent(k)) || p.Slug.Contains(k));
        }
        return q.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).ToPagedResultAsync(p => new PostAdminRowDto(p.Id, p.Kind, p.Slug, p.Title,
            p.Status, p.PublishAt, p.IsFeatured, p.IsBanner, p.SortOrder, p.ViewCount, p.CommentCount, p.ShopId,
            db.Shops.Where(s => s.Id == p.ShopId).Select(s => s.Name).FirstOrDefault(), p.CreatedAt), request, ct);
    }
}

public record GetPostQuery(Guid Id) : IRequest<PostEditDto>;

public sealed class GetPostHandler(IApplicationDbContext db) : IRequestHandler<GetPostQuery, PostEditDto>
{
    public async Task<PostEditDto> Handle(GetPostQuery request, CancellationToken ct)
    {
        var p = await db.Posts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.Id, ct) ?? throw new NotFoundException("Không tìm thấy bài viết.");
        return new PostEditDto(p.Id, p.ShopId, new PostInput(p.Kind, p.Title, p.Slug, p.CoverUrl, p.Summary, p.ContentHtml, p.AuthorName, p.Category,
            p.Tags, p.ProductIds, p.Status, p.PublishAt, p.IsFeatured, p.IsBanner, p.SortOrder, p.MetaTitle, p.MetaDescription, p.CommentsEnabled),
            p.ViewCount, p.CommentCount);
    }
}

/// <summary>Creates or edits a post; shared by the platform (ShopId null) and, later, the seller centre.</summary>
public sealed class PostWriter(IApplicationDbContext db, IHtmlSanitizer sanitizer, IClock clock)
{
    public async Task<Guid> SaveAsync(Guid? id, Guid? shopId, PostInput input, CancellationToken ct)
    {
        Post post;
        if (id is { } existingId)
        {
            post = await db.Posts.FirstOrDefaultAsync(p => p.Id == existingId && p.ShopId == shopId, ct) ?? throw new NotFoundException("Không tìm thấy bài viết.");
        }
        else
        {
            post = new Post(shopId, input.Kind, string.Empty);
            db.Posts.Add(post);
        }
        var wanted = string.IsNullOrWhiteSpace(input.Slug) ? (id is null ? Slug.From(input.Title) : post.Slug) : input.Slug.Trim();
        if (string.IsNullOrEmpty(wanted)) wanted = "bai-viet";
        if (wanted.Length > 100) wanted = wanted[..100].TrimEnd('-');
        if (!string.IsNullOrWhiteSpace(input.Slug))
        {
            if (await db.Posts.AnyAsync(p => p.Slug == wanted && p.Id != post.Id, ct)) throw new ConflictException("Đường dẫn này đã được bài viết khác dùng.");
        }
        else if (wanted != post.Slug)
        {
            var baseSlug = wanted;
            for (var n = 2; await db.Posts.AnyAsync(p => p.Slug == wanted && p.Id != post.Id, ct); n++) wanted = $"{baseSlug}-{n}";
        }
        post.ChangeSlug(wanted);
        post.Edit(input.Title, input.CoverUrl, input.Summary, sanitizer.Sanitize(input.ContentHtml), input.AuthorName, input.Category,
            input.Tags ?? [], input.ProductIds ?? [], input.MetaTitle, input.MetaDescription, input.CommentsEnabled, input.SortOrder);
        post.SetStatus(input.Status, input.PublishAt, clock.UtcNow);
        // Featured / banner are the platform's home-page slots
        post.Flag(shopId is null && input.IsFeatured, shopId is null && input.IsBanner);
        await db.SaveChangesAsync(ct);
        return post.Id;
    }
}

public record SavePostCommand(Guid? Id, PostInput Input) : IRequest<Guid>;

public sealed class SavePostValidator : AbstractValidator<SavePostCommand>
{
    public SavePostValidator() => RuleFor(x => x.Input).NotNull().SetValidator(new PostInputValidator());
}

public sealed class SavePostHandler(PostWriter writer) : IRequestHandler<SavePostCommand, Guid>
{
    public Task<Guid> Handle(SavePostCommand request, CancellationToken ct) => writer.SaveAsync(request.Id, null, request.Input, ct);
}

public record DeletePostCommand(Guid Id) : IRequest<Unit>;

public sealed class DeletePostHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<DeletePostCommand, Unit>
{
    public async Task<Unit> Handle(DeletePostCommand request, CancellationToken ct)
    {
        var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == request.Id && p.ShopId == null, ct) ?? throw new NotFoundException("Không tìm thấy bài viết.");
        post.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ---------- comment moderation (UC36: QTHT ẩn / xoá) ----------

public record CommentAdminRowDto(Guid Id, Guid PostId, string PostTitle, string UserName, string Body, bool Flagged, bool IsHidden, DateTimeOffset CreatedAt);

public record AdminCommentsQuery(Guid? PostId = null, bool FlaggedOnly = false, int Page = 1, int PageSize = 20)
    : IRequest<PagedResult<CommentAdminRowDto>>, IPagedRequest;

public sealed class AdminCommentsValidator : AbstractValidator<AdminCommentsQuery>
{
    public AdminCommentsValidator() => this.ApplyPagingRules();
}

public sealed class AdminCommentsHandler(IApplicationDbContext db) : IRequestHandler<AdminCommentsQuery, PagedResult<CommentAdminRowDto>>
{
    public Task<PagedResult<CommentAdminRowDto>> Handle(AdminCommentsQuery request, CancellationToken ct) =>
        (from c in db.PostComments.AsNoTracking()
         join p in db.Posts.AsNoTracking() on c.PostId equals p.Id
         join u in db.Users.AsNoTracking() on c.UserId equals u.Id
         where (request.PostId == null || c.PostId == request.PostId) && (!request.FlaggedOnly || c.Flagged)
         select new { c.Id, c.CreatedAt, Dto = new CommentAdminRowDto(c.Id, c.PostId, p.Title, u.FullName, c.Body, c.Flagged, c.IsHidden, c.CreatedAt) })
        .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
        .ToPagedResultAsync(x => x.Dto, request, ct);
}

public record ModerateCommentCommand(Guid Id, bool? Hidden, bool Delete) : IRequest<Unit>;

public sealed class ModerateCommentHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<ModerateCommentCommand, Unit>
{
    public async Task<Unit> Handle(ModerateCommentCommand request, CancellationToken ct)
    {
        var c = await db.PostComments.FirstOrDefaultAsync(x => x.Id == request.Id, ct) ?? throw new NotFoundException("Không tìm thấy bình luận.");
        var wasCounted = !c.IsHidden;
        if (request.Delete) c.DeletedAt = clock.UtcNow;
        else if (request.Hidden is { } hidden) c.SetHidden(hidden);
        var counted = !request.Delete && !c.IsHidden;
        await db.SaveChangesAsync(ct);
        // CommentCount is what readers see: visible comments only
        if (wasCounted != counted)
        {
            var delta = counted ? 1 : -1;
            await db.Posts.Where(p => p.Id == c.PostId).ExecuteUpdateAsync(u => u.SetProperty(p => p.CommentCount, p => p.CommentCount + delta), ct);
        }
        return Unit.Value;
    }
}
