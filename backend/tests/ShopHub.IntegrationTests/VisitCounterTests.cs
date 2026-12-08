using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Engage;
using ShopHub.IntegrationTests.Infrastructure;

namespace ShopHub.IntegrationTests;

/// <summary>UC56: số lượt truy cập (HyperLogLog per day, online set) and the job that copies the day into the database.</summary>
[Collection(ApiCollection.Name)]
public class VisitCounterTests(ApiFactory factory)
{
    private async Task<(long Total, long Today, long Online)> StatsAsync(HttpClient client)
    {
        var d = (await (await client.GetAsync("/api/site/visits")).ReadEnvelopeAsync()).Data;
        return (d.GetProperty("total").GetInt64(), d.GetProperty("today").GetInt64(), d.GetProperty("online").GetInt64());
    }

    [Fact]
    public async Task Distinct_visitors_are_counted_once_and_flushed_to_the_database()
    {
        var client = factory.CreateClient();
        var before = await StatsAsync(client);
        var a = Guid.NewGuid().ToString();
        var b = Guid.NewGuid().ToString();
        foreach (var id in new[] { a, a, b, a })
            (await client.PostAsJsonAsync("/api/site/visits", new { visitorId = id })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsJsonAsync("/api/site/visits", new { visitorId = "<script>" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var after = await StatsAsync(client);
        // HyperLogLog is approximate, but two new members on a small set are exact
        (after.Today - before.Today).Should().Be(2);
        (after.Total - before.Total).Should().Be(2);
        after.Online.Should().BeGreaterThanOrEqualTo(2);

        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<VisitFlushService>().RunAsync(CancellationToken.None);
        var today = VietnamTime.Today(DateTimeOffset.UtcNow);
        var row = await factory.WithDbAsync(db => db.VisitStats.SingleAsync(v => v.Day == today));
        row.Visitors.Should().Be(after.Today);
        row.PageViews.Should().BeGreaterThanOrEqualTo(4);
    }
}
