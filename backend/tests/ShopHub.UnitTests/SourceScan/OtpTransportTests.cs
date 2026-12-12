using FluentAssertions;
using Microsoft.Extensions.Configuration;
using ShopHub.Infrastructure.Configuration;

namespace ShopHub.UnitTests.SourceScan;

/// <summary>
/// HSMT 3.2.5 d (HTTPS / TLS for the OTP channel): browsers and apps reach the API only over TLS 1.2 / 1.3 with HSTS,
/// and the SMS providers are called over HTTPS unless an operator types another endpoint on purpose.
/// </summary>
public class OtpTransportTests
{
    private static string Read(params string[] path) => File.ReadAllText(Path.Combine([RepoFiles.RepoRoot, .. path]));

    [Fact]
    public void The_public_gateway_speaks_only_tls_1_2_and_1_3_with_hsts()
    {
        Read("deploy", "nginx", "gateway-https.conf").Should().MatchRegex(@"ssl_protocols\s+TLSv1\.2 TLSv1\.3;");
        Read("deploy", "nginx", "security-headers.inc").Should().Contain("Strict-Transport-Security \"max-age=31536000");
    }

    [Fact]
    public void Sms_providers_are_called_over_https_by_default()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["SH_ESMS_API_KEY"] = "k", ["SH_ESMS_SECRET_KEY"] = "s", ["SH_ESMS_BRANDNAME"] = "CHOTET",
            ["SH_SPEEDSMS_ACCESS_TOKEN"] = "t", ["SH_SPEEDSMS_BRANDNAME"] = "CHOTET",
        }).Build();
        var settings = ProviderSettings.FromConfiguration(config);
        new Uri(settings.Esms!.Endpoint).Scheme.Should().Be(Uri.UriSchemeHttps);
        new Uri(settings.SpeedSms!.Endpoint).Scheme.Should().Be(Uri.UriSchemeHttps);
    }
}
