namespace ShopHub.Application.Abstractions;

/// <summary>UC56: live visit counters shared by every API instance (Redis HyperLogLog + online set).</summary>
public interface IVisitCounter
{
    /// <summary>One page view by a visitor (an opaque id the browser keeps) on the given Vietnam day.</summary>
    Task TrackAsync(string visitorId, DateOnly day, DateTimeOffset now, CancellationToken ct);

    /// <summary>Distinct visitors and page views counted for a day (0 when the keys have expired).</summary>
    Task<(long Visitors, long PageViews)> DayAsync(DateOnly day, CancellationToken ct);

    /// <summary>Visitors seen in the last few minutes.</summary>
    Task<long> OnlineAsync(DateTimeOffset now, CancellationToken ct);
}
