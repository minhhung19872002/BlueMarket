using ShopHub.Domain.Common;

namespace ShopHub.Domain.Engage;

/// <summary>
/// UC56 bộ đếm truy cập: one row per day (Vietnam time), copied from the Redis counters (HyperLogLog of visitors, page
/// views) by a recurring job; the running total is the sum of past days plus today's live count.
/// </summary>
public class VisitStat : Entity
{
    private VisitStat() { }

    public VisitStat(DateOnly day) => Day = day;

    public DateOnly Day { get; private set; }
    public long Visitors { get; private set; }
    public long PageViews { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Counts only grow: a Redis restart that lost the day's keys does not wipe what was already saved.</summary>
    public void Record(long visitors, long pageViews, DateTimeOffset now)
    {
        Visitors = Math.Max(Visitors, visitors);
        PageViews = Math.Max(PageViews, pageViews);
        UpdatedAt = now;
    }
}
