using System.Collections.Concurrent;
using OddPdfs.Engine.Editing;
using OddSnap.Toolkit;
using SkiaSharp;
using TextLine = OddSnap.Toolkit.TextLine;

namespace OddPdfs.UI;

internal static partial class Letters
{
    private static readonly ConcurrentDictionary<string, SKTypeface> Fonts = new();

    /// <summary>The fonts for text of one's own, which every system has under other names. The first one that is there is used.</summary>
    public static string FamilyOf(LetterKind kind) => kind switch
    {
        LetterKind.Serif => "Times New Roman, Liberation Serif, Nimbus Roman, Noto Serif, DejaVu Serif, " + FontLibrary.DefaultFamily,
        LetterKind.Typewriter => "Courier New, Liberation Mono, Nimbus Mono PS, Noto Sans Mono, DejaVu Sans Mono, " + FontLibrary.DefaultFamily,
        _ => FontLibrary.DefaultFamily
    };

    private static SKFont Font(string? handwriting, double size, TextLook look)
    {
        var typeface = handwriting is null
            ? FamilyOf(look.Kind).Split(", ").Select(name => FontLibrary.Find(name, look.IsBold, false)).FirstOrDefault(found => found is not null) ?? SKTypeface.Default
            : Fonts.GetOrAdd(handwriting, name => SKTypeface.FromFile(Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", Handwriting.First(font => font.Family == name).File)) ?? SKTypeface.Default);
        return new SKFont(typeface, (float)size) { Hinting = SKFontHinting.None, Subpixel = true };
    }

    public static double Measure(string text, string? handwriting, double size, TextLook look = default) => new TextLine(text, Font(handwriting, size, look)).Width;

    public static (double Above, double Line) LineOf(TextLook look)
    {
        using var font = Font(null, 100, look);
        return (-font.Metrics.Ascent / 100, (font.Metrics.Descent + font.Metrics.Leading - font.Metrics.Ascent) / 100);
    }

    /// <summary>A letter of the installed font with this name, for a size of 1000, or null.</summary>
    private static (string Path, double Width)? InstalledLetter(string family, bool isBold, bool isItalic, string letter)
    {
        if (FontLibrary.Find(family, isBold, isItalic) is not { } typeface || !typeface.FamilyName.Equals(family, StringComparison.OrdinalIgnoreCase) || typeface.IsBold != isBold || typeface.IsItalic != isItalic || !MayGoIntoFiles(typeface))
            return null;
        using var font = new SKFont(typeface, 1000) { Hinting = SKFontHinting.None, Subpixel = true };
        var glyphs = font.GetGlyphs(letter);
        if (glyphs.Length != 1 || glyphs[0] == 0)
            return null;
        using var path = font.GetGlyphPath(glyphs[0]);
        return (path is null || path.IsEmpty ? "" : path.ToSvgPathData(), font.GetGlyphWidths(glyphs)[0]);
    }

    /// <summary>What the maker of a font says about putting it into files that are changed later.</summary>
    private static bool MayGoIntoFiles(SKTypeface typeface) => typeface.TryGetTableData(0x4F532F32, out var about) && about.Length > 9 && (about[8] << 8 | about[9]) is var says && ((says & 0xF) == 0 || (says & 8) != 0) && (says & 0x300) == 0;

    /// <summary>The path of the letters, standing on the line from 0, 0, where down is larger.</summary>
    public static string OutlineOf(string text, string? handwriting, double size, TextLook look = default)
    {
        using var path = new SKPath();
        new TextLine(text, Font(handwriting, size, look)).AddTo(path, 0, 0);
        return path.IsEmpty ? "" : path.ToSvgPathData();
    }
}
