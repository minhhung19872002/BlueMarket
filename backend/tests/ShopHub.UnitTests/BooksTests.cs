using FluentAssertions;
using ShopHub.Application.Common;
using ShopHub.Domain.Books;
using ShopHub.Domain.Common;
using ShopHub.Reporting;
using Xunit;

namespace ShopHub.UnitTests;

public class BarcodeLabelPdfTests
{
    [Theory]
    [InlineData("GQT-01")]
    [InlineData("Banh-Pia-do")]
    [InlineData("HOP-QUA-TET-2027-CAO-CAP-01")]
    [InlineData("8935049501234")]
    public void A_label_sheet_is_a_real_pdf_whatever_the_length_of_the_code(string code)
    {
        // Phase 17 item 18: a code wider than the label column was a QuestPDF layout error (500)
        var pdf = new BookDocuments().BarcodeLabels("Cửa hàng Bánh pía Sóc Trăng",
            [new ShopHub.Application.Features.Books.BarcodeLabel("Bánh pía đậu xanh sầu riêng trứng muối loại đặc biệt", "Hộp 4 cái", code, 85_000)]);
        System.Text.Encoding.ASCII.GetString(pdf[..5]).Should().Be("%PDF-");
    }
}

public class Code128Tests
{
    [Fact]
    public void Every_pattern_is_well_formed()
    {
        Code128.Patterns.Should().HaveCount(107);
        Code128.Patterns.Should().OnlyHaveUniqueItems();
        for (var i = 0; i < 106; i++)
        {
            var w = Code128.Patterns[i].Select(c => c - '0').ToArray();
            w.Should().HaveCount(6);
            w.Sum().Should().Be(11, $"symbol {i} is 11 modules");
            // Bars (even positions) always add up to an even number of modules
            (w[0] + w[2] + w[4]).Should().BeOneOf([2, 4, 6, 8], $"symbol {i} bars are even");
        }
        Code128.Patterns[Code128.Stop].Select(c => c - '0').Sum().Should().Be(13);
    }

    [Fact]
    public void Checksum_follows_the_weighted_sum()
    {
        // "PJJ123C": 104 + 48·1 + 42·2 + 42·3 + 17·4 + 18·5 + 19·6 + 35·7 = 879 ≡ 55 (mod 103)
        var symbols = Code128.Symbols("PJJ123C");
        symbols[0].Should().Be(Code128.StartB);
        symbols[^2].Should().Be(55);
        symbols[^1].Should().Be(Code128.Stop);
        Code128.Svg("SKU-01").Should().StartWith("<svg");
    }

    [Fact]
    public void Rejects_characters_outside_set_B() => FluentActions.Invoking(() => Code128.Symbols("Mã")).Should().Throw<ArgumentException>();
}

public class VietnameseNumberTests
{
    [Theory]
    [InlineData(0, "Không")]
    [InlineData(5, "Năm")]
    [InlineData(15, "Mười lăm")]
    [InlineData(21, "Hai mươi mốt")]
    [InlineData(105, "Một trăm lẻ năm")]
    [InlineData(1_250_000, "Một triệu hai trăm năm mươi nghìn")]
    [InlineData(1_005_000, "Một triệu không trăm lẻ năm nghìn")]
    [InlineData(2_000_000_024, "Hai tỷ không trăm hai mươi tư")]
    public void Reads_amounts(long n, string words) => VietnameseNumber.Words(n).Should().Be(words);

    [Fact]
    public void Money_ends_with_dong() => VietnameseNumber.Money(1000).Should().Be("Một nghìn đồng");
}

public class StockDocumentTests
{
    [Fact]
    public void Line_total_is_after_discount_plus_vat()
    {
        // 10 × 12.000 = 120.000, discount 20.000 → 100.000, VAT 8% → 8.000
        var line = new StockDocumentLine(Guid.NewGuid(), Guid.NewGuid(), "Bánh chưng", null, null, 10, 12_000, 20_000, 800);
        line.VatAmount.Should().Be(8_000);
        line.LineTotal.Should().Be(108_000);
    }

    [Fact]
    public void Approved_documents_are_frozen_and_debt_signs_follow_the_kind()
    {
        var doc = new StockDocument(Guid.NewGuid(), StockDocumentKind.Receipt, "PN2612-0001");
        FluentActions.Invoking(() => doc.Edit(new DateOnly(2026, 12, 1), null, null, null, null, null, null,
            [new StockDocumentLine(Guid.NewGuid(), Guid.NewGuid(), "A", null, null, 1, 1000, 0, 0)])).Should().Throw<BusinessRuleException>("a receipt needs a supplier");
        doc.Edit(new DateOnly(2026, 12, 1), null, null, Guid.NewGuid(), null, null, null,
            [new StockDocumentLine(Guid.NewGuid(), Guid.NewGuid(), "A", null, null, 2, 1000, 0, 0)]);
        doc.Total.Should().Be(2000);
        doc.DebtAmount.Should().Be(-2000, "the shop owes the supplier");
        doc.Direction.Should().Be(1);
        doc.Approve(null, DateTimeOffset.UtcNow);
        FluentActions.Invoking(() => doc.Edit(new DateOnly(2026, 12, 1), null, null, Guid.NewGuid(), null, null, null, [])).Should().Throw<BusinessRuleException>();
        new StockDocument(Guid.NewGuid(), StockDocumentKind.SalesInvoice, "X").Direction.Should().Be(-1);
    }
}
