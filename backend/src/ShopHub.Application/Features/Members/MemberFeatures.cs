using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.Features.Account;
using ShopHub.Application.Identity;
using ShopHub.Application.SystemConfig;
using ShopHub.Domain.Common;
using ShopHub.Domain.Iam;

namespace ShopHub.Application.Features.Members;

// UC40 Đăng ký tài khoản đoàn viên: đơn vị công đoàn, kích hoạt tài khoản đã import, xác minh đoàn viên, đồng ý xử lý DLCN

public record MembershipInput(Guid? UnionOrganizationId, string? ProvinceCode, string? WardCode, string? MemberCode);

public sealed class MembershipInputValidator : AbstractValidator<MembershipInput>
{
    public MembershipInputValidator()
    {
        RuleFor(x => x.MemberCode).MaximumLength(30).WithMessage("Mã đoàn viên tối đa 30 ký tự.");
        RuleFor(x => x.ProvinceCode).MaximumLength(10).WithMessage("Mã tỉnh không hợp lệ.");
        RuleFor(x => x.WardCode).MaximumLength(10).WithMessage("Mã xã không hợp lệ.");
    }
}

public static class ConsentPurposes
{
    public const string Register = "REGISTER";
    public const string Activate = "ACTIVATE";
    // Re-accepted later, e.g. in the mobile app after the policy version changed (SPEC_MOBILE M03)
    public const string Reaccept = "REACCEPT";
}

/// <summary>Nghị định 13/2023: has this user accepted the current version of the privacy policy?</summary>
public record ConsentStatusDto(string PolicyVersion, bool Accepted, DateTimeOffset? AcceptedAt);

public record MyConsentQuery : IRequest<ConsentStatusDto>;

public sealed class MyConsentHandler(IApplicationDbContext db, ISystemParameters parameters, ICurrentUser currentUser)
    : IRequestHandler<MyConsentQuery, ConsentStatusDto>
{
    public Task<ConsentStatusDto> Handle(MyConsentQuery request, CancellationToken ct) =>
        StatusAsync(db, parameters, currentUser.RequireUserId(), ct);

    public static async Task<ConsentStatusDto> StatusAsync(IApplicationDbContext db, ISystemParameters parameters, Guid userId, CancellationToken ct)
    {
        var version = await parameters.GetStringAsync(ParameterKeys.AccountPrivacyPolicyVersion, ct);
        var at = await db.ConsentRecords.AsNoTracking()
            .Where(c => c.UserId == userId && c.PolicyVersion == version)
            .OrderByDescending(c => c.AcceptedAt).Select(c => (DateTimeOffset?)c.AcceptedAt).FirstOrDefaultAsync(ct);
        return new ConsentStatusDto(version, at is not null, at);
    }
}

public record AcceptConsentCommand : IRequest<ConsentStatusDto>;

public sealed class AcceptConsentHandler(IApplicationDbContext db, ISystemParameters parameters, MemberEnrolment enrolment, ICurrentUser currentUser)
    : IRequestHandler<AcceptConsentCommand, ConsentStatusDto>
{
    public async Task<ConsentStatusDto> Handle(AcceptConsentCommand request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var current = await MyConsentHandler.StatusAsync(db, parameters, userId, ct);
        if (current.Accepted) return current;
        await enrolment.RecordConsentAsync(userId, ct, ConsentPurposes.Reaccept);
        await db.SaveChangesAsync(ct);
        return await MyConsentHandler.StatusAsync(db, parameters, userId, ct);
    }
}

/// <summary>Creates the member profile and the consent record that go with a new or activated buyer account.</summary>
public sealed class MemberEnrolment(IApplicationDbContext db, ISystemParameters parameters, ICurrentUser currentUser, IClock clock)
{
    public async Task ValidateAsync(MembershipInput input, CancellationToken ct, Guid? exceptUserId = null)
    {
        if (input.UnionOrganizationId is { } unionId
            && !await db.UnionOrganizations.AnyAsync(u => u.Id == unionId && u.IsActive, ct))
            throw Invalid("member.unionOrganizationId", "Đơn vị công đoàn không tồn tại hoặc đã ngừng hoạt động.");
        if (!string.IsNullOrWhiteSpace(input.ProvinceCode)
            && !await db.AdminDivisions.AnyAsync(d => d.Code == input.ProvinceCode && d.Level == AdminDivisionLevel.Province, ct))
            throw Invalid("member.provinceCode", "Tỉnh / thành phố không hợp lệ.");
        if (!string.IsNullOrWhiteSpace(input.WardCode)
            && !await db.AdminDivisions.AnyAsync(d => d.Code == input.WardCode && d.Level == AdminDivisionLevel.Ward
                                                     && (input.ProvinceCode == null || d.ParentCode == input.ProvinceCode), ct))
            throw Invalid("member.wardCode", "Xã / phường không thuộc tỉnh đã chọn.");
        if (!string.IsNullOrWhiteSpace(input.MemberCode))
        {
            var code = input.MemberCode.Trim().ToUpperInvariant();
            if (await db.MemberProfiles.AnyAsync(m => m.MemberCode == code && m.UserId != exceptUserId, ct))
                throw new ConflictException("Mã đoàn viên đã được dùng cho tài khoản khác.", "MEMBER_CODE_TAKEN");
        }
    }

    public async Task<MemberProfile> EnrolAsync(Guid userId, MemberSource source, MembershipInput? input, CancellationToken ct)
    {
        var profile = new MemberProfile(userId, source);
        if (input is not null)
        {
            profile.SetUnion(input.UnionOrganizationId, input.ProvinceCode, input.WardCode);
            profile.SetIdentity(input.MemberCode, null, null, null, true);
        }
        // Verification switched off: a self-registered member counts as verified at once
        if (source == MemberSource.SelfRegistered && !await parameters.GetBoolAsync(ParameterKeys.AccountMemberVerification, ct))
            profile.MarkVerified(userId, clock.UtcNow);
        db.MemberProfiles.Add(profile);
        return profile;
    }

    public async Task RecordConsentAsync(Guid userId, CancellationToken ct, string purpose = ConsentPurposes.Register) =>
        db.ConsentRecords.Add(new ConsentRecord(userId, purpose, await parameters.GetStringAsync(ParameterKeys.AccountPrivacyPolicyVersion, ct),
            clock.UtcNow, currentUser.IpAddress, currentUser.UserAgent));

    private static ValidationException Invalid(string field, string message) =>
        new([new FluentValidation.Results.ValidationFailure(field, message)]);
}

// ---------- Kích hoạt tài khoản đã import (UC40, spec 8) ----------

public record ActivateAccountCommand(string Phone, string Ticket, string Password, string? FullName, bool AcceptTerms, string? Device)
    : IRequest<AuthResult>;

public sealed class ActivateAccountValidator : AbstractValidator<ActivateAccountCommand>
{
    public ActivateAccountValidator()
    {
        RuleFor(x => x.Phone).Must(p => Identifiers.NormalisePhone(p) is not null).WithMessage("Số điện thoại không hợp lệ.");
        RuleFor(x => x.Ticket).NotEmpty().WithMessage("Thiếu mã xác thực. Vui lòng xác thực số điện thoại trước.");
        RuleFor(x => x.Password).StrongPassword();
        RuleFor(x => x.FullName).MaximumLength(100).WithMessage("Họ tên tối đa 100 ký tự.");
        RuleFor(x => x.AcceptTerms).Equal(true)
            .WithMessage("Bạn cần đồng ý Điều khoản sử dụng và Chính sách xử lý dữ liệu cá nhân.");
    }
}

public sealed class ActivateAccountHandler(
    IApplicationDbContext db,
    OtpService otp,
    SessionService sessions,
    IPasswordHasher hasher,
    PasswordPolicy passwordPolicy,
    MemberEnrolment enrolment,
    SecurityAudit audit,
    IClock clock) : IRequestHandler<ActivateAccountCommand, AuthResult>
{
    public async Task<AuthResult> Handle(ActivateAccountCommand request, CancellationToken ct)
    {
        var phone = Identifiers.NormalisePhone(request.Phone)!;
        await passwordPolicy.EnsureRulesAsync(request.Password, "password", ct);
        var user = await db.Users.FirstOrDefaultAsync(u => u.Phone == phone && u.Status == UserStatus.PendingActivation, ct)
                   ?? throw new ConflictException("Không có tài khoản đoàn viên chờ kích hoạt với số điện thoại này.", "NOT_PENDING");
        await otp.RedeemTicketAsync(phone, OtpPurpose.Activate, request.Ticket, ct);

        var now = clock.UtcNow;
        user.Activate(hasher.Hash(request.Password), request.FullName, now);
        user.RecordSuccessfulLogin(now);
        if (!await db.MemberProfiles.AnyAsync(m => m.UserId == user.Id, ct))
            await enrolment.EnrolAsync(user.Id, MemberSource.Imported, null, ct);
        await enrolment.RecordConsentAsync(user.Id, ct, ConsentPurposes.Activate);
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("ACCOUNT_ACTIVATED", user.Id, new { phone = Identifiers.MaskPhone(phone) }, ct);
        return await sessions.StartAsync(user, request.Device, ct);
    }
}

/// <summary>
/// SPEC_MOBILE M06: after the OTP, before choosing a password, the member sees whose account this is (name masked, union)
/// so a recycled phone number does not silently take over somebody else's imported account.
/// </summary>
public record ActivationPreviewDto(string MaskedName, string? UnionName, string MaskedPhone);

public record ActivationPreviewQuery(string Phone, string Ticket) : IRequest<ActivationPreviewDto>;

public sealed class ActivationPreviewHandler(IApplicationDbContext db, OtpService otp) : IRequestHandler<ActivationPreviewQuery, ActivationPreviewDto>
{
    public async Task<ActivationPreviewDto> Handle(ActivationPreviewQuery request, CancellationToken ct)
    {
        var phone = Identifiers.NormalisePhone(request.Phone)
                    ?? throw new ValidationException([new FluentValidation.Results.ValidationFailure("phone", "Số điện thoại không hợp lệ.")]);
        if (!await otp.IsTicketValidAsync(phone, OtpPurpose.Activate, request.Ticket, ct))
            throw new ConflictException("Phiên xác thực đã hết hạn. Vui lòng xác thực lại.", "TICKET_INVALID");
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Phone == phone && u.Status == UserStatus.PendingActivation, ct)
                   ?? throw new ConflictException("Không có tài khoản đoàn viên chờ kích hoạt với số điện thoại này.", "NOT_PENDING");
        var union = await (from m in db.MemberProfiles.AsNoTracking()
                           join o in db.UnionOrganizations.AsNoTracking() on m.UnionOrganizationId equals o.Id
                           where m.UserId == user.Id
                           select o.Name).FirstOrDefaultAsync(ct);
        return new ActivationPreviewDto(Identifiers.MaskFullName(user.FullName), union, Identifiers.MaskPhone(phone));
    }
}

// ---------- Cây tổ chức công đoàn (tra cứu công khai cho đăng ký) ----------

public record UnionOrganizationDto(Guid Id, string Code, string Name, UnionLevel Level, Guid? ParentId, string? ProvinceCode, bool HasChildren);

/// <summary>Children of a node (top level when ParentId is null), or a search by name / code over the whole tree (max 50).</summary>
public record UnionOrganizationsQuery(Guid? ParentId, string? Q, string? ProvinceCode) : IRequest<IReadOnlyList<UnionOrganizationDto>>;

public sealed class UnionOrganizationsHandler(IApplicationDbContext db) : IRequestHandler<UnionOrganizationsQuery, IReadOnlyList<UnionOrganizationDto>>
{
    public async Task<IReadOnlyList<UnionOrganizationDto>> Handle(UnionOrganizationsQuery request, CancellationToken ct)
    {
        var all = db.UnionOrganizations.AsNoTracking().Where(u => u.IsActive);
        var query = all;
        if (!string.IsNullOrWhiteSpace(request.Q))
        {
            var k = request.Q.Trim().ToLower();
            query = query.Where(u => DbText.Unaccent(u.Name.ToLower()).Contains(DbText.Unaccent(k)) || u.Code.ToLower().Contains(k));
        }
        else query = query.Where(u => u.ParentId == request.ParentId);
        if (!string.IsNullOrWhiteSpace(request.ProvinceCode))
            query = query.Where(u => u.ProvinceCode == request.ProvinceCode || u.ProvinceCode == null);
        return await query.OrderBy(u => u.SortOrder).ThenBy(u => u.Name).ThenBy(u => u.Id).Take(string.IsNullOrWhiteSpace(request.Q) ? 500 : 50)
            .Select(u => new UnionOrganizationDto(u.Id, u.Code, u.Name, u.Level, u.ParentId, u.ProvinceCode, all.Any(c => c.ParentId == u.Id)))
            .ToListAsync(ct);
    }
}

/// <summary>"TLĐ › LĐLĐ Hà Nội › CĐ cơ sở X" — the names from the top down to the given unit.</summary>
public static class UnionPaths
{
    public static async Task<string?> PathAsync(IApplicationDbContext db, Guid? id, CancellationToken ct)
    {
        var names = new List<string>();
        for (var depth = 0; id is { } current && depth < 6; depth++)
        {
            var node = await db.UnionOrganizations.AsNoTracking().Where(u => u.Id == current).Select(u => new { u.Name, u.ParentId }).FirstOrDefaultAsync(ct);
            if (node is null) break;
            names.Insert(0, node.Name);
            id = node.ParentId;
        }
        return names.Count == 0 ? null : string.Join(" › ", names);
    }
}

// ---------- Hồ sơ đoàn viên của tôi (UC41) ----------

public record MyMembershipDto(string? MemberCode, Guid? UnionOrganizationId, string? UnionPath, string? ProvinceCode, string? WardCode,
    MemberVerification Verification, string? RejectReason, MemberSource Source);

public record MyMembershipQuery : IRequest<MyMembershipDto?>;

public sealed class MyMembershipHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<MyMembershipQuery, MyMembershipDto?>
{
    public async Task<MyMembershipDto?> Handle(MyMembershipQuery request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var m = await db.MemberProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (m is null) return null;
        return new MyMembershipDto(m.MemberCode, m.UnionOrganizationId, await UnionPaths.PathAsync(db, m.UnionOrganizationId, ct), m.ProvinceCode,
            m.WardCode, m.Verification, m.RejectReason, m.Source);
    }
}

public record UpdateMyMembershipCommand(MembershipInput Member) : IRequest<MyMembershipDto?>;

public sealed class UpdateMyMembershipValidator : AbstractValidator<UpdateMyMembershipCommand>
{
    public UpdateMyMembershipValidator() => RuleFor(x => x.Member).NotNull().SetValidator(new MembershipInputValidator());
}

public sealed class UpdateMyMembershipHandler(IApplicationDbContext db, ICurrentUser currentUser, MemberEnrolment enrolment,
    ISystemParameters parameters, ISender sender) : IRequestHandler<UpdateMyMembershipCommand, MyMembershipDto?>
{
    public async Task<MyMembershipDto?> Handle(UpdateMyMembershipCommand request, CancellationToken ct)
    {
        var userId = currentUser.RequireUserId();
        var input = request.Member;
        await enrolment.ValidateAsync(input, ct, userId);
        var m = await db.MemberProfiles.FirstOrDefaultAsync(x => x.UserId == userId, ct)
                ?? await enrolment.EnrolAsync(userId, MemberSource.SelfRegistered, null, ct);
        var unionChanged = m.UnionOrganizationId != input.UnionOrganizationId;
        m.SetUnion(input.UnionOrganizationId, input.ProvinceCode, input.WardCode);
        // The member code of a verified member is the union's record — only an unverified member may still type it
        if (m.Verification != MemberVerification.Verified)
            m.SetIdentity(input.MemberCode, m.IdCardCipher, m.IdCardHash, m.Ethnicity, m.IsEligible);
        // Moving to another union unit needs that unit's verification again
        if (unionChanged && m.Verification != MemberVerification.Unverified
            && await parameters.GetBoolAsync(ParameterKeys.AccountMemberVerification, ct))
            m.ResetVerification();
        await db.SaveChangesAsync(ct);
        return await sender.Send(new MyMembershipQuery(), ct);
    }
}
