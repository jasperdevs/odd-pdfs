using System.Runtime.InteropServices;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>
/// Finds what looks different on two pages although the words are the same: pictures, lines, and the color of text. Both are
/// drawn small. What was only pushed away by longer or shorter text is looked for where the text around it went.
/// </summary>
internal sealed class ComparedLooks(ComparedText a, ComparedText b)
{
    private const double Scale = 0.75;
    private const int Tile = 8;

    /// <summary>How much a color may differ, of 255, before it counts. Pictures that were packed again differ a little.</summary>
    private const int Tolerance = 48;

    /// <summary>The same for a whole word, where the edges of the letters even out.</summary>
    private const int WordTolerance = 26;

    private sealed record Picture(ComparedText Text, int Page, double Scale, int Width, int Height, byte[] Pixels);

    /// <summary>How far away the same is in the other file.</summary>
    private readonly record struct Way(int Page, double X, double Y);

    // Text that moves over the end of a page needs the pages around it too.
    private readonly LinkedList<Picture> _pictures = [];
    private const int PicturesToKeep = 6;

    private Picture Draw(ComparedText text, int page)
    {
        for (var node = _pictures.First; node is not null; node = node.Next)
        {
            if (node.Value.Page != page || !ReferenceEquals(node.Value.Text, text))
                continue;
            _pictures.Remove(node);
            _pictures.AddFirst(node);
            return node.Value;
        }

        byte[]? free = null;
        if (_pictures.Count >= PicturesToKeep)
        {
            free = _pictures.Last!.Value.Pixels;
            _pictures.RemoveLast();
        }

        var shape = text.View.GetShape(page);
        double scale = PdfView.MostScale(shape, Scale, 2e6);
        int width = Math.Max(1, (int)Math.Round(shape.Width * scale)), height = Math.Max(1, (int)Math.Round(shape.Height * scale));
        var pixels = free?.Length == width * height * 4 ? free : new byte[width * height * 4];
        text.View.Draw(page, scale, 0, 0, width, height, pixels);
        return _pictures.AddFirst(new Picture(text, page, scale, width, height, pixels)).Value;
    }

    /// <summary>What is on this page and not in the other file.</summary>
    /// <param name="isFirst">Whether it is a page of the first file.</param>
    public List<RectD> Find(bool isFirst, int page)
    {
        var (from, to) = isFirst ? (a, b) : (b, a);
        var picture = Draw(from, page);
        int partner = from.Partner[page];
        if (partner >= 0 && Draw(to, partner) is var other && other.Width == picture.Width && other.Height == picture.Height && other.Pixels.AsSpan().SequenceEqual(picture.Pixels))
            return [];

        var covered = new bool[picture.Width * picture.Height];
        void Cover(RectD area)
        {
            var (left, top, right, bottom) = Pixels(picture, area.Grow(1.2));
            for (int y = top; y < bottom; y++)
                covered.AsSpan(y * picture.Width + left, right - left).Fill(true);
        }

        var ways = new List<(PointD At, Way Way)>();
        var found = new List<RectD>();
        for (int i = from.Starts[page]; i < from.Starts[page + 1]; i++)
        {
            var word = from.Words[i];
            foreach (var area in word.Reach)
                Cover(area);
            if (from.Match[i] < 0)
                continue;
            var same = to.Words[from.Match[i]];
            // A header stays where it is, whatever the text does.
            if (!word.IsEdge)
                ways.Add((word.Area.Middle, new Way(same.Page, same.Area.Left - word.Area.Left, same.Area.Top - word.Area.Top)));
            if (word.More is null && same.More is null && LooksDifferent(picture, word.Area, Draw(to, same.Page), same.Area)
                // What lies over it, such as a watermark, is reported by itself.
                && !IsUnder(from, page, word.Area) && !IsUnder(to, same.Page, same.Area))
                found.Add(word.Area);
        }

        foreach (var area in from.Known.GetValueOrDefault(page) ?? [])
            Cover(area);
        ways.Sort((one, two) => one.At.Y.CompareTo(two.At.Y));

        int columns = (picture.Width + Tile - 1) / Tile, rows = (picture.Height + Tile - 1) / Tile;
        var isDifferent = new bool[columns * rows];
        var last = new Way(partner, 0, 0);
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                if (!HasInk(picture, covered, column, row) || last.Page >= 0 && IsSame(picture, covered, column, row, Draw(to, last.Page), last))
                    continue;
                bool isSame = false;
                foreach (var way in WaysAround(ways, new PointD((column + 0.5) * Tile / picture.Scale, (row + 0.5) * Tile / picture.Scale), partner))
                {
                    if (way == last || !IsSame(picture, covered, column, row, Draw(to, way.Page), way))
                        continue;
                    (last, isSame) = (way, true);
                    break;
                }

                isDifferent[row * columns + column] = !isSame;
            }

        found.AddRange(Groups(isDifferent, columns, rows).Select(area => new RectD(area.Left * Tile / picture.Scale, area.Top * Tile / picture.Scale, Math.Min(picture.Width, area.Right * Tile) / picture.Scale, Math.Min(picture.Height, area.Bottom * Tile) / picture.Scale)));
        return Together(found);
    }

    /// <summary>Whether a word that is only in one of the files is at this place too.</summary>
    private static bool IsUnder(ComparedText text, int page, RectD area)
    {
        for (int i = text.Starts[page]; i < text.Starts[page + 1]; i++)
            if (text.Match[i] < 0 && text.Words[i].Reach.Any(other => other.Touches(area)))
                return true;
        return false;
    }

    private static (int Left, int Top, int Right, int Bottom) Pixels(Picture picture, RectD area)
    {
        int left = Math.Clamp((int)Math.Floor(area.Left * picture.Scale), 0, picture.Width), top = Math.Clamp((int)Math.Floor(area.Top * picture.Scale), 0, picture.Height);
        return (left, top, Math.Clamp((int)Math.Ceiling(area.Right * picture.Scale), left, picture.Width), Math.Clamp((int)Math.Ceiling(area.Bottom * picture.Scale), top, picture.Height));
    }

    /// <summary>Whether a word has another color, or something else behind it.</summary>
    private static bool LooksDifferent(Picture one, RectD here, Picture other, RectD there)
    {
        static (double, double, double) Mean(Picture picture, RectD area)
        {
            var (left, top, right, bottom) = Pixels(picture, area);
            long blue = 0, green = 0, red = 0;
            for (int y = top; y < bottom; y++)
                for (int x = left, at = (y * picture.Width + left) * 4; x < right; x++, at += 4)
                    (blue, green, red) = (blue + picture.Pixels[at], green + picture.Pixels[at + 1], red + picture.Pixels[at + 2]);
            double count = Math.Max(1, (right - left) * (bottom - top));
            return (blue / count, green / count, red / count);
        }

        var (a, b) = (Mean(one, here), Mean(other, there));
        double darker = ((a.Item1 - b.Item1) + (a.Item2 - b.Item2) + (a.Item3 - b.Item3)) / 3;
        // Another weight or another font makes all three darker. That has to be more than another color.
        return Math.Max(Math.Abs(a.Item1 - b.Item1 - darker), Math.Max(Math.Abs(a.Item2 - b.Item2 - darker), Math.Abs(a.Item3 - b.Item3 - darker))) > WordTolerance / 2d || Math.Abs(darker) > WordTolerance;
    }

    private static bool HasInk(Picture picture, bool[] covered, int column, int row)
    {
        int count = 0, right = Math.Min(picture.Width, (column + 1) * Tile), bottom = Math.Min(picture.Height, (row + 1) * Tile);
        for (int y = row * Tile; y < bottom; y++)
        {
            int at = y * picture.Width;
            var line = MemoryMarshal.Cast<byte, uint>(picture.Pixels.AsSpan((at + column * Tile) * 4, (right - column * Tile) * 4));
            if (line.IndexOfAnyExcept(0xFFFFFFFF) < 0)
                continue;
            for (int x = column * Tile; x < right; x++)
                if (line[x - column * Tile] != 0xFFFFFFFF && !covered[at + x])
                    count++;
        }

        return count > 2;
    }

    /// <summary>Whether each pixel is like one of those around the same place. So edges that fall differently on the pixels are the same.</summary>
    private static bool IsSame(Picture picture, bool[] covered, int column, int row, Picture other, Way way)
    {
        int different = 0;
        // Half a pixel makes no difference, but a different size of the picture would.
        double scale = other.Scale / picture.Scale, moveX = way.X * other.Scale, moveY = way.Y * other.Scale;
        for (int y = row * Tile; y < Math.Min(picture.Height, (row + 1) * Tile); y++)
            for (int x = column * Tile; x < Math.Min(picture.Width, (column + 1) * Tile); x++)
            {
                if (covered[y * picture.Width + x])
                    continue;
                int at = (y * picture.Width + x) * 4, thereX = (int)Math.Round(x * scale + moveX), thereY = (int)Math.Round(y * scale + moveY);
                if (!IsNear(picture.Pixels.AsSpan(at, 4), other, thereX, thereY) && ++different > 3)
                    return false;
            }

        return true;
    }

    private static bool IsNear(ReadOnlySpan<byte> pixel, Picture other, int x, int y)
    {
        int left = Math.Max(0, x - 1), right = Math.Min(other.Width - 1, x + 1), top = Math.Max(0, y - 1), bottom = Math.Min(other.Height - 1, y + 1);
        if (left > right || top > bottom)
            return pixel[0] + pixel[1] + pixel[2] > 3 * (255 - Tolerance);
        if (x <= right && y <= bottom && x >= 0 && y >= 0)
        {
            var same = other.Pixels.AsSpan((y * other.Width + x) * 4, 4);
            if (Math.Abs(pixel[0] - same[0]) <= Tolerance && Math.Abs(pixel[1] - same[1]) <= Tolerance && Math.Abs(pixel[2] - same[2]) <= Tolerance)
                return true;
        }

        for (int part = 0; part < 3; part++)
        {
            int least = 255, most = 0;
            for (int line = top; line <= bottom; line++)
                for (int i = left; i <= right; i++)
                {
                    int value = other.Pixels[(line * other.Width + i) * 4 + part];
                    (least, most) = (Math.Min(least, value), Math.Max(most, value));
                }

            if (pixel[part] < least - Tolerance || pixel[part] > most + Tolerance)
                return false;
        }

        return true;
    }

    /// <summary>Where something may have gone: with the text above it, with the text below it, or nowhere.</summary>
    private static IEnumerable<Way> WaysAround(List<(PointD At, Way Way)> ways, PointD place, int partner)
    {
        if (partner >= 0)
            yield return new Way(partner, 0, 0);
        (double Distance, Way Way) above = (double.MaxValue, default), below = above;
        foreach (var (at, way) in ways)
        {
            double y = at.Y - place.Y, distance = Math.Abs(y) + Math.Abs(at.X - place.X) * 0.3;
            if (y <= 0 && distance < above.Distance)
                above = (distance, way);
            else if (y > 0 && distance < below.Distance)
                below = (distance, way);
        }

        if (above.Distance < double.MaxValue)
            yield return above.Way;
        if (below.Distance < double.MaxValue)
            yield return below.Way;
    }

    /// <summary>Tiles that are next to each other, also with one between them, as one area.</summary>
    private static IEnumerable<RectD> Groups(bool[] tiles, int columns, int rows)
    {
        var waiting = new Stack<int>();
        for (int first = 0; first < tiles.Length; first++)
        {
            if (!tiles[first])
                continue;
            tiles[first] = false;
            waiting.Push(first);
            var area = new RectD(columns, rows, 0, 0);
            while (waiting.TryPop(out int tile))
            {
                int column = tile % columns, row = tile / columns;
                area = area.Union(new RectD(column, row, column + 1, row + 1));
                for (int y = Math.Max(0, row - 2); y <= Math.Min(rows - 1, row + 2); y++)
                    for (int x = Math.Max(0, column - 2); x <= Math.Min(columns - 1, column + 2); x++)
                        if (tiles[y * columns + x])
                        {
                            tiles[y * columns + x] = false;
                            waiting.Push(y * columns + x);
                        }
            }

            yield return area;
        }
    }

    /// <summary>Areas that touch become one, and so many that nobody would look at each become the part of the page they are in.</summary>
    private static List<RectD> Together(List<RectD> areas)
    {
        const int most = 40;
        var all = new List<RectD>();
        foreach (var next in areas)
        {
            var area = next;
            for (int i = 0; i < all.Count;)
            {
                if (!all[i].Touches(area.Grow(4)))
                {
                    i++;
                    continue;
                }

                area = area.Union(all[i]);
                all.RemoveAt(i);
                i = 0;
            }

            all.Add(area);
        }

        return all.Count > most ? [all.Aggregate((one, other) => one.Union(other))] : all;
    }

    // Pages without words

    /// <summary>A page as a tiny gray picture, to find the same one again among many.</summary>
    public static byte[] Tiny(PdfView view, int page)
    {
        const int width = 24, height = 32, detail = 4;
        var shape = view.GetShape(page);
        var pixels = new byte[width * detail * height * detail * 4];
        double scale = Math.Min(width * detail / Math.Max(1, shape.Width), height * detail / Math.Max(1, shape.Height));
        view.Draw(page, scale, 0, 0, width * detail, height * detail, pixels);
        var tiny = new byte[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int sum = 0;
                for (int line = 0; line < detail; line++)
                    for (int i = 0; i < detail; i++)
                    {
                        int at = ((y * detail + line) * width * detail + x * detail + i) * 4;
                        sum += pixels[at] + pixels[at + 1] * 2 + pixels[at + 2];
                    }

                tiny[y * width + x] = (byte)(sum / (detail * detail * 4));
            }

        return tiny;
    }

    /// <summary>1 when they are the same, and 0 when they have nothing in common.</summary>
    public static double Likeness(byte[] one, byte[] other)
    {
        int sum = 0;
        for (int i = 0; i < one.Length; i++)
            sum += Math.Abs(one[i] - other[i]);
        return Math.Max(0, 1 - sum / (one.Length * 40d));
    }
}
