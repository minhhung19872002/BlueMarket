using ShopHub.Domain.Common;

namespace ShopHub.Domain.Iam;

/// <summary>Levels of the trade-union tree: Tổng Liên đoàn → LĐLĐ tỉnh / CĐ ngành → công đoàn cơ sở.</summary>
public enum UnionLevel
{
    Confederation,
    Provincial,
    Grassroots,
}

/// <summary>Spec 3 UnionOrganization: the trade-union tree members belong to (registration, mua hộ, voucher targeting, reports).</summary>
public class UnionOrganization : AuditableEntity
{
    public const int MaxCodeLength = 30;
    public const int MaxNameLength = 250;

    private UnionOrganization() { }

    public UnionOrganization(string code, string name, UnionLevel level, Guid? parentId, string? provinceCode)
    {
        Update(code, name, provinceCode, true, 0);
        Level = level;
        ParentId = parentId;
    }

    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public UnionLevel Level { get; private set; }
    public Guid? ParentId { get; private set; }
    // Province the organisation sits in (null for nationwide sector unions)
    public string? ProvinceCode { get; private set; }
    public bool IsActive { get; private set; } = true;
    public int SortOrder { get; private set; }

    public void Update(string code, string name, string? provinceCode, bool isActive, int sortOrder)
    {
        code = code.Trim().ToUpperInvariant();
        name = name.Trim();
        if (code.Length == 0 || code.Length > MaxCodeLength) throw new BusinessRuleException($"Mã đơn vị 1–{MaxCodeLength} ký tự.");
        if (name.Length == 0 || name.Length > MaxNameLength) throw new BusinessRuleException($"Tên đơn vị 1–{MaxNameLength} ký tự.");
        Code = code;
        Name = name;
        ProvinceCode = string.IsNullOrWhiteSpace(provinceCode) ? null : provinceCode.Trim();
        IsActive = isActive;
        SortOrder = sortOrder;
    }

    public void Move(Guid? parentId, UnionLevel level)
    {
        if (parentId == Id) throw new BusinessRuleException("Đơn vị không thể là cấp trên của chính nó.");
        ParentId = parentId;
        Level = level;
    }
}

public enum MemberVerification
{
    Unverified,
    Verified,
    Rejected,
}

public enum MemberSource
{
    SelfRegistered,
    Imported,
}

/// <summary>
/// Spec 3 MemberProfile: the union-member side of a buyer account — mã đoàn viên, công đoàn cơ sở, nơi ở, eligibility and the
/// verification by the union (UC40 "Chưa xác minh đoàn viên"). CCCD is stored encrypted by the application layer.
/// </summary>
public class MemberProfile : AuditableEntity
{
    private MemberProfile() { }

    public MemberProfile(Guid userId, MemberSource source)
    {
        UserId = userId;
        Source = source;
    }

    public Guid UserId { get; private set; }
    public string? MemberCode { get; private set; }
    public Guid? UnionOrganizationId { get; private set; }
    public string? ProvinceCode { get; private set; }
    public string? WardCode { get; private set; }
    // Ciphertext (IDataCipher); the plain number never reaches the database
    public string? IdCardCipher { get; private set; }
    // Blind index (HMAC) of the CCCD, for the import's uniqueness check without decrypting
    public string? IdCardHash { get; private set; }
    public string? Ethnicity { get; private set; }
    public bool IsEligible { get; private set; } = true;
    public MemberSource Source { get; private set; }
    public MemberVerification Verification { get; private set; }
    public DateTimeOffset? VerifiedAt { get; private set; }
    public Guid? VerifiedBy { get; private set; }
    public string? RejectReason { get; private set; }
    // UC53: cán bộ công đoàn — may buy for members of their union organisation and the ones below it (Q8)
    public bool IsUnionOfficer { get; private set; }

    public void SetUnionOfficer(bool value) => IsUnionOfficer = value;

    public void SetUnion(Guid? unionOrganizationId, string? provinceCode, string? wardCode)
    {
        UnionOrganizationId = unionOrganizationId;
        ProvinceCode = string.IsNullOrWhiteSpace(provinceCode) ? null : provinceCode;
        WardCode = string.IsNullOrWhiteSpace(wardCode) ? null : wardCode;
    }

    public void SetIdentity(string? memberCode, string? idCardCipher, string? idCardHash, string? ethnicity, bool isEligible)
    {
        MemberCode = string.IsNullOrWhiteSpace(memberCode) ? null : memberCode.Trim().ToUpperInvariant();
        IdCardCipher = idCardCipher;
        IdCardHash = idCardHash;
        Ethnicity = string.IsNullOrWhiteSpace(ethnicity) ? null : ethnicity.Trim();
        IsEligible = isEligible;
    }

    public void MarkVerified(Guid by, DateTimeOffset now)
    {
        Verification = MemberVerification.Verified;
        VerifiedAt = now;
        VerifiedBy = by;
        RejectReason = null;
    }

    public void Reject(Guid by, string reason, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reason)) throw new BusinessRuleException("Vui lòng nhập lý do.");
        Verification = MemberVerification.Rejected;
        VerifiedAt = now;
        VerifiedBy = by;
        RejectReason = reason.Trim();
    }

    /// <summary>A member who changes the union unit waits for verification again.</summary>
    public void ResetVerification()
    {
        Verification = MemberVerification.Unverified;
        VerifiedAt = null;
        VerifiedBy = null;
        RejectReason = null;
    }
}

/// <summary>Bản ghi đồng ý xử lý dữ liệu cá nhân (Nghị định 13/2023/NĐ-CP): who accepted which policy version, when, from where.</summary>
public class ConsentRecord : Entity
{
    private ConsentRecord() { }

    public ConsentRecord(Guid userId, string purpose, string policyVersion, DateTimeOffset acceptedAt, string? ipAddress, string? userAgent)
    {
        UserId = userId;
        Purpose = purpose;
        PolicyVersion = policyVersion;
        AcceptedAt = acceptedAt;
        IpAddress = ipAddress;
        UserAgent = userAgent is { Length: > 500 } ? userAgent[..500] : userAgent;
    }

    public Guid UserId { get; private set; }
    public string Purpose { get; private set; } = string.Empty;
    public string PolicyVersion { get; private set; } = string.Empty;
    public DateTimeOffset AcceptedAt { get; private set; }
    public string? IpAddress { get; private set; }
    public string? UserAgent { get; private set; }
}
