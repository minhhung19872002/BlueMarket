using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Marketing;
using ShopHub.Application.Identity;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Common;
using ShopHub.Domain.Crm;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Sales;

namespace ShopHub.Application.Features.Crm;

// UC60: danh sách khách hàng — hồ sơ 360°, lịch sử mua hàng, voucher đã dùng, thêm mới, import Excel

public record CustomerRowDto(Guid UserId, string FullName, string? PhoneMasked, string? Email, string? UnionName, string? ProvinceCode,
    Guid? StatusId, string? StatusName, string? StatusColor, Guid? TierId, string? TierName, string? TierColor, long TotalSpend, int OrderCount,
    DateTimeOffset? LastOrderAt, UserStatus AccountStatus, DateTimeOffset CreatedAt);

public enum CustomerSort { Newest, SpendDesc, OrdersDesc, LastOrderDesc, NameAsc }

public record CustomersQuery(string? Q, Guid? StatusId, Guid? TierId, Guid? UnionOrganizationId, string? ProvinceCode, long? MinSpend, long? MaxSpend,
    CustomerSort Sort = CustomerSort.Newest, int Page = 1, int PageSize = PagingLimits.DefaultPageSize) : IRequest<PagedResult<CustomerRowDto>>, IPagedRequest;

public sealed class CustomersValidator : AbstractValidator<CustomersQuery>
{
    public CustomersValidator()
    {
        this.ApplyPagingRules();
        RuleFor(x => x.MaxSpend).GreaterThanOrEqualTo(x => x.MinSpend ?? 0).When(x => x.MaxSpend is not null)
            .WithMessage("Chi tiêu đến phải lớn hơn chi tiêu từ.");
    }
}

internal static class CustomerQueries
{
    // Member-init (not a constructor) so EF can translate filters on the row's members
    public sealed class Row
    {
        public MemberProfile M { get; init; } = null!;
        public User U { get; init; } = null!;
        public CustomerProfile? C { get; init; }
        public Guid Id { get; init; }
    }

    /// <summary>The CRM's customers are the market's members (đoàn viên), with their CRM profile when they have one.</summary>
    public static IQueryable<Row> Filter(IApplicationDbContext db, CustomersQuery r)
    {
        var q = from m in db.MemberProfiles.AsNoTracking()
                join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                join c0 in db.CustomerProfiles.AsNoTracking() on m.UserId equals c0.UserId into cs
                from c in cs.DefaultIfEmpty()
                where u.Status != UserStatus.Deleted
                select new Row { M = m, U = u, C = c, Id = u.Id };
        if (!string.IsNullOrWhiteSpace(r.Q))
        {
            var k = r.Q.Trim().ToLower();
            var phone = Identifiers.NormalisePhone(r.Q);
            var email = Identifiers.NormaliseEmail(r.Q);
            var code = r.Q.Trim().ToUpper();
            q = q.Where(x => DbText.Unaccent(x.U.FullName.ToLower()).Contains(DbText.Unaccent(k)) || x.M.MemberCode == code
                             || (phone != null && x.U.Phone == phone) || (email != null && x.U.Email == email));
        }
        if (r.StatusId is { } status) q = q.Where(x => x.C != null && x.C.StatusId == status);
        if (r.TierId is { } tier) q = q.Where(x => x.C != null && x.C.TierId == tier);
        if (r.UnionOrganizationId is { } union) q = q.Where(x => x.M.UnionOrganizationId == union);
        if (!string.IsNullOrWhiteSpace(r.ProvinceCode)) q = q.Where(x => x.M.ProvinceCode == r.ProvinceCode);
        if (r.MinSpend is { } min) q = q.Where(x => (x.C == null ? 0 : x.C.TotalSpend) >= min);
        if (r.MaxSpend is { } max) q = q.Where(x => (x.C == null ? 0 : x.C.TotalSpend) <= max);
        return q;
    }

    public static IOrderedQueryable<Row> Sort(IQueryable<Row> q, CustomerSort sort) => sort switch
    {
        CustomerSort.SpendDesc => q.OrderByDescending(x => x.C == null ? 0 : x.C.TotalSpend).ThenBy(x => x.Id),
        CustomerSort.OrdersDesc => q.OrderByDescending(x => x.C == null ? 0 : x.C.OrderCount).ThenBy(x => x.Id),
        CustomerSort.LastOrderDesc => q.OrderByDescending(x => x.C == null ? null : x.C.LastOrderAt).ThenBy(x => x.Id),
        CustomerSort.NameAsc => q.OrderBy(x => x.U.FullName).ThenBy(x => x.Id),
        _ => q.OrderByDescending(x => x.U.CreatedAt).ThenBy(x => x.Id),
    };

    public static async Task<PagedResult<CustomerRowDto>> PageAsync(IApplicationDbContext db, CustomersQuery r, CancellationToken ct)
    {
        var page = await Sort(Filter(db, r), r.Sort).ThenBy(x => x.Id).ToPagedResultAsync(x => new
        {
            x.U.Id, x.U.FullName, x.U.Phone, x.U.Email, x.M.ProvinceCode, x.U.Status, x.U.CreatedAt,
            UnionName = db.UnionOrganizations.Where(o => o.Id == x.M.UnionOrganizationId).Select(o => o.Name).FirstOrDefault(),
            StatusId = x.C == null ? null : x.C.StatusId, TierId = x.C == null ? null : x.C.TierId,
            Spend = x.C == null ? 0 : x.C.TotalSpend, Orders = x.C == null ? 0 : x.C.OrderCount, LastOrderAt = x.C == null ? null : x.C.LastOrderAt,
        }, r, ct);
        var statuses = await db.CustomerStatuses.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(s => s.Id, ct);
        var tiers = await db.CustomerTiers.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
        // Phone numbers are masked in lists (Nghị định 13/2023)
        return new PagedResult<CustomerRowDto>(page.Items.Select(x =>
        {
            var s = x.StatusId is { } sid ? statuses.GetValueOrDefault(sid) : null;
            var t = x.TierId is { } tid ? tiers.GetValueOrDefault(tid) : null;
            return new CustomerRowDto(x.Id, x.FullName, Identifiers.MaskPhone(x.Phone), x.Email, x.UnionName, x.ProvinceCode, s?.Id, s?.Name, s?.Color,
                t?.Id, t?.Name, t?.Color, x.Spend, x.Orders, x.LastOrderAt, x.Status, x.CreatedAt);
        }).ToList(), page.TotalCount, page.Page, page.PageSize);
    }
}

public sealed class CustomersHandler(IApplicationDbContext db) : IRequestHandler<CustomersQuery, PagedResult<CustomerRowDto>>
{
    public Task<PagedResult<CustomerRowDto>> Handle(CustomersQuery r, CancellationToken ct) => CustomerQueries.PageAsync(db, r, ct);
}

public record ExportCustomersQuery(CustomersQuery Filter) : IRequest<byte[]>;

public sealed class ExportCustomersHandler(IApplicationDbContext db, IReportDocuments documents) : IRequestHandler<ExportCustomersQuery, byte[]>
{
    public const int MaxRows = 50_000;

    public async Task<byte[]> Handle(ExportCustomersQuery r, CancellationToken ct)
    {
        var page = await CustomerQueries.PageAsync(db, r.Filter with { Page = 1, PageSize = MaxRows }, ct);
        return documents.Excel(new ReportTable("Danh sách khách hàng", $"{page.TotalCount} khách hàng" + (page.TotalCount > MaxRows ? $" (xuất {MaxRows} dòng đầu)" : ""),
            [
                new ReportColumn("Họ tên", ReportCellKind.Text), new ReportColumn("Số điện thoại", ReportCellKind.Text),
                new ReportColumn("Email", ReportCellKind.Text), new ReportColumn("Đơn vị công đoàn", ReportCellKind.Text),
                new ReportColumn("Tỉnh", ReportCellKind.Text), new ReportColumn("Trạng thái", ReportCellKind.Text), new ReportColumn("Hạng", ReportCellKind.Text),
                new ReportColumn("Tổng chi tiêu", ReportCellKind.Money), new ReportColumn("Số đơn", ReportCellKind.Integer),
            ],
            page.Items.Select(x => (IReadOnlyList<object>)[x.FullName, x.PhoneMasked ?? "", x.Email ?? "", x.UnionName ?? "", x.ProvinceCode ?? "",
                x.StatusName ?? "", x.TierName ?? "", x.TotalSpend, (long)x.OrderCount]).ToList()));
    }
}

public record CustomerOrderDto(Guid Id, string Code, Guid ShopId, string ShopName, OrderStatus Status, long GrandTotal, DateTimeOffset CreatedAt);

public record CustomerVoucherUseDto(Guid VoucherId, string Code, string Name, Guid? OrderId, string? OrderCode, long Amount, DateTimeOffset UsedAt,
    bool Reverted);

public record CustomerDetailDto(Guid UserId, string FullName, string? Phone, string? Email, Gender? Gender, DateOnly? DateOfBirth, string? MemberCode,
    string? UnionName, string? ProvinceCode, MemberVerification Verification, bool IsUnionOfficer, UserStatus AccountStatus, DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt, CustomerSource Source, Guid? StatusId, Guid? TierId, string? TierName, DateTimeOffset? TierSince, long TotalSpend,
    int OrderCount, DateTimeOffset? LastOrderAt, DateTimeOffset? RankedAt, string? Note, IReadOnlyList<string> Tags, long LifetimeSpend,
    int LifetimeOrders, int CancelledOrders, int VoucherUses, long VoucherSaved, int GiftVouchers, long GiftBalance, int Wishlist, int FollowedShops);

public record CustomerDetailQuery(Guid UserId) : IRequest<CustomerDetailDto>;

/// <summary>UC60 hồ sơ 360°: account, union, CRM status / tier, purchase figures, vouchers. The CRM sees the full phone (UserView).</summary>
public sealed class CustomerDetailHandler(IApplicationDbContext db) : IRequestHandler<CustomerDetailQuery, CustomerDetailDto>
{
    public async Task<CustomerDetailDto> Handle(CustomerDetailQuery r, CancellationToken ct)
    {
        var x = await (from m in db.MemberProfiles.AsNoTracking()
                       join u in db.Users.AsNoTracking() on m.UserId equals u.Id
                       where m.UserId == r.UserId && u.Status != UserStatus.Deleted
                       select new { m, u }).FirstOrDefaultAsync(ct) ?? throw new NotFoundException("Không tìm thấy khách hàng.");
        var c = await db.CustomerProfiles.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == r.UserId, ct);
        var union = x.m.UnionOrganizationId is { } uid ? await db.UnionOrganizations.Where(o => o.Id == uid).Select(o => o.Name).FirstOrDefaultAsync(ct) : null;
        var tierName = c?.TierId is { } tid ? await db.CustomerTiers.Where(t => t.Id == tid).Select(t => t.Name).FirstOrDefaultAsync(ct) : null;
        var orders = db.Orders.AsNoTracking().Where(o => o.BuyerId == r.UserId);
        var lifetime = await Membership.CompletedOrdersAsync(db, r.UserId, ct);
        var cancelled = await orders.CountAsync(o => o.Status == OrderStatus.Cancelled, ct);
        var uses = db.VoucherUsages.AsNoTracking().Where(v => v.UserId == r.UserId && v.RevertedAt == null);
        var useCount = await uses.CountAsync(ct);
        var saved = await uses.SumAsync(v => (long?)v.Amount, ct) ?? 0;
        var gifts = await db.GiftVouchers.AsNoTracking().Where(g => g.OwnerUserId == r.UserId).GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Balance = g.Sum(v => v.Balance) }).FirstOrDefaultAsync(ct);
        var wishlist = await db.Wishlists.CountAsync(w => w.UserId == r.UserId, ct);
        var follows = await db.ShopFollowers.CountAsync(f => f.UserId == r.UserId, ct);
        return new CustomerDetailDto(x.u.Id, x.u.FullName, x.u.Phone, x.u.Email, x.u.Gender, x.u.DateOfBirth, x.m.MemberCode, union, x.m.ProvinceCode,
            x.m.Verification, x.m.IsUnionOfficer, x.u.Status, x.u.CreatedAt, x.u.LastLoginAt, c?.Source ?? CustomerSource.Market, c?.StatusId, c?.TierId,
            tierName, c?.TierSince, c?.TotalSpend ?? 0, c?.OrderCount ?? 0, c?.LastOrderAt, c?.RankedAt, c?.Note, c?.Tags ?? [],
            Math.Max(0, lifetime.Paid), lifetime.Count, cancelled, useCount, saved, gifts?.Count ?? 0, gifts?.Balance ?? 0, wishlist, follows);
    }
}

public record CustomerOrdersQuery(Guid UserId, OrderStatus? Status, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<CustomerOrderDto>>, IPagedRequest;

public sealed class CustomerOrdersValidator : AbstractValidator<CustomerOrdersQuery>
{
    public CustomerOrdersValidator() => this.ApplyPagingRules();
}

/// <summary>UC60 Xem lịch sử mua hàng.</summary>
public sealed class CustomerOrdersHandler(IApplicationDbContext db) : IRequestHandler<CustomerOrdersQuery, PagedResult<CustomerOrderDto>>
{
    public async Task<PagedResult<CustomerOrderDto>> Handle(CustomerOrdersQuery r, CancellationToken ct)
    {
        if (!await db.MemberProfiles.AnyAsync(m => m.UserId == r.UserId, ct)) throw new NotFoundException("Không tìm thấy khách hàng.");
        var q = db.Orders.AsNoTracking().Where(o => o.BuyerId == r.UserId);
        if (r.Status is { } s) q = q.Where(o => o.Status == s);
        return await q.OrderByDescending(o => o.CreatedAt).ThenBy(o => o.Id).ToPagedResultAsync(o => new CustomerOrderDto(o.Id, o.Code, o.ShopId,
            db.Shops.IgnoreQueryFilters().Where(sh => sh.Id == o.ShopId).Select(sh => sh.Name).FirstOrDefault() ?? "", o.Status, o.GrandTotal, o.CreatedAt), r, ct);
    }
}

public record CustomerVouchersQuery(Guid UserId, int Page = 1, int PageSize = PagingLimits.DefaultPageSize)
    : IRequest<PagedResult<CustomerVoucherUseDto>>, IPagedRequest;

public sealed class CustomerVouchersValidator : AbstractValidator<CustomerVouchersQuery>
{
    public CustomerVouchersValidator() => this.ApplyPagingRules();
}

/// <summary>UC60 Xem voucher khách hàng đã sử dụng.</summary>
public sealed class CustomerVouchersHandler(IApplicationDbContext db) : IRequestHandler<CustomerVouchersQuery, PagedResult<CustomerVoucherUseDto>>
{
    public async Task<PagedResult<CustomerVoucherUseDto>> Handle(CustomerVouchersQuery r, CancellationToken ct)
    {
        if (!await db.MemberProfiles.AnyAsync(m => m.UserId == r.UserId, ct)) throw new NotFoundException("Không tìm thấy khách hàng.");
        return await db.VoucherUsages.AsNoTracking().Where(u => u.UserId == r.UserId).OrderByDescending(u => u.UsedAt).ThenBy(u => u.Id)
            .ToPagedResultAsync(u => new CustomerVoucherUseDto(u.VoucherId,
                db.Vouchers.IgnoreQueryFilters().Where(v => v.Id == u.VoucherId).Select(v => v.Code).FirstOrDefault() ?? "",
                db.Vouchers.IgnoreQueryFilters().Where(v => v.Id == u.VoucherId).Select(v => v.Name).FirstOrDefault() ?? "",
                u.OrderId, db.Orders.Where(o => o.Id == u.OrderId).Select(o => o.Code).FirstOrDefault(), u.Amount, u.UsedAt, u.RevertedAt != null), r, ct);
    }
}

public record UpdateCustomerCommand(Guid UserId, Guid? StatusId, string? Note, IReadOnlyList<string>? Tags) : IRequest<Unit>;

public sealed class UpdateCustomerValidator : AbstractValidator<UpdateCustomerCommand>
{
    public UpdateCustomerValidator()
    {
        RuleFor(x => x.Note).MaximumLength(CustomerProfile.NoteMax);
        RuleFor(x => x.Tags).Must(t => t is null || t.Count <= 20 && t.All(s => s.Length <= 50)).WithMessage("Tối đa 20 thẻ, mỗi thẻ 50 ký tự.");
    }
}

internal static class CustomerProfiles
{
    public static async Task<CustomerProfile> GetOrCreateAsync(IApplicationDbContext db, Guid userId, CustomerSource source, DateTimeOffset now,
        CancellationToken ct)
    {
        var profile = await db.CustomerProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct)
                      ?? db.CustomerProfiles.Local.FirstOrDefault(p => p.UserId == userId);
        if (profile is not null) return profile;
        profile = new CustomerProfile(userId, source, now);
        db.CustomerProfiles.Add(profile);
        return profile;
    }

    public static async Task RequireStatusAsync(IApplicationDbContext db, Guid? statusId, CancellationToken ct)
    {
        if (statusId is { } id && !await db.CustomerStatuses.AnyAsync(s => s.Id == id && s.IsActive, ct))
            throw new BusinessRuleException("Trạng thái khách hàng không tồn tại hoặc đã ngừng dùng.");
    }
}

public sealed class UpdateCustomerHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<UpdateCustomerCommand, Unit>
{
    public async Task<Unit> Handle(UpdateCustomerCommand r, CancellationToken ct)
    {
        if (!await db.MemberProfiles.AnyAsync(m => m.UserId == r.UserId, ct)) throw new NotFoundException("Không tìm thấy khách hàng.");
        var profile = await CustomerProfiles.GetOrCreateAsync(db, r.UserId, CustomerSource.Market, clock.UtcNow, ct);
        if (profile.StatusId != r.StatusId)
        {
            await CustomerProfiles.RequireStatusAsync(db, r.StatusId, ct);
            profile.SetStatus(r.StatusId, clock.UtcNow);
        }
        profile.Annotate(r.Note, r.Tags ?? [], clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record CreateCustomerCommand(string FullName, string Phone, string? Email, Gender? Gender, DateOnly? DateOfBirth, Guid? UnionOrganizationId,
    string? ProvinceCode, Guid? StatusId, string? Note, IReadOnlyList<string>? Tags) : IRequest<Guid>;

public sealed class CreateCustomerValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().WithMessage("Vui lòng nhập họ tên.").MaximumLength(100);
        RuleFor(x => x.Phone).Must(p => Identifiers.NormalisePhone(p) is not null).WithMessage("Số điện thoại không hợp lệ.");
        RuleFor(x => x.Email).Must(e => e is null || Identifiers.NormaliseEmail(e) is not null).WithMessage("Email không hợp lệ.");
        RuleFor(x => x.Note).MaximumLength(CustomerProfile.NoteMax);
    }
}

/// <summary>
/// UC60 Thêm mới khách hàng: an account waiting for activation (spec 8 — no password; the member activates it with an SMS
/// code, UC40) plus its member and CRM profiles.
/// </summary>
public sealed class CreateCustomerHandler(IApplicationDbContext db, IClock clock) : IRequestHandler<CreateCustomerCommand, Guid>
{
    public async Task<Guid> Handle(CreateCustomerCommand r, CancellationToken ct)
    {
        var user = await CustomerWriter.CreateAsync(db, r.FullName, r.Phone, r.Email, r.Gender, r.DateOfBirth, r.UnionOrganizationId, r.ProvinceCode,
            CustomerSource.Manual, clock.UtcNow, ct);
        var profile = await CustomerProfiles.GetOrCreateAsync(db, user.Id, CustomerSource.Manual, clock.UtcNow, ct);
        await CustomerProfiles.RequireStatusAsync(db, r.StatusId, ct);
        profile.SetStatus(r.StatusId, clock.UtcNow);
        profile.Annotate(r.Note, r.Tags ?? [], clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return user.Id;
    }
}

internal static class CustomerWriter
{
    public static async Task<User> CreateAsync(IApplicationDbContext db, string fullName, string rawPhone, string? rawEmail, Gender? gender,
        DateOnly? dob, Guid? unionId, string? provinceCode, CustomerSource source, DateTimeOffset now, CancellationToken ct)
    {
        var phone = Identifiers.NormalisePhone(rawPhone) ?? throw new BusinessRuleException("Số điện thoại không hợp lệ.");
        var email = rawEmail is null ? null : Identifiers.NormaliseEmail(rawEmail);
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Phone == phone, ct))
            throw new ConflictException("Số điện thoại đã có tài khoản.", "PHONE_TAKEN");
        if (email is not null && await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email, ct))
            throw new ConflictException("Email đã có tài khoản.", "EMAIL_TAKEN");
        if (unionId is { } u0 && !await db.UnionOrganizations.AnyAsync(o => o.Id == u0 && o.IsActive, ct))
            throw new BusinessRuleException("Đơn vị công đoàn không tồn tại.");
        var user = User.Import(phone, email, fullName, gender, dob);
        db.Users.Add(user);
        var member = new MemberProfile(user.Id, MemberSource.Imported);
        member.SetUnion(unionId, provinceCode, null);
        db.MemberProfiles.Add(member);
        return user;
    }
}

public static class CustomerColumns
{
    public const string FullName = "Họ tên*";
    public const string Phone = "Số điện thoại*";
    public const string Email = "Email";
    public const string Status = "Mã trạng thái";
    public const string Tags = "Thẻ";
    public const string Note = "Ghi chú";
    public const int FirstDataRow = 3;
    public const int MaxRows = 5000;
}

public record CustomerTemplateQuery : IRequest<byte[]>;

public sealed class CustomerTemplateHandler(IApplicationDbContext db, IProductSheets sheets) : IRequestHandler<CustomerTemplateQuery, byte[]>
{
    public async Task<byte[]> Handle(CustomerTemplateQuery request, CancellationToken ct)
    {
        var statuses = await db.CustomerStatuses.Where(s => s.IsActive).OrderBy(s => s.SortOrder).Select(s => s.Code).ToListAsync(ct);
        List<TemplateColumn> columns =
        [
            new(CustomerColumns.FullName, true, null, null),
            new(CustomerColumns.Phone, true, "Số di động 10 số; trùng tài khoản có sẵn = cập nhật trạng thái / thẻ / ghi chú", null),
            new(CustomerColumns.Email, false, null, null),
            new(CustomerColumns.Status, false, null, statuses),
            new(CustomerColumns.Tags, false, "Cách nhau bởi dấu phẩy", null),
            new(CustomerColumns.Note, false, null, null),
        ];
        return sheets.ImportTemplate("Khách hàng CRM", columns, new Dictionary<string, string> { ["kind"] = "crm-customers" },
            [$"Tối đa {CustomerColumns.MaxRows} dòng mỗi lần.", "Số điện thoại chưa có tài khoản: tạo tài khoản chờ kích hoạt (đoàn viên kích hoạt bằng mã SMS)."]);
    }
}

public record CustomerImportError(int Row, string Column, string Message);

public record CustomerImportResult(int Total, int Created, int Updated, IReadOnlyList<CustomerImportError> Errors);

public record ImportCustomersCommand(byte[] File) : IRequest<CustomerImportResult>;

/// <summary>UC60 Import Excel: a known phone updates the customer's CRM fields; a new phone creates an account waiting for activation.</summary>
public sealed class ImportCustomersHandler(IApplicationDbContext db, IProductSheets sheets, IClock clock) : IRequestHandler<ImportCustomersCommand, CustomerImportResult>
{
    public async Task<CustomerImportResult> Handle(ImportCustomersCommand request, CancellationToken ct)
    {
        var content = sheets.Read(request.File, CustomerColumns.FirstDataRow);
        if (content.Rows.Count == 0) throw new BusinessRuleException("Tệp không có dòng dữ liệu nào.");
        if (content.Rows.Count > CustomerColumns.MaxRows) throw new BusinessRuleException($"Tối đa {CustomerColumns.MaxRows} dòng mỗi lần.");
        var statuses = await db.CustomerStatuses.Where(s => s.IsActive).ToDictionaryAsync(s => s.Code, s => s.Id, StringComparer.OrdinalIgnoreCase, ct);
        var errors = new List<CustomerImportError>();
        var seen = new HashSet<string>();
        int created = 0, updated = 0;
        var now = clock.UtcNow;
        foreach (var row in content.Rows)
        {
            string? Cell(string c) => row.Cells.GetValueOrDefault(c) is { } v && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
            var rowErrors = new List<CustomerImportError>();
            var name = Cell(CustomerColumns.FullName);
            if (name is null || name.Length > 100) rowErrors.Add(new(row.Row, CustomerColumns.FullName, "Họ tên bắt buộc, tối đa 100 ký tự."));
            var phone = Identifiers.NormalisePhone(Cell(CustomerColumns.Phone));
            if (phone is null) rowErrors.Add(new(row.Row, CustomerColumns.Phone, "Số điện thoại không hợp lệ."));
            else if (!seen.Add(phone)) rowErrors.Add(new(row.Row, CustomerColumns.Phone, "Số điện thoại bị trùng trong tệp."));
            var emailText = Cell(CustomerColumns.Email);
            var email = emailText is null ? null : Identifiers.NormaliseEmail(emailText);
            if (emailText is not null && email is null) rowErrors.Add(new(row.Row, CustomerColumns.Email, "Email không hợp lệ."));
            Guid? statusId = null;
            if (Cell(CustomerColumns.Status) is { } sc)
            {
                if (statuses.TryGetValue(sc, out var sid)) statusId = sid;
                else rowErrors.Add(new(row.Row, CustomerColumns.Status, $"Không có trạng thái mã \"{sc}\"."));
            }
            var note = Cell(CustomerColumns.Note);
            if (note is { Length: > CustomerProfile.NoteMax }) rowErrors.Add(new(row.Row, CustomerColumns.Note, "Ghi chú quá dài."));
            var tags = Cell(CustomerColumns.Tags)?.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
            if (rowErrors.Count > 0)
            {
                errors.AddRange(rowErrors);
                continue;
            }
            try
            {
                var userId = await db.Users.Where(u => u.Phone == phone && u.Status != UserStatus.Deleted).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct);
                if (userId is { } existing && !await db.MemberProfiles.AnyAsync(m => m.UserId == existing, ct))
                {
                    errors.Add(new(row.Row, CustomerColumns.Phone, "Số điện thoại thuộc một tài khoản không phải đoàn viên."));
                    continue;
                }
                var isNew = userId is null;
                var id = userId ?? (await CustomerWriter.CreateAsync(db, name!, phone!, email, null, null, null, null, CustomerSource.Imported, now, ct)).Id;
                var profile = await CustomerProfiles.GetOrCreateAsync(db, id, isNew ? CustomerSource.Imported : CustomerSource.Market, now, ct);
                if (statusId is not null) profile.SetStatus(statusId, now);
                if (note is not null || tags.Length > 0) profile.Annotate(note ?? profile.Note, profile.Tags.Concat(tags), now);
                await db.SaveChangesAsync(ct);
                if (isNew) created++; else updated++;
            }
            catch (Exception e) when (e is ConflictException or BusinessRuleException)
            {
                errors.Add(new(row.Row, CustomerColumns.Phone, e.Message));
                db.ClearTracking();
            }
        }
        return new CustomerImportResult(content.Rows.Count, created, updated, errors);
    }
}

/// <summary>
/// UC62 job đêm: recomputes every buyer's spending (same rule as <see cref="Membership"/>) and completed orders over
/// MEMBER.WINDOW_DAYS, and places each member in the most demanding tier they meet. Members with no order in the window and
/// no profile are skipped (nothing to rank).
/// </summary>
// TODO-CONFIRM: Q28 — tier window (MEMBER.WINDOW_DAYS) and "spend AND orders" rule
public sealed class CustomerRankingService(IApplicationDbContext db, ISystemParameters parameters, IClock clock)
{
    public record Result(int Ranked, int TierChanged);

    public async Task<Result> RunAsync(CancellationToken ct)
    {
        var now = clock.UtcNow;
        var days = (int)await parameters.GetIntAsync(ParameterKeys.MemberWindowDays, ct);
        var since = now.AddDays(-days);
        var tiers = await db.CustomerTiers.AsNoTracking().Where(t => t.IsActive).ToListAsync(ct);
        var spend = await Membership.SpendByBuyerAsync(db, since, ct);
        var orders = await db.Orders.AsNoTracking().Where(o => o.Status == OrderStatus.Completed && o.CompletedAt >= since)
            .GroupBy(o => o.BuyerId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var lastOrder = await db.Orders.AsNoTracking().Where(o => o.Status != OrderStatus.PendingPayment)
            .GroupBy(o => o.BuyerId).Select(g => new { g.Key, Last = g.Max(o => o.CreatedAt) }).ToDictionaryAsync(x => x.Key, x => x.Last, ct);
        var members = await db.MemberProfiles.AsNoTracking().Select(m => m.UserId).ToListAsync(ct);
        var withProfile = (await db.CustomerProfiles.AsNoTracking().Select(p => p.UserId).ToListAsync(ct)).ToHashSet();
        int ranked = 0, changed = 0;
        foreach (var batch in members.Where(id => withProfile.Contains(id) || orders.ContainsKey(id) || lastOrder.ContainsKey(id)).Chunk(1000))
        {
            var profiles = await db.CustomerProfiles.Where(p => batch.Contains(p.UserId)).ToDictionaryAsync(p => p.UserId, ct);
            foreach (var userId in batch)
            {
                if (!profiles.TryGetValue(userId, out var profile))
                {
                    profile = new CustomerProfile(userId, CustomerSource.Market, now);
                    db.CustomerProfiles.Add(profile);
                }
                var s = spend.GetValueOrDefault(userId);
                var n = orders.GetValueOrDefault(userId);
                var tier = CustomerTier.For(tiers, s, n);
                if (profile.Rank(s, n, lastOrder.TryGetValue(userId, out var last) ? last : null, tier?.Id, now)) changed++;
                ranked++;
            }
            await db.SaveChangesAsync(ct);
            db.ClearTracking();
        }
        return new Result(ranked, changed);
    }
}

public record RankCustomersCommand : IRequest<CustomerRankingService.Result>;

public sealed class RankCustomersHandler(CustomerRankingService service) : IRequestHandler<RankCustomersCommand, CustomerRankingService.Result>
{
    public Task<CustomerRankingService.Result> Handle(RankCustomersCommand request, CancellationToken ct) => service.RunAsync(ct);
}
