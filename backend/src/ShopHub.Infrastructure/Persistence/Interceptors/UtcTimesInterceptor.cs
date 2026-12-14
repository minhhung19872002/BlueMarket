using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ShopHub.Infrastructure.Persistence.Interceptors;

/// <summary>
/// L287: Npgsql writes only offset 0 to timestamptz and throws on anything else. Times that come from outside — a carrier
/// webhook's "2026-12-14T10:00:00+07:00", a parsed file, a client value — are turned into the same instant in UTC before
/// every save, whatever path set them. Query parameters are handled at the API boundary (UtcInstantModelBinder).
/// </summary>
public sealed class UtcTimesInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Normalise(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Normalise(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public static void Normalise(DbContext? context)
    {
        if (context is null) return;
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            foreach (var property in entry.Properties)
            {
                if (property.CurrentValue is DateTimeOffset { Offset.Ticks: not 0 } value)
                    property.CurrentValue = value.ToUniversalTime();
            }
        }
    }
}
