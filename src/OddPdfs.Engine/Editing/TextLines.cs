using System.Text;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>Why a line can't be changed.</summary>
public enum TextProblem
{
    None,
    /// <summary>It is the text behind a scanned page, and the page itself is a picture.</summary>
    Hidden,
    /// <summary>The file does not say what its letters mean.</summary>
    UnknownLetters,
    /// <summary>It runs from right to left, or its letters join each other.</summary>
    Script,
    /// <summary>It belongs to a part that the file shows in several places.</summary>
    Shared,
    /// <summary>It is drawn in a special way: twice, or with other words behind it for screen readers.</summary>
    Special,
    /// <summary>A new letter is in no font that could be used.</summary>
    MissingLetter,
    /// <summary>It goes on in the next line, or its words are put together from pieces that are far apart.</summary>
    Apart,
    /// <summary>The page would look different in other places too.</summary>
    Unsafe
}

/// <summary>The line stays as it was.</summary>
public sealed class TextProblemException(TextProblem problem, string letter = "") : Exception(problem.ToString())
{
    public TextProblem Problem { get; } = problem;
    public string Letter { get; } = letter;
}

/// <summary>A line of text that is a part of the page.</summary>
/// <param name="Area">On the page as it is shown.</param>
/// <param name="Room">How far it could go to the right, or to where it runs, before something else is there.</param>
public sealed record TextLine(string Text, RectD Area, double Size, double Angle, double Room, TextProblem Problem)
{
    internal IReadOnlyList<TextLines.Cell> Cells { get; init; } = [];
    internal double Baseline { get; init; }
    /// <summary>Spaces after the last word. They go where that word goes.</summary>
    internal IReadOnlyList<TextLines.Cell> After { get; init; } = [];
    /// <summary>Whether nothing else stands after it in the same line.</summary>
    internal bool EndsAtEdge { get; init; }
    /// <summary>How much paper is before it.</summary>
    internal double Margin { get; init; }
    internal double Start => Cells[0].Start;
    internal double End => Cells[^1].End;
    internal bool IsMirrored => Cells.First(cell => cell.Show is not null).Show!.Place is var place && place[0] * place[3] - place[1] * place[2] < 0;
}

/// <param name="UsesOtherFont">Some letters are not in the font of the file, so one that looks like it shows them.</param>
/// <param name="IsTooLong">It runs into something else, or over the edge of the page.</param>
public sealed record TextChange(RectD Area, bool UsesOtherFont, bool IsTooLong);

/// <summary>
/// Finds the lines that are written on a page, and changes one of them. Only the letters that are really different are
/// written again. Everything else on the page stays as it is in the file, byte by byte.
/// </summary>
public static class TextLines
{
    internal sealed record Glyph(int Code, string? Text, double X, double Advance);

    /// <summary>One command that shows text.</summary>
    internal sealed class Show
    {
        public required long Start, End;
        public required string Word;
        public required PageFont? Font;
        public required string FontName;
        public required double Size, Letter, Space, Stretch, Rise;
        public required double[] Place;
        public required bool Continues, IsHidden, IsSpecial;
        /// <summary>The commands that choose the color of the letters, and how they are filled: 0 is the usual way.</summary>
        public required string Fill;
        public required int Mode;
        /// <summary>The file says in other words what this shows, as Chrome does for two letters that are drawn as one. New letters would be hidden by that.</summary>
        public bool IsMarked;
        public required Part Part;
        public readonly List<Glyph> Glyphs = [];
        public double Length;
        public double Scale => Math.Sqrt(Place[0] * Place[0] + Place[1] * Place[1]);
        public double Height => Size * Math.Sqrt(Place[2] * Place[2] + Place[3] * Place[3]);
        public (double X, double Y) Direction => (Place[0] / Scale, Place[1] / Scale);
        public PointD At(double x, double y) => new(x * Place[0] + y * Place[2] + Place[4], x * Place[1] + y * Place[3] + Place[5]);
    }

    /// <summary>The page itself, or a form on it: a drawing of its own that the page shows.</summary>
    internal sealed class Part
    {
        public required byte[] Data;
        public required PdfDict? Resources;
        public string? Name;
        public PdfStream? Stream;
        public bool IsShared;
    }

    /// <summary>A part of the page that may have other words for whoever can't see it.</summary>
    private sealed class Mark
    {
        public string? Says;
        public int Shows;
    }

    /// <summary>A letter of a line, or a gap between words that is only empty paper.</summary>
    internal sealed record Cell(Show? Show, int Index, string Text, double Start, double End);

    // Reading

    internal static byte[] Content(Func<object?, object?> get, PdfDict page)
    {
        var parts = get(page.Get("Contents")) switch { PdfArray many => many, PdfStream one => PdfArray.Of(one), _ => [] };
        var content = new MemoryStream();
        foreach (var part in parts)
            if (get(part) is PdfStream stream)
            {
                content.Write(Filters.Decode(stream, get).Data);
                content.WriteByte((byte)'\n');
            }

        return content.ToArray();
    }

    private static List<Show> Read(Func<object?, object?> get, PdfDict page)
    {
        var shows = new List<Show>();
        var fonts = new Dictionary<PdfDict, PageFont>(ReferenceEqualityComparer.Instance);
        PdfDict? Dict(object? value) => get(value) switch { PdfDict plain => plain, PdfStream stream => stream.Dict, _ => null };
        var top = new Part { Data = Content(get, page), Resources = Dict(Pages.Inherit(get, page, "Resources")) };
        var seen = new Dictionary<string, List<Part>>(StringComparer.Ordinal);
        Look(top, new State(), 0);
        foreach (var several in seen.Values.Where(parts => parts.Count > 1))
            foreach (var part in several)
                part.IsShared = true;
        return shows;

        void Look(Part part, State now, int depth)
        {
            var lexer = new Lexer(part.Data);
            var values = new List<object?>();
            var before = new Stack<State>();
            var marks = new Stack<Mark>();
            double[] matrix = [1, 0, 0, 1, 0, 0], line = matrix;
            bool continues = false;
            long start = 0;
            while (true)
            {
                lexer.SkipSpace();
                if (values.Count == 0)
                    start = lexer.Position;
                object? item;
                try
                {
                    item = lexer.Read(false);
                }
                catch (PdfFormatException)
                {
                    return;
                }

                if (ReferenceEquals(item, Lexer.EndOfFile))
                    return;
                if (item is not Lexer.Keyword { Text: var word })
                {
                    values.Add(item);
                    continue;
                }

                double N(int fromEnd) => values.Count >= fromEnd ? PdfValues.Number(values[^fromEnd]) : 0;
                string Said() => Encoding.Latin1.GetString(part.Data, (int)start, (int)(lexer.Position - start)).Trim();
                double[] Six() => [N(6), N(5), N(4), N(3), N(2), N(1)];
                void Next(double x, double y)
                {
                    matrix = line = Multiply([1, 0, 0, 1, x, y], line);
                    continues = false;
                }

                switch (word)
                {
                    case "q":
                        before.Push(now);
                        break;
                    case "Q" when before.Count > 0:
                        now = before.Pop();
                        break;
                    case "cm" when values.Count >= 6:
                        now = now with { Matrix = Multiply(Six(), now.Matrix) };
                        break;
                    case "BT":
                        matrix = line = [1, 0, 0, 1, 0, 0];
                        continues = false;
                        break;
                    case "Tf" when values is [.., PdfName font, _]:
                        now = now with { Font = font.Value, Size = N(1), Direct = null };
                        break;
                    case "gs" when values is [.., PdfName look]:
                        if (get(Dict(Dict(part.Resources?.Get("ExtGState"))?.Get(look.Value))?.Get("Font")) is PdfArray { Count: 2 } set)
                            now = now with { Direct = Dict(set[0]), Font = "", Size = PdfValues.Number(get(set[1])) };
                        break;
                    case "g" or "rg" or "k":
                        now = now with { FillSpace = "", Fill = Said() };
                        break;
                    case "cs":
                        now = now with { FillSpace = Said() + " ", Fill = "" };
                        break;
                    case "sc" or "scn":
                        now = now with { Fill = Said() };
                        break;
                    case "Tc":
                        now = now with { Letter = N(1) };
                        break;
                    case "Tw":
                        now = now with { Space = N(1) };
                        break;
                    case "Tz":
                        now = now with { Stretch = N(1) / 100 };
                        break;
                    case "TL":
                        now = now with { Leading = N(1) };
                        break;
                    case "Ts":
                        now = now with { Rise = N(1) };
                        break;
                    case "Tr":
                        now = now with { Mode = (int)N(1) };
                        break;
                    case "Td":
                        Next(N(2), N(1));
                        break;
                    case "TD":
                        now = now with { Leading = -N(1) };
                        Next(N(2), N(1));
                        break;
                    case "Tm" when values.Count >= 6:
                        matrix = line = Six();
                        continues = false;
                        break;
                    case "T*":
                        Next(0, -now.Leading);
                        break;
                    case "Tj" or "TJ" or "'" or "\"" when values.Count > 0:
                        if (word == "\"" && values.Count >= 3)
                            now = now with { Space = N(3), Letter = N(2) };
                        if (word is "'" or "\"")
                            Next(0, -now.Leading);
                        Write(values[^1], word);
                        break;
                    case "BMC":
                        marks.Push(new Mark());
                        break;
                    case "BDC":
                        var says = values.LastOrDefault() switch { PdfName name => Dict(Dict(part.Resources?.Get("Properties"))?.Get(name.Value)), var other => other as PdfDict };
                        marks.Push(new Mark { Says = says?.ContainsKey("ActualText") == true ? (get(says.Get("ActualText")) as PdfString)?.ToString() ?? "" : null });
                        break;
                    case "EMC" when marks.Count > 0:
                        marks.Pop();
                        break;
                    case "ID":
                        PageContent.SkipInlinePicture(lexer);
                        break;
                    case "Do" when depth < 8 && values is [.., PdfName name] && get(Dict(part.Resources?.Get("XObject"))?.Get(name.Value)) is PdfStream { Dict: var about } form && about.IsName("Subtype", "Form"):
                        var inner = new Part { Data = Filters.Decode(form, get).Data, Resources = Dict(about.Get("Resources")) ?? part.Resources, Name = name.Value, Stream = form, IsShared = depth > 0 };
                        if (depth == 0)
                        {
                            if (!seen.TryGetValue(name.Value, out var same))
                                seen[name.Value] = same = [];
                            same.Add(inner);
                        }

                        Look(inner, get(about.Get("Matrix")) is PdfArray { Count: 6 } own ? now with { Matrix = Multiply([.. own.Select(value => PdfValues.Number(get(value)))], now.Matrix) } : now, depth + 1);
                        break;
                }

                values.Clear();

                void Write(object? what, string how)
                {
                    var dict = now.Direct ?? Dict(Dict(part.Resources?.Get("Font"))?.Get(now.Font));
                    PageFont? font = null;
                    if (dict is not null && !fonts.TryGetValue(dict, out font))
                        fonts[dict] = font = PageFont.Read(get, dict);
                    var show = new Show
                    {
                        Start = start, End = lexer.Position, Word = how, Font = font, FontName = now.Font, Size = now.Size, Letter = now.Letter, Space = now.Space, Stretch = now.Stretch, Rise = now.Rise,
                        Place = Multiply(matrix, now.Matrix), Continues = continues, IsHidden = now.Mode is 3 or 7, IsSpecial = now.Direct is not null, Part = part,
                        Fill = now.FillSpace + now.Fill, Mode = now.Mode
                    };
                    double x = 0;
                    foreach (var piece in what as PdfArray ?? PdfArray.Of(what))
                        if (piece is PdfString text && font is not null)
                            foreach (int code in font.CodesIn(text.Bytes))
                            {
                                font.Uses(code);
                                double advance = Advance(font, code, now.Size, now.Letter, now.Space, now.Stretch);
                                show.Glyphs.Add(new Glyph(code, font.Meaning(code), x, advance));
                                x += advance;
                            }
                        else if (PdfValues.TryNumber(piece, out double back))
                            x -= back / 1000 * now.Size * now.Stretch;
                    show.Length = x;
                    foreach (var mark in marks.Where(mark => mark.Says is not null))
                    {
                        // One letter that stands for these words can be used like any other.
                        show.IsMarked = true;
                        if (mark.Shows++ > 0 || mark.Says!.Length is 0 or > 4 || show.Glyphs.Count != 1)
                            show.IsSpecial = true;
                        else
                            show.Glyphs[0] = show.Glyphs[0] with { Text = mark.Says };
                    }

                    if (shows.Count < 200_000)
                        shows.Add(show);
                    matrix = Multiply([1, 0, 0, 1, x, 0], matrix);
                    continues = true;
                }
            }
        }
    }

    private static double Advance(PageFont font, int code, double size, double letter, double space, double stretch) =>
        (font.Width(code) * size + letter + (code == 32 && font.Bytes == 1 ? space : 0)) * stretch;

    private sealed record State
    {
        public double[] Matrix { get; init; } = [1, 0, 0, 1, 0, 0];
        public string Font { get; init; } = "";
        public PdfDict? Direct { get; init; }
        public double Size { get; init; }
        public double Letter { get; init; }
        public double Space { get; init; }
        public double Stretch { get; init; } = 1;
        public double Leading { get; init; }
        public double Rise { get; init; }
        public int Mode { get; init; }
        public string FillSpace { get; init; } = "";
        public string Fill { get; init; } = "";
    }

    private static double[] Multiply(double[] a, double[] b) => PageContent.Multiply(a, b);

    /// <summary>A letter with its place along the line it stands on, and how high that line is.</summary>
    private readonly record struct Placed(Show Show, int Index, double Along, double End, double Across, double Size, int Angle);

    private static List<Placed> Place(List<Show> shows)
    {
        var placed = new List<Placed>();
        foreach (var show in shows)
        {
            if (show.Size == 0 || show.Scale < 1e-6 || show.Height < 0.5)
                continue;
            var (ux, uy) = show.Direction;
            int angle = (int)Math.Round(Math.Atan2(uy, ux) * 180 / Math.PI);
            for (int i = 0; i < show.Glyphs.Count; i++)
            {
                var glyph = show.Glyphs[i];
                var at = show.At(glyph.X, show.Rise);
                double along = at.X * ux + at.Y * uy;
                placed.Add(new Placed(show, i, along, along + glyph.Advance * show.Scale, at.Y * ux - at.X * uy, Math.Abs(show.Height), angle));
            }
        }

        return placed;
    }

    /// <summary>The lines of a page as they can be changed, from the top to the bottom.</summary>
    /// <exception cref="PdfFormatException" />
    public static IReadOnlyList<TextLine> List(PdfFile file, PdfRef page, PageShape shape) => List(value => file.Resolve(value), file.Dict(page) ?? new PdfDict(), shape, out _);

    /// <summary>The same while the page is being changed.</summary>
    internal static IReadOnlyList<TextLine> List(PdfFile.Edit edit, PdfRef page, PageShape shape) => List(edit.Get, edit.Get(page) as PdfDict ?? new PdfDict(), shape, out _);

    private static List<TextLine> List(Func<object?, object?> get, PdfDict page, PageShape shape, out List<Placed> all)
    {
        all = Place(Read(get, page));
        var lines = new List<TextLine>();
        foreach (var direction in all.GroupBy(letter => letter.Angle))
        {
            // Letters that stand on the same line, then those that are near each other.
            var rows = new List<List<Placed>>();
            foreach (var letter in direction.OrderBy(letter => letter.Across))
                if (rows.Count > 0 && Math.Abs(rows[^1][0].Across - letter.Across) < 0.12 * Math.Min(rows[^1][0].Size, letter.Size) + 0.05)
                    rows[^1].Add(letter);
                else
                    rows.Add([letter]);
            // Columns can stand close together. A place where several lines begin is the beginning of one.
            var begins = new Dictionary<int, int>();
            foreach (var row in rows)
            {
                row.Sort((a, b) => a.Along.CompareTo(b.Along));
                for (int i = 0; i < row.Count; i++)
                    if (i == 0 || row[i].Along - row[i - 1].End >= 1.2 * Math.Max(row[i].Size, row[i - 1].Size))
                        begins[(int)Math.Round(row[i].Along * 2)] = begins.GetValueOrDefault((int)Math.Round(row[i].Along * 2)) + 1;
            }

            bool Begins(double along) => Enumerable.Range((int)Math.Round(along * 2) - 1, 3).Sum(place => begins.GetValueOrDefault(place)) >= 3;
            foreach (var row in rows)
            {
                for (int first = 0, i = 1; i <= row.Count; i++)
                {
                    if (i < row.Count && row[i].Along - row[i - 1].End < (Begins(row[i].Along) ? 0.7 : 1.2) * Math.Max(row[i].Size, row[i - 1].Size))
                        continue;
                    if (Make(row[first..i], i < row.Count ? row[i].Along : double.PositiveInfinity, shape, direction) is { } line)
                        lines.Add(line);
                    first = i;
                }
            }
        }

        // The column beside a line can stand a little higher or lower.
        foreach (var direction in lines.GroupBy(line => line.Angle).Select(group => group.OrderBy(line => line.Baseline).ToList()).ToList())
        {
            double most = direction.Max(line => line.Size);
            for (int i = 0; i < direction.Count; i++)
            {
                var line = direction[i];
                double next = line.End + line.Room;
                foreach (int step in (int[])[-1, 1])
                    for (int j = i + step; j >= 0 && j < direction.Count && Math.Abs(direction[j].Baseline - line.Baseline) < 0.8 * most; j += step)
                        if (direction[j] is var other && Math.Abs(other.Baseline - line.Baseline) < 0.8 * Math.Min(line.Size, other.Size) && other.Size >= line.Size * 0.86 && other.Start >= line.End - 0.1 * line.Size)
                            next = Math.Min(next, Math.Max(other.Start, line.End));
                if (next < line.End + line.Room)
                    lines[lines.IndexOf(line)] = line with { Room = next - line.End, EndsAtEdge = false };
            }
        }

        return [.. lines.OrderBy(line => Math.Round(line.Area.Top)).ThenBy(line => line.Area.Left)];
    }

    private static TextLine? Make(List<Placed> letters, double next, PageShape shape, IEnumerable<Placed> others)
    {
        var cells = new List<Cell>();
        var problem = TextProblem.None;
        int twice = 0;
        double size = letters.Max(letter => letter.Size), across = letters[0].Across;
        var riders = others.Where(other => IsRider(other, across, size)).ToList();
        for (int i = 0; i < letters.Count; i++)
        {
            var letter = letters[i];
            var glyph = letter.Show.Glyphs[letter.Index];
            if (cells.Count > 0)
            {
                double gap = letter.Along - cells[^1].End - riders.Where(rider => rider.Along >= cells[^1].End - size * 0.1 && rider.End <= letter.Along + size * 0.1).Sum(rider => rider.End - rider.Along);
                if (gap > 0.18 * size && !string.IsNullOrWhiteSpace(cells[^1].Text) && !string.IsNullOrWhiteSpace(glyph.Text))
                    cells.Add(new Cell(null, 0, " ", cells[^1].End, letter.Along));
                else if (letter.Along < cells[^1].Start + 0.3 * (cells[^1].End - cells[^1].Start) && glyph.Text == cells[^1].Text && !string.IsNullOrWhiteSpace(glyph.Text))
                    twice++;
            }

            if (glyph.Text is null)
                problem = TextProblem.UnknownLetters;
            cells.Add(new Cell(letter.Show, letter.Index, glyph.Text ?? "\uFFFD", letter.Along, letter.End));
        }

        // Empty paper at the ends is nothing that somebody would look for.
        var after = new List<Cell>();
        while (cells.Count > 0 && string.IsNullOrWhiteSpace(cells[^1].Text))
        {
            after.Add(cells[^1]);
            cells.RemoveAt(cells.Count - 1);
        }

        while (cells.Count > 0 && string.IsNullOrWhiteSpace(cells[0].Text))
            cells.RemoveAt(0);
        if (cells.Count == 0)
            return null;
        string text = string.Concat(cells.Select(cell => cell.Text));
        var shows = cells.Where(cell => cell.Show is not null).Select(cell => cell.Show!).Distinct().ToList();
        if (shows.All(show => show.IsHidden))
            problem = TextProblem.Hidden;
        else if (shows.Exists(show => show.Font is null or { IsKnown: false }))
            problem = TextProblem.UnknownLetters;
        else if (problem == TextProblem.None && text.EnumerateRunes().Any(rune => IsJoined(rune.Value)))
            problem = TextProblem.Script;
        else if (problem == TextProblem.None && (twice * 5 > cells.Count || shows.Exists(show => show.IsSpecial || show.IsHidden || show.Size < 0 || show.Stretch <= 0) || shows.Select(show => show.Part).Distinct().Count() > 1))
            problem = TextProblem.Special;
        else if (problem == TextProblem.None && shows[0].Part.IsShared)
            problem = TextProblem.Shared;
        var one = cells.First(cell => cell.Show is not null).Show!;
        var area = Area(one, cells[0].Start, cells[^1].End, across, size, shape);
        var (ux, uy) = one.Direction;
        // Where the page ends, in the direction of the line.
        var corners = new[] { new PointD(0, 0), new PointD(shape.Width, 0), new PointD(0, shape.Height), new PointD(shape.Width, shape.Height) }.Select(shape.ToFile).Select(corner => corner.X * ux + corner.Y * uy).ToList();
        double edge = corners.Max();
        var turned = shape.ToView(new PointD(ux, uy));
        var origin = shape.ToView(new PointD(0, 0));
        return new TextLine(text, area, size, Math.Atan2(turned.Y - origin.Y, turned.X - origin.X) * 180 / Math.PI, Math.Min(next, edge) - cells[^1].End, problem) { Cells = cells, After = after, Baseline = across, EndsAtEdge = next >= edge, Margin = cells[0].Start - corners.Min() };
    }

    private static RectD Area(Show show, double from, double to, double across, double size, PageShape shape)
    {
        var (ux, uy) = show.Direction;
        double up = size * (show.Font?.Top ?? 0.8), down = size * (show.Font?.Bottom ?? -0.2);
        // Which side is up depends on whether the letters are mirrored.
        if (show.Place[0] * show.Place[3] - show.Place[1] * show.Place[2] < 0)
            (up, down) = (-down, -up);
        PointD At(double along, double above) => shape.ToView(new PointD(along * ux - (across + above) * uy, along * uy + (across + above) * ux));
        PointD[] corners = [At(from, up), At(to, up), At(from, down), At(to, down)];
        return new RectD(corners.Min(p => p.X), corners.Min(p => p.Y), corners.Max(p => p.X), corners.Max(p => p.Y));
    }

    /// <summary>A small letter above or below the line that goes along with it, such as the number of a footnote.</summary>
    private static bool IsRider(Placed letter, double across, double size) =>
        letter.Size < size * 0.86 && Math.Abs(letter.Across - across) is var away && away < size * 0.65 && away >= 0.12 * letter.Size + 0.05;

    private static bool IsJoined(int rune) => rune is >= 0x0590 and < 0x10A0 or >= 0x1780 and < 0x1800 or >= 0xFB1D and < 0xFE00 or >= 0xFE70 and < 0xFEFF;

    // Changing

    /// <summary>Where a line would end with the first letters of another text, along its direction. Null when a letter is in no font.</summary>
    internal static double? EndOf(TextLine line, string text, int length)
    {
        var cells = line.Cells;
        var (first, last, from, to) = Different(cells, text);
        try
        {
            if (length <= from)
                return cells[Math.Max(CellsIn(cells, 0, length) - 1, 0)].End;
            var (show, start, end) = HostOf(cells, first, last, text[from..to]);
            if (length < to)
                return start + Compose(show, text[from..length]).Sum(piece => piece.Width) * show.Scale;
            double shift = from == to && first == last ? 0 : Compose(show, text[from..to]).Sum(piece => piece.Width) * show.Scale - (end - start);
            int until = CellsIn(cells, last, length - to);
            return (until > last ? cells[until - 1].End : end) + shift;
        }
        catch (TextProblemException)
        {
            return null;
        }
    }

    /// <summary>How much of the end of a line stays as it is in another text.</summary>
    internal static int SameAtEnd(TextLine line, string text) => text.Length - Different(line.Cells, text).To;

    private static int CellsIn(IReadOnlyList<Cell> cells, int from, int letters)
    {
        while (from < cells.Count && letters >= cells[from].Text.Length)
            letters -= cells[from++].Text.Length;
        return from;
    }

    /// <summary>What is not the same at the beginning and at the end.</summary>
    private static (int First, int Last, int From, int To) Different(IReadOnlyList<Cell> cells, string text)
    {
        int first = 0, last = cells.Count, from = 0, to = text.Length;
        while (first < last && string.CompareOrdinal(text, from, cells[first].Text, 0, cells[first].Text.Length) == 0 && from + cells[first].Text.Length <= to)
            from += cells[first++].Text.Length;
        while (last > first && to - cells[last - 1].Text.Length >= from && string.CompareOrdinal(text, to - cells[last - 1].Text.Length, cells[last - 1].Text, 0, cells[last - 1].Text.Length) == 0)
            to -= cells[--last].Text.Length;
        return (first, last, from, to);
    }

    /// <summary>The new letters look like those that they replace, or like the ones before them. After the dot of a list they look like what follows.</summary>
    private static (Show Show, double Start, double End) HostOf(IReadOnlyList<Cell> cells, int first, int last, string added)
    {
        List<Cell?> hosts = [cells.Skip(first).Take(last - first).FirstOrDefault(cell => cell.Show is not null), cells.Take(first).LastOrDefault(cell => cell.Show is not null), cells.Skip(last).FirstOrDefault(cell => cell.Show is not null)];
        hosts = [.. cells.Skip(first).Take(last - first).Where(cell => cell.Show is { IsMarked: false }).Take(1), hosts[1] is { Show.IsMarked: true } ? cells.Take(first).LastOrDefault(cell => cell.Show is { IsMarked: false }) : hosts[1], hosts[2] is { Show.IsMarked: true } ? cells.Skip(last).FirstOrDefault(cell => cell.Show is { IsMarked: false }) : hosts[2]];
        if (hosts.TrueForAll(cell => cell is null))
            throw new TextProblemException(TextProblem.Special);
        var host = hosts.Find(cell => cell is not null && added.EnumerateRunes().All(rune => Rune.IsWhiteSpace(rune) || OwnCode(cell.Show!.Font!, rune.ToString()) is not null)) ?? hosts.Find(cell => cell is not null);
        double start = first < last ? cells[first].Start : first > 0 ? cells[first - 1].End : cells[0].Start;
        return (host!.Show!, start, last < cells.Count ? first < last ? cells[last].Start : start : cells[last - 1].End);
    }

    /// <summary>Writes a line of its own below others, in the look of the end of the line that it goes on from.</summary>
    /// <param name="across">How high it stands, as <see cref="TextLine.Baseline"/> counts.</param>
    internal static TextChange Add(PdfFile.Edit edit, PdfRef page, PageShape shape, TextLine like, double across, string text)
    {
        var show = like.Cells.Last(cell => cell.Show is not null).Show!;
        var pieces = Compose(show, text);
        var (ux, uy) = show.Direction;
        static string N(double value) => PdfWriter.Format(value);
        var name = new PdfNameText(show.FontName);
        var content = new StringBuilder($"q BT {show.Fill} {N(show.Letter)} Tc {N(show.Space)} Tw {N(show.Stretch * 100)} Tz {show.Mode} Tr {name} {N(show.Size)} Tf ");
        content.Append($"{N(show.Place[0])} {N(show.Place[1])} {N(show.Place[2])} {N(show.Place[3])} {N(like.Start * ux - across * uy)} {N(like.Start * uy + across * ux)} Tm ");
        var fonts = new PdfDict();
        foreach (var piece in pieces)
            if (piece.Codes.Length == 0)
                content.Append($"[{N(-piece.Width * 1000 / (show.Size * show.Stretch))}] TJ ");
            else if (piece.Other is null)
                content.Append($"<{Convert.ToHexString(piece.Codes)}> Tj ");
            else
            {
                string other = "Odd" + piece.Other.Name.Replace("-", "", StringComparison.Ordinal);
                fonts[other] = piece.Other.ToDict();
                content.Append($"/{other} {N(show.Size)} Tf <{Convert.ToHexString(piece.Codes)}> Tj {name} {N(show.Size)} Tf ");
            }

        PageContent.Append(edit, page, content.Append("ET Q").ToString(), "Font", fonts);
        return new TextChange(Area(show, like.Start, like.Start + pieces.Sum(piece => piece.Width) * show.Scale, across, like.Size, shape), fonts.Count > 0, false);
    }

    /// <summary>Whether the last letters of a line all look the same, and also like the beginning of the next one.</summary>
    /// <param name="next">Null when they go to a line of their own.</param>
    internal static bool IsSameLook(TextLine line, int letters, TextLine? next)
    {
        var last = line.Cells.Last(cell => cell.Show is not null).Show!;
        if (next is null && (last.Part.Name is not null || last.Rise != 0 || last.Mode != 0))
            return false;
        static (string, string, double, int, double) Look(Show show) => (show.FontName, show.Fill, Math.Round(show.Height, 2), show.Mode, show.Rise);
        var want = Look(next is null ? last : next.Cells.First(cell => cell.Show is not null).Show!);
        for (int i = line.Cells.Count - 1; i >= 0 && letters > 0; letters -= line.Cells[i--].Text.Length)
            if (line.Cells[i].Show is { } show && !string.IsNullOrWhiteSpace(line.Cells[i].Text) && Look(show) != want)
                return false;
        return true;
    }

    /// <summary>Where a line of its own would be. See <see cref="Add"/>.</summary>
    internal static RectD AreaBelow(TextLine like, double across, double end, PageShape shape) => Area(like.Cells.Last(cell => cell.Show is not null).Show!, like.Start, end, across, like.Size, shape);

    /// <summary>How wide this is in the look of a line. Null when a letter is in no font.</summary>
    internal static double? WidthOf(TextLine like, string text)
    {
        try
        {
            var show = like.Cells.Last(cell => cell.Show is not null).Show!;
            return Compose(show, text).Sum(piece => piece.Width) * show.Scale;
        }
        catch (TextProblemException)
        {
            return null;
        }
    }

    /// <summary>
    /// Where a line is held: 0 at its beginning, 1 at its end as the numbers of a table, and 0.5 in its middle as a title.
    /// A file does not say it, so other lines have to stand in the same way.
    /// </summary>
    internal static double SideOf(IReadOnlyList<TextLine> lines, TextLine line)
    {
        var others = lines.Where(other => Math.Abs(other.Angle - line.Angle) < 0.6 && Math.Abs(other.Size - line.Size) < 0.2 * line.Size && Math.Abs(other.Baseline - line.Baseline) > 0.5 * line.Size).ToList();
        double near = 0.06 * line.Size + 0.1;
        // Those that follow each other without a large hole.
        List<TextLine> Alike(Func<TextLine, double> place)
        {
            var found = new List<TextLine>();
            foreach (int way in (int[])[-1, 1])
            {
                double last = line.Baseline;
                foreach (var other in others.Where(other => (other.Baseline - line.Baseline) * way > 0 && Math.Abs(place(other) - place(line)) < near).OrderBy(other => Math.Abs(other.Baseline - line.Baseline)))
                {
                    if (Math.Abs(other.Baseline - last) > 5 * line.Size)
                        break;
                    found.Add(other);
                    last = other.Baseline;
                }
            }

            return found;
        }

        static double Middle(TextLine one) => (one.Start + one.End) / 2;
        var (begins, ends, middles) = (Alike(one => one.Start), Alike(one => one.End), Alike(Middle));
        int most = ends.Count == 0 ? 0 : ends.Max(one => ends.Count(other => Math.Abs(other.Start - one.Start) < near));
        int digits = line.Text.Count(char.IsDigit), letters = line.Text.Count(char.IsLetter);
        bool isNumber = digits > 0 && letters <= 3 && line.Text.Length < 25;
        // In a paragraph with straight edges, all lines end at the same place too. But most of them also begin at the same one.
        if (ends.Count >= 2 && (ends.Count > begins.Count || ends.Count == begins.Count && isNumber && line.Text.Length > 3 && line.Text[^3] is '.' or ',') && (isNumber || most * 2 <= ends.Count))
            return 1;
        int apart = middles.Count(one => Math.Abs(one.Start - line.Start) > 0.15 * line.Size);
        if (apart >= 2 && apart > begins.Count && apart > ends.Count)
            return 0.5;
        // A title can stand alone, in the middle of the page.
        double width = line.End - line.Start;
        return begins.Count == 0 && line.EndsAtEdge && Math.Abs(line.Margin - line.Room) < 0.1 * line.Size + 0.2 && width < 0.6 * (width + line.Margin + line.Room) ? 0.5 : 0;
    }

    /// <summary>Writes something else in this line. What comes after it in the line moves along, or what is before it when the line is held at its end.</summary>
    /// <exception cref="TextProblemException" />
    public static TextChange Change(PdfFile.Edit edit, PdfRef page, PageShape shape, TextLine line, string text)
    {
        if (line.Problem != TextProblem.None)
            throw new TextProblemException(line.Problem);
        text = string.Join(' ', text.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Normalize(NormalizationForm.FormC);
        if (text.EnumerateRunes().Any(rune => IsJoined(rune.Value)))
            throw new TextProblemException(TextProblem.Script);
        // Read again, because the edit may have changed the page already.
        var dict = edit.ChangeDict(page);
        var lines = List(edit.Get, dict, shape, out var all);
        var now = lines.Find(other => other.Text == line.Text && Math.Abs(other.Baseline - line.Baseline) < 0.01 && Math.Abs(other.Cells[0].Start - line.Cells[0].Start) < 0.01)
            ?? throw new TextProblemException(TextProblem.Unsafe);
        var cells = now.Cells;
        var (first, last, from, to) = Different(cells, text);
        if (first == last && from == to)
            return new TextChange(now.Area, false, false);
        string added = text[from..to];

        var (show, start, end) = HostOf(cells, first, last, added);
        bool isBefore = !cells.Take(last).Any(cell => ReferenceEquals(cell.Show, show));
        var made = Compose(show, added);
        double shift = made.Sum(piece => piece.Width) * show.Scale - (end - start);

        double side = SideOf(lines, now), back = shift * side;
        double before = lines.Where(other => other != now && Math.Abs(other.Angle - now.Angle) < 0.6 && Math.Abs(other.Baseline - now.Baseline) < 0.8 * Math.Min(now.Size, other.Size) && other.End <= now.Start + 0.1 * now.Size).Select(other => now.Start - other.End).Append(now.Margin).Min();

        var gone = cells.Skip(first).Take(last - first).Where(cell => cell.Show is not null).Select(cell => (cell.Show!, cell.Index)).ToHashSet();
        var moved = cells.Skip(last).Concat(now.After).Where(cell => cell.Show is not null).Select(cell => (cell.Show!, cell.Index)).ToHashSet();
        var led = back == 0 ? [] : cells.Take(first).Where(cell => cell.Show is not null).Select(cell => (cell.Show!, cell.Index)).ToHashSet();
        double tail = cells[^1].End;
        foreach (var other in all)
            if (other.Angle == all.First(one => ReferenceEquals(one.Show, show)).Angle && IsRider(other, now.Baseline, now.Size) && other.Along >= (back == 0 ? start : cells[0].Start) - now.Size * 0.1 && other.Along <= tail + now.Size)
                (other.Along < start - now.Size * 0.1 ? led : other.Along >= end - now.Size * 0.1 ? moved : gone).Add((other.Show, other.Index));

        var part = show.Part;
        if (all.Exists(letter => (moved.Contains((letter.Show, letter.Index)) || led.Contains((letter.Show, letter.Index))) && !ReferenceEquals(letter.Show.Part, part)))
            throw new TextProblemException(TextProblem.Special);
        var fonts = new PdfDict();
        var pieces = new List<(long Start, long End, byte[] Text)>();
        double carry = 0;
        foreach (var one in all.Select(letter => letter.Show).Distinct().Where(one => ReferenceEquals(one.Part, part)).OrderBy(one => one.Start))
        {
            if (!one.Continues)
                carry = 0;
            bool isHost = ReferenceEquals(one, show);
            if (Math.Abs(carry) < 1e-9 && !isHost && !Enumerable.Range(0, one.Glyphs.Count).Any(i => gone.Contains((one, i)) || moved.Contains((one, i)) && Math.Abs(shift - back) > 1e-9 || led.Contains((one, i))))
                continue;
            double insertAt = isHost ? (start - back - Along(one, 0)) / one.Scale : double.NaN;
            pieces.Add((one.Start, one.End, Rewrite(one, gone, moved, (shift - back) / one.Scale, led, -back / one.Scale, isHost ? made : [], insertAt, isBefore, ref carry, fonts)));
        }

        var content = new MemoryStream();
        long at = 0;
        foreach (var (begin, stop, bytes) in pieces)
        {
            content.Write(part.Data, (int)at, (int)(begin - at));
            content.Write(bytes);
            at = stop;
        }

        content.Write(part.Data, (int)at, part.Data.Length - (int)at);
        Put(edit, dict, part, content.ToArray(), fonts);
        double newStart = cells[0].Start - back, newEnd = tail + shift - back;
        return new TextChange(Area(show, newStart, Math.Max(newStart + 0.1, newEnd), now.Baseline, now.Size, shape), fonts.Count > 0, shift > 0.5 && (shift - back > now.Room || back > before));
    }

    private static double Along(Show show, double x)
    {
        var (ux, uy) = show.Direction;
        var at = show.At(x, show.Rise);
        return at.X * ux + at.Y * uy;
    }

    private static void Put(PdfFile.Edit edit, PdfDict page, Part part, byte[] content, PdfDict fonts)
    {
        // The resources may be shared with other pages, so this page gets its own.
        PdfDict Own(PdfDict owner, object? now)
        {
            var own = (PdfDict?)PdfValues.Clone(edit.Dict(now)) ?? new PdfDict();
            if (fonts.Count > 0)
            {
                var list = (PdfDict?)PdfValues.Clone(edit.Dict(own.Get("Font"))) ?? new PdfDict();
                foreach (var (name, font) in fonts)
                    list[name] = font;
                own["Font"] = list;
            }

            owner["Resources"] = own;
            return own;
        }

        if (part.Name is null)
        {
            page["Contents"] = edit.Add(PdfStream.Packed(content));
            if (fonts.Count > 0)
                Own(page, Pages.Inherit(edit.Get, page, "Resources"));
            return;
        }

        var about = (PdfDict)PdfValues.Clone(part.Stream!.Dict)!;
        foreach (var key in (string[])["Filter", "DecodeParms", "Length", "F", "FFilter", "FDecodeParms", "DL"])
            about.Remove(key);
        if (fonts.Count > 0)
            Own(about, part.Resources);
        var made = edit.Add(PdfStream.Packed(content, about));
        var resources = (PdfDict?)PdfValues.Clone(edit.Dict(Pages.Inherit(edit.Get, page, "Resources"))) ?? new PdfDict();
        var forms = (PdfDict?)PdfValues.Clone(edit.Dict(resources.Get("XObject"))) ?? new PdfDict();
        forms[part.Name] = made;
        resources["XObject"] = forms;
        page["Resources"] = resources;
    }

    /// <summary>Letters in one font, or a gap when there are none.</summary>
    private sealed record Piece(PageFont? Other, byte[] Codes, double Width);

    private static int? OwnCode(PageFont font, string letter) => font.CodeOf(letter) ?? letter switch
    {
        "'" => font.CodeOf("\u2019"), "\u2019" => font.CodeOf("'"),
        "\"" => font.CodeOf("\u201D"), "\u201C" or "\u201D" => font.CodeOf("\""),
        "\u00A0" => font.CodeOf(" "), "\u2010" or "\u2011" => font.CodeOf("-"),
        _ => null
    };

    private static List<Piece> Compose(Show show, string text)
    {
        // Two letters that are drawn as one are two again when the font has only those.
        if (text.Any(c => c is >= '\uFB00' and <= '\uFB06' && OwnCode(show.Font!, c.ToString()) is null))
            text = string.Concat(text.Select(c => c is >= '\uFB00' and <= '\uFB06' && OwnCode(show.Font!, c.ToString()) is null ? c.ToString().Normalize(NormalizationForm.FormKC) : c.ToString()));
        var font = show.Font!;
        PageFont? other = null;
        var pieces = new List<Piece>();
        foreach (var rune in text.EnumerateRunes())
        {
            string letter = rune.ToString();
            if (OwnCode(font, letter) is { } own)
            {
                Add(null, font, own);
                continue;
            }

            if (Rune.IsWhiteSpace(rune))
            {
                pieces.Add(new Piece(null, [], (0.26 * show.Size + show.Letter) * show.Stretch));
                continue;
            }

            other ??= PageFont.Standard(font);
            if (other.CodeOf(letter) is not { } borrowed)
                throw new TextProblemException(TextProblem.MissingLetter, letter);
            Add(other, other, borrowed);
        }

        return pieces;

        void Add(PageFont? special, PageFont from, int code)
        {
            double width = Advance(from, code, show.Size, show.Letter, show.Space, show.Stretch);
            if (pieces.Count > 0 && pieces[^1].Codes.Length > 0 && ReferenceEquals(pieces[^1].Other, special))
                pieces[^1] = new Piece(special, [.. pieces[^1].Codes, .. from.BytesOf(code)], pieces[^1].Width + width);
            else
                pieces.Add(new Piece(special, from.BytesOf(code), width));
        }
    }

    /// <summary>The same command with other letters, or with letters in other places.</summary>
    /// <param name="carry">How far the pen is from where it was before, after the command that came before and after this one.</param>
    private static byte[] Rewrite(Show show, HashSet<(Show, int)> gone, HashSet<(Show, int)> moved, double shift, HashSet<(Show, int)> led, double leads, List<Piece> added, double insertAt, bool isBefore, ref double carry, PdfDict fonts)
    {
        var output = new MemoryStream();
        void Say(string text) => output.Write(Encoding.Latin1.GetBytes(text));
        if (show.Word == "\"")
            Say($"{PdfWriter.Format(show.Space)} Tw {PdfWriter.Format(show.Letter)} Tc ");
        if (show.Word is "'" or "\"")
            Say("T* ");
        double pen = carry / show.Scale;
        bool isOpen = false, isInserted = added.Count == 0;
        var codes = new List<byte>();
        void Flush()
        {
            if (codes.Count == 0)
                return;
            Say($"<{Convert.ToHexString([.. codes])}>");
            codes.Clear();
        }

        void MoveTo(double x)
        {
            if (Math.Abs(x - pen) < 0.0005 * Math.Abs(show.Size * show.Stretch))
                return;
            Flush();
            if (!isOpen)
                Say("[");
            isOpen = true;
            Say(PdfWriter.Format(Math.Round(-(x - pen) * 1000 / (show.Size * show.Stretch), 3)) + " ");
            pen = x;
        }

        void Letter(byte[] code, double width)
        {
            if (!isOpen)
                Say("[");
            isOpen = true;
            codes.AddRange(code);
            pen += width;
        }

        void Close()
        {
            Flush();
            if (isOpen)
                Say("] TJ ");
            isOpen = false;
        }

        void Insert()
        {
            isInserted = true;
            MoveTo(insertAt);
            foreach (var piece in added)
                if (piece.Codes.Length == 0)
                    MoveTo(pen + piece.Width);
                else if (piece.Other is null)
                    Letter(piece.Codes, piece.Width);
                else
                {
                    Close();
                    string name = "Odd" + piece.Other.Name.Replace("-", "", StringComparison.Ordinal);
                    fonts[name] = piece.Other.ToDict();
                    Say($"/{name} {PdfWriter.Format(show.Size)} Tf <{Convert.ToHexString(piece.Codes)}> Tj {new PdfNameText(show.FontName)} {PdfWriter.Format(show.Size)} Tf ");
                    pen += piece.Width;
                }
        }

        if (isBefore && !isInserted)
            Insert();
        for (int i = 0; i < show.Glyphs.Count; i++)
        {
            var glyph = show.Glyphs[i];
            if (!isInserted && (gone.Contains((show, i)) || moved.Contains((show, i))))
                Insert();
            if (gone.Contains((show, i)))
                continue;
            MoveTo(glyph.X + (moved.Contains((show, i)) ? shift : led.Contains((show, i)) ? leads : 0));
            Letter(show.Font!.BytesOf(glyph.Code), glyph.Advance);
        }

        if (!isInserted)
            Insert();
        Close();
        carry = (pen - show.Length) * show.Scale;
        return output.ToArray();
    }

    /// <summary>A name as it is written in the content of a page.</summary>
    private readonly record struct PdfNameText(string Name)
    {
        public override string ToString() => "/" + string.Concat(Name.Select(c => c is > ' ' and <= '~' and not '#' && !Lexer.IsDelimiter(c) ? c.ToString() : $"#{(int)c:X2}"));
    }
}
