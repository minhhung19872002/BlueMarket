using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Account;
using ShopHub.Domain.Engage;

namespace ShopHub.Application.Features.Engage;

// UC29: the signed-in buyer's search history on the server (shared by web and the mobile app)

internal static class SearchHistoryRules
{
    public const int Keep = 20;

    public static string Clean(string keyword) => string.Join(' ', keyword.Split(' ', StringSplitOptions.RemoveEmptyEntries));
}

public record MySearchHistoryQuery(int Take = 10) : IRequest<IReadOnlyList<string>>;

public sealed class MySearchHistoryHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<MySearchHistoryQuery, IReadOnlyList<string>>
{
    public async Task<IReadOnlyList<string>> Handle(MySearchHistoryQuery request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        return await db.SearchHistory.AsNoTracking().Where(h => h.UserId == userId)
            .OrderByDescending(h => h.SearchedAt).ThenBy(h => h.Id).Take(Math.Clamp(request.Take, 1, SearchHistoryRules.Keep))
            .Select(h => h.Keyword).ToListAsync(ct);
    }
}

/// <summary>Records keywords, newest last (a batch lets the app upload what it kept offline).</summary>
public record RecordSearchCommand(IReadOnlyList<string> Keywords) : IRequest<Unit>;

public sealed class RecordSearchValidator : AbstractValidator<RecordSearchCommand>
{
    public RecordSearchValidator()
    {
        RuleFor(x => x.Keywords).NotNull().Must(k => k.Count is > 0 and <= SearchHistoryRules.Keep).WithMessage("Gửi từ 1 đến 20 từ khoá.");
        RuleForEach(x => x.Keywords).NotEmpty().MaximumLength(SearchHistoryEntry.KeywordMax).WithMessage("Từ khoá tối đa 100 ký tự.");
    }
}

public sealed class RecordSearchHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock) : IRequestHandler<RecordSearchCommand, Unit>
{
    public async Task<Unit> Handle(RecordSearchCommand request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var now = clock.UtcNow;
        var items = request.Keywords.Select(SearchHistoryRules.Clean).Where(k => k.Length > 0)
            .Select((k, i) => (Keyword: k, Folded: Slug.Fold(k), At: now.AddMilliseconds(i)))
            .Where(x => x.Folded.Length > 0)
            .GroupBy(x => x.Folded).Select(g => g.Last()).ToList();
        var folded = items.Select(x => x.Folded).ToList();
        var existing = await db.SearchHistory.Where(h => h.UserId == userId && folded.Contains(h.Folded)).ToDictionaryAsync(h => h.Folded, ct);
        foreach (var (keyword, f, at) in items)
        {
            if (existing.TryGetValue(f, out var row)) row.Touch(keyword, at);
            else db.SearchHistory.Add(new SearchHistoryEntry(userId, keyword, f, at));
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (ConflictException)
        {
            // The same keyword from two tabs at once: one row wins, the history is the same
        }
        // Keep the newest few
        var stale = await db.SearchHistory.Where(h => h.UserId == userId).OrderByDescending(h => h.SearchedAt).ThenBy(h => h.Id)
            .Skip(SearchHistoryRules.Keep).Select(h => h.Id).ToListAsync(ct);
        if (stale.Count > 0) await db.SearchHistory.Where(h => stale.Contains(h.Id)).ExecuteDeleteAsync(ct);
        return Unit.Value;
    }
}

/// <summary>Clears the whole history, or one keyword.</summary>
public record ClearSearchHistoryCommand(string? Keyword) : IRequest<Unit>;

public sealed class ClearSearchHistoryHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<ClearSearchHistoryCommand, Unit>
{
    public async Task<Unit> Handle(ClearSearchHistoryCommand request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var q = db.SearchHistory.Where(h => h.UserId == userId);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var f = Slug.Fold(SearchHistoryRules.Clean(request.Keyword));
            q = q.Where(h => h.Folded == f);
        }
        await q.ExecuteDeleteAsync(ct);
        return Unit.Value;
    }
}
