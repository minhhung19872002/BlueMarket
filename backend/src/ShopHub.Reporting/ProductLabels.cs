using System.Globalization;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using ShopHub.Application.Abstractions;

namespace ShopHub.Reporting;

/// <summary>UC09: product QR codes — a PNG for one product, an A4 sheet of labels for bulk printing.</summary>
public sealed class ProductLabels : IProductLabels
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    private const int Columns = 3;

    public ProductLabels() => ShippingDocuments.EnsureFonts();

    public byte[] QrPng(string content, int pixelsPerModule = 10)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(data).GetGraphic(Math.Clamp(pixelsPerModule, 2, 40));
    }

    private static string Svg(string content)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(4);
    }

    public byte[] QrSheet(string shopName, IReadOnlyList<ProductQrLabel> labels) =>
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.Margin(10, Unit.Millimetre);
            page.DefaultTextStyle(ShippingDocuments.BaseStyle(8));
            page.Header().PaddingBottom(4).Text($"Mã QR sản phẩm — {shopName}").SemiBold().FontSize(10);
            page.Content().Table(table =>
            {
                table.ColumnsDefinition(c => { for (var i = 0; i < Columns; i++) c.RelativeColumn(); });
                foreach (var label in labels)
                    table.Cell().Border(0.5f).BorderColor(Colors.Grey.Lighten1).Padding(4).ShowEntire().Column(col =>
                    {
                        col.Item().AlignCenter().Width(28, Unit.Millimetre).Height(28, Unit.Millimetre).Svg(Svg(label.Url));
                        col.Item().AlignCenter().Text(label.Name.Length > 60 ? label.Name[..57] + "…" : label.Name).FontSize(7.5f);
                        col.Item().AlignCenter().Text(t =>
                        {
                            if (label.Code.Length > 0) t.Span(label.Code + "  ").SemiBold();
                            t.Span($"₫{label.Price.ToString("N0", Vi)}");
                        });
                    });
            });
            page.Footer().AlignRight().Text(t => { t.CurrentPageNumber(); t.Span(" / "); t.TotalPages(); });
        })).GeneratePdf();
}
