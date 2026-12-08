using ShopHub.Domain.Common;

namespace ShopHub.Domain.Shops;

/// <summary>UC10: a partner of the shop — customer, supplier or both.</summary>
public enum PartnerType
{
    Customer,
    Supplier,
    Both,
}

/// <summary>
/// UC10 Danh mục khách hàng / nhà cung cấp of one shop (offline trade: phiếu nhập, xuất bán, công nợ). Separate from
/// buyer accounts; a partner may later be linked to a member profile by phone.
/// </summary>
public class Partner : AuditableEntity
{
    public const int MaxCodeLength = 30;
    public const int MaxNameLength = 200;

    private readonly List<PartnerAddress> _addresses = [];

    private Partner() { }

    public Partner(Guid shopId) => ShopId = shopId;

    public Guid ShopId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public PartnerType Type { get; private set; }
    public string? TaxCode { get; private set; }
    public string? Phone { get; private set; }
    public string? Email { get; private set; }
    public string? ContactName { get; private set; }
    public string? GroupName { get; private set; }
    // Hạn mức công nợ (₫); null = no limit
    public long? DebtLimit { get; private set; }
    public string? Note { get; private set; }
    public bool IsActive { get; private set; } = true;

    public IReadOnlyList<PartnerAddress> Addresses => _addresses;

    public void Update(string code, string name, PartnerType type, string? taxCode, string? phone, string? email, string? contactName,
        string? groupName, long? debtLimit, string? note, bool isActive)
    {
        code = code.Trim().ToUpperInvariant();
        name = name.Trim();
        if (code.Length == 0 || code.Length > MaxCodeLength) throw new BusinessRuleException($"Mã 1–{MaxCodeLength} ký tự.");
        if (name.Length == 0 || name.Length > MaxNameLength) throw new BusinessRuleException($"Tên 1–{MaxNameLength} ký tự.");
        if (debtLimit is < 0) throw new BusinessRuleException("Hạn mức công nợ không được âm.");
        Code = code;
        Name = name;
        Type = type;
        TaxCode = Clean(taxCode);
        Phone = Clean(phone);
        Email = Clean(email)?.ToLowerInvariant();
        ContactName = Clean(contactName);
        GroupName = Clean(groupName);
        DebtLimit = debtLimit;
        Note = Clean(note);
        IsActive = isActive;
    }

    public void SetActive(bool isActive) => IsActive = isActive;

    public const int MaxAddresses = 20;

    public PartnerAddress AddAddress(string label, string? contactName, string? phone, string provinceCode, string wardCode, string street)
    {
        if (_addresses.Count(a => a.DeletedAt is null) >= MaxAddresses) throw new BusinessRuleException($"Mỗi đối tác tối đa {MaxAddresses} địa chỉ.");
        var address = new PartnerAddress(Id);
        address.Update(label, contactName, phone, provinceCode, wardCode, street);
        // The first address becomes the default
        if (!_addresses.Any(a => a.DeletedAt is null)) address.MarkDefault(true);
        _addresses.Add(address);
        return address;
    }

    public void SetDefaultAddress(Guid addressId)
    {
        if (_addresses.All(a => a.Id != addressId || a.DeletedAt is not null)) throw new BusinessRuleException("Không tìm thấy địa chỉ.");
        foreach (var a in _addresses) a.MarkDefault(a.Id == addressId);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public class PartnerAddress : AuditableEntity
{
    private PartnerAddress() { }

    internal PartnerAddress(Guid partnerId) => PartnerId = partnerId;

    public Guid PartnerId { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public string? ContactName { get; private set; }
    public string? Phone { get; private set; }
    public string ProvinceCode { get; private set; } = string.Empty;
    public string WardCode { get; private set; } = string.Empty;
    public string Street { get; private set; } = string.Empty;
    public bool IsDefault { get; private set; }

    public void Update(string label, string? contactName, string? phone, string provinceCode, string wardCode, string street)
    {
        if (string.IsNullOrWhiteSpace(street) || street.Trim().Length > 255) throw new BusinessRuleException("Địa chỉ chi tiết 1–255 ký tự.");
        Label = string.IsNullOrWhiteSpace(label) ? "Địa chỉ" : label.Trim()[..Math.Min(label.Trim().Length, 50)];
        ContactName = string.IsNullOrWhiteSpace(contactName) ? null : contactName.Trim();
        Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();
        ProvinceCode = provinceCode;
        WardCode = wardCode;
        Street = street.Trim();
    }

    internal void MarkDefault(bool value) => IsDefault = value;
}
