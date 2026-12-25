using System.Text;

namespace OddPdfs.Engine.Viewing;

/// <summary>How letters look that were drawn together.</summary>
/// <param name="Size">In points, as it is seen on the page.</param>
/// <param name="Family">The name of the font without what says that it is bold.</param>
/// <param name="Color">Red, green, and blue in one number.</param>
/// <param name="Angle">0 for text that runs as usual.</param>
/// <param name="IsHidden">It is there to be searched, behind the picture of a scanned page.</param>
internal sealed record LetterStyle(double Size, bool IsBold, bool IsItalic, string Family, int Color, double Angle, bool IsHidden)
{
    public static readonly LetterStyle Plain = new(10, false, false, "", 0, 0, false);
}

/// <param name="Looks">One for each letter of the text.</param>
/// <param name="Baselines">The line that each letter stands on, counted from the top of the page.</param>
internal sealed record PageLetters(PageText Text, LetterStyle[] Looks, double[] Baselines);

/// <summary>A straight line, a filled area, a picture, or anything else that is drawn.</summary>
internal enum DrawnKind { Line, Area, Drawing, Picture }

/// <param name="Color">What it is filled with: red, green, and blue in one number.</param>
internal sealed record PageMark(DrawnKind Kind, RectD Area, int Color);

/// <summary>Makes a name that another program knows of what a PDF calls a font.</summary>
internal static class FontNames
{
    private static readonly (string Start, string Family)[] Known =
    [
        ("timesnewroman", "Times New Roman"), ("times", "Times New Roman"), ("nimbusrom", "Times New Roman"), ("helveticaneue", "Helvetica Neue"), ("helvetica", "Arial"), ("arialnarrow", "Arial Narrow"), ("arial", "Arial"), ("nimbussan", "Arial"),
        ("couriernew", "Courier New"), ("courier", "Courier New"), ("nimbusmon", "Courier New"), ("cmtt", "Courier New"), ("cmss", "Arial"), ("cmr", "Times New Roman"), ("cmbx", "Times New Roman"), ("cmti", "Times New Roman"), ("sfrm", "Times New Roman"),
        ("symbol", "Symbol"), ("wingdings", "Wingdings"), ("segoeui", "Segoe UI")
    ];

    private static readonly string[] Bold = ["bold", "black", "heavy", "semibold", "demi", "cmbx", "-bd", "extrabd"], Italic = ["italic", "oblique", "slanted", "cmti", "-it", "kursiv"];
    private static readonly string[] Styles = ["bold", "italic", "oblique", "regular", "roman", "medium", "light", "semibold", "black", "heavy", "book", "identity"];

    public static (string Family, bool Bold, bool Italic) Read(string name, int flags, int weight)
    {
        // A part of a font has six capital letters in front of its name.
        if (name.Length > 7 && name[6] == '+')
            name = name[7..];
        string small = name.ToLowerInvariant();
        const int isFixed = 1, isItalic = 1 << 6, isBold = 1 << 18;
        bool bold = Bold.Any(small.Contains) || (flags & isBold) != 0 || weight >= 700 && !small.Contains("regular"), italic = Italic.Any(small.Contains) || (flags & isItalic) != 0;
        string plain = small.Replace(" ", "");
        foreach (var (start, family) in Known)
            if (plain.StartsWith(start, StringComparison.Ordinal))
                return (family, bold, italic);
        if (plain.Length == 0 || plain.Any(letter => letter < ' ') || char.IsDigit(plain[0]) || plain[0] is 'f' or 't' && plain.Skip(1).All(char.IsDigit))
            return ((flags & isFixed) != 0 ? "Courier New" : "", bold, italic);

        // "NotoSans-SemiBold" is Noto Sans, and "Georgia,Bold" is Georgia.
        int cut = name.IndexOfAny(['-', ',']);
        string first = cut > 0 ? name[..cut] : name;
        foreach (string end in (string[])["PSMT", "MT", "PS"])
            if (first.Length > end.Length + 2 && first.EndsWith(end, StringComparison.Ordinal))
                first = first[..^end.Length];
        var words = new StringBuilder();
        for (int i = 0; i < first.Length; i++)
        {
            if (i > 0 && char.IsUpper(first[i]) && (char.IsLower(first[i - 1]) || i + 1 < first.Length && char.IsLower(first[i + 1]) && char.IsUpper(first[i - 1])))
                words.Append(' ');
            words.Append(first[i] is >= ' ' and not ('_' or '+') ? first[i] : ' ');
        }

        var kept = words.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (kept.Count > 1 && Styles.Contains(kept[^1].ToLowerInvariant()))
            kept.RemoveAt(kept.Count - 1);
        string made = string.Join(' ', kept);
        return (made.Length is > 0 and < 32 ? made : "", bold, italic);
    }
}
