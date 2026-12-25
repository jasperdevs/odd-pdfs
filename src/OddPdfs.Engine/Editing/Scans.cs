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
