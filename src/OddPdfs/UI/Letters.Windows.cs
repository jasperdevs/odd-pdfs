using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using OddPdfs.Engine.Editing;
using FontFamily = System.Windows.Media.FontFamily;
using FlowDirection = System.Windows.FlowDirection;
using Point = System.Windows.Point;

namespace OddPdfs.UI;

internal static partial class Letters
{
    private const string Usual = "Segoe UI, Arial Unicode MS, Global User Interface";

    /// <summary>The fonts for text of one's own. The first one that is there is used, for each letter.</summary>
    public static string FamilyOf(LetterKind kind) => kind switch { LetterKind.Serif => "Times New Roman, " + Usual, LetterKind.Typewriter => "Courier New, " + Usual, _ => Usual };

    private static FormattedText Lay(string text, string? handwriting, double size, TextLook look)
    {
        string fonts = AppContext.BaseDirectory + Path.Combine("Assets", "Fonts") + Path.DirectorySeparatorChar;
        var family = handwriting is null ? new FontFamily(FamilyOf(look.Kind)) : new FontFamily(new Uri(fonts), "./#" + handwriting + ", " + Usual);
        return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(family, FontStyles.Normal, look.IsBold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), size, System.Windows.Media.Brushes.Black, 1);
    }

    public static double Measure(string text, string? handwriting, double size, TextLook look = default) => Lay(text, handwriting, size, look).WidthIncludingTrailingWhitespace;

    public static (double Above, double Line) LineOf(TextLook look) => Lay("x", null, 100, look) is var laid ? (laid.Baseline / 100, laid.Height / 100) : default;

    /// <summary>The path of the letters, standing on the line from 0, 0, where down is larger.</summary>
    public static string OutlineOf(string text, string? handwriting, double size, TextLook look = default)
    {
        var laid = Lay(text, handwriting, size, look);
        return PathOf(laid.BuildGeometry(new Point(0, -laid.Baseline)));
    }

    private static readonly ConcurrentDictionary<(string, bool, bool), GlyphTypeface?> Installed = new();

    /// <summary>A letter of the installed font with this name, for a size of 1000, or null.</summary>
    private static (string Path, double Width)? InstalledLetter(string family, bool isBold, bool isItalic, string letter)
    {
        var font = Installed.GetOrAdd((family, isBold, isItalic), _ =>
            new Typeface(new FontFamily(family), isItalic ? FontStyles.Italic : FontStyles.Normal, isBold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var found)
            && found.StyleSimulations == StyleSimulations.None && found.FamilyNames.Values.Concat(found.Win32FamilyNames.Values).Contains(family, StringComparer.OrdinalIgnoreCase)
            && found.EmbeddingRights is FontEmbeddingRight.Installable or FontEmbeddingRight.Editable ? found : null);
        if (font is null || letter.Length == 0 || char.ConvertToUtf32(letter, 0) is var code && code >= 0x10000 != (letter.Length == 2) || letter.Length > 2 || !font.CharacterToGlyphMap.TryGetValue(code, out ushort glyph) || glyph == 0)
            return null;
        return (PathOf(font.GetGlyphOutline(glyph, 1000, 1000)), font.AdvanceWidths[glyph] * 1000);
    }

    private static string PathOf(Geometry shape)
    {
        var path = new StringBuilder();
        void Add(char command, params Point[] points)
        {
            path.Append(command);
            foreach (var p in points)
                path.Append(CultureInfo.InvariantCulture, $"{p.X:0.###} {p.Y:0.###} ");
        }

        foreach (var figure in PathGeometry.CreateFromGeometry(shape).Figures)
        {
            Add('M', figure.StartPoint);
            foreach (var part in figure.Segments)
            {
                switch (part)
                {
                    case LineSegment line: Add('L', line.Point); break;
                    case PolyLineSegment lines: Add('L', [.. lines.Points]); break;
                    case BezierSegment curve: Add('C', curve.Point1, curve.Point2, curve.Point3); break;
                    case PolyBezierSegment curves:
                        for (int i = 0; i + 2 < curves.Points.Count; i += 3)
                            Add('C', curves.Points[i], curves.Points[i + 1], curves.Points[i + 2]);
                        break;
                    case QuadraticBezierSegment curve: Add('Q', curve.Point1, curve.Point2); break;
                    case PolyQuadraticBezierSegment curves:
                        for (int i = 0; i + 1 < curves.Points.Count; i += 2)
                            Add('Q', curves.Points[i], curves.Points[i + 1]);
                        break;
                }
            }

            path.Append('Z');
        }

        return path.ToString();
    }
}
