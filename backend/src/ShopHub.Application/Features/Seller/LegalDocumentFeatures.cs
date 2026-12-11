using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Media;
using ShopHub.Application.Security;
using ShopHub.Domain.Common;
using ShopHub.Domain.Shops;

namespace ShopHub.Application.Features.Seller;

// ---------- UC07 / UC08: hồ sơ pháp lý of a shop ----------

public record LegalDocumentDto(Guid Id, LegalDocumentType Type, string Title, string? Number, DateOnly? ExpiresOn, LegalDocumentStatus Status,
    string? RejectReason, DateTimeOffset? ReviewedAt, DateTimeOffset UploadedAt, string? FileUrl);

internal static class LegalDocumentFiles
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    // Images are kept as {key}_1600.webp, PDFs under their own key (same as KYC papers)
    public static Task<string> SignAsync(IObjectStorage storage, string key, CancellationToken ct) =>
        storage.SignedUrlAsync(Buckets.Kyc, key.EndsWith(".pdf", StringComparison.Ordinal) ? key : ImageSizes.Key(key, ImageSizes.Document), Lifetime, ct);

    public static async Task<IReadOnlyList<LegalDocumentDto>> ListAsync(IApplicationDbContext db, IObjectStorage storage, Guid shopId, CancellationToken ct)
    {
        var rows = await db.ShopLegalDocuments.AsNoTracking().Where(d => d.ShopId == shopId)
            .OrderBy(d => d.Type).ThenByDescending(d => d.UpdatedAt ?? d.CreatedAt).ThenBy(d => d.Id).ToListAsync(ct);
        var result = new List<LegalDocumentDto>(rows.Count);
        foreach (var d in rows)
            result.Add(new LegalDocumentDto(d.Id, d.Type, d.Title, d.Number, d.ExpiresOn, d.Status, d.RejectReason, d.ReviewedAt,
                d.UpdatedAt ?? d.CreatedAt, await SignAsync(storage, d.ObjectKey, ct)));
        return result;
    }
}

public record ListLegalDocumentsQuery(Guid ShopId) : IRequest<IReadOnlyList<LegalDocumentDto>>;

public sealed class ListLegalDocumentsHandler(IApplicationDbContext db, SellerAccess access, IObjectStorage storage)
    : IRequestHandler<ListLegalDocumentsQuery, IReadOnlyList<LegalDocumentDto>>
{
    public async Task<IReadOnlyList<LegalDocumentDto>> Handle(ListLegalDocumentsQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.SettingsManage, ct);
        return await LegalDocumentFiles.ListAsync(db, storage, request.ShopId, ct);
    }
}

/// <summary>Id null = a new paper; otherwise the paper is replaced and waits for review again.</summary>
public record SaveLegalDocumentCommand(Guid ShopId, Guid? Id, LegalDocumentType Type, string Title, string? Number, DateOnly? ExpiresOn,
    Guid AssetId) : IRequest<Guid>;

public sealed class SaveLegalDocumentValidator : AbstractValidator<SaveLegalDocumentCommand>
{
    public SaveLegalDocumentValidator()
    {
        RuleFor(x => x.Type).IsInEnum().WithMessage("Loại giấy tờ không hợp lệ.");
        RuleFor(x => x.Title).NotEmpty().WithMessage("Vui lòng nhập tên giấy tờ.").MaximumLength(200).WithMessage("Tên giấy tờ tối đa 200 ký tự.");
        RuleFor(x => x.Number).MaximumLength(50).WithMessage("Số hiệu tối đa 50 ký tự.");
        RuleFor(x => x.AssetId).NotEmpty().WithMessage("Vui lòng tải lên tệp giấy tờ.");
    }
}

public sealed class SaveLegalDocumentHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<SaveLegalDocumentCommand, Guid>
{
    public const int MaxPerShop = 30;

    public async Task<Guid> Handle(SaveLegalDocumentCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.SettingsManage, ct);
        var asset = (await MediaUrls.LoadOwnedAsync(db, access.UserId, "kyc", [request.AssetId], ct))[request.AssetId];
        ShopLegalDocument doc;
        if (request.Id is { } id)
        {
            doc = await db.ShopLegalDocuments.FirstOrDefaultAsync(d => d.Id == id && d.ShopId == request.ShopId, ct)
                  ?? throw new NotFoundException("Không tìm thấy giấy tờ.");
            doc.Replace(request.Title, asset.ObjectKey, request.Number, request.ExpiresOn);
        }
        else
        {
            if (await db.ShopLegalDocuments.CountAsync(d => d.ShopId == request.ShopId, ct) >= MaxPerShop)
                throw new BusinessRuleException($"Tối đa {MaxPerShop} giấy tờ mỗi cửa hàng.");
            doc = new ShopLegalDocument(request.ShopId, request.Type, request.Title, asset.ObjectKey, request.Number, request.ExpiresOn);
            db.ShopLegalDocuments.Add(doc);
        }
        // TODO-CONFIRM(Q17): an approved shop keeps selling while a replaced paper waits for review
        await db.SaveChangesAsync(ct);
        return doc.Id;
    }
}

public record DeleteLegalDocumentCommand(Guid ShopId, Guid Id) : IRequest<Unit>;

public sealed class DeleteLegalDocumentHandler(IApplicationDbContext db, SellerAccess access, IClock clock) : IRequestHandler<DeleteLegalDocumentCommand, Unit>
{
    public async Task<Unit> Handle(DeleteLegalDocumentCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.SettingsManage, ct);
        var doc = await db.ShopLegalDocuments.FirstOrDefaultAsync(d => d.Id == request.Id && d.ShopId == request.ShopId, ct)
                  ?? throw new NotFoundException("Không tìm thấy giấy tờ.");
        if (doc.Status == LegalDocumentStatus.Approved)
            throw new BusinessRuleException("Giấy tờ đã được duyệt không xoá được — hãy tải bản mới để thay thế.");
        doc.DeletedAt = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ---------- UC08 (Phase 17 item 5): the shop's legal name / tax code change only after an operator approves ----------

public record LegalIdentityDto(string LegalName, string? TaxCode, string? PendingLegalName, string? PendingTaxCode, DateTimeOffset? RequestedAt,
    string? RejectReason);

public record GetLegalIdentityQuery(Guid ShopId) : IRequest<LegalIdentityDto>;

public sealed class GetLegalIdentityHandler(IApplicationDbContext db, SellerAccess access) : IRequestHandler<GetLegalIdentityQuery, LegalIdentityDto>
{
    public async Task<LegalIdentityDto> Handle(GetLegalIdentityQuery request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.SettingsManage, ct);
        var k = await db.ShopKycs.AsNoTracking().FirstOrDefaultAsync(x => x.ShopId == request.ShopId, ct);
        return k is null
            ? new LegalIdentityDto("", null, null, null, null, null)
            : new LegalIdentityDto(k.LegalName, k.TaxCode, k.PendingLegalName, k.PendingTaxCode, k.IdentityChangeRequestedAt, k.IdentityChangeRejectReason);
    }
}

public record RequestLegalIdentityChangeCommand(Guid ShopId, string LegalName, string? TaxCode) : IRequest<Unit>;

public sealed class RequestLegalIdentityChangeValidator : AbstractValidator<RequestLegalIdentityChangeCommand>
{
    public RequestLegalIdentityChangeValidator()
    {
        RuleFor(x => x.LegalName).NotEmpty().WithMessage("Vui lòng nhập tên pháp lý (tên doanh nghiệp / hộ kinh doanh).").MaximumLength(200)
            .WithMessage("Tên pháp lý tối đa 200 ký tự.");
        RuleFor(x => x.TaxCode).Must(t => System.Text.RegularExpressions.Regex.IsMatch(t!.Trim(), @"^\d{10}(-\d{3})?$"))
            .When(x => !string.IsNullOrWhiteSpace(x.TaxCode)).WithMessage("Mã số thuế gồm 10 số hoặc 10 số + \"-\" + 3 số.");
    }
}

public sealed class RequestLegalIdentityChangeHandler(IApplicationDbContext db, SellerAccess access, IClock clock)
    : IRequestHandler<RequestLegalIdentityChangeCommand, Unit>
{
    public async Task<Unit> Handle(RequestLegalIdentityChangeCommand request, CancellationToken ct)
    {
        await access.RequireAsync(request.ShopId, ShopPermissions.SettingsManage, ct);
        var kyc = await db.ShopKycs.FirstOrDefaultAsync(k => k.ShopId == request.ShopId, ct)
                  ?? throw new BusinessRuleException("Cửa hàng chưa có hồ sơ pháp lý để thay đổi.");
        var taxCode = string.IsNullOrWhiteSpace(request.TaxCode) ? null : request.TaxCode.Trim();
        if (kyc.LegalName == request.LegalName.Trim() && kyc.TaxCode == taxCode)
            throw new BusinessRuleException("Thông tin pháp lý không thay đổi.");
        if (taxCode is not null && await db.ShopKycs.AnyAsync(k => k.ShopId != request.ShopId && k.TaxCode == taxCode, ct))
            throw new ConflictException("Mã số thuế đã được đăng ký cho cửa hàng khác.", "TAX_CODE_TAKEN");
        kyc.RequestIdentityChange(request.LegalName, taxCode, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
