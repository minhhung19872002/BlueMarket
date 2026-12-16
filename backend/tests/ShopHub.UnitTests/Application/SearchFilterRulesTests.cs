using FluentAssertions;
using ShopHub.Application.Features.Storefront;

namespace ShopHub.UnitTests.Application;

/// <summary>
/// L298 (wave 4 on the live site): an attribute filter without "name=" was dropped by the search engine, so
/// <c>attrs=Màu</c> or <c>attrs=nope:nope</c> returned the whole catalogue as if nothing had been asked.
/// </summary>
public class SearchFilterRulesTests
{
    private static SearchProductsQuery Query(params string[] attrs) => new(null, null, Attrs: attrs);

    [Theory]
    [InlineData("nope:nope")]
    [InlineData("=Xanh")]
    [InlineData("Màu")]
    [InlineData("")]
    public void A_malformed_attribute_filter_is_refused(string attr)
    {
        var result = new SearchProductsValidator().Validate(Query("Màu=Xanh", attr));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.PropertyName == "Attrs" && e.ErrorMessage.Contains("tên=giá trị"));
    }

    [Fact]
    public void Well_formed_attribute_filters_pass()
    {
        new SearchProductsValidator().Validate(Query("Màu=Xanh", "Size=", "Chất liệu=Gỗ=sồi")).IsValid.Should().BeTrue();
        new SearchProductsValidator().Validate(new SearchProductsQuery(null, null)).IsValid.Should().BeTrue();
    }
}
