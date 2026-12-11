using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Seller;
using ShopHub.Domain.Catalog;

namespace ShopHub.Application.Features.Admin;

// The platform's shared colour / size / unit / shelf lists shops copy from (UC13–UC16, "dữ liệu có sẵn của hệ thống")

public record ListSystemMasterItemsQuery(MasterDataKind Kind, string? Keyword) : IRequest<IReadOnlyList<SystemMasterItemDto>>;

public sealed class ListSystemMasterItemsHandler(IApplicationDbContext db) : IRequestHandler<ListSystemMasterItemsQuery, IReadOnlyList<SystemMasterItemDto>>
{
    public async Task<IReadOnlyList<SystemMasterItemDto>> Handle(ListSystemMasterItemsQuery request, CancellationToken ct)
    {
        var query = db.SystemMasterItems.AsNoTracking().Where(x => x.Kind == request.Kind);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var k = request.Keyword.Trim().ToLower();
            query = query.Where(x => DbText.Unaccent(x.Name.ToLower()).Contains(DbText.Unaccent(k)));
        }
        return await query.OrderBy(x => x.Group).ThenBy(x => x.SortOrder).ThenBy(x => x.Name)
            .Select(x => new SystemMasterItemDto(x.Id, x.Kind, x.Code, x.Name, x.Hex, x.Group, x.BaseUnit, x.ConversionFactor, x.Location,
                x.IsActive, x.SortOrder, false))
            .ToListAsync(ct);
    }
}

public record SaveSystemMasterItemCommand(MasterDataKind Kind, Guid? Id, MasterItemInput Item) : IRequest<Guid>, IMasterItemCommand;

public sealed class SaveSystemMasterItemValidator : AbstractValidator<SaveSystemMasterItemCommand>
{
    public SaveSystemMasterItemValidator() =>
        this.ApplyMasterItemRules();
}

public sealed class SaveSystemMasterItemHandler(IApplicationDbContext db) : IRequestHandler<SaveSystemMasterItemCommand, Guid>
{
    public async Task<Guid> Handle(SaveSystemMasterItemCommand request, CancellationToken ct)
    {
        var name = request.Item.Name?.Trim() ?? "";
        if (await db.SystemMasterItems.AnyAsync(x => x.Kind == request.Kind && x.Id != request.Id && x.Name.ToLower() == name.ToLower(), ct))
            throw new ConflictException("Đã có mục cùng tên.", "MASTER_ITEM_EXISTS");
        SystemMasterItem item;
        if (request.Id is { } id)
            item = await db.SystemMasterItems.FirstOrDefaultAsync(x => x.Id == id && x.Kind == request.Kind, ct)
                   ?? throw new NotFoundException("Không tìm thấy mục.");
        else
            db.SystemMasterItems.Add(item = new SystemMasterItem(request.Kind));
        var i = request.Item;
        item.Update(i.Code, name, i.Hex, i.Group, i.BaseUnit, i.ConversionFactor, i.Location, i.IsActive, i.SortOrder);
        await db.SaveChangesAsync(ct);
        return item.Id;
    }
}

public record DeleteSystemMasterItemCommand(MasterDataKind Kind, Guid Id) : IRequest<Unit>;

public sealed class DeleteSystemMasterItemHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<DeleteSystemMasterItemCommand, Unit>
{
    public async Task<Unit> Handle(DeleteSystemMasterItemCommand request, CancellationToken ct)
    {
        var item = await db.SystemMasterItems.FirstOrDefaultAsync(x => x.Id == request.Id && x.Kind == request.Kind, ct)
                   ?? throw new NotFoundException("Không tìm thấy mục.");
        // Shop copies stay: they were copied, not linked
        item.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
