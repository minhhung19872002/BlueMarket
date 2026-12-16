using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Hangfire;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Storefront;
using ShopHub.Application.SystemConfig;
using ShopHub.Infrastructure.Configuration;
using ShopHub.Infrastructure.Outbox;

namespace ShopHub.Infrastructure.ImageSearch;

/// <summary>HTTP client of the image search service (image-search/, spec 7.3).</summary>
public sealed class ImageSearchClient(HttpClient http, ShopHubSettings settings) : IImageSearch
{
    public bool Enabled => settings.ImageSearchUrl is not null;

    private HttpRequestMessage Request(string path, HttpContent content)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"{settings.ImageSearchUrl}{path}") { Content = content };
        if (settings.ImageSearchKey is not null) request.Headers.Add("X-Api-Key", settings.ImageSearchKey);
        return request;
    }

    private async Task<HttpResponseMessage> SendAsync(string path, HttpContent content, CancellationToken ct)
    {
        var response = await http.SendAsync(Request(path, content), ct);
        response.EnsureSuccessStatusCode();
        return response;
    }

    public async Task<IReadOnlyList<ImageSearchHit>> SearchAsync(byte[] image, string fileName, int k, CancellationToken ct)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(image);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "image", string.IsNullOrWhiteSpace(fileName) ? "photo.jpg" : Path.GetFileName(fileName));
        form.Add(new StringContent(k.ToString()), "k");
        using var response = await SendAsync("/search", form, ct);
        var body = await response.Content.ReadFromJsonAsync<SearchResponse>(ct);
        return body?.Results.Where(r => Guid.TryParse(r.ProductId, out _)).Select(r => new ImageSearchHit(Guid.Parse(r.ProductId), r.Score)).ToList() ?? [];
    }

    // Product images are stored with their public URL; the service fetches them from MinIO inside the network
    private string Internal(string url)
    {
        var publicBase = settings.MediaPublicUrl.TrimEnd('/') + "/";
        return url.StartsWith(publicBase, StringComparison.Ordinal) ? $"http://{settings.MinioEndpoint}/{url[publicBase.Length..]}" : url;
    }

    private object Body(IReadOnlyList<ImageIndexItem> items) => new { items = items.Select(i => new { productId = i.ProductId, imageUrl = Internal(i.ImageUrl) }) };

    public async Task IndexAsync(IReadOnlyList<ImageIndexItem> items, CancellationToken ct) =>
        (await SendAsync("/index", JsonContent.Create(Body(items)), ct)).Dispose();

    public async Task RemoveAsync(IReadOnlyList<Guid> productIds, CancellationToken ct) =>
        (await SendAsync("/remove", JsonContent.Create(new { productIds }), ct)).Dispose();

    public async Task ReindexAsync(IReadOnlyList<ImageIndexItem> items, CancellationToken ct) =>
        (await SendAsync("/reindex", JsonContent.Create(Body(items)), ct)).Dispose();

    private sealed record SearchResponse(List<SearchResult> Results);

    private sealed record SearchResult(string ProductId, double Score);
}

/// <summary>
/// Hangfire runs the index calls: retries on its own if the service is down, never blocks the outbox. Its own queue with
/// few workers: each call may wait out the HTTP timeout when the image service hangs, and a backlog of them on the default
/// queue held every worker while payment expiry and the outbox waited (deep test, round I).
/// </summary>
public sealed class ImageIndexJob(ImageIndexSync sync)
{
    public const string QueueName = "images";

    [Queue(QueueName)]
    [AutomaticRetry(Attempts = 5)]
    public Task SyncAsync(Guid[] productIds) => sync.SyncAsync(productIds, CancellationToken.None);

    [Queue(QueueName)]
    [AutomaticRetry(Attempts = 2)]
    [DisableConcurrentExecution(600)]
    public Task ReindexAsync() => sync.ReindexAllAsync(CancellationToken.None);
}

public sealed class HangfireImageIndexQueue(IBackgroundJobClient jobs) : IImageIndexQueue
{
    public void Sync(IReadOnlyList<Guid> productIds) => jobs.Enqueue<ImageIndexJob>(j => j.SyncAsync(productIds.ToArray()));
    public void Reindex() => jobs.Enqueue<ImageIndexJob>(j => j.ReindexAsync());
}

/// <summary>Every product change that reaches the search index also refreshes its image vector.</summary>
public sealed class ImageIndexSyncHandler(IImageSearch search, IImageIndexQueue queue) : IOutboxHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Type => OutboxTypes.SearchSyncProducts;

    public Task HandleAsync(string payload, CancellationToken ct)
    {
        if (!search.Enabled) return Task.CompletedTask;
        var ids = (JsonSerializer.Deserialize<SearchSyncProductsPayload>(payload, Json) ?? throw new InvalidOperationException("Tin rỗng.")).ProductIds;
        if (ids.Count > 0) queue.Sync(ids);
        return Task.CompletedTask;
    }
}
