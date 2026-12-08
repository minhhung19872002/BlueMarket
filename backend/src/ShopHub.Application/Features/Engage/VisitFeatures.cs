using System.Text.RegularExpressions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Domain.Engage;

namespace ShopHub.Application.Features.Engage;

// UC56 Liên hệ: số lượt truy cập (tổng + hôm nay + đang online)

public record RecordVisitCommand(string VisitorId) : IRequest<Unit>;

public sealed partial class RecordVisitValidator : AbstractValidator<RecordVisitCommand>
{
    public RecordVisitValidator() =>
        RuleFor(x => x.VisitorId).Must(v => v is not null && VisitorShape().IsMatch(v)).WithMessage("Mã khách truy cập không hợp lệ.");

    [GeneratedRegex("^[A-Za-z0-9-]{8,64}$")]
    private static partial Regex VisitorShape();
}

public sealed class RecordVisitHandler(IVisitCounter counter, IClock clock) : IRequestHandler<RecordVisitCommand, Unit>
{
    public async Task<Unit> Handle(RecordVisitCommand request, CancellationToken ct)
    {
        var now = clock.UtcNow;
        await counter.TrackAsync(request.VisitorId, VietnamTime.Today(now), now, ct);
        return Unit.Value;
    }
}

public record VisitStatsDto(long Total, long Today, long Online, long PageViewsToday);

public record VisitStatsQuery : IRequest<VisitStatsDto>;

public sealed class VisitStatsHandler(IApplicationDbContext db, IVisitCounter counter, IClock clock) : IRequestHandler<VisitStatsQuery, VisitStatsDto>
{
    public async Task<VisitStatsDto> Handle(VisitStatsQuery request, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var today = VietnamTime.Today(now);
        var past = await db.VisitStats.Where(v => v.Day < today).SumAsync(v => (long?)v.Visitors, ct) ?? 0;
        var (visitors, pageViews) = await counter.DayAsync(today, ct);
        return new VisitStatsDto(past + visitors, visitors, await counter.OnlineAsync(now, ct), pageViews);
    }
}

/// <summary>Copies yesterday's and today's Redis counts into <see cref="VisitStat"/> rows (run by the recurring job).</summary>
public sealed class VisitFlushService(IApplicationDbContext db, IVisitCounter counter, IClock clock)
{
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var today = VietnamTime.Today(now);
        var written = 0;
        foreach (var day in new[] { today.AddDays(-1), today })
        {
            var (visitors, pageViews) = await counter.DayAsync(day, ct);
            if (visitors == 0 && pageViews == 0) continue;
            var row = await db.VisitStats.FirstOrDefaultAsync(v => v.Day == day, ct);
            if (row is null) db.VisitStats.Add(row = new VisitStat(day));
            row.Record(visitors, pageViews, now);
            written++;
        }
        await db.SaveChangesAsync(ct);
        return written;
    }
}
