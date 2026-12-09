using ShopHub.Application.Features.Media;

namespace ShopHub.Api.Common;

/// <summary>Kinds of content an upload endpoint accepts, judged by the bytes (magic numbers), never by name or Content-Type.</summary>
[Flags]
public enum UploadKinds
{
    Image = 1,  // JPEG, PNG, GIF, WebP
    Mp4 = 2,
    Pdf = 4,
    Xlsx = 8,   // a zip package
    Csv = 16,   // plain text without NUL bytes
}

/// <summary>
/// ATTT cấp độ 2 – 4.1 (Phase 15 A3): the one door every <see cref="IFormFile"/> goes through — present, within its size,
/// and its first bytes are one of the accepted kinds (a file named .xlsx must really be a zip, a .csv must be text).
/// A source-scan test (<c>UploadEndpointTests</c>) fails the build of any endpoint taking a file without calling it.
/// Failures are a 400 on the field "file" with a Vietnamese message.
/// </summary>
public static class UploadedFile
{
    public static async Task<byte[]> ReadAsync(IFormFile? file, UploadKinds accepted, string missingMessage, CancellationToken ct,
        long? maxBytes = null, string? tooLargeMessage = null, string? wrongKindMessage = null)
    {
        if (file is null || file.Length == 0) throw Invalid(missingMessage);
        if (maxBytes is { } max && file.Length > max) throw Invalid(tooLargeMessage ?? $"Tệp tối đa {max / 1024 / 1024} MB.");
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var kind = KindOf(bytes);
        var byName = KindOfName(file.FileName);
        if (kind is null || !accepted.HasFlag(kind.Value) || (byName is { } named && accepted.HasFlag(named) && named != kind))
            throw Invalid(wrongKindMessage ?? "Nội dung tệp không đúng định dạng.");
        return bytes;
    }

    /// <summary>What the bytes are, or null when they are none of the kinds an upload may be.</summary>
    public static UploadKinds? KindOf(ReadOnlySpan<byte> bytes) => FileSignature.Sniff(bytes) switch
    {
        SniffedType.Jpeg or SniffedType.Png or SniffedType.Gif or SniffedType.WebP => UploadKinds.Image,
        SniffedType.Mp4 => UploadKinds.Mp4,
        SniffedType.Pdf => UploadKinds.Pdf,
        SniffedType.Zip => UploadKinds.Xlsx,
        _ => FileSignature.IsText(bytes) ? UploadKinds.Csv : null,
    };

    // The extension only narrows: a sheet named .csv must be text, one named .xlsx must be a zip
    private static UploadKinds? KindOfName(string? name) => Path.GetExtension(name ?? "").ToLowerInvariant() switch
    {
        ".xlsx" => UploadKinds.Xlsx,
        ".csv" => UploadKinds.Csv,
        _ => null,
    };

    private static UploadRejectedException Invalid(string message) => new(message);
}

/// <summary>An upload refused by <see cref="UploadedFile"/>: HTTP 400 with the message, also on the field "file".</summary>
public sealed class UploadRejectedException(string message) : Exception(message);
