using System.Globalization;
using System.Text;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>
/// Makes room for more lines in a page that is written on already: what is below them moves down, until a place where the
/// page has enough empty paper. Nothing is drawn anew. The same commands only stand somewhere else.
/// </summary>
internal static class TextRoom
{
    /// <param name="Band">What moves, as the page is shown.</param>
    /// <param name="By">How far it moves down.</param>
    internal sealed record Move(RectD Band, double By)
    {
        public RectD After => Band with { Top = Band.Top + By, Bottom = Band.Bottom + By };
    }

    /// <summary>What has to move so that there is room below a line, or null when the page is too full.</summary>
    /// <param name="column">From where to where the lines of its column go.</param>
    public static Move? Find(IReadOnlyList<TextLine> lines, IReadOnlyList<TextLines.Drawing> drawings, PageShape shape, TextLine above, (double Left, double Right) column, double by)
    {
        // A whole number of points on the picture that is compared afterwards.
        double scale = Math.Round(shape.Height * PdfView.MostScale(shape, 1, 4e6)) / shape.Height, size = above.Size;
        by = Math.Ceiling(by * scale - 0.01) / scale;
        double under = above.Area.Bottom;
        var things = lines.Where(line => line != above).Select(line => line.Area).Concat(drawings.Where(drawing => !drawing.IsClip).Select(drawing => shape.ToView(drawing.Box))).ToList();
        // Whether something stands beside the line. Then only its own column moves.
        var beside = new RectD(double.MinValue, above.Area.Top - size, double.MaxValue, above.Area.Bottom + size);
        bool isAlone = !things.Any(thing => thing.Touches(beside) && thing.Height < 3 * size && (thing.Left > column.Right || thing.Right < column.Left));
        var (left, right) = isAlone ? (0, shape.Width) : (column.Left - 0.5 * size, column.Right + 0.5 * size);
        var mine = things.Where(thing => thing.Left < right && thing.Right > left && thing.Bottom > under + 0.1 * size).ToList();
        // A frame or a color behind all of it stays. What moves must not go over its end.
        double end = Math.Min(shape.Height - 30, mine.Where(thing => thing.Top <= under - 0.3 * size).Select(thing => thing.Bottom - 0.5 * size).Append(double.MaxValue).Min());
        mine = [.. mine.Where(thing => thing.Top > under - 0.3 * size && thing.Top < end).OrderBy(thing => thing.Top)];
        if (mine.Count == 0)
            return null;
        double bottom = mine[0].Bottom;
        (double At, double Left)? best = null;
        foreach (var thing in mine.Skip(1))
        {
            double free = thing.Top - bottom - by;
            if (free >= 2.5 * size)
            {
                best = (bottom, free);
                break;
            }

            if (free >= 0.8 * size && free > (best?.Left ?? 0))
                best = (bottom, free);
            bottom = Math.Max(bottom, thing.Bottom);
        }

        if (best is not { Left: var most } || most < 2.5 * size && end - bottom - by > 0)
            best = end - bottom - by >= 0 ? (bottom, end - bottom - by) : best;
        if (best is not { At: var to })
            return null;
        double from = Math.Min((under + mine[0].Top) / 2, mine[0].Top - 0.5);
        var band = new RectD(Math.Max(0, left), from, Math.Min(shape.Width, right), to + 0.5);
        // Something that goes over into the next column can't move alone.
        if (!isAlone && mine.Any(thing => thing.Top < to && (thing.Left < left - size || thing.Right > right + size)))
            return null;
        return new Move(band, by);
    }

    /// <exception cref="TextProblemException" />
    public static void Do(PdfFile.Edit edit, PdfRef page, PageShape shape, Move move)
    {
        var dict = edit.ChangeDict(page);
        PointD zero = shape.ToFile(new PointD(0, 0)), down = shape.ToFile(new PointD(0, move.By));
        double x = down.X - zero.X, y = down.Y - zero.Y;
        double[] shift = [1, 0, 0, 1, x, y];
        var pieces = new List<(long Start, long End, byte[] Text)>();
        var (shows, drawings, top) = TextLines.Read(edit.Get, dict);
        byte[] Around(string before, long start, long end, string after) => [.. Encoding.Latin1.GetBytes(before), .. top.Data.AsSpan((int)start, (int)(end - start)), .. Encoding.Latin1.GetBytes(after)];
        static string N(double value) => PdfWriter.Format(value);
        foreach (var show in shows.Where(show => ReferenceEquals(show.Part, top) && show.Glyphs.Count > 0))
        {
            if (!move.Band.Contains(shape.ToView(show.At(show.Length / 2, show.Rise + show.Size * 0.2))))
                continue;
            // Letters stand higher or lower without the pen going anywhere else. Turned ones also have to go along their line, and back.
            double[] m = show.Place;
            double area = m[0] * m[3] - m[1] * m[2], along = (x * m[3] - y * m[2]) / area, rise = (y * m[0] - x * m[1]) / area, step = Math.Round(-along * 1000 / (show.Size * show.Stretch), 3);
            if (!double.IsFinite(along + rise + step) || Math.Abs(step) > 0.5 && show.Word is "'" or "\"")
                throw new TextProblemException(TextProblem.Unsafe);
            var (go, back) = Math.Abs(step) > 0.5 ? ($"[{N(step)}] TJ ", $"[{N(-step)}] TJ ") : ("", "");
            pieces.Add((show.Start, show.End, Around($"{go}{N(show.Rise + rise)} Ts ", show.Start, show.End, $" {N(show.Rise)} Ts {back}")));
        }

        foreach (var drawing in drawings.Where(drawing => IsInside(shape.ToView(drawing.Box), move.Band)))
            pieces.Add((drawing.Start, drawing.End, drawing.IsClip
                // What it cuts comes after it, so it can't be closed off.
                ? Around(Matrix(drawing, shift), drawing.Start, drawing.End, " " + Matrix(drawing, [1, 0, 0, 1, -x, -y]))
                : Around("q " + Matrix(drawing, shift), drawing.Start, drawing.End, " Q ")));
        TextLines.Put(edit, dict, top, TextLines.Join(top.Data, pieces), new PdfDict());
        foreach (var note in edit.Array(dict.Get("Annots")) ?? [])
            if (note is PdfRef reference && edit.Dict(reference) is { } about && edit.Array(about.Get("Rect")) is { Count: 4 } place && shape.ToView(Fields.Rect(place)) is var area && move.Band.Contains(area.Middle))
                Notes.Place(edit, reference, shape, area with { Top = area.Top + move.By, Bottom = area.Bottom + move.By });
    }

    private static bool IsInside(RectD box, RectD band) => band.Contains(box.Middle) && box.Top >= band.Top - 1 && box.Bottom <= band.Bottom + 1;

    /// <summary>The command that moves something on the page, whatever the coordinates are that it is drawn in.</summary>
    internal static string Matrix(TextLines.Drawing drawing, double[] move)
    {
        double[] m = drawing.Matrix;
        double area = m[0] * m[3] - m[1] * m[2];
        if (Math.Abs(area) < 1e-9)
            throw new TextProblemException(TextProblem.Unsafe);
        double[] back = [m[3] / area, -m[1] / area, -m[2] / area, m[0] / area, (m[2] * m[5] - m[3] * m[4]) / area, (m[1] * m[4] - m[0] * m[5]) / area];
        return string.Join(' ', PageContent.Multiply(PageContent.Multiply(m, move), back).Select(value => Math.Round(value, 5).ToString("0.#####", CultureInfo.InvariantCulture))) + " cm ";
    }

    /// <summary>Whether what moved looks and reads as before.</summary>
    public static bool IsFine(PageImage old, PageImage now, PageText before, PageText after, double scale, Move move)
    {
        int by = (int)Math.Round(move.By * scale), different = 0;
        int left = Math.Clamp((int)(move.Band.Left * scale), 0, old.Width), right = Math.Clamp((int)(move.Band.Right * scale), left, old.Width);
        for (int y = Math.Max(0, (int)(move.Band.Top * scale) + 1); y < Math.Min(old.Height - by, (int)(move.Band.Bottom * scale)); y++)
            for (int x = left; x < right; x++)
            {
                int at = (y * old.Width + x) * 4, to = ((y + by) * old.Width + x) * 4;
                if (Math.Max(Math.Abs(old.Pixels[at] - now.Pixels[to]), Math.Max(Math.Abs(old.Pixels[at + 1] - now.Pixels[to + 1]), Math.Abs(old.Pixels[at + 2] - now.Pixels[to + 2]))) > 60 && ++different > 20)
                    return false;
            }

        static string In(PageText text, RectD area) => string.Concat(Enumerable.Range(0, text.Text.Length).Where(i => !char.IsWhiteSpace(text.Text[i]) && !text.Areas[i].IsEmpty && area.Contains(text.Areas[i].Middle)).Select(i => text.Text[i]));
        return In(before, move.Band) == In(after, move.After);
    }
}
