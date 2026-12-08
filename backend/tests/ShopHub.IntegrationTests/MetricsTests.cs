using System.Net;
using FluentAssertions;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>Spec 10: /metrics for Prometheus inside the network only, with HTTP and business series.</summary>
[Collection(ApiCollection.Name)]
public class MetricsTests(ApiFactory factory)
{
    [Fact]
    public async Task Metrics_show_http_and_otp_series_inside_the_network_and_nothing_through_the_gateway()
    {
        // Registering sends an OTP: shophub_otp_issued appears
        await factory.RegisterAsync(ApiFactory.NewPhone());

        var client = factory.CreateClient();
        var response = await client.GetAsync("/metrics");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var text = await response.Content.ReadAsStringAsync();
        text.Should().Contain("http_request_duration_seconds").And.Contain("shophub_otp_issued");
        // Label values only (sample values can hold long decimals)
        text.Should().NotMatchRegex(@"=""(\+84|0)\d{9}""", "số điện thoại không bao giờ là nhãn của số đo");

        var viaGateway = new HttpRequestMessage(HttpMethod.Get, "/metrics");
        viaGateway.Headers.Add("X-Forwarded-For", "203.0.113.7");
        (await client.SendAsync(viaGateway)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
