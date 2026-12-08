using System.Security.Cryptography;
using System.Text;
using ShopHub.Application.Abstractions;
using StackExchange.Redis;

namespace ShopHub.Infrastructure.Identity;

/// <summary>Two-step sign-in tickets in Redis: the key is a hash of the ticket, the value the user id.</summary>
public sealed class RedisTwoFactorChallengeStore(IConnectionMultiplexer redis) : ITwoFactorChallengeStore
{
    private static string Key(string ticket) =>
        "sh:auth:2fa:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ticket)))[..40];

    public async Task<string> CreateAsync(Guid userId, TimeSpan ttl, CancellationToken ct)
    {
        var ticket = Base64Url(RandomNumberGenerator.GetBytes(32));
        var key = Key(ticket);
        var db = redis.GetDatabase();
        await db.HashSetAsync(key, [new HashEntry("user", userId.ToString()), new HashEntry("fails", 0)]);
        await db.KeyExpireAsync(key, ttl);
        return ticket;
    }

    public async Task<Guid?> FindAsync(string ticket, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(ticket) || ticket.Length > 100) return null;
        var value = await redis.GetDatabase().HashGetAsync(Key(ticket), "user");
        return Guid.TryParse(value.ToString(), out var id) ? id : null;
    }

    public async Task<int> RegisterFailureAsync(string ticket, CancellationToken ct) =>
        (int)await redis.GetDatabase().HashIncrementAsync(Key(ticket), "fails");

    public Task RemoveAsync(string ticket, CancellationToken ct) => redis.GetDatabase().KeyDeleteAsync(Key(ticket));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
