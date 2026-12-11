using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Books;
using ShopHub.Domain.Books;

namespace ShopHub.Reporting;

/// <summary>
/// The shop's printed books (UC20–UC25): phiếu nhập / xuất / trả hàng, phiếu thu (mẫu 01-TT) and phiếu chi (mẫu 02-TT)
/// in the layout of Thông tư 133/2016 and 200/2014, and barcode labels (Code 128).
/// </summary>
public sealed class BookDocuments : IBookDocuments
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public BookDocuments() => ShippingDocuments.EnsureFonts();

    private static string N(long v) => v.ToString("N0", Vi);

    private static void ShopHeader(IContainer c, BookShop shop, string form)
    {
        c.Row(row =>
        {
            row.RelativeItem().Column(col =>
            {
                col.Item().Text($"Đơn vị: {shop.LegalName ?? shop.Name}").SemiBold();
                if (shop.Address is { } a) col.Item().Text($"Địa chỉ: {a}");
                if (shop.TaxCode is { } t) col.Item().Text($"Mã số thuế: {t}");
            });
            row.ConstantItem(200).AlignRight().Column(col =>
            {
                col.Item().AlignCenter().Text(form).SemiBold();
                col.Item().AlignCenter().Text("(Ban hành theo Thông tư số 133/2016/TT-BTC ngày 26/08/2016 của Bộ Tài chính)").FontSize(7).Italic();
            });
        });
    }

    private static void Signatures(IContainer c, params string[] roles)
    {
        c.PaddingTop(16).Row(row =>
        {
            foreach (var role in roles)
                row.RelativeItem().Column(col =>
                {
                    col.Item().AlignCenter().Text(role).SemiBold();
                    col.Item().AlignCenter().Text("(Ký, họ tên)").FontSize(7.5f).Italic();
                    col.Item().Height(50);
                });
        });
    }

    public byte[] StockDocumentPdf(BookShop shop, StockDocumentDto d)
    {
        var title = d.Kind switch
        {
            StockDocumentKind.Receipt => "PHIẾU NHẬP KHO",
            StockDocumentKind.SalesInvoice => "PHIẾU XUẤT KHO BÁN HÀNG",
            StockDocumentKind.CustomerReturn => "PHIẾU NHẬP KHO HÀNG TRẢ LẠI",
            _ => "PHIẾU XUẤT KHO TRẢ NHÀ CUNG CẤP",
        };
        var form = d.Kind is StockDocumentKind.Receipt or StockDocumentKind.CustomerReturn ? "Mẫu số 01 - VT" : "Mẫu số 02 - VT";
        var partnerLabel = d.Kind is StockDocumentKind.Receipt or StockDocumentKind.SupplierReturn ? "Nhà cung cấp" : "Khách hàng";
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(14, Unit.Millimetre);
            page.DefaultTextStyle(ShippingDocuments.BaseStyle(9));
            page.Header().Column(col =>
            {
                col.Item().Element(c => ShopHeader(c, shop, form));
                col.Item().PaddingTop(10).AlignCenter().Text(title).Bold().FontSize(15);
                col.Item().AlignCenter().Text($"Ngày {d.DocumentDate.Day:00} tháng {d.DocumentDate.Month:00} năm {d.DocumentDate.Year}").Italic();
                col.Item().AlignCenter().Text($"Số: {d.Number}" + (d.Status == DocumentStatus.Pending ? " (chờ duyệt)" : d.Status == DocumentStatus.Cancelled ? " (đã huỷ)" : ""));
                col.Item().PaddingTop(8).Text($"{partnerLabel}: {d.PartnerName ?? (d.IsOnline ? "Khách mua trên sàn" : "Khách lẻ")}");
                if (d.OrderCode is { } oc) col.Item().Text($"Đơn hàng trên sàn: {oc}");
                if (d.SourceNumber is { } src) col.Item().Text($"Theo chứng từ gốc: {src}");
                col.Item().Text($"Kho / chi nhánh: {d.BranchName ?? "Kho mặc định"}" + (d.ShelfName is { } s ? $" · Kệ: {s}" : ""));
                if (d.Note is { } note) col.Item().Text($"Ghi chú: {note}");
            });
            page.Content().PaddingTop(8).Column(col =>
            {
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(c =>
                    {
                        c.ConstantColumn(24); c.RelativeColumn(3.2f); c.RelativeColumn(1.3f); c.RelativeColumn(0.8f); c.RelativeColumn(1.2f);
                        c.RelativeColumn(1.1f); c.RelativeColumn(0.7f); c.RelativeColumn(1.4f);
                    });
                    string[] heads = ["STT", "Tên hàng hoá", "Mã SKU", "SL", "Đơn giá", "Chiết khấu", "VAT", "Thành tiền"];
                    t.Header(h =>
                    {
                        foreach (var x in heads) h.Cell().Border(0.5f).Background(Colors.Grey.Lighten3).Padding(3).AlignCenter().Text(x).SemiBold();
                    });
                    var i = 0;
                    foreach (var l in d.Lines)
                    {
                        i++;
                        t.Cell().Border(0.5f).Padding(3).AlignCenter().Text(i.ToString(Vi));
                        t.Cell().Border(0.5f).Padding(3).Text(l.Variant is { } v ? $"{l.Name} ({v})" : l.Name);
                        t.Cell().Border(0.5f).Padding(3).Text(l.SkuCode ?? "");
                        t.Cell().Border(0.5f).Padding(3).AlignRight().Text(N(l.Quantity));
                        t.Cell().Border(0.5f).Padding(3).AlignRight().Text(N(l.UnitPrice));
                        t.Cell().Border(0.5f).Padding(3).AlignRight().Text(N(l.DiscountAmount));
                        t.Cell().Border(0.5f).Padding(3).AlignRight().Text($"{l.VatRateBp / 100m:0.##}%");
                        t.Cell().Border(0.5f).Padding(3).AlignRight().Text(N(l.LineTotal));
                    }
                    void Total(string label, long v, bool bold = false)
                    {
                        t.Cell().ColumnSpan(7).Border(0.5f).Padding(3).AlignRight().Text(label).SemiBold();
                        var cell = t.Cell().Border(0.5f).Padding(3).AlignRight().Text(N(v));
                        if (bold) cell.Bold();
                    }
                    Total("Cộng tiền hàng", d.Subtotal);
                    Total("Chiết khấu", d.DiscountTotal);
                    Total("Tiền thuế GTGT", d.VatTotal);
                    Total("Tổng cộng", d.Total, true);
                });
                col.Item().PaddingTop(6).Text($"Số tiền viết bằng chữ: {VietnameseNumber.Money(d.Total)}.").Italic();
                col.Item().Element(c => Signatures(c, "Người lập phiếu", d.Kind is StockDocumentKind.Receipt or StockDocumentKind.CustomerReturn ? "Người giao hàng" : "Người nhận hàng",
                    "Thủ kho", "Kế toán trưởng"));
            });
            page.Footer().AlignRight().Text(t => { t.Span("Trang "); t.CurrentPageNumber(); t.Span(" / "); t.TotalPages(); });
        })).GeneratePdf();
    }

    public byte[] CashVoucherPdf(BookShop shop, CashVoucherDto v)
    {
        var receipt = v.Kind == CashVoucherKind.Receipt;
        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A5.Landscape());
            page.Margin(10, Unit.Millimetre);
            page.DefaultTextStyle(ShippingDocuments.BaseStyle(9.5f));
            page.Content().Column(col =>
            {
                col.Item().Element(c => ShopHeader(c, shop, receipt ? "Mẫu số 01 - TT" : "Mẫu số 02 - TT"));
                col.Item().PaddingTop(6).Row(row =>
                {
                    row.RelativeItem();
                    row.RelativeItem(2).Column(c =>
                    {
                        c.Item().AlignCenter().Text(receipt ? "PHIẾU THU" : "PHIẾU CHI").Bold().FontSize(16);
                        c.Item().AlignCenter().Text($"Ngày {v.VoucherDate.Day:00} tháng {v.VoucherDate.Month:00} năm {v.VoucherDate.Year}").Italic();
                    });
                    row.RelativeItem().AlignRight().Column(c =>
                    {
                        c.Item().Text($"Số: {v.Number}");
                        c.Item().Text(receipt ? "Nợ: 111/112 · Có: 131" : "Nợ: 331 · Có: 111/112").FontSize(8);
                    });
                });
                col.Item().PaddingTop(8).Text($"Họ và tên người {(receipt ? "nộp" : "nhận")} tiền: {v.PersonName ?? v.PartnerName ?? ""}");
                if (v.PartnerName is { } p) col.Item().Text($"Đối tác: {p}");
                col.Item().Text($"Lý do {(receipt ? "nộp" : "chi")}: {v.Reason}");
                col.Item().Text(t =>
                {
                    t.Span("Số tiền: ");
                    t.Span($"{N(v.Amount)} đồng").Bold();
                    t.Span($" ({(v.Method == CashMethod.Cash ? "tiền mặt" : "chuyển khoản")})");
                });
                col.Item().Text($"Viết bằng chữ: {VietnameseNumber.Money(v.Amount)}.").Italic();
                col.Item().Text($"Kèm theo: {v.SourceRef ?? "......"} chứng từ gốc.");
                if (v.Status != DocumentStatus.Approved) col.Item().Text("(Phiếu chưa được duyệt)").FontColor(Colors.Red.Medium);
                col.Item().Element(c => Signatures(c, "Giám đốc", "Kế toán trưởng", receipt ? "Người nộp tiền" : "Người nhận tiền", "Người lập phiếu", "Thủ quỹ"));
            });
        })).GeneratePdf();
    }

    public const int LabelColumns = 4;

    public byte[] BarcodeLabels(string shopName, IReadOnlyList<BarcodeLabel> labels) =>
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(8, Unit.Millimetre);
            page.DefaultTextStyle(ShippingDocuments.BaseStyle(7.5f));
            page.Content().Table(table =>
            {
                table.ColumnsDefinition(c => { for (var i = 0; i < LabelColumns; i++) c.RelativeColumn(); });
                foreach (var l in labels)
                    table.Cell().Border(0.4f).BorderColor(Colors.Grey.Lighten1).Padding(4).ShowEntire().Column(col =>
                    {
                        col.Item().AlignCenter().Text(shopName.Length > 30 ? shopName[..29] + "…" : shopName).FontSize(6.5f);
                        var name = l.Variant is { } v ? $"{l.Name} - {v}" : l.Name;
                        col.Item().AlignCenter().Text(name.Length > 48 ? name[..47] + "…" : name).SemiBold();
                        // Stretched to the label: a long code (EAN-13, long SKU) was wider than the column (Phase 17 item 18)
                        col.Item().Height(11, Unit.Millimetre).Svg(Code128.Svg(l.Code)).FitArea();
                        col.Item().AlignCenter().Text(l.Code).FontSize(7);
                        col.Item().AlignCenter().Text($"{N(l.Price)} ₫").Bold().FontSize(9);
                    });
            });
        })).GeneratePdf();
}
