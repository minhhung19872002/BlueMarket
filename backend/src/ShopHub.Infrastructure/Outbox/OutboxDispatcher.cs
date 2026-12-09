using Hangfire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ShopHub.Application.Abstractions;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.SystemConfig;
using ShopHub.Infrastructure.Persistence;

namespace ShopHub.Infrastructure.Outbox;

// Handles one outbox message type; several handlers may share a type (all must succeed, all are idempotent)
public interface IOutboxHandler
{
    string Type { get; }
    Task HandleAsync(string payload, CancellationToken ct);
}

public record OutboxDispatchResult(int Processed, int Failed);

/// <summary>
/// The message being handled, for handlers that need more than its payload: a notification is dated when its event
/// happened, not when the outbox got round to it (G3 A4 — the sample orders' notifications all carried the seed time).
/// </summary>
public sealed class OutboxContext
{
    public DateTimeOffset? OccurredAt { get; set; }
    public Guid? MessageId { get; set; }
}

/// <summary>
/// Delivers pending outbox messages at-least-once. Rows are claimed with FOR UPDATE SKIP LOCKED so parallel
/// workers never pick the same message; a message whose handler keeps failing is retried until
/// JOB.OUTBOX_MAX_ATTEMPTS and then left for manual handling (attempts/last_error stay visible).
/// </summary>
public sealed class OutboxDispatcher(
    ShopHubDbContext db,
    IEnumerable<IOutboxHandler> handlers,
    ISystemParameters parameters,
    IClock clock,
    OutboxContext context,
    ILogger<OutboxDispatcher> logger)
{
    private readonly Dictionary<string, List<IOutboxHandler>> _handlers = handlers.GroupBy(h => h.Type).ToDictionary(g => g.Key, g => g.ToList());

    // Codes, password resets and session cut-offs go first: a backlog of ordinary notifications must never delay them
    private static readonly string[] Urgent = [OutboxTypes.NotifySms, OutboxTypes.NotifyEmail, OutboxTypes.SessionsChanged];

    // One recurring run per process at a time. Overlapping runs used to queue behind a Hangfire distributed lock for up
    // to 300 s each, holding workers (and failing with "Lock timeout") while a reindex backlog was being worked off (L231).
    // Runs on other instances are harmless: rows are claimed with SKIP LOCKED.
    private static readonly SemaphoreSlim JobGate = new(1, 1);

    /// <summary>The recurring job: batch after batch until the outbox is empty or ~45 s have passed (the next run continues).
    /// A run that finds the previous one still going returns at once.</summary>
    [AutomaticRetry(Attempts = 0)]
    public async Task RunJobAsync()
    {
        if (!await JobGate.WaitAsync(0)) return;
        try { await RunBatchesAsync(); }
        finally { JobGate.Release(); }
    }

    private async Task RunBatchesAsync()
    {
        var batchSize = (int)await parameters.GetIntAsync(ParameterKeys.JobOutboxBatchSize, CancellationToken.None);
        var until = DateTime.UtcNow.AddSeconds(45);
        while (DateTime.UtcNow < until)
        {
            var result = await DispatchAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            if (result.Processed + result.Failed < batchSize) break;
        }
    }

    /// <param name="onlyTypes">Only these message types (the sample seeder delivers order events before the search index
    /// exists — search messages must wait for it, G3 L169); null = all.</param>
    /// <remarks>Urgent messages (OTP SMS, email, session cut-offs) are claimed and committed in a batch of their own
    /// before the rest: sharing a transaction with a slow message (a search sync waiting for Meilisearch) kept an OTP
    /// uncommitted — and its delivery record invisible — until that message finished (L231, HSMT 3.2.5 c).</remarks>
    public async Task<OutboxDispatchResult> DispatchAsync(CancellationToken ct, IReadOnlyCollection<string>? onlyTypes = null)
    {
        string[] urgent = onlyTypes is null ? Urgent : Urgent.Intersect(onlyTypes).ToArray();
        var first = urgent.Length > 0 ? await DispatchBatchAsync(urgent, [], ct) : new OutboxDispatchResult(0, 0);

        // The rest: every other type, or the requested ones that are not urgent
        var others = onlyTypes?.Except(Urgent).ToArray();
        if (others is { Length: 0 }) return first;
        var second = await DispatchBatchAsync(others ?? [], others is null ? Urgent : [], ct);
        return new OutboxDispatchResult(first.Processed + second.Processed, first.Failed + second.Failed);
    }

    /// <summary>Only OTP SMS, email and session cut-offs: the in-process fast lane, never held up by other messages.</summary>
    public Task<OutboxDispatchResult> DispatchUrgentAsync(CancellationToken ct) => DispatchBatchAsync(Urgent, [], ct);

    // include empty = every type; exclude empty = none excluded
    private async Task<OutboxDispatchResult> DispatchBatchAsync(string[] include, string[] exclude, CancellationToken ct)
    {
        var batchSize = (int)await parameters.GetIntAsync(ParameterKeys.JobOutboxBatchSize, ct);
        var maxAttempts = (int)await parameters.GetIntAsync(ParameterKeys.JobOutboxMaxAttempts, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var batch = await db.OutboxMessages
            .FromSqlInterpolated($"""
                SELECT * FROM sys.outbox_messages
                WHERE processed_at IS NULL AND attempts < {maxAttempts}
                  AND (cardinality({include}) = 0 OR type = ANY({include}))
                  AND NOT (type = ANY({exclude}))
                ORDER BY occurred_at, id
                LIMIT {batchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(ct);

        int processed = 0, failed = 0;
        foreach (var message in batch)
        {
            try
            {
                if (!_handlers.TryGetValue(message.Type, out var forType))
                    throw new InvalidOperationException($"Không có bộ xử lý cho loại tin outbox '{message.Type}'.");

                // A failure retries the whole message later: every handler is idempotent
                context.OccurredAt = message.OccurredAt;
                context.MessageId = message.Id;
                foreach (var handler in forType) await handler.HandleAsync(message.Payload, ct);
                message.MarkProcessed(clock.UtcNow);
                processed++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                message.MarkFailed(ex.Message);
                failed++;
                logger.LogWarning(ex, "Outbox message {MessageId} ({Type}) failed, attempt {Attempt}",
                    message.Id, message.Type, message.Attempts);
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new OutboxDispatchResult(processed, failed);
    }
}

// Removes delivered messages older than JOB.OUTBOX_RETENTION_DAYS
public sealed class OutboxCleanupJob(ShopHubDbContext db, ISystemParameters parameters, IClock clock)
{
    [DisableConcurrentExecution(timeoutInSeconds: 600)]
    public async Task<int> RunAsync()
    {
        var days = await parameters.GetIntAsync(ParameterKeys.JobOutboxRetentionDays);
        var cutoff = clock.UtcNow.AddDays(-days);
        return await db.OutboxMessages
            .Where(m => m.ProcessedAt != null && m.ProcessedAt < cutoff)
            .ExecuteDeleteAsync();
    }
}
