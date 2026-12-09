using System.Net;
using FluentAssertions;
using ShopHub.Application.Identity;
using Xunit;

namespace ShopHub.UnitTests;

/// <summary>SPEC 7.2: OTP requests from blocked networks / countries outside the allowed list are refused.</summary>
public class OtpOriginTests
{
    [Theory]
    [InlineData("203.0.113.9", true)]
    [InlineData("198.51.100.7", true)]
    [InlineData("198.51.100.8", false)]
    [InlineData("10.0.0.1", false)]
    public void Blocked_networks(string ip, bool blocked) =>
        OtpOrigin.IsBlocked(IPAddress.Parse(ip), "203.0.113.0/24, 198.51.100.7, not-an-ip").Should().Be(blocked);

    [Fact]
    public void An_empty_list_blocks_nobody() => OtpOrigin.IsBlocked(IPAddress.Parse("203.0.113.9"), "").Should().BeFalse();

    [Theory]
    [InlineData("VN", "VN", true)]
    [InlineData("vn", "VN, LA", true)]
    [InlineData("US", "VN", false)]
    [InlineData(null, "VN", true)]
    [InlineData("US", "", true)]
    public void Allowed_countries(string? country, string list, bool allowed) => OtpOrigin.CountryAllowed(country, list).Should().Be(allowed);
}
