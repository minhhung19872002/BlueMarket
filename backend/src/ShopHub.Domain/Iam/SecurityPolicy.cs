using System.Net;
using System.Net.Sockets;
using ShopHub.Domain.Common;

namespace ShopHub.Domain.Iam;

/// <summary>
/// A previous password hash of a user (ATTT 1.3b: a new password may not repeat the last N).
/// </summary>
public class PasswordHistory : Entity
{
    private PasswordHistory() { }

    public PasswordHistory(Guid userId, string passwordHash, DateTimeOffset createdAt)
    {
        UserId = userId;
        PasswordHash = passwordHash;
        CreatedAt = createdAt;
    }

    public Guid UserId { get; private set; }
    public string PasswordHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; }
}

/// <summary>
/// A permission granted to or withdrawn from one user on top of their roles (UC02 "Phân quyền cho người dùng").
/// Effective permissions = (role permissions ∪ grants) − denies.
/// </summary>
public class UserPermission
{
    private UserPermission() { }

    public UserPermission(Guid userId, string permissionCode, bool isGranted)
    {
        UserId = userId;
        PermissionCode = permissionCode;
        IsGranted = isGranted;
    }

    public Guid UserId { get; private set; }
    public string PermissionCode { get; private set; } = string.Empty;
    public bool IsGranted { get; private set; }
}

/// <summary>
/// One allowed address range for the administration API (ATTT 2.2). While at least one active rule exists,
/// /api/admin/* only answers requests from a matching address.
/// </summary>
public class AdminIpRule : AuditableEntity
{
    private AdminIpRule() { }

    public AdminIpRule(string cidr, string? note)
    {
        Cidr = NormaliseCidr(cidr);
        Note = note?.Trim();
        IsActive = true;
    }

    public string Cidr { get; private set; } = string.Empty;
    public string? Note { get; private set; }
    public bool IsActive { get; private set; }

    public void Update(string cidr, string? note, bool isActive)
    {
        Cidr = NormaliseCidr(cidr);
        Note = note?.Trim();
        IsActive = isActive;
    }

    public bool Matches(IPAddress address) => CidrRange.Parse(Cidr).Contains(address);

    /// <summary>"10.0.0.5" → "10.0.0.5/32"; "10.0.0.0/8" kept. Throws on anything else.</summary>
    public static string NormaliseCidr(string value) => CidrRange.Parse(value).ToString();
}

/// <summary>An IPv4/IPv6 network in CIDR notation.</summary>
public readonly record struct CidrRange(IPAddress Network, int PrefixLength)
{
    public static CidrRange Parse(string value)
    {
        var text = (value ?? string.Empty).Trim();
        var slash = text.IndexOf('/');
        var addressText = slash < 0 ? text : text[..slash];
        if (!IPAddress.TryParse(addressText, out var address))
            throw new BusinessRuleException("Địa chỉ IP không hợp lệ.");
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();

        var maxPrefix = address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128;
        var prefix = maxPrefix;
        if (slash >= 0 && (!int.TryParse(text[(slash + 1)..], out prefix) || prefix < 0 || prefix > maxPrefix))
            throw new BusinessRuleException($"Độ dài tiền tố mạng phải từ 0 đến {maxPrefix}.");

        return new CidrRange(Mask(address, prefix), prefix);
    }

    public bool Contains(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily != Network.AddressFamily) return false;
        return Mask(address, PrefixLength).Equals(Network);
    }

    public override string ToString() => $"{Network}/{PrefixLength}";

    private static IPAddress Mask(IPAddress address, int prefix)
    {
        var bytes = address.GetAddressBytes();
        for (var i = 0; i < bytes.Length; i++)
        {
            var bits = Math.Clamp(prefix - i * 8, 0, 8);
            bytes[i] &= (byte)(0xFF << (8 - bits));
        }
        return new IPAddress(bytes);
    }
}

public static class SecurityAuditActions
{
    public const string Login = "LOGIN";
    public const string LoginFailed = "LOGIN_FAILED";
    public const string Logout = "LOGOUT";
    public const string PasswordChanged = "PASSWORD_CHANGED";
    public const string PasswordExpired = "PASSWORD_EXPIRED";
    public const string AdminIpBlocked = "ADMIN_IP_BLOCKED";
    public const string TwoFactorEnabled = "TWO_FACTOR_ENABLED";
    public const string TwoFactorDisabled = "TWO_FACTOR_DISABLED";
    public const string StaffCreated = "STAFF_CREATED";
    public const string SecretChanged = "SECRET_CHANGED";
    public const string ShopCreated = "SHOP_CREATED";
    public const string StaffUpdated = "STAFF_UPDATED";
    public const string StaffDeleted = "STAFF_DELETED";
    public const string ShopUpdated = "SHOP_UPDATED";
    public const string ShopDeleted = "SHOP_DELETED";
    // ATTT 2.1: a session closed by the server after SECURITY.IDLE_TIMEOUT_MINUTES without a request
    public const string SessionIdleTimeout = "SESSION_IDLE_TIMEOUT";
    // A biometric unlock on the phone re-authenticated an idle session
    public const string SessionReauthenticated = "SESSION_REAUTH";
    // HSMT 3.2.5 d: an OTP request refused as abuse (limit, blocked network / region), once per number and reason per window
    public const string OtpAbuse = "OTP_ABUSE";
}

/// <summary>UC03: work details of an operator / TLĐ staff account (one per user).</summary>
public class StaffProfile : AuditableEntity
{
    private StaffProfile() { }

    public StaffProfile(Guid userId, string? department, string? position)
    {
        UserId = userId;
        Update(department, position);
    }

    public Guid UserId { get; private set; }
    public string? Department { get; private set; }
    public string? Position { get; private set; }

    public void Update(string? department, string? position)
    {
        Department = string.IsNullOrWhiteSpace(department) ? null : department.Trim();
        Position = string.IsNullOrWhiteSpace(position) ? null : position.Trim();
    }
}
