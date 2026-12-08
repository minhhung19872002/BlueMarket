using ShopHub.Domain.Common;

namespace ShopHub.Domain.Engage;

public enum SupportStatus
{
    Open,
    Closed,
}

/// <summary>
/// UC55 chat với CSKH: one conversation per buyer with the platform's support team (TLĐ operators), separate from the
/// buyer ↔ shop chat. A closed conversation reopens when the buyer writes again.
/// </summary>
public class SupportConversation : Entity
{
    public const int PreviewMax = 120;

    private SupportConversation() { }

    public SupportConversation(Guid userId, DateTimeOffset now)
    {
        UserId = userId;
        CreatedAt = now;
        LastMessageAt = now;
    }

    public Guid UserId { get; private set; }
    public SupportStatus Status { get; private set; }
    public Guid? AssignedTo { get; private set; }
    public string? LastMessagePreview { get; private set; }
    public DateTimeOffset LastMessageAt { get; private set; }
    public int UserUnread { get; private set; }
    public int StaffUnread { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }

    public void Record(bool fromStaff, string body, Guid? staffId, DateTimeOffset now)
    {
        LastMessagePreview = body.Length > PreviewMax ? body[..PreviewMax] : body;
        LastMessageAt = now;
        if (fromStaff)
        {
            UserUnread++;
            AssignedTo ??= staffId;
        }
        else
        {
            StaffUnread++;
            Status = SupportStatus.Open;
            ClosedAt = null;
        }
    }

    public void ReadByUser() => UserUnread = 0;
    public void ReadByStaff() => StaffUnread = 0;
    public void Assign(Guid? staffId) => AssignedTo = staffId;

    public void Close(DateTimeOffset now)
    {
        Status = SupportStatus.Closed;
        ClosedAt = now;
        StaffUnread = 0;
    }
}

public class SupportMessage : Entity
{
    public const int BodyMax = 2000;

    private SupportMessage() { }

    public SupportMessage(Guid conversationId, Guid senderId, bool fromStaff, string body, DateTimeOffset now)
    {
        ConversationId = conversationId;
        SenderId = senderId;
        FromStaff = fromStaff;
        Body = body;
        CreatedAt = now;
    }

    public Guid ConversationId { get; private set; }
    public Guid SenderId { get; private set; }
    public bool FromStaff { get; private set; }
    public string Body { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
}
