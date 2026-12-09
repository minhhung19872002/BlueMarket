using FluentAssertions;
using ShopHub.Application.Features.AppConfig;
using ShopHub.Application.Identity;

namespace ShopHub.UnitTests;

public class MobileSupportUnitTests
{
    [Theory]
    [InlineData("Nguyễn Văn An", "Nguyễn V*** A")]
    [InlineData("  Lê   Thị  Bích Hồng ", "Lê T*** B*** H")]
    [InlineData("Hoa", "H***")]
    [InlineData("Trần Nam", "Trần N")]
    [InlineData("", "***")]
    [InlineData(null, "***")]
    public void Full_names_are_masked_for_the_activation_preview(string? name, string expected) =>
        Identifiers.MaskFullName(name).Should().Be(expected);

    [Fact]
    public void Feature_lists_are_trimmed_lower_cased_and_deduplicated() =>
        AppConfigHandler.SplitList(" Chat, flash-sale,,CHAT , qr-scan").Should().Equal("chat", "flash-sale", "qr-scan");
}
