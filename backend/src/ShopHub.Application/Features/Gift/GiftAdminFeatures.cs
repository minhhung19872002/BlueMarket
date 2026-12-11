using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Reports;
using ShopHub.Application.Identity;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Common;
using ShopHub.Domain.Engage;
using ShopHub.Domain.Gift;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Features.Gift;

// ---------- Đợt phát hành ----------

public record GiftBatchRowDto(Guid Id, string Code, string Name, long FaceValue, DateTimeOffset ValidFrom, DateTimeOffset ValidTo, bool MultiUse,
    int ShopCount, GiftBatchStatus Status, int IssuedCount, long IssuedValue, DateTimeOffset CreatedAt, int? MaxVouchers = null);

public record GiftBatchListQuery(string? Keyword, GiftBatchStatus? Status, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<GiftBatchRowDto>>, IPagedRequest;

public sealed class GiftBatchListValidator : AbstractValidator<GiftBatchListQuery>
{
    public GiftBatchListValidator() => this.ApplyPagingRules();
}

public sealed class GiftBatchListHandler(IApplicationDbContext db) : IRequestHandler<GiftBatchListQuery, PagedResult<GiftBatchRowDto>>
{
    public Task<PagedResult<GiftBatchRowDto>> Handle(GiftBatchListQuery r, CancellationToken ct)
    {
        var q = db.GiftVoucherBatches.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(r.Keyword))
        {
            var k = r.Keyword.Trim().ToLower();
            q = q.Where(b => b.Code.ToLower().Contains(k) || DbText.Unaccent(b.Name.ToLower()).Contains(DbText.Unaccent(k)));
        }
        if (r.Status is { } s) q = q.Where(b => b.Status == s);
        return q.OrderByDescending(b => b.CreatedAt).ThenBy(b => b.Id)
            .ToPagedResultAsync(b => new GiftBatchRowDto(b.Id, b.Code, b.Name, b.FaceValue, b.ValidFrom, b.ValidTo, b.MultiUse, b.ShopIds.Count, b.Status,
                b.IssuedCount, b.IssuedValue, b.CreatedAt, b.MaxVouchers), r, ct);
    }
}

public record GiftShopRefDto(Guid Id, string Name);

public record GiftBatchDto(Guid Id, string Code, string Name, string? Description, long FaceValue, DateTimeOffset ValidFrom, DateTimeOffset ValidTo,
    bool MultiUse, bool NotifySms, IReadOnlyList<GiftShopRefDto> Shops, GiftBatchStatus Status, int IssuedCount, long IssuedValue, DateTimeOffset? IssuedAt,
    DateTimeOffset? RevokedAt, string? RevokeReason, long Spent, long Refunded, long Remaining, int UsedCount, int FullyUsedCount, int? MaxVouchers = null);

public record GiftBatchGetQuery(Guid Id) : IRequest<GiftBatchDto>;

public sealed class GiftBatchGetHandler(IApplicationDbContext db) : IRequestHandler<GiftBatchGetQuery, GiftBatchDto>
{
    public async Task<GiftBatchDto> Handle(GiftBatchGetQuery request, CancellationToken ct)
    {
        var b = await db.GiftVoucherBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.Id, ct)
                ?? throw new NotFoundException("Không tìm thấy đợt phát hành.");
        var shops = await db.Shops.AsNoTracking().Where(s => b.ShopIds.Contains(s.Id)).OrderBy(s => s.Name)
            .Select(s => new GiftShopRefDto(s.Id, s.Name)).ToListAsync(ct);
        var vouchers = db.GiftVouchers.AsNoTracking().Where(v => v.BatchId == b.Id);
        var moves = await (from t in db.GiftVoucherTransactions.AsNoTracking()
                           join v in vouchers on t.VoucherId equals v.Id
                           group t by t.Kind into g
                           select new { Kind = g.Key, Amount = g.Sum(x => x.Amount) }).ToListAsync(ct);
        var remaining = await vouchers.Where(v => v.Status == GiftVoucherStatus.Active).SumAsync(v => (long?)v.Balance, ct) ?? 0;
        var used = await vouchers.CountAsync(v => v.FirstUsedAt != null, ct);
        var full = await vouchers.CountAsync(v => v.Status == GiftVoucherStatus.Used, ct);
        return new GiftBatchDto(b.Id, b.Code, b.Name, b.Description, b.FaceValue, b.ValidFrom, b.ValidTo, b.MultiUse, b.NotifySms, shops, b.Status,
            b.IssuedCount, b.IssuedValue, b.IssuedAt, b.RevokedAt, b.RevokeReason,
            moves.Where(m => m.Kind == GiftTransactionKind.Spend).Sum(m => m.Amount), moves.Where(m => m.Kind == GiftTransactionKind.Refund).Sum(m => m.Amount),
            b.Status == GiftBatchStatus.Revoked ? 0 : remaining, used, full, b.MaxVouchers);
    }
}

public record SaveGiftBatchCommand(Guid? Id, string Name, string? Description, long FaceValue, DateTimeOffset ValidFrom, DateTimeOffset ValidTo, bool MultiUse,
    IReadOnlyList<Guid>? ShopIds, bool NotifySms, int? MaxVouchers = null) : IRequest<Guid>;

public sealed class SaveGiftBatchValidator : AbstractValidator<SaveGiftBatchCommand>
{
    public SaveGiftBatchValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Vui lòng nhập tên đợt phát hành.")
            .MaximumLength(GiftVoucherBatch.MaxNameLength).WithMessage($"Tên tối đa {GiftVoucherBatch.MaxNameLength} ký tự.");
        RuleFor(x => x.Description).MaximumLength(2000).WithMessage("Mô tả tối đa 2.000 ký tự.");
        RuleFor(x => x.FaceValue).InclusiveBetween(1_000, 100_000_000).WithMessage("Mệnh giá từ 1.000 ₫ đến 100.000.000 ₫.");
        RuleFor(x => x.ValidTo).GreaterThan(x => x.ValidFrom).WithMessage("Thời gian kết thúc phải sau thời gian bắt đầu.");
        RuleFor(x => x.ShopIds).Must(s => s is null || s.Count <= GiftVoucherBatch.MaxShops)
            .WithMessage($"Tối đa {GiftVoucherBatch.MaxShops} cửa hàng áp dụng.");
        RuleFor(x => x.MaxVouchers).InclusiveBetween(1, 10_000_000).When(x => x.MaxVouchers is not null)
            .WithMessage("Số phiếu tối đa từ 1 đến 10.000.000.");
    }
}

public sealed class SaveGiftBatchHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<SaveGiftBatchCommand, Guid>
{
    public async Task<Guid> Handle(SaveGiftBatchCommand r, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var shopIds = (r.ShopIds ?? []).Distinct().ToList();
        if (shopIds.Count > 0 && await db.Shops.CountAsync(s => shopIds.Contains(s.Id), ct) != shopIds.Count)
            throw new BusinessRuleException("Có cửa hàng áp dụng không tồn tại.");
        GiftVoucherBatch batch;
        if (r.Id is { } id)
            batch = await db.GiftVoucherBatches.FirstOrDefaultAsync(b => b.Id == id, ct) ?? throw new NotFoundException("Không tìm thấy đợt phát hành.");
        else
        {
            var count = await db.GiftVoucherBatches.IgnoreQueryFilters().CountAsync(ct);
            batch = new GiftVoucherBatch($"PQT{VietnamTime.Today(now):yyMM}-{count + 1:D4}", now);
            db.GiftVoucherBatches.Add(batch);
        }
        batch.Edit(r.Name, r.Description, r.FaceValue, r.ValidFrom.ToUniversalTime(), r.ValidTo.ToUniversalTime(), r.MultiUse, shopIds, r.NotifySms, now, r.MaxVouchers);
        // Extending a batch extends its vouchers that are still active (never shortens them)
        if (batch.Status == GiftBatchStatus.Issued)
            await db.GiftVouchers.Where(v => v.BatchId == batch.Id && v.Status != GiftVoucherStatus.Revoked && v.ExpiresAt < batch.ValidTo)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.ExpiresAt, batch.ValidTo), ct);
        await db.SaveChangesAsync(ct);
        return batch.Id;
    }
}

public record DeleteGiftBatchCommand(Guid Id) : IRequest<Unit>;

public sealed class DeleteGiftBatchHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<DeleteGiftBatchCommand, Unit>
{
    public async Task<Unit> Handle(DeleteGiftBatchCommand request, CancellationToken ct)
    {
        var batch = await db.GiftVoucherBatches.FirstOrDefaultAsync(b => b.Id == request.Id, ct) ?? throw new NotFoundException("Không tìm thấy đợt phát hành.");
        if (batch.Status != GiftBatchStatus.Draft)
            throw new BusinessRuleException("Đợt đã phát hành không xoá được (đã phát sinh phiếu). Hãy dùng \"Thu hồi\".");
        batch.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ---------- Phát hành ----------

public enum GiftIssueTarget
{
    // Danh sách SĐT / mã đoàn viên (dán từ Excel)
    List,
    // Theo đơn vị công đoàn (và các đơn vị cấp dưới)
    Organizations,
    // Toàn bộ đoàn viên đủ điều kiện
    All,
}

public record IssueGiftBatchCommand(Guid BatchId, GiftIssueTarget Target, IReadOnlyList<string>? Identifiers, IReadOnlyList<Guid>? OrganizationIds,
    string? ProvinceCode) : IRequest<GiftIssueResultDto>;

public record GiftIssueResultDto(int Issued, int AlreadyHad, int Ineligible, IReadOnlyList<string> NotFound, long IssuedValue);

public sealed class IssueGiftBatchValidator : AbstractValidator<IssueGiftBatchCommand>
{
    public const int MaxList = 50_000;

    public IssueGiftBatchValidator()
    {
        RuleFor(x => x.Identifiers).Must(l => l is { Count: > 0 and <= MaxList }).When(x => x.Target == GiftIssueTarget.List)
            .WithMessage($"Nhập từ 1 đến {MaxList:N0} số điện thoại / mã đoàn viên.");
        RuleFor(x => x.OrganizationIds).Must(l => l is { Count: > 0 and <= 500 }).When(x => x.Target == GiftIssueTarget.Organizations)
            .WithMessage("Chọn từ 1 đến 500 đơn vị công đoàn.");
    }
}

/// <summary>
/// Gives one voucher of the batch to each eligible member of the target (SPEC 7.1): eligible = "đủ điều kiện tham gia",
/// not locked and — unless GIFT.REQUIRE_VERIFIED is off — imported or verified by the union (Q7). Members who already
/// hold one of this batch are skipped, so issuing again to a wider target only adds the new ones. Written in chunks.
/// </summary>
public sealed class IssueGiftBatchHandler(IApplicationDbContext db, ICurrentUser currentUser, ISystemParameters parameters, IOutbox outbox, IClock clock)
    : IRequestHandler<IssueGiftBatchCommand, GiftIssueResultDto>
{
    private const int Chunk = 2_000;

    public async Task<GiftIssueResultDto> Handle(IssueGiftBatchCommand r, CancellationToken ct)
    {
        var by = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        var now = clock.UtcNow;
        // One transaction from the lock to the batch counters: a second click waits, then finds every member already holding
        // a voucher; a failure leaves no voucher behind a Draft batch (L245)
        await using var tx = await db.BeginTransactionAsync(ct);
        await db.LockAsync($"gift-batch:{r.BatchId}", ct);
        var batch = await db.GiftVoucherBatches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == r.BatchId, ct)
                    ?? throw new NotFoundException("Không tìm thấy đợt phát hành.");
        if (batch.Status == GiftBatchStatus.Revoked) throw new BusinessRuleException("Đợt phát hành đã thu hồi.");
        if (batch.ValidTo <= now) throw new BusinessRuleException("Đợt phát hành đã hết hạn, hãy gia hạn trước khi phát thêm.");

        var members = from m in db.MemberProfiles.AsNoTracking()
                      join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                      select new { m.UserId, u.Phone, m.MemberCode, m.UnionOrganizationId, m.ProvinceCode, m.IsEligible, m.Source, m.Verification, u.Status };
        var notFound = new List<string>();
        if (r.Target == GiftIssueTarget.List)
        {
            var raw = r.Identifiers!.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
            var phones = raw.Select(Identifiers.NormalisePhone).OfType<string>().Distinct().ToList();
            var codes = raw.Where(x => Identifiers.NormalisePhone(x) is null).Select(x => x.ToUpperInvariant()).ToList();
            members = members.Where(x => (x.Phone != null && phones.Contains(x.Phone)) || (x.MemberCode != null && codes.Contains(x.MemberCode)));
            var found = await members.Select(x => new { x.Phone, x.MemberCode }).ToListAsync(ct);
            var foundPhones = found.Select(f => f.Phone).OfType<string>().ToHashSet();
            var foundCodes = found.Select(f => f.MemberCode).OfType<string>().ToHashSet();
            notFound = raw.Where(x => Identifiers.NormalisePhone(x) is { } p ? !foundPhones.Contains(p) : !foundCodes.Contains(x.ToUpperInvariant())).Take(200).ToList();
        }
        else if (r.Target == GiftIssueTarget.Organizations)
        {
            var orgs = await Descendants(r.OrganizationIds!, ct);
            members = members.Where(x => x.UnionOrganizationId != null && orgs.Contains(x.UnionOrganizationId.Value));
        }
        if (!string.IsNullOrWhiteSpace(r.ProvinceCode)) members = members.Where(x => x.ProvinceCode == r.ProvinceCode);

        var requireVerified = await parameters.GetBoolAsync(ParameterKeys.GiftRequireVerified, ct);
        var candidates = await members.Select(x => new { x.UserId, x.Phone, x.IsEligible, x.Source, x.Verification, x.Status }).ToListAsync(ct);
        var eligible = candidates.Where(x => x.IsEligible && x.Status is UserStatus.Active or UserStatus.PendingActivation
                                             && (!requireVerified || x.Source == MemberSource.Imported || x.Verification == MemberVerification.Verified)).ToList();
        var holders = (await db.GiftVouchers.AsNoTracking().Where(v => v.BatchId == batch.Id).Select(v => v.OwnerUserId).ToListAsync(ct)).ToHashSet();
        var toIssue = eligible.Where(x => !holders.Contains(x.UserId)).ToList();
        // SPEC 7.1 "số lượng": the batch's cap is checked before anything is written (L249)
        var left = batch.MaxVouchers is { } cap ? Math.Max(0, cap - batch.IssuedCount) : int.MaxValue;
        if (toIssue.Count > left)
            throw new ConflictException($"Đợt chỉ còn phát được {left:N0} phiếu (tối đa {batch.MaxVouchers:N0} phiếu, ngân sách "
                + $"{Money.Vnd((long)batch.MaxVouchers!.Value * batch.FaceValue)}) mà đối tượng đã chọn cần {toIssue.Count:N0} phiếu. "
                + "Hãy tăng số phiếu tối đa hoặc thu hẹp đối tượng.", "GIFT_BATCH_CAP");

        var platform = await parameters.GetStringAsync(ParameterKeys.SitePlatformName, ct);
        var title = "Bạn nhận được phiếu quà tặng Công đoàn";
        var body = $"{batch.Name}: phiếu {Money.Vnd(batch.FaceValue)}, hạn dùng đến {VietnamTime.ToLocal(batch.ValidTo):dd/MM/yyyy}. Xem trong Kho voucher.";
        foreach (var chunk in toIssue.Chunk(Chunk))
        {
            foreach (var m in chunk)
            {
                var voucher = new GiftVoucher(batch.Id, GiftCodes.New(), m.UserId, batch.FaceValue, batch.ValidTo, now);
                db.GiftVouchers.Add(voucher);
                db.Notifications.Add(new Notification(m.UserId, NotificationCategory.Gift, title, body, "/tai-khoan/voucher?tab=qua-tang",
                    "gift-voucher", voucher.Id, now, $"gift:{batch.Id}:{m.UserId}"));
                if (batch.NotifySms && m.Phone is not null)
                    outbox.Enqueue(OutboxTypes.NotifySms, new SmsPayload(m.Phone,
                        Slug.Fold($"{platform}: Ban nhan phieu qua tang Cong doan {batch.FaceValue:N0}d, han {VietnamTime.ToLocal(batch.ValidTo):dd/MM/yyyy}."),
                        Domain.SystemConfig.SmsPurposes.GiftIssued));
            }
            await db.SaveChangesAsync(ct);
            db.ClearTracking();
        }
        var tracked = await db.GiftVoucherBatches.FirstAsync(b => b.Id == batch.Id, ct);
        tracked.RecordIssue(toIssue.Count, by, now);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new GiftIssueResultDto(toIssue.Count, eligible.Count - toIssue.Count, candidates.Count - eligible.Count, notFound, batch.FaceValue * toIssue.Count);
    }

    private async Task<HashSet<Guid>> Descendants(IReadOnlyList<Guid> roots, CancellationToken ct)
    {
        var tree = await db.UnionOrganizations.AsNoTracking().Select(o => new { o.Id, o.ParentId }).ToListAsync(ct);
        var children = tree.Where(o => o.ParentId != null).ToLookup(o => o.ParentId!.Value, o => o.Id);
        var result = roots.ToHashSet();
        var queue = new Queue<Guid>(roots);
        while (queue.Count > 0)
            foreach (var c in children[queue.Dequeue()])
                if (result.Add(c)) queue.Enqueue(c);
        return result;
    }
}

public record RevokeGiftBatchCommand(Guid Id, string Reason) : IRequest<int>;

public sealed class RevokeGiftBatchHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<RevokeGiftBatchCommand, int>
{
    public async Task<int> Handle(RevokeGiftBatchCommand request, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var batch = await db.GiftVoucherBatches.FirstOrDefaultAsync(b => b.Id == request.Id, ct) ?? throw new NotFoundException("Không tìm thấy đợt phát hành.");
        batch.Revoke(request.Reason, now);
        await using var tx = await db.BeginTransactionAsync(ct);
        await db.SaveChangesAsync(ct);
        var revoked = await db.GiftVouchers.Where(v => v.BatchId == batch.Id && v.Status != GiftVoucherStatus.Revoked)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Status, GiftVoucherStatus.Revoked).SetProperty(v => v.UpdatedAt, now), ct);
        await tx.CommitAsync(ct);
        return revoked;
    }
}

// ---------- Phiếu của một đợt ----------

public record GiftVoucherRowDto(Guid Id, string Code, Guid OwnerUserId, string OwnerName, string? OwnerPhoneMasked, string? MemberCode, string? UnionName,
    long FaceValue, long Balance, DateTimeOffset ExpiresAt, GiftVoucherStatus Status, DateTimeOffset? FirstUsedAt);

public record GiftVoucherListQuery(Guid? BatchId, string? Keyword, GiftVoucherStatus? Status, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<GiftVoucherRowDto>>, IPagedRequest;

public sealed class GiftVoucherListValidator : AbstractValidator<GiftVoucherListQuery>
{
    public GiftVoucherListValidator() => this.ApplyPagingRules();
}

public sealed class GiftVoucherListHandler(IApplicationDbContext db) : IRequestHandler<GiftVoucherListQuery, PagedResult<GiftVoucherRowDto>>
{
    public async Task<PagedResult<GiftVoucherRowDto>> Handle(GiftVoucherListQuery r, CancellationToken ct)
    {
        var q = from v in db.GiftVouchers.AsNoTracking()
                join u in db.Users.AsNoTracking() on v.OwnerUserId equals u.Id
                join m in db.MemberProfiles.AsNoTracking() on u.Id equals m.UserId into mm
                from m in mm.DefaultIfEmpty()
                select new { v, u.FullName, u.Phone, MemberCode = m == null ? null : m.MemberCode, OrgId = m == null ? null : m.UnionOrganizationId, v.Id, v.CreatedAt };
        if (r.BatchId is { } batchId) q = q.Where(x => x.v.BatchId == batchId);
        if (r.Status is { } s) q = q.Where(x => x.v.Status == s);
        if (!string.IsNullOrWhiteSpace(r.Keyword))
        {
            var k = r.Keyword.Trim();
            var phone = Identifiers.NormalisePhone(k);
            var upper = k.ToUpperInvariant();
            q = q.Where(x => x.v.Code == upper || x.MemberCode == upper || (phone != null && x.Phone == phone)
                             || DbText.Unaccent(x.FullName.ToLower()).Contains(DbText.Unaccent(k.ToLower())));
        }
        var page = await q.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id)
            .ToPagedResultAsync(x => new
            {
                x.v, x.FullName, x.Phone, x.MemberCode,
                UnionName = db.UnionOrganizations.Where(o => o.Id == x.OrgId).Select(o => o.Name).FirstOrDefault(),
            }, r, ct);
        return new PagedResult<GiftVoucherRowDto>(page.Items.Select(x => new GiftVoucherRowDto(x.v.Id, x.v.Code, x.v.OwnerUserId, x.FullName,
            Identifiers.MaskPhone(x.Phone), x.MemberCode, x.UnionName, x.v.FaceValue, x.v.Balance, x.v.ExpiresAt, x.v.Status, x.v.FirstUsedAt)).ToList(),
            page.TotalCount, page.Page, page.PageSize);
    }
}

public record AdminGiftVoucherHistoryQuery(Guid VoucherId) : IRequest<IReadOnlyList<GiftTransactionDto>>;

public sealed class AdminGiftVoucherHistoryHandler(IApplicationDbContext db) : IRequestHandler<AdminGiftVoucherHistoryQuery, IReadOnlyList<GiftTransactionDto>>
{
    public Task<IReadOnlyList<GiftTransactionDto>> Handle(AdminGiftVoucherHistoryQuery request, CancellationToken ct) =>
        GiftHistory.OfVoucherAsync(db, request.VoucherId, ct);
}

public record RevokeGiftVoucherCommand(Guid Id) : IRequest<Unit>;

public sealed class RevokeGiftVoucherHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<RevokeGiftVoucherCommand, Unit>
{
    public async Task<Unit> Handle(RevokeGiftVoucherCommand request, CancellationToken ct)
    {
        // Same lock as a payment (GiftWallet.SpendAsync), held to the commit: a revoke and a spend never interleave (L245)
        await using var tx = await db.BeginTransactionAsync(ct);
        await db.LockAsync($"gift:{request.Id}", ct);
        var v = await db.GiftVouchers.FirstOrDefaultAsync(x => x.Id == request.Id, ct) ?? throw new NotFoundException("Không tìm thấy phiếu quà tặng.");
        v.Revoke(clock.UtcNow);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Unit.Value;
    }
}

// ---------- UC53: chỉ định cán bộ công đoàn ----------

public record SetUnionOfficerCommand(Guid UserId, bool IsOfficer) : IRequest<Unit>;

public sealed class SetUnionOfficerHandler(IApplicationDbContext db) : IRequestHandler<SetUnionOfficerCommand, Unit>
{
    public async Task<Unit> Handle(SetUnionOfficerCommand request, CancellationToken ct)
    {
        var profile = await db.MemberProfiles.FirstOrDefaultAsync(m => m.UserId == request.UserId, ct) ?? throw new NotFoundException("Không tìm thấy đoàn viên.");
        if (request.IsOfficer && profile.UnionOrganizationId is null)
            throw new BusinessRuleException("Đoàn viên chưa thuộc đơn vị công đoàn nào, không thể chỉ định làm cán bộ công đoàn.");
        profile.SetUnionOfficer(request.IsOfficer);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
