using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Identity;
using ShopHub.Application.SystemConfig;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Identity;

/// <summary>
/// ATTT 2.1 (Phase 17 item 35): records each session's last request in iam.refresh_tokens.last_activity_at and closes a
/// session idle past SECURITY.IDLE_TIMEOUT_MINUTES. A session is written at most once a minute per instance, so a busy
/// page costs one UPDATE a minute, not one per request.
/// </summary>
public sealed class SessionActivityTracker(IServiceScopeFactory scopeFactory, ISystemParameters parameters, IClock clock) : ISessionActivity
{
    private static readonly TimeSpan WriteEvery = TimeSpan.FromMinutes(1);
    private const int MaxTracked = 200_000;
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _written = new();

    public async Task<bool> TouchAsync(Guid userId, Guid sessionId, CancellationToken ct = default)
    {
        var now = clock.UtcNow;
        if (_written.TryGetValue(sessionId, out var at) && now - at < WriteEvery) return true;

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopHubDbContext>();
        var family = db.RefreshTokens.Where(t => t.UserId == userId && t.FamilyId == sessionId && t.RevokedAt == null);

        var idleMinutes = (int)await parameters.GetIntAsync(ParameterKeys.SecurityIdleTimeoutMinutes, ct);
        if (idleMinutes > 0)
        {
            var last = await family.MaxAsync(t => (DateTimeOffset?)(t.LastActivityAt ?? t.CreatedAt), ct);
            if (last is { } lastActivity && now - lastActivity > TimeSpan.FromMinutes(idleMinutes))
            {
                _written.TryRemove(sessionId, out _);
                await scope.ServiceProvider.GetRequiredService<SessionService>().CloseIdleAsync(userId, sessionId, idleMinutes, lastActivity);
                return false;
            }
        }

        await family.ExecuteUpdateAsync(s => s.SetProperty(t => t.LastActivityAt, now), ct);
        if (_written.Count > MaxTracked) _written.Clear();
        _written[sessionId] = now;
        return true;
    }
}
