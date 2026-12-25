using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using FontFamily = System.Windows.Media.FontFamily;
using FlowDirection = System.Windows.FlowDirection;
using Point = System.Windows.Point;

namespace OddPdfs.UI;

internal static partial class Letters
{
    private const string Usual = "Segoe UI, Arial Unicode MS, Global User Interface";

    private static FormattedText Lay(string text, string? handwriting, double size)
    {
        string fonts = AppContext.BaseDirectory + Path.Combine("Assets", "Fonts") + Path.DirectorySeparatorChar;
        var family = handwriting is null ? new FontFamily(Usual) : new FontFamily(new Uri(fonts), "./#" + handwriting + ", " + Usual);
        return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, System.Windows.Media.Brushes.Black, 1);
    }

    public static double Measure(string text, string? handwriting, double size) => Lay(text, handwriting, size).WidthIncludingTrailingWhitespace;

    /// <summary>The path of the letters, standing on the line from 0, 0, where down is larger.</summary>
    public static string OutlineOf(string text, string? handwriting, double size)
    {
        var laid = Lay(text, handwriting, size);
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
