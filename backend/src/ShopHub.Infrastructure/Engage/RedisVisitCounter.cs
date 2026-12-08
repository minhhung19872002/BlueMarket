using System.Security.Cryptography;
using System.Text;
using ShopHub.Application.Abstractions;
using StackExchange.Redis;

namespace ShopHub.Infrastructure.Engage;

/// <summary>
/// UC56: distinct visitors per day in a HyperLogLog (≈ 12 KB whatever the traffic), page views in a counter, visitors
/// online in a sorted set scored by last-seen time. Day keys live 3 days — the flush job copies them to the database.
/// </summary>
public sealed class RedisVisitCounter(IConnectionMultiplexer redis) : IVisitCounter
{
    private static readonly TimeSpan DayKeyLifetime = TimeSpan.FromDays(3);
    private static readonly TimeSpan OnlineWindow = TimeSpan.FromMinutes(5);
    private const string OnlineKey = "sh:visits:online";

    private static string VisitorsKey(DateOnly day) => $"sh:visits:uv:{day:yyyyMMdd}";
    private static string PageViewsKey(DateOnly day) => $"sh:visits:pv:{day:yyyyMMdd}";

    // The browser's id is hashed: nothing in Redis can be traced back to a device
    private static string Hash(string visitorId) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(visitorId)))[..24];

    public async Task TrackAsync(string visitorId, DateOnly day, DateTimeOffset now, CancellationToken ct)
    {
        var member = Hash(visitorId);
        var batch = redis.GetDatabase().CreateBatch();
        var tasks = new Task[]
        {
            batch.HyperLogLogAddAsync(VisitorsKey(day), member),
            batch.KeyExpireAsync(VisitorsKey(day), DayKeyLifetime),
            batch.StringIncrementAsync(PageViewsKey(day)),
            batch.KeyExpireAsync(PageViewsKey(day), DayKeyLifetime),
            batch.SortedSetAddAsync(OnlineKey, member, now.ToUnixTimeSeconds()),
        };
        batch.Execute();
        await Task.WhenAll(tasks);
    }

    public async Task<(long Visitors, long PageViews)> DayAsync(DateOnly day, CancellationToken ct)
    {
        var db = redis.GetDatabase();
        var visitors = await db.HyperLogLogLengthAsync(VisitorsKey(day));
        var pageViews = await db.StringGetAsync(PageViewsKey(day));
        return (visitors, pageViews.TryParse(out long pv) ? pv : 0);
    }

    public async Task<long> OnlineAsync(DateTimeOffset now, CancellationToken ct)
    {
        var db = redis.GetDatabase();
        var since = (now - OnlineWindow).ToUnixTimeSeconds();
        await db.SortedSetRemoveRangeByScoreAsync(OnlineKey, double.NegativeInfinity, since, Exclude.Stop);
        return await db.SortedSetLengthAsync(OnlineKey);
    }
}
