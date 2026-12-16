using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Seller;
using ShopHub.Application.Identity;
using ShopHub.Application.Security;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Iam;
using ShopHub.Domain.Shops;

namespace ShopHub.Application.Features.Admin;

// ---------- UC04: the operator creates a shop, its owner account comes with it ----------

public record CreateShopByAdminCommand(
    string Name, ShopType Type, string? Description, string OwnerFullName, string? OwnerPhone, string? OwnerEmail,
    string LegalName, string? TaxCode, WarehouseInput Warehouse) : IRequest<CreateShopByAdminResult>;

/// <summary>TemporaryPassword is null when the owner already had an account (it is linked, its password untouched).</summary>
public record CreateShopByAdminResult(Guid ShopId, Guid OwnerId, bool NewAccount, string? TemporaryPassword, string? SentTo);

public sealed class CreateShopByAdminValidator : AbstractValidator<CreateShopByAdminCommand>
{
    public CreateShopByAdminValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Vui lòng nhập tên cửa hàng.").MaximumLength(60).WithMessage("Tên cửa hàng tối đa 60 ký tự.");
        RuleFor(x => x.Description).MaximumLength(3000);
        RuleFor(x => x.OwnerFullName).NotEmpty().WithMessage("Vui lòng nhập họ tên chủ cửa hàng.").MaximumLength(100);
        RuleFor(x => x).Must(x => !string.IsNullOrWhiteSpace(x.OwnerPhone) || !string.IsNullOrWhiteSpace(x.OwnerEmail))
            .WithName("ownerPhone").WithMessage("Cần ít nhất số điện thoại hoặc email của chủ cửa hàng.");
        RuleFor(x => x.OwnerPhone).Must(p => Identifiers.NormalisePhone(p) is not null).When(x => !string.IsNullOrWhiteSpace(x.OwnerPhone))
            .WithMessage("Số điện thoại không hợp lệ.");
        RuleFor(x => x.OwnerEmail).Must(e => Identifiers.NormaliseEmail(e) is not null).When(x => !string.IsNullOrWhiteSpace(x.OwnerEmail))
            .WithMessage("Email không hợp lệ.");
        RuleFor(x => x.LegalName).NotEmpty().WithMessage("Vui lòng nhập tên pháp lý (tên doanh nghiệp / hộ kinh doanh).").MaximumLength(200);
        RuleFor(x => x.TaxCode).Must(t => System.Text.RegularExpressions.Regex.IsMatch(t!.Trim(), @"^\d{10}(-\d{3})?$"))
            .When(x => !string.IsNullOrWhiteSpace(x.TaxCode)).WithMessage("Mã số thuế gồm 10 số hoặc 10 số + \"-\" + 3 số.");
        RuleFor(x => x.TaxCode).NotEmpty().When(x => x.Type != ShopType.Personal).WithMessage("Doanh nghiệp cần mã số thuế.");
        RuleFor(x => x.Warehouse).NotNull().WithMessage("Vui lòng nhập địa chỉ kho / cửa hàng chính.");
        RuleFor(x => x.Warehouse.ContactName).NotEmpty().When(x => x.Warehouse is not null).WithMessage("Vui lòng nhập người liên hệ.");
        RuleFor(x => x.Warehouse.Phone).Must(p => Identifiers.NormalisePhone(p) is not null).When(x => x.Warehouse is not null)
            .WithMessage("Số điện thoại kho không hợp lệ.");
        RuleFor(x => x.Warehouse.Street).NotEmpty().MaximumLength(200).When(x => x.Warehouse is not null).WithMessage("Vui lòng nhập địa chỉ chi tiết.");
    }
}

/// <summary>
/// The shop starts approved (the operator checked it); its KYC carries the legal name and tax code typed here, the
/// documents are uploaded later from the seller channel. A new owner account gets a temporary password that must be
/// changed at the first sign-in, sent by e-mail (preferred) or SMS.
/// </summary>
public sealed class CreateShopByAdminHandler(
    IApplicationDbContext db, ICurrentUser currentUser, IPasswordHasher hasher, ISystemParameters parameters, IOutbox outbox,
    IOutboxSignal outboxSignal, SecurityAudit audit, IClock clock)
    : IRequestHandler<CreateShopByAdminCommand, CreateShopByAdminResult>
{
    public async Task<CreateShopByAdminResult> Handle(CreateShopByAdminCommand request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        var slug = Slug.From(name);
        var taxCode = string.IsNullOrWhiteSpace(request.TaxCode) ? null : request.TaxCode.Trim();
        await using var tx = await db.BeginTransactionAsync(ct);
        await ShopRules.LockIdentityAsync(db, slug, taxCode, ct); // L304
        if (await ShopRules.NameTakenAsync(db, null, name, slug, ct))
            throw new ConflictException("Đã có cửa hàng cùng tên.", "SHOP_NAME_TAKEN");
        if (taxCode is not null && await db.ShopKycs.AnyAsync(k => k.TaxCode == taxCode, ct))
            throw new ConflictException("Mã số thuế đã được đăng ký cho cửa hàng khác.", "TAX_CODE_TAKEN");
        await ShopRules.EnsureWarehouseAsync(db, request.Warehouse, ct);

        var now = clock.UtcNow;
        var phone = Identifiers.NormalisePhone(request.OwnerPhone);
        var email = Identifiers.NormaliseEmail(request.OwnerEmail);
        var byPhone = phone is null ? null : await db.Users.FirstOrDefaultAsync(u => u.Phone == phone, ct);
        var byEmail = email is null ? null : await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        if (byPhone is not null && byEmail is not null && byPhone.Id != byEmail.Id)
            throw new ConflictException("Số điện thoại và email thuộc hai tài khoản khác nhau.", "OWNER_AMBIGUOUS");
        var owner = byPhone ?? byEmail;
        string? temporary = null;
        if (owner is null)
        {
            temporary = TemporaryPasswords.New();
            owner = User.Register(phone, email, hasher.Hash(temporary), request.OwnerFullName.Trim(), now);
            owner.RequirePasswordChange();
            db.Users.Add(owner);
        }

        var shop = new Shop(owner.Id, name, slug, request.Type);
        shop.UpdateProfile(request.Description ?? string.Empty, null, null);
        shop.Approve(now);
        db.Shops.Add(shop);
        db.ShopStaff.Add(new ShopStaff(shop.Id, owner.Id, ShopStaffRole.Owner, ShopPermissions.All));

        var w = request.Warehouse;
        var warehouse = new ShopWarehouse(shop.Id);
        warehouse.Update("Cửa hàng chính", w.ContactName.Trim(), Identifiers.NormalisePhone(w.Phone)!, w.ProvinceCode, w.WardCode, w.Street.Trim(),
            isPickupDefault: true, isReturnDefault: true);
        db.ShopWarehouses.Add(warehouse);
        foreach (var code in await db.Carriers.AsNoTracking().Where(c => c.IsActive).Select(c => c.Code).ToListAsync(ct))
            db.ShopShippingChannels.Add(new ShopShippingChannel(shop.Id, code, true, codEnabled: true));

        var kyc = new ShopKyc(shop.Id);
        kyc.RecordByOperator(request.LegalName, taxCode, currentUser.UserId ?? Guid.Empty, now);
        db.ShopKycs.Add(kyc);

        string? sentTo = null;
        if (temporary is not null)
            sentTo = await CredentialNotice.EnqueueAsync(outbox, parameters, owner.FullName, email, phone, email ?? phone!, temporary,
                "Tài khoản người bán", ct);
        outbox.Enqueue(OutboxTypes.ShopEvent, new ShopEventPayload(shop.Id, "APPROVE", null));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        outboxSignal.Kick();
        await audit.RecordAsync(SecurityAuditActions.ShopCreated, owner.Id,
            new { by = currentUser.UserId, shopId = shop.Id, newAccount = temporary is not null }, ct);
        return new CreateShopByAdminResult(shop.Id, owner.Id, temporary is not null, temporary, sentTo);
    }
}

// ---------- UC04: edit / delete a shop ----------

public record UpdateShopByAdminCommand(Guid ShopId, string Name, string? Description, string LegalName, string? TaxCode) : IRequest<Unit>;

public sealed class UpdateShopByAdminValidator : AbstractValidator<UpdateShopByAdminCommand>
{
    public UpdateShopByAdminValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Vui lòng nhập tên cửa hàng.")
            .Must(n => n.Trim().Length is >= 3 and <= 50).WithMessage("Tên cửa hàng phải có từ 3 đến 50 ký tự.");
        RuleFor(x => x.Description).MaximumLength(3000).WithMessage("Mô tả tối đa 3.000 ký tự.");
        RuleFor(x => x.LegalName).NotEmpty().WithMessage("Vui lòng nhập tên pháp lý (tên doanh nghiệp / hộ kinh doanh).").MaximumLength(200);
        RuleFor(x => x.TaxCode).Must(t => System.Text.RegularExpressions.Regex.IsMatch(t!.Trim(), @"^\d{10}(-\d{3})?$"))
            .When(x => !string.IsNullOrWhiteSpace(x.TaxCode)).WithMessage("Mã số thuế gồm 10 số hoặc 10 số + \"-\" + 3 số.");
    }
}

/// <summary>
/// UC04 "Sửa": the operator corrects the shop's name, description and business identity (tên pháp lý, MST). Name and tax
/// code stay unique; renaming moves the shop URL and refreshes the search documents of its products.
/// </summary>
public sealed class UpdateShopByAdminHandler(IApplicationDbContext db, ICurrentUser currentUser, SecurityAudit audit)
    : IRequestHandler<UpdateShopByAdminCommand, Unit>
{
    public async Task<Unit> Handle(UpdateShopByAdminCommand request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        var slug = Slug.From(name);
        var taxCode = string.IsNullOrWhiteSpace(request.TaxCode) ? null : request.TaxCode.Trim();
        await using var tx = await db.BeginTransactionAsync(ct);
        await ShopRules.LockIdentityAsync(db, slug, taxCode, ct); // L304
        var shop = await db.Shops.FirstOrDefaultAsync(s => s.Id == request.ShopId, ct) ?? throw new NotFoundException("Không tìm thấy cửa hàng.");
        var renamed = shop.Name != name;
        if (renamed && await ShopRules.NameTakenAsync(db, shop.Id, name, slug, ct))
            throw new ConflictException("Đã có cửa hàng cùng tên.", "SHOP_NAME_TAKEN");
        if (taxCode is not null && await db.ShopKycs.AnyAsync(k => k.ShopId != shop.Id && k.TaxCode == taxCode, ct))
            throw new ConflictException("Mã số thuế đã được đăng ký cho cửa hàng khác.", "TAX_CODE_TAKEN");

        if (renamed) shop.Rename(name, slug);
        shop.UpdateProfile(request.Description ?? string.Empty, shop.LogoUrl, shop.CoverUrl);
        var kyc = await db.ShopKycs.FirstOrDefaultAsync(k => k.ShopId == shop.Id, ct);
        if (kyc is null)
        {
            kyc = new ShopKyc(shop.Id);
            db.ShopKycs.Add(kyc);
        }
        kyc.CorrectIdentity(request.LegalName, taxCode);
        // Search documents carry the shop name: the shop row changes, so the save re-syncs all its products (SearchSyncInterceptor
        // → SyncShopAsync). L300: a second, capped list of the first 10,000 products was sent on top.
        try
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("Cửa hàng vừa được cập nhật ở nơi khác. Vui lòng tải lại.", "STALE_VERSION");
        }
        await audit.RecordAsync(SecurityAuditActions.ShopUpdated, shop.OwnerId, new { by = currentUser.UserId, shopId = shop.Id, renamed }, ct);
        return Unit.Value;
    }
}

public record DeleteShopByAdminCommand(Guid ShopId) : IRequest<Unit>;

/// <summary>
/// UC04 "Xoá" (spec 4: soft delete, refused once business exists): only a shop with no order and no stock / cash document
/// can be deleted — one that traded must be locked instead, its books stay. The shop, its products, staff seats and
/// linked-shop membership go; the owner's own account stays (it may also be a buyer).
/// </summary>
public sealed class DeleteShopByAdminHandler(IApplicationDbContext db, IOutbox outbox, ICurrentUser currentUser, SecurityAudit audit, IClock clock)
    : IRequestHandler<DeleteShopByAdminCommand, Unit>
{
    public async Task<Unit> Handle(DeleteShopByAdminCommand request, CancellationToken ct)
    {
        var shop = await db.Shops.FirstOrDefaultAsync(s => s.Id == request.ShopId, ct) ?? throw new NotFoundException("Không tìm thấy cửa hàng.");
        var orders = await db.Orders.IgnoreQueryFilters().CountAsync(o => o.ShopId == shop.Id, ct);
        if (orders > 0)
            throw new ConflictException($"Cửa hàng đã có {orders} đơn hàng nên không xoá được. Hãy dùng \"Khoá shop\" để ngừng hoạt động.", "SHOP_HAS_ORDERS");
        if (await db.StockDocuments.IgnoreQueryFilters().AnyAsync(d => d.ShopId == shop.Id, ct)
            || await db.CashVouchers.IgnoreQueryFilters().AnyAsync(v => v.ShopId == shop.Id, ct))
            throw new ConflictException("Cửa hàng đã có phiếu kho / phiếu thu chi nên không xoá được. Hãy dùng \"Khoá shop\" để ngừng hoạt động.",
                "SHOP_HAS_BOOKS");

        var now = clock.UtcNow;
        await using var tx = await db.BeginTransactionAsync(ct);
        shop.MarkDeleted(now);
        var products = await db.Products.Where(p => p.ShopId == shop.Id).ToListAsync(ct);
        foreach (var p in products.Where(p => p.Status != Domain.Catalog.ProductStatus.Banned)) p.MarkDeleted(now);
        await db.ShopStaff.Where(s => s.ShopId == shop.Id && s.DeletedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.DeletedAt, now), ct);
        await db.ShopLinkMembers.Where(m => m.ShopId == shop.Id).ExecuteDeleteAsync(ct);
        if (products.Count > 0) outbox.Enqueue(OutboxTypes.SearchSyncProducts, new SearchSyncProductsPayload(products.Select(p => p.Id).ToList()));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await audit.RecordAsync(SecurityAuditActions.ShopDeleted, shop.OwnerId, new { by = currentUser.UserId, shopId = shop.Id, products = products.Count }, ct);
        return Unit.Value;
    }
}

// ---------- UC04: branches and staff of a shop ----------

public record ShopBranchDto(Guid Id, string Name, string ContactName, string Phone, string Address, bool IsPickupDefault, DateTimeOffset CreatedAt);

public record ListShopBranchesQuery(Guid ShopId) : IRequest<IReadOnlyList<ShopBranchDto>>;

public sealed class ListShopBranchesHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<ListShopBranchesQuery, IReadOnlyList<ShopBranchDto>>
{
    public async Task<IReadOnlyList<ShopBranchDto>> Handle(ListShopBranchesQuery request, CancellationToken ct)
    {
        if (!await db.Shops.AnyAsync(s => s.Id == request.ShopId, ct)) throw new NotFoundException("Không tìm thấy cửa hàng.");
        var rows = await db.ShopWarehouses.AsNoTracking().Where(w => w.ShopId == request.ShopId)
            .OrderByDescending(w => w.IsPickupDefault).ThenBy(w => w.CreatedAt).ThenBy(w => w.Id).ToListAsync(ct);
        var codes = rows.SelectMany(w => new[] { w.WardCode, w.ProvinceCode }).OfType<string>().Distinct().ToList();
        var names = await db.AdminDivisions.AsNoTracking().Where(d => codes.Contains(d.Code)).ToDictionaryAsync(d => d.Code, d => d.Name, ct);
        return rows.Select(w => new ShopBranchDto(w.Id, w.Name, w.ContactName, currentUser.PhoneFor(w.Phone)!,
                string.Join(", ", new[] { w.Street }.Concat(new[] { w.WardCode, w.ProvinceCode }.OfType<string>().Select(c => names.GetValueOrDefault(c) ?? c))),
                w.IsPickupDefault, w.CreatedAt))
            .ToList();
    }
}

public record AddShopBranchCommand(Guid ShopId, string Name, WarehouseInput Address) : IRequest<Guid>;

public sealed class AddShopBranchValidator : AbstractValidator<AddShopBranchCommand>
{
    public AddShopBranchValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Vui lòng nhập tên chi nhánh.").MaximumLength(100);
        RuleFor(x => x.Address).NotNull();
        RuleFor(x => x.Address.ContactName).NotEmpty().When(x => x.Address is not null).WithMessage("Vui lòng nhập người quản lý.");
        RuleFor(x => x.Address.Phone).Must(p => Identifiers.NormalisePhone(p) is not null).When(x => x.Address is not null)
            .WithMessage("Số điện thoại không hợp lệ.");
        RuleFor(x => x.Address.Street).NotEmpty().MaximumLength(200).When(x => x.Address is not null).WithMessage("Vui lòng nhập địa chỉ chi tiết.");
    }
}

/// <summary>A branch is one more warehouse / outlet of the shop (it ships from there and holds its own shelves).</summary>
public sealed class AddShopBranchHandler(IApplicationDbContext db) : IRequestHandler<AddShopBranchCommand, Guid>
{
    public async Task<Guid> Handle(AddShopBranchCommand request, CancellationToken ct)
    {
        if (!await db.Shops.AnyAsync(s => s.Id == request.ShopId, ct)) throw new NotFoundException("Không tìm thấy cửa hàng.");
        await ShopRules.EnsureWarehouseAsync(db, request.Address, ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        await db.LockAsync($"shop:warehouses:{request.ShopId}", ct);
        var count = await db.ShopWarehouses.CountAsync(w => w.ShopId == request.ShopId, ct);
        if (count >= ShopLogisticsHandler.MaxWarehouses)
            throw new ConflictException($"Mỗi cửa hàng tối đa {ShopLogisticsHandler.MaxWarehouses} chi nhánh / kho.", "WAREHOUSE_LIMIT");
        var a = request.Address;
        var branch = new ShopWarehouse(request.ShopId);
        branch.Update(request.Name.Trim(), a.ContactName.Trim(), Identifiers.NormalisePhone(a.Phone)!, a.ProvinceCode, a.WardCode, a.Street.Trim(),
            isPickupDefault: count == 0, isReturnDefault: count == 0);
        db.ShopWarehouses.Add(branch);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return branch.Id;
    }
}

public record ShopStaffMemberDto(Guid UserId, string FullName, string? PhoneMasked, string? Email, ShopStaffRole Role,
    IReadOnlyList<string> Permissions, bool IsLocked, DateTimeOffset JoinedAt);

public record ListShopStaffForAdminQuery(Guid ShopId) : IRequest<IReadOnlyList<ShopStaffMemberDto>>;

public sealed class ListShopStaffForAdminHandler(IApplicationDbContext db) : IRequestHandler<ListShopStaffForAdminQuery, IReadOnlyList<ShopStaffMemberDto>>
{
    public async Task<IReadOnlyList<ShopStaffMemberDto>> Handle(ListShopStaffForAdminQuery request, CancellationToken ct)
    {
        if (!await db.Shops.AnyAsync(s => s.Id == request.ShopId, ct)) throw new NotFoundException("Không tìm thấy cửa hàng.");
        var rows = await (from s in db.ShopStaff.AsNoTracking()
                          join u in db.Users.IgnoreQueryFilters().AsNoTracking() on s.UserId equals u.Id
                          // A removed staff member stays out although the join switches every filter off (L255)
                          where s.ShopId == request.ShopId && s.DeletedAt == null
                          orderby s.Role, s.CreatedAt, s.Id
                          select new { s.UserId, u.FullName, u.Phone, u.Email, s.Role, s.Permissions, u.Status, s.CreatedAt })
            .ToListAsync(ct);
        return rows.Select(r => new ShopStaffMemberDto(r.UserId, r.FullName, r.Phone is null ? null : Identifiers.MaskPhone(r.Phone), r.Email,
            r.Role, r.Permissions, r.Status != UserStatus.Active, r.CreatedAt)).ToList();
    }
}

// ---------- UC04 / UC08: the operator reviews a shop's legal papers ----------

public record ListShopLegalDocumentsForAdminQuery(Guid ShopId) : IRequest<IReadOnlyList<LegalDocumentDto>>;

public sealed class ListShopLegalDocumentsForAdminHandler(IApplicationDbContext db, IObjectStorage storage)
    : IRequestHandler<ListShopLegalDocumentsForAdminQuery, IReadOnlyList<LegalDocumentDto>>
{
    public async Task<IReadOnlyList<LegalDocumentDto>> Handle(ListShopLegalDocumentsForAdminQuery request, CancellationToken ct)
    {
        if (!await db.Shops.AnyAsync(s => s.Id == request.ShopId, ct)) throw new NotFoundException("Không tìm thấy cửa hàng.");
        return await LegalDocumentFiles.ListAsync(db, storage, request.ShopId, ct);
    }
}

public record ReviewLegalDocumentCommand(Guid ShopId, Guid DocumentId, bool Approve, string? Reason) : IRequest<Unit>;

public sealed class ReviewLegalDocumentHandler(IApplicationDbContext db, ICurrentUser currentUser, IClock clock)
    : IRequestHandler<ReviewLegalDocumentCommand, Unit>
{
    public async Task<Unit> Handle(ReviewLegalDocumentCommand request, CancellationToken ct)
    {
        var doc = await db.ShopLegalDocuments.FirstOrDefaultAsync(d => d.Id == request.DocumentId && d.ShopId == request.ShopId, ct)
                  ?? throw new NotFoundException("Không tìm thấy giấy tờ.");
        if (doc.Status != LegalDocumentStatus.Pending) throw new ConflictException("Giấy tờ đã được xử lý.", "LEGAL_ALREADY_REVIEWED");
        doc.Review(request.Approve, request.Reason, currentUser.UserId ?? Guid.Empty, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

/// <summary>UC08 (Phase 17 item 5): an operator approves or rejects the legal name / tax code a shop asked to change to.</summary>
public record ReviewLegalIdentityChangeCommand(Guid ShopId, bool Approved, string? Reason) : IRequest<Unit>;

public sealed class ReviewLegalIdentityChangeValidator : AbstractValidator<ReviewLegalIdentityChangeCommand>
{
    public ReviewLegalIdentityChangeValidator() =>
        RuleFor(x => x.Reason).NotEmpty().When(x => !x.Approved).WithMessage("Vui lòng nhập lý do từ chối.").MaximumLength(500);
}

public sealed class ReviewLegalIdentityChangeHandler(IApplicationDbContext db) : IRequestHandler<ReviewLegalIdentityChangeCommand, Unit>
{
    public async Task<Unit> Handle(ReviewLegalIdentityChangeCommand request, CancellationToken ct)
    {
        await using var tx = await db.BeginTransactionAsync(ct);
        var kyc = await db.ShopKycs.FirstOrDefaultAsync(k => k.ShopId == request.ShopId, ct) ?? throw new NotFoundException("Không tìm thấy hồ sơ pháp lý.");
        if (!kyc.HasIdentityChange) throw new ConflictException("Cửa hàng không có yêu cầu đổi thông tin pháp lý đang chờ.", "NO_IDENTITY_CHANGE");
        if (request.Approved && kyc.PendingTaxCode is { } taxCode)
        {
            // Two shops asking for the same tax code: one approval at a time per code, then the check (Phase 17 item 5)
            await db.LockAsync($"tax-code:{taxCode}", ct);
            if (await db.ShopKycs.AnyAsync(k => k.ShopId != request.ShopId && k.TaxCode == taxCode, ct))
                throw new ConflictException("Mã số thuế đã được đăng ký cho cửa hàng khác.", "TAX_CODE_TAKEN");
        }
        kyc.ReviewIdentityChange(request.Approved, request.Reason?.Trim());
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Unit.Value;
    }
}
