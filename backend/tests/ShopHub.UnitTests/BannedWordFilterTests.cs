using FluentAssertions;
using ShopHub.Application.Features.Content;

namespace ShopHub.UnitTests;

public class BannedWordFilterTests
{
    [Fact]
    public void Masks_whole_words_ignoring_accents_and_case()
    {
        var (text, masked) = BannedWordFilter.Mask("Shop này LỪA   ĐẢO thật, đừng lừa dảo ai", ["lừa đảo"]);
        masked.Should().BeTrue();
        text.Should().Be("Shop này ***   *** thật, đừng *** *** ai");
    }

    [Fact]
    public void Leaves_words_that_only_contain_a_banned_word()
    {
        BannedWordFilter.Mask("Bánh ngon", ["ngu"]).Should().Be(("Bánh ngon", false));
        BannedWordFilter.Mask("", ["ngu"]).Masked.Should().BeFalse();
    }
}
