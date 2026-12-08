using System.Net;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Identity;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Common;
using ShopHub.Domain.Crm;
using ShopHub.Domain.Engage;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Sales;

namespace ShopHub.Application.Features.Crm;

// UC63 danh sách chiến dịch: tập khách hàng mục tiêu theo bộ lọc CRM, kênh gửi, voucher + landing page gắn kèm, thống kê

public record CampaignAudienceDto(Guid? StatusId, Guid? TierId, Guid? UnionOrganizationId, string? ProvinceCode, long? MinSpend, long? MaxSpend);

public record MarketingCampaignRowDto(Guid Id, string Name, DateTimeOffset StartAt, DateTimeOffset EndAt, CampaignChannels Channels,
    MarketingCampaignStatus Status, DateTimeOffset? ScheduledAt, DateTimeOffset? SentAt, int Recipients, DateTimeOffset CreatedAt);

public record CampaignStatsDto(int Recipients, int Opened, int Clicked, int Orders, long OrderValue, int VoucherUses);

public record MarketingCampaignDto(Guid Id, string Name, string? Goal, DateTimeOffset StartAt, DateTimeOffset EndAt, CampaignAudienceDto Audience,
    CampaignChannels Channels, string Title, string Message, Guid? VoucherId, string? VoucherCode, Guid? LandingPageId, string? LandingPageName,
    string? LandingPageSlug, string? Link, MarketingCampaignStatus Status, DateTimeOffset? ScheduledAt, DateTimeOffset? SentAt, CampaignStatsDto Stats);

internal static class CampaignAudience
{
    public static CustomersQuery Filter(MarketingCampaign c) =>
        new(null, c.AudienceStatusId, c.AudienceTierId, c.AudienceUnionId, c.AudienceProvinceCode, c.AudienceMinSpend, c.AudienceMaxSpend);

    public static CustomersQuery Filter(CampaignAudienceDto a) =>
        new(null, a.StatusId, a.TierId, a.UnionOrganizationId, a.ProvinceCode, a.MinSpend, a.MaxSpend);

    // Locked accounts receive nothing; imported members not yet activated still get SMS / email (TODO-CONFIRM Q31)
    public static IQueryable<CustomerQueries.Row> Reachable(IApplicationDbContext db, CustomersQuery filter) =>
        CustomerQueries.Filter(db, filter).Where(x => x.U.Status != UserStatus.Locked);
}

// ---------- list / detail ----------

public record MarketingCampaignsQuery(string? Q, MarketingCampaignStatus? Status, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<MarketingCampaignRowDto>>, IPagedRequest;

public sealed class MarketingCampaignsValidator : AbstractValidator<MarketingCampaignsQuery>
{
    public MarketingCampaignsValidator() => this.ApplyPagingRules();
}

public sealed class MarketingCampaignsHandler(IApplicationDbContext db) : IRequestHandler<MarketingCampaignsQuery, PagedResult<MarketingCampaignRowDto>>
{
    public Task<PagedResult<MarketingCampaignRowDto>> Handle(MarketingCampaignsQuery r, CancellationToken ct)
    {
        var q = db.MarketingCampaigns.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var k = r.Q.Trim().ToLower();
            q = q.Where(c => DbText.Unaccent(c.Name.ToLower()).Contains(DbText.Unaccent(k)));
        }
        if (r.Status is { } s) q = q.Where(c => c.Status == s);
        return q.OrderByDescending(c => c.CreatedAt).ThenBy(c => c.Id).ToPagedResultAsync(c => new MarketingCampaignRowDto(c.Id, c.Name, c.StartAt, c.EndAt,
            c.Channels, c.Status, c.ScheduledAt, c.SentAt, c.Recipients, c.CreatedAt), r, ct);
    }
}

public record MarketingCampaignQuery(Guid Id) : IRequest<MarketingCampaignDto>;

public sealed class MarketingCampaignHandler(IApplicationDbContext db) : IRequestHandler<MarketingCampaignQuery, MarketingCampaignDto>
{
    public async Task<MarketingCampaignDto> Handle(MarketingCampaignQuery r, CancellationToken ct)
    {
        var c = await db.MarketingCampaigns.AsNoTracking().FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException("Không tìm thấy chiến dịch.");
        var voucher = c.VoucherId is { } vid ? await db.Vouchers.AsNoTracking().IgnoreQueryFilters().Where(v => v.Id == vid).Select(v => v.Code).FirstOrDefaultAsync(ct) : null;
        var landing = c.LandingPageId is { } lid
            ? await db.Campaigns.AsNoTracking().Where(p => p.Id == lid).Select(p => new { p.Name, p.Slug }).FirstOrDefaultAsync(ct)
            : null;
        return new MarketingCampaignDto(c.Id, c.Name, c.Goal, c.StartAt, c.EndAt,
            new CampaignAudienceDto(c.AudienceStatusId, c.AudienceTierId, c.AudienceUnionId, c.AudienceProvinceCode, c.AudienceMinSpend, c.AudienceMaxSpend),
            c.Channels, c.Title, c.Message, c.VoucherId, voucher, c.LandingPageId, landing?.Name, landing?.Slug, c.Link, c.Status, c.ScheduledAt, c.SentAt,
            await StatsAsync(c, ct));
    }

    /// <summary>
    /// Số người nhận, mở (read the in-app notification), click (followed the link), đơn phát sinh (orders the recipients
    /// placed from the send until the campaign ends, cancelled ones left out) and uses of the attached voucher.
    /// </summary>
    private async Task<CampaignStatsDto> StatsAsync(MarketingCampaign c, CancellationToken ct)
    {
        if (c.SentAt is not { } sent) return new CampaignStatsDto(0, 0, 0, 0, 0, 0);
        var recipients = db.CampaignRecipients.AsNoTracking().Where(x => x.CampaignId == c.Id);
        var count = await recipients.CountAsync(ct);
        var clicked = await recipients.CountAsync(x => x.ClickedAt != null, ct);
        var opened = await db.Notifications.AsNoTracking().CountAsync(n => n.RefType == CampaignDelivery.RefType && n.RefId == c.Id && n.IsRead, ct);
        var orders = await db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= sent && o.CreatedAt < c.EndAt && o.Status != OrderStatus.Cancelled && recipients.Any(x => x.UserId == o.BuyerId))
            .GroupBy(_ => 1).Select(g => new { Count = g.Count(), Value = g.Sum(o => o.GrandTotal) }).FirstOrDefaultAsync(ct);
        var voucherUses = c.VoucherId is { } vid
            ? await db.VoucherUsages.AsNoTracking().CountAsync(u => u.VoucherId == vid && recipients.Any(x => x.UserId == u.UserId), ct)
            : 0;
        return new CampaignStatsDto(count, opened, clicked, orders?.Count ?? 0, orders?.Value ?? 0, voucherUses);
    }
}

public record CampaignAudienceCountQuery(CampaignAudienceDto Audience) : IRequest<int>;

/// <summary>How many customers the target set reaches right now (shown while the CRM builds the campaign).</summary>
public sealed class CampaignAudienceCountHandler(IApplicationDbContext db) : IRequestHandler<CampaignAudienceCountQuery, int>
{
    public Task<int> Handle(CampaignAudienceCountQuery r, CancellationToken ct) => CampaignAudience.Reachable(db, CampaignAudience.Filter(r.Audience)).CountAsync(ct);
}

// ---------- save / delete ----------

public record SaveMarketingCampaignCommand(Guid? Id, string Name, string? Goal, DateTimeOffset StartAt, DateTimeOffset EndAt, CampaignAudienceDto Audience,
    CampaignChannels Channels, string Title, string Message, Guid? VoucherId, Guid? LandingPageId, string? Link) : IRequest<Guid>;

public sealed class SaveMarketingCampaignValidator : AbstractValidator<SaveMarketingCampaignCommand>
{
    public SaveMarketingCampaignValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Vui lòng nhập tên chiến dịch.").MaximumLength(200);
        RuleFor(x => x.Goal).MaximumLength(1000);
        RuleFor(x => x.Title).NotEmpty().WithMessage("Vui lòng nhập tiêu đề.").MaximumLength(200);
        RuleFor(x => x.Message).NotEmpty().WithMessage("Vui lòng nhập nội dung.").MaximumLength(1000);
        RuleFor(x => x.Link).MaximumLength(500);
        RuleFor(x => x.Audience).NotNull();
        RuleFor(x => x.Channels).Must(c => c != CampaignChannels.None && (c & ~(CampaignChannels.InApp | CampaignChannels.Push | CampaignChannels.Sms | CampaignChannels.Email)) == 0)
            .WithMessage("Chọn ít nhất một kênh gửi.");
    }
}

public sealed class SaveMarketingCampaignHandler(IApplicationDbContext db) : IRequestHandler<SaveMarketingCampaignCommand, Guid>
{
    public async Task<Guid> Handle(SaveMarketingCampaignCommand r, CancellationToken ct)
    {
        if (r.VoucherId is { } vid && !await db.Vouchers.AnyAsync(v => v.Id == vid, ct)) throw new NotFoundException("Không tìm thấy voucher.");
        if (r.LandingPageId is { } lid && !await db.Campaigns.AnyAsync(p => p.Id == lid, ct)) throw new NotFoundException("Không tìm thấy landing page.");
        MarketingCampaign c;
        if (r.Id is { } id)
            c = await db.MarketingCampaigns.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new NotFoundException("Không tìm thấy chiến dịch.");
        else
        {
            c = new MarketingCampaign(r.Name);
            db.MarketingCampaigns.Add(c);
        }
        c.Update(r.Name, r.Goal, r.StartAt, r.EndAt, r.Channels, r.Title, r.Message, r.VoucherId, r.LandingPageId, r.Link);
        var a = r.Audience;
        c.Target(a.StatusId, a.TierId, a.UnionOrganizationId, a.ProvinceCode, a.MinSpend, a.MaxSpend);
        await db.SaveChangesAsync(ct);
        return c.Id;
    }
}

public record DeleteMarketingCampaignCommand(Guid Id) : IRequest<Unit>;

/// <summary>Soft delete; a campaign being sent has to finish first.</summary>
public sealed class DeleteMarketingCampaignHandler(IApplicationDbContext db) : IRequestHandler<DeleteMarketingCampaignCommand, Unit>
{
    public async Task<Unit> Handle(DeleteMarketingCampaignCommand r, CancellationToken ct)
    {
        var c = await db.MarketingCampaigns.FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException("Không tìm thấy chiến dịch.");
        if (c.Status == MarketingCampaignStatus.Sending) throw new BusinessRuleException("Chiến dịch đang được gửi, vui lòng chờ gửi xong.");
        db.MarketingCampaigns.Remove(c);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ---------- send / cancel ----------

public record SendMarketingCampaignCommand(Guid Id, DateTimeOffset? At) : IRequest<Unit>;

/// <summary>Gửi ngay (in the background, through the outbox) or schedule it for the dispatcher.</summary>
public sealed class SendMarketingCampaignHandler(IApplicationDbContext db, IOutbox outbox, IClock clock) : IRequestHandler<SendMarketingCampaignCommand, Unit>
{
    public async Task<Unit> Handle(SendMarketingCampaignCommand r, CancellationToken ct)
    {
        var c = await db.MarketingCampaigns.FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException("Không tìm thấy chiến dịch.");
        c.Schedule(r.At, clock.UtcNow);
        if (c.Status == MarketingCampaignStatus.Sending) outbox.Enqueue(OutboxTypes.CrmCampaignDeliver, new CampaignDeliverPayload(c.Id));
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record CancelMarketingCampaignCommand(Guid Id) : IRequest<Unit>;

public sealed class CancelMarketingCampaignHandler(IApplicationDbContext db) : IRequestHandler<CancelMarketingCampaignCommand, Unit>
{
    public async Task<Unit> Handle(CancelMarketingCampaignCommand r, CancellationToken ct)
    {
        var c = await db.MarketingCampaigns.FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException("Không tìm thấy chiến dịch.");
        c.Cancel();
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record CampaignDeliverPayload(Guid CampaignId);

/// <summary>
/// Sends a campaign to its target set in batches: a recipient row each (restart-safe — a customer already recorded is
/// skipped), the in-app notification (which the notification pipeline also pushes to the mobile app), SMS and email
/// through the outbox. The link carries <c>cmp</c> so the market can record the click.
/// </summary>
public sealed class CampaignDelivery(IApplicationDbContext db, IOutbox outbox, IClock clock)
{
    public const string RefType = "CrmCampaign";
    private const int Batch = 1000;

    public static string? LinkOf(MarketingCampaign c, string? landingSlug)
    {
        var link = landingSlug is not null ? $"/lp/{landingSlug}" : c.Link ?? (c.VoucherId is not null ? "/voucher" : null);
        return link is null ? null : $"{link}{(link.Contains('?') ? '&' : '?')}cmp={c.Id}";
    }

    public async Task DeliverAsync(Guid campaignId, CancellationToken ct)
    {
        var c = await db.MarketingCampaigns.FirstOrDefaultAsync(x => x.Id == campaignId, ct);
        if (c is null || c.Status != MarketingCampaignStatus.Sending) return;
        var slug = c.LandingPageId is { } lid ? await db.Campaigns.AsNoTracking().Where(p => p.Id == lid).Select(p => p.Slug).FirstOrDefaultAsync(ct) : null;
        var link = LinkOf(c, slug);
        var notify = (c.Channels & (CampaignChannels.InApp | CampaignChannels.Push)) != 0;
        var html = $"<p>{WebUtility.HtmlEncode(c.Message)}</p>";
        var filter = CampaignAudience.Filter(c);
        while (true)
        {
            var now = clock.UtcNow;
            var batch = await CampaignAudience.Reachable(db, filter)
                .Where(x => !db.CampaignRecipients.Any(r => r.CampaignId == c.Id && r.UserId == x.Id))
                .OrderBy(x => x.Id).Select(x => new { x.Id, x.U.Phone, x.U.Email }).Take(Batch).ToListAsync(ct);
            if (batch.Count == 0) break;
            foreach (var u in batch)
            {
                db.CampaignRecipients.Add(new CampaignRecipient(c.Id, u.Id, now));
                if (notify)
                    db.Notifications.Add(new Notification(u.Id, NotificationCategory.Promotion, c.Title, c.Message, link, RefType, c.Id, now, $"crm:{c.Id}"));
                if (c.Channels.HasFlag(CampaignChannels.Sms) && u.Phone is { } phone)
                    outbox.Enqueue(OutboxTypes.NotifySms, new SmsPayload(phone, $"{c.Title}: {c.Message}", Domain.SystemConfig.SmsPurposes.Campaign));
                if (c.Channels.HasFlag(CampaignChannels.Email) && u.Email is { } email)
                    outbox.Enqueue(OutboxTypes.NotifyEmail, new EmailPayload(email, c.Title, html));
            }
            await db.SaveChangesAsync(ct);
            db.ClearTracking();
        }
        c = await db.MarketingCampaigns.FirstAsync(x => x.Id == campaignId, ct);
        c.Delivered(await db.CampaignRecipients.CountAsync(x => x.CampaignId == c.Id, ct), clock.UtcNow);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>The dispatcher (every minute): scheduled campaigns that are due start sending.</summary>
    public async Task DispatchDueAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var due = await db.MarketingCampaigns.Where(c => c.Status == MarketingCampaignStatus.Scheduled && c.ScheduledAt <= now).ToListAsync(ct);
        foreach (var c in due)
            if (c.StartSending(now)) outbox.Enqueue(OutboxTypes.CrmCampaignDeliver, new CampaignDeliverPayload(c.Id));
        if (due.Count > 0) await db.SaveChangesAsync(ct);
    }
}

// ---------- click tracking (market) ----------

public record TrackCampaignClickCommand(Guid CampaignId) : IRequest<Unit>;

/// <summary>The signed-in customer opened a link of a campaign they received (?cmp=…): counted once.</summary>
public sealed class TrackCampaignClickHandler(IApplicationDbContext db, ICurrentUser user, IClock clock) : IRequestHandler<TrackCampaignClickCommand, Unit>
{
    public async Task<Unit> Handle(TrackCampaignClickCommand r, CancellationToken ct)
    {
        var userId = user.UserId ?? throw new ForbiddenException("Vui lòng đăng nhập.");
        var recipient = await db.CampaignRecipients.FirstOrDefaultAsync(x => x.CampaignId == r.CampaignId && x.UserId == userId, ct);
        // Not one of the recipients: as if the campaign did not exist (cross-access → 404)
        if (recipient is null) throw new NotFoundException("Không tìm thấy chiến dịch.");
        if (recipient.ClickedAt is not null) return Unit.Value;
        recipient.Click(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
