using System.Text.RegularExpressions;
using ShopHub.Domain.Common;

namespace ShopHub.Domain.Catalog;

/// <summary>UC13–UC16: the shop's own lists used by its products and stock (one shared shape, several kinds).</summary>
public enum MasterDataKind
{
    Color,
    Size,
    Unit,
    Shelf,
}

/// <summary>
/// Fields every kind shares, plus the few that belong to one kind: Hex (Color), Group (Size: quần áo / giày…),
/// BaseUnit × ConversionFactor (Unit: 1 thùng = 24 lon), WarehouseId + Location (Shelf: chi nhánh, vị trí).
/// </summary>
public abstract partial class MasterDataFields : AuditableEntity
{
    public const int MaxCodeLength = 30;
    public const int MaxNameLength = 100;

    public MasterDataKind Kind { get; protected set; }
    public string? Code { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Hex { get; private set; }
    public string? Group { get; private set; }
    public string? BaseUnit { get; private set; }
    public decimal? ConversionFactor { get; private set; }
    public string? Location { get; private set; }
    public bool IsActive { get; private set; } = true;
    public int SortOrder { get; private set; }

    [GeneratedRegex("^#[0-9A-F]{6}$")]
    private static partial Regex HexShape();

    protected void Apply(string? code, string name, string? hex, string? group, string? baseUnit, decimal? conversionFactor,
        string? location, bool isActive, int sortOrder)
    {
        name = name.Trim();
        if (name.Length == 0 || name.Length > MaxNameLength) throw new BusinessRuleException($"Tên 1–{MaxNameLength} ký tự.");
        code = string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToUpperInvariant();
        if (code is { Length: > MaxCodeLength }) throw new BusinessRuleException($"Mã tối đa {MaxCodeLength} ký tự.");
        hex = Kind == MasterDataKind.Color ? hex?.Trim().ToUpperInvariant() : null;
        if (Kind == MasterDataKind.Color && (hex is null || !HexShape().IsMatch(hex)))
            throw new BusinessRuleException("Mã màu HEX dạng #RRGGBB.");
        if (Kind == MasterDataKind.Unit && conversionFactor is { } f && (f <= 0 || string.IsNullOrWhiteSpace(baseUnit)))
            throw new BusinessRuleException("Quy đổi cần đơn vị gốc và hệ số lớn hơn 0 (VD 1 thùng = 24 lon).");

        Code = code;
        Name = name;
        Hex = hex;
        Group = Kind == MasterDataKind.Size ? Clean(group, 50) : null;
        BaseUnit = Kind == MasterDataKind.Unit && conversionFactor is not null ? Clean(baseUnit, 30) : null;
        ConversionFactor = Kind == MasterDataKind.Unit ? conversionFactor : null;
        Location = Kind == MasterDataKind.Shelf ? Clean(location, 200) : null;
        IsActive = isActive;
        SortOrder = sortOrder;
    }

    public void SetActive(bool isActive) => IsActive = isActive;

    private static string? Clean(string? value, int max)
    {
        value = value?.Trim();
        if (string.IsNullOrEmpty(value)) return null;
        if (value.Length > max) throw new BusinessRuleException($"Tối đa {max} ký tự.");
        return value;
    }
}

/// <summary>An item of one shop's list.</summary>
public class ShopMasterItem : MasterDataFields
{
    private ShopMasterItem() { }

    public ShopMasterItem(Guid shopId, MasterDataKind kind, Guid? systemItemId = null)
    {
        ShopId = shopId;
        Kind = kind;
        SystemItemId = systemItemId;
    }

    public Guid ShopId { get; private set; }
    // Shelf: the branch / warehouse it stands in
    public Guid? WarehouseId { get; private set; }
    // Copied from the platform list ("Thêm mới từ dữ liệu có sẵn")
    public Guid? SystemItemId { get; private set; }

    public void Update(string? code, string name, string? hex, string? group, string? baseUnit, decimal? conversionFactor,
        Guid? warehouseId, string? location, bool isActive, int sortOrder)
    {
        Apply(code, name, hex, group, baseUnit, conversionFactor, location, isActive, sortOrder);
        WarehouseId = Kind == MasterDataKind.Shelf ? warehouseId : null;
    }

    /// <summary>A shop's copy of a system item; a shelf goes to <paramref name="warehouseId"/>, the shop's branch (Phase 17 item 9).</summary>
    public static ShopMasterItem CopyOf(Guid shopId, SystemMasterItem source, Guid? warehouseId = null)
    {
        var item = new ShopMasterItem(shopId, source.Kind, source.Id);
        item.Update(source.Code, source.Name, source.Hex, source.Group, source.BaseUnit, source.ConversionFactor, warehouseId, source.Location, true,
            source.SortOrder);
        return item;
    }
}

/// <summary>The platform's shared list a shop copies from (danh mục chung hệ thống).</summary>
public class SystemMasterItem : MasterDataFields
{
    private SystemMasterItem() { }

    public SystemMasterItem(MasterDataKind kind) => Kind = kind;

    public void Update(string? code, string name, string? hex, string? group, string? baseUnit, decimal? conversionFactor,
        string? location, bool isActive, int sortOrder) =>
        Apply(code, name, hex, group, baseUnit, conversionFactor, location, isActive, sortOrder);
}
