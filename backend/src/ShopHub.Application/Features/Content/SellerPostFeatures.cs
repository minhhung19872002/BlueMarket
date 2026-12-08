using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Seller;
using ShopHub.Application.Security;
using ShopHub.Domain.Common;
using ShopHub.Domain.Content;

namespace ShopHub.Application.Features.Content;

// UC17–UC19 phía cửa hàng: bài tin tức, bài viết hàng hoá (gắn sản phẩm của shop), bài chân trang của trang shop.
// Same Post rows as the platform's, owned by the shop (ShopId); the home-page slots (nổi bật / banner) stay the platform's.

public record SellerPostsQuery(Guid ShopId, PostKind? Kind = null, PostStatus? Status = null, string? Q = null, int Page = 1, int PageSize = 20)
    : IRequest<PagedResult<PostAdminRowDto>>, IPagedRequest;

public sealed class SellerPostsValidator : AbstractValidator<SellerPostsQuery>
{
    public SellerPostsValidator() => this.ApplyPagingRules();
}

public sealed class SellerPostsHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<SellerPostsQuery, PagedResult<PostAdminRowDto>>
{
    public async Task<PagedResult<PostAdminRowDto>> Handle(SellerPostsQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.MarketingManage, ct);
        var q = db.Posts.AsNoTracking().Where(p => p.ShopId == request.ShopId);
        if (request.Kind is { } kind) q = q.Where(p => p.Kind == kind);
        if (request.Status is { } status) q = q.Where(p => p.Status == status);
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var k = request.Q.Trim().ToLower();
            q = q.Where(p => DbText.Unaccent(p.Title.ToLower()).Contains(DbText.Unaccent(k)) || p.Slug.Contains(k));
        }
        return await q.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).ToPagedResultAsync(p => new PostAdminRowDto(p.Id, p.Kind, p.Slug, p.Title,
            p.Status, p.PublishAt, p.IsFeatured, p.IsBanner, p.SortOrder, p.ViewCount, p.CommentCount, p.ShopId, null, p.CreatedAt), request, ct);
    }
}

public record SellerGetPostQuery(Guid ShopId, Guid Id) : IRequest<PostEditDto>;

public sealed class SellerGetPostHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<SellerGetPostQuery, PostEditDto>
{
    public async Task<PostEditDto> Handle(SellerGetPostQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.MarketingManage, ct);
        var p = await db.Posts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.Id && x.ShopId == request.ShopId, ct)
                ?? throw new NotFoundException("Không tìm thấy bài viết.");
        return new PostEditDto(p.Id, p.ShopId, new PostInput(p.Kind, p.Title, p.Slug, p.CoverUrl, p.Summary, p.ContentHtml, p.AuthorName, p.Category,
            p.Tags, p.ProductIds, p.Status, p.PublishAt, false, false, p.SortOrder, p.MetaTitle, p.MetaDescription, p.CommentsEnabled),
            p.ViewCount, p.CommentCount);
    }
}

public record SellerSavePostCommand(Guid ShopId, Guid? Id, PostInput Input) : IRequest<Guid>;

public sealed class SellerSavePostValidator : AbstractValidator<SellerSavePostCommand>
{
    public SellerSavePostValidator() => RuleFor(x => x.Input).NotNull().SetValidator(new PostInputValidator());
}

public sealed class SellerSavePostHandler(IApplicationDbContext db, SellerAccess access, PostWriter writer) : IRequestHandler<SellerSavePostCommand, Guid>
{
    public async Task<Guid> Handle(SellerSavePostCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.MarketingManage, ct);
        // A product article only links the shop's own products
        var wanted = request.Input.ProductIds?.Distinct().ToList() ?? [];
        var own = wanted.Count == 0 ? [] : await db.Products.Where(p => p.ShopId == request.ShopId && wanted.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct);
        if (own.Count != wanted.Count) throw new BusinessRuleException("Chỉ gắn được sản phẩm của chính cửa hàng.");
        return await writer.SaveAsync(request.Id, request.ShopId, request.Input with { IsFeatured = false, IsBanner = false }, ct);
    }
}

public record SellerDeletePostCommand(Guid ShopId, Guid Id) : IRequest<Unit>;

public sealed class SellerDeletePostHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<SellerDeletePostCommand, Unit>
{
    public async Task<Unit> Handle(SellerDeletePostCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.MarketingManage, ct);
        var post = await db.Posts.FirstOrDefaultAsync(p => p.Id == request.Id && p.ShopId == request.ShopId, ct)
                   ?? throw new NotFoundException("Không tìm thấy bài viết.");
        post.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
