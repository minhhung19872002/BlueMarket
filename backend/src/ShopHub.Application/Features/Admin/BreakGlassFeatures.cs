using System.Net;
using System.Text.Json;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Engage;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Features.Admin;

// HSMT 3.1 — truy cập khẩn cấp (break-glass): TECH_OPS asks, TLĐ approves, the permissions end by themselves.

public static class BreakGlassCatalog
{
    /// <summary>
    /// What TECH_OPS may ask for while fixing an incident: reading the data the incident is about, and intervening on an
    /// order. Never role / permission / security management, the handover export or the log screens.
    /// TODO-CONFIRM: the exact list TLĐ is willing to lend during an incident.
    /// </summary>
    public static readonly IReadOnlyList<string> Grantable =
    [
        Permissions.UserView, Permissions.OrderView, Permissions.OrderIntervene, Permissions.ShopView, Permissions.GiftView,
        Permissions.CrmCustomerView, Permissions.ChatReview, Permissions.FinanceLedgerView, Permissions.ReportView, Permissions.SmsMonitor,
        Permissions.AuditLogView,
    ];

    // In-app + e-mail to TLĐ for requests made under a grant: on the first one, then at most this often
    public static readonly TimeSpan UseNoticeEvery = TimeSpan.FromMinutes(10);

    public const string AdminLink = "/truy-cap-khan-cap";
}

public record BreakGlassPermissionDto(string Code, string Name);

public record BreakGlassRowDto(
    Guid Id, Guid UserId, string? UserName, string Reason, IReadOnlyList<string> Permissions, int Minutes, BreakGlassStatus Status,
    DateTimeOffset RequestedAt, DateTimeOffset ExpiresAt, string? DecidedByName, DateTimeOffset? DecidedAt, string? DecisionNote, int UseCount);

/// <summary>Tells the approvers (holders of SYS.BREAKGLASS.APPROVE, i.e. TLĐ) — in-app and e-mail — and the requester when asked.</summary>
public sealed class BreakGlassNotifier(IApplicationDbContext db, IOutbox outbox, IClock clock)
{
    public async Task NotifyAsync(BreakGlassGrant grant, string title, string body, bool requesterToo, CancellationToken ct)
    {
        var approverIds = await (from ur in db.UserRoles
                                 join r in db.Roles on ur.RoleId equals r.Id
                                 where r.Permissions.Any(p => p.PermissionCode == Permissions.BreakGlassApprove)
                                 select ur.UserId)
            .Union(db.UserPermissions.Where(p => p.PermissionCode == Permissions.BreakGlassApprove && p.IsGranted).Select(p => p.UserId))
            .ToListAsync(ct);
        var ids = approverIds.ToHashSet();
        if (requesterToo) ids.Add(grant.UserId);
        var people = await db.Users.Where(u => ids.Contains(u.Id) && u.Status == UserStatus.Active)
            .Select(u => new { u.Id, u.Email, u.FullName }).ToListAsync(ct);
        var now = clock.UtcNow;
        foreach (var p in people)
        {
            db.Notifications.Add(new Notification(p.Id, NotificationCategory.Activity, title, body, BreakGlassCatalog.AdminLink, "break_glass", grant.Id, now));
            // Activity notices do not e-mail by default; this one always does (HSMT 3.1: TLĐ must know at once)
            if (p.Email is { } email)
                outbox.Enqueue(OutboxTypes.NotifyEmail, new EmailPayload(email, title,
                    $"<p>Xin chào {WebUtility.HtmlEncode(p.FullName)},</p><p>{WebUtility.HtmlEncode(body)}</p>"));
        }
    }
}

// ---------- requester (TECH_OPS) ----------

public record BreakGlassGrantableQuery : IRequest<IReadOnlyList<BreakGlassPermissionDto>>;

public sealed class BreakGlassGrantableHandler : IRequestHandler<BreakGlassGrantableQuery, IReadOnlyList<BreakGlassPermissionDto>>
{
    public Task<IReadOnlyList<BreakGlassPermissionDto>> Handle(BreakGlassGrantableQuery request, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<BreakGlassPermissionDto>>(PermissionCatalog.All.Where(p => BreakGlassCatalog.Grantable.Contains(p.Code))
            .Select(p => new BreakGlassPermissionDto(p.Code, p.Name)).ToList());
}

public record RequestBreakGlassCommand(string Reason, IReadOnlyList<string> Permissions, int Minutes) : IRequest<Guid>;

public sealed class RequestBreakGlassValidator : AbstractValidator<RequestBreakGlassCommand>
{
    public RequestBreakGlassValidator()
    {
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Vui lòng nhập lý do truy cập khẩn cấp.")
            .MinimumLength(10).WithMessage("Lý do cần ít nhất 10 ký tự (sự cố gì, dữ liệu nào cần xem).")
            .MaximumLength(1000);
        RuleFor(x => x.Permissions).NotEmpty().WithMessage("Vui lòng chọn ít nhất một quyền cần cấp tạm.");
        RuleForEach(x => x.Permissions).Must(p => BreakGlassCatalog.Grantable.Contains(p))
            .WithMessage("Quyền {PropertyValue} không được cấp qua truy cập khẩn cấp.");
        RuleFor(x => x.Minutes).InclusiveBetween(BreakGlassGrant.MinMinutes, BreakGlassGrant.MaxMinutes)
            .WithMessage($"Thời hạn từ {BreakGlassGrant.MinMinutes} phút đến {BreakGlassGrant.MaxMinutes / 60} giờ.");
    }
}

public sealed class RequestBreakGlassHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock, BreakGlassNotifier notifier)
    : IRequestHandler<RequestBreakGlassCommand, Guid>
{
    public async Task<Guid> Handle(RequestBreakGlassCommand request, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new ForbiddenException();
        var now = clock.UtcNow;
        if (await db.BreakGlassGrants.AnyAsync(g => g.UserId == userId && g.ExpiresAt > now
                && (g.Status == BreakGlassStatus.Pending || g.Status == BreakGlassStatus.Approved), ct))
            throw new ConflictException("Bạn đang có một yêu cầu truy cập khẩn cấp chờ duyệt hoặc còn hiệu lực.");

        var grant = new BreakGlassGrant(userId, request.Reason, request.Permissions, request.Minutes, now);
        db.BreakGlassGrants.Add(grant);
        var name = await db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);
        await notifier.NotifyAsync(grant, "Yêu cầu truy cập khẩn cấp chờ duyệt",
            $"{name} yêu cầu truy cập khẩn cấp {request.Minutes} phút ({string.Join(", ", grant.Permissions)}). Lý do: {grant.Reason}",
            requesterToo: false, ct);
        await db.SaveChangesAsync(ct);
        return grant.Id;
    }
}

public record MyBreakGlassQuery : IRequest<IReadOnlyList<BreakGlassRowDto>>;

public sealed class MyBreakGlassHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock)
    : IRequestHandler<MyBreakGlassQuery, IReadOnlyList<BreakGlassRowDto>>
{
    public async Task<IReadOnlyList<BreakGlassRowDto>> Handle(MyBreakGlassQuery request, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new ForbiddenException();
        var rows = await BreakGlassRows.Query(db, db.BreakGlassGrants.Where(g => g.UserId == userId)).Take(50).ToListAsync(ct);
        return rows.Select(r => BreakGlassRows.AsOf(r, clock.UtcNow)).ToList();
    }
}

// ---------- approver (TLĐ) ----------

public record ListBreakGlassQuery(int Page = 1, int PageSize = PagingLimits.DefaultPageSize, BreakGlassStatus? Status = null)
    : IRequest<PagedResult<BreakGlassRowDto>>, IPagedRequest;

public sealed class ListBreakGlassValidator : AbstractValidator<ListBreakGlassQuery>
{
    public ListBreakGlassValidator() => this.ApplyPagingRules();
}

public sealed class ListBreakGlassHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<ListBreakGlassQuery, PagedResult<BreakGlassRowDto>>
{
    public async Task<PagedResult<BreakGlassRowDto>> Handle(ListBreakGlassQuery request, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var query = db.BreakGlassGrants.AsQueryable();
        // The filter follows the status as of now (a lapsed "Approved" row is listed under Expired)
        query = request.Status switch
        {
            null => query,
            BreakGlassStatus.Expired => query.Where(g => g.Status == BreakGlassStatus.Expired
                || ((g.Status == BreakGlassStatus.Pending || g.Status == BreakGlassStatus.Approved) && g.ExpiresAt <= now)),
            BreakGlassStatus.Pending or BreakGlassStatus.Approved => query.Where(g => g.Status == request.Status && g.ExpiresAt > now),
            var s => query.Where(g => g.Status == s),
        };
        var total = await query.CountAsync(ct);
        var rows = await BreakGlassRows.Query(db, query).Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToListAsync(ct);
        return new PagedResult<BreakGlassRowDto>(rows.Select(r => BreakGlassRows.AsOf(r, now)).ToList(), total, request.Page, request.PageSize);
    }
}

public enum BreakGlassDecision
{
    Approve,
    Reject,
    Revoke,
}

public record DecideBreakGlassCommand(Guid Id, BreakGlassDecision Decision, string? Note) : IRequest<Unit>;

public sealed class DecideBreakGlassValidator : AbstractValidator<DecideBreakGlassCommand>
{
    public DecideBreakGlassValidator()
    {
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Note).NotEmpty().When(x => x.Decision != BreakGlassDecision.Approve)
            .WithMessage("Vui lòng ghi lý do từ chối / thu hồi.");
    }
}

public sealed class DecideBreakGlassHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock, BreakGlassNotifier notifier)
    : IRequestHandler<DecideBreakGlassCommand, Unit>
{
    public async Task<Unit> Handle(DecideBreakGlassCommand request, CancellationToken ct)
    {
        var by = currentUser.UserId ?? throw new ForbiddenException();
        var grant = await db.BreakGlassGrants.FirstOrDefaultAsync(g => g.Id == request.Id, ct)
                    ?? throw new NotFoundException("Không tìm thấy yêu cầu truy cập khẩn cấp.");
        var now = clock.UtcNow;
        var name = await db.Users.Where(u => u.Id == grant.UserId).Select(u => u.FullName).FirstAsync(ct);
        string title, body;
        switch (request.Decision)
        {
            case BreakGlassDecision.Approve:
                grant.Approve(by, request.Note, now);
                title = "Đã mở quyền truy cập khẩn cấp";
                body = $"{name} được cấp tạm {string.Join(", ", grant.Permissions)} đến {VietnamTime.Format(grant.ExpiresAt)}. Mọi thao tác trong thời gian này được ghi nhật ký.";
                break;
            case BreakGlassDecision.Reject:
                grant.Reject(by, request.Note, now);
                title = "Yêu cầu truy cập khẩn cấp bị từ chối";
                body = $"Yêu cầu của {name} đã bị từ chối. Lý do: {grant.DecisionNote}";
                break;
            default:
                grant.Revoke(by, request.Note, now);
                title = "Đã thu hồi quyền truy cập khẩn cấp";
                body = $"Quyền tạm của {name} đã bị thu hồi. Lý do: {grant.DecisionNote}";
                break;
        }
        await notifier.NotifyAsync(grant, title, body, requesterToo: true, ct);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

internal static class BreakGlassRows
{
    public sealed record Row(BreakGlassGrant Grant, string? UserName, string? DecidedByName);

    public static IQueryable<Row> Query(IApplicationDbContext db, IQueryable<BreakGlassGrant> grants) =>
        grants.OrderByDescending(g => g.RequestedAt).ThenByDescending(g => g.Id)
            .Select(g => new Row(g,
                db.Users.IgnoreQueryFilters().Where(u => u.Id == g.UserId).Select(u => u.FullName).FirstOrDefault(),
                db.Users.IgnoreQueryFilters().Where(u => u.Id == g.DecidedBy).Select(u => u.FullName).FirstOrDefault()));

    public static BreakGlassRowDto AsOf(Row r, DateTimeOffset now) =>
        new(r.Grant.Id, r.Grant.UserId, r.UserName, r.Grant.Reason, r.Grant.Permissions, r.Grant.Minutes, r.Grant.StatusAt(now), r.Grant.RequestedAt,
            r.Grant.ExpiresAt, r.DecidedByName, r.Grant.DecidedAt, r.Grant.DecisionNote, r.Grant.UseCount);
}

// ---------- runtime: the active grant of a request, every use logged, lapsed grants closed ----------

public record ActiveBreakGlass(Guid Id, IReadOnlyList<string> Permissions, DateTimeOffset ExpiresAt);

public sealed class BreakGlassRuntime(IApplicationDbContext db, ICurrentUser currentUser, IClock clock, BreakGlassNotifier notifier)
{
    /// <summary>The grant in force for the user right now (approved, not past its expiry), if any.</summary>
    public async Task<ActiveBreakGlass?> FindActiveAsync(Guid userId, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var grant = await db.BreakGlassGrants.AsNoTracking()
            .Where(g => g.UserId == userId && g.Status == BreakGlassStatus.Approved && g.ExpiresAt > now)
            .OrderByDescending(g => g.ExpiresAt).ThenBy(g => g.Id)
            .Select(g => new { g.Id, g.Permissions, g.ExpiresAt }).FirstOrDefaultAsync(ct);
        return grant is null ? null : new ActiveBreakGlass(grant.Id, grant.Permissions, grant.ExpiresAt);
    }

    /// <summary>One audit row per request made under the grant; TLĐ is told on the first one, then at most every 10 minutes.</summary>
    public async Task RecordUseAsync(Guid grantId, string method, string path, int status, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var grant = await db.BreakGlassGrants.FirstOrDefaultAsync(g => g.Id == grantId, ct);
        if (grant is null) return;
        db.AuditLogs.Add(new AuditLog(currentUser.UserId, Truncate(currentUser.IpAddress, 64), Truncate(currentUser.UserAgent, 500),
            AuditActions.BreakGlassAccess, "break_glass_grants", grant.Id.ToString(), null,
            JsonSerializer.Serialize(new { method, path = Truncate(path, 300), status }), now));
        if (grant.RecordUse(now, BreakGlassCatalog.UseNoticeEvery))
        {
            var name = await db.Users.Where(u => u.Id == grant.UserId).Select(u => u.FullName).FirstAsync(ct);
            await notifier.NotifyAsync(grant, "Đang dùng quyền truy cập khẩn cấp",
                $"{name} vừa thao tác bằng quyền truy cập khẩn cấp ({method} {Truncate(path, 120)}); tổng {grant.UseCount} thao tác. Xem chi tiết trong Nhật ký hệ thống.",
                requesterToo: false, ct);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Closes every pending / approved grant past its time (audit row + notice). Returns how many.</summary>
    public async Task<int> ExpireAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var lapsed = await db.BreakGlassGrants
            .Where(g => (g.Status == BreakGlassStatus.Pending || g.Status == BreakGlassStatus.Approved) && g.ExpiresAt <= now)
            .OrderBy(g => g.Id).Take(500).ToListAsync(ct);
        foreach (var grant in lapsed)
        {
            var wasActive = grant.Status == BreakGlassStatus.Approved;
            if (!grant.Expire(now)) continue;
            db.AuditLogs.Add(new AuditLog(null, null, null, AuditActions.BreakGlassExpired, "break_glass_grants", grant.Id.ToString(), null,
                JsonSerializer.Serialize(new { note = wasActive ? "Hết thời hạn cấp quyền tạm, tự thu hồi" : "Không được duyệt kịp thời hạn", grant.UseCount }),
                now));
            if (wasActive)
                await notifier.NotifyAsync(grant, "Quyền truy cập khẩn cấp đã hết hạn",
                    $"Quyền tạm đã tự thu hồi lúc {VietnamTime.Format(grant.ExpiresAt)} sau {grant.UseCount} thao tác.", requesterToo: true, ct);
        }
        await db.SaveChangesAsync(ct);
        return lapsed.Count;
    }

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];
}
