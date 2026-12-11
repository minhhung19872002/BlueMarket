using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Checkout;
using ShopHub.Application.Features.Seller;
using ShopHub.Application.Features.Storefront;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Promo;

namespace ShopHub.Application.Features.Promo;

public record VoucherInput(
    string Code,
    string Name,
    VoucherType Type,
    long DiscountValue,
    int DiscountPercentBp,
    long? MaxDiscount,
    long MinOrder,
    VoucherAudience Audience,
    IReadOnlyList<Guid>? CategoryIds,
    IReadOnlyList<Guid>? ProductIds,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    int? TotalQuota,
    int PerUserLimit,
    bool IsPublic,
    VoucherChannel Channel,
    // Platform vouchers only: covers just the shops in Freeship Xtra (free shipping) / Voucher Xtra (other types)
    bool XtraOnly = false,
    // UC58 đối tượng: đơn vị công đoàn (gồm đơn vị con), tỉnh của đoàn viên, hạng khách hàng CRM
    IReadOnlyList<Guid>? TargetUnionIds = null,
    IReadOnlyList<string>? TargetProvinceCodes = null,
    IReadOnlyList<Guid>? TargetTierIds = null);

public record VoucherDto(
    Guid Id,
    VoucherOwner Owner,
    Guid? ShopId,
    string? ShopName,
    string Code,
    string Name,
    VoucherType Type,
    long DiscountValue,
    int DiscountPercentBp,
    long? MaxDiscount,
    long MinOrder,
    VoucherAudience Audience,
    IReadOnlyList<Guid> CategoryIds,
    IReadOnlyList<Guid> ProductIds,
    DateTimeOffset StartAt,
    DateTimeOffset EndAt,
    int? TotalQuota,
    int UsedCount,
    int PerUserLimit,
    bool IsPublic,
    VoucherChannel Channel,
    bool IsActive,
    string State,
    bool XtraOnly,
    VoucherStatsDto? Stats = null,
    IReadOnlyList<Guid>? TargetUnionIds = null,
    IReadOnlyList<string>? TargetProvinceCodes = null,
    IReadOnlyList<Guid>? TargetTierIds = null);

/// <summary>Hiệu quả mã (III.5): saved into wallets, uses not given back, orders it was used on and their sales.</summary>
public record VoucherStatsDto(int Claims, int Uses, int Orders, long Sales);

public sealed class VoucherInputValidator : AbstractValidator<VoucherInput>
{
    public VoucherInputValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Vui lòng nhập tên chương trình.").MaximumLength(100).WithMessage("Tên tối đa 100 ký tự.");
        RuleFor(x => x.Code).NotEmpty().WithMessage("Vui lòng nhập mã voucher.")
            .Matches("^[A-Za-z0-9]{3,20}$").WithMessage("Mã voucher gồm 3–20 chữ cái hoặc số, không dấu, không khoảng trắng.");
        RuleFor(x => x.MinOrder).GreaterThanOrEqualTo(0).WithMessage("Giá trị đơn tối thiểu không được âm.");
        RuleFor(x => x.PerUserLimit).InclusiveBetween(1, 100).WithMessage("Lượt dùng mỗi người từ 1 đến 100.");
        RuleFor(x => x.TotalQuota).InclusiveBetween(1, 10_000_000).When(x => x.TotalQuota is not null).WithMessage("Tổng lượt dùng từ 1 trở lên.");
        RuleFor(x => x.EndAt).GreaterThan(x => x.StartAt).WithMessage("Thời gian kết thúc phải sau thời gian bắt đầu.");
        RuleFor(x => x.CategoryIds).Must(c => c is null || c.Count <= 50).WithMessage("Tối đa 50 danh mục.");
        RuleFor(x => x.ProductIds).Must(c => c is null || c.Count <= 100).WithMessage("Tối đa 100 sản phẩm.");
        RuleFor(x => x.TargetUnionIds).Must(c => c is null || c.Count <= 200).WithMessage("Tối đa 200 đơn vị công đoàn.");
        RuleFor(x => x.TargetProvinceCodes).Must(c => c is null || c.Count <= 100).WithMessage("Tối đa 100 tỉnh, thành phố.");
        RuleFor(x => x.TargetTierIds).Must(c => c is null || c.Count <= 20).WithMessage("Tối đa 20 hạng khách hàng.");
    }
}

internal static class VoucherMapping
{
    public static string State(Voucher v, DateTimeOffset now) =>
        !v.IsActive ? "Đã dừng" : now < v.StartAt ? "Sắp diễn ra" : now >= v.EndAt ? "Đã kết thúc"
        : v.TotalQuota is { } q && v.UsedCount >= q ? "Hết lượt" : "Đang diễn ra";

    public static VoucherDto ToDto(Voucher v, string? shopName, DateTimeOffset now) => new(v.Id, v.Owner, v.ShopId, shopName, v.Code, v.Name, v.Type,
        v.DiscountValue, v.DiscountPercentBp, v.MaxDiscount, v.MinOrder, v.Audience, v.CategoryIds, v.ProductIds, v.StartAt, v.EndAt, v.TotalQuota,
        v.UsedCount, v.PerUserLimit, v.IsPublic, v.Channel, v.IsActive, State(v, now), v.XtraOnly,
        TargetUnionIds: v.TargetUnionIds, TargetProvinceCodes: v.TargetProvinceCodes, TargetTierIds: v.TargetTierIds);

    public static void Apply(Voucher v, VoucherInput i)
    {
        v.Configure(i.Type, i.DiscountValue, i.DiscountPercentBp, i.MaxDiscount, i.MinOrder, i.Audience, i.CategoryIds ?? [], i.ProductIds ?? [],
            i.StartAt, i.EndAt, i.TotalQuota, i.PerUserLimit, i.IsPublic, i.Channel);
        v.SetXtraOnly(i.XtraOnly);
        v.SetTargets(i.TargetUnionIds, i.TargetProvinceCodes, i.TargetTierIds);
    }
}

// ---------- platform vouchers (admin) ----------

public enum VoucherStateFilter { Upcoming, Running, Ended, Stopped }

public record ListPlatformVouchersQuery(string? Q = null, int Page = 1, int PageSize = 20, VoucherStateFilter? State = null, VoucherType? Type = null)
    : IRequest<PagedResult<VoucherDto>>, IPagedRequest;

public sealed class ListPlatformVouchersValidator : AbstractValidator<ListPlatformVouchersQuery>
{
    public ListPlatformVouchersValidator() => this.ApplyPagingRules();
}

public sealed class ListPlatformVouchersHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<ListPlatformVouchersQuery, PagedResult<VoucherDto>>
{
    public async Task<PagedResult<VoucherDto>> Handle(ListPlatformVouchersQuery request, CancellationToken ct)
    {
        var q = db.Vouchers.AsNoTracking().Where(v => v.Owner == VoucherOwner.Platform);
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var term = request.Q.Trim().ToUpper();
            q = q.Where(v => v.Code.Contains(term) || v.Name.ToUpper().Contains(term));
        }
        var now = clock.UtcNow;
        if (request.Type is { } type) q = q.Where(v => v.Type == type);
        q = request.State switch
        {
            VoucherStateFilter.Upcoming => q.Where(v => v.IsActive && v.StartAt > now),
            VoucherStateFilter.Running => q.Where(v => v.IsActive && v.StartAt <= now && v.EndAt > now),
            VoucherStateFilter.Ended => q.Where(v => v.IsActive && v.EndAt <= now),
            VoucherStateFilter.Stopped => q.Where(v => !v.IsActive),
            _ => q,
        };
        var page = await q.OrderByDescending(v => v.EndAt).ThenBy(v => v.Id).ToPagedResultAsync(request, ct);
        return new PagedResult<VoucherDto>(page.Items.Select(v => VoucherMapping.ToDto(v, null, now)).ToList(), page.TotalCount, page.Page, page.PageSize);
    }
}

public record SavePlatformVoucherCommand(Guid? Id, VoucherInput Input) : IRequest<VoucherDto>;

public sealed class SavePlatformVoucherValidator : AbstractValidator<SavePlatformVoucherCommand>
{
    public SavePlatformVoucherValidator() => RuleFor(x => x.Input).SetValidator(new VoucherInputValidator());
}

public sealed class SavePlatformVoucherHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<SavePlatformVoucherCommand, VoucherDto>
{
    public async Task<VoucherDto> Handle(SavePlatformVoucherCommand request, CancellationToken ct)
    {
        Voucher voucher;
        if (request.Id is { } id)
        {
            voucher = await db.Vouchers.FirstOrDefaultAsync(v => v.Id == id && v.Owner == VoucherOwner.Platform, ct) ?? throw new NotFoundException("Không tìm thấy voucher.");
            if (Voucher.NormalizeCode(request.Input.Code) != voucher.Code) throw new ConflictException("Không đổi được mã của voucher đã tạo.", "CODE_FIXED");
            voucher.Rename(request.Input.Name);
        }
        else
        {
            voucher = new Voucher(VoucherOwner.Platform, null, request.Input.Code, request.Input.Name);
            db.Vouchers.Add(voucher);
        }
        VoucherMapping.Apply(voucher, request.Input);
        await db.SaveChangesAsync(ct);
        return VoucherMapping.ToDto(voucher, null, clock.UtcNow);
    }
}

public record StopPlatformVoucherCommand(Guid Id) : IRequest<VoucherDto>;

public sealed class StopPlatformVoucherHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<StopPlatformVoucherCommand, VoucherDto>
{
    public async Task<VoucherDto> Handle(StopPlatformVoucherCommand request, CancellationToken ct)
    {
        var voucher = await db.Vouchers.FirstOrDefaultAsync(v => v.Id == request.Id && v.Owner == VoucherOwner.Platform, ct)
                      ?? throw new NotFoundException("Không tìm thấy voucher.");
        voucher.Stop(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return VoucherMapping.ToDto(voucher, null, clock.UtcNow);
    }
}

// ---------- shop vouchers (seller centre) ----------

public record ListShopVouchersQuery(Guid ShopId, int Page = 1, int PageSize = 20) : IRequest<PagedResult<VoucherDto>>, IPagedRequest;

public sealed class ListShopVouchersValidator : AbstractValidator<ListShopVouchersQuery>
{
    public ListShopVouchersValidator() => this.ApplyPagingRules();
}

public sealed class ListShopVouchersHandler(IApplicationDbContext db, SellerAccess access, IClock clock)
    : IRequestHandler<ListShopVouchersQuery, PagedResult<VoucherDto>>
{
    public async Task<PagedResult<VoucherDto>> Handle(ListShopVouchersQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.MarketingManage, ct);
        var now = clock.UtcNow;
        var page = await db.Vouchers.AsNoTracking().Where(v => v.Owner == VoucherOwner.Shop && v.ShopId == request.ShopId)
            .OrderByDescending(v => v.EndAt).ThenBy(v => v.Id).ToPagedResultAsync(request, ct);
        var ids = page.Items.Select(v => v.Id).ToList();
        var claims = await db.VoucherClaims.AsNoTracking().Where(c => ids.Contains(c.VoucherId)).GroupBy(c => c.VoucherId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var uses = await db.VoucherUsages.AsNoTracking().Where(u => ids.Contains(u.VoucherId) && u.RevertedAt == null).GroupBy(u => u.VoucherId)
            .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        // Sales brought in: the shop's goods value (after its own discounts) on orders that went ahead with the code
        var sales = await db.Orders.AsNoTracking()
            .Where(o => o.ShopVoucherId != null && ids.Contains(o.ShopVoucherId.Value) && o.Status != Domain.Sales.OrderStatus.Cancelled
                        && o.Status != Domain.Sales.OrderStatus.Returned && o.Status != Domain.Sales.OrderStatus.PendingPayment)
            .GroupBy(o => o.ShopVoucherId!.Value).Select(g => new { g.Key, Orders = g.Count(), Sales = g.Sum(o => o.Subtotal - o.ShopDiscount) })
            .ToDictionaryAsync(x => x.Key, ct);
        return new PagedResult<VoucherDto>(page.Items.Select(v => VoucherMapping.ToDto(v, null, now) with
        {
            Stats = new VoucherStatsDto(claims.GetValueOrDefault(v.Id), uses.GetValueOrDefault(v.Id), sales.GetValueOrDefault(v.Id)?.Orders ?? 0,
                sales.GetValueOrDefault(v.Id)?.Sales ?? 0),
        }).ToList(), page.TotalCount, page.Page, page.PageSize);
    }
}

public record SaveShopVoucherCommand(Guid ShopId, Guid? Id, VoucherInput Input) : IRequest<VoucherDto>;

public sealed class SaveShopVoucherValidator : AbstractValidator<SaveShopVoucherCommand>
{
    public SaveShopVoucherValidator() => RuleFor(x => x.Input).SetValidator(new VoucherInputValidator());
}

public sealed class SaveShopVoucherHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<SaveShopVoucherCommand, VoucherDto>
{
    public async Task<VoucherDto> Handle(SaveShopVoucherCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.MarketingManage, ct);
        // Product scope may only name this shop's products
        if (request.Input.ProductIds is { Count: > 0 } productIds)
        {
            var own = await db.Products.CountAsync(p => productIds.Contains(p.Id) && p.ShopId == request.ShopId, ct);
            if (own != productIds.Distinct().Count()) throw new NotFoundException("Không tìm thấy sản phẩm trong shop.");
        }
        Voucher voucher;
        if (request.Id is { } id)
        {
            voucher = await db.Vouchers.FirstOrDefaultAsync(v => v.Id == id && v.Owner == VoucherOwner.Shop && v.ShopId == request.ShopId, ct)
                      ?? throw new NotFoundException("Không tìm thấy voucher.");
            if (Voucher.NormalizeCode(request.Input.Code) != voucher.Code) throw new ConflictException("Không đổi được mã của voucher đã tạo.", "CODE_FIXED");
            voucher.Rename(request.Input.Name);
        }
        else
        {
            voucher = new Voucher(VoucherOwner.Shop, request.ShopId, request.Input.Code, request.Input.Name);
            db.Vouchers.Add(voucher);
        }
        VoucherMapping.Apply(voucher, request.Input);
        await db.SaveChangesAsync(ct);
        return VoucherMapping.ToDto(voucher, null, clock.UtcNow);
    }
}

public record StopShopVoucherCommand(Guid ShopId, Guid Id) : IRequest<VoucherDto>;

public sealed class StopShopVoucherHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<StopShopVoucherCommand, VoucherDto>
{
    public async Task<VoucherDto> Handle(StopShopVoucherCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.MarketingManage, ct);
        var voucher = await db.Vouchers.FirstOrDefaultAsync(v => v.Id == request.Id && v.Owner == VoucherOwner.Shop && v.ShopId == request.ShopId, ct)
                      ?? throw new NotFoundException("Không tìm thấy voucher.");
        voucher.Stop(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return VoucherMapping.ToDto(voucher, null, clock.UtcNow);
    }
}

// ---------- buyer: discover, save, wallet ----------

/// <param name="TierNames">UC62: the CRM tiers the voucher is kept for (empty = every tier)</param>
public record WalletVoucherDto(VoucherDto Voucher, bool Claimed, int UsedByMe, string? Problem, string? ShopSlug = null,
    IReadOnlyList<string>? TierNames = null);

public static class VoucherTiers
{
    /// <summary>Names of the CRM tiers the vouchers are kept for, by tier id.</summary>
    public static async Task<Dictionary<Guid, string>> NamesAsync(IApplicationDbContext db, IEnumerable<Voucher> vouchers, CancellationToken ct)
    {
        var ids = vouchers.SelectMany(v => v.TargetTierIds).Distinct().ToList();
        return ids.Count == 0 ? [] : await db.CustomerTiers.AsNoTracking().Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, ct);
    }

    public static IReadOnlyList<string> Of(Voucher v, Dictionary<Guid, string> names) =>
        v.TargetTierIds.Select(id => names.GetValueOrDefault(id)).OfType<string>().ToList();
}

/// <summary>Public vouchers still running — of the platform, or of one shop (shop page / cart block).</summary>
// UC35: All = the voucher hub (platform and every shop's public vouchers), Q searches name / code / shop name without accents
// ProductId: the vouchers that can apply to this product (M30) — the platform's and its shop's, scope (categories / products) matching
public record AvailableVouchersQuery(Guid? ShopId, bool All = false, string? Q = null, Guid? ProductId = null) : IRequest<IReadOnlyList<WalletVoucherDto>>;

public sealed class AvailableVouchersHandler(IApplicationDbContext db, VoucherEvaluator evaluator, ICurrentUser currentUser, IClock clock)
    : IRequestHandler<AvailableVouchersQuery, IReadOnlyList<WalletVoucherDto>>
{
    public async Task<IReadOnlyList<WalletVoucherDto>> Handle(AvailableVouchersQuery request, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var q = db.Vouchers.AsNoTracking().Where(v => v.IsActive && v.IsPublic && v.EndAt > now);
        var product = request.ProductId is { } productId
            ? await db.Products.AsNoTracking().Where(p => p.Id == productId).Select(p => new { p.Id, p.ShopId, p.CategoryId }).FirstOrDefaultAsync(ct)
              ?? throw new NotFoundException("Không tìm thấy sản phẩm.")
            : null;
        if (product is not null) q = q.Where(v => v.Owner == VoucherOwner.Platform || (v.Owner == VoucherOwner.Shop && v.ShopId == product.ShopId));
        else if (request.ShopId is { } shopId) q = q.Where(v => v.Owner == VoucherOwner.Shop && v.ShopId == shopId);
        else if (request.All) q = q.Where(v => v.Owner == VoucherOwner.Platform
                                               || (v.Owner == VoucherOwner.Shop && db.Shops.Any(s => s.Id == v.ShopId && s.Status == Domain.Shops.ShopStatus.Active)));
        else q = q.Where(v => v.Owner == VoucherOwner.Platform);
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var k = request.Q.Trim().ToLower();
            q = q.Where(v => DbText.Unaccent(v.Name.ToLower()).Contains(DbText.Unaccent(k)) || v.Code.ToLower().Contains(k)
                             || db.Shops.Any(s => s.Id == v.ShopId && DbText.Unaccent(s.Name.ToLower()).Contains(DbText.Unaccent(k))));
        }
        // Platform vouchers first, then the ones ending soonest
        var list = await q.OrderBy(v => v.Owner).ThenBy(v => v.EndAt).ThenBy(v => v.Id).Take(request.All || product is not null ? 100 : 50).ToListAsync(ct);
        // Same coverage rule as checkout (PricingVoucher.Covers): no scope = everything, else the product or its category is named
        if (product is not null)
            list = list.Where(v => (v.CategoryIds.Count == 0 || v.CategoryIds.Contains(product.CategoryId))
                                   && (v.ProductIds.Count == 0 || v.ProductIds.Contains(product.Id))).ToList();
        var shopIds = list.Where(v => v.ShopId != null).Select(v => v.ShopId!.Value).Distinct().ToList();
        var shops = await db.Shops.AsNoTracking().Where(s => shopIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => new { s.Name, s.Slug }, ct);
        var userId = currentUser.UserId;
        var claimed = userId is null ? [] : await db.VoucherClaims.AsNoTracking().Where(c => c.UserId == userId).Select(c => c.VoucherId).ToListAsync(ct);
        var tiers = await VoucherTiers.NamesAsync(db, list, ct);
        var result = new List<WalletVoucherDto>();
        foreach (var v in list)
        {
            var used = userId is null ? 0 : await db.VoucherUserCounters.Where(c => c.VoucherId == v.Id && c.UserId == userId).Select(c => c.UsedCount).FirstOrDefaultAsync(ct);
            var shop = v.ShopId is { } sid ? shops.GetValueOrDefault(sid) : null;
            result.Add(new WalletVoucherDto(VoucherMapping.ToDto(v, shop?.Name, now), claimed.Contains(v.Id), used,
                userId is { } uid ? await evaluator.ProblemAsync(v, uid, ct) : null, shop?.Slug, VoucherTiers.Of(v, tiers)));
        }
        return result;
    }
}

public record ClaimVoucherCommand(Guid VoucherId) : IRequest<Unit>;

public sealed class ClaimVoucherHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock) : IRequestHandler<ClaimVoucherCommand, Unit>
{
    public async Task<Unit> Handle(ClaimVoucherCommand request, CancellationToken ct)
    {
        var userId = UserGuard.Require(currentUser);
        var now = clock.UtcNow;
        if (!await db.Vouchers.AnyAsync(v => v.Id == request.VoucherId && v.IsActive && v.IsPublic && v.EndAt > now, ct))
            throw new NotFoundException("Không tìm thấy voucher.");
        if (await db.VoucherClaims.AnyAsync(c => c.VoucherId == request.VoucherId && c.UserId == userId, ct)) return Unit.Value;
        db.VoucherClaims.Add(new VoucherClaim(request.VoucherId, userId, now));
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (ConflictException ce) when (ce.Constraint == "ux_voucher_claims")
        {
            // A parallel click saved it first — same end state
        }
        return Unit.Value;
    }
}

public enum WalletTab
{
    Valid,
    ExpiringSoon,
    Used,
    Expired,
}

public record MyVouchersQuery(WalletTab Tab = WalletTab.Valid) : IRequest<IReadOnlyList<WalletVoucherDto>>;

public sealed class MyVouchersHandler(IApplicationDbContext db, VoucherEvaluator evaluator, ICurrentUser currentUser, IClock clock)
    : IRequestHandler<MyVouchersQuery, IReadOnlyList<WalletVoucherDto>>
{
    public async Task<IReadOnlyList<WalletVoucherDto>> Handle(MyVouchersQuery request, CancellationToken ct)
    {
        var userId = UserGuard.Require(currentUser);
        var now = clock.UtcNow;
        var soon = now.AddDays(3);
        var rows = await (from c in db.VoucherClaims.AsNoTracking()
                          join v in db.Vouchers.AsNoTracking() on c.VoucherId equals v.Id
                          where c.UserId == userId
                          select new
                          {
                              Voucher = v,
                              Used = db.VoucherUserCounters.Where(u => u.VoucherId == v.Id && u.UserId == userId).Select(u => u.UsedCount).FirstOrDefault(),
                              ShopName = db.Shops.Where(s => s.Id == v.ShopId).Select(s => s.Name).FirstOrDefault(),
                          }).ToListAsync(ct);
        var filtered = request.Tab switch
        {
            WalletTab.Used => rows.Where(r => r.Used >= r.Voucher.PerUserLimit),
            WalletTab.Expired => rows.Where(r => r.Used < r.Voucher.PerUserLimit && (!r.Voucher.IsActive || r.Voucher.EndAt <= now)),
            WalletTab.ExpiringSoon => rows.Where(r => r.Used < r.Voucher.PerUserLimit && r.Voucher.IsActive && r.Voucher.EndAt > now && r.Voucher.EndAt <= soon),
            _ => rows.Where(r => r.Used < r.Voucher.PerUserLimit && r.Voucher.IsActive && r.Voucher.EndAt > now),
        };
        var shown = filtered.OrderBy(r => r.Voucher.EndAt).ThenBy(r => r.Voucher.Id).ToList();
        var tiers = await VoucherTiers.NamesAsync(db, shown.Select(r => r.Voucher), ct);
        var result = new List<WalletVoucherDto>();
        foreach (var r in shown)
            result.Add(new WalletVoucherDto(VoucherMapping.ToDto(r.Voucher, r.ShopName, now), true, r.Used,
                request.Tab is WalletTab.Valid or WalletTab.ExpiringSoon ? await evaluator.ProblemAsync(r.Voucher, userId, ct) : null,
                TierNames: VoucherTiers.Of(r.Voucher, tiers)));
        return result;
    }
}

/// <summary>UC62 quyền lợi (Phase 17 item 30): the buyer's CRM tier, its declared benefits and the vouchers kept for that tier.</summary>
public record MyCustomerTierDto(Guid Id, string Name, string Color, string? IconUrl, string? Benefits, IReadOnlyList<WalletVoucherDto> Vouchers);

public record MyCustomerTierQuery : IRequest<MyCustomerTierDto?>;

public sealed class MyCustomerTierHandler(IApplicationDbContext db, VoucherEvaluator evaluator, ICurrentUser currentUser, IClock clock)
    : IRequestHandler<MyCustomerTierQuery, MyCustomerTierDto?>
{
    public async Task<MyCustomerTierDto?> Handle(MyCustomerTierQuery request, CancellationToken ct)
    {
        var userId = UserGuard.Require(currentUser);
        var now = clock.UtcNow;
        var tier = await (from p in db.CustomerProfiles.AsNoTracking()
                          join t in db.CustomerTiers.AsNoTracking() on p.TierId equals t.Id
                          where p.UserId == userId && t.IsActive
                          select t).FirstOrDefaultAsync(ct);
        if (tier is null) return null;
        var vouchers = await db.Vouchers.AsNoTracking().Where(v => v.IsActive && v.IsPublic && v.EndAt > now && v.TargetTierIds.Contains(tier.Id))
            .OrderBy(v => v.EndAt).ThenBy(v => v.Id).Take(50).ToListAsync(ct);
        var ids = vouchers.Select(v => v.Id).ToList();
        var shopIds = vouchers.Where(v => v.ShopId != null).Select(v => v.ShopId!.Value).Distinct().ToList();
        var shops = await db.Shops.AsNoTracking().Where(s => shopIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => new { s.Name, s.Slug }, ct);
        var claimed = await db.VoucherClaims.AsNoTracking().Where(c => c.UserId == userId && ids.Contains(c.VoucherId)).Select(c => c.VoucherId).ToListAsync(ct);
        var used = await db.VoucherUserCounters.AsNoTracking().Where(c => c.UserId == userId && ids.Contains(c.VoucherId))
            .ToDictionaryAsync(c => c.VoucherId, c => c.UsedCount, ct);
        var names = await VoucherTiers.NamesAsync(db, vouchers, ct);
        var rows = new List<WalletVoucherDto>();
        foreach (var v in vouchers)
        {
            var shop = v.ShopId is { } sid ? shops.GetValueOrDefault(sid) : null;
            rows.Add(new WalletVoucherDto(VoucherMapping.ToDto(v, shop?.Name, now), claimed.Contains(v.Id), used.GetValueOrDefault(v.Id),
                await evaluator.ProblemAsync(v, userId, ct), shop?.Slug, VoucherTiers.Of(v, names)));
        }
        return new MyCustomerTierDto(tier.Id, tier.Name, tier.Color, tier.IconUrl, tier.Benefits, rows);
    }
}

// ---------- ShopHub Xu ----------

public record CoinEntryDto(Guid Id, long Delta, CoinReason Reason, string? Note, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt);

public record CoinWalletDto(long Balance, long ExpiringSoon, PagedResult<CoinEntryDto> History);

public record MyCoinsQuery(int Page = 1, int PageSize = 20) : IRequest<CoinWalletDto>, IPagedRequest;

public sealed class MyCoinsValidator : AbstractValidator<MyCoinsQuery>
{
    public MyCoinsValidator() => this.ApplyPagingRules();
}

public sealed class MyCoinsHandler(IApplicationDbContext db, CoinWallet wallet, ICurrentUser currentUser, IClock clock) : IRequestHandler<MyCoinsQuery, CoinWalletDto>
{
    public async Task<CoinWalletDto> Handle(MyCoinsQuery request, CancellationToken ct)
    {
        var userId = UserGuard.Require(currentUser);
        var soon = clock.UtcNow.AddDays(30);
        var balance = await wallet.BalanceAsync(userId, ct);
        var expiring = await wallet.ExpiringAsync(userId, soon, ct);
        var history = await db.CoinLedger.AsNoTracking().Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id)
            .ToPagedResultAsync(c => new CoinEntryDto(c.Id, c.Delta, c.Reason, c.Note, c.CreatedAt, c.ExpiresAt), request, ct);
        return new CoinWalletDto(balance, Math.Min(balance, expiring), history);
    }
}

/// <summary>Admin adjustment (support gestures, demo data). Taking coins away can never push the balance below zero.</summary>
public record GrantCoinsCommand(Guid UserId, long Delta, string Reason) : IRequest<long>;

public sealed class GrantCoinsValidator : AbstractValidator<GrantCoinsCommand>
{
    public GrantCoinsValidator()
    {
        RuleFor(x => x.Delta).NotEqual(0).WithMessage("Số xu phải khác 0.").InclusiveBetween(-10_000_000, 10_000_000).WithMessage("Mỗi lần tối đa 10.000.000 xu.");
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Vui lòng nhập lý do.").MaximumLength(300).WithMessage("Lý do tối đa 300 ký tự.");
    }
}

public sealed class GrantCoinsHandler(IApplicationDbContext db, CoinWallet wallet, ISystemParameters parameters, ICurrentUser currentUser, IClock clock)
    : IRequestHandler<GrantCoinsCommand, long>
{
    public async Task<long> Handle(GrantCoinsCommand request, CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.Id == request.UserId, ct)) throw new NotFoundException("Không tìm thấy người dùng.");
        var now = clock.UtcNow;
        var days = await parameters.GetIntAsync(ParameterKeys.CoinExpiryDays, ct);
        return await db.InLockedTransactionAsync($"coins:{request.UserId}", async () =>
        {
            var balance = await wallet.BalanceAsync(request.UserId, ct);
            if (balance + request.Delta < 0) throw new ConflictException($"Người dùng chỉ còn {balance} xu.", "COINS_NEGATIVE");
            db.CoinLedger.Add(new CoinEntry(request.UserId, request.Delta, CoinReason.AdminGrant, "admin", currentUser.UserId,
                request.Delta > 0 ? now.AddDays(days) : null, request.Reason.Trim(), now));
            await db.SaveChangesAsync(ct);
            return balance + request.Delta;
        }, ct);
    }
}
