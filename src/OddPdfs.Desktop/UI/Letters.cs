using System.Collections.Concurrent;
using OddSnap.Toolkit;
using SkiaSharp;

namespace OddPdfs.UI;

internal static partial class Letters
{
    private static readonly ConcurrentDictionary<string, SKTypeface> Fonts = new();

    private static SKFont Font(string? handwriting, double size)
    {
        var typeface = handwriting is null
            ? FontLibrary.Find(FontLibrary.DefaultFamily, false, false) ?? SKTypeface.Default
            : Fonts.GetOrAdd(handwriting, name => SKTypeface.FromFile(Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", Handwriting.First(font => font.Family == name).File)) ?? SKTypeface.Default);
        return new SKFont(typeface, (float)size) { Hinting = SKFontHinting.None, Subpixel = true };
    }

    public static double Measure(string text, string? handwriting, double size) => new TextLine(text, Font(handwriting, size)).Width;

    /// <summary>The path of the letters, standing on the line from 0, 0, where down is larger.</summary>
    public static string OutlineOf(string text, string? handwriting, double size)
    {
        using var path = new SKPath();
        new TextLine(text, Font(handwriting, size)).AddTo(path, 0, 0);
        return path.IsEmpty ? "" : path.ToSvgPathData();
    }
}
