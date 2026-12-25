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

    /// <summary>It stands in a field, or in text that somebody added, and not in the page itself.</summary>
    OnTop,
    /// <summary>The new words would go over the edge of the page, where nobody can read them.</summary>
    NoRoom,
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
    /// <summary>The text with the signs of <see cref="Raised"/> for small letters above and below the line.</summary>
    internal string Inner { get; init; } = Text;
    /// <summary>The last letter that stands on the line.</summary>
    internal TextLines.Show Last => Cells.Last(cell => cell.IsBase).Show!;
    internal double Baseline { get; init; }
    /// <summary>Spaces after the last word. They go where that word goes.</summary>
    internal IReadOnlyList<TextLines.Cell> After { get; init; } = [];
    /// <summary>Whether nothing else stands after it in the same line.</summary>
    internal bool EndsAtEdge { get; init; }
    /// <summary>The lines under it, or through it.</summary>
    internal IReadOnlyList<TextLines.Drawing> Rules { get; init; } = [];
    /// <summary>Whether a line of a table, or the end of a frame, is right under it. Then nothing that stands lower goes on from it.</summary>
    internal bool HasFloor { get; init; }

    /// <summary>Whether a dot is drawn before it, or stands there as a line of its own. Then it begins something in a list.</summary>
    internal bool HasDot { get; init; }
    /// <summary>How much paper is before it.</summary>
    internal double Margin { get; init; }

    /// <summary>How far it could go to the left before the line of a cell is there, or the edge of the page.</summary>
    internal double Before { get; init; }
    internal double Start => Cells[0].Start;
    internal double End => Cells[^1].End;
    /// <summary>The name of its font. Empty when the file does not say it.</summary>
    public string Family => Last.Font is { } font ? FontNames.Read(font.Name, 0, 0).Family : "";

    /// <summary>Whether its words have different fonts, colors, or sizes.</summary>
    public bool IsMixed => Cells.Where(cell => cell.IsBase && cell.Text.Trim().Length > 0).Select(cell => (cell.Show!.FontName, cell.Show.Fill, Math.Round(cell.Show.Height, 1))).Distinct().Skip(1).Any();

    /// <summary>The size that most of its letters have.</summary>
    public double UsualSize => _usual ??= Cells.Where(cell => cell.IsBase && cell.Text.Trim().Length > 0).GroupBy(cell => Math.Round(cell.Show!.Height, 1)).MaxBy(size => size.Count())?.First().Show!.Height ?? Size;

    private double? _usual;

    /// <summary>Where the text is from one place between two of its letters to another one, as the page is shown.</summary>
    public RectD Between(int from, int to, PageShape shape)
    {
        double At(int place)
        {
            int index = 0;
            foreach (var cell in Cells)
            {
                if (index >= place)
                    return cell.Start;
                index += Raised.Plain(cell.Text).Length;
            }

            return End;
        }

        return TextLines.Area(Last, At(Math.Min(from, to)), At(Math.Max(from, to)), Baseline, Size, shape);
    }

    /// <summary>Where these letters of the text are on the page as it is shown, and how big they are. Null when it has no such letters.</summary>
    public (RectD Area, double Size)? PartOf(int start, int length, PageShape shape)
    {
        int index = 0;
        var chosen = new List<TextLines.Cell>();
        foreach (var cell in Cells)
        {
            int next = index + Raised.Plain(cell.Text).Length;
            if (index < start + length && next > start && cell.Show is not null && cell.Text.Trim().Length > 0)
                chosen.Add(cell);
            index = next;
        }

        return chosen.Count == 0 ? null : (TextLines.Area(Last, chosen.Min(cell => cell.Start), chosen.Max(cell => cell.End), Baseline, Size, shape), chosen[0].Show!.Height);
    }

    /// <summary>Which letter of the text is at a place of the page as it is shown, and whether the place is in its second half.</summary>
    public (int Index, bool IsAfter) LetterAt(PointD at, PageShape shape)
    {
        var (ux, uy) = Last.Direction;
        var place = shape.ToFile(at);
        double along = place.X * ux + place.Y * uy;
        int index = 0;
        for (int i = 0; i < Cells.Count; index += Raised.Plain(Cells[i++].Text).Length)
            if (along < Cells[i].End || i == Cells.Count - 1)
                return (index, along > (Cells[i].Start + Cells[i].End) / 2);
        return (0, false);
    }

    internal bool IsMirrored => Cells.First(cell => cell.Show is not null).Show!.Place is var place && place[0] * place[3] - place[1] * place[2] < 0;
}

/// <param name="UsesOtherFont">Some letters are not in the font of the file, so one that looks like it shows them.</param>
/// <param name="IsTooLong">It runs into something else, or over the edge of the page.</param>
public sealed record TextChange(RectD Area, bool UsesOtherFont, bool IsTooLong)
{
    /// <summary>Whether some of the words are outside of the page.</summary>
    public bool IsCut { get; init; }
}

/// <summary>
/// Finds the lines that are written on a page, and changes one of them. Only the letters that are really different are
/// written again. Everything else on the page stays as it is in the file, byte by byte.
/// </summary>
public static partial class TextLines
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
        /// <summary>The same when the file never said a color, which means black.</summary>
        public string FillAgain => Fill.Length > 0 ? Fill : "0 g";
        /// <summary>The file says in other words what this shows, as Chrome does for two letters that are drawn as one. New letters would be hidden by that.</summary>
        public bool IsMarked;
        /// <summary>Nothing outside of this is shown, as the file counts. Null when nothing cuts it.</summary>
        public RectD? Clip { get; init; }
        public required Part Part;
        public readonly List<Glyph> Glyphs = [];
        public double Length;
        /// <summary>How far apart its letters stand on the page when that is wide on purpose, as in some titles.</summary>
        public double Spread;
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

    /// <summary>Lines, shapes, and pictures on the page itself, or a place that cuts what comes after it.</summary>
    /// <param name="Matrix">What its coordinates mean on the page.</param>
    /// <param name="Box">Where it is, as the file counts.</param>
    internal sealed record Drawing(long Start, long End, double[] Matrix, RectD Box, bool IsClip)
    {
        /// <summary>Its level and upright edges that are long enough for a table, as the file counts.</summary>
        public IReadOnlyList<RectD> Edges { get; init; } = [];
        /// <summary>Whether its edges are drawn as lines, and it is not only filled with a color.</summary>
        public bool IsLined { get; init; }
    }

    /// <summary>A part of the page that may have other words for whoever can't see it.</summary>
    private sealed class Mark
    {
        public string? Says;
        public int Shows;
    }

    /// <summary>A letter of a line, or a gap between words that is only empty paper.</summary>
    internal sealed record Cell(Show? Show, int Index, string Text, double Start, double End)
    {
        /// <summary>Whether it is a letter that stands on the line, and not above or below it.</summary>
        public bool IsBase => Show is not null && !Raised.Has(Text);
    }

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

    internal static (List<Show> Shows, List<Drawing> Drawings, Part Page) Read(Func<object?, object?> get, PdfDict page)
    {
        var shows = new List<Show>();
        var drawings = new List<Drawing>();
        var fonts = new Dictionary<PdfDict, PageFont>(ReferenceEqualityComparer.Instance);
        PdfDict? Dict(object? value) => get(value) switch { PdfDict plain => plain, PdfStream stream => stream.Dict, _ => null };
        var top = new Part { Data = Content(get, page), Resources = Dict(Pages.Inherit(get, page, "Resources")) };
        var seen = new Dictionary<string, List<Part>>(StringComparer.Ordinal);
        Look(top, new State(), 0);
        foreach (var several in seen.Values.Where(parts => parts.Count > 1))
            foreach (var part in several)
                part.IsShared = true;
        return (shows, drawings, top);

        void Look(Part part, State now, int depth)
        {
            var lexer = new Lexer(part.Data);
            var values = new List<object?>();
            var before = new Stack<State>();
            var marks = new Stack<Mark>();
            double[] matrix = [1, 0, 0, 1, 0, 0], line = matrix;
            bool continues = false;
            long start = 0, shapeStart = -1;
            bool cuts = false;
            var shape = new List<PointD>();
            var edges = new List<RectD>();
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

                void Point(double x, double y)
                {
                    if (shapeStart < 0)
                        (shapeStart, cuts) = (start, false);
                    shape.Add(new PointD(x * now.Matrix[0] + y * now.Matrix[2] + now.Matrix[4], x * now.Matrix[1] + y * now.Matrix[3] + now.Matrix[5]));
                }

                void Edge(PointD from, PointD to)
                {
                    if (Math.Min(Math.Abs(from.X - to.X), Math.Abs(from.Y - to.Y)) < 0.1 && Math.Max(Math.Abs(from.X - to.X), Math.Abs(from.Y - to.Y)) >= 4 && edges.Count < 100_000)
                        edges.Add(RectD.Around(from, to));
                }

                void Drawn(bool isClip = false, bool isLined = false)
                {
                    if (cuts && shape.Count > 0 && RectD.Around(new(shape.Min(p => p.X), shape.Min(p => p.Y)), new(shape.Max(p => p.X), shape.Max(p => p.Y))) is var cut)
                        now = now with { Clip = now.Clip is { } outer ? new RectD(Math.Max(outer.Left, cut.Left), Math.Max(outer.Top, cut.Top), Math.Min(outer.Right, cut.Right), Math.Min(outer.Bottom, cut.Bottom)) : cut };
                    cuts = false;
                    if (part.Name is null && shapeStart >= 0 && shape.Count > 0 && drawings.Count < 200_000)
                        drawings.Add(new Drawing(shapeStart, lexer.Position, now.Matrix, new RectD(shape.Min(p => p.X), shape.Min(p => p.Y), shape.Max(p => p.X), shape.Max(p => p.Y)), isClip) { Edges = [.. edges], IsLined = isLined });
                    shape.Clear();
                    edges.Clear();
                    shapeStart = -1;
                }

                switch (word)
                {
                    case "m" or "l":
                        Point(N(2), N(1));
                        if (word == "l" && shape.Count > 1)
                            Edge(shape[^2], shape[^1]);
                        break;
                    case "c" or "v" or "y":
                        for (int i = values.Count; i >= 2; i -= 2)
                            Point(N(i), N(i - 1));
                        break;
                    case "re":
                        Point(N(4) + N(2), N(3));
                        Point(N(4) + N(2), N(3) + N(1));
                        Point(N(4), N(3) + N(1));
                        Point(N(4), N(3));
                        for (int i = 1; i <= 4; i++)
                            Edge(shape[^i], shape[^(i % 4 + 1)]);
                        break;
                    case "W" or "W*":
                        cuts = true;
                        break;
                    case "n":
                        if (!cuts)
                            shape.Clear();
                        Drawn(isClip: true);
                        break;
                    case "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*":
                        // Drawn and cutting at once is too much to take apart.
                        Drawn(cuts, word is not ("f" or "F" or "f*"));
                        break;
                    case "BI":
                        Point(0, 0);
                        Point(1, 1);
                        Point(0, 1);
                        Point(1, 0);
                        break;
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
                        Drawn();
                        break;
                    case "Do" when depth == 0 && values is [.., PdfName picture] && get(Dict(part.Resources?.Get("XObject"))?.Get(picture.Value)) is PdfStream { Dict: var what } && !what.IsName("Subtype", "Form"):
                        Point(0, 0);
                        Point(1, 1);
                        Point(0, 1);
                        Point(1, 0);
                        Drawn();
                        break;
                    case "Do" when depth < 8 && values is [.., PdfName name] && get(Dict(part.Resources?.Get("XObject"))?.Get(name.Value)) is PdfStream { Dict: var about } form && about.IsName("Subtype", "Form"):
                        var inner = new Part { Data = Filters.Decode(form, get).Data, Resources = Dict(about.Get("Resources")) ?? part.Resources, Name = name.Value, Stream = form, IsShared = depth > 0 };
                        if (depth == 0)
                        {
                            if (!seen.TryGetValue(name.Value, out var same))
                                seen[name.Value] = same = [];
                            same.Add(inner);
                        }

                        if (depth == 0 && get(about.Get("BBox")) is PdfArray { Count: 4 } box)
                        {
                            double B(int i) => PdfValues.Number(get(box[i]));
                            var before2 = now;
                            if (get(about.Get("Matrix")) is PdfArray { Count: 6 } placed)
                                now = now with { Matrix = Multiply([.. placed.Select(value => PdfValues.Number(get(value)))], now.Matrix) };
                            Point(B(0), B(1));
                            Point(B(2), B(3));
                            Point(B(0), B(3));
                            Point(B(2), B(1));
                            now = before2;
                            Drawn();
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
                        Fill = now.FillSpace + now.Fill, Mode = now.Mode, Clip = now.Clip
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
        public RectD? Clip { get; init; }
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
        var (shows, drawings, _) = Read(get, page);
        all = Place(shows);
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
            var raised = Join(rows);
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
            var walls = Walls(drawings, direction.First().Show.Direction);
            foreach (var row in rows)
            {
                for (int first = 0, i = 1; i <= row.Count; i++)
                {
                    if (i < row.Count && row[i].Along - row[i - 1].End < (Begins(row[i].Along) ? 0.7 : 1.2) * Math.Max(row[i].Size, row[i - 1].Size) && !IsWalled(row[i - 1], row[i]))
                        continue;
                    if (Make(row[first..i], i < row.Count ? row[i].Along : double.PositiveInfinity, shape, direction, raised) is { } line)
                        lines.Add(line);
                    first = i;
                }
            }

            // In a narrow table, the next cell is not further away than the next word.
            bool IsWalled(Placed one, Placed next)
            {
                if (walls.Count == 0 || next.Along - one.End < 0.1 * next.Size)
                    return false;
                for (int at = (int)Math.Floor(one.End) - 1; at <= next.Along; at++)
                    if (walls.TryGetValue(at, out var here) && here.Exists(wall => wall.Left > one.End - 0.05 * one.Size && wall.Right < next.Along + 0.05 * next.Size && wall.Low < next.Across + 0.05 * next.Size && wall.High > next.Across + 0.5 * next.Size))
                        return true;
                return false;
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

        if (drawings.Count > 0)
            for (int i = 0; i < lines.Count; i++)
                if ((long)lines.Count * drawings.Count < 40_000_000)
                    lines[i] = WithDrawings(lines[i], drawings, shape);
        foreach (var dot in lines.Where(line => line.Inner.Length <= 4 && TextFlow.StartsItem(line)).ToList())
            for (int i = 0; i < lines.Count; i++)
                if (lines[i] != dot && Math.Abs(lines[i].Baseline - dot.Baseline) < 0.2 * dot.Size && lines[i].Angle == dot.Angle && lines[i].IsMirrored == dot.IsMirrored && lines[i].Start >= dot.End && lines[i].Start - dot.End < 3 * lines[i].UsualSize)
                    lines[i] = lines[i] with { HasDot = true };
        return [.. lines.OrderBy(line => Math.Round(line.Area.Top)).ThenBy(line => line.Area.Left)];
    }

    /// <summary>The upright lines between the cells of tables, by where they are along the text.</summary>
    private static Dictionary<int, List<(double Left, double Right, double Low, double High)>> Walls(List<Drawing> drawings, (double X, double Y) direction)
    {
        var walls = new Dictionary<int, List<(double, double, double, double)>>();
        var (ux, uy) = direction;
        foreach (var drawing in drawings)
        {
            if (drawing.IsClip)
                continue;
            foreach (var edge in Math.Min(drawing.Box.Width, drawing.Box.Height) <= 3 ? [drawing.Box] : drawing.IsLined ? drawing.Edges : [])
                Add(edge);
        }

        return walls;

        void Add(RectD box)
        {
            PointD Turn(double x, double y) => new(x * ux + y * uy, y * ux - x * uy);
            var (one, other) = (Turn(box.Left, box.Top), Turn(box.Right, box.Bottom));
            var (left, right, low, high) = (Math.Min(one.X, other.X), Math.Max(one.X, other.X), Math.Min(one.Y, other.Y), Math.Max(one.Y, other.Y));
            if (right - left > 3 || high - low < 4)
                return;
            int at = (int)Math.Floor(left);
            (walls.TryGetValue(at, out var here) ? here : walls[at] = []).Add((left, right, low, high));
        }
    }

    /// <summary>Puts small letters above or below a line, such as in "2nd", into the row of the word that they belong to.</summary>
    private static HashSet<(Show, int)> Join(List<List<Placed>> rows)
    {
        var joined = new HashSet<(Show, int)>();
        // Short, and with nothing else close to them in their own row. Otherwise they are a text of their own.
        List<(int From, int To)> Runs(List<Placed> row)
        {
            var runs = new List<(int, int)>();
            for (int first = 0, i = 1; i <= row.Count; i++)
            {
                double gap = i < row.Count ? row[i].Along - row[i - 1].End : double.MaxValue;
                if (gap < 0.35 * row[i - 1].Size)
                    continue;
                if (i - first <= 8)
                    runs.Add((first, i));
                first = i;
            }

            return runs;
        }

        foreach (var row in rows)
            row.Sort((a, b) => a.Along.CompareTo(b.Along));
        var all = rows.Select(row => (Row: row, row[0].Across, Size: row.Max(letter => letter.Size))).ToList();
        double most = all.Count == 0 ? 0 : all.Max(row => row.Size);
        for (int small = 0; small < all.Count; small++)
        {
            var (from, across, _) = all[small];
            foreach (var (first, end) in Enumerable.Reverse(Runs(from)))
            {
                var run = from[first..end];
                double size = run.Max(letter => letter.Size);
                (List<Placed> Row, int At, double Away)? best = null;
                foreach (int step in (int[])[-1, 1])
                    for (int i = small + step; i >= 0 && i < all.Count && Math.Abs(all[i].Across - across) < 0.65 * most; i += step)
                    {
                        if (all[i].Size <= size / 0.86 || Math.Abs(all[i].Across - across) >= 0.65 * all[i].Size)
                            continue;
                        var row = all[i].Row;
                        int at = row.FindLastIndex(letter => letter.End <= run[0].Along + 0.15 * letter.Size);
                        if (at < 0 || row[at] is var host && (run[0].Along - host.End > 0.3 * host.Size || size < 0.4 * host.Size || !run.TrueForAll(letter => IsRider(letter, host.Across, host.Size)) || joined.Contains((host.Show, host.Index)))
                            || at + 1 < row.Count && row[at + 1].Along < run[^1].End - 0.15 * row[at + 1].Size)
                            continue;
                        if (best is null || Math.Abs(all[i].Across - across) < best.Value.Away)
                            best = (row, at, Math.Abs(all[i].Across - across));
                    }

                if (best is not { } found || run.Exists(letter => letter.Show.Glyphs[letter.Index].Text is not { } text || Raised.Mark(text, 0.5, true) is null) || run.Exists(letter => !ReferenceEquals(letter.Show.Part, found.Row[found.At].Show.Part) || letter.Show.IsHidden != found.Row[found.At].Show.IsHidden || letter.Show.IsSpecial))
                    continue;
                foreach (var letter in run)
                    joined.Add((letter.Show, letter.Index));
                found.Row.InsertRange(found.At + 1, run);
                from.RemoveRange(first, end - first);
            }
        }

        rows.RemoveAll(row => row.Count == 0);
        return joined;
    }

    /// <summary>Where something drawn is, as seen from a line: along it, and above the place that its letters stand on.</summary>
    private static RectD Seen(TextLine line, RectD box)
    {
        var (ux, uy) = line.Cells.First(cell => cell.Show is not null).Show!.Direction;
        double up = line.IsMirrored ? -1 : 1;
        PointD Turn(double x, double y) => new(x * ux + y * uy, ((y * ux - x * uy) - line.Baseline) * up);
        PointD[] corners = [Turn(box.Left, box.Top), Turn(box.Right, box.Bottom), Turn(box.Left, box.Bottom), Turn(box.Right, box.Top)];
        return new RectD(corners.Min(p => p.X), corners.Min(p => p.Y), corners.Max(p => p.X), corners.Max(p => p.Y));
    }

    /// <summary>A line of a table ends the room of a text, and one under a word belongs to it.</summary>
    private static TextLine WithDrawings(TextLine line, List<Drawing> drawings, PageShape shape)
    {
        var row = line.Area.Grow(line.Size);
        row = Math.Abs(line.Angle % 180) < 1 ? row with { Left = 0, Right = shape.Width } : Math.Abs(Math.Abs(line.Angle) - 90) < 1 ? row with { Top = 0, Bottom = shape.Height } : new RectD(0, 0, shape.Width, shape.Height);
        row = shape.ToFile(row);
        var rules = new List<Drawing>();
        var beside = new List<RectD>();
        double next = line.End + line.Room, last = line.Start - line.Before, size = line.Size;
        bool hasFloor = false, hasDot = false;
        foreach (var drawing in drawings)
        {
            if (drawing.IsClip || drawing.Box.Left > row.Right || drawing.Box.Right < row.Left || drawing.Box.Top > row.Bottom || drawing.Box.Bottom < row.Top)
                continue;
            foreach (var edge in drawing.Edges)
            {
                var one = Seen(line, edge);
                if (one.Width > one.Height)
                    hasFloor |= one.Top < -0.15 * size && one.Top > -1.5 * size && one.Left < line.Start + 0.1 * size && one.Right > line.End - 0.1 * size && one.Width > Math.Max(2 * size, line.End - line.Start + 0.6 * size);
                else if (drawing.IsLined && one.Left > line.End - 0.1 * size && one.Top < 0.1 * size && one.Bottom > 0.5 * size)
                    next = Math.Min(next, one.Left);
                else if (drawing.IsLined && one.Right < line.Start + 0.1 * size && one.Top < 0.1 * size && one.Bottom > 0.5 * size)
                    last = Math.Max(last, one.Right);
            }

            var at = Seen(line, drawing.Box);
            if (at.Top > size || at.Bottom < -0.4 * size)
                continue;
            hasDot |= at.Width > 0.1 * size && at.Width < 0.95 * size && at.Height > 0.1 * size && at.Height < 0.95 * size && Math.Abs(at.Width - at.Height) < 0.3 * size && at.Right < line.Start && line.Start - at.Right < 3 * size && at.Middle.Y > 0 && at.Middle.Y < 0.8 * size;
            if (at.Height < 0.15 * size && at.Width > 0.3 * size)
            {
                if (at.Top > -0.4 * size && at.Bottom < 0.5 * size && at.Left > line.Start - 0.3 * size && at.Right < line.End + 0.3 * size)
                    rules.Add(drawing);
                else
                    beside.Add(at);
            }
            else if (at.Top < 0.1 * size && at.Bottom > 0.5 * size)
            {
                last = Math.Max(last, at.Right < line.Start + 0.1 * size ? at.Right : at.Left < line.Start + 0.1 * size && at.Right > line.End - 0.1 * size ? at.Left : last);
                next = Math.Min(next, at.Left > line.End - 0.1 * size ? at.Left : at.Right > line.End - 0.1 * size && at.Left < line.Start + 0.1 * size ? at.Right : next);
            }

            if (at.Width < 0.15 * size && at.Height > 0.8 * size)
                beside.Add(at);
        }

        // What meets the lines of its neighbors is the edge of a cell, and that stays where it is.
        rules.RemoveAll(rule => Seen(line, rule.Box).Grow(0.05 * size) is var at && beside.Exists(other => other.Left < at.Right && at.Left < other.Right && other.Top < at.Bottom && at.Top < other.Bottom));

        if (hasFloor)
            line = line with { HasFloor = true };
        if (hasDot)
            line = line with { HasDot = true };
        line = line with { Before = Math.Max(0, line.Start - last) };
        // A color behind the whole page ends where the page does.
        return next < line.End + line.Room - 1 ? line with { Rules = rules, Room = Math.Max(0, next - line.End), EndsAtEdge = false } : rules.Count > 0 ? line with { Rules = rules } : line;
    }

    /// <summary>Where a rule under the words goes from and to, once other letters are in the line.</summary>
    /// <param name="change">Where the letters that go away begin and end, how far what comes after them goes, and what comes before them. And whether the new letters belong to the word before.</param>
    private static (double From, double To) Follow(double from, double to, double size, (double Start, double End, double Shift, double Back, bool Joins) change)
    {
        var (start, end, shift, back, joins) = change;
        double near = 0.06 * size + 0.3;
        double left = from < start - near ? from - back : from > end - near || end - start < near ? from + shift - back : start - back;
        double right = to > end + near || joins && to > end - near && from < start - near ? to + shift - back : to > start + near ? end + shift - back : to - back;
        return (left, right);
    }

    private static TextLine? Make(List<Placed> letters, double next, PageShape shape, IEnumerable<Placed> others, HashSet<(Show, int)> raised)
    {
        var cells = new List<Cell>();
        var problem = TextProblem.None;
        int twice = 0;
        double size = letters.Max(letter => letter.Size), across = letters.Find(letter => !raised.Contains((letter.Show, letter.Index))) is { Show: not null } main ? main.Across : letters[0].Across;
        // One large word doesn't make the lines above and below it a part of its own line.
        double usual = letters.GroupBy(letter => Math.Round(letter.Size, 1)).MaxBy(alike => alike.Count())!.First().Size;
        var riders = others.Where(other => IsRider(other, across, usual) && !raised.Contains((other.Show, other.Index))).ToList();
        // In a title with wide letters, the gap between two words is what is wider than the others.
        bool IsLetter(Placed letter) => letter.Show.Glyphs[letter.Index].Text is { Length: > 0 } said && !string.IsNullOrWhiteSpace(said);
        var gaps = letters.Zip(letters.Skip(1)).Where(pair => IsLetter(pair.First) && IsLetter(pair.Second)).Select(pair => pair.Second.Along - pair.First.End).Order().ToList();
        double spread = gaps.Count >= 4 && gaps[gaps.Count / 4] > 0.1 * size && gaps[gaps.Count / 2] < 0.6 * size ? gaps[gaps.Count / 2] : 0;
        if (spread > 0)
            foreach (var letter in letters)
                letter.Show.Spread = spread;
        for (int i = 0; i < letters.Count; i++)
        {
            var letter = letters[i];
            var glyph = letter.Show.Glyphs[letter.Index];
            if (cells.Count > 0)
            {
                double gap = letter.Along - cells[^1].End - riders.Where(rider => rider.Along >= cells[^1].End - size * 0.1 && rider.End <= letter.Along + size * 0.1).Sum(rider => rider.End - rider.Along);
                // Between a large word and a small one, the small one says how wide a space is.
                double near = i > 0 && !raised.Contains((letter.Show, letter.Index)) && !raised.Contains((letters[i - 1].Show, letters[i - 1].Index)) ? Math.Min(letter.Size, letters[i - 1].Size) : size;
                if (gap > 0.18 * near + spread && !string.IsNullOrWhiteSpace(cells[^1].Text) && !string.IsNullOrWhiteSpace(glyph.Text))
                    cells.Add(new Cell(null, 0, " ", cells[^1].End, letter.Along));
                else if (letter.Along < cells[^1].Start + 0.3 * (cells[^1].End - cells[^1].Start) && glyph.Text == cells[^1].Text && !string.IsNullOrWhiteSpace(glyph.Text))
                    twice++;
            }

            string? says = glyph.Text;
            if (says is null || Raised.Has(says))
                (problem, says) = (TextProblem.UnknownLetters, null);
            else if (raised.Contains((letter.Show, letter.Index)))
                // Above on the page is the other way when the letters are mirrored.
                says = Raised.Mark(says, letter.Size / size, letter.Across > across != letter.Show.Place[0] * letter.Show.Place[3] - letter.Show.Place[1] * letter.Show.Place[2] < 0) ?? says;
            cells.Add(new Cell(letter.Show, letter.Index, says ?? "\uFFFD", letter.Along, letter.End));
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
        return new TextLine(Raised.Plain(text), area, size, Math.Atan2(turned.Y - origin.Y, turned.X - origin.X) * 180 / Math.PI, Math.Min(next, edge) - cells[^1].End, problem) { Inner = text, Cells = cells, After = after, Baseline = across, EndsAtEdge = next >= edge, Margin = cells[0].Start - corners.Min(), Before = cells[0].Start - corners.Min() };
    }

    internal static RectD Area(Show show, double from, double to, double across, double size, PageShape shape)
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

    /// <summary>Letters of lines that stand for themselves, so they never go along with the one above or below.</summary>
    private static HashSet<(Show, int)> OnTheirOwn(IEnumerable<TextLine> lines, TextLine line) => [.. lines.Where(other => other.Inner.Length >= 6 || other.Inner.Length >= 3 && other.Start <= line.Start + 0.1 * line.UsualSize)
        .SelectMany(other => other.Cells).Where(cell => cell.Show is not null).Select(cell => (cell.Show!, cell.Index))];

    /// <summary>A small letter above or below the line that goes along with it, such as the number of a footnote.</summary>
    /// <param name="size">The usual one of the line, not that of its largest word.</param>
    private static bool IsRider(Placed letter, double across, double size) =>
        letter.Size < size * 0.86 && Math.Abs(letter.Across - across) is var away && away < size * 0.65 && away >= 0.12 * letter.Size + 0.05;

    private static bool IsJoined(int rune) => rune is >= 0x0590 and < 0x10A0 or >= 0x1780 and < 0x1800 or >= 0xFB1D and < 0xFE00 or >= 0xFE70 and < 0xFEFF;

    // Changing

    /// <summary>Where a line would end with the first letters of another text, along its direction. Null when a letter is in no font.</summary>
    internal static double? EndOf(TextLine line, string text, int length)
    {
        var cells = line.Cells;
        var (first, last, from, to) = ToChange(cells, text);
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

    /// <summary>The same, and the rest of a word too when its new letters are not in its font. A word in two fonts looks broken.</summary>
    private static (int First, int Last, int From, int To) ToChange(IReadOnlyList<Cell> cells, string text)
    {
        var (first, last, from, to) = Different(cells, text);
        string added = text[from..to];
        if (added.Length == 0 || !cells.Any(cell => cell.IsBase))
            return (first, last, from, to);
        var font = HostOf(cells, first, last, added).Show.Font!;
        var words = added.Split(' ');
        bool IsPart(Cell cell) => cell.IsBase && !string.IsNullOrWhiteSpace(cell.Text) && ReferenceEquals(cell.Show?.Font, font);
        var (one, other, begin, end) = (first, last, from, to);
        var twin = font.Twin();
        if (words[0].Length > 0 && !HasAll(font, words[0], twin))
            while (one > 0 && IsPart(cells[one - 1]))
                begin -= cells[--one].Text.Length;
        if (words[^1].Length > 0 && !HasAll(font, words[^1], twin))
            while (other < cells.Count && IsPart(cells[other]))
                end += cells[other++].Text.Length;
        // A word that looks different in the middle stays as it is.
        return one > 0 && !string.IsNullOrWhiteSpace(cells[one - 1].Text) && one < first || other < cells.Count && !string.IsNullOrWhiteSpace(cells[other].Text) && other > last ? (first, last, from, to) : (one, other, begin, end);
    }

    private static bool HasAll(PageFont font, string word, PageFont? twin = null) => word.EnumerateRunes().All(rune => Rune.IsWhiteSpace(rune) || (Raised.Is(rune) ? Raised.Read(rune).Letter : rune.ToString()) is var letter && (OwnCode(font, letter) ?? (twin is null ? null : OwnCode(twin, letter))) is not null);

    /// <summary>The new letters look like those that they replace, or like the ones before them. After the dot of a list they look like what follows.</summary>
    private static (Show Show, double Start, double End) HostOf(IReadOnlyList<Cell> cells, int first, int last, string added)
    {
        List<Cell?> hosts = [cells.Skip(first).Take(last - first).FirstOrDefault(cell => cell.IsBase), cells.Take(first).LastOrDefault(cell => cell.IsBase), cells.Skip(last).FirstOrDefault(cell => cell.IsBase)];
        hosts = [.. cells.Skip(first).Take(last - first).Where(cell => cell.IsBase && cell.Show is { IsMarked: false }).Take(1), hosts[1] is { Show.IsMarked: true } ? cells.Take(first).LastOrDefault(cell => cell.IsBase && cell.Show is { IsMarked: false }) : hosts[1], hosts[2] is { Show.IsMarked: true } ? cells.Skip(last).FirstOrDefault(cell => cell.IsBase && cell.Show is { IsMarked: false }) : hosts[2]];
        if (hosts.TrueForAll(cell => cell is null))
            throw new TextProblemException(TextProblem.Special);
        var host = hosts.Find(cell => cell is not null && HasAll(cell.Show!.Font!, added, cell.Show.Font!.Twin())) ?? hosts.Find(cell => cell is not null);
        double start = first < last ? cells[first].Start : first > 0 ? cells[first - 1].End : cells[0].Start;
        return (host!.Show!, start, last < cells.Count ? first < last ? cells[last].Start : start : cells[last - 1].End);
    }

    /// <summary>
    /// Writes lines of their own right behind a line in the file, so that they are also read, found, and copied after it. The
    /// pen goes there and comes back, and so nothing else on the page changes.
    /// </summary>
    /// <returns>Null when they would be cut there, or stand in something that says other words.</returns>
    internal static List<TextChange>? AddBehind(PdfFile.Edit edit, PdfRef page, PageShape shape, TextLine like, IReadOnlyList<(double Across, string Text, double Start)> lines)
    {
        var look = like.Last;
        if (List(edit, page, shape).FirstOrDefault(other => Math.Abs(other.Baseline - like.Baseline) < 0.01 && Math.Abs(other.Angle - like.Angle) < 0.01 && other.Start <= like.End && other.End >= like.Start) is not { } now)
            return null;
        var behind = now.Cells.Select(cell => cell.Show).OfType<Show>().MaxBy(show => show.End);
        if (behind is null || behind.IsMarked || behind.IsSpecial || behind.Part.Name is not null || Enumerable.Range(0, 4).Any(i => Math.Abs(behind.Place[i] - look.Place[i]) > 1e-6))
            return null;
        static string N(double value) => PdfWriter.Format(value);
        static string Name(Show show) => new PdfNameText(show.FontName).ToString();
        string Set(Show from, Show to) => string.Concat(
            from.FontName != to.FontName || from.Size != to.Size ? $"{Name(to)} {N(to.Size)} Tf " : "", from.Fill != to.Fill ? to.FillAgain + " " : "", from.Letter != to.Letter ? $"{N(to.Letter)} Tc " : "",
            from.Space != to.Space ? $"{N(to.Space)} Tw " : "", from.Stretch != to.Stretch ? $"{N(to.Stretch * 100)} Tz " : "", from.Mode != to.Mode ? $"{to.Mode} Tr " : "");
        string Go(double by) => $"[{N(Math.Round(-by * 1000 / (look.Size * look.Stretch), 3))}] TJ ";
        var (ux, uy) = look.Direction;
        double[] m = look.Place;
        double area = m[0] * m[3] - m[1] * m[2], pen = behind.Length;
        var content = new StringBuilder(" " + Set(behind, look));
        var fonts = new PdfDict();
        var made = new List<TextChange>();
        foreach (var (across, text, start) in lines)
        {
            var pieces = Compose(look, text);
            double wide = pieces.Sum(piece => piece.Width);
            var place = Area(look, start, start + wide * look.Scale, across, like.Size, shape);
            if (behind.Clip is { } clip && shape.ToFile(place) is var there && !(clip.Grow(0.5) is var open && open.Contains(new PointD(there.Left, there.Top)) && open.Contains(new PointD(there.Right, there.Bottom))))
                return null;
            var from = behind.At(0, 0);
            double x = start * ux - across * uy - from.X, y = start * uy + across * ux - from.Y;
            double along = (x * m[3] - y * m[2]) / area, rise = Math.Round((y * m[0] - x * m[1]) / area, 3);
            if (!double.IsFinite(along + rise))
                return null;
            content.Append($"{Go(along - pen)}{N(rise)} Ts ");
            foreach (var piece in pieces)
                content.Append(piece.Codes.Length == 0 ? Go(piece.Width) : piece.IsPlain ? $"<{Convert.ToHexString(piece.Codes)}> Tj " : Special(look, piece, rise, fonts, edit));
            pen = along + wide;
            made.Add(new TextChange(place, pieces.Exists(IsOther), false));
        }

        content.Append($"{Go(behind.Length - pen)}{N(behind.Rise)} Ts {Set(look, behind)}");
        Put(edit, edit.ChangeDict(page), behind.Part, Join(behind.Part.Data, [(behind.End, behind.End, Encoding.Latin1.GetBytes(content.ToString()))]), fonts);
        return made;
    }

    /// <summary>Writes a line of its own below others, in the look of the end of the line that it goes on from.</summary>
    /// <param name="across">How high it stands, as <see cref="TextLine.Baseline"/> counts.</param>
    /// <param name="start">Where it begins, along the line.</param>
    internal static TextChange Add(PdfFile.Edit edit, PdfRef page, PageShape shape, TextLine like, double across, string text, double start)
    {
        var show = like.Last;
        var pieces = Compose(show, text);
        var (ux, uy) = show.Direction;
        static string N(double value) => PdfWriter.Format(value);
        var name = new PdfNameText(show.FontName);
        var content = new StringBuilder($"q BT {show.Fill} {N(show.Letter)} Tc {N(show.Space)} Tw {N(show.Stretch * 100)} Tz {show.Mode} Tr {name} {N(show.Size)} Tf ");
        content.Append($"{N(show.Place[0])} {N(show.Place[1])} {N(show.Place[2])} {N(show.Place[3])} {N(start * ux - across * uy)} {N(start * uy + across * ux)} Tm ");
        var fonts = new PdfDict();
        foreach (var piece in pieces)
            if (piece.Codes.Length == 0)
                content.Append($"[{N(-piece.Width * 1000 / (show.Size * show.Stretch))}] TJ ");
            else
                content.Append(piece.IsPlain ? $"<{Convert.ToHexString(piece.Codes)}> Tj " : Special(show, piece, 0, fonts, edit));

        PageContent.Append(edit, page, content.Append("ET Q").ToString(), "Font", fonts);
        return new TextChange(Area(show, start, start + pieces.Sum(piece => piece.Width) * show.Scale, across, like.Size, shape), pieces.Exists(IsOther), false);
    }

    /// <summary>Whether the last letters of a line all look the same, and also like the beginning of the next one.</summary>
    /// <param name="next">Null when they go to a line of their own.</param>
    internal static bool IsSameLook(TextLine line, int letters, TextLine? next)
    {
        var last = line.Last;
        if (next is null && (last.Part.Name is not null || last.Mode != 0))
            return false;
        static (string, string, double, int) Look(Show show) => (show.FontName, show.Fill, Math.Round(show.Height, 2), show.Mode);
        var want = Look(next is null ? last : next.Cells.First(cell => cell.IsBase).Show!);
        for (int i = line.Cells.Count - 1; i >= 0 && letters > 0; letters -= line.Cells[i--].Text.Length)
            if (line.Cells[i] is { IsBase: true, Show: { } show } && !string.IsNullOrWhiteSpace(line.Cells[i].Text) && Look(show) != want)
                return false;
        return true;
    }

    /// <summary>Where a line of its own would be. See <see cref="Add"/>.</summary>
    internal static RectD AreaBelow(TextLine like, double across, double start, double end, PageShape shape) => Area(like.Last, start, end, across, like.Size, shape);

    /// <summary>How wide this is in the look of a line. Null when a letter is in no font.</summary>
    internal static double? WidthOf(TextLine like, string text)
    {
        try
        {
            var show = like.Last;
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
        int most = ends.Count == 0 ? 0 : ends.Max(one => ends.Count(other => Math.Abs(other.Start - one.Start) < near && other.End - other.Start > 6 * line.Size));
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
        var (first, last, from, to) = ToChange(cells, text);
        if (first == last && from == to)
            return new TextChange(now.Area, false, false);
        string added = text[from..to];

        var (show, start, end) = HostOf(cells, first, last, added);
        bool isBefore = !cells.Take(last).Any(cell => ReferenceEquals(cell.Show, show));
        var made = Compose(show, added);
        double shift = made.Sum(piece => piece.Width) * show.Scale - (end - start);

        double side = SideOf(lines, now), back = shift * side;
        double before = lines.Where(other => other != now && Math.Abs(other.Angle - now.Angle) < 0.6 && Math.Abs(other.Baseline - now.Baseline) < 0.8 * Math.Min(now.Size, other.Size) && other.End <= now.Start + 0.1 * now.Size).Select(other => now.Start - other.End).Append(now.Before).Min();

        var gone = cells.Skip(first).Take(last - first).Where(cell => cell.Show is not null).Select(cell => (cell.Show!, cell.Index)).ToHashSet();
        var moved = cells.Skip(last).Concat(now.After).Where(cell => cell.Show is not null).Select(cell => (cell.Show!, cell.Index)).ToHashSet();
        var led = back == 0 ? [] : cells.Take(first).Where(cell => cell.Show is not null).Select(cell => (cell.Show!, cell.Index)).ToHashSet();
        double tail = cells[^1].End;
        var own = cells.Where(cell => cell.Show is not null).Select(cell => (cell.Show!, cell.Index)).ToHashSet();
        own.UnionWith(OnTheirOwn(lines, now));
        foreach (var other in all)
            if (!own.Contains((other.Show, other.Index)) && other.Angle == all.First(one => ReferenceEquals(one.Show, show)).Angle && IsRider(other, now.Baseline, now.UsualSize) && other.Along >= (back == 0 ? start : cells[0].Start) - now.Size * 0.1 && other.Along <= tail + now.Size)
                (other.Along < start - now.Size * 0.1 ? led : other.Along >= end - now.Size * 0.1 ? moved : gone).Add((other.Show, other.Index));

        var part = show.Part;
        if (all.Exists(letter => (moved.Contains((letter.Show, letter.Index)) || led.Contains((letter.Show, letter.Index))) && !ReferenceEquals(letter.Show.Part, part)))
            throw new TextProblemException(TextProblem.Special);
        var fonts = new PdfDict();
        var pieces = new List<(long Start, long End, byte[] Text)>();
        var (ux, uy) = show.Direction;
        double[] turn = [ux, -uy, uy, ux, 0, 0], unturn = [ux, uy, -uy, ux, 0, 0];
        double[] Stretched((double From, double To) was, (double From, double To) now)
        {
            double by = (now.To - now.From) / Math.Max(1e-6, was.To - was.From);
            return Multiply(Multiply(turn, [by, 0, 0, 1, now.From - was.From * by, 0]), unturn);
        }

        var change = (start, end, shift, back, added.Length > 0 && !char.IsWhiteSpace(added[0]));
        if (part.Name is null)
            foreach (var rule in now.Rules)
            {
                var at2 = Seen(now, rule.Box);
                var to2 = Follow(at2.Left, at2.Right, now.Size, change);
                if (Math.Abs(to2.From - at2.Left) + Math.Abs(to2.To - at2.Right) < 0.01)
                    continue;
                pieces.Add((rule.Start, rule.End, to2.To - to2.From < 0.3 ? " n "u8.ToArray()
                    : [.. Encoding.Latin1.GetBytes("q " + TextRoom.Matrix(rule, Stretched((at2.Left, at2.Right), to2))), .. part.Data.AsSpan((int)rule.Start, (int)(rule.End - rule.Start)), .. " Q "u8]));
            }

        double carry = 0;
        foreach (var one in all.Select(letter => letter.Show).Distinct().Where(one => ReferenceEquals(one.Part, part)).OrderBy(one => one.Start))
        {
            if (!one.Continues)
                carry = 0;
            bool isHost = ReferenceEquals(one, show);
            if (Math.Abs(carry) < 1e-9 && !isHost && !Enumerable.Range(0, one.Glyphs.Count).Any(i => gone.Contains((one, i)) || moved.Contains((one, i)) && Math.Abs(shift - back) > 1e-9 || led.Contains((one, i))))
                continue;
            double insertAt = isHost ? (start - back - Along(one, 0)) / one.Scale : double.NaN;
            pieces.Add((one.Start, one.End, Rewrite(one, gone, moved, (shift - back) / one.Scale, led, -back / one.Scale, isHost ? made : [], insertAt, isBefore, ref carry, fonts, edit)));
        }

        Put(edit, dict, part, Join(part.Data, pieces), fonts);
        MoveNotes(edit, dict, shape, now, change, Stretched);
        double newStart = cells[0].Start - back, newEnd = tail + shift - back;
        return new TextChange(Area(show, newStart, Math.Max(newStart + 0.1, newEnd), now.Baseline, now.Size, shape), made.Exists(IsOther), shift > 0.5 && (shift - back > now.Room || back > before));
    }

    /// <summary>A link stays on its word, and so does what was highlighted.</summary>
    private static void MoveNotes(PdfFile.Edit edit, PdfDict page, PageShape shape, TextLine line, (double Start, double End, double Shift, double Back, bool Joins) change, Func<(double, double), (double, double), double[]> stretched)
    {
        foreach (var (note, box, at) in NotesOn(edit, page, line))
        {
            var to = Follow(at.Left, at.Right, line.Size, change);
            if (to.To - to.From < 0.3 || Math.Abs(to.From - at.Left) + Math.Abs(to.To - at.Right) < 0.01)
                continue;
            double[] m = stretched((at.Left, at.Right), to);
            PointD Moved(double x, double y) => new(x * m[0] + y * m[2] + m[4], x * m[1] + y * m[3] + m[5]);
            Notes.Place(edit, note, shape, shape.ToView(RectD.Around(Moved(box.Left, box.Top), Moved(box.Right, box.Bottom))));
        }
    }

    /// <summary>The content of a page with other bytes in some places.</summary>
    internal static byte[] Join(byte[] data, List<(long Start, long End, byte[] Text)> pieces)
    {
        var content = new MemoryStream();
        long at = 0;
        foreach (var (begin, stop, bytes) in pieces.OrderBy(piece => piece.Start))
        {
            content.Write(data, (int)at, (int)(begin - at));
            // Some files write their commands without a space between them.
            content.WriteByte((byte)' ');
            content.Write(bytes);
            at = stop;
        }

        content.Write(data, (int)at, data.Length - (int)at);
        return content.ToArray();
    }

    private static double Along(Show show, double x)
    {
        var (ux, uy) = show.Direction;
        var at = show.At(x, show.Rise);
        return at.X * ux + at.Y * uy;
    }

    internal static void Put(PdfFile.Edit edit, PdfDict page, Part part, byte[] content, PdfDict fonts)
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
    /// <param name="Ratio">How large they are, next to the letters that stand on the line.</param>
    /// <param name="Rise">How far above the line they are, and less than 0 below it.</param>
    private sealed record Piece(PageFont? Other, byte[] Codes, double Width, double Ratio = 1, double Rise = 0)
    {
        public bool IsPlain => Other is null && Ratio == 1;
    }

    /// <summary>Shows letters in another font, or smaller and higher, and goes back to how it was.</summary>
    private static string Special(Show show, Piece piece, double rise, PdfDict fonts, PdfFile.Edit edit)
    {
        string own = new PdfNameText(show.FontName).ToString(), name = own;
        if (piece.Other is { } other)
        {
            name = other.Key;
            fonts[name] = other.ToDict(edit);
            name = "/" + name;
        }

        string size = PdfWriter.Format(show.Size), codes = Convert.ToHexString(piece.Codes);
        return piece.Ratio == 1 ? $"{name} {size} Tf <{codes}> Tj {own} {size} Tf "
            : $"{name} {PdfWriter.Format(show.Size * piece.Ratio)} Tf {PdfWriter.Format(rise + piece.Rise * show.Size)} Ts <{codes}> Tj {own} {size} Tf {PdfWriter.Format(rise)} Ts ";
    }

    private static bool IsOther(Piece piece) => piece.Other is { IsTwin: false };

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
        PageFont? other = null, twin = font.Twin();
        var drawn = new Dictionary<string, PageFont>(StringComparer.Ordinal);
        var pieces = new List<Piece>();
        // A word is in one font. When its own does not have all the letters, another one has them all.
        bool isElsewhere = false, isStart = true;
        int at = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            bool isSpace = Rune.IsWhiteSpace(rune);
            if (isStart && !isSpace)
            {
                string word = text[at..];
                word = word[..(word.AsSpan().IndexOfAny(' ', '\u00A0', '\t') is >= 0 and var stop ? stop : word.Length)];
                isElsewhere = !HasAll(font, word, twin) && HasAll(other ??= PageFont.Standard(font), word);
            }

            isStart = isSpace;
            at += rune.Utf16SequenceLength;
            var (letter, ratio, rise) = Raised.Is(rune) ? Raised.Read(rune) : (rune.ToString(), 1, 0);
            if ((!isElsewhere || isSpace) && OwnCode(font, letter) is { } own)
            {
                Add(null, font, own, ratio, rise);
                continue;
            }

            if (!isElsewhere && !isSpace && twin is not null && OwnCode(twin, letter) is { } same)
            {
                Add(twin, twin, same, ratio, rise);
                continue;
            }

            if (Rune.IsWhiteSpace(rune))
            {
                pieces.Add(new Piece(null, [], (0.26 * show.Size + show.Letter) * show.Stretch));
                continue;
            }

            other ??= PageFont.Standard(font);
            var from = OwnCode(other, letter) is null ? drawn.GetValueOrDefault(letter) ?? (drawn[letter] = PageFont.Drawn(letter) ?? throw new TextProblemException(TextProblem.MissingLetter, letter)) : other;
            Add(from, from, OwnCode(from, letter)!.Value, ratio, rise);
        }

        return pieces;

        void Add(PageFont? special, PageFont from, int code, double ratio, double rise)
        {
            double width = Advance(from, code, show.Size * ratio, show.Letter, show.Space, show.Stretch);
            if (show.Spread > 0 && pieces.Count > 0)
                pieces.Add(new Piece(null, [], show.Spread / show.Scale));
            if (pieces.Count > 0 && pieces[^1].Codes.Length > 0 && ReferenceEquals(pieces[^1].Other, special) && pieces[^1].Ratio == ratio && pieces[^1].Rise == rise)
                pieces[^1] = pieces[^1] with { Codes = [.. pieces[^1].Codes, .. from.BytesOf(code)], Width = pieces[^1].Width + width };
            else
                pieces.Add(new Piece(special, from.BytesOf(code), width, ratio, rise));
        }
    }

    /// <summary>The same command with other letters, or with letters in other places.</summary>
    /// <param name="carry">How far the pen is from where it was before, after the command that came before and after this one.</param>
    private static byte[] Rewrite(Show show, HashSet<(Show, int)> gone, HashSet<(Show, int)> moved, double shift, HashSet<(Show, int)> led, double leads, List<Piece> added, double insertAt, bool isBefore, ref double carry, PdfDict fonts, PdfFile.Edit edit)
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
                else if (piece.IsPlain)
                    Letter(piece.Codes, piece.Width);
                else
                {
                    Close();
                    Say(Special(show, piece, show.Rise, fonts, edit));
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
