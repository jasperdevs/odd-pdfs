using System.Globalization;
using System.Text.RegularExpressions;
using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Commands;

/// <summary>Colors as people write them.</summary>
internal static class Colors
{
    // The ones of the window. Those for marking are light, so that the text under them can be read.
    private static readonly Dictionary<string, string> Marks = new(StringComparer.OrdinalIgnoreCase) { ["yellow"] = "#FFD84D", ["green"] = "#A6E36B", ["blue"] = "#7FD3FF", ["pink"] = "#FF9EC4", ["orange"] = "#FFB26B" };
    private static readonly Dictionary<string, string> Pens = new(StringComparer.OrdinalIgnoreCase) { ["black"] = "#000000", ["red"] = "#E03131", ["blue"] = "#0B57D0", ["green"] = "#137A3F", ["orange"] = "#E4570F", ["purple"] = "#7B2FBE" };

    public static Ink? Read(string text)
    {
        string digits = text.TrimStart('#');
        return digits.Length == 6 && int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int all) ? new Ink((byte)(all >> 16), (byte)(all >> 8), (byte)all) : null;
    }

    /// <param name="otherwise">The color that is set in the window.</param>
    public static Ink Of(Run run, string otherwise, bool marks = false)
    {
        string typed = run.Value("--color") ?? otherwise;
        var names = marks ? Marks : Pens;
        return Read(names.GetValueOrDefault(typed) ?? (marks ? Pens : Marks).GetValueOrDefault(typed) ?? typed)
            ?? throw new Mistake($"--color needs {string.Join(", ", names.Keys)}, or a number such as #1F3FA8, not \"{typed}\".");
    }

    public static string Write(Ink ink) => $"#{ink.R:X2}{ink.G:X2}{ink.B:X2}";
}

/// <summary>Places on a page: 72,100 in points, 20mm,3cm, 1in,2in, or 50%,90%, always from the top left.</summary>
internal static partial class Places
{
    [GeneratedRegex(@"^(-?[0-9]+(?:\.[0-9]+)?)(mm|cm|in|pt|%)?$", RegexOptions.IgnoreCase)]
    private static partial Regex Number();

    private static double? Length(string text, double whole)
    {
        if (Number().Match(text.Trim()) is not { Success: true } match)
            return null;
        double number = double.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
        return match.Groups[2].Value.ToLowerInvariant() switch { "mm" => number * 72 / 25.4, "cm" => number * 72 / 2.54, "in" => number * 72, "%" => number * whole / 100, _ => number };
    }

    public static double Length(string option, string text, double whole) => Length(text, whole) is { } length and > 0 ? length
        : throw new Mistake($"{option} needs a length such as 150, 50mm, 2in, or 30%, not \"{text}\".");

    public static PointD Point(string option, string text, PageShape page)
    {
        var parts = text.Split(',');
        return parts.Length == 2 && Length(parts[0], page.Width) is { } x && Length(parts[1], page.Height) is { } y ? new PointD(x, y)
            : throw new Mistake($"{option} needs a place such as 72,100, 20mm,30mm, or 50%,90%, counted from the top left, not \"{text}\".");
    }

    /// <summary>PAGE:X,Y,WIDTH,HEIGHT</summary>
    public static (int Page, RectD Area) Area(string option, string text, PdfView view)
    {
        var parts = text.Split(':', 2);
        if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int page) && page >= 1 && page <= view.PageCount)
        {
            var shape = view.GetShape(page - 1);
            var sides = parts[1].Split(',');
            if (sides.Length == 4 && Length(sides[0], shape.Width) is { } x && Length(sides[1], shape.Height) is { } y && Length(sides[2], shape.Width) is { } width and > 0 && Length(sides[3], shape.Height) is { } height and > 0)
                return (page - 1, new RectD(x, y, x + width, y + height));
        }

        throw new Mistake($"{option} needs a page and an area such as 1:20mm,30mm,50mm,8mm (from the left, from the top, width, height), not \"{text}\".");
    }

    /// <summary>One page: its number, or "last".</summary>
    public static int Page(Run run, int count)
    {
        if (run.Value("--page") is not { } text)
            return 0;
        return text.Equals("last", StringComparison.OrdinalIgnoreCase) ? count - 1
            : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int page) && page >= 1 && page <= count ? page - 1
            : throw new Mistake($"--page needs a number from 1 to {count}, or last, not \"{text}\".");
    }

    /// <summary>Several pages, or all of them when nobody says which.</summary>
    public static IReadOnlyList<int> Pages(Run run, int count, bool needed = false)
    {
        if (run.Value("--pages") is not { } text)
            return needed ? throw new Mistake("Which pages? Add --pages, such as --pages 1-3,7.") : [.. Enumerable.Range(0, count)];
        return PageRanges.Read(text, count) ?? throw new Mistake($"--pages needs numbers from 1 to {count} such as 1-3,7, not \"{text}\".");
    }
}
