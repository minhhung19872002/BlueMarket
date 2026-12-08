using System.Text.Json;
using ShopHub.Application.Abstractions;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Identity;

/// <summary>
/// ATTT cấp độ 2, mục 3.1: sign-in, failed sign-in, sign-out and password events go to iam.audit_logs next to the
/// data changes the EF interceptor records. Written and saved at once so a failure that ends in an exception is kept.
/// </summary>
public sealed class SecurityAudit(IApplicationDbContext db, ICurrentUser currentUser, IClock clock)
{
    public async Task RecordAsync(string action, Guid? userId, object? detail, CancellationToken ct)
    {
        var json = detail is null ? null : JsonSerializer.Serialize(detail);
        db.AuditLogs.Add(new AuditLog(userId ?? currentUser.UserId, Truncate(currentUser.IpAddress, 64),
            Truncate(currentUser.UserAgent, 500), action, nameof(User), userId?.ToString(), null, json, clock.UtcNow));
        await db.SaveChangesAsync(ct);
    }

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}
