using System.Text;
using System.Text.Json;
using FluentValidation;
using MediatR;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Features.Admin;

// HSMT 3.1 "Nhật ký hệ thống": TLĐ searches the database and server logs gathered in Loki. The query is built here from the
// screen's filters — nobody types LogQL — and every search is written to iam.audit_logs.

public enum SystemLogSource
{
    Db,     // {source="db"}: PostgreSQL (connections, DDL, statements of personal accounts / pgaudit)
    Host,   // {source=~"host|gateway"}: SSH / sudo (journald, auth.log) and the Nginx gateway
}

public enum SystemLogLevel
{
    Warning,
    Error,
}

public record SystemLogLine(DateTimeOffset Time, IReadOnlyDictionary<string, string> Labels, string Line);

/// <summary>Read side of the log store (Loki). <see cref="Configured"/> is false when no address is set.</summary>
public interface ILogStore
{
    bool Configured { get; }

    Task<IReadOnlyList<SystemLogLine>> QueryRangeAsync(string logQl, DateTimeOffset from, DateTimeOffset to, int limit, CancellationToken ct);
}

public static class SystemLogLimits
{
    public static readonly TimeSpan MaxRange = TimeSpan.FromDays(7);
    public static readonly TimeSpan DefaultRange = TimeSpan.FromHours(1);
    public const int MaxLines = 1000;
    public const int DefaultLines = 200;
    public const int MaxFilterLength = 100;
}

/// <summary>LogQL from the screen's filters only. Free text becomes a quoted literal line filter, never a selector or a regex.</summary>
public static class LogQl
{
    private const string Problems = "(?i)(error|fatal|panic|crit|fail|denied|invalid)";
    private const string ProblemsAndWarnings = "(?i)(warn|error|fatal|panic|crit|fail|denied|invalid)";

    public static string Build(SystemLogSource source, string? user, SystemLogLevel? level, string? keyword)
    {
        var q = new StringBuilder(source == SystemLogSource.Db ? "{source=\"db\"}" : "{source=~\"host|gateway\"}");
        if (!string.IsNullOrWhiteSpace(user))
            // PostgreSQL lines carry "user=<role>" (log_line_prefix in deploy/postgres); host lines name the account as is
            q.Append(" |= ").Append(Quote(source == SystemLogSource.Db ? $"user={user.Trim()}" : user.Trim()));
        if (level is { } l) q.Append(" |~ ").Append(Quote(l == SystemLogLevel.Error ? Problems : ProblemsAndWarnings));
        if (!string.IsNullOrWhiteSpace(keyword)) q.Append(" |= ").Append(Quote(keyword.Trim()));
        return q.ToString();
    }

    /// <summary>A LogQL double-quoted string: backslash and quote escaped (control characters are refused by the validator).</summary>
    public static string Quote(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}

public record SystemLogEntryDto(DateTimeOffset Time, string? Source, string? Origin, string Line);

public record SystemLogResultDto(string Query, DateTimeOffset From, DateTimeOffset To, int Limit, IReadOnlyList<SystemLogEntryDto> Entries);

public record SearchSystemLogQuery(
    SystemLogSource Source,
    DateTimeOffset? From = null,
    DateTimeOffset? To = null,
    string? User = null,
    SystemLogLevel? Level = null,
    string? Keyword = null,
    int Limit = SystemLogLimits.DefaultLines) : IRequest<SystemLogResultDto>;

public sealed class SearchSystemLogValidator : AbstractValidator<SearchSystemLogQuery>
{
    public SearchSystemLogValidator()
    {
        RuleFor(x => x.Source).IsInEnum();
        RuleFor(x => x.Level).IsInEnum();
        RuleFor(x => x.Limit).InclusiveBetween(1, SystemLogLimits.MaxLines)
            .WithMessage($"Số dòng mỗi lần tra cứu từ 1 đến {SystemLogLimits.MaxLines}.");
        RuleFor(x => x.User).MaximumLength(64).Must(NoControlCharacters).WithMessage("Tên người dùng không hợp lệ.");
        RuleFor(x => x.Keyword).MaximumLength(SystemLogLimits.MaxFilterLength).Must(NoControlCharacters).WithMessage("Từ khoá không hợp lệ.");
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.From < x.To)
            .WithMessage("Thời điểm bắt đầu phải trước thời điểm kết thúc.");
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.To - x.From <= SystemLogLimits.MaxRange)
            .WithMessage($"Mỗi lần tra cứu tối đa {SystemLogLimits.MaxRange.TotalDays:0} ngày.");
    }

    private static bool NoControlCharacters(string? value) => value is null || !value.Any(char.IsControl);
}

public sealed class SearchSystemLogHandler(ILogStore store, IApplicationDbContext db, ICurrentUser currentUser, IClock clock)
    : IRequestHandler<SearchSystemLogQuery, SystemLogResultDto>
{
    public async Task<SystemLogResultDto> Handle(SearchSystemLogQuery request, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var to = request.To is { } t && t < now ? t : now;
        var from = request.From ?? to - SystemLogLimits.DefaultRange;
        // A range given with only one end is still bounded
        if (to - from > SystemLogLimits.MaxRange) from = to - SystemLogLimits.MaxRange;
        if (from >= to) throw new ValidationException("Thời điểm bắt đầu phải trước thời điểm kết thúc.");
        var query = LogQl.Build(request.Source, request.User, request.Level, request.Keyword);

        // Every search is on record, the ones that fail too
        db.AuditLogs.Add(new AuditLog(currentUser.UserId, Truncate(currentUser.IpAddress, 64), Truncate(currentUser.UserAgent, 500),
            AuditActions.SearchSystemLog, "system_logs", request.Source.ToString().ToLowerInvariant(), null,
            JsonSerializer.Serialize(new { query, from, to, limit = request.Limit }), now));
        await db.SaveChangesAsync(ct);

        if (!store.Configured)
            throw new ServiceUnavailableException("Chưa cấu hình kho nhật ký (SH_LOKI_URL), chưa tra cứu được nhật ký cơ sở dữ liệu và máy chủ.");
        var lines = await store.QueryRangeAsync(query, from, to, request.Limit, ct);
        var entries = lines.OrderByDescending(l => l.Time).Take(request.Limit)
            .Select(l => new SystemLogEntryDto(l.Time, l.Labels.GetValueOrDefault("source"),
                l.Labels.GetValueOrDefault("container") ?? l.Labels.GetValueOrDefault("service") ?? l.Labels.GetValueOrDefault("unit")
                ?? l.Labels.GetValueOrDefault("filename") ?? l.Labels.GetValueOrDefault("host"), l.Line))
            .ToList();
        return new SystemLogResultDto(query, from, to, request.Limit, entries);
    }

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}
