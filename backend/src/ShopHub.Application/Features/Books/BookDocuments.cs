using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;

namespace ShopHub.Application.Features.Books;

/// <summary>The shop on a printed document: name, legal name, tax code, address of the default warehouse.</summary>
public record BookShop(string Name, string? LegalName, string? TaxCode, string? Address, string? Phone, string? LogoUrl)
{
    public static async Task<BookShop> LoadAsync(IApplicationDbContext db, Guid shopId, CancellationToken ct)
    {
        var shop = await db.Shops.AsNoTracking().Where(s => s.Id == shopId).Select(s => new { s.Name, s.LogoUrl }).FirstOrDefaultAsync(ct)
                   ?? throw new NotFoundException("Không tìm thấy cửa hàng.");
        var kyc = await db.ShopKycs.AsNoTracking().Where(k => k.ShopId == shopId).Select(k => new { k.LegalName, k.TaxCode }).FirstOrDefaultAsync(ct);
        var wh = await db.ShopWarehouses.AsNoTracking().Where(w => w.ShopId == shopId).OrderByDescending(w => w.IsPickupDefault).ThenBy(w => w.Id)
            .Select(w => new { w.Street, w.WardCode, w.ProvinceCode, w.Phone }).FirstOrDefaultAsync(ct);
        string? address = null;
        if (wh is not null)
        {
            var names = await db.AdminDivisions.AsNoTracking().Where(d => d.Code == wh.WardCode || d.Code == wh.ProvinceCode)
                .ToDictionaryAsync(d => d.Code, d => d.Name, ct);
            address = string.Join(", ", new[] { wh.Street, names.GetValueOrDefault(wh.WardCode), names.GetValueOrDefault(wh.ProvinceCode) }
                .Where(x => !string.IsNullOrWhiteSpace(x)));
        }
        return new BookShop(shop.Name, string.IsNullOrWhiteSpace(kyc?.LegalName) ? null : kyc.LegalName, kyc?.TaxCode, address, wh?.Phone, shop.LogoUrl);
    }
}

public record BarcodeLabel(string Name, string? Variant, string Code, long Price);

/// <summary>Printed shop documents (QuestPDF): stock documents, cash vouchers (mẫu 01-TT / 02-TT), barcode labels.</summary>
public interface IBookDocuments
{
    byte[] StockDocumentPdf(BookShop shop, StockDocumentDto document);

    byte[] CashVoucherPdf(BookShop shop, CashVoucherDto voucher);

    byte[] BarcodeLabels(string shopName, IReadOnlyList<BarcodeLabel> labels);
}
