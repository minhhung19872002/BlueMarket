using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Seller;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Books;
using ShopHub.Domain.Common;
using ShopHub.Domain.Catalog;
using ShopHub.Domain.Shops;

namespace ShopHub.Application.Features.Books;

// UC23 nhập hàng, UC24 xuất bán, UC25 trả hàng — the shop's stock documents

public record StockLineInput(Guid SkuId, int Quantity, long UnitPrice, long DiscountAmount = 0, int VatRateBp = 0);

public record StockDocumentInput(
    StockDocumentKind Kind,
    DateOnly? DocumentDate,
    Guid? BranchId,
    Guid? ShelfId,
    Guid? PartnerId,
    Guid? SourceDocumentId,
    Guid? StaffId,
    string? Note,
    IReadOnlyList<StockLineInput> Lines);

public record StockDocumentRowDto(Guid Id, StockDocumentKind Kind, string Number, DateOnly DocumentDate, Guid? PartnerId, string? PartnerName,
    string? BranchName, long Total, int LineCount, DocumentStatus Status, bool IsOnline, string? OrderCode, string? CreatedByName, DateTimeOffset CreatedAt);

public record StockLineDto(Guid Id, Guid SkuId, Guid ProductId, string Name, string? SkuCode, string? Variant, string? Barcode, int Quantity, long UnitPrice,
    long DiscountAmount, int VatRateBp, long VatAmount, long LineTotal, decimal UnitCost);

public record StockDocumentDto(Guid Id, StockDocumentKind Kind, string Number, DateOnly DocumentDate, Guid? BranchId, string? BranchName, Guid? ShelfId,
    string? ShelfName, Guid? PartnerId, string? PartnerName, Guid? SourceDocumentId, string? SourceNumber, Guid? StaffId, string? StaffName, string? Note,
    DocumentStatus Status, bool IsOnline, string? OrderCode, long Subtotal, long DiscountTotal, long VatTotal, long Total, IReadOnlyList<StockLineDto> Lines,
    string? CreatedByName, DateTimeOffset CreatedAt, string? ApprovedByName, DateTimeOffset? ApprovedAt);

internal static class BookNumbers
{
    public static string Prefix(StockDocumentKind kind) => kind switch
    {
        StockDocumentKind.Receipt => "PN",
        StockDocumentKind.SalesInvoice => "PX",
        StockDocumentKind.CustomerReturn => "TH",
        _ => "TN",
    };

    public static string Prefix(CashVoucherKind kind) => kind == CashVoucherKind.Receipt ? "PT" : "PC";

    /// <summary>Next number PN2612-0001 for the shop, the kind and the month of the document (gaps allowed, never reused).</summary>
    public static async Task<string> NextAsync(IQueryable<string> numbersOfShop, string prefix, DateOnly date, CancellationToken ct)
    {
        var stem = $"{prefix}{date:yyMM}-";
        var used = await numbersOfShop.Where(n => n.StartsWith(stem)).ToListAsync(ct);
        var max = used.Select(n => int.TryParse(n[stem.Length..], out var x) ? x : 0).DefaultIfEmpty(0).Max();
        return $"{stem}{max + 1:0000}";
    }

    public static string KindLabel(StockDocumentKind kind) => kind switch
    {
        StockDocumentKind.Receipt => "Phiếu nhập hàng",
        StockDocumentKind.SalesInvoice => "Phiếu xuất bán",
        StockDocumentKind.CustomerReturn => "Phiếu nhập hàng trả lại",
        _ => "Phiếu xuất trả nhà cung cấp",
    };
}

public sealed class StockDocumentWriter(IApplicationDbContext db, IClock clock)
{
    public async Task<StockDocument> SaveAsync(Guid shopId, Guid? id, StockDocumentInput input, Guid userId, CancellationToken ct)
    {
        StockDocument doc;
        if (id is { } existing)
        {
            doc = await db.StockDocuments.Include(d => d.Lines).FirstOrDefaultAsync(d => d.Id == existing && d.ShopId == shopId, ct)
                  ?? throw new NotFoundException("Không tìm thấy phiếu.");
            if (doc.Kind != input.Kind) throw new BusinessRuleException("Không đổi được loại phiếu.");
            if (doc.IsOnline) throw new BusinessRuleException("Phiếu sinh từ đơn hàng trên sàn không sửa được.");
        }
        else
        {
            var date = input.DocumentDate ?? VietnamTime.Today(clock.UtcNow);
            doc = new StockDocument(shopId, input.Kind, await BookNumbers.NextAsync(
                db.StockDocuments.IgnoreQueryFilters().Where(d => d.ShopId == shopId).Select(d => d.Number), BookNumbers.Prefix(input.Kind), date, ct));
            db.StockDocuments.Add(doc);
        }
        await CheckReferencesAsync(shopId, input, ct);
        var partnerId = await CheckReturnAsync(shopId, id, input, ct);
        var lines = await LinesAsync(shopId, input.Lines, ct);
        // UC27 doanh thu nhân viên (Phase 17 item 23): a customer return counts against the staff of the sale it undoes, whoever enters it
        var staffId = input.Kind == StockDocumentKind.CustomerReturn && input.SourceDocumentId is { } sale
            ? await db.StockDocuments.Where(d => d.Id == sale).Select(d => d.StaffId).SingleAsync(ct)
            : input.StaffId ?? (id is null ? userId : doc.StaffId);
        doc.Edit(input.DocumentDate ?? VietnamTime.Today(clock.UtcNow), input.BranchId, input.ShelfId, partnerId, input.SourceDocumentId,
            staffId, input.Note, lines);
        return doc;
    }

    private async Task CheckReferencesAsync(Guid shopId, StockDocumentInput input, CancellationToken ct)
    {
        if (input.BranchId is { } b && !await db.ShopWarehouses.AnyAsync(w => w.Id == b && w.ShopId == shopId, ct))
            throw new NotFoundException("Không tìm thấy chi nhánh.");
        if (input.ShelfId is { } s && !await db.ShopMasterItems.AnyAsync(m => m.Id == s && m.ShopId == shopId && m.Kind == MasterDataKind.Shelf, ct))
            throw new NotFoundException("Không tìm thấy kệ hàng.");
        if (input.PartnerId is { } p)
        {
            var type = await db.Partners.Where(x => x.Id == p && x.ShopId == shopId).Select(x => (PartnerType?)x.Type).FirstOrDefaultAsync(ct)
                       ?? throw new NotFoundException("Không tìm thấy khách hàng / nhà cung cấp.");
            var supplierSide = input.Kind is StockDocumentKind.Receipt or StockDocumentKind.SupplierReturn;
            if (supplierSide && type == PartnerType.Customer) throw new BusinessRuleException("Đối tác được chọn không phải nhà cung cấp.");
            if (!supplierSide && type == PartnerType.Supplier) throw new BusinessRuleException("Đối tác được chọn không phải khách hàng.");
        }
        if (input.SourceDocumentId is { } src && !await db.StockDocuments.AnyAsync(d => d.Id == src && d.ShopId == shopId, ct))
            throw new NotFoundException("Không tìm thấy phiếu gốc.");
        if (input.StaffId is { } staff && !await db.ShopStaff.AnyAsync(x => x.ShopId == shopId && x.UserId == staff, ct)
            && !await db.Shops.AnyAsync(x => x.Id == shopId && x.OwnerId == staff, ct))
            throw new NotFoundException("Không tìm thấy nhân viên.");
    }

    public static bool IsReturn(StockDocumentKind kind) => kind is StockDocumentKind.CustomerReturn or StockDocumentKind.SupplierReturn;

    /// <summary>
    /// UC25 (Phase 17 item 16): a return comes from an approved document of the shop — khách trả from a phiếu xuất bán, trả NCC from a
    /// phiếu nhập — keeps that document's partner (taken when none is chosen) and returns, SKU by SKU, at most what it moved less what
    /// the shop's other returns of it (waiting or approved) take. Returns the partner to save. Callers hold the lock of the source.
    /// </summary>
    private async Task<Guid?> CheckReturnAsync(Guid shopId, Guid? selfId, StockDocumentInput input, CancellationToken ct)
    {
        if (!IsReturn(input.Kind) || input.SourceDocumentId is not { } sourceId) return input.PartnerId;
        var source = await db.StockDocuments.AsNoTracking().Where(d => d.Id == sourceId && d.ShopId == shopId && d.DeletedAt == null)
                         .Select(d => new { d.Kind, d.Status, d.PartnerId }).FirstOrDefaultAsync(ct)
                     ?? throw new NotFoundException("Không tìm thấy phiếu gốc.");
        var expected = input.Kind == StockDocumentKind.CustomerReturn ? StockDocumentKind.SalesInvoice : StockDocumentKind.Receipt;
        if (source.Kind != expected)
            throw new BusinessRuleException(input.Kind == StockDocumentKind.CustomerReturn
                ? "Phiếu gốc của hàng khách trả phải là phiếu xuất bán." : "Phiếu gốc của hàng trả nhà cung cấp phải là phiếu nhập.");
        if (source.Status != DocumentStatus.Approved) throw new BusinessRuleException("Phiếu gốc phải là phiếu đã duyệt.");
        if (source.PartnerId is { } sourcePartner && input.PartnerId is { } chosen && chosen != sourcePartner)
            throw new BusinessRuleException("Đối tác của phiếu trả phải là đối tác của phiếu gốc.");
        await CheckReturnQuantitiesAsync(db, sourceId, selfId, input.Lines.Select(l => (l.SkuId, l.Quantity)), approvedOnly: false, ct);
        return input.PartnerId ?? source.PartnerId;
    }

    /// <summary>What the source moved per SKU, less the other returns of it: waiting ones too when saving, approved ones when approving.</summary>
    internal static async Task CheckReturnQuantitiesAsync(IApplicationDbContext db, Guid sourceId, Guid? selfId, IEnumerable<(Guid SkuId, int Quantity)> lines,
        bool approvedOnly, CancellationToken ct)
    {
        var moved = await db.StockDocuments.AsNoTracking().Where(d => d.Id == sourceId).SelectMany(d => d.Lines)
            .GroupBy(l => l.SkuId).Select(g => new { g.Key, Quantity = g.Sum(l => l.Quantity), Name = g.Min(l => l.Name) }).ToDictionaryAsync(x => x.Key, ct);
        var taken = await db.StockDocuments.AsNoTracking()
            .Where(d => d.SourceDocumentId == sourceId && d.DeletedAt == null && d.Id != selfId
                        && (d.Status == DocumentStatus.Approved || (!approvedOnly && d.Status == DocumentStatus.Pending)))
            .SelectMany(d => d.Lines).GroupBy(l => l.SkuId).Select(g => new { g.Key, Quantity = g.Sum(l => l.Quantity) })
            .ToDictionaryAsync(x => x.Key, x => x.Quantity, ct);
        foreach (var (skuId, quantity) in lines.GroupBy(l => l.SkuId).Select(g => (g.Key, g.Sum(l => l.Quantity))))
        {
            if (!moved.TryGetValue(skuId, out var source)) throw new BusinessRuleException("Hàng trả không có trong phiếu gốc.");
            var left = source.Quantity - taken.GetValueOrDefault(skuId);
            if (quantity > left)
                throw new BusinessRuleException($"\"{source.Name}\" chỉ còn trả được {Math.Max(0, left)} (phiếu gốc {source.Quantity}, đã trả / đang chờ duyệt {taken.GetValueOrDefault(skuId)}).");
        }
    }

    private async Task<List<StockDocumentLine>> LinesAsync(Guid shopId, IReadOnlyList<StockLineInput> input, CancellationToken ct)
    {
        var ids = input.Select(l => l.SkuId).Distinct().ToList();
        var skus = await (from s in db.Skus.AsNoTracking()
                          join p in db.Products.AsNoTracking() on s.ProductId equals p.Id
                          where ids.Contains(s.Id) && p.ShopId == shopId && p.Status != ProductStatus.Deleted
                          select new
                          {
                              s.Id, s.ProductId, p.Name, s.SellerSku,
                              O1 = db.VariantOptions.Where(o => o.Id == s.Option1Id).Select(o => o.Value).FirstOrDefault(),
                              O2 = db.VariantOptions.Where(o => o.Id == s.Option2Id).Select(o => o.Value).FirstOrDefault(),
                          }).ToDictionaryAsync(x => x.Id, ct);
        if (skus.Count != ids.Count) throw new NotFoundException("Có hàng hoá không thuộc cửa hàng hoặc đã bị xoá.");
        return input.Select(l =>
        {
            var s = skus[l.SkuId];
            var variant = string.Join(", ", new[] { s.O1, s.O2 }.Where(v => !string.IsNullOrEmpty(v)));
            return new StockDocumentLine(s.Id, s.ProductId, s.Name, s.SellerSku, variant.Length == 0 ? null : variant, l.Quantity, l.UnitPrice,
                l.DiscountAmount, l.VatRateBp);
        }).ToList();
    }
}

public sealed class StockDocumentInputValidator : AbstractValidator<StockDocumentInput>
{
    public StockDocumentInputValidator()
    {
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.SourceDocumentId).NotNull().When(x => StockDocumentWriter.IsReturn(x.Kind))
            .WithMessage("Vui lòng chọn phiếu gốc (phiếu xuất bán / phiếu nhập) của hàng trả.");
        RuleFor(x => x.Note).MaximumLength(500).WithMessage("Ghi chú tối đa 500 ký tự.");
        RuleFor(x => x.Lines).NotNull().Must(l => l.Count is > 0 and <= StockDocument.MaxLines)
            .WithMessage($"Phiếu có từ 1 đến {StockDocument.MaxLines} dòng hàng.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.Quantity).InclusiveBetween(1, 1_000_000).WithMessage("Số lượng từ 1 đến 1.000.000.");
            l.RuleFor(x => x.UnitPrice).InclusiveBetween(0, 10_000_000_000).WithMessage("Đơn giá không hợp lệ.");
            l.RuleFor(x => x.DiscountAmount).GreaterThanOrEqualTo(0).WithMessage("Chiết khấu không được âm.");
            l.RuleFor(x => x.VatRateBp).InclusiveBetween(0, 10_000).WithMessage("Thuế suất VAT từ 0 đến 100%.");
        });
    }
}

public record StockDocumentsQuery(Guid ShopId, StockDocumentKind? Kind = null, DocumentStatus? Status = null, string? Q = null, DateOnly? From = null,
    DateOnly? To = null, Guid? BranchId = null, Guid? PartnerId = null, bool? Online = null, int Page = 1, int PageSize = PagingLimits.DefaultPageSize,
    IReadOnlyList<StockDocumentKind>? Kinds = null)
    : IRequest<PagedResult<StockDocumentRowDto>>, IPagedRequest;

public sealed class StockDocumentsValidator : AbstractValidator<StockDocumentsQuery>
{
    public StockDocumentsValidator() => this.ApplyPagingRules();
}

public sealed class StockDocumentsHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<StockDocumentsQuery, PagedResult<StockDocumentRowDto>>
{
    internal static IQueryable<StockDocument> Filter(IApplicationDbContext db, StockDocumentsQuery r)
    {
// IgnoreQueryFilters() anywhere in a query switches the soft-delete filter off for the whole query (EF Core 8), its root included:
        // the root states it itself (L255)
        var q = db.StockDocuments.AsNoTracking().Where(d => d.ShopId == r.ShopId && d.DeletedAt == null);
        if (r.Kind is { } kind) q = q.Where(d => d.Kind == kind);
        // Several kinds on one screen ("Phiếu trả hàng" = customer + supplier returns): filtered here so paging and totals match
        if (r.Kinds is { Count: > 0 } kinds) q = q.Where(d => kinds.Contains(d.Kind));
        if (r.Status is { } status) q = q.Where(d => d.Status == status);
        if (r.From is { } from) q = q.Where(d => d.DocumentDate >= from);
        if (r.To is { } to) q = q.Where(d => d.DocumentDate <= to);
        if (r.BranchId is { } b) q = q.Where(d => d.BranchId == b);
        if (r.PartnerId is { } p) q = q.Where(d => d.PartnerId == p);
        if (r.Online is { } online) q = q.Where(d => d.IsOnline == online);
        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var k = r.Q.Trim().ToLower();
            q = q.Where(d => d.Number.ToLower().Contains(k)
                             || db.Partners.Any(x => x.Id == d.PartnerId && DbText.Unaccent(x.Name.ToLower()).Contains(DbText.Unaccent(k)))
                             || db.Orders.Any(o => o.Id == d.OrderId && o.Code.ToLower().Contains(k)));
        }
        return q;
    }

    internal static System.Linq.Expressions.Expression<Func<StockDocument, StockDocumentRowDto>> Row(IApplicationDbContext db) => d =>
        new StockDocumentRowDto(d.Id, d.Kind, d.Number, d.DocumentDate, d.PartnerId,
            db.Partners.IgnoreQueryFilters().Where(p => p.Id == d.PartnerId).Select(p => p.Name).FirstOrDefault(),
            db.ShopWarehouses.IgnoreQueryFilters().Where(w => w.Id == d.BranchId).Select(w => w.Name).FirstOrDefault(),
            d.Total, d.Lines.Count, d.Status, d.IsOnline, db.Orders.Where(o => o.Id == d.OrderId).Select(o => o.Code).FirstOrDefault(),
            db.Users.IgnoreQueryFilters().Where(u => u.Id == d.CreatedBy).Select(u => u.FullName).FirstOrDefault(), d.CreatedAt);

    public async Task<PagedResult<StockDocumentRowDto>> Handle(StockDocumentsQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.InventoryManage, ct);
        return await Filter(db, request).OrderByDescending(x => x.DocumentDate).ThenByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .ToPagedResultAsync(Row(db), request, ct);
    }
}

public record StockDocumentQuery(Guid ShopId, Guid Id) : IRequest<StockDocumentDto>;

public sealed class StockDocumentHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<StockDocumentQuery, StockDocumentDto>
{
    internal static async Task<StockDocumentDto> LoadAsync(IApplicationDbContext db, Guid shopId, Guid id, CancellationToken ct)
    {
        var d = await db.StockDocuments.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id && x.ShopId == shopId, ct)
                ?? throw new NotFoundException("Không tìm thấy phiếu.");
        var names = await db.Users.AsNoTracking().Where(u => u.Id == d.CreatedBy || u.Id == d.ApprovedBy || u.Id == d.StaffId)
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        var skuIds = d.Lines.Select(l => l.SkuId).ToList();
        var barcodes = await db.Skus.AsNoTracking().Where(s => skuIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Barcode, ct);
        var partner = d.PartnerId is { } pid ? await db.Partners.IgnoreQueryFilters().Where(p => p.Id == pid).Select(p => p.Name).FirstOrDefaultAsync(ct) : null;
        var branch = d.BranchId is { } bid ? await db.ShopWarehouses.IgnoreQueryFilters().Where(w => w.Id == bid).Select(w => w.Name).FirstOrDefaultAsync(ct) : null;
        var shelf = d.ShelfId is { } sid ? await db.ShopMasterItems.IgnoreQueryFilters().Where(m => m.Id == sid).Select(m => m.Name).FirstOrDefaultAsync(ct) : null;
        var source = d.SourceDocumentId is { } src ? await db.StockDocuments.IgnoreQueryFilters().Where(x => x.Id == src).Select(x => x.Number).FirstOrDefaultAsync(ct) : null;
        var order = d.OrderId is { } oid ? await db.Orders.Where(o => o.Id == oid).Select(o => o.Code).FirstOrDefaultAsync(ct) : null;
        string? Name(Guid? uid) => uid is { } u ? names.GetValueOrDefault(u) : null;
        return new StockDocumentDto(d.Id, d.Kind, d.Number, d.DocumentDate, d.BranchId, branch, d.ShelfId, shelf, d.PartnerId, partner, d.SourceDocumentId,
            source, d.StaffId, Name(d.StaffId), d.Note, d.Status, d.IsOnline, order, d.Subtotal, d.DiscountTotal, d.VatTotal, d.Total,
            d.Lines.Select(l => new StockLineDto(l.Id, l.SkuId, l.ProductId, l.Name, l.SkuCode, l.Variant, barcodes.GetValueOrDefault(l.SkuId), l.Quantity,
                l.UnitPrice, l.DiscountAmount, l.VatRateBp, l.VatAmount, l.LineTotal, l.UnitCost)).ToList(),
            Name(d.CreatedBy), d.CreatedAt, Name(d.ApprovedBy), d.ApprovedAt);
    }

    public async Task<StockDocumentDto> Handle(StockDocumentQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.InventoryManage, ct);
        return await LoadAsync(db, request.ShopId, request.Id, ct);
    }
}

public record StockSellerDto(Guid UserId, string Name);

/// <summary>Who can be the seller on a document (UC27 doanh thu nhân viên): the shop's owner and its staff.</summary>
public record StockSellersQuery(Guid ShopId) : IRequest<IReadOnlyList<StockSellerDto>>;

public sealed class StockSellersHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<StockSellersQuery, IReadOnlyList<StockSellerDto>>
{
    public async Task<IReadOnlyList<StockSellerDto>> Handle(StockSellersQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.InventoryManage, ct);
        var owner = await db.Shops.Where(s => s.Id == request.ShopId).Select(s => s.OwnerId).SingleAsync(ct);
        var ids = await db.ShopStaff.Where(x => x.ShopId == request.ShopId).Select(x => x.UserId).ToListAsync(ct);
        ids.Add(owner);
        return await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).OrderBy(u => u.FullName).ThenBy(u => u.Id)
            .Select(u => new StockSellerDto(u.Id, u.FullName)).ToListAsync(ct);
    }
}

public record SaveStockDocumentCommand(Guid ShopId, Guid? Id, StockDocumentInput Input) : IRequest<Guid>;

public sealed class SaveStockDocumentValidator : AbstractValidator<SaveStockDocumentCommand>
{
    public SaveStockDocumentValidator() => RuleFor(x => x.Input).NotNull().SetValidator(new StockDocumentInputValidator());
}

public sealed class SaveStockDocumentHandler(IApplicationDbContext db, SellerAccess access, StockDocumentWriter writer) : IRequestHandler<SaveStockDocumentCommand, Guid>
{
    public async Task<Guid> Handle(SaveStockDocumentCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.InventoryManage, ct);
        for (var attempt = 1; ; attempt++)
        {
            // Returns of one source document are saved one at a time: each counts what the others take (Phase 17 item 16)
            await using var tx = StockDocumentWriter.IsReturn(request.Input.Kind) && request.Input.SourceDocumentId is not null
                ? await db.BeginTransactionAsync(ct) : null;
            if (tx is not null) await db.LockAsync($"stock-return:{request.Input.SourceDocumentId}", ct);
            var doc = await writer.SaveAsync(request.ShopId, request.Id, request.Input, access.UserId, ct);
            try
            {
                await db.SaveChangesAsync(ct);
                if (tx is not null) await tx.CommitAsync(ct);
                return doc.Id;
            }
            catch (ConflictException ce) when (ce.Constraint == "ux_stock_documents_number" && request.Id is null && attempt < 3)
            {
                // Two documents numbered at the same moment: take the next number
                db.StockDocuments.Remove(doc);
            }
        }
    }
}

public record DeleteStockDocumentCommand(Guid ShopId, Guid Id) : IRequest<Unit>;

public sealed class DeleteStockDocumentHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<DeleteStockDocumentCommand, Unit>
{
    public async Task<Unit> Handle(DeleteStockDocumentCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.InventoryManage, ct);
        var d = await db.StockDocuments.FirstOrDefaultAsync(x => x.Id == request.Id && x.ShopId == request.ShopId, ct) ?? throw new NotFoundException("Không tìm thấy phiếu.");
        if (d.Status == DocumentStatus.Approved) throw new BusinessRuleException("Phiếu đã duyệt (đã ghi sổ kho và công nợ) không xoá được.");
        d.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record CancelStockDocumentCommand(Guid ShopId, Guid Id) : IRequest<Unit>;

public sealed class CancelStockDocumentHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<CancelStockDocumentCommand, Unit>
{
    public async Task<Unit> Handle(CancelStockDocumentCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.StockApprove, ct);
        var d = await db.StockDocuments.FirstOrDefaultAsync(x => x.Id == request.Id && x.ShopId == request.ShopId, ct) ?? throw new NotFoundException("Không tìm thấy phiếu.");
        d.Cancel();
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

/// <summary>
/// Duyệt phiếu: stock in / out through InventoryWriter (never below what orders hold — no negative stock, TODO-CONFIRM Q21),
/// the average cost on receipts, the cost of goods on the lines and the partner's debt — all or nothing.
/// </summary>
public record ApproveStockDocumentCommand(Guid ShopId, Guid Id) : IRequest<Unit>;

public sealed class ApproveStockDocumentHandler(IApplicationDbContext db, SellerAccess access, InventoryWriter inventory, IOutbox outbox, IClock clock)
    : IRequestHandler<ApproveStockDocumentCommand, Unit>
{
    public async Task<Unit> Handle(ApproveStockDocumentCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.StockApprove, ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var d = await db.StockDocuments.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == request.Id && x.ShopId == request.ShopId, ct)
                ?? throw new NotFoundException("Không tìm thấy phiếu.");
        var now = clock.UtcNow;
        // UC25: approved returns of one source never take back more than it moved (Phase 17 item 16)
        if (StockDocumentWriter.IsReturn(d.Kind) && !d.IsOnline && d.SourceDocumentId is { } sourceId)
        {
            await db.LockAsync($"stock-return:{sourceId}", ct);
            await StockDocumentWriter.CheckReturnQuantitiesAsync(db, sourceId, d.Id, d.Lines.Select(l => (l.SkuId, l.Quantity)), approvedOnly: true, ct);
        }
        d.Approve(access.UserId, now);
        var reason = d.Kind switch
        {
            StockDocumentKind.Receipt => InventoryReason.StockReceipt,
            StockDocumentKind.SalesInvoice => InventoryReason.StockIssue,
            _ => InventoryReason.StockReturn,
        };
        foreach (var line in d.Lines)
        {
            if (d.Kind == StockDocumentKind.Receipt)
            {
                // Cost excludes VAT (deductible); weighted with what is on hand. One UPDATE: the row lock makes a second receipt of the
                // SKU wait and then weigh against the stock and cost the first one left (Phase 17 item 14) — never read, compute, write.
                var unitNet = Math.Round((line.Quantity * (decimal)line.UnitPrice - line.DiscountAmount) / line.Quantity, 4);
                var quantity = line.Quantity;
                await db.Skus.Where(s => s.Id == line.SkuId).ExecuteUpdateAsync(u => u.SetProperty(s => s.AverageCost,
                    s => s.Stock <= 0 ? unitNet : Math.Round((s.Stock * s.AverageCost + quantity * unitNet) / (s.Stock + quantity), 4)), ct);
                line.SetUnitCost(unitNet);
            }
            else
            {
                line.SetUnitCost(await db.Skus.Where(s => s.Id == line.SkuId).Select(s => s.AverageCost).FirstAsync(ct));
            }
            var sku = await db.Skus.AsNoTracking().Where(s => s.Id == line.SkuId).Select(s => new { Available = s.Stock - s.Reserved }).FirstAsync(ct);
            var moved = await inventory.TryMoveAsync(new InventoryMove(line.SkuId, d.Direction * line.Quantity, 0, reason, "stock_document", d.Id,
                access.UserId, d.Number, UnitCost: line.UnitCost), ct);
            if (!moved)
                throw new ConflictException($"Không đủ tồn kho cho \"{line.Name}\" (còn {sku.Available} có thể xuất, cần {line.Quantity}).", "STOCK_NOT_ENOUGH");
        }
        if (d.PartnerId is { } partnerId && d.Total != 0)
            db.DebtEntries.Add(new DebtEntry(d.ShopId, partnerId, d.DocumentDate, nameof(StockDocument), d.Id, d.Number, BookNumbers.KindLabel(d.Kind),
                d.DebtAmount, now));
        outbox.Enqueue(OutboxTypes.SearchSyncProducts, new SearchSyncProductsPayload(d.Lines.Select(l => l.ProductId).Distinct().ToList()));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Unit.Value;
    }
}

public record ExportStockDocumentsQuery(StockDocumentsQuery Filter) : IRequest<byte[]>;

public sealed class ExportStockDocumentsHandler(IApplicationDbContext db, SellerAccess access, IReportDocuments documents) : IRequestHandler<ExportStockDocumentsQuery, byte[]>
{
    public async Task<byte[]> Handle(ExportStockDocumentsQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.Filter.ShopId, ShopPermissions.InventoryManage, ct);
        var rows = await StockDocumentsHandler.Filter(db, request.Filter).OrderByDescending(x => x.DocumentDate).ThenBy(x => x.Number).Take(50_000)
            .Select(StockDocumentsHandler.Row(db)).ToListAsync(ct);
        string Status(DocumentStatus s) => s switch { DocumentStatus.Pending => "Chờ duyệt", DocumentStatus.Approved => "Đã duyệt", _ => "Đã huỷ" };
        var title = request.Filter.Kind is { } k ? BookNumbers.KindLabel(k) : "Phiếu kho";
        return documents.Excel(new ReportTable(title, $"{rows.Count:N0} phiếu",
            [
                new("Số phiếu", ReportCellKind.Text), new("Ngày", ReportCellKind.Text), new("Loại", ReportCellKind.Text), new("Đối tác", ReportCellKind.Text),
                new("Chi nhánh", ReportCellKind.Text), new("Số dòng", ReportCellKind.Integer), new("Tổng tiền", ReportCellKind.Money),
                new("Trạng thái", ReportCellKind.Text), new("Đơn trên sàn", ReportCellKind.Text), new("Người lập", ReportCellKind.Text),
            ],
            rows.Select(r => (IReadOnlyList<object>)new object[]
            {
                r.Number, r.DocumentDate.ToString("dd/MM/yyyy"), BookNumbers.KindLabel(r.Kind), r.PartnerName ?? "", r.BranchName ?? "", (long)r.LineCount, r.Total,
                Status(r.Status), r.OrderCode ?? "", r.CreatedByName ?? "",
            }).ToList(),
            ["Tổng", "", "", "", "", (long)rows.Sum(r => r.LineCount), rows.Where(r => r.Status == DocumentStatus.Approved).Sum(r => r.Total), "", "", ""]));
    }
}

public record PrintStockDocumentQuery(Guid ShopId, Guid Id) : IRequest<byte[]>;

public sealed class PrintStockDocumentHandler(IApplicationDbContext db, SellerAccess access, IBookDocuments documents) : IRequestHandler<PrintStockDocumentQuery, byte[]>
{
    public async Task<byte[]> Handle(PrintStockDocumentQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.InventoryManage, ct);
        var doc = await StockDocumentHandler.LoadAsync(db, request.ShopId, request.Id, ct);
        var shop = await BookShop.LoadAsync(db, request.ShopId, ct);
        return documents.StockDocumentPdf(shop, doc);
    }
}

/// <summary>Tem mã vạch for the lines of a document: one label per unit (capped), Code 128 of the barcode or SKU code.</summary>
public record StockDocumentLabelsQuery(Guid ShopId, Guid Id) : IRequest<byte[]>;

public sealed class StockDocumentLabelsHandler(IApplicationDbContext db, SellerAccess access, IBookDocuments documents) : IRequestHandler<StockDocumentLabelsQuery, byte[]>
{
    public const int MaxLabels = 1000;

    public async Task<byte[]> Handle(StockDocumentLabelsQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.InventoryManage, ct);
        var doc = await StockDocumentHandler.LoadAsync(db, request.ShopId, request.Id, ct);
        var prices = await db.Skus.AsNoTracking().Where(s => doc.Lines.Select(l => l.SkuId).Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Price, ct);
        var labels = new List<BarcodeLabel>();
        var unprintable = new List<string>();
        foreach (var l in doc.Lines)
        {
            var raw = l.Barcode ?? l.SkuCode;
            if (string.IsNullOrEmpty(raw)) continue;
            // Code 128 has bars for printable ASCII only: Vietnamese marks are dropped (scanning finds the SKU again, the lookup ignores
            // them); anything else left is named instead of failing the whole file (Phase 17 item 18)
            var code = Slug.WithoutDiacritics(raw);
            if (code.Any(c => c is < ' ' or > '~'))
            {
                unprintable.Add($"\"{l.Name}\" ({raw})");
                continue;
            }
            for (var i = 0; i < l.Quantity && labels.Count < MaxLabels; i++)
                labels.Add(new BarcodeLabel(l.Name, l.Variant, code, prices.GetValueOrDefault(l.SkuId)));
        }
        if (unprintable.Count > 0)
            throw new BusinessRuleException($"Mã của {string.Join(", ", unprintable)} có ký tự không in được mã vạch — sửa mã SKU / mã vạch (chữ, số, dấu -) rồi in lại.");
        if (labels.Count == 0) throw new BusinessRuleException("Các hàng hoá trong phiếu chưa có mã vạch hoặc mã SKU để in tem.");
        var shop = await BookShop.LoadAsync(db, request.ShopId, ct);
        return documents.BarcodeLabels(shop.Name, labels);
    }
}

public record SkuLookupDto(Guid SkuId, Guid ProductId, string Name, string? Variant, string? SkuCode, string? Barcode, long Price, int Stock, int Available,
    decimal AverageCost);

/// <summary>Pick goods for a document line: search by name (no accents), SKU code or barcode (scanner input).</summary>
public record SkuLookupQuery(Guid ShopId, string? Q) : IRequest<IReadOnlyList<SkuLookupDto>>;

public sealed class SkuLookupHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<SkuLookupQuery, IReadOnlyList<SkuLookupDto>>
{
    public const int Max = 20;

    public async Task<IReadOnlyList<SkuLookupDto>> Handle(SkuLookupQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.InventoryManage, ct);
        var q = from s in db.Skus.AsNoTracking()
                join p in db.Products.AsNoTracking() on s.ProductId equals p.Id
                where p.ShopId == request.ShopId && p.Status != ProductStatus.Deleted
                select new { s, p };
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var k = request.Q.Trim().ToLower();
            q = q.Where(x => DbText.Unaccent(x.p.Name.ToLower()).Contains(DbText.Unaccent(k)) || (x.s.SellerSku != null && DbText.Unaccent(x.s.SellerSku.ToLower()).Contains(DbText.Unaccent(k)))
                             || (x.s.Barcode != null && x.s.Barcode == request.Q.Trim()) || (x.p.Code != null && x.p.Code.ToLower().Contains(k)));
        }
        return await q.OrderBy(x => x.p.Name).ThenBy(x => x.s.Id).Take(Max).Select(x => new SkuLookupDto(x.s.Id, x.p.Id, x.p.Name,
            (db.VariantOptions.Where(o => o.Id == x.s.Option1Id).Select(o => o.Value).FirstOrDefault() ?? "")
            + (x.s.Option2Id != null ? ", " + db.VariantOptions.Where(o => o.Id == x.s.Option2Id).Select(o => o.Value).FirstOrDefault() : ""),
            x.s.SellerSku, x.s.Barcode, x.s.Price, x.s.Stock, x.s.Stock - x.s.Reserved, x.s.AverageCost)).ToListAsync(ct);
    }
}
