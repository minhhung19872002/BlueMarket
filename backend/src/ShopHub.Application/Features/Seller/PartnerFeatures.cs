using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Identity;
using ShopHub.Application.Security;
using ShopHub.Domain.Common;
using ShopHub.Domain.Shops;

namespace ShopHub.Application.Features.Seller;

// UC10 Danh mục khách hàng / nhà cung cấp of a shop

public record PartnerRowDto(Guid Id, string Code, string Name, PartnerType Type, string? TaxCode, string? Phone, string? Email,
    string? ContactName, string? GroupName, long? DebtLimit, bool IsActive, int AddressCount, DateTimeOffset CreatedAt);

public record PartnerAddressDto(Guid Id, string Label, string? ContactName, string? Phone, string ProvinceCode, string? ProvinceName,
    string WardCode, string? WardName, string Street, bool IsDefault);

public record PartnerDetailDto(Guid Id, string Code, string Name, PartnerType Type, string? TaxCode, string? Phone, string? Email,
    string? ContactName, string? GroupName, long? DebtLimit, string? Note, bool IsActive, DateTimeOffset CreatedAt, DateTimeOffset? UpdatedAt,
    IReadOnlyList<PartnerAddressDto> Addresses);

public record PartnerInput(string? Code, string Name, PartnerType Type, string? TaxCode, string? Phone, string? Email, string? ContactName,
    string? GroupName, long? DebtLimit, string? Note, bool IsActive = true);

public record PartnerAddressInput(string? Label, string? ContactName, string? Phone, string ProvinceCode, string WardCode, string Street);

internal static class PartnerRules
{
    public const int MaxPerShop = 50_000;

    /// <summary>Supplier filter matches Both too; so does Customer.</summary>
    public static IQueryable<Partner> OfType(this IQueryable<Partner> q, PartnerType? type) => type switch
    {
        PartnerType.Customer => q.Where(p => p.Type == PartnerType.Customer || p.Type == PartnerType.Both),
        PartnerType.Supplier => q.Where(p => p.Type == PartnerType.Supplier || p.Type == PartnerType.Both),
        PartnerType.Both => q.Where(p => p.Type == PartnerType.Both),
        _ => q,
    };

    public static string Prefix(PartnerType type) => type == PartnerType.Supplier ? "NCC" : "KH";

    /// <summary>Next free code KH000123 / NCC000045 for the shop.</summary>
    public static async Task<string> NextCodeAsync(IApplicationDbContext db, Guid shopId, PartnerType type, CancellationToken ct)
    {
        var prefix = Prefix(type);
        var codes = await db.Partners.IgnoreQueryFilters().Where(p => p.ShopId == shopId && p.Code.StartsWith(prefix))
            .Select(p => p.Code).ToListAsync(ct);
        var max = codes.Select(c => int.TryParse(c[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .DefaultIfEmpty(0).Max();
        return $"{prefix}{max + 1:000000}";
    }

    public static async Task CheckDivisionsAsync(IApplicationDbContext db, string provinceCode, string wardCode, CancellationToken ct)
    {
        if (!await db.AdminDivisions.AnyAsync(d => d.Code == wardCode && d.ParentCode == provinceCode, ct))
            throw new ValidationException([new FluentValidation.Results.ValidationFailure("wardCode", "Xã/phường không thuộc tỉnh/thành đã chọn.")]);
    }

    public static void ApplyPartnerRules<T>(this AbstractValidator<T> v, Func<T, PartnerInput> input)
    {
        v.RuleFor(x => input(x).Name).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Vui lòng nhập tên.")
            .MaximumLength(Partner.MaxNameLength).WithMessage($"Tên tối đa {Partner.MaxNameLength} ký tự.");
        v.RuleFor(x => input(x).Code).MaximumLength(Partner.MaxCodeLength).WithMessage($"Mã tối đa {Partner.MaxCodeLength} ký tự.");
        v.RuleFor(x => input(x).TaxCode).Must(t => t is null || Regex.IsMatch(t.Trim(), @"^\d{10}(-\d{3})?$"))
            .WithMessage("Mã số thuế gồm 10 số hoặc 10 số-3 số.");
        v.RuleFor(x => input(x).Phone).Must(p => string.IsNullOrWhiteSpace(p) || Identifiers.NormalisePhone(p) is not null)
            .WithMessage("Số điện thoại không hợp lệ.");
        v.RuleFor(x => input(x).Email).Must(e => string.IsNullOrWhiteSpace(e) || Regex.IsMatch(e.Trim(), @"^[^@\s]+@[^@\s]+\.[^@\s]+$"))
            .WithMessage("Email không hợp lệ.");
        v.RuleFor(x => input(x).DebtLimit).Must(d => d is null or >= 0).WithMessage("Hạn mức công nợ không được âm.");
        v.RuleFor(x => input(x).Note).MaximumLength(1000).WithMessage("Ghi chú tối đa 1.000 ký tự.");
    }
}

// ---------- list / detail ----------

public record ListPartnersQuery(Guid ShopId, string? Keyword, PartnerType? Type, bool? IsActive, string? Group, int Page = 1,
    int PageSize = PagingLimits.DefaultPageSize, string? Sort = null) : IRequest<PagedResult<PartnerRowDto>>, IPagedRequest;

public sealed class ListPartnersValidator : AbstractValidator<ListPartnersQuery>
{
    public ListPartnersValidator() => this.ApplyPagingRules();
}

public sealed class ListPartnersHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<ListPartnersQuery, PagedResult<PartnerRowDto>>
{
    public async Task<PagedResult<PartnerRowDto>> Handle(ListPartnersQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.PartnerManage, ct);
        var query = Filter(db, request);
        IOrderedQueryable<Partner> sorted = request.Sort switch
        {
            "name" => query.OrderBy(p => p.Name),
            "-name" => query.OrderByDescending(p => p.Name),
            "code" => query.OrderBy(p => p.Code),
            "-code" => query.OrderByDescending(p => p.Code),
            "createdAt" => query.OrderBy(p => p.CreatedAt),
            _ => query.OrderByDescending(p => p.CreatedAt),
        };
        return await sorted.ThenBy(p => p.Id).ToPagedResultAsync(p => new PartnerRowDto(p.Id, p.Code, p.Name, p.Type, p.TaxCode, p.Phone, p.Email, p.ContactName,
            p.GroupName, p.DebtLimit, p.IsActive, p.Addresses.Count, p.CreatedAt), request, ct);
    }

    internal static IQueryable<Partner> Filter(IApplicationDbContext db, ListPartnersQuery request)
    {
        var query = db.Partners.AsNoTracking().Where(p => p.ShopId == request.ShopId).OfType(request.Type);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            // Accent-insensitive (unaccent) on name / code / phone / tax code / contact
            var k = request.Keyword.Trim().ToLower();
            query = query.Where(p => DbText.Unaccent(p.Name.ToLower()).Contains(DbText.Unaccent(k)) || p.Code.ToLower().Contains(k)
                                     || (p.Phone != null && p.Phone.Contains(k)) || (p.TaxCode != null && p.TaxCode.Contains(k))
                                     || (p.ContactName != null && DbText.Unaccent(p.ContactName.ToLower()).Contains(DbText.Unaccent(k))));
        }
        if (request.IsActive is { } active) query = query.Where(p => p.IsActive == active);
        if (!string.IsNullOrWhiteSpace(request.Group)) query = query.Where(p => p.GroupName == request.Group.Trim());
        return query;
    }
}

public record GetPartnerQuery(Guid ShopId, Guid Id) : IRequest<PartnerDetailDto>;

public sealed class GetPartnerHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<GetPartnerQuery, PartnerDetailDto>
{
    public async Task<PartnerDetailDto> Handle(GetPartnerQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.PartnerManage, ct);
        var p = await db.Partners.AsNoTracking().Include(x => x.Addresses)
                    .FirstOrDefaultAsync(x => x.Id == request.Id && x.ShopId == request.ShopId, ct)
                ?? throw new NotFoundException("Không tìm thấy đối tác.");
        var codes = p.Addresses.SelectMany(a => new[] { a.ProvinceCode, a.WardCode }).Distinct().ToList();
        var names = await db.AdminDivisions.AsNoTracking().Where(d => codes.Contains(d.Code)).ToDictionaryAsync(d => d.Code, d => d.Name, ct);
        return new PartnerDetailDto(p.Id, p.Code, p.Name, p.Type, p.TaxCode, p.Phone, p.Email, p.ContactName, p.GroupName, p.DebtLimit, p.Note,
            p.IsActive, p.CreatedAt, p.UpdatedAt,
            p.Addresses.OrderByDescending(a => a.IsDefault).ThenBy(a => a.CreatedAt).ThenBy(a => a.Id)
                .Select(a => new PartnerAddressDto(a.Id, a.Label, a.ContactName, a.Phone, a.ProvinceCode, names.GetValueOrDefault(a.ProvinceCode),
                    a.WardCode, names.GetValueOrDefault(a.WardCode), a.Street, a.IsDefault)).ToList());
    }
}

// ---------- save / status / delete ----------

public record SavePartnerCommand(Guid ShopId, Guid? Id, PartnerInput Partner) : IRequest<Guid>;

public sealed class SavePartnerValidator : AbstractValidator<SavePartnerCommand>
{
    public SavePartnerValidator()
    {
        RuleFor(x => x.Partner).NotNull().WithMessage("Thiếu dữ liệu.");
        When(x => x.Partner is not null, () => this.ApplyPartnerRules(x => x.Partner));
    }
}

public sealed class SavePartnerHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<SavePartnerCommand, Guid>
{
    public async Task<Guid> Handle(SavePartnerCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.PartnerManage, ct);
        var partner = await PartnerWriter.SaveAsync(db, request.ShopId, request.Id, request.Partner, ct);
        await db.SaveChangesAsync(ct);
        return partner.Id;
    }
}

internal static class PartnerWriter
{
    public static async Task<Partner> SaveAsync(IApplicationDbContext db, Guid shopId, Guid? id, PartnerInput input, CancellationToken ct)
    {
        var code = string.IsNullOrWhiteSpace(input.Code) ? null : input.Code.Trim().ToUpperInvariant();
        Partner? partner = null;
        if (id is { } existingId)
        {
            partner = await db.Partners.Include(p => p.Addresses).FirstOrDefaultAsync(p => p.Id == existingId && p.ShopId == shopId, ct)
                      ?? throw new NotFoundException("Không tìm thấy đối tác.");
            code ??= partner.Code;
        }
        else
        {
            if (await db.Partners.CountAsync(p => p.ShopId == shopId, ct) >= PartnerRules.MaxPerShop)
                throw new BusinessRuleException($"Mỗi shop tối đa {PartnerRules.MaxPerShop:N0} đối tác.");
            code ??= await PartnerRules.NextCodeAsync(db, shopId, input.Type, ct);
        }
        // Checked before anything is tracked, so a refused row leaves nothing behind for the next save
        if (await db.Partners.AnyAsync(p => p.ShopId == shopId && p.Id != id && p.Code == code, ct))
            throw new ConflictException($"Mã {code} đã được dùng cho đối tác khác.", "PARTNER_CODE_EXISTS");
        if (partner is null)
        {
            partner = new Partner(shopId);
            db.Partners.Add(partner);
        }
        partner.Update(code, input.Name, input.Type, input.TaxCode, Identifiers.NormalisePhone(input.Phone) ?? input.Phone, input.Email,
            input.ContactName, input.GroupName, input.DebtLimit, input.Note, input.IsActive);
        return partner;
    }
}

public record SetPartnersActiveCommand(Guid ShopId, IReadOnlyList<Guid> Ids, bool IsActive) : IRequest<int>;

public sealed class SetPartnersActiveHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<SetPartnersActiveCommand, int>
{
    public async Task<int> Handle(SetPartnersActiveCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.PartnerManage, ct);
        if (request.Ids.Count is 0 or > 500) throw new BusinessRuleException("Chọn từ 1 đến 500 đối tác.");
        var partners = await db.Partners.Where(p => p.ShopId == request.ShopId && request.Ids.Contains(p.Id)).ToListAsync(ct);
        foreach (var p in partners) p.SetActive(request.IsActive);
        await db.SaveChangesAsync(ct);
        return partners.Count;
    }
}

/// <summary>Soft delete. TODO-CONFIRM Q19: once phiếu nhập / xuất / thu / chi reference partners (Phase 4) a partner in use is refused.</summary>
public record DeletePartnersCommand(Guid ShopId, IReadOnlyList<Guid> Ids) : IRequest<int>;

public sealed class DeletePartnersHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<DeletePartnersCommand, int>
{
    public async Task<int> Handle(DeletePartnersCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.PartnerManage, ct);
        if (request.Ids.Count is 0 or > 500) throw new BusinessRuleException("Chọn từ 1 đến 500 đối tác.");
        var partners = await db.Partners.Where(p => p.ShopId == request.ShopId && request.Ids.Contains(p.Id)).ToListAsync(ct);
        // Q19: a partner on stock documents or cash vouchers stays (deactivate it instead)
        var used = await db.Partners.Where(p => request.Ids.Contains(p.Id)
                && (db.StockDocuments.Any(d => d.PartnerId == p.Id) || db.CashVouchers.Any(v => v.PartnerId == p.Id)))
            .Select(p => p.Code).ToListAsync(ct);
        if (used.Count > 0)
            throw new BusinessRuleException($"Đối tác đã phát sinh chứng từ, không xoá được ({string.Join(", ", used.Take(5))}). Hãy chuyển sang \"Ngừng hoạt động\".");
        foreach (var p in partners) p.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return partners.Count;
    }
}

// ---------- addresses ----------

public record SavePartnerAddressCommand(Guid ShopId, Guid PartnerId, Guid? AddressId, PartnerAddressInput Address) : IRequest<Guid>;

public sealed class SavePartnerAddressValidator : AbstractValidator<SavePartnerAddressCommand>
{
    public SavePartnerAddressValidator()
    {
        RuleFor(x => x.Address).NotNull().WithMessage("Thiếu dữ liệu.");
        When(x => x.Address is not null, () =>
        {
            RuleFor(x => x.Address.ProvinceCode).NotEmpty().WithMessage("Chọn tỉnh/thành.");
            RuleFor(x => x.Address.WardCode).NotEmpty().WithMessage("Chọn xã/phường.");
            RuleFor(x => x.Address.Street).Must(s => !string.IsNullOrWhiteSpace(s)).WithMessage("Nhập địa chỉ chi tiết.")
                .MaximumLength(255).WithMessage("Địa chỉ chi tiết tối đa 255 ký tự.");
            RuleFor(x => x.Address.Phone).Must(p => string.IsNullOrWhiteSpace(p) || Identifiers.NormalisePhone(p) is not null)
                .WithMessage("Số điện thoại không hợp lệ.");
        });
    }
}

public sealed class SavePartnerAddressHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<SavePartnerAddressCommand, Guid>
{
    public async Task<Guid> Handle(SavePartnerAddressCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.PartnerManage, ct);
        var partner = await db.Partners.Include(p => p.Addresses).FirstOrDefaultAsync(p => p.Id == request.PartnerId && p.ShopId == request.ShopId, ct)
                      ?? throw new NotFoundException("Không tìm thấy đối tác.");
        var a = request.Address;
        await PartnerRules.CheckDivisionsAsync(db, a.ProvinceCode, a.WardCode, ct);
        var phone = Identifiers.NormalisePhone(a.Phone) ?? a.Phone;
        PartnerAddress address;
        if (request.AddressId is { } id)
        {
            address = partner.Addresses.FirstOrDefault(x => x.Id == id) ?? throw new NotFoundException("Không tìm thấy địa chỉ.");
            address.Update(a.Label ?? "", a.ContactName, phone, a.ProvinceCode, a.WardCode, a.Street);
        }
        else
        {
            address = partner.AddAddress(a.Label ?? "", a.ContactName, phone, a.ProvinceCode, a.WardCode, a.Street);
            db.PartnerAddresses.Add(address);
        }
        await db.SaveChangesAsync(ct);
        return address.Id;
    }
}

public record SetDefaultPartnerAddressCommand(Guid ShopId, Guid PartnerId, Guid AddressId) : IRequest<Unit>;

public sealed class SetDefaultPartnerAddressHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<SetDefaultPartnerAddressCommand, Unit>
{
    public async Task<Unit> Handle(SetDefaultPartnerAddressCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.PartnerManage, ct);
        var partner = await db.Partners.Include(p => p.Addresses).FirstOrDefaultAsync(p => p.Id == request.PartnerId && p.ShopId == request.ShopId, ct)
                      ?? throw new NotFoundException("Không tìm thấy đối tác.");
        partner.SetDefaultAddress(request.AddressId);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

public record DeletePartnerAddressCommand(Guid ShopId, Guid PartnerId, Guid AddressId) : IRequest<Unit>;

public sealed class DeletePartnerAddressHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<DeletePartnerAddressCommand, Unit>
{
    public async Task<Unit> Handle(DeletePartnerAddressCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.PartnerManage, ct);
        var partner = await db.Partners.Include(p => p.Addresses).FirstOrDefaultAsync(p => p.Id == request.PartnerId && p.ShopId == request.ShopId, ct)
                      ?? throw new NotFoundException("Không tìm thấy đối tác.");
        var address = partner.Addresses.FirstOrDefault(a => a.Id == request.AddressId) ?? throw new NotFoundException("Không tìm thấy địa chỉ.");
        address.DeletedAt = clock.UtcNow;
        // The next address (oldest) becomes the default
        if (address.IsDefault && partner.Addresses.Where(x => x.Id != address.Id).OrderBy(x => x.CreatedAt).ThenBy(x => x.Id).FirstOrDefault() is { } next)
            partner.SetDefaultAddress(next.Id);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ---------- Excel: template, import, export ----------

public static class PartnerColumns
{
    public const string Code = "Mã";
    public const string Name = "Tên*";
    public const string Type = "Loại*";
    public const string TaxCode = "Mã số thuế";
    public const string Phone = "Số điện thoại";
    public const string Email = "Email";
    public const string Contact = "Người liên hệ";
    public const string Group = "Nhóm";
    public const string DebtLimit = "Hạn mức công nợ";
    public const string Note = "Ghi chú";
    public const string ProvinceCode = "Mã tỉnh";
    public const string WardCode = "Mã xã/phường";
    public const string Street = "Địa chỉ chi tiết";
    public const int FirstDataRow = 3;
    public const int MaxRows = 1000;

    public static readonly IReadOnlyDictionary<string, PartnerType> Types = new Dictionary<string, PartnerType>
    {
        ["khach hang"] = PartnerType.Customer, ["nha cung cap"] = PartnerType.Supplier, ["ca hai"] = PartnerType.Both,
    };

    public static string Label(PartnerType type) => type switch
    {
        PartnerType.Customer => "Khách hàng",
        PartnerType.Supplier => "Nhà cung cấp",
        _ => "Cả hai",
    };
}

public record PartnerTemplateQuery(Guid ShopId) : IRequest<byte[]>;

public sealed class PartnerTemplateHandler(SellerAccess access, IProductSheets sheets) : IRequestHandler<PartnerTemplateQuery, byte[]>
{
    public async Task<byte[]> Handle(PartnerTemplateQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.PartnerManage, ct);
        List<TemplateColumn> columns =
        [
            new(PartnerColumns.Code, false, "Để trống = tự sinh (KH000001, NCC000001); trùng mã có sẵn = cập nhật", null),
            new(PartnerColumns.Name, true, null, null),
            new(PartnerColumns.Type, true, null, ["Khách hàng", "Nhà cung cấp", "Cả hai"]),
            new(PartnerColumns.TaxCode, false, "10 số hoặc 10 số-3 số", null),
            new(PartnerColumns.Phone, false, null, null), new(PartnerColumns.Email, false, null, null),
            new(PartnerColumns.Contact, false, null, null), new(PartnerColumns.Group, false, null, null),
            new(PartnerColumns.DebtLimit, false, "Số nguyên ₫; trống = không giới hạn", null),
            new(PartnerColumns.Note, false, null, null),
            new(PartnerColumns.ProvinceCode, false, "Mã tỉnh theo danh mục hành chính 2025 (VD 01)", null),
            new(PartnerColumns.WardCode, false, "Mã xã/phường (VD 00004)", null),
            new(PartnerColumns.Street, false, "Số nhà, đường", null),
        ];
        return sheets.ImportTemplate("Khách hàng - nhà cung cấp", columns, new Dictionary<string, string> { ["kind"] = "partners" },
            [$"Tối đa {PartnerColumns.MaxRows} dòng mỗi lần.", "Có mã tỉnh + mã xã + địa chỉ chi tiết thì thêm địa chỉ cho đối tác."]);
    }
}

public record PartnerImportError(int Row, string Column, string Message);

public record PartnerImportResult(int Total, int Created, int Updated, IReadOnlyList<PartnerImportError> Errors);

/// <summary>UC10 Import: each valid row is saved (by code: existing → updated), invalid rows are reported with the reason.</summary>
public record ImportPartnersCommand(Guid ShopId, byte[] File) : IRequest<PartnerImportResult>;

public sealed class ImportPartnersHandler(IApplicationDbContext db, SellerAccess access, IProductSheets sheets) : IRequestHandler<ImportPartnersCommand, PartnerImportResult>
{
    public async Task<PartnerImportResult> Handle(ImportPartnersCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.PartnerManage, ct);
        var content = sheets.Read(request.File, PartnerColumns.FirstDataRow);
        if (content.Rows.Count == 0) throw new BusinessRuleException("Tệp không có dòng dữ liệu nào.");
        if (content.Rows.Count > PartnerColumns.MaxRows) throw new BusinessRuleException($"Tối đa {PartnerColumns.MaxRows} dòng mỗi lần.");
        var errors = new List<PartnerImportError>();
        var validator = new PartnerRowValidator();
        var wards = await db.AdminDivisions.AsNoTracking().Where(d => d.ParentCode != null).Select(d => new { d.Code, d.ParentCode }).ToListAsync(ct);
        var wardSet = wards.Select(w => (w.Code, w.ParentCode)).ToHashSet();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int created = 0, updated = 0;
        foreach (var row in content.Rows)
        {
            string? Cell(string c) => row.Cells.GetValueOrDefault(c);
            var rowErrors = new List<PartnerImportError>();
            var typeText = Cell(PartnerColumns.Type);
            PartnerType type = PartnerType.Customer;
            if (typeText is null || !PartnerColumns.Types.TryGetValue(Slug.Fold(typeText), out type))
                rowErrors.Add(new(row.Row, PartnerColumns.Type, "Loại là Khách hàng, Nhà cung cấp hoặc Cả hai."));
            long? limit = null;
            if (Cell(PartnerColumns.DebtLimit) is { } l)
            {
                if (long.TryParse(l.Replace(".", "").Replace(",", ""), NumberStyles.None, CultureInfo.InvariantCulture, out var v)) limit = v;
                else rowErrors.Add(new(row.Row, PartnerColumns.DebtLimit, "Hạn mức là số nguyên."));
            }
            var input = new PartnerInput(Cell(PartnerColumns.Code), Cell(PartnerColumns.Name) ?? "", type, Cell(PartnerColumns.TaxCode),
                Cell(PartnerColumns.Phone), Cell(PartnerColumns.Email), Cell(PartnerColumns.Contact), Cell(PartnerColumns.Group), limit,
                Cell(PartnerColumns.Note));
            foreach (var f in validator.Validate(input).Errors) rowErrors.Add(new(row.Row, f.PropertyName, f.ErrorMessage));
            var (province, ward, street) = (Cell(PartnerColumns.ProvinceCode), Cell(PartnerColumns.WardCode), Cell(PartnerColumns.Street));
            if ((province ?? ward ?? street) is not null && (province is null || ward is null || street is null || !wardSet.Contains((ward, province))))
                rowErrors.Add(new(row.Row, PartnerColumns.WardCode, "Địa chỉ cần mã tỉnh, mã xã/phường thuộc tỉnh đó và địa chỉ chi tiết."));
            if (input.Code is { } code && !seen.Add(code.Trim())) rowErrors.Add(new(row.Row, PartnerColumns.Code, "Mã bị trùng trong tệp."));
            if (rowErrors.Count > 0)
            {
                errors.AddRange(rowErrors);
                continue;
            }
            try
            {
                var codeKey = input.Code?.Trim().ToUpperInvariant();
                var existing = codeKey is null ? null : await db.Partners.Where(p => p.ShopId == request.ShopId && p.Code == codeKey).Select(p => (Guid?)p.Id)
                    .FirstOrDefaultAsync(ct);
                var partner = await PartnerWriter.SaveAsync(db, request.ShopId, existing, input, ct);
                if (street is not null)
                {
                    if (!partner.Addresses.Any(a => a.WardCode == ward && a.Street == street.Trim()))
                        db.PartnerAddresses.Add(partner.AddAddress("Địa chỉ", null, null, province!, ward!, street));
                }
                await db.SaveChangesAsync(ct);
                if (existing is null) created++; else updated++;
            }
            catch (Exception ex) when (ex is BusinessRuleException or ConflictException)
            {
                errors.Add(new(row.Row, PartnerColumns.Code, ex.Message));
            }
        }
        return new PartnerImportResult(content.Rows.Count, created, updated, errors);
    }

    private sealed class PartnerRowValidator : AbstractValidator<PartnerInput>
    {
        public PartnerRowValidator() => this.ApplyPartnerRules(x => x);
    }
}

public record ExportPartnersQuery(Guid ShopId, string? Keyword, PartnerType? Type, bool? IsActive, string? Group) : IRequest<byte[]>;

public sealed class ExportPartnersHandler(IApplicationDbContext db, SellerAccess access, IReportDocuments documents) : IRequestHandler<ExportPartnersQuery, byte[]>
{
    public const int MaxRows = 50_000;

    public async Task<byte[]> Handle(ExportPartnersQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.PartnerManage, ct);
        var rows = await ListPartnersHandler.Filter(db, new ListPartnersQuery(request.ShopId, request.Keyword, request.Type, request.IsActive, request.Group))
            .OrderBy(p => p.Code).ThenBy(p => p.Id).Take(MaxRows)
            .Select(p => new { p.Code, p.Name, p.Type, p.TaxCode, p.Phone, p.Email, p.ContactName, p.GroupName, p.DebtLimit, p.IsActive })
            .ToListAsync(ct);
        var table = new ReportTable("Danh mục khách hàng / nhà cung cấp", $"{rows.Count:N0} đối tác",
            [
                new("Mã", ReportCellKind.Text), new("Tên", ReportCellKind.Text), new("Loại", ReportCellKind.Text), new("MST", ReportCellKind.Text),
                new("SĐT", ReportCellKind.Text), new("Email", ReportCellKind.Text), new("Người liên hệ", ReportCellKind.Text),
                new("Nhóm", ReportCellKind.Text), new("Hạn mức công nợ", ReportCellKind.Money), new("Trạng thái", ReportCellKind.Text),
            ],
            rows.Select(r => (IReadOnlyList<object>)new object[]
            {
                r.Code, r.Name, PartnerColumns.Label(r.Type), r.TaxCode ?? "", r.Phone ?? "", r.Email ?? "", r.ContactName ?? "", r.GroupName ?? "",
                r.DebtLimit ?? 0L, r.IsActive ? "Hoạt động" : "Ngừng",
            }).ToList());
        return documents.Excel(table);
    }
}
