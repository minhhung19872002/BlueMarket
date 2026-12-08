using System.Globalization;
using System.Text;

namespace ShopHub.Reporting;

/// <summary>
/// Code 39 barcode as SVG (tracking numbers and order codes are upper-case letters and digits). Each symbol is 9
/// elements — bar, space, bar… — of which exactly 3 are wide; symbols are separated by one narrow space and the
/// data is framed by the '*' start/stop symbol.
/// </summary>
public static class Code39
{
    // n = narrow, w = wide (ratio 1 : 2.5)
    public static readonly IReadOnlyDictionary<char, string> Patterns = new Dictionary<char, string>
    {
        ['0'] = "nnnwwnwnn", ['1'] = "wnnwnnnnw", ['2'] = "nnwwnnnnw", ['3'] = "wnwwnnnnn", ['4'] = "nnnwwnnnw",
        ['5'] = "wnnwwnnnn", ['6'] = "nnwwwnnnn", ['7'] = "nnnwnnwnw", ['8'] = "wnnwnnwnn", ['9'] = "nnwwnnwnn",
        ['A'] = "wnnnnwnnw", ['B'] = "nnwnnwnnw", ['C'] = "wnwnnwnnn", ['D'] = "nnnnwwnnw", ['E'] = "wnnnwwnnn",
        ['F'] = "nnwnwwnnn", ['G'] = "nnnnnwwnw", ['H'] = "wnnnnwwnn", ['I'] = "nnwnnwwnn", ['J'] = "nnnnwwwnn",
        ['K'] = "wnnnnnnww", ['L'] = "nnwnnnnww", ['M'] = "wnwnnnnwn", ['N'] = "nnnnwnnww", ['O'] = "wnnnwnnwn",
        ['P'] = "nnwnwnnwn", ['Q'] = "nnnnnnwww", ['R'] = "wnnnnnwwn", ['S'] = "nnwnnnwwn", ['T'] = "nnnnwnwwn",
        ['U'] = "wwnnnnnnw", ['V'] = "nwwnnnnnw", ['W'] = "wwwnnnnnn", ['X'] = "nwnnwnnnw", ['Y'] = "wwnnwnnnn",
        ['Z'] = "nwwnwnnnn", ['-'] = "nwnnnnwnw", ['.'] = "wwnnnnwnn", [' '] = "nwwnnnwnn", ['*'] = "nwnnwnwnn",
    };

    /// <summary>Bar widths in modules (bars at even indexes), quiet zones excluded.</summary>
    public static IReadOnlyList<double> Modules(string data)
    {
        var text = data.ToUpperInvariant();
        if (text.Any(c => c == '*' || !Patterns.ContainsKey(c))) throw new ArgumentException($"Không mã hoá được \"{data}\" bằng Code 39.", nameof(data));
        var widths = new List<double>();
        foreach (var c in $"*{text}*")
        {
            if (widths.Count > 0) widths.Add(1);
            widths.AddRange(Patterns[c].Select(e => e == 'w' ? 2.5 : 1.0));
        }
        return widths;
    }

    public static string Svg(string data, double height = 40)
    {
        var modules = Modules(data);
        var quiet = 10.0;
        var total = modules.Sum() + quiet * 2;
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture,
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {total:0.##} {height:0.##}\" preserveAspectRatio=\"none\">");
        var x = quiet;
        for (var i = 0; i < modules.Count; i++)
        {
            if (i % 2 == 0) sb.Append(CultureInfo.InvariantCulture, $"<rect x=\"{x:0.##}\" y=\"0\" width=\"{modules[i]:0.##}\" height=\"{height:0.##}\" fill=\"black\"/>");
            x += modules[i];
        }
        sb.Append("</svg>");
        return sb.ToString();
    }
}

/// <summary>
/// Code 128 (set B: printable ASCII) as SVG — SKU codes and EAN-like barcodes of the shop's goods (UC23–UC25 "In barcode").
/// Each symbol is 6 elements (bar, space…) of 11 modules; the stop symbol has 7 elements, 13 modules.
/// </summary>
public static class Code128
{
    public static readonly string[] Patterns =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
        "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
        "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
        "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
        "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
        "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
        "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
        "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
        "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
        "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    public const int StartB = 104;
    public const int Stop = 106;

    /// <summary>Symbol values: start B, the data, the checksum, stop.</summary>
    public static IReadOnlyList<int> Symbols(string data)
    {
        if (data.Length == 0 || data.Any(c => c is < ' ' or > '~')) throw new ArgumentException($"Không mã hoá được \"{data}\" bằng Code 128.", nameof(data));
        var values = new List<int> { StartB };
        values.AddRange(data.Select(c => c - 32));
        var sum = StartB;
        for (var i = 1; i < values.Count; i++) sum += values[i] * i;
        values.Add(sum % 103);
        values.Add(Stop);
        return values;
    }

    public static IReadOnlyList<int> Modules(string data) => Symbols(data).SelectMany(v => Patterns[v].Select(c => c - '0')).ToList();

    public static string Svg(string data, double height = 40)
    {
        var modules = Modules(data);
        const double quiet = 10;
        var total = modules.Sum() + quiet * 2;
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture,
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {total:0.##} {height:0.##}\" preserveAspectRatio=\"none\">");
        var x = quiet;
        for (var i = 0; i < modules.Count; i++)
        {
            if (i % 2 == 0) sb.Append(CultureInfo.InvariantCulture, $"<rect x=\"{x:0.##}\" y=\"0\" width=\"{modules[i]}\" height=\"{height:0.##}\" fill=\"black\"/>");
            x += modules[i];
        }
        sb.Append("</svg>");
        return sb.ToString();
    }
}
