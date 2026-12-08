using ShopHub.Domain.Common;

namespace ShopHub.Domain.Crm;

/// <summary>Tag colours the CRM may pick (the admin's palette names, never a raw colour).</summary>
public static class CrmColors
{
    public static readonly IReadOnlyList<string> All = ["default", "blue", "green", "gold", "orange", "red", "purple", "cyan", "magenta", "lime", "geekblue", "volcano"];
}

/// <summary>UC61: a status the CRM gives a customer (Mới, Tiềm năng, Thân thiết, Ngừng hoạt động…) with a colour.</summary>
public class CustomerStatus : AuditableEntity
{
    private CustomerStatus() { }

    public CustomerStatus(string code, string name, string color, string? description, int sortOrder, bool isActive)
    {
        Code = code;
        Edit(name, color, description, sortOrder, isActive);
    }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Color { get; private set; } = "default";
    public string? Description { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Edit(string name, string color, string? description, int sortOrder, bool isActive)
    {
        Name = name.Trim();
        Color = CrmColors.All.Contains(color) ? color : "default";
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        SortOrder = sortOrder;
        IsActive = isActive;
    }
}

/// <summary>
/// UC62: a customer tier — reached by spending at least MinSpend and placing at least MinOrders completed orders over the
/// tier window (MEMBER.WINDOW_DAYS); the highest tier a customer meets wins. Ranked again every night.
/// </summary>
public class CustomerTier : AuditableEntity
{
    private CustomerTier() { }

    public CustomerTier(string code, string name, long minSpend, int minOrders, string? benefits, string? iconUrl, string color, int sortOrder, bool isActive)
    {
        Code = code;
        Edit(name, minSpend, minOrders, benefits, iconUrl, color, sortOrder, isActive);
    }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public long MinSpend { get; private set; }
    public int MinOrders { get; private set; }
    public string? Benefits { get; private set; }
    public string? IconUrl { get; private set; }
    public string Color { get; private set; } = "default";
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void Edit(string name, long minSpend, int minOrders, string? benefits, string? iconUrl, string color, int sortOrder, bool isActive)
    {
        Name = name.Trim();
        MinSpend = Math.Max(0, minSpend);
        MinOrders = Math.Max(0, minOrders);
        Benefits = string.IsNullOrWhiteSpace(benefits) ? null : benefits.Trim();
        IconUrl = string.IsNullOrWhiteSpace(iconUrl) ? null : iconUrl.Trim();
        Color = CrmColors.All.Contains(color) ? color : "default";
        SortOrder = sortOrder;
        IsActive = isActive;
    }

    public bool Reached(long spend, int orders) => IsActive && spend >= MinSpend && orders >= MinOrders;

    /// <summary>The tier a customer belongs to: the most demanding one they meet (by spend, then orders), or none.</summary>
    public static CustomerTier? For(IEnumerable<CustomerTier> tiers, long spend, int orders) =>
        tiers.Where(t => t.Reached(spend, orders)).OrderByDescending(t => t.MinSpend).ThenByDescending(t => t.MinOrders).ThenBy(t => t.Code).FirstOrDefault();
}

public enum CustomerSource
{
    Market = 0,    // bought / registered on the market
    Manual = 1,    // added by the CRM
    Imported = 2,  // Excel import
}

/// <summary>
/// UC60: the CRM side of a buyer — status, tier, notes and the figures the list filters on (spending, orders), kept up to date
/// by the nightly ranking. One row per user, created on first need.
/// </summary>
public class CustomerProfile : Entity
{
    public const int NoteMax = 2000;

    private CustomerProfile() { }

    public CustomerProfile(Guid userId, CustomerSource source, DateTimeOffset now)
    {
        UserId = userId;
        Source = source;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid UserId { get; private set; }
    public CustomerSource Source { get; private set; }
    public Guid? StatusId { get; private set; }
    public Guid? TierId { get; private set; }
    public DateTimeOffset? TierSince { get; private set; }
    public long TotalSpend { get; private set; }
    public int OrderCount { get; private set; }
    public DateTimeOffset? LastOrderAt { get; private set; }
    public string? Note { get; private set; }
    public List<string> Tags { get; private set; } = [];
    public DateTimeOffset? RankedAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public void SetStatus(Guid? statusId, DateTimeOffset now)
    {
        StatusId = statusId;
        UpdatedAt = now;
    }

    public void Annotate(string? note, IEnumerable<string> tags, DateTimeOffset now)
    {
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, NoteMax)];
        Tags = tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Take(20).ToList();
        UpdatedAt = now;
    }

    /// <summary>The nightly figures; returns true when the tier changed.</summary>
    public bool Rank(long spend, int orders, DateTimeOffset? lastOrderAt, Guid? tierId, DateTimeOffset now)
    {
        TotalSpend = spend;
        OrderCount = orders;
        LastOrderAt = lastOrderAt;
        RankedAt = now;
        if (TierId == tierId) return false;
        TierId = tierId;
        TierSince = tierId is null ? null : now;
        UpdatedAt = now;
        return true;
    }
}
