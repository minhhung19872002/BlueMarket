namespace ShopHub.Application.Common;

/// <summary>Số tiền bằng chữ on phiếu thu / phiếu chi: 1.250.000 → "Một triệu hai trăm năm mươi nghìn đồng".</summary>
public static class VietnameseNumber
{
    private static readonly string[] Digits = ["không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín"];
    private static readonly string[] Groups = ["", " nghìn", " triệu", " tỷ", " nghìn tỷ", " triệu tỷ"];

    public static string Words(long n)
    {
        if (n == 0) return "Không";
        var negative = n < 0;
        var value = (ulong)Math.Abs(n);
        var parts = new List<string>();
        var groups = new List<int>();
        while (value > 0)
        {
            groups.Add((int)(value % 1000));
            value /= 1000;
        }
        for (var i = groups.Count - 1; i >= 0; i--)
        {
            if (groups[i] == 0) continue;
            // A middle group under 100 reads "không trăm …" (một triệu không trăm năm nghìn)
            parts.Add(Triple(groups[i], full: i < groups.Count - 1) + Groups[i]);
        }
        var text = string.Join(" ", parts);
        if (negative) text = "âm " + text;
        return char.ToUpper(text[0]) + text[1..];
    }

    public static string Money(long n) => Words(n) + " đồng";

    private static string Triple(int n, bool full)
    {
        var h = n / 100;
        var t = n / 10 % 10;
        var u = n % 10;
        var words = new List<string>();
        if (h > 0 || full) words.Add(Digits[h] + " trăm");
        if (t == 0)
        {
            if (u > 0 && words.Count > 0) words.Add("lẻ");
        }
        else if (t == 1) words.Add("mười");
        else words.Add(Digits[t] + " mươi");
        if (u > 0)
        {
            words.Add(u switch
            {
                1 when t > 1 => "mốt",
                4 when t > 1 => "tư",
                5 when t > 0 => "lăm",
                _ => Digits[u],
            });
        }
        return string.Join(" ", words);
    }
}
