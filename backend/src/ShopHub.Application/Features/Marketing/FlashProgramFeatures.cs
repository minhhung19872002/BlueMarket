using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Common;
using ShopHub.Domain.Promo;

namespace ShopHub.Application.Features.Marketing;

// UC59 chương trình Flash Sale (CRM): danh sách có tìm kiếm / lọc, thêm sản phẩm trực tiếp, sao chép, xoá, đổi trạng thái

public enum FlashProgramState { Upcoming, Running, Ended, Cancelled }

public record FlashProgramRowDto(Guid Id, string? Name, DateTimeOffset StartAt, DateTimeOffset EndAt, FlashSlotStatus Status, string State, int Items,
    int Pending, int Quota, int Sold);

public record FlashProgramsQuery(string? Q, FlashProgramState? State, DateOnly? From, DateOnly? To, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<FlashProgramRowDto>>, IPagedRequest;

public sealed class FlashProgramsValidator : AbstractValidator<FlashProgramsQuery>
{
    public FlashProgramsValidator() => this.ApplyPagingRules();
}

public sealed class FlashProgramsHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<FlashProgramsQuery, PagedResult<FlashProgramRowDto>>
{
    public async Task<PagedResult<FlashProgramRowDto>> Handle(FlashProgramsQuery r, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var q = db.FlashSaleSlots.AsNoTracking().Where(s => s.Owner == FlashSaleOwner.Platform);
        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var k = r.Q.Trim().ToLower();
            q = q.Where(s => s.Name != null && DbText.Unaccent(s.Name.ToLower()).Contains(DbText.Unaccent(k)));
        }
        if (r.From is { } from)
        {
            var since = VietnamTime.StartOf(from);
            q = q.Where(s => s.StartAt >= since);
        }
        if (r.To is { } to)
        {
            var until = VietnamTime.StartOf(to.AddDays(1));
            q = q.Where(s => s.StartAt < until);
        }
        q = r.State switch
        {
            FlashProgramState.Upcoming => q.Where(s => s.Status == FlashSlotStatus.Open && s.StartAt > now),
            FlashProgramState.Running => q.Where(s => s.Status == FlashSlotStatus.Open && s.StartAt <= now && s.EndAt > now),
            FlashProgramState.Ended => q.Where(s => s.Status == FlashSlotStatus.Open && s.EndAt <= now),
            FlashProgramState.Cancelled => q.Where(s => s.Status == FlashSlotStatus.Cancelled),
            _ => q,
        };
        var page = await q.OrderByDescending(s => s.StartAt).ThenBy(s => s.Id).ToPagedResultAsync(s => new
        {
            s.Id, s.Name, s.StartAt, s.EndAt, s.Status,
            Items = db.FlashSaleItems.Count(i => i.SlotId == s.Id && i.Status == FlashItemStatus.Approved),
            Pending = db.FlashSaleItems.Count(i => i.SlotId == s.Id && i.Status == FlashItemStatus.Pending),
            Quota = db.FlashSaleItems.Where(i => i.SlotId == s.Id && i.Status == FlashItemStatus.Approved).Sum(i => (int?)i.Quota) ?? 0,
            Sold = db.FlashSaleItems.Where(i => i.SlotId == s.Id).Sum(i => (int?)i.Sold) ?? 0,
        }, r, ct);
        return new PagedResult<FlashProgramRowDto>(page.Items.Select(s => new FlashProgramRowDto(s.Id, s.Name, s.StartAt, s.EndAt, s.Status,
            MarketingViews.State(s.StartAt, s.EndAt, s.Status == FlashSlotStatus.Cancelled, now), s.Items, s.Pending, s.Quota, s.Sold)).ToList(),
            page.TotalCount, page.Page, page.PageSize);
    }
}

public record FlashProgramQuery(Guid Id) : IRequest<FlashSlotDto>;

public sealed class FlashProgramHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<FlashProgramQuery, FlashSlotDto>
{
    public async Task<FlashSlotDto> Handle(FlashProgramQuery r, CancellationToken ct)
    {
        var s = await db.FlashSaleSlots.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.Id && x.Owner == FlashSaleOwner.Platform, ct)
                ?? throw new NotFoundException("Không tìm thấy Flash Sale.");
        var items = await db.FlashSaleItems.AsNoTracking().Where(i => i.SlotId == s.Id).OrderBy(i => i.CreatedAt).ToListAsync(ct);
        return new FlashSlotDto(s.Id, s.Owner, null, s.StartAt, s.EndAt, s.MinDiscountBp, s.MinRating, s.CategoryIds, s.Status,
            MarketingViews.State(s.StartAt, s.EndAt, s.Status == FlashSlotStatus.Cancelled, clock.UtcNow), await FlashViews.ItemsAsync(db, items, ct), s.Name);
    }
}

public record RenameFlashProgramCommand(Guid Id, string? Name) : IRequest<Unit>;

public sealed class RenameFlashProgramHandler(IApplicationDbContext db) : IRequestHandler<RenameFlashProgramCommand, Unit>
{
    public async Task<Unit> Handle(RenameFlashProgramCommand r, CancellationToken ct)
    {
        var slot = await db.FlashSaleSlots.FirstOrDefaultAsync(s => s.Id == r.Id && s.Owner == FlashSaleOwner.Platform, ct)
                   ?? throw new NotFoundException("Không tìm thấy Flash Sale.");
        slot.Rename(r.Name);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record AddFlashProgramItemsCommand(Guid Id, IReadOnlyList<FlashItemInput> Items) : IRequest<int>;

public sealed class AddFlashProgramItemsValidator : AbstractValidator<AddFlashProgramItemsCommand>
{
    public AddFlashProgramItemsValidator() =>
        RuleFor(x => x.Items).NotEmpty().WithMessage("Vui lòng chọn ít nhất một sản phẩm.").Must(i => i is null || i.Count <= 100)
            .WithMessage("Tối đa 100 phân loại mỗi lần.");
}

/// <summary>
/// UC59 Tạo chương trình — danh sách sản phẩm + giá Flash + số lượng + giới hạn / người: the CRM puts SKUs of any shop
/// into the platform slot directly; they go live at once (no registration review). Price must be below the normal price.
/// </summary>
public sealed class AddFlashProgramItemsHandler(IApplicationDbContext db, FlashSaleQuota quota, IClock clock) : IRequestHandler<AddFlashProgramItemsCommand, int>
{
    public async Task<int> Handle(AddFlashProgramItemsCommand r, CancellationToken ct)
    {
        var now = clock.UtcNow;
        List<FlashSaleItem> added = [];
        await using (var tx = await db.BeginTransactionAsync(ct))
        {
            var slot = await db.FlashSaleSlots.FirstOrDefaultAsync(s => s.Id == r.Id && s.Owner == FlashSaleOwner.Platform, ct)
                       ?? throw new NotFoundException("Không tìm thấy Flash Sale.");
            if (slot.Status != FlashSlotStatus.Open || slot.EndAt <= now) throw new ConflictException("Flash Sale đã kết thúc hoặc đã huỷ.", "SLOT_OVER");
            var existing = await db.FlashSaleItems.Where(i => i.SlotId == slot.Id).Select(i => i.SkuId).ToListAsync(ct);
            if (r.Items.Any(i => existing.Contains(i.SkuId))) throw new BusinessRuleException("Có phân loại đã nằm trong Flash Sale này.");
            var skus = await MarketingViews.SkusAsync(db, r.Items.Select(i => i.SkuId).Distinct().ToList(), ct);
            if (skus.Count != r.Items.Select(i => i.SkuId).Distinct().Count()) throw new NotFoundException("Có phân loại không tồn tại hoặc đã ngừng bán.");
            foreach (var group in r.Items.GroupBy(i => skus[i.SkuId].ShopId))
            {
                var items = await FlashRegistration.BuildAsync(db, slot, group.Key, group.ToList(), enforceCriteria: false, now, ct);
                foreach (var item in items)
                {
                    item.Approve(now);
                    db.FlashSaleItems.Add(item);
                    FlashViews.GoLive(db, slot, item);
                }
                added.AddRange(items);
            }
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        foreach (var item in added) await quota.ReloadAsync(item.Id, ct);
        return added.Count;
    }
}

public record RemoveFlashProgramItemCommand(Guid Id, Guid ItemId) : IRequest<Unit>;

/// <summary>Takes an unsold item out of the programme (its price programme ends).</summary>
public sealed class RemoveFlashProgramItemHandler(IApplicationDbContext db) : IRequestHandler<RemoveFlashProgramItemCommand, Unit>
{
    public async Task<Unit> Handle(RemoveFlashProgramItemCommand r, CancellationToken ct)
    {
        var item = await db.FlashSaleItems.FirstOrDefaultAsync(i => i.Id == r.ItemId && i.SlotId == r.Id, ct) ?? throw new NotFoundException("Không tìm thấy sản phẩm.");
        if (item.Sold > 0) throw new BusinessRuleException("Sản phẩm đã có người mua trong Flash Sale, không gỡ được.");
        await FlashPrograms.RetireAsync(db, [item.Id], ct);
        db.FlashSaleItems.Remove(item);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

internal static class FlashPrograms
{
    public static async Task RetireAsync(IApplicationDbContext db, IReadOnlyList<Guid> itemIds, CancellationToken ct)
    {
        foreach (var program in await db.PricePrograms.Where(p => p.Kind == PriceProgramKind.PlatformFlash && itemIds.Contains(p.RefId) && p.IsActive).ToListAsync(ct))
            program.Deactivate();
    }

    public static DateTimeOffset StartOf(DateOnly date, int hour) =>
        new DateTimeOffset(date.ToDateTime(new TimeOnly(hour, 0)), TimeSpan.FromHours(7)).ToUniversalTime();
}

public record CopyFlashProgramCommand(Guid Id, DateOnly Date, int Hour) : IRequest<Guid>;

/// <summary>
/// UC59 Sao chép: same name (+ "bản sao"), criteria and products at a new hour. Copied products are pending — prices and
/// stock may have moved since — and go live once approved.
/// </summary>
public sealed class CopyFlashProgramHandler(IApplicationDbContext db, ISystemParameters parameters, IClock clock) : IRequestHandler<CopyFlashProgramCommand, Guid>
{
    public async Task<Guid> Handle(CopyFlashProgramCommand r, CancellationToken ct)
    {
        var source = await db.FlashSaleSlots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == r.Id && s.Owner == FlashSaleOwner.Platform, ct)
                     ?? throw new NotFoundException("Không tìm thấy Flash Sale.");
        var hours = (await parameters.GetStringAsync(ParameterKeys.FlashSlotHours, ct))
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToList();
        if (!hours.Contains(r.Hour)) throw new BusinessRuleException($"Khung Flash Sale chỉ mở lúc {string.Join(", ", hours.Select(h => $"{h:00}:00"))}.");
        var start = FlashPrograms.StartOf(r.Date, r.Hour);
        var now = clock.UtcNow;
        var end = start + (source.EndAt - source.StartAt);
        if (end <= now) throw new BusinessRuleException("Khung giờ này đã qua.");
        // L304: same lock as create / move
        await using var tx = await db.BeginTransactionAsync(ct);
        await db.LockAsync("flash-platform-slots", ct);
        if (await db.FlashSaleSlots.AnyAsync(s => s.Owner == FlashSaleOwner.Platform && s.Status == FlashSlotStatus.Open && s.StartAt == start, ct))
            throw new ConflictException("Đã có khung Flash Sale của sàn ở giờ này.", "SLOT_EXISTS");
        var copy = new FlashSaleSlot(FlashSaleOwner.Platform, null, start, end, source.MinDiscountBp, source.MinRating, source.CategoryIds, now);
        copy.Rename(source.Name is null ? null : $"{source.Name} (bản sao)");
        db.FlashSaleSlots.Add(copy);
        var items = await db.FlashSaleItems.AsNoTracking().Where(i => i.SlotId == source.Id && i.Status != FlashItemStatus.Rejected).ToListAsync(ct);
        foreach (var i in items)
            db.FlashSaleItems.Add(new FlashSaleItem(copy.Id, i.SkuId, i.ProductId, i.ShopId, i.FlashPrice, i.Quota, i.PerUserLimit, now));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return copy.Id;
    }
}

public record RescheduleFlashProgramCommand(Guid Id, DateOnly Date, int Hour) : IRequest<Unit>;

/// <summary>
/// UC59 Sửa khung giờ (Phase 17 item 28): an upcoming programme moves to another opening hour, same length; the flash prices of
/// its live products move with it. A running or ended one is refused with the reason (FlashSaleSlot.MoveProgram).
/// </summary>
public sealed class RescheduleFlashProgramHandler(IApplicationDbContext db, ISystemParameters parameters, IClock clock)
    : IRequestHandler<RescheduleFlashProgramCommand, Unit>
{
    public async Task<Unit> Handle(RescheduleFlashProgramCommand r, CancellationToken ct)
    {
        var hours = (await parameters.GetStringAsync(ParameterKeys.FlashSlotHours, ct))
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToList();
        if (!hours.Contains(r.Hour)) throw new BusinessRuleException($"Khung Flash Sale chỉ mở lúc {string.Join(", ", hours.Select(h => $"{h:00}:00"))}.");
        var start = FlashPrograms.StartOf(r.Date, r.Hour);
        await using var tx = await db.BeginTransactionAsync(ct);
        // One move at a time across the platform's slots (two programmes moved to the same hour at once)
        await db.LockAsync("flash-platform-slots", ct);
        var slot = await db.FlashSaleSlots.FirstOrDefaultAsync(s => s.Id == r.Id && s.Owner == FlashSaleOwner.Platform, ct)
                   ?? throw new NotFoundException("Không tìm thấy Flash Sale.");
        if (start == slot.StartAt) return Unit.Value;
        slot.MoveProgram(start, start + (slot.EndAt - slot.StartAt), clock.UtcNow);
        if (await db.FlashSaleSlots.AnyAsync(s => s.Id != slot.Id && s.Owner == FlashSaleOwner.Platform && s.Status == FlashSlotStatus.Open && s.StartAt == start, ct))
            throw new ConflictException("Đã có khung Flash Sale của sàn ở giờ này.", "SLOT_EXISTS");
        var itemIds = await db.FlashSaleItems.Where(i => i.SlotId == slot.Id).Select(i => i.Id).ToListAsync(ct);
        foreach (var p in await db.PricePrograms.Where(p => p.Kind == PriceProgramKind.PlatformFlash && p.IsActive && itemIds.Contains(p.RefId)).ToListAsync(ct))
            p.Reset(p.Price, slot.StartAt, slot.EndAt);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Unit.Value;
    }
}

public record SetFlashProgramStatusCommand(Guid Id, bool Open) : IRequest<Unit>;

/// <summary>UC59 Thay đổi trạng thái: cancelling ends the flash prices at once; reopening (before the end) brings the approved ones back.</summary>
public sealed class SetFlashProgramStatusHandler(IApplicationDbContext db, FlashSaleQuota quota, IClock clock) : IRequestHandler<SetFlashProgramStatusCommand, Unit>
{
    public async Task<Unit> Handle(SetFlashProgramStatusCommand r, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var slot = await db.FlashSaleSlots.FirstOrDefaultAsync(s => s.Id == r.Id && s.Owner == FlashSaleOwner.Platform, ct)
                   ?? throw new NotFoundException("Không tìm thấy Flash Sale.");
        var approved = await db.FlashSaleItems.Where(i => i.SlotId == slot.Id && i.Status == FlashItemStatus.Approved).ToListAsync(ct);
        if (r.Open)
        {
            if (slot.Status == FlashSlotStatus.Open) return Unit.Value;
            slot.Reopen(now);
            foreach (var item in approved) FlashViews.GoLive(db, slot, item);
        }
        else
        {
            if (slot.Status == FlashSlotStatus.Cancelled) return Unit.Value;
            slot.Cancel();
            await FlashPrograms.RetireAsync(db, approved.Select(i => i.Id).ToList(), ct);
        }
        await db.SaveChangesAsync(ct);
        if (r.Open) foreach (var item in approved) await quota.ReloadAsync(item.Id, ct);
        return Unit.Value;
    }
}

public record DeleteFlashProgramCommand(Guid Id) : IRequest<Unit>;

/// <summary>UC59 Xoá: only a programme nothing was sold in (spec 4); otherwise cancel it.</summary>
public sealed class DeleteFlashProgramHandler(IApplicationDbContext db) : IRequestHandler<DeleteFlashProgramCommand, Unit>
{
    public async Task<Unit> Handle(DeleteFlashProgramCommand r, CancellationToken ct)
    {
        var slot = await db.FlashSaleSlots.FirstOrDefaultAsync(s => s.Id == r.Id && s.Owner == FlashSaleOwner.Platform, ct)
                   ?? throw new NotFoundException("Không tìm thấy Flash Sale.");
        var items = await db.FlashSaleItems.Where(i => i.SlotId == slot.Id).ToListAsync(ct);
        if (items.Any(i => i.Sold > 0)) throw new BusinessRuleException("Flash Sale đã có đơn hàng — chỉ huỷ được, không xoá.");
        await FlashPrograms.RetireAsync(db, items.Select(i => i.Id).ToList(), ct);
        db.FlashSaleItems.RemoveRange(items);
        db.FlashSaleSlots.Remove(slot);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record PlatformSkuDto(Guid SkuId, Guid ProductId, string ProductName, string? Variant, long Price, int Available, double Rating, string ShopName);

public record PlatformSkusQuery(string? Q) : IRequest<IReadOnlyList<PlatformSkuDto>>;

/// <summary>SKUs on sale in any shop (product name / SKU code, without accents) for the CRM to put into a Flash Sale.</summary>
public sealed class PlatformSkusHandler(IApplicationDbContext db) : IRequestHandler<PlatformSkusQuery, IReadOnlyList<PlatformSkuDto>>
{
    public async Task<IReadOnlyList<PlatformSkuDto>> Handle(PlatformSkusQuery request, CancellationToken ct)
    {
        var k = request.Q?.Trim().ToLower() ?? "";
        var rows = await (from s in db.Skus.AsNoTracking()
                          join p in db.Products.AsNoTracking() on s.ProductId equals p.Id
                          join sh in db.Shops.AsNoTracking() on p.ShopId equals sh.Id
                          where p.Status == Domain.Catalog.ProductStatus.Active && s.IsActive
                                && (k == "" || DbText.Unaccent(p.Name.ToLower()).Contains(DbText.Unaccent(k)) || (s.SellerSku != null && s.SellerSku.ToLower().Contains(k)))
                          orderby p.Name, s.Price, s.Id
                          select new { s.Id, Available = s.Stock - s.Reserved, ShopName = sh.Name }).Take(50).ToListAsync(ct);
        var skus = await MarketingViews.SkusAsync(db, rows.Select(i => i.Id).ToList(), ct);
        return rows.Where(i => skus.ContainsKey(i.Id)).Select(i =>
        {
            var x = skus[i.Id];
            return new PlatformSkuDto(i.Id, x.ProductId, x.Name, x.Variant, x.Price, i.Available, x.Rating, i.ShopName);
        }).ToList();
    }
}
