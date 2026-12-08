using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Admin;
using ShopHub.Application.SystemConfig;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Configuration;

public sealed class EnvironmentSecrets(IConfiguration configuration) : IEnvironmentSecrets
{
    public bool Has(string variable) => !string.IsNullOrWhiteSpace(configuration[variable]);
    public string? Get(string variable) => Has(variable) ? configuration[variable]!.Trim() : null;
}

/// <summary>
/// Value typed in the admin screen (decrypted) → else the environment variable → else null. Cached one minute per
/// instance; the instance that saves a value drops its copy at once.
/// </summary>
public sealed class SecretStore(IServiceScopeFactory scopes, IMemoryCache cache, IDataEncryptor encryptor, IEnvironmentSecrets environment) : ISecretStore
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);
    private static string CacheKey(string key) => $"secret:{key}";

    public async Task<string?> GetAsync(string key, CancellationToken ct = default)
    {
        if (cache.TryGetValue(CacheKey(key), out string? cached)) return cached;
        string? value;
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ShopHubDbContext>();
            var cipher = await db.SecretSettings.AsNoTracking().Where(s => s.Key == key).Select(s => s.SecretValue).FirstOrDefaultAsync(ct);
            value = cipher is not null ? encryptor.Decrypt(cipher)
                : SecretKeys.Find(key) is { } definition ? environment.Get(definition.EnvironmentVariable) : null;
        }
        cache.Set(CacheKey(key), value, Lifetime);
        return value;
    }

    public void Invalidate(string? key = null)
    {
        foreach (var k in key is null ? SecretKeys.All.Select(d => d.Key) : [key]) cache.Remove(CacheKey(k));
    }
}
