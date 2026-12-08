using ShopHub.Domain.Common;

namespace ShopHub.Domain.Crm;

/// <summary>Kênh gửi của chiến dịch (UC63).</summary>
[Flags]
public enum CampaignChannels
{
    None = 0,
    InApp = 1,  // thông báo in-app (chuông)
    Push = 2,   // push mobile
    Sms = 4,
    Email = 8,
}

public enum MarketingCampaignStatus { Draft, Scheduled, Sending, Sent, Cancelled }

/// <summary>
/// UC63 chiến dịch CRM: a message sent to a target set of customers (the CRM customer filters) on the chosen channels,
/// optionally carrying a voucher and a landing page. Tracks recipients, opens, clicks and the orders that follow.
/// </summary>
public class MarketingCampaign : AuditableEntity
{
    private MarketingCampaign() { }

    public MarketingCampaign(string name) => Name = name;

    public string Name { get; private set; } = string.Empty;
    public string? Goal { get; private set; }
    public DateTimeOffset StartAt { get; private set; }
    public DateTimeOffset EndAt { get; private set; }

    // Target set (null = any)
    public Guid? AudienceStatusId { get; private set; }
    public Guid? AudienceTierId { get; private set; }
    public Guid? AudienceUnionId { get; private set; }
    public string? AudienceProvinceCode { get; private set; }
    public long? AudienceMinSpend { get; private set; }
    public long? AudienceMaxSpend { get; private set; }

    public CampaignChannels Channels { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public Guid? VoucherId { get; private set; }
    public Guid? LandingPageId { get; private set; }
    // Where a click goes when there is no landing page (/... in the market or https://)
    public string? Link { get; private set; }

    public MarketingCampaignStatus Status { get; private set; }
    // Send time: null = send now
    public DateTimeOffset? ScheduledAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public int Recipients { get; private set; }
    public uint Version { get; private set; }

    public bool CanEdit => Status is MarketingCampaignStatus.Draft or MarketingCampaignStatus.Scheduled;

    public void Update(string name, string? goal, DateTimeOffset startAt, DateTimeOffset endAt, CampaignChannels channels, string title, string message,
        Guid? voucherId, Guid? landingPageId, string? link)
    {
        if (!CanEdit) throw new BusinessRuleException("Chiến dịch đã gửi, không sửa được.");
        if (string.IsNullOrWhiteSpace(name)) throw new BusinessRuleException("Vui lòng nhập tên chiến dịch.");
        if (endAt <= startAt) throw new BusinessRuleException("Thời gian kết thúc phải sau thời gian bắt đầu.");
        if (channels == CampaignChannels.None) throw new BusinessRuleException("Chọn ít nhất một kênh gửi.");
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(message)) throw new BusinessRuleException("Vui lòng nhập tiêu đề và nội dung.");
        if (link is not null && !(link.StartsWith('/') && !link.StartsWith("//")) && !link.StartsWith("https://", StringComparison.Ordinal))
            throw new BusinessRuleException("Liên kết phải là đường dẫn trong sàn (/...) hoặc https://.");
        Name = name.Trim();
        Goal = string.IsNullOrWhiteSpace(goal) ? null : goal.Trim();
        StartAt = startAt.ToUniversalTime();
        EndAt = endAt.ToUniversalTime();
        Channels = channels;
        Title = title.Trim();
        Message = message.Trim();
        VoucherId = voucherId;
        LandingPageId = landingPageId;
        Link = string.IsNullOrWhiteSpace(link) ? null : link.Trim();
    }

    public void Target(Guid? statusId, Guid? tierId, Guid? unionId, string? provinceCode, long? minSpend, long? maxSpend)
    {
        if (!CanEdit) throw new BusinessRuleException("Chiến dịch đã gửi, không sửa được.");
        if (minSpend is { } a && maxSpend is { } b && b < a) throw new BusinessRuleException("Chi tiêu tối đa phải từ chi tiêu tối thiểu trở lên.");
        AudienceStatusId = statusId;
        AudienceTierId = tierId;
        AudienceUnionId = unionId;
        AudienceProvinceCode = string.IsNullOrWhiteSpace(provinceCode) ? null : provinceCode.Trim();
        AudienceMinSpend = minSpend;
        AudienceMaxSpend = maxSpend;
    }

    /// <summary>Gửi ngay (at = null) or at a later time.</summary>
    public void Schedule(DateTimeOffset? at, DateTimeOffset now)
    {
        if (!CanEdit) throw new BusinessRuleException("Chiến dịch đã gửi hoặc đã huỷ.");
        if (now >= EndAt) throw new BusinessRuleException("Chiến dịch đã hết thời gian.");
        if (at is { } t && t <= now) at = null;
        ScheduledAt = at?.ToUniversalTime();
        Status = at is null ? MarketingCampaignStatus.Sending : MarketingCampaignStatus.Scheduled;
    }

    /// <summary>The dispatcher picks a due scheduled campaign up.</summary>
    public bool StartSending(DateTimeOffset now)
    {
        if (Status != MarketingCampaignStatus.Scheduled || ScheduledAt > now) return false;
        Status = MarketingCampaignStatus.Sending;
        return true;
    }

    public void Delivered(int recipients, DateTimeOffset now)
    {
        Recipients = recipients;
        SentAt = now;
        Status = MarketingCampaignStatus.Sent;
    }

    public void Cancel()
    {
        if (Status is MarketingCampaignStatus.Sent or MarketingCampaignStatus.Sending) throw new BusinessRuleException("Chiến dịch đã gửi, không huỷ được.");
        Status = MarketingCampaignStatus.Cancelled;
    }
}

/// <summary>One customer a campaign went to; the click is recorded when they follow its link.</summary>
public class CampaignRecipient : Entity
{
    private CampaignRecipient() { }

    public CampaignRecipient(Guid campaignId, Guid userId, DateTimeOffset now)
    {
        CampaignId = campaignId;
        UserId = userId;
        SentAt = now;
    }

    public Guid CampaignId { get; private set; }
    public Guid UserId { get; private set; }
    public DateTimeOffset SentAt { get; private set; }
    public DateTimeOffset? ClickedAt { get; private set; }

    public void Click(DateTimeOffset now) => ClickedAt ??= now;
}
