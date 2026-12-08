using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Storefront;
using ShopHub.Domain.Common;
using ShopHub.Domain.Promo;

namespace ShopHub.Application.Features.Promo;

// UC30 Sản phẩm nổi bật: chosen by QTHT / CRM, topped up with best sellers so the home block is never empty

public record HomeFeaturedQuery(int Take = 12) : IRequest<IReadOnlyList<ProductCardDto>>;

public sealed class HomeFeaturedHandler(IApplicationDbContext db, CardPricing pricing, IClock clock) : IRequestHandler<HomeFeaturedQuery, IReadOnlyList<ProductCardDto>>
{
    public async Task<IReadOnlyList<ProductCardDto>> Handle(HomeFeaturedQuery request, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var take = Math.Clamp(request.Take, 1, 48);
        var chosen = await db.FeaturedProducts.AsNoTracking()
            .Where(f => (f.StartAt == null || f.StartAt <= now) && (f.EndAt == null || f.EndAt > now))
            .OrderBy(f => f.SortOrder).ThenBy(f => f.CreatedAt).Select(f => f.ProductId).ToListAsync(ct);
        var rows = await ProductCards.Visible(db).AsNoTracking().Where(p => chosen.Contains(p.Id)).Select(ProductCards.Row(db)).ToListAsync(ct);
        var cards = rows.Select(ProductCards.ToDto).OrderBy(c => chosen.IndexOf(c.Id)).Take(take).ToList();
        if (cards.Count < take)
        {
            var have = cards.Select(c => c.Id).ToList();
            var auto = await ProductCards.Visible(db).AsNoTracking().Where(p => !have.Contains(p.Id))
                .OrderByDescending(p => p.SoldCount).ThenByDescending(p => p.RatingAvg).ThenBy(p => p.Id)
                .Take(take - cards.Count).Select(ProductCards.Row(db)).ToListAsync(ct);
            cards.AddRange(auto.Select(ProductCards.ToDto));
        }
        return await pricing.ApplyAsync(cards, ct);
    }
}

public record FeaturedRowDto(Guid Id, Guid ProductId, string ProductName, string? ShopName, string? ImageUrl, long MinPrice, string ProductStatus,
    int SortOrder, DateTimeOffset? StartAt, DateTimeOffset? EndAt, bool Showing);

public record ListFeaturedQuery : IRequest<IReadOnlyList<FeaturedRowDto>>;

public sealed class ListFeaturedHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<ListFeaturedQuery, IReadOnlyList<FeaturedRowDto>>
{
    public async Task<IReadOnlyList<FeaturedRowDto>> Handle(ListFeaturedQuery request, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var rows = await (from f in db.FeaturedProducts.AsNoTracking()
                          join p in db.Products.AsNoTracking() on f.ProductId equals p.Id
                          orderby f.SortOrder, f.CreatedAt, f.Id
                          select new
                          {
                              f, p.Name, p.MinPrice, p.Status,
                              Shop = db.Shops.Where(s => s.Id == p.ShopId).Select(s => s.Name).FirstOrDefault(),
                              Image = p.Media.OrderBy(m => m.SortOrder).Select(m => m.Url).FirstOrDefault(),
                          }).ToListAsync(ct);
        return rows.Select(r => new FeaturedRowDto(r.f.Id, r.f.ProductId, r.Name, r.Shop, r.Image, r.MinPrice, r.Status.ToString(), r.f.SortOrder,
            r.f.StartAt, r.f.EndAt, r.f.IsShowing(now))).ToList();
    }
}

public record AddFeaturedCommand(IReadOnlyList<Guid> ProductIds, DateTimeOffset? StartAt, DateTimeOffset? EndAt) : IRequest<int>;

public sealed class AddFeaturedValidator : AbstractValidator<AddFeaturedCommand>
{
    public AddFeaturedValidator()
    {
        RuleFor(x => x.ProductIds).NotNull().Must(ids => ids.Count is > 0 and <= 100).WithMessage("Chọn từ 1 đến 100 sản phẩm.");
        RuleFor(x => x).Must(x => x.StartAt is null || x.EndAt is null || x.EndAt > x.StartAt)
            .WithName("endAt").WithMessage("Thời gian kết thúc phải sau thời gian bắt đầu.");
    }
}

public sealed class AddFeaturedHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock) : IRequestHandler<AddFeaturedCommand, int>
{
    public const int MaxFeatured = 200;

    public async Task<int> Handle(AddFeaturedCommand request, CancellationToken ct)
    {
        var ids = request.ProductIds.Distinct().ToList();
        var existing = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync(ct);
        if (existing.Count != ids.Count) throw new NotFoundException("Có sản phẩm không tồn tại.");
        var already = await db.FeaturedProducts.Where(f => ids.Contains(f.ProductId)).Select(f => f.ProductId).ToListAsync(ct);
        var adding = ids.Except(already).ToList();
        var count = await db.FeaturedProducts.CountAsync(ct);
        if (count + adding.Count > MaxFeatured) throw new BusinessRuleException($"Tối đa {MaxFeatured} sản phẩm nổi bật.");
        var next = count == 0 ? 0 : await db.FeaturedProducts.MaxAsync(f => f.SortOrder, ct) + 1;
        foreach (var id in adding)
            db.FeaturedProducts.Add(new FeaturedProduct(id, next++, request.StartAt, request.EndAt, currentUser.UserId, clock.UtcNow));
        await db.SaveChangesAsync(ct);
        return adding.Count;
    }
}

public record UpdateFeaturedCommand(Guid Id, int SortOrder, DateTimeOffset? StartAt, DateTimeOffset? EndAt) : IRequest<Unit>;

public sealed class UpdateFeaturedHandler(IApplicationDbContext db) : IRequestHandler<UpdateFeaturedCommand, Unit>
{
    public async Task<Unit> Handle(UpdateFeaturedCommand request, CancellationToken ct)
    {
        var f = await db.FeaturedProducts.FirstOrDefaultAsync(x => x.Id == request.Id, ct) ?? throw new NotFoundException("Không tìm thấy mục nổi bật.");
        f.Schedule(request.SortOrder, request.StartAt, request.EndAt);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record RemoveFeaturedCommand(Guid Id) : IRequest<Unit>;

public sealed class RemoveFeaturedHandler(IApplicationDbContext db) : IRequestHandler<RemoveFeaturedCommand, Unit>
{
    public async Task<Unit> Handle(RemoveFeaturedCommand request, CancellationToken ct)
    {
        var f = await db.FeaturedProducts.FirstOrDefaultAsync(x => x.Id == request.Id, ct) ?? throw new NotFoundException("Không tìm thấy mục nổi bật.");
        db.FeaturedProducts.Remove(f);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
