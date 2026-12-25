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

        /// <summary>Whether the row of a table gets higher. Then its lines and colors get longer, and do not only go down.</summary>
        public bool IsRow { get; init; }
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
        // The dot or the number of a list is a part of its column.
        double usual = above.UsualSize;
        foreach (var mark in things.Where(thing => thing.Width < 1.6 * usual && thing.Height < 1.6 * usual && thing.Right <= column.Left && column.Left - thing.Right < 3 * usual && Math.Abs(thing.Middle.Y - above.Area.Middle.Y) < 0.5 * size).ToList())
            column.Left = Math.Min(column.Left, mark.Left);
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
        if (Until(mine, mine[0].Bottom, end, by, size) is not { } to)
            return null;
        double from = Math.Min((under + mine[0].Top) / 2, mine[0].Top - 0.5);
        // Something that goes over into the next column can't move alone.
        if (!isAlone && mine.Any(thing => thing.Top < to && (thing.Left < left - size || thing.Right > right + size)))
            return null;
        // Some go a little further than the column.
        var all = mine.Where(thing => thing.Top < to).ToList();
        return new Move(new RectD(Math.Max(0, Math.Min(left, all.Min(thing => thing.Left) - 1)), from, Math.Min(shape.Width, Math.Max(right, all.Max(thing => thing.Right) + 1)), to + 0.5), by);
    }

    /// <summary>
    /// The same for a cell of a table: its row gets higher, and the rows below move down. Null when there is no line under
    /// the cell, or when something goes through there that can't get longer.
    /// </summary>
    public static Move? FindRow(IReadOnlyList<TextLine> lines, IReadOnlyList<TextLines.Drawing> drawings, byte[] data, PageShape shape, TextLine above, double by)
    {
        if (!IsUpright(shape))
            return null;
        double size = above.Size, under = above.Area.Bottom;
        var paths = drawings.Where(drawing => !IsWholePage(drawing, shape) && !above.Rules.Contains(drawing)).Select(drawing => (Drawing: drawing, Box: shape.ToView(drawing.Box), Steps: Steps(drawing, data, shape))).ToList();
        var edges = paths.Where(path => path.Steps is not null && !path.Drawing.IsClip && path.Box.Bottom > under - 0.3 * size && path.Box.Top < under + 3 * size).SelectMany(path => path.Drawing.Edges).Select(shape.ToView).Where(edge => edge.Width > edge.Height).Select(edge => (Y: edge.Middle.Y, edge.Left, edge.Right)).ToList();
        var floor = edges.Where(edge => edge.Y > under - 0.3 * size && edge.Y < under + 3 * size && edge.Left < above.Area.Left + 1 && edge.Right > above.Area.Left + size).ToList();
        if (floor.Count == 0)
            return null;
        double row = floor.Min(edge => edge.Y), cut = row - 0.6;
        var level = edges.Where(edge => Math.Abs(edge.Y - row) < 1.2).ToList();
        var (left, right) = (level.Min(edge => edge.Left) - 1, level.Max(edge => edge.Right) + 1);
        // The next line of the same cell would have to move too.
        if (lines.Any(line => line != above && line.Area.Left < above.Area.Right && line.Area.Right > above.Area.Left && line.Area.Middle.Y > under && line.Area.Middle.Y < cut))
            return null;
        double lowest = lines.Where(line => line.Area.Middle.Y > above.Area.Top && line.Area.Middle.Y < cut && line.Area.Left > left && line.Area.Right < right).Select(line => line.Area.Bottom).Append(under).Max();
        double scale = Math.Round(shape.Height * PdfView.MostScale(shape, 1, 4e6)) / shape.Height;
        by = Math.Ceiling((by - (lowest - under)) * scale - 0.01) / scale;
        if (by < 0.5)
            return null;
        if (lines.Any(line => line.Area.Top < under + size && line.Area.Bottom > above.Area.Top - size && (line.Area.Left > right || line.Area.Right < left)))
        {
            // Something stands beside the table, and stays there.
            if (paths.Exists(path => path.Box.Bottom > cut && path.Box.Left < left && path.Box.Right > left + 1 || path.Box.Bottom > cut && path.Box.Right > right && path.Box.Left < right - 1))
                return null;
        }
        else
            (left, right) = (0, shape.Width);
        var mine = paths.Where(path => path.Box.Bottom >= cut && path.Box.Left < right && path.Box.Right > left).ToList();
        var longer = mine.Where(path => path.Box.Top < cut).ToList();
        if (longer.Exists(path => path.Steps is null))
            return null;
        var things = mine.Where(path => path.Box.Top >= cut && !path.Drawing.IsClip).Select(path => path.Box).Concat(lines.Select(line => line.Area).Where(area => area.Middle.Y > cut && area.Left < right && area.Right > left)).OrderBy(thing => thing.Top).ToList();
        if (things.Exists(thing => thing.Left < left - size || thing.Right > right + size))
            return null;
        return Until(things, longer.Select(path => path.Box.Bottom).Append(row).Max(), shape.Height - 30, by, size) is { } to ? new Move(new RectD(left, cut, right, to + 0.5), by) { IsRow = true } : null;
    }

    private static bool IsUpright(PageShape shape) => shape.ToFile(new PointD(0, 0)) is var zero && shape.ToFile(new PointD(0, 1)) is var down && Math.Abs(down.X - zero.X) < 1e-6 && down.Y < zero.Y;

    private static bool IsWholePage(TextLines.Drawing drawing, PageShape shape) => shape.ToView(drawing.Box) is var box && box.Width > 0.9 * shape.Width && box.Height > 0.8 * shape.Height;

    /// <summary>The commands of a path, with their points as the page is shown. Null when it is a picture, or something else that is not only lines.</summary>
    private static List<(string Word, PointD[] Points)>? Steps(TextLines.Drawing drawing, byte[] data, PageShape shape)
    {
        double[] m = drawing.Matrix;
        var steps = new List<(string, PointD[])>();
        var values = new List<double>();
        var lexer = new Lexer(data[(int)drawing.Start..(int)drawing.End]);
        while (true)
        {
            lexer.SkipSpace();
            object? item;
            try
            {
                item = lexer.Read(false);
            }
            catch (PdfFormatException)
            {
                return null;
            }

            if (ReferenceEquals(item, Lexer.EndOfFile))
                return steps;
            if (item is not Lexer.Keyword { Text: var word })
            {
                values.Add(PdfValues.Number(item));
                continue;
            }

            int wanted = word switch { "m" or "l" => 2, "c" => 6, "v" or "y" or "re" => 4, "h" or "W" or "W*" or "n" or "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*" => 0, _ => -1 };
            if (values.Count != wanted)
                return null;
            PointD At(double x, double y) => shape.ToView(new PointD(x * m[0] + y * m[2] + m[4], x * m[1] + y * m[3] + m[5]));
            steps.Add((word, word == "re"
                ? [At(values[0], values[1]), At(values[0] + values[2], values[1]), At(values[0] + values[2], values[1] + values[3]), At(values[0], values[1] + values[3])]
                : [.. Enumerable.Range(0, wanted / 2).Select(i => At(values[2 * i], values[2 * i + 1]))]));
            values.Clear();
        }
    }

    /// <summary>The same path, but everything in it that is below the cut stands lower.</summary>
    private static byte[] Longer(TextLines.Drawing drawing, List<(string Word, PointD[] Points)> steps, PageShape shape, Move move)
    {
        double[] m = drawing.Matrix;
        double area = m[0] * m[3] - m[1] * m[2];
        if (Math.Abs(area) < 1e-9)
            throw new TextProblemException(TextProblem.Unsafe);
        var text = new StringBuilder(" ");
        PointD Back(PointD at)
        {
            var on = shape.ToFile(at.Y >= move.Band.Top ? at with { Y = at.Y + move.By } : at);
            double x = on.X - m[4], y = on.Y - m[5];
            return new PointD((x * m[3] - y * m[2]) / area, (y * m[0] - x * m[1]) / area);
        }

        string Say(PointD at) => Back(at) is var on ? $"{PdfWriter.Format(on.X)} {PdfWriter.Format(on.Y)} " : "";
        foreach (var (word, points) in steps)
        {
            if (word != "re")
                text.Append(string.Concat(points.Select(Say))).Append(word).Append(' ');
            else if (Math.Abs(m[1]) + Math.Abs(m[2]) < 1e-9 && (Back(points[0]), Back(points[2])) is var (one, other))
                text.Append($"{PdfWriter.Format(one.X)} {PdfWriter.Format(one.Y)} {PdfWriter.Format(other.X - one.X)} {PdfWriter.Format(other.Y - one.Y)} re ");
            else
                text.Append($"{Say(points[0])}m {Say(points[1])}l {Say(points[2])}l {Say(points[3])}l h ");
        }

        return Encoding.Latin1.GetBytes(text.ToString());
    }

    /// <summary>Down to where what is there has to move, so that the room is taken from empty paper. Null when there is not enough.</summary>
    private static double? Until(List<RectD> mine, double bottom, double end, double by, double size)
    {
        (double At, double Left)? best = null;
        foreach (var thing in mine)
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
        return best?.At;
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

        foreach (var drawing in drawings)
        {
            var box = shape.ToView(drawing.Box);
            if (move.IsRow && box.Top < move.Band.Top && box.Bottom >= move.Band.Top && box.Left < move.Band.Right && box.Right > move.Band.Left && !IsWholePage(drawing, shape))
            {
                pieces.Add((drawing.Start, drawing.End, Longer(drawing, Steps(drawing, top.Data, shape) ?? throw new TextProblemException(TextProblem.Unsafe), shape, move)));
                continue;
            }

            if (!IsInside(box, move.Band))
                continue;
            pieces.Add((drawing.Start, drawing.End, drawing.IsClip
                // What it cuts comes after it, so it can't be closed off.
                ? Around(Matrix(drawing, shift), drawing.Start, drawing.End, " " + Matrix(drawing, [1, 0, 0, 1, -x, -y]))
                : Around("q " + Matrix(drawing, shift), drawing.Start, drawing.End, " Q ")));
        }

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
