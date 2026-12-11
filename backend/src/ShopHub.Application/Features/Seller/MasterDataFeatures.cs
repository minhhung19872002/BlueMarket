using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Security;
using ShopHub.Domain.Catalog;
using ShopHub.Domain.Common;

namespace ShopHub.Application.Features.Seller;

// UC13 màu / UC14 đơn vị tính / UC15 kệ hàng / UC16 size — one shape for the four shop lists

public record MasterItemDto(Guid Id, MasterDataKind Kind, string? Code, string Name, string? Hex, string? Group, string? BaseUnit,
    decimal? ConversionFactor, Guid? WarehouseId, string? WarehouseName, string? Location, bool IsActive, int SortOrder, bool FromSystem,
    DateTimeOffset CreatedAt);

public record MasterItemInput(string? Code, string Name, string? Hex, string? Group, string? BaseUnit, decimal? ConversionFactor,
    Guid? WarehouseId, string? Location, bool IsActive = true, int SortOrder = 0);

public record ListShopMasterItemsQuery(Guid ShopId, MasterDataKind Kind, string? Keyword, bool? IsActive, int Page = 1,
    int PageSize = PagingLimits.DefaultPageSize) : IRequest<PagedResult<MasterItemDto>>, IPagedRequest;

public sealed class ListShopMasterItemsValidator : AbstractValidator<ListShopMasterItemsQuery>
{
    public ListShopMasterItemsValidator() => this.ApplyPagingRules();
}

public sealed class ListShopMasterItemsHandler(IApplicationDbContext db, SellerAccess access)
    : IRequestHandler<ListShopMasterItemsQuery, PagedResult<MasterItemDto>>
{
    public async Task<PagedResult<MasterItemDto>> Handle(ListShopMasterItemsQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.ProductView, ct);
        var query = db.ShopMasterItems.AsNoTracking().Where(x => x.ShopId == request.ShopId && x.Kind == request.Kind);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var k = request.Keyword.Trim().ToLower();
            query = query.Where(x => DbText.Unaccent(x.Name.ToLower()).Contains(DbText.Unaccent(k)) || (x.Code != null && x.Code.ToLower().Contains(k)));
        }
        if (request.IsActive is { } active) query = query.Where(x => x.IsActive == active);
        return await query.OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ThenBy(x => x.Id).ToPagedResultAsync(x => new MasterItemDto(
            x.Id, x.Kind, x.Code, x.Name, x.Hex, x.Group, x.BaseUnit, x.ConversionFactor, x.WarehouseId,
            db.ShopWarehouses.Where(w => w.Id == x.WarehouseId).Select(w => w.Name).FirstOrDefault(),
            x.Location, x.IsActive, x.SortOrder, x.SystemItemId != null, x.CreatedAt), request, ct);
    }
}

public record SaveShopMasterItemCommand(Guid ShopId, MasterDataKind Kind, Guid? Id, MasterItemInput Item) : IRequest<Guid>, IMasterItemCommand;

/// <summary>Field rules shared by the shop and platform save commands (not a validator itself: DI scans those).</summary>
public interface IMasterItemCommand
{
    MasterDataKind Kind { get; }
    MasterItemInput Item { get; }
}

public static class MasterItemRules
{
    public static void ApplyMasterItemRules<T>(this AbstractValidator<T> v) where T : IMasterItemCommand
    {
        v.RuleFor(x => x.Item).NotNull().WithMessage("Thiếu dữ liệu.");
        v.When(x => x.Item is not null, () =>
        {
            v.RuleFor(x => x.Item.Name).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Vui lòng nhập tên.")
                .MaximumLength(MasterDataFields.MaxNameLength).WithMessage($"Tên tối đa {MasterDataFields.MaxNameLength} ký tự.");
            v.RuleFor(x => x.Item.Code).MaximumLength(MasterDataFields.MaxCodeLength).WithMessage($"Mã tối đa {MasterDataFields.MaxCodeLength} ký tự.");
            v.RuleFor(x => x.Item.Hex).NotEmpty().WithMessage("Vui lòng chọn mã màu.")
                .Matches("^#[0-9A-Fa-f]{6}$").WithMessage("Mã màu HEX dạng #RRGGBB.").When(x => x.Kind == MasterDataKind.Color);
            v.RuleFor(x => x.Item.ConversionFactor).GreaterThan(0).WithMessage("Hệ số quy đổi phải lớn hơn 0.")
                .When(x => x.Kind == MasterDataKind.Unit);
            v.RuleFor(x => x.Item.BaseUnit).NotEmpty().WithMessage("Quy đổi cần đơn vị gốc (VD 1 thùng = 24 lon).")
                .When(x => x.Kind == MasterDataKind.Unit && x.Item.ConversionFactor is not null);
            v.RuleFor(x => x.Item.Group).MaximumLength(50).WithMessage("Nhóm tối đa 50 ký tự.");
            v.RuleFor(x => x.Item.BaseUnit).MaximumLength(30).WithMessage("Đơn vị gốc tối đa 30 ký tự.");
            v.RuleFor(x => x.Item.Location).MaximumLength(200).WithMessage("Vị trí tối đa 200 ký tự.");
        });
    }
}

public sealed class SaveShopMasterItemValidator : AbstractValidator<SaveShopMasterItemCommand>
{
    public SaveShopMasterItemValidator() => this.ApplyMasterItemRules();
}

public sealed class SaveShopMasterItemHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<SaveShopMasterItemCommand, Guid>
{
    public const int MaxPerKind = 1000;

    public async Task<Guid> Handle(SaveShopMasterItemCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.ProductManage, ct);
        var input = request.Item;
        var name = input.Name?.Trim() ?? "";
        var code = string.IsNullOrWhiteSpace(input.Code) ? null : input.Code.Trim().ToUpperInvariant();
        var siblings = db.ShopMasterItems.Where(x => x.ShopId == request.ShopId && x.Kind == request.Kind && x.Id != request.Id);
        if (await siblings.AnyAsync(x => x.Name.ToLower() == name.ToLower(), ct))
            throw new ConflictException("Đã có mục cùng tên.", "MASTER_ITEM_EXISTS");
        if (code is not null && await siblings.AnyAsync(x => x.Code == code, ct))
            throw new ConflictException("Đã có mục cùng mã.", "MASTER_ITEM_CODE_EXISTS");
        if (request.Kind == MasterDataKind.Shelf && input.WarehouseId is { } wid
            && !await db.ShopWarehouses.AnyAsync(w => w.Id == wid && w.ShopId == request.ShopId, ct))
            throw new NotFoundException("Không tìm thấy chi nhánh / kho.");

        ShopMasterItem item;
        if (request.Id is { } id)
        {
            item = await db.ShopMasterItems.FirstOrDefaultAsync(x => x.Id == id && x.ShopId == request.ShopId && x.Kind == request.Kind, ct)
                   ?? throw new NotFoundException("Không tìm thấy mục.");
        }
        else
        {
            if (await db.ShopMasterItems.CountAsync(x => x.ShopId == request.ShopId && x.Kind == request.Kind, ct) >= MaxPerKind)
                throw new BusinessRuleException($"Mỗi danh mục tối đa {MaxPerKind} mục.");
            item = new ShopMasterItem(request.ShopId, request.Kind);
            db.ShopMasterItems.Add(item);
        }
        item.Update(code, name, input.Hex, input.Group, input.BaseUnit, input.ConversionFactor, input.WarehouseId, input.Location,
            input.IsActive, input.SortOrder);
        await db.SaveChangesAsync(ct);
        return item.Id;
    }
}

public record SetShopMasterItemsActiveCommand(Guid ShopId, MasterDataKind Kind, IReadOnlyList<Guid> Ids, bool IsActive) : IRequest<int>;

public sealed class SetShopMasterItemsActiveHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<SetShopMasterItemsActiveCommand, int>
{
    public async Task<int> Handle(SetShopMasterItemsActiveCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.ProductManage, ct);
        var items = await db.ShopMasterItems
            .Where(x => x.ShopId == request.ShopId && x.Kind == request.Kind && request.Ids.Contains(x.Id)).ToListAsync(ct);
        foreach (var item in items) item.SetActive(request.IsActive);
        await db.SaveChangesAsync(ct);
        return items.Count;
    }
}

public record DeleteShopMasterItemsCommand(Guid ShopId, MasterDataKind Kind, IReadOnlyList<Guid> Ids) : IRequest<int>;

public sealed class DeleteShopMasterItemsHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<DeleteShopMasterItemsCommand, int>
{
    public async Task<int> Handle(DeleteShopMasterItemsCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.ProductManage, ct);
        // TODO-CONFIRM(Q15): products and stock lines do not reference these lists yet; once they do, refuse deleting an item in use
        var items = await db.ShopMasterItems
            .Where(x => x.ShopId == request.ShopId && x.Kind == request.Kind && request.Ids.Contains(x.Id)).ToListAsync(ct);
        foreach (var item in items) item.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return items.Count;
    }
}

// "Thêm mới từ dữ liệu có sẵn của hệ thống": pick from the platform list, skip what the shop already has

public record SystemMasterItemDto(Guid Id, MasterDataKind Kind, string? Code, string Name, string? Hex, string? Group, string? BaseUnit,
    decimal? ConversionFactor, string? Location, bool IsActive, int SortOrder, bool AlreadyAdded);

public record ListSystemMasterItemsForShopQuery(Guid ShopId, MasterDataKind Kind, string? Keyword) : IRequest<IReadOnlyList<SystemMasterItemDto>>;

public sealed class ListSystemMasterItemsForShopHandler(IApplicationDbContext db, SellerAccess access)
    : IRequestHandler<ListSystemMasterItemsForShopQuery, IReadOnlyList<SystemMasterItemDto>>
{
    public async Task<IReadOnlyList<SystemMasterItemDto>> Handle(ListSystemMasterItemsForShopQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.ProductView, ct);
        var query = db.SystemMasterItems.AsNoTracking().Where(x => x.Kind == request.Kind && x.IsActive);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var k = request.Keyword.Trim().ToLower();
            query = query.Where(x => DbText.Unaccent(x.Name.ToLower()).Contains(DbText.Unaccent(k)));
        }
        var mine = db.ShopMasterItems.Where(m => m.ShopId == request.ShopId && m.Kind == request.Kind);
        return await query.OrderBy(x => x.Group).ThenBy(x => x.SortOrder).ThenBy(x => x.Name).Take(500)
            .Select(x => new SystemMasterItemDto(x.Id, x.Kind, x.Code, x.Name, x.Hex, x.Group, x.BaseUnit, x.ConversionFactor, x.Location,
                x.IsActive, x.SortOrder, mine.Any(m => m.SystemItemId == x.Id || m.Name.ToLower() == x.Name.ToLower())))
            .ToListAsync(ct);
    }
}

public record ImportSystemMasterItemsResult(int Added, int Skipped);

public record ImportSystemMasterItemsCommand(Guid ShopId, MasterDataKind Kind, IReadOnlyList<Guid> SystemItemIds, Guid? WarehouseId = null)
    : IRequest<ImportSystemMasterItemsResult>;

public sealed class ImportSystemMasterItemsValidator : AbstractValidator<ImportSystemMasterItemsCommand>
{
    // L261: a shelf belongs to a branch of the shop; copies of system shelves had none
    public ImportSystemMasterItemsValidator() =>
        RuleFor(x => x.WarehouseId).NotEmpty().When(x => x.Kind == MasterDataKind.Shelf).WithMessage("Vui lòng chọn chi nhánh / kho đặt các kệ.");
}

public sealed class ImportSystemMasterItemsHandler(IApplicationDbContext db, SellerAccess access)
    : IRequestHandler<ImportSystemMasterItemsCommand, ImportSystemMasterItemsResult>
{
    public async Task<ImportSystemMasterItemsResult> Handle(ImportSystemMasterItemsCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.ProductManage, ct);
        var warehouseId = request.Kind == MasterDataKind.Shelf ? request.WarehouseId : null;
        if (warehouseId is { } wid && !await db.ShopWarehouses.AnyAsync(w => w.Id == wid && w.ShopId == request.ShopId, ct))
            throw new NotFoundException("Không tìm thấy chi nhánh / kho.");
        var picked = await db.SystemMasterItems.AsNoTracking()
            .Where(x => x.Kind == request.Kind && x.IsActive && request.SystemItemIds.Contains(x.Id)).ToListAsync(ct);
        var existing = await db.ShopMasterItems.Where(m => m.ShopId == request.ShopId && m.Kind == request.Kind)
            .Select(m => new { m.SystemItemId, m.Name, m.Code }).ToListAsync(ct);
        var names = existing.Select(e => e.Name.ToLowerInvariant()).ToHashSet();
        var codes = existing.Where(e => e.Code != null).Select(e => e.Code!).ToHashSet();
        var sources = existing.Where(e => e.SystemItemId != null).Select(e => e.SystemItemId!.Value).ToHashSet();
        if (existing.Count + picked.Count > SaveShopMasterItemHandler.MaxPerKind)
            throw new BusinessRuleException($"Mỗi danh mục tối đa {SaveShopMasterItemHandler.MaxPerKind} mục.");
        var added = 0;
        foreach (var source in picked)
        {
            if (sources.Contains(source.Id) || !names.Add(source.Name.ToLowerInvariant())) continue;
            var copy = ShopMasterItem.CopyOf(request.ShopId, source, warehouseId);
            if (copy.Code is { } c && !codes.Add(c)) copy.Update(null, copy.Name, copy.Hex, copy.Group, copy.BaseUnit, copy.ConversionFactor,
                warehouseId, copy.Location, true, copy.SortOrder);
            db.ShopMasterItems.Add(copy);
            added++;
        }
        await db.SaveChangesAsync(ct);
        return new ImportSystemMasterItemsResult(added, request.SystemItemIds.Count - added);
    }
}
