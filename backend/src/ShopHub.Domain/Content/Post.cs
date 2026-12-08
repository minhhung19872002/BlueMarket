using ShopHub.Domain.Common;

namespace ShopHub.Domain.Content;

/// <summary>UC17 tin tức / UC18 bài viết hàng hoá / UC19 bài viết chân trang.</summary>
public enum PostKind
{
    News,
    ProductArticle,
    Footer,
}

public enum PostStatus
{
    Draft,
    Published,
    // Published automatically once PublishAt has passed
    Scheduled,
}

/// <summary>
/// Bản tin (UC17–UC19, shown on the market as UC36–UC38): a post of the platform (ShopId null, written by QTHT / TLĐ) or of a
/// shop. Content is HTML sanitised before it is stored. Featured posts make the home block (UC37); banner posts the news
/// slider (UC38).
/// </summary>
public class Post : AuditableEntity
{
    public const int TitleMax = 200;
    public const int SummaryMax = 500;

    private Post() { }

    public Post(Guid? shopId, PostKind kind, string slug)
    {
        ShopId = shopId;
        Kind = kind;
        Slug = slug;
    }

    public Guid? ShopId { get; private set; }
    public PostKind Kind { get; private set; }
    public string Slug { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string? CoverUrl { get; private set; }
    public string? Summary { get; private set; }
    public string ContentHtml { get; private set; } = string.Empty;
    public string? AuthorName { get; private set; }
    public string? Category { get; private set; }
    public List<string> Tags { get; private set; } = [];
    // UC18: the products the article is about
    public List<Guid> ProductIds { get; private set; } = [];
    public PostStatus Status { get; private set; }
    public DateTimeOffset? PublishAt { get; private set; }
    public bool IsFeatured { get; private set; }
    public bool IsBanner { get; private set; }
    public int SortOrder { get; private set; }
    public string? MetaTitle { get; private set; }
    public string? MetaDescription { get; private set; }
    public bool CommentsEnabled { get; private set; } = true;
    public long ViewCount { get; private set; }
    public int CommentCount { get; private set; }

    public void Edit(string title, string? coverUrl, string? summary, string contentHtml, string? authorName, string? category,
        IEnumerable<string> tags, IEnumerable<Guid> productIds, string? metaTitle, string? metaDescription, bool commentsEnabled, int sortOrder)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new BusinessRuleException("Vui lòng nhập tiêu đề.");
        if (string.IsNullOrWhiteSpace(contentHtml)) throw new BusinessRuleException("Vui lòng nhập nội dung.");
        Title = title.Trim();
        CoverUrl = string.IsNullOrWhiteSpace(coverUrl) ? null : coverUrl.Trim();
        Summary = string.IsNullOrWhiteSpace(summary) ? null : summary.Trim();
        ContentHtml = contentHtml;
        AuthorName = string.IsNullOrWhiteSpace(authorName) ? null : authorName.Trim();
        Category = string.IsNullOrWhiteSpace(category) ? null : category.Trim();
        Tags = tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList();
        ProductIds = productIds.Distinct().Take(20).ToList();
        MetaTitle = string.IsNullOrWhiteSpace(metaTitle) ? null : metaTitle.Trim();
        MetaDescription = string.IsNullOrWhiteSpace(metaDescription) ? null : metaDescription.Trim();
        CommentsEnabled = commentsEnabled;
        SortOrder = sortOrder;
    }

    public void ChangeSlug(string slug) => Slug = slug;

    public void SetStatus(PostStatus status, DateTimeOffset? publishAt, DateTimeOffset now)
    {
        if (status == PostStatus.Scheduled && publishAt is null) throw new BusinessRuleException("Chọn thời điểm xuất bản cho bài hẹn giờ.");
        Status = status;
        // A published post keeps its first publish time (the date readers see)
        PublishAt = status switch
        {
            PostStatus.Published => PublishAt is { } p && p <= now ? p : now,
            PostStatus.Scheduled => publishAt,
            _ => publishAt,
        };
    }

    public void Flag(bool featured, bool banner)
    {
        IsFeatured = featured;
        IsBanner = banner;
    }

    public bool IsLive(DateTimeOffset now) =>
        DeletedAt is null && (Status == PostStatus.Published || (Status == PostStatus.Scheduled && PublishAt <= now));
}

/// <summary>UC36 bình luận: signed-in readers only; banned words are masked; QTHT can hide or delete.</summary>
public class PostComment : AuditableEntity
{
    public const int BodyMax = 1000;

    private PostComment() { }

    public PostComment(Guid postId, Guid userId, string body, bool flagged)
    {
        PostId = postId;
        UserId = userId;
        Body = body;
        Flagged = flagged;
    }

    public Guid PostId { get; private set; }
    public Guid UserId { get; private set; }
    public string Body { get; private set; } = string.Empty;
    // Had banned words (masked in Body), for the moderation list
    public bool Flagged { get; private set; }
    public bool IsHidden { get; private set; }

    public void SetHidden(bool hidden) => IsHidden = hidden;
}
