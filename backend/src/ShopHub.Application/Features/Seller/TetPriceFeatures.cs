using FluentValidation;
using FluentValidation.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Common;
using ShopHub.Domain.Promo;

namespace ShopHub.Application.Features.Seller;

/// <summary>
/// UC09 "giá ưu đãi Chợ Tết" (Q14): a price of its own on each SKU, in force from PROGRAM.TET_START to the end of
/// PROGRAM.TET_END (Vietnam days). It is kept as a <see cref="PriceProgramKind.TetPrice"/> price programme, so the cart,
/// checkout, product cards and search all price it like the other programmes; a cheaper discount / Flash Sale still wins.
/// </summary>
public static class TetPeriod
{
    public static async Task<(DateOnly From, DateOnly To, DateTimeOffset StartAt, DateTimeOffset EndAt)> ReadAsync(ISystemParameters parameters,
        CancellationToken ct)
    {
        var from = Parse(await parameters.GetStringAsync(ParameterKeys.ProgramTetStart, ct), "bắt đầu");
        var to = Parse(await parameters.GetStringAsync(ParameterKeys.ProgramTetEnd, ct), "kết thúc");
        if (to < from) throw new BusinessRuleException("Ngày kết thúc Chợ Tết phải sau ngày bắt đầu (cấu hình hệ thống).");
        return (from, to, VietnamTime.StartOf(from), VietnamTime.StartOf(to.AddDays(1)));
    }

    private static DateOnly Parse(string value, string what) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", out var day) ? day
            : throw new BusinessRuleException($"Ngày {what} Chợ Tết trong cấu hình hệ thống không hợp lệ (yyyy-MM-dd).");

    /// <summary>The platform moved the programme dates: every Chợ Tết price follows (and the search index is re-priced).</summary>
    public static async Task ApplyAsync(IApplicationDbContext db, ISystemParameters parameters, IOutbox outbox, CancellationToken ct)
    {
        var period = await ReadAsync(parameters, ct);
        var programs = await db.PricePrograms.Where(p => p.Kind == PriceProgramKind.TetPrice && p.IsActive).ToListAsync(ct);
        foreach (var p in programs) p.Reset(p.Price, period.StartAt, period.EndAt);
        if (programs.Count > 0) outbox.Enqueue(OutboxTypes.SearchSyncSkus, new SearchSyncSkusPayload(programs.Select(p => p.SkuId).ToList()));
    }
}

public record TetPriceSkuDto(Guid SkuId, string? Option1, string? Option2, string? SellerSku, long Price, long OriginalPrice, long? TetPrice);

public record TetPricesDto(DateOnly From, DateOnly To, IReadOnlyList<TetPriceSkuDto> Skus);

public record GetTetPricesQuery(Guid ShopId, Guid ProductId) : IRequest<TetPricesDto>;

public sealed class GetTetPricesHandler(IApplicationDbContext db, SellerAccess access, ISystemParameters parameters)
    : IRequestHandler<GetTetPricesQuery, TetPricesDto>
{
    public async Task<TetPricesDto> Handle(GetTetPricesQuery q, CancellationToken ct)
    {
        await access.RequireAsync(q.ShopId, ShopPermissions.ProductView, ct);
        var period = await TetPeriod.ReadAsync(parameters, ct);
        var product = await db.Products.AsNoTracking().Include(p => p.Tiers).ThenInclude(t => t.Options).Include(p => p.Skus)
                          .FirstOrDefaultAsync(p => p.Id == q.ProductId && p.ShopId == q.ShopId, ct)
                      ?? throw new NotFoundException("Không tìm thấy sản phẩm.");
        var skuIds = product.Skus.Select(s => s.Id).ToList();
        var tet = await db.PricePrograms.AsNoTracking().Where(p => p.Kind == PriceProgramKind.TetPrice && p.IsActive && skuIds.Contains(p.SkuId))
            .ToDictionaryAsync(p => p.SkuId, p => p.Price, ct);
        var options = product.Tiers.SelectMany(t => t.Options).ToDictionary(o => o.Id, o => o.Value);
        string? Value(Guid? id) => id is { } v && options.TryGetValue(v, out var s) ? s : null;
        return new TetPricesDto(period.From, period.To, product.Skus.Where(s => s.IsActive)
            .Select(s => new TetPriceSkuDto(s.Id, Value(s.Option1Id), Value(s.Option2Id), s.SellerSku, s.Price, s.OriginalPrice,
                tet.TryGetValue(s.Id, out var p) ? p : null)).ToList());
    }
}

/// <param name="TetPrice">null / 0 removes the Chợ Tết price of the SKU.</param>
public record TetPriceInput(Guid SkuId, long? TetPrice);

public record SetTetPricesCommand(Guid ShopId, Guid ProductId, IReadOnlyList<TetPriceInput> Skus) : IRequest<TetPricesDto>;

public sealed class SetTetPricesValidator : AbstractValidator<SetTetPricesCommand>
{
    public SetTetPricesValidator()
    {
        RuleFor(x => x.Skus).NotNull().Must(s => s.Count <= 200).WithMessage("Tối đa 200 phân loại mỗi lần.");
        RuleForEach(x => x.Skus).ChildRules(s =>
            s.RuleFor(i => i.TetPrice).GreaterThanOrEqualTo(0).LessThanOrEqualTo(1_000_000_000).WithMessage("Giá ưu đãi Chợ Tết không hợp lệ."));
    }
}

public sealed class SetTetPricesHandler(IApplicationDbContext db, SellerAccess access, ISystemParameters parameters, IOutbox outbox, ISender sender)
    : IRequestHandler<SetTetPricesCommand, TetPricesDto>
{
    public async Task<TetPricesDto> Handle(SetTetPricesCommand r, CancellationToken ct)
    {
        await access.RequireAsync(r.ShopId, ShopPermissions.ProductManage, ct);
        var period = await TetPeriod.ReadAsync(parameters, ct);
        var skus = await db.Skus.Where(s => s.ProductId == r.ProductId && db.Products.Any(p => p.Id == r.ProductId && p.ShopId == r.ShopId))
            .ToDictionaryAsync(s => s.Id, ct);
        if (skus.Count == 0) throw new NotFoundException("Không tìm thấy sản phẩm.");
        var ids = r.Skus.Select(s => s.SkuId).ToList();
        var current = await db.PricePrograms.Where(p => p.Kind == PriceProgramKind.TetPrice && p.IsActive && ids.Contains(p.SkuId))
            .ToDictionaryAsync(p => p.SkuId, ct);

        var errors = new List<ValidationFailure>();
        foreach (var (input, i) in r.Skus.Select((x, i) => (x, i)))
        {
            if (!skus.TryGetValue(input.SkuId, out var sku)) throw new NotFoundException("Không tìm thấy phân loại hàng của sản phẩm.");
            var price = input.TetPrice ?? 0;
            if (price == 0)
            {
                current.GetValueOrDefault(sku.Id)?.Deactivate();
                continue;
            }
            if (price >= sku.Price)
            {
                errors.Add(new ValidationFailure($"skus[{i}].tetPrice", "Giá ưu đãi Chợ Tết phải thấp hơn giá bán."));
                continue;
            }
            if (current.TryGetValue(sku.Id, out var program)) program.Reset(price, period.StartAt, period.EndAt);
            else db.PricePrograms.Add(new PriceProgram(sku.Id, r.ShopId, PriceProgramKind.TetPrice, sku.Id, price, period.StartAt, period.EndAt));
        }
        if (errors.Count > 0) throw new ValidationException(errors);
        outbox.Enqueue(OutboxTypes.SearchSyncProducts, new SearchSyncProductsPayload([r.ProductId]));
        await db.SaveChangesAsync(ct);
        return await sender.Send(new GetTetPricesQuery(r.ShopId, r.ProductId), ct);
    }
}
