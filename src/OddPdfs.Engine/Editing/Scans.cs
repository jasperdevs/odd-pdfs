using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>Pages that are only pictures of text.</summary>
public static class Scans
{
    /// <summary>Whether a picture fills most of the page and there is no text that could be searched.</summary>
    public static bool IsScan(PdfView view, int page)
    {
        if (view.GetText(page).Text.Count(char.IsLetterOrDigit) > 8)
            return false;
        var (width, height) = view.GetSize(page);
        // Some scanners cut a page into strips.
        return view.GetPictures(page).Sum(area => area.Width * area.Height) > width * height * 0.35;
    }

    /// <summary>How far the lines of a scanned page are turned, in degrees and to the right. Null when it is no scan, is straight, or nobody can tell.</summary>
    public static double? TiltOf(PdfView view, int page)
    {
        var size = view.GetSize(page);
        if (view.GetPictures(page).Sum(area => area.Width * area.Height) <= size.Width * size.Height * 0.6)
            return null;
        var picture = view.DrawPage(page, 1100 / Math.Max(1, Math.Max(size.Width, size.Height)), annotations: false);
        var (width, height, pixels) = (picture.Width, picture.Height, picture.Pixels);
        byte Light(int x, int y) => (byte)((pixels[(y * width + x) * 4] + 2 * pixels[(y * width + x) * 4 + 1] + pixels[(y * width + x) * 4 + 2]) / 4);
        // Ink is much darker than what is a little above it. Shadows and dark edges change slowly, and don't count.
        var ink = new List<(int X, int Y)>();
        int edge = Math.Max(4, Math.Min(width, height) / 40);
        for (int y = edge; y < height - edge; y++)
            for (int x = edge; x < width - edge; x++)
                if (Light(x, y - 3) - Light(x, y) > 48)
                    ink.Add((x - width / 2, y - height / 2));
        if (ink.Count < 400)
            return null;
        int step = Math.Max(1, ink.Count / 60_000), room = width + height;
        var rows = new int[room * 2];
        // Lines that lie straight give rows with much ink and rows with none.
        double Score(double degrees)
        {
            Array.Clear(rows);
            double slope = Math.Tan(degrees * Math.PI / 180);
            for (int i = 0; i < ink.Count; i += step)
                rows[(int)Math.Round(ink[i].Y - ink[i].X * slope) + room]++;
            double sum = 0;
            for (int i = 1; i < rows.Length; i++)
                sum += (double)(rows[i] - rows[i - 1]) * (rows[i] - rows[i - 1]);
            return sum;
        }

        const double most = 12;
        double best = Enumerable.Range(0, (int)(most * 2 / 0.25) + 1).Select(i => -most + i * 0.25).MaxBy(Score);
        best = Enumerable.Range(-10, 21).Select(i => best + i * 0.03).MaxBy(Score);
        // Nothing is done for what nobody sees, and not when another direction is about as good.
        return Math.Abs(best) >= 0.2 && Math.Abs(best) < most - 0.3 && Score(best) > 1.25 * Score(0) ? best : null;
    }

    /// <summary>Turns what is on the page a little, around its middle. The picture itself stays as it is in the file.</summary>
    /// <param name="degrees">What <see cref="TiltOf"/> found.</param>
    public static void Straighten(PdfFile.Edit edit, PdfRef page, PageShape shape, double degrees)
    {
        var dict = edit.ChangeDict(page);
        var middle = shape.ToFile(new PointD(shape.Width / 2, shape.Height / 2));
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        string turn = string.Join(' ', ((double[])[cos, sin, -sin, cos, middle.X - middle.X * cos + middle.Y * sin, middle.Y - middle.X * sin - middle.Y * cos]).Select(value => value.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture)));
        var parts = edit.Get(dict.Get("Contents")) switch { PdfArray many => many, PdfStream => PdfArray.Of(dict.Get("Contents")), _ => [] };
        dict["Contents"] = new PdfArray([edit.Add(new PdfStream([], System.Text.Encoding.ASCII.GetBytes($"q {turn} cm\n"))), .. parts, edit.Add(new PdfStream([], "\nQ\n"u8.ToArray()))]);
    }

    /// <summary>Writes the words of a picture over it, so that they can be searched and copied but not seen.</summary>
    /// <param name="words">With their places on the page, in points from the top left.</param>
    public static void AddWords(PdfFile.Edit edit, PdfRef page, PageShape shape, IEnumerable<(string Text, RectD Area)> words) => PageContent.AppendWords(edit, page, shape, words);
}

/// <summary>Makes a signature of a photo of one.</summary>
public static class SignaturePhoto
{
    /// <summary>Takes away the paper and everything around the ink.</summary>
    /// <returns>A picture that can be seen through everywhere but where the ink is, or null when there is none.</returns>
    public static Pictures.Raw? Clean(Pictures.Raw photo) => Clean(photo.Rgba, photo.Width, photo.Height);

    /// <inheritdoc cref="Clean(Pictures.Raw)"/>
    public static Pictures.Raw? Clean(byte[] rgba, int width, int height)
    {
        // The paper is rarely white or evenly lit, so every place is compared with what is around it.
        const int cell = 32;
        int columns = (width + cell - 1) / cell, rows = (height + cell - 1) / cell;
        var paper = new double[columns * rows];
        var values = new List<byte>(cell * cell);
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                values.Clear();
                for (int y = row * cell; y < Math.Min(height, (row + 1) * cell); y += 2)
                    for (int x = column * cell; x < Math.Min(width, (column + 1) * cell); x += 2)
                        values.Add(Light(rgba, (y * width + x) * 4));
                values.Sort();
                paper[row * columns + column] = values[values.Count * 9 / 10];
            }

        var smooth = new double[paper.Length];
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                double most = 0;
                for (int y = Math.Max(0, row - 1); y <= Math.Min(rows - 1, row + 1); y++)
                    for (int x = Math.Max(0, column - 1); x <= Math.Min(columns - 1, column + 1); x++)
                        most = Math.Max(most, paper[y * columns + x]);
                smooth[row * columns + column] = most;
            }

        var strength = new byte[width * height];
        int left = width, top = height, right = -1, bottom = -1;
        double PaperAt(int x, int y)
        {
            double cx = Math.Clamp((x + 0.5) / cell - 0.5, 0, columns - 1), cy = Math.Clamp((y + 0.5) / cell - 0.5, 0, rows - 1);
            int x0 = (int)cx, y0 = (int)cy, x1 = Math.Min(columns - 1, x0 + 1), y1 = Math.Min(rows - 1, y0 + 1);
            double fx = cx - x0, fy = cy - y0;
            return (smooth[y0 * columns + x0] * (1 - fx) + smooth[y0 * columns + x1] * fx) * (1 - fy) + (smooth[y1 * columns + x0] * (1 - fx) + smooth[y1 * columns + x1] * fx) * fy;
        }

        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int at = y * width + x;
                double around = Math.Max(24, PaperAt(x, y)), light = Light(rgba, at * 4) * rgba[at * 4 + 3] / 255d + (255 - rgba[at * 4 + 3]) * around / 255d;
                double ink = Math.Clamp(((around - light) / around - 0.18) / 0.32, 0, 1);
                strength[at] = (byte)Math.Round(ink * 255);
                if (ink < 0.5)
                    continue;
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
            }

        if (right - left < 4 || bottom - top < 2)
            return null;
        int edge = Math.Max(2, (right - left) / 60);
        (left, top, right, bottom) = (Math.Max(0, left - edge), Math.Max(0, top - edge), Math.Min(width - 1, right + edge), Math.Min(height - 1, bottom + edge));
        int newWidth = right - left + 1, newHeight = bottom - top + 1;
        var made = new byte[newWidth * newHeight * 4];
        for (int y = 0; y < newHeight; y++)
            for (int x = 0; x < newWidth; x++)
            {
                int from = ((y + top) * width + x + left) * 4, to = (y * newWidth + x) * 4;
                byte ink = strength[from / 4];
                // Paper that shines through at the edge of a stroke would be a light rim.
                for (int part = 0; part < 3; part++)
                    made[to + part] = (byte)(rgba[from + part] * 0.8);
                made[to + 3] = ink;
            }

        return new Pictures.Raw(newWidth, newHeight, made);
    }

    private static byte Light(byte[] rgba, int at) => (byte)((rgba[at] * 77 + rgba[at + 1] * 150 + rgba[at + 2] * 29) >> 8);
}
