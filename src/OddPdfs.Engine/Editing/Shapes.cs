using System.Globalization;
using System.Text;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Editing;

/// <summary>Lines and curves in the words of PDF.</summary>
internal static class Shapes
{
    private static string N(double value) => PdfWriter.Format(value);

    public static string Oval(double x, double y, double width, double height)
    {
        const double k = 0.5522847498;
        double rx = width / 2, ry = height / 2, cx = x + rx, cy = y + ry;
        return string.Create(CultureInfo.InvariantCulture, $"{N(cx + rx)} {N(cy)} m {N(cx + rx)} {N(cy + ry * k)} {N(cx + rx * k)} {N(cy + ry)} {N(cx)} {N(cy + ry)} c {N(cx - rx * k)} {N(cy + ry)} {N(cx - rx)} {N(cy + ry * k)} {N(cx - rx)} {N(cy)} c {N(cx - rx)} {N(cy - ry * k)} {N(cx - rx * k)} {N(cy - ry)} {N(cx)} {N(cy - ry)} c {N(cx + rx * k)} {N(cy - ry)} {N(cx + rx)} {N(cy - ry * k)} {N(cx + rx)} {N(cy)} c h");
    }

    public static string Rounded(double x, double y, double width, double height, double radius)
    {
        double k = radius * (1 - 0.5522847498), right = x + width, top = y + height;
        return $"{N(x + radius)} {N(y)} m {N(right - radius)} {N(y)} l {N(right - k)} {N(y)} {N(right)} {N(y + k)} {N(right)} {N(y + radius)} c {N(right)} {N(top - radius)} l {N(right)} {N(top - k)} {N(right - k)} {N(top)} {N(right - radius)} {N(top)} c "
            + $"{N(x + radius)} {N(top)} l {N(x + k)} {N(top)} {N(x)} {N(top - k)} {N(x)} {N(top - radius)} c {N(x)} {N(y + radius)} l {N(x)} {N(y + k)} {N(x + k)} {N(y)} {N(x + radius)} {N(y)} c h";
    }

    /// <summary>A line drawn by hand, through all of its points and without corners.</summary>
    public static string Curve(IReadOnlyList<PointD> points)
    {
        if (points.Count == 0)
            return "";
        var path = new StringBuilder($"{N(points[0].X)} {N(points[0].Y)} m");
        if (points.Count < 3)
        {
            // A dot is a line to where it already is. With round ends, that is a dot.
            var end = points[^1];
            return path.Append($" {N(end.X)} {N(end.Y)} l").ToString();
        }

        for (int i = 0; i < points.Count - 1; i++)
        {
            PointD before = points[Math.Max(0, i - 1)], from = points[i], to = points[i + 1], after = points[Math.Min(points.Count - 1, i + 2)];
            path.Append($" {N(from.X + (to.X - before.X) / 6)} {N(from.Y + (to.Y - before.Y) / 6)} {N(to.X - (after.X - from.X) / 6)} {N(to.Y - (after.Y - from.Y) / 6)} {N(to.X)} {N(to.Y)} c");
        }

        return path.ToString();
    }
}
