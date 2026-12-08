using ShopHub.Domain.Common;

namespace ShopHub.Domain.Promo;

/// <summary>UC30 sản phẩm nổi bật: a product the platform (QTHT / CRM) puts on the home page, in order, optionally for a period.</summary>
public class FeaturedProduct : Entity
{
    private FeaturedProduct() { }

    public FeaturedProduct(Guid productId, int sortOrder, DateTimeOffset? startAt, DateTimeOffset? endAt, Guid? createdBy, DateTimeOffset now)
    {
        ProductId = productId;
        CreatedBy = createdBy;
        CreatedAt = now;
        Schedule(sortOrder, startAt, endAt);
    }

    public Guid ProductId { get; private set; }
    public int SortOrder { get; private set; }
    public DateTimeOffset? StartAt { get; private set; }
    public DateTimeOffset? EndAt { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public void Schedule(int sortOrder, DateTimeOffset? startAt, DateTimeOffset? endAt)
    {
        if (startAt is not null && endAt is not null && endAt <= startAt)
            throw new BusinessRuleException("Thời gian kết thúc phải sau thời gian bắt đầu.");
        SortOrder = sortOrder;
        StartAt = startAt;
        EndAt = endAt;
    }

    public bool IsShowing(DateTimeOffset now) => (StartAt is null || StartAt <= now) && (EndAt is null || EndAt > now);
}
