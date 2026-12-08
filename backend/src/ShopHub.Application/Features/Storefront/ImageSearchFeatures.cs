using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Domain.Catalog;
using ShopHub.Domain.Common;

namespace ShopHub.Application.Features.Storefront;

// UC29 tìm kiếm theo ảnh (spec 7.3): the Python service (CLIP + FAISS) ranks products by their cover image

public record ImageSearchHit(Guid ProductId, double Score);

public record ImageIndexItem(Guid ProductId, string ImageUrl);

/// <summary>The image search service; <see cref="Enabled"/> is false when it is not configured.</summary>
public interface IImageSearch
{
    bool Enabled { get; }
    Task<IReadOnlyList<ImageSearchHit>> SearchAsync(byte[] image, string fileName, int k, CancellationToken ct);
    Task IndexAsync(IReadOnlyList<ImageIndexItem> items, CancellationToken ct);
    Task RemoveAsync(IReadOnlyList<Guid> productIds, CancellationToken ct);
    Task ReindexAsync(IReadOnlyList<ImageIndexItem> items, CancellationToken ct);
}

/// <summary>Queues index work for Hangfire, so a service outage never blocks the business outbox.</summary>
public interface IImageIndexQueue
{
    void Sync(IReadOnlyList<Guid> productIds);
    void Reindex();
}

/// <summary>Keeps the image index in step with the products a buyer can see (cover image = first image).</summary>
public sealed class ImageIndexSync(IApplicationDbContext db, IImageSearch search)
{
    private const int Batch = 200;

    public async Task SyncAsync(IReadOnlyList<Guid> productIds, CancellationToken ct)
    {
        if (!search.Enabled || productIds.Count == 0) return;
        var visible = await Covers(ProductCards.Visible(db).Where(p => productIds.Contains(p.Id))).ToListAsync(ct);
        var shown = visible.Where(v => v.ImageUrl is not null).Select(v => new ImageIndexItem(v.Id, v.ImageUrl!)).ToList();
        foreach (var chunk in shown.Chunk(Batch)) await search.IndexAsync(chunk, ct);
        var hidden = productIds.Except(shown.Select(s => s.ProductId)).ToList();
        if (hidden.Count > 0) await search.RemoveAsync(hidden, ct);
    }

    public async Task ReindexAllAsync(CancellationToken ct)
    {
        if (!search.Enabled) return;
        var all = await Covers(ProductCards.Visible(db)).Where(v => v.ImageUrl != null).ToListAsync(ct);
        await search.ReindexAsync(all.Select(v => new ImageIndexItem(v.Id, v.ImageUrl!)).ToList(), ct);
    }

    private static IQueryable<Cover> Covers(IQueryable<Product> products) => products.AsNoTracking().OrderBy(p => p.Id)
        .Select(p => new Cover { Id = p.Id, ImageUrl = p.Media.Where(m => m.Type == MediaType.Image).OrderBy(m => m.SortOrder).Select(m => m.Url).FirstOrDefault() });

    private sealed class Cover
    {
        public Guid Id { get; init; }
        public string? ImageUrl { get; init; }
    }
}

public record SearchByImageQuery(byte[] Image, string FileName) : IRequest<IReadOnlyList<ProductCardDto>>;

public sealed class SearchByImageValidator : AbstractValidator<SearchByImageQuery>
{
    public const int MaxBytes = 8 * 1024 * 1024;

    public SearchByImageValidator() =>
        RuleFor(x => x.Image).NotEmpty().WithMessage("Vui lòng chọn ảnh.").Must(i => i is null || i.Length <= MaxBytes).WithMessage("Ảnh tối đa 8 MB.")
            .Must(IsImage).WithMessage("Chỉ nhận ảnh JPG, PNG hoặc WebP.");

    // Magic bytes (spec 6, 4.1): JPEG, PNG, WebP
    private static bool IsImage(byte[]? b) => b is { Length: > 12 }
        && ((b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
            || (b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47)
            || (b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46 && b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50));
}

/// <summary>The products whose photo looks most like the buyer's, best match first (only products a buyer can see).</summary>
public sealed class SearchByImageHandler(IApplicationDbContext db, IImageSearch search, CardPricing pricing)
    : IRequestHandler<SearchByImageQuery, IReadOnlyList<ProductCardDto>>
{
    public const int Results = 24;

    public async Task<IReadOnlyList<ProductCardDto>> Handle(SearchByImageQuery r, CancellationToken ct)
    {
        if (!search.Enabled) throw new ServiceUnavailableException("Tìm kiếm bằng hình ảnh chưa được bật.");
        IReadOnlyList<ImageSearchHit> hits;
        try
        {
            hits = await search.SearchAsync(r.Image, r.FileName, Results * 2, ct);
        }
        catch (HttpRequestException)
        {
            throw new ServiceUnavailableException("Tìm kiếm bằng hình ảnh tạm thời gián đoạn, vui lòng thử lại sau.");
        }
        var ids = hits.Select(h => h.ProductId).ToList();
        var rows = await ProductCards.Visible(db).AsNoTracking().Where(p => ids.Contains(p.Id)).Select(ProductCards.Row(db)).ToListAsync(ct);
        var order = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        var cards = rows.OrderBy(c => order[c.Id]).Take(Results).Select(ProductCards.ToDto).ToList();
        return await pricing.ApplyAsync(cards, ct);
    }
}

public record ReindexImagesCommand : IRequest<Unit>;

public sealed class ReindexImagesHandler(IImageSearch search, IImageIndexQueue queue) : IRequestHandler<ReindexImagesCommand, Unit>
{
    public Task<Unit> Handle(ReindexImagesCommand request, CancellationToken ct)
    {
        if (!search.Enabled) throw new ServiceUnavailableException("Tìm kiếm bằng hình ảnh chưa được bật (SH_IMAGE_SEARCH_URL).");
        queue.Reindex();
        return Task.FromResult(Unit.Value);
    }
}
