using ShopHub.Domain.Common;

namespace ShopHub.Domain.Iam;

public enum BreakGlassStatus
{
    Pending,    // Chờ TLĐ duyệt
    Approved,   // Đang được cấp quyền tạm (until ExpiresAt)
    Rejected,   // TLĐ từ chối
    Revoked,    // TLĐ thu hồi trước hạn
    Expired,    // Hết hạn (chưa được duyệt kịp, hoặc hết thời gian được cấp)
}

/// <summary>
/// Break-glass access (HSMT 3.1): someone of the operator's technical staff (TECH_OPS) who must look at TLĐ's data to fix an
/// incident asks for a set of permissions with a reason and a duration (at most 4 hours); a TLĐ admin approves or rejects.
/// The permissions apply only while <see cref="IsActive"/> — the expiry is checked on every request, so the grant ends on
/// time even before the sweep job marks it <see cref="BreakGlassStatus.Expired"/>. A request nobody decides on lapses
/// after the same span.
/// </summary>
public class BreakGlassGrant : AuditableEntity
{
    public const int MinMinutes = 15;
    public const int MaxMinutes = 240;

    private BreakGlassGrant() { }

    public BreakGlassGrant(Guid userId, string reason, IEnumerable<string> permissions, int minutes, DateTimeOffset now)
    {
        if (minutes is < MinMinutes or > MaxMinutes)
            throw new BusinessRuleException($"Thời hạn truy cập khẩn cấp từ {MinMinutes} phút đến {MaxMinutes / 60} giờ.");
        var codes = permissions.Select(p => p.Trim()).Where(p => p.Length > 0).Distinct().Order(StringComparer.Ordinal).ToList();
        if (codes.Count == 0) throw new BusinessRuleException("Vui lòng chọn ít nhất một quyền cần cấp tạm.");
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessRuleException("Vui lòng nhập lý do truy cập khẩn cấp.");

        UserId = userId;
        Reason = reason.Trim();
        Permissions = codes;
        Minutes = minutes;
        Status = BreakGlassStatus.Pending;
        RequestedAt = now;
        ExpiresAt = now.AddMinutes(minutes);
    }

    public Guid UserId { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public List<string> Permissions { get; private set; } = [];
    public int Minutes { get; private set; }
    public BreakGlassStatus Status { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }
    // Pending: when the request lapses; Approved: when the temporary permissions end
    public DateTimeOffset ExpiresAt { get; private set; }
    public Guid? DecidedBy { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public string? DecisionNote { get; private set; }
    // Requests made under the grant, and the last time TLĐ was told about them (notifications are throttled)
    public int UseCount { get; private set; }
    public DateTimeOffset? LastNotifiedAt { get; private set; }

    public bool IsActive(DateTimeOffset now) => Status == BreakGlassStatus.Approved && ExpiresAt > now;

    /// <summary>The status as of <paramref name="now"/>: a pending or approved grant past its time reads as expired.</summary>
    public BreakGlassStatus StatusAt(DateTimeOffset now) =>
        Status is BreakGlassStatus.Pending or BreakGlassStatus.Approved && ExpiresAt <= now ? BreakGlassStatus.Expired : Status;

    public void Approve(Guid by, string? note, DateTimeOffset now)
    {
        if (StatusAt(now) != BreakGlassStatus.Pending) throw new BusinessRuleException("Yêu cầu không còn ở trạng thái chờ duyệt.");
        if (by == UserId) throw new BusinessRuleException("Không được tự duyệt yêu cầu truy cập khẩn cấp của chính mình.");
        Decide(BreakGlassStatus.Approved, by, note, now);
        ExpiresAt = now.AddMinutes(Minutes);
    }

    public void Reject(Guid by, string? note, DateTimeOffset now)
    {
        if (StatusAt(now) != BreakGlassStatus.Pending) throw new BusinessRuleException("Yêu cầu không còn ở trạng thái chờ duyệt.");
        Decide(BreakGlassStatus.Rejected, by, note, now);
    }

    public void Revoke(Guid by, string? note, DateTimeOffset now)
    {
        if (StatusAt(now) != BreakGlassStatus.Approved) throw new BusinessRuleException("Quyền tạm không còn hiệu lực để thu hồi.");
        Decide(BreakGlassStatus.Revoked, by, note, now);
        ExpiresAt = now;
    }

    /// <summary>Marks a lapsed grant expired; false when it is still pending / active or already closed.</summary>
    public bool Expire(DateTimeOffset now)
    {
        if (StatusAt(now) != BreakGlassStatus.Expired || Status == BreakGlassStatus.Expired) return false;
        Status = BreakGlassStatus.Expired;
        return true;
    }

    /// <summary>Counts one request made under the grant; true when TLĐ should be told now (first use, then every <paramref name="every"/>).</summary>
    public bool RecordUse(DateTimeOffset now, TimeSpan every)
    {
        UseCount++;
        if (LastNotifiedAt is { } last && now - last < every) return false;
        LastNotifiedAt = now;
        return true;
    }

    private void Decide(BreakGlassStatus status, Guid by, string? note, DateTimeOffset now)
    {
        Status = status;
        DecidedBy = by;
        DecidedAt = now;
        DecisionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }
}
