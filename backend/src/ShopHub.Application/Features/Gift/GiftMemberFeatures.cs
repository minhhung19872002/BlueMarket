using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Identity;
using ShopHub.Domain.Gift;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Sales;

namespace ShopHub.Application.Features.Gift;

// ---------- UC43: kho phiếu quà tặng của đoàn viên ----------

public record MyGiftVoucherDto(Guid Id, string Code, string BatchName, string? Description, long FaceValue, long Balance, DateTimeOffset ValidFrom,
    DateTimeOffset ExpiresAt, GiftVoucherStatus Status, bool MultiUse, bool Usable, int ShopCount, IReadOnlyList<string> ShopNames);

public record MyGiftVouchersDto(long UsableBalance, int UsableCount, IReadOnlyList<MyGiftVoucherDto> Items);

public record MyGiftVouchersQuery : IRequest<MyGiftVouchersDto>;

public sealed class MyGiftVouchersHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock) : IRequestHandler<MyGiftVouchersQuery, MyGiftVouchersDto>
{
    public async Task<MyGiftVouchersDto> Handle(MyGiftVouchersQuery request, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        var items = await GiftWalletView.ItemsAsync(db, userId, clock.UtcNow, null, ct);
        return new MyGiftVouchersDto(items.Where(i => i.Usable).Sum(i => i.Balance), items.Count(i => i.Usable), items);
    }
}

/// <summary>M62: one voucher of the caller's wallet with its usage history (spend / refund per order).</summary>
public record MyGiftVoucherDetailDto(MyGiftVoucherDto Voucher, IReadOnlyList<GiftTransactionDto> Transactions);

public record MyGiftVoucherQuery(Guid VoucherId) : IRequest<MyGiftVoucherDetailDto>;

public sealed class MyGiftVoucherHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock) : IRequestHandler<MyGiftVoucherQuery, MyGiftVoucherDetailDto>
{
    public async Task<MyGiftVoucherDetailDto> Handle(MyGiftVoucherQuery request, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        // Owner filter in the query: someone else's voucher (or a draft batch) is "not found"
        var voucher = (await GiftWalletView.ItemsAsync(db, userId, clock.UtcNow, request.VoucherId, ct)).SingleOrDefault()
                      ?? throw new NotFoundException("Không tìm thấy phiếu quà tặng.");
        return new MyGiftVoucherDetailDto(voucher, await GiftHistory.OfVoucherAsync(db, voucher.Id, ct));
    }
}

internal static class GiftWalletView
{
    /// <summary>The owner's vouchers of issued (or revoked) batches, usable ones first; <paramref name="voucherId"/> narrows to one.</summary>
    public static async Task<List<MyGiftVoucherDto>> ItemsAsync(IApplicationDbContext db, Guid userId, DateTimeOffset now, Guid? voucherId, CancellationToken ct)
    {
        var rows = await (from v in db.GiftVouchers.AsNoTracking()
                          join b in db.GiftVoucherBatches.AsNoTracking() on v.BatchId equals b.Id
                          where v.OwnerUserId == userId && b.Status != GiftBatchStatus.Draft && (voucherId == null || v.Id == voucherId)
                          orderby v.ExpiresAt, v.Id
                          select new { v, b.Name, b.Description, b.MultiUse, b.ValidFrom, b.ShopIds, BatchRevoked = b.Status == GiftBatchStatus.Revoked })
            .ToListAsync(ct);
        var shopIds = rows.SelectMany(r => r.ShopIds.Take(5)).Distinct().ToList();
        var shopNames = await db.Shops.AsNoTracking().Where(s => shopIds.Contains(s.Id)).ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        return rows.Select(r =>
        {
            var usable = !r.BatchRevoked && r.v.IsUsable(now) && r.ValidFrom <= now;
            return new MyGiftVoucherDto(r.v.Id, r.v.Code, r.Name, r.Description, r.v.FaceValue, r.v.Balance, r.ValidFrom, r.v.ExpiresAt,
                r.BatchRevoked ? GiftVoucherStatus.Revoked : r.v.Status, r.MultiUse, usable, r.ShopIds.Count,
                r.ShopIds.Take(5).Select(id => shopNames.GetValueOrDefault(id)).OfType<string>().ToList());
        }).OrderByDescending(i => i.Usable).ThenBy(i => i.ExpiresAt).ToList();
    }
}

public record GiftTransactionDto(Guid Id, GiftTransactionKind Kind, long Amount, string? OrderCode, string? ShopName, string Note, bool PlacedByOfficer,
    DateTimeOffset CreatedAt);

public record GiftVoucherHistoryQuery(Guid VoucherId) : IRequest<IReadOnlyList<GiftTransactionDto>>;

public sealed class GiftVoucherHistoryHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<GiftVoucherHistoryQuery, IReadOnlyList<GiftTransactionDto>>
{
    public async Task<IReadOnlyList<GiftTransactionDto>> Handle(GiftVoucherHistoryQuery request, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        if (!await db.GiftVouchers.AnyAsync(v => v.Id == request.VoucherId && v.OwnerUserId == userId, ct))
            throw new NotFoundException("Không tìm thấy phiếu quà tặng.");
        return await GiftHistory.OfVoucherAsync(db, request.VoucherId, ct);
    }
}

internal static class GiftHistory
{
    public static async Task<IReadOnlyList<GiftTransactionDto>> OfVoucherAsync(IApplicationDbContext db, Guid voucherId, CancellationToken ct) =>
        await (from t in db.GiftVoucherTransactions.AsNoTracking()
               where t.VoucherId == voucherId
               orderby t.CreatedAt descending, t.Id
               select new GiftTransactionDto(t.Id, t.Kind, t.Amount,
                   db.Orders.Where(o => o.Id == t.OrderId).Select(o => o.Code).FirstOrDefault(),
                   db.Shops.Where(s => s.Id == t.ShopId).Select(s => s.Name).FirstOrDefault(),
                   t.Note, t.PlacedByUserId != null, t.CreatedAt)).ToListAsync(ct);
}

// ---------- SPEC 7.1 / 7.2: OTP to the voucher owner before paying ----------

public record GiftOtpSentDto(string MaskedPhone, int ExpiresInSeconds, int ResendAfterSeconds);

/// <param name="ForMemberId">UC53: the member an officer is buying for; the code goes to that member's phone.</param>
public record SendGiftOtpCommand(Guid? ForMemberId) : IRequest<GiftOtpSentDto>;

public sealed class SendGiftOtpHandler(IApplicationDbContext db, ICurrentUser currentUser, UnionScope unionScope, GiftWallet wallet, OtpService otp,
    IClock clock) : IRequestHandler<SendGiftOtpCommand, GiftOtpSentDto>
{
    public async Task<GiftOtpSentDto> Handle(SendGiftOtpCommand request, CancellationToken ct)
    {
        var phone = await GiftOwner.PhoneAsync(db, currentUser, unionScope, request.ForMemberId, ct);
        var ownerId = request.ForMemberId ?? currentUser.UserId!.Value;
        if ((await wallet.UsableAsync(ownerId, null, clock.UtcNow, ct)).Count == 0)
            throw new ConflictException("Không có phiếu quà tặng Công đoàn còn hiệu lực để thanh toán.", "GIFT_NONE");
        var issued = await otp.IssueAsync(phone, OtpPurpose.GiftVoucher, true, ct);
        return new GiftOtpSentDto(Identifiers.MaskPhone(phone), issued.ExpiresInSeconds, issued.ResendAfterSeconds);
    }
}

public record VerifyGiftOtpCommand(Guid? ForMemberId, string Code) : IRequest<GiftTicketDto>;
public record GiftTicketDto(string Ticket);

public sealed class VerifyGiftOtpValidator : AbstractValidator<VerifyGiftOtpCommand>
{
    public VerifyGiftOtpValidator() =>
        RuleFor(x => x.Code).NotEmpty().Matches("^[0-9]{6}$").WithMessage("Mã xác thực gồm 6 chữ số.");
}

public sealed class VerifyGiftOtpHandler(IApplicationDbContext db, ICurrentUser currentUser, UnionScope unionScope, OtpService otp)
    : IRequestHandler<VerifyGiftOtpCommand, GiftTicketDto>
{
    public async Task<GiftTicketDto> Handle(VerifyGiftOtpCommand request, CancellationToken ct)
    {
        var phone = await GiftOwner.PhoneAsync(db, currentUser, unionScope, request.ForMemberId, ct);
        return new GiftTicketDto(await otp.VerifyForTicketAsync(phone, OtpPurpose.GiftVoucher, request.Code, ct));
    }
}

internal static class GiftOwner
{
    public static async Task<string> PhoneAsync(IApplicationDbContext db, ICurrentUser currentUser, UnionScope unionScope, Guid? forMemberId, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        if (forMemberId is { } memberId)
        {
            var (member, _) = await unionScope.RequireMemberAsync(userId, memberId, ct);
            return member.Phone ?? throw new ConflictException("Đoàn viên chưa có số điện thoại để nhận mã OTP.", "GIFT_NO_PHONE");
        }
        return await db.Users.Where(u => u.Id == userId).Select(u => u.Phone).FirstOrDefaultAsync(ct)
               ?? throw new ConflictException("Tài khoản chưa có số điện thoại để nhận mã OTP. Vui lòng cập nhật số điện thoại.", "GIFT_NO_PHONE");
    }
}

// ---------- UC53: cán bộ công đoàn mua hộ, nhận hộ ----------

public record UnionOfficerInfoDto(bool IsOfficer, string? UnionName, int MemberCount);

public record UnionOfficerInfoQuery : IRequest<UnionOfficerInfoDto>;

public sealed class UnionOfficerInfoHandler(IApplicationDbContext db, ICurrentUser currentUser, UnionScope scope) : IRequestHandler<UnionOfficerInfoQuery, UnionOfficerInfoDto>
{
    public async Task<UnionOfficerInfoDto> Handle(UnionOfficerInfoQuery request, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        var profile = await db.MemberProfiles.AsNoTracking().FirstOrDefaultAsync(m => m.UserId == userId, ct);
        if (profile is not { IsUnionOfficer: true, UnionOrganizationId: { } orgId }) return new UnionOfficerInfoDto(false, null, 0);
        var orgs = await scope.ManagedOrgsAsync(userId, ct);
        var count = await db.MemberProfiles.CountAsync(m => m.UnionOrganizationId != null && orgs.Contains(m.UnionOrganizationId.Value) && m.UserId != userId, ct);
        var name = await db.UnionOrganizations.Where(o => o.Id == orgId).Select(o => o.Name).FirstOrDefaultAsync(ct);
        return new UnionOfficerInfoDto(true, name, count);
    }
}

public record UnionMemberDto(Guid UserId, string FullName, string? MaskedPhone, string? MemberCode, string? UnionName, long GiftBalance, int GiftCount);

public record UnionMembersQuery(string? Keyword, int Page = 1, int PageSize = PagingLimits.DefaultPageSize) : IRequest<PagedResult<UnionMemberDto>>, IPagedRequest;

public sealed class UnionMembersValidator : AbstractValidator<UnionMembersQuery>
{
    public UnionMembersValidator() => this.ApplyPagingRules();
}

public sealed class UnionMembersHandler(IApplicationDbContext db, ICurrentUser currentUser, UnionScope scope, IClock clock)
    : IRequestHandler<UnionMembersQuery, PagedResult<UnionMemberDto>>
{
    public async Task<PagedResult<UnionMemberDto>> Handle(UnionMembersQuery r, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        var orgs = (await scope.ManagedOrgsAsync(userId, ct)).ToList();
        var now = clock.UtcNow;
        var q = from m in db.MemberProfiles.AsNoTracking()
                join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                where m.UnionOrganizationId != null && orgs.Contains(m.UnionOrganizationId.Value) && u.Id != userId && u.Status != UserStatus.Locked
                select new { Id = u.Id, u.FullName, u.Phone, m.MemberCode, m.UnionOrganizationId };
        if (!string.IsNullOrWhiteSpace(r.Keyword))
        {
            var k = r.Keyword.Trim().ToLower();
            var phone = Identifiers.NormalisePhone(r.Keyword);
            var code = r.Keyword.Trim().ToUpper();
            q = q.Where(x => DbText.Unaccent(x.FullName.ToLower()).Contains(DbText.Unaccent(k)) || x.MemberCode == code || (phone != null && x.Phone == phone));
        }
        var page = await q.OrderBy(x => x.FullName).ThenBy(x => x.Id)
            .ToPagedResultAsync(x => new
            {
                x.Id, x.FullName, x.Phone, x.MemberCode,
                UnionName = db.UnionOrganizations.Where(o => o.Id == x.UnionOrganizationId).Select(o => o.Name).FirstOrDefault(),
                Balance = db.GiftVouchers.Where(v => v.OwnerUserId == x.Id && v.Status == GiftVoucherStatus.Active && v.ExpiresAt > now).Sum(v => (long?)v.Balance) ?? 0,
                Count = db.GiftVouchers.Count(v => v.OwnerUserId == x.Id && v.Status == GiftVoucherStatus.Active && v.Balance > 0 && v.ExpiresAt > now),
            }, r, ct);
        return new PagedResult<UnionMemberDto>(page.Items.Select(x => new UnionMemberDto(x.Id, x.FullName, Identifiers.MaskPhone(x.Phone), x.MemberCode,
            x.UnionName, x.Balance, x.Count)).ToList(), page.TotalCount, page.Page, page.PageSize);
    }
}

public record UnionMemberAddressDto(Guid Id, string ReceiverName, string? MaskedPhone, string Street, string? WardName, string? ProvinceName, bool IsDefault);

public record UnionMemberAddressesQuery(Guid MemberId) : IRequest<IReadOnlyList<UnionMemberAddressDto>>;

public sealed class UnionMemberAddressesHandler(IApplicationDbContext db, ICurrentUser currentUser, UnionScope scope)
    : IRequestHandler<UnionMemberAddressesQuery, IReadOnlyList<UnionMemberAddressDto>>
{
    public async Task<IReadOnlyList<UnionMemberAddressDto>> Handle(UnionMemberAddressesQuery request, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        await scope.RequireMemberAsync(userId, request.MemberId, ct);
        var rows = await db.Addresses.AsNoTracking().Where(a => a.UserId == request.MemberId)
            .OrderByDescending(a => a.IsDefault).ThenBy(a => a.Id)
            .Select(a => new
            {
                a.Id, a.ReceiverName, a.Phone, a.Street, a.IsDefault,
                Ward = db.AdminDivisions.Where(d => d.Code == a.WardCode).Select(d => d.Name).FirstOrDefault(),
                Province = db.AdminDivisions.Where(d => d.Code == a.ProvinceCode).Select(d => d.Name).FirstOrDefault(),
            }).ToListAsync(ct);
        return rows.Select(a => new UnionMemberAddressDto(a.Id, a.ReceiverName, Identifiers.MaskPhone(a.Phone), a.Street, a.Ward, a.Province, a.IsDefault)).ToList();
    }
}

public record UnionMemberGiftVouchersQuery(Guid MemberId) : IRequest<IReadOnlyList<MyGiftVoucherDto>>;

public sealed class UnionMemberGiftVouchersHandler(IApplicationDbContext db, ICurrentUser currentUser, UnionScope scope, IClock clock)
    : IRequestHandler<UnionMemberGiftVouchersQuery, IReadOnlyList<MyGiftVoucherDto>>
{
    public async Task<IReadOnlyList<MyGiftVoucherDto>> Handle(UnionMemberGiftVouchersQuery request, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        await scope.RequireMemberAsync(userId, request.MemberId, ct);
        var now = clock.UtcNow;
        var rows = await (from v in db.GiftVouchers.AsNoTracking()
                          join b in db.GiftVoucherBatches.AsNoTracking() on v.BatchId equals b.Id
                          where v.OwnerUserId == request.MemberId && b.Status == GiftBatchStatus.Issued && v.Status == GiftVoucherStatus.Active
                                && v.ExpiresAt > now && v.Balance > 0
                          orderby v.ExpiresAt, v.Id
                          select new { v, b.Name, b.Description, b.MultiUse, b.ValidFrom, ShopCount = b.ShopIds.Count }).ToListAsync(ct);
        // The officer sees the voucher masked: only its owner holds the full code
        return rows.Select(r => new MyGiftVoucherDto(r.v.Id, GiftCodes.Mask(r.v.Code), r.Name, r.Description, r.v.FaceValue, r.v.Balance, r.ValidFrom,
            r.v.ExpiresAt, r.v.Status, r.MultiUse, r.ValidFrom <= now, r.ShopCount, [])).ToList();
    }
}

public record ProxyOrderDto(Guid Id, string Code, string MemberName, string? MemberPhoneMasked, string ShopName, long GrandTotal, OrderStatus Status,
    PaymentMethod PaymentMethod, DateTimeOffset CreatedAt);

/// <param name="Status">Any of these statuses (?status=Shipping&amp;status=Delivered); none = every proxy order.</param>
public record ProxyOrdersQuery(string? Keyword, int Page = 1, int PageSize = PagingLimits.DefaultPageSize, OrderStatus[]? Status = null)
    : IRequest<PagedResult<ProxyOrderDto>>, IPagedRequest;

public sealed class ProxyOrdersValidator : AbstractValidator<ProxyOrdersQuery>
{
    public ProxyOrdersValidator()
    {
        this.ApplyPagingRules();
        RuleFor(x => x.Keyword).MaximumLength(100).WithMessage("Từ khoá tối đa 100 ký tự.");
        RuleForEach(x => x.Status).IsInEnum().WithMessage("Trạng thái đơn không hợp lệ.");
    }
}

public sealed class ProxyOrdersHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<ProxyOrdersQuery, PagedResult<ProxyOrderDto>>
{
    public async Task<PagedResult<ProxyOrderDto>> Handle(ProxyOrdersQuery r, CancellationToken ct)
    {
        var userId = currentUser.UserId ?? throw new AuthenticationFailedException("Bạn cần đăng nhập để tiếp tục.");
        var q = db.Orders.AsNoTracking().Where(o => o.BuyerId == userId && o.ProxyForUserId != null);
        if (!string.IsNullOrWhiteSpace(r.Keyword))
        {
            var k = r.Keyword.Trim();
            q = q.Where(o => o.Code == k.ToUpper() || (o.ProxyForName != null && DbText.Unaccent(o.ProxyForName.ToLower()).Contains(DbText.Unaccent(k.ToLower()))));
        }
        if (r.Status is { Length: > 0 })
        {
            var statuses = r.Status.Distinct().ToList();
            q = q.Where(o => statuses.Contains(o.Status));
        }
        var page = await q.OrderByDescending(o => o.CreatedAt).ThenBy(o => o.Id)
            .ToPagedResultAsync(o => new
            {
                o.Id, o.Code, o.ProxyForName, o.ProxyForPhone, o.GrandTotal, o.Status, o.PaymentMethod, o.CreatedAt,
                ShopName = db.Shops.Where(s => s.Id == o.ShopId).Select(s => s.Name).FirstOrDefault(),
            }, r, ct);
        return new PagedResult<ProxyOrderDto>(page.Items.Select(o => new ProxyOrderDto(o.Id, o.Code, o.ProxyForName ?? "", Identifiers.MaskPhone(o.ProxyForPhone),
            o.ShopName ?? "", o.GrandTotal, o.Status, o.PaymentMethod, o.CreatedAt)).ToList(), page.TotalCount, page.Page, page.PageSize);
    }
}
