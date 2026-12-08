using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Account;
using ShopHub.Application.Features.Content;
using ShopHub.Domain.Engage;

namespace ShopHub.Application.Features.Engage;

// UC55 chat với CSKH: buyer ↔ platform support (operators with ENGAGE.SUPPORT.CHAT)

public record SupportMessageDto(Guid Id, bool FromStaff, string? SenderName, string Body, DateTimeOffset CreatedAt);

public record MySupportChatDto(Guid? ConversationId, SupportStatus Status, int Unread, IReadOnlyList<SupportMessageDto> Messages);

public record SupportConversationRowDto(Guid Id, Guid UserId, string UserName, string? UserPhoneMasked, SupportStatus Status, Guid? AssignedTo,
    string? AssignedName, string? LastMessagePreview, DateTimeOffset LastMessageAt, int Unread);

internal static class SupportChat
{
    public const string MessageEvent = "support.message";
    public const int RecentMessages = 100;

    public static async Task<IReadOnlyList<SupportMessageDto>> MessagesAsync(IApplicationDbContext db, Guid conversationId, CancellationToken ct)
    {
        var rows = await (from m in db.SupportMessages.AsNoTracking()
                          where m.ConversationId == conversationId
                          orderby m.CreatedAt descending, m.Id
                          select new { m, Name = m.FromStaff ? db.Users.Where(u => u.Id == m.SenderId).Select(u => u.FullName).FirstOrDefault() : null })
            .Take(RecentMessages).ToListAsync(ct);
        return rows.AsEnumerable().Reverse().Select(r => new SupportMessageDto(r.m.Id, r.m.FromStaff, r.Name, r.m.Body, r.m.CreatedAt)).ToList();
    }

    public static string Mask(string phone) => phone.Length < 7 ? phone : $"{phone[..3]}****{phone[^3..]}";
}

public record MySupportChatQuery : IRequest<MySupportChatDto>;

public sealed class MySupportChatHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<MySupportChatQuery, MySupportChatDto>
{
    public async Task<MySupportChatDto> Handle(MySupportChatQuery request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var c = await db.SupportConversations.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (c is null) return new MySupportChatDto(null, SupportStatus.Open, 0, []);
        return new MySupportChatDto(c.Id, c.Status, c.UserUnread, await SupportChat.MessagesAsync(db, c.Id, ct));
    }
}

public record SendSupportMessageCommand(string Body) : IRequest<SupportMessageDto>;

public sealed class SendSupportMessageValidator : AbstractValidator<SendSupportMessageCommand>
{
    public SendSupportMessageValidator() =>
        RuleFor(x => x.Body).NotEmpty().WithMessage("Vui lòng nhập tin nhắn.").MaximumLength(SupportMessage.BodyMax).WithMessage("Tin nhắn tối đa 2.000 ký tự.");
}

public sealed class SendSupportMessageHandler(IApplicationDbContext db, ICurrentUser currentUser, BannedWordFilter filter, IRealtime realtime, IClock clock)
    : IRequestHandler<SendSupportMessageCommand, SupportMessageDto>
{
    public async Task<SupportMessageDto> Handle(SendSupportMessageCommand request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var now = clock.UtcNow;
        var c = await db.SupportConversations.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (c is null)
        {
            c = new SupportConversation(userId, now);
            db.SupportConversations.Add(c);
        }
        var (body, _) = await filter.MaskAsync(request.Body.Trim(), ct);
        var m = new SupportMessage(c.Id, userId, false, body, now);
        db.SupportMessages.Add(m);
        c.Record(false, body, null, now);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (ConflictException ce) when (ce.Constraint == "ux_support_conversations_user")
        {
            throw new ConflictException("Tin nhắn vừa được gửi từ một thiết bị khác, vui lòng thử lại.");
        }
        var dto = new SupportMessageDto(m.Id, false, null, m.Body, m.CreatedAt);
        if (c.AssignedTo is { } staff) await realtime.ToUsersAsync([staff], SupportChat.MessageEvent, new { conversationId = c.Id, message = dto }, ct);
        return dto;
    }
}

public record MarkSupportReadCommand : IRequest<Unit>;

public sealed class MarkSupportReadHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<MarkSupportReadCommand, Unit>
{
    public async Task<Unit> Handle(MarkSupportReadCommand request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        await db.SupportConversations.Where(x => x.UserId == userId).ExecuteUpdateAsync(u => u.SetProperty(x => x.UserUnread, 0), ct);
        return Unit.Value;
    }
}

// ---------- operators (admin) ----------

public enum SupportInboxFilter
{
    Open,
    Unread,
    Mine,
    Closed,
    All,
}

public record SupportInboxQuery(SupportInboxFilter Filter = SupportInboxFilter.Open, string? Q = null, int Page = 1, int PageSize = 20)
    : IRequest<PagedResult<SupportConversationRowDto>>, IPagedRequest;

public sealed class SupportInboxValidator : AbstractValidator<SupportInboxQuery>
{
    public SupportInboxValidator() => this.ApplyPagingRules();
}

public sealed class SupportInboxHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<SupportInboxQuery, PagedResult<SupportConversationRowDto>>
{
    public async Task<PagedResult<SupportConversationRowDto>> Handle(SupportInboxQuery request, CancellationToken ct)
    {
        var me = currentUser.RequireUserId();
        var q = from c in db.SupportConversations.AsNoTracking()
                join u in db.Users.AsNoTracking() on c.UserId equals u.Id
                select new { c, u.FullName, u.Phone };
        q = request.Filter switch
        {
            SupportInboxFilter.Open => q.Where(x => x.c.Status == SupportStatus.Open),
            SupportInboxFilter.Unread => q.Where(x => x.c.StaffUnread > 0),
            SupportInboxFilter.Mine => q.Where(x => x.c.AssignedTo == me && x.c.Status == SupportStatus.Open),
            SupportInboxFilter.Closed => q.Where(x => x.c.Status == SupportStatus.Closed),
            _ => q,
        };
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var k = request.Q.Trim().ToLower();
            q = q.Where(x => DbText.Unaccent(x.FullName.ToLower()).Contains(DbText.Unaccent(k)) || (x.Phone != null && x.Phone.Contains(k)));
        }
        var page = await q.Select(x => new { x.c.Id, x.c.LastMessageAt, x.c, x.FullName, x.Phone })
            .OrderByDescending(x => x.LastMessageAt).ThenBy(x => x.Id)
            .ToPagedResultAsync(request, ct);
        var staffIds = page.Items.Where(x => x.c.AssignedTo != null).Select(x => x.c.AssignedTo!.Value).Distinct().ToList();
        var staff = await db.Users.AsNoTracking().Where(u => staffIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
        return new PagedResult<SupportConversationRowDto>(page.Items.Select(x => new SupportConversationRowDto(x.c.Id, x.c.UserId, x.FullName,
            x.Phone is null ? null : SupportChat.Mask(x.Phone), x.c.Status, x.c.AssignedTo,
            x.c.AssignedTo is { } a ? staff.GetValueOrDefault(a) : null, x.c.LastMessagePreview, x.c.LastMessageAt, x.c.StaffUnread)).ToList(),
            page.TotalCount, page.Page, page.PageSize);
    }
}

public record SupportConversationMessagesQuery(Guid ConversationId) : IRequest<IReadOnlyList<SupportMessageDto>>;

public sealed class SupportConversationMessagesHandler(IApplicationDbContext db) : IRequestHandler<SupportConversationMessagesQuery, IReadOnlyList<SupportMessageDto>>
{
    public async Task<IReadOnlyList<SupportMessageDto>> Handle(SupportConversationMessagesQuery request, CancellationToken ct)
    {
        var c = await db.SupportConversations.FirstOrDefaultAsync(x => x.Id == request.ConversationId, ct) ?? throw new NotFoundException("Không tìm thấy hội thoại.");
        c.ReadByStaff();
        await db.SaveChangesAsync(ct);
        return await SupportChat.MessagesAsync(db, c.Id, ct);
    }
}

public record ReplySupportCommand(Guid ConversationId, string Body) : IRequest<SupportMessageDto>;

public sealed class ReplySupportValidator : AbstractValidator<ReplySupportCommand>
{
    public ReplySupportValidator() =>
        RuleFor(x => x.Body).NotEmpty().WithMessage("Vui lòng nhập tin nhắn.").MaximumLength(SupportMessage.BodyMax).WithMessage("Tin nhắn tối đa 2.000 ký tự.");
}

public sealed class ReplySupportHandler(IApplicationDbContext db, ICurrentUser currentUser, IRealtime realtime, IClock clock)
    : IRequestHandler<ReplySupportCommand, SupportMessageDto>
{
    public async Task<SupportMessageDto> Handle(ReplySupportCommand request, CancellationToken ct)
    {
        var staffId = currentUser.RequireUserId();
        var now = clock.UtcNow;
        var c = await db.SupportConversations.FirstOrDefaultAsync(x => x.Id == request.ConversationId, ct) ?? throw new NotFoundException("Không tìm thấy hội thoại.");
        var m = new SupportMessage(c.Id, staffId, true, request.Body.Trim(), now);
        db.SupportMessages.Add(m);
        c.Record(true, m.Body, staffId, now);
        c.ReadByStaff();
        await db.SaveChangesAsync(ct);
        var name = await db.Users.AsNoTracking().Where(u => u.Id == staffId).Select(u => u.FullName).FirstOrDefaultAsync(ct);
        var dto = new SupportMessageDto(m.Id, true, name, m.Body, m.CreatedAt);
        await realtime.ToUsersAsync([c.UserId], SupportChat.MessageEvent, new { conversationId = c.Id, message = dto }, ct);
        return dto;
    }
}

public record UpdateSupportConversationCommand(Guid ConversationId, bool? Close, bool? AssignToMe) : IRequest<Unit>;

public sealed class UpdateSupportConversationHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock)
    : IRequestHandler<UpdateSupportConversationCommand, Unit>
{
    public async Task<Unit> Handle(UpdateSupportConversationCommand request, CancellationToken ct)
    {
        var c = await db.SupportConversations.FirstOrDefaultAsync(x => x.Id == request.ConversationId, ct) ?? throw new NotFoundException("Không tìm thấy hội thoại.");
        if (request.AssignToMe == true) c.Assign(currentUser.RequireUserId());
        if (request.AssignToMe == false) c.Assign(null);
        if (request.Close == true) c.Close(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
