using ShopHub.Domain.Common;

namespace ShopHub.Domain.Engage;

/// <summary>UC29 lịch sử tìm kiếm: a signed-in buyer's recent keyword, kept on the server so web and app share it.</summary>
public class SearchHistoryEntry : Entity
{
    public const int KeywordMax = 100;

    private SearchHistoryEntry() { }

    public SearchHistoryEntry(Guid userId, string keyword, string folded, DateTimeOffset now)
    {
        UserId = userId;
        Folded = folded;
        Touch(keyword, now);
    }

    public Guid UserId { get; private set; }
    public string Keyword { get; private set; } = string.Empty;
    /// <summary>Lower-case, accent-free form: "Bánh chưng" and "banh chung" are the same entry.</summary>
    public string Folded { get; private set; } = string.Empty;
    public DateTimeOffset SearchedAt { get; private set; }

    public void Touch(string keyword, DateTimeOffset now)
    {
        Keyword = keyword;
        SearchedAt = now;
    }
}
