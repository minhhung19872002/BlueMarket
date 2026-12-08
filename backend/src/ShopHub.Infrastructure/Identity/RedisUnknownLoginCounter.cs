using System.Security.Cryptography;
using System.Text;
using ShopHub.Application.Abstractions;
using StackExchange.Redis;

namespace ShopHub.Infrastructure.Identity;

/// <summary>
/// Failed sign-ins for identifiers without an account, counted in Redis (shared by every API instance) with the same
/// window / limit / lock as real accounts. Keys hold a hash of the identifier, never the phone or e-mail itself.
/// </summary>
public sealed class RedisUnknownLoginCounter(IConnectionMultiplexer redis, IClock clock) : IUnknownLoginCounter
{
    // KEYS[1] counter, KEYS[2] lock · ARGV[1] max, ARGV[2] window ms, ARGV[3] lockout ms
    // Returns {tries left, lock ms left}
    private const string Script = """
        local lockTtl = redis.call('PTTL', KEYS[2])
        if lockTtl > 0 then return {0, lockTtl} end
        local count = redis.call('INCR', KEYS[1])
        if count == 1 then redis.call('PEXPIRE', KEYS[1], ARGV[2]) end
        if count >= tonumber(ARGV[1]) then
            redis.call('DEL', KEYS[1])
            redis.call('SET', KEYS[2], '1', 'PX', ARGV[3])
            return {0, tonumber(ARGV[3])}
        end
        return {tonumber(ARGV[1]) - count, 0}
        """;

    public async Task<int> FailuresAsync(string identifier, CancellationToken ct)
    {
        var value = await redis.GetDatabase().StringGetAsync($"sh:auth:unknown:{Hash(identifier)}");
        return value.TryParse(out int count) ? count : 0;
    }

    private static string Hash(string identifier) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identifier.Trim().ToLowerInvariant())))[..32];

    public async Task<(int Remaining, DateTimeOffset? LockedUntil)> RegisterFailureAsync(string identifier, int maxFailures,
        TimeSpan window, TimeSpan lockout, CancellationToken ct)
    {
        var hash = Hash(identifier);
        var result = (RedisResult[])(await redis.GetDatabase().ScriptEvaluateAsync(Script,
            [$"sh:auth:unknown:{hash}", $"sh:auth:unknown-lock:{hash}"],
            [maxFailures, (long)window.TotalMilliseconds, (long)lockout.TotalMilliseconds]))!;
        var remaining = (int)result[0];
        var lockMs = (long)result[1];
        return (remaining, lockMs > 0 ? clock.UtcNow.AddMilliseconds(lockMs) : null);
    }
}
