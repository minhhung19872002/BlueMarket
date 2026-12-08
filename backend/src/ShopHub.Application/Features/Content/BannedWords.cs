using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ShopHub.Application.Abstractions;
using ShopHub.Application.Common;
using ShopHub.Application.SystemConfig;

namespace ShopHub.Application.Features.Content;

/// <summary>
/// Từ ngữ cấm (UC36 bình luận, 7.4 chat): words from CONTENT.BANNED_WORDS are masked with "*" wherever they appear as whole
/// words, accents and case ignored ("Lừa đảo", "lua dao"). The text is kept otherwise; the caller learns whether it masked.
/// </summary>
public sealed partial class BannedWordFilter(ISystemParameters parameters)
{
    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex WordRegex();

    public async Task<(string Text, bool Masked)> MaskAsync(string text, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(text)) return (text, false);
        List<string> list;
        try
        {
            list = JsonSerializer.Deserialize<List<string>>(await parameters.GetStringAsync(ParameterKeys.ContentBannedWords, ct)) ?? [];
        }
        catch (JsonException)
        {
            return (text, false);
        }
        return Mask(text, list);
    }

    public static (string Text, bool Masked) Mask(string text, IEnumerable<string> bannedWords)
    {
        var phrases = bannedWords.Select(w => Slug.Fold(w).Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(p => p.Length > 0).ToList();
        if (phrases.Count == 0) return (text, false);
        var words = WordRegex().Matches(text).Select(m => (m.Index, m.Length, Folded: Slug.Fold(m.Value))).ToList();
        var chars = new StringBuilder(text);
        var masked = false;
        for (var i = 0; i < words.Count; i++)
        {
            foreach (var phrase in phrases)
            {
                if (i + phrase.Length > words.Count) continue;
                var hit = true;
                for (var j = 0; j < phrase.Length && hit; j++) hit = words[i + j].Folded == phrase[j];
                if (!hit) continue;
                var start = words[i].Index;
                var end = words[i + phrase.Length - 1].Index + words[i + phrase.Length - 1].Length;
                for (var c = start; c < end; c++)
                    if (!char.IsWhiteSpace(chars[c])) chars[c] = '*';
                masked = true;
            }
        }
        return (chars.ToString(), masked);
    }
}
