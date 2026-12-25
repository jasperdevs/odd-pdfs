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
        var path = new StringBuilder();
        void Add(char command, params Point[] points)
        {
            path.Append(command);
            foreach (var p in points)
                path.Append(CultureInfo.InvariantCulture, $"{p.X:0.###} {p.Y:0.###} ");
        }

        foreach (var figure in PathGeometry.CreateFromGeometry(laid.BuildGeometry(new Point(0, -laid.Baseline))).Figures)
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
