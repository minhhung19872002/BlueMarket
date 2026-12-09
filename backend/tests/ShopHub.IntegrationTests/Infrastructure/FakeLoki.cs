using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ShopHub.IntegrationTests.Infrastructure;

/// <summary>Stands in for Loki's read API (http://loki.test): records every query, answers with <see cref="Lines"/>.</summary>
public sealed class FakeLoki
{
    public const string BaseUrl = "http://loki.test";

    public ConcurrentQueue<Uri> Requests { get; } = new();

    // (labels, unix ms, line) returned by every query_range call
    public List<(Dictionary<string, string> Labels, long UnixMs, string Line)> Lines { get; } = [];
}

public sealed class FakeLokiHandler(FakeLoki loki) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        loki.Requests.Enqueue(request.RequestUri!);
        if (request.RequestUri!.AbsolutePath != "/loki/api/v1/query_range")
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        var result = loki.Lines.GroupBy(l => JsonSerializer.Serialize(l.Labels)).Select(g => new
        {
            stream = g.First().Labels,
            values = g.Select(l => new[] { (l.UnixMs * 1_000_000).ToString(), l.Line }).ToArray(),
        });
        var body = JsonSerializer.Serialize(new { status = "success", data = new { resultType = "streams", result } });
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}
