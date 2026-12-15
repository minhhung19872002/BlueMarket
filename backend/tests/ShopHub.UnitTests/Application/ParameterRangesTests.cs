using FluentAssertions;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.SystemConfig;

namespace ShopHub.UnitTests.Application;

/// <summary>L296: an integer parameter outside its range is refused on the admin screen.</summary>
public class ParameterRangesTests
{
    [Fact]
    public void Every_shipped_default_is_inside_its_range()
    {
        var outside = ParameterCatalog.All.Where(p => p.DataType == ParameterDataType.Int && ParameterRanges.Validate(p.Key, p.DefaultValue) is not null)
            .Select(p => $"{p.Key}={p.DefaultValue}").ToList();
        outside.Should().BeEmpty();
    }

    [Theory]
    [InlineData(ParameterKeys.AuthMaxFailedLogin, "0")]
    [InlineData(ParameterKeys.AccountMaxAddresses, "-1")]
    [InlineData(ParameterKeys.SecurityPasswordMinLength, "99999999999")]
    [InlineData(ParameterKeys.SecurityPasswordMinLength, "4")]
    [InlineData(ParameterKeys.SecurityAuditRetentionMonths, "6")]
    [InlineData(ParameterKeys.SmsAlertFailedPercent, "150")]
    [InlineData(ParameterKeys.ReviewWindowDays, "-3")]
    [InlineData(ParameterKeys.FinanceWithdrawMin, "3000000000")]
    public void Out_of_range_values_are_refused(string key, string value) =>
        ParameterRanges.Validate(key, value).Should().NotBeNull();

    [Theory]
    [InlineData(ParameterKeys.AuthMaxFailedLogin, "2")]
    [InlineData(ParameterKeys.SecurityPasswordMinLength, "12")]
    [InlineData(ParameterKeys.FinanceReleaseHoldDays, "0")]
    public void In_range_values_pass(string key, string value) => ParameterRanges.Validate(key, value).Should().BeNull();
}
