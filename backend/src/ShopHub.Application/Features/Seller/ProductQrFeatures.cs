using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Seo;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Common;

namespace ShopHub.Application.Features.Seller;

public record ProductQrFile(byte[] Content, string ContentType, string FileName);

/// <summary>
/// UC09 "Tải QR code hàng hoá": PNG for one product, a printable PDF sheet for several. The QR holds the canonical
/// buyer-site URL of the product, which the mobile app also opens (deep link on the same path).
/// </summary>
public record ProductQrQuery(Guid ShopId, IReadOnlyList<Guid> ProductIds, bool Pdf) : IRequest<ProductQrFile>;

public sealed class ProductQrHandler(IApplicationDbContext db, SellerAccess access, ISystemParameters parameters, IProductLabels labels)
    : IRequestHandler<ProductQrQuery, ProductQrFile>
{
    public const int MaxPerSheet = 500;

    public async Task<ProductQrFile> Handle(ProductQrQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.ProductView, ct);
        var ids = request.ProductIds.Distinct().ToList();
        if (ids.Count == 0) throw new BusinessRuleException("Chọn ít nhất một sản phẩm.");
        if (ids.Count > MaxPerSheet) throw new BusinessRuleException($"In tối đa {MaxPerSheet} mã QR mỗi lần.");
        var rows = await db.Products.AsNoTracking()
            .Where(p => p.ShopId == request.ShopId && ids.Contains(p.Id) && p.Status != Domain.Catalog.ProductStatus.Deleted)
            .Select(p => new { p.Id, p.Name, p.Slug, p.Code, p.MinPrice })
            .ToListAsync(ct);
        if (rows.Count != ids.Count) throw new NotFoundException("Không tìm thấy sản phẩm.");
        var site = (await parameters.GetStringAsync(ParameterKeys.SitePublicUrl, ct)).TrimEnd('/');
        // Keep the order the seller picked
        var items = ids.Select(id => rows.Single(r => r.Id == id))
            .Select(r => new ProductQrLabel(r.Name, r.Code ?? string.Empty, r.MinPrice, site + SeoPaths.Product(r.Slug, request.ShopId, r.Id)))
            .ToList();

        if (!request.Pdf && items.Count == 1)
            return new ProductQrFile(labels.QrPng(items[0].Url), "image/png", $"qr-{FileSafe(items[0].Code, items[0].Name)}.png");
        var shopName = await db.Shops.Where(s => s.Id == request.ShopId).Select(s => s.Name).SingleAsync(ct);
        return new ProductQrFile(labels.QrSheet(shopName, items), "application/pdf", $"qr-san-pham-{items.Count}.pdf");
    }

    private static string FileSafe(string code, string name) => code.Length > 0 ? code : Slug.From(name);
}
