using ShopHub.Domain.Common;

namespace ShopHub.Domain.Shops;

public enum LegalDocumentType
{
    BusinessLicense,   // Giấy chứng nhận đăng ký kinh doanh
    FoodSafety,        // Giấy chứng nhận cơ sở đủ điều kiện ATTP
    Trademark,         // Giấy chứng nhận nhãn hiệu
    Distribution,      // Giấy uỷ quyền / hợp đồng phân phối
    ProductQuality,    // Công bố chất lượng sản phẩm
    Other,
}

public enum LegalDocumentStatus
{
    Pending,
    Approved,
    Rejected,
}

/// <summary>
/// UC07 / UC08: the shop's legal papers as a list (GPKD, ATTP…). A new or replaced paper waits for the operator again;
/// the file lives in the private KYC bucket and is only shown through short-lived signed URLs.
/// </summary>
public class ShopLegalDocument : AuditableEntity
{
    private ShopLegalDocument() { }

    public ShopLegalDocument(Guid shopId, LegalDocumentType type, string title, string objectKey, string? number, DateOnly? expiresOn)
    {
        ShopId = shopId;
        Type = type;
        Replace(title, objectKey, number, expiresOn);
    }

    public Guid ShopId { get; private set; }
    public LegalDocumentType Type { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string ObjectKey { get; private set; } = string.Empty;
    public string? Number { get; private set; }
    public DateOnly? ExpiresOn { get; private set; }
    public LegalDocumentStatus Status { get; private set; }
    public string? RejectReason { get; private set; }
    public Guid? ReviewedBy { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }

    /// <summary>Upload again: back to waiting for review.</summary>
    public void Replace(string title, string objectKey, string? number, DateOnly? expiresOn)
    {
        title = title.Trim();
        if (title.Length == 0 || title.Length > 200) throw new BusinessRuleException("Tên giấy tờ 1–200 ký tự.");
        Title = title;
        ObjectKey = objectKey;
        Number = string.IsNullOrWhiteSpace(number) ? null : number.Trim();
        ExpiresOn = expiresOn;
        Status = LegalDocumentStatus.Pending;
        RejectReason = null;
        ReviewedBy = null;
        ReviewedAt = null;
    }

    public void Review(bool approved, string? reason, Guid reviewerId, DateTimeOffset now)
    {
        if (!approved && string.IsNullOrWhiteSpace(reason)) throw new BusinessRuleException("Từ chối cần lý do.");
        Status = approved ? LegalDocumentStatus.Approved : LegalDocumentStatus.Rejected;
        RejectReason = approved ? null : reason!.Trim();
        ReviewedBy = reviewerId;
        ReviewedAt = now;
    }
}
