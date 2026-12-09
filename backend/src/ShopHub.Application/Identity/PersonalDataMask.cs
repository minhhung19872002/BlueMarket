using System.Text.RegularExpressions;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Security;

namespace ShopHub.Application.Identity;

/// <summary>
/// NĐ 13/2023 (Phase 15 A3): back-office screens show a person's phone number in full only to holders of
/// <see cref="Permissions.PiiViewFull"/>; everyone else gets "0912***678". CCCD numbers are never shown in full (KYC:
/// last 4 digits; member CCCD is not returned at all). Searching by the full number still works for everyone.
/// </summary>
public static partial class PersonalDataMask
{
    public static bool SeesFullPersonalData(this ICurrentUser user) => user.HasPermission(Permissions.PiiViewFull);

    public static string? PhoneFor(this ICurrentUser user, string? phone) =>
        phone is null ? null : user.SeesFullPersonalData() ? phone : Identifiers.MaskPhone(phone);

    /// <summary>
    /// What a masked screen sends back when the phone field was not touched (e.g. UC03 "Sửa" by someone who sees
    /// "0912***678"): the stored number is kept.
    /// </summary>
    public static bool IsMaskedPhone(string? value) => value is not null && Masked().IsMatch(value.Trim());

    [GeneratedRegex(@"^\d{4}\*{3}\d{3}$")]
    private static partial Regex Masked();
}
