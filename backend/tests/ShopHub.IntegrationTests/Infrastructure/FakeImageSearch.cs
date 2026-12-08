using System.Collections.Concurrent;
using ShopHub.Application.Features.Storefront;

namespace ShopHub.IntegrationTests.Infrastructure;

/// <summary>Image search service double: answers with <see cref="NextHits"/>, records index calls and queued work.</summary>
public sealed class FakeImageSearch : IImageSearch, IImageIndexQueue
{
    public bool Enabled => true;
    public List<ImageSearchHit> NextHits { get; set; } = [];
    public ConcurrentQueue<ImageIndexItem> Indexed { get; } = new();
    public ConcurrentQueue<Guid> Removed { get; } = new();
    public ConcurrentQueue<Guid> QueuedSync { get; } = new();
    public int ReindexRequests;

    public Task<IReadOnlyList<ImageSearchHit>> SearchAsync(byte[] image, string fileName, int k, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ImageSearchHit>>(NextHits.Take(k).ToList());

    public Task IndexAsync(IReadOnlyList<ImageIndexItem> items, CancellationToken ct)
    {
        foreach (var i in items) Indexed.Enqueue(i);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(IReadOnlyList<Guid> productIds, CancellationToken ct)
    {
        foreach (var id in productIds) Removed.Enqueue(id);
        return Task.CompletedTask;
    }

    public Task ReindexAsync(IReadOnlyList<ImageIndexItem> items, CancellationToken ct) => IndexAsync(items, ct);

    public void Sync(IReadOnlyList<Guid> productIds)
    {
        foreach (var id in productIds) QueuedSync.Enqueue(id);
    }

    public void Reindex() => Interlocked.Increment(ref ReindexRequests);
}
