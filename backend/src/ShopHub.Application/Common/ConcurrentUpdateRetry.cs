using MediatR;
using ShopHub.Application.Abstractions;

namespace ShopHub.Application.Common;

/// <summary>Error codes of the 409 answers that come from the database (returned in the envelope's <c>code</c>).</summary>
public static class ConflictCodes
{
    public const string UniqueViolation = "UNIQUE_VIOLATION";
    public const string CheckViolation = "CHECK_VIOLATION";
    public const string ExclusionViolation = "EXCLUSION_VIOLATION";
    public const string ForeignKeyViolation = "FOREIGN_KEY_VIOLATION";

    /// <summary>Deadlock (40P01) or serialization failure (40001): the whole transaction was rolled back, a re-run is safe.</summary>
    public const string ConcurrentUpdate = "CONCURRENT_UPDATE";
}

/// <summary>
/// Marks a command whose work is all inside the database (no SMS, payment, Redis counter or file written before it
/// commits), so it may simply be run again when Postgres picked it as a deadlock / serialization victim (L147).
/// </summary>
public interface IRetryOnConcurrentUpdate;

/// <summary>
/// Bounded retry of <see cref="IRetryOnConcurrentUpdate"/> commands on <see cref="ConflictCodes.ConcurrentUpdate"/>: up to
/// <see cref="Attempts"/> runs with a short growing, jittered pause; tracked changes of the failed run are dropped. Only the
/// outermost call retries (inside a caller's transaction the caller owns the outcome). After the last try the 409 stands.
/// </summary>
public sealed class ConcurrentUpdateRetryBehavior<TRequest, TResponse>(IApplicationDbContext db) : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    public const int Attempts = 3;

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        if (request is not IRetryOnConcurrentUpdate || db.InTransaction) return await next();
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await next();
            }
            catch (ConflictException ex) when (ex.Code == ConflictCodes.ConcurrentUpdate && attempt < Attempts && !db.InTransaction)
            {
                db.ClearTracking();
                await Task.Delay(TimeSpan.FromMilliseconds(25 * attempt + Random.Shared.Next(25)), ct);
            }
        }
    }
}
