using System.Globalization;
using System.Text.Json;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Admin;
using ShopHub.Infrastructure.Configuration;

namespace ShopHub.Infrastructure.Logging;

/// <summary>
/// Loki's read API (<c>/loki/api/v1/query_range</c>) for the "Nhật ký hệ thống" screen. Only ever receives LogQL built by
/// <see cref="LogQl"/>; the range and the line count are bounded by the caller.
/// </summary>
public sealed class LokiLogStore(IHttpClientFactory httpClients, ShopHubSettings settings) : ILogStore
{
    public const string HttpClientName = "loki";

    public bool Configured => settings.LokiQueryUrl is not null;

    public async Task<IReadOnlyList<SystemLogLine>> QueryRangeAsync(string logQl, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct)
    {
        var url = $"{settings.LokiQueryUrl}/loki/api/v1/query_range?query={Uri.EscapeDataString(logQl)}"
                  + $"&start={Nanos(from)}&end={Nanos(to)}&limit={limit}&direction=backward";
        using var response = await httpClients.CreateClient(HttpClientName).GetAsync(url, ct);
        if (!response.IsSuccessStatusCode)
            throw new ServiceUnavailableException($"Kho nhật ký trả lỗi {(int)response.StatusCode}, vui lòng thử lại sau.");

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        var lines = new List<SystemLogLine>();
        if (!json.RootElement.TryGetProperty("data", out var data) || !data.TryGetProperty("result", out var result)) return lines;
        foreach (var s in result.EnumerateArray())
        {
            var labels = s.TryGetProperty("stream", out var st) && st.ValueKind == JsonValueKind.Object
                ? st.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? string.Empty)
                : new Dictionary<string, string>();
            if (!s.TryGetProperty("values", out var values)) continue;
            foreach (var v in values.EnumerateArray())
            {
                if (v.GetArrayLength() < 2 || !long.TryParse(v[0].GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var ns)) continue;
                lines.Add(new SystemLogLine(DateTimeOffset.FromUnixTimeMilliseconds(ns / 1_000_000), labels, v[1].GetString() ?? string.Empty));
            }
        }
        return lines;
    }

    private static string Nanos(DateTimeOffset t) => (t.ToUnixTimeMilliseconds() * 1_000_000).ToString(CultureInfo.InvariantCulture);
}
