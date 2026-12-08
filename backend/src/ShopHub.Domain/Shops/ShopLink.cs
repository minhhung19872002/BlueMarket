using ShopHub.Domain.Common;

namespace ShopHub.Domain.Shops;

/// <summary>
/// UC05: shops linked together (e.g. of one group of companies). Each shop page shows the others as "Shop liên kết";
/// a shop belongs to at most one group.
/// </summary>
public class ShopLinkGroup : AuditableEntity
{
    public const int MaxMembers = 20;

    private ShopLinkGroup() { }

    public ShopLinkGroup(string name) => Update(name, true);

    public string Name { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    // TODO-CONFIRM(Q16): shared vouchers across linked shops are applied when Phase 5 builds the voucher scopes

    public void Update(string name, bool isActive)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Length > 100) throw new BusinessRuleException("Tên nhóm 1–100 ký tự.");
        Name = name;
        IsActive = isActive;
    }
}

public class ShopLinkMember
{
    private ShopLinkMember() { }

    public ShopLinkMember(Guid groupId, Guid shopId, int sortOrder)
    {
        GroupId = groupId;
        ShopId = shopId;
        SortOrder = sortOrder;
    }

    public Guid GroupId { get; private set; }
    public Guid ShopId { get; private set; }
    public int SortOrder { get; private set; }
}
