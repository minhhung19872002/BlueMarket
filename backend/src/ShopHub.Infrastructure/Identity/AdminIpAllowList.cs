using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Features.Admin;
using ShopHub.Domain.Iam;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Identity;

/// <summary>
/// ATTT 2.2: active admin address rules, read from iam.admin_ip_rules and kept for 30 seconds per instance
/// (a change on another instance applies within that time; on this one at once through <see cref="Invalidate"/>).
/// </summary>
public sealed class AdminIpAllowList(IServiceScopeFactory scopeFactory, IClock clock) : IAdminIpAllowList
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);
    private volatile Snapshot? _snapshot;

    private sealed record Snapshot(IReadOnlyList<CidrRange> Ranges, DateTimeOffset LoadedAt);

    public async Task<bool> IsAllowedAsync(IPAddress? address, CancellationToken ct = default)
    {
        var snapshot = _snapshot;
        if (snapshot is null || clock.UtcNow - snapshot.LoadedAt > Ttl)
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ShopHubDbContext>();
            var cidrs = await db.AdminIpRules.AsNoTracking().Where(r => r.IsActive).Select(r => r.Cidr).ToListAsync(ct);
            snapshot = new Snapshot(cidrs.Select(CidrRange.Parse).ToList(), clock.UtcNow);
            _snapshot = snapshot;
        }

        if (snapshot.Ranges.Count == 0) return true;
        return address is not null && snapshot.Ranges.Any(r => r.Contains(address));
    }

    public void Invalidate() => _snapshot = null;
}
