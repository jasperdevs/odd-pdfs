using System.Text;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>How text of a page should look, and how far it goes. What is null stays as it is.</summary>
public sealed record TextStyle
{
    public Ink? Color { get; init; }
    public double? Size { get; init; }
    public bool? IsBold { get; init; }
    public bool? IsItalic { get; init; }
    public LetterKind? Kind { get; init; }
    /// <summary>How far it moves on the page as it is shown.</summary>
    public double Right { get; init; }
    public double Down { get; init; }

    internal bool HasFont => IsBold is not null || IsItalic is not null || Kind is not null;
}

public static partial class TextLines
{
    /// <summary>A letter that gets another place or another look.</summary>
    /// <param name="Along">Where it begins, and <paramref name="Across"/> how high it stands, as in <see cref="TextLine"/>.</param>
    private sealed record Placing(Show Show, int Index, double Along, double Across, double Factor, StyleFont? Font, IReadOnlyList<(PageFont From, string Name, int Code)>? Letters, bool IsChanged);

    /// <summary>A line as it will be.</summary>
    private sealed record Laid(List<Placing> Letters, List<(Cell Cell, double Start, double End)> Cells, double Baseline, double Size, string Text)
    {
        public double Start => Cells[0].Start;
        public double End => Cells[^1].End;
    }

    /// <summary>The paragraph of a single line, which goes on in it when the line gets too wide.</summary>
    /// <param name="Lines">That line and the ones after it.</param>
    /// <param name="Edge">Where lines end, <paramref name="Second"/> where they begin, and <paramref name="Leading"/> how far each is from the one before.</param>
    internal sealed record Flow(IReadOnlyList<TextLine> Lines, double Edge, double Second, double Leading);

    /// <summary>A font for letters that had another one: of the same file, or one that every reader has.</summary>
    /// <param name="Name">Its name in the file, or null for one that is new there.</param>
    private sealed record StyleFont(PageFont Font, string? Name);

    /// <summary>Gives lines of a page another look or another place. The letters stay what they are, and where they are in the file.</summary>
    /// <param name="chosen">One line, or the lines of a paragraph. Those are wrapped again when they get wider.</param>
    /// <param name="range">Which letters of a single line, and otherwise all of them.</param>
    /// <param name="isEmpty">Whether nothing is drawn in a place of the page. Null when what is below has to stay.</param>
    /// <exception cref="TextProblemException" />
    internal static TextChange Restyle(PdfFile.Edit edit, PdfRef page, PageShape shape, IReadOnlyList<TextLine> chosen, TextStyle style, (int Start, int Length)? range, Func<RectD, bool>? isEmpty, List<TextFlow.Changed> changed, Flow? flow = null)
    {
        if (chosen.FirstOrDefault(line => line.Problem != TextProblem.None) is { } bad)
            throw new TextProblemException(bad.Problem);
        var fonts = new Dictionary<PageFont, StyleFont?>(ReferenceEqualityComparer.Instance);
        var before = List(edit.Get, edit.ChangeDict(page), shape, out _);
        Flow? wrap = null;
        double sunk = 0;
        TextRoom.Move? pushed = null;
        var (alone, some) = (chosen, range);
        var (now, laid) = Lay(before);
        if (flow is not null && now is [var only] && laid[0].End > Math.Max(only.End, flow.Edge) + 0.02 * only.Size && SideOf(before, only) == 0)
        {
            (chosen, wrap) = (flow.Lines, flow);
            range ??= (0, only.Cells.Sum(cell => Raised.Plain(cell.Text).Length));
            (now, laid) = Lay(before);
        }

        // A word that is much larger now would run into the line above, so its own line goes down, with all that is below. In a row with other cells it can't.
        if (isEmpty is not null && range is not null && laid[0].Size > 1.15 * now[0].Size && Math.Abs(now[0].Angle) < 0.1 && style is { Right: 0, Down: 0 })
        {
            double way = now[0].IsMirrored ? 1 : -1;
            var beside = before.Where(line => !now.Contains(line) && line.IsMirrored == now[0].IsMirrored && Math.Abs(line.Angle - now[0].Angle) < 0.6).ToList();
            var row = beside.Where(line => Math.Abs(line.Baseline - now[0].Baseline) < 0.5 * Math.Max(line.UsualSize, now[0].UsualSize)).ToList();
            double Needed(TextLine line) => 0.95 * laid[0].Size + 0.2 * line.Size - (now[0].Baseline - line.Baseline) * way;
            // The dot or the number of a list goes along.
            if (row.TrueForAll(line => line.Inner.Length <= 4 && line.End <= now[0].Start && now[0].Start - line.End < 3 * now[0].UsualSize)
                && beside.Except(row).Where(line => line.Start < laid[0].End && line.End > laid[0].Start && (now[0].Baseline - line.Baseline) * way > 0).MaxBy(Needed) is { } over && Needed(over) > 0.5)
            {
                var (_, drawings, _) = Read(edit.Get, edit.ChangeDict(page));
                var column = (now.Concat(row).Append(over).Min(line => line.Start), Math.Max(now.Append(over).Max(line => line.End), laid.Max(line => line.End)));
                if (TextRoom.Find(before, drawings, shape, over, column, Needed(over)) is { } move && now.TrueForAll(line => move.Band.Contains(line.Area.Middle)) && now[^1].Area.Bottom < move.Band.Bottom)
                {
                    TextRoom.Do(edit, page, shape, move);
                    (pushed, sunk) = (move, move.By * way);
                    (now, laid) = Lay(before = List(edit.Get, edit.ChangeDict(page), shape, out _));
                }
            }
        }

        if (now[0].Cells.Concat(now.SelectMany(line => line.Cells)).Any(cell => cell.Show is { Mode: not 0 }) && (style.Color is not null || style.HasFont))
            throw new TextProblemException(TextProblem.Special);

        // What is below makes room when a paragraph gets higher.
        double down = now[0].IsMirrored ? 1 : -1, lower = 0;
        if (now.Count > 1 || laid.Count > 1 || pushed is not null)
            lower = (laid[^1].Baseline - now[^1].Baseline) * down + 0.2 * (laid[^1].Size - now[^1].Size);
        bool isFull = isEmpty is null && lower > 0.5;
        var under = now.Select(line => line.Area).Aggregate((a, b) => a.Union(b));
        under = under with { Top = now[^1].Area.Bottom + 0.12 * now[0].Size, Bottom = Math.Min(shape.Height, now[^1].Area.Bottom + lower + 0.5 * now[0].Size) };
        if (isEmpty is not null && lower > 0.5 && Math.Abs(now[0].Angle) < 0.1 && style is { Right: 0, Down: 0 } && !isEmpty(under))
        {
            var (_, drawings, _) = Read(edit.Get, edit.ChangeDict(page));
            if (TextRoom.Find([.. before.Where(line => !now.Contains(line) || line == now[^1])], drawings, shape, now[^1], (now.Min(line => line.Start), Math.Max(now.Max(line => line.End), laid.Max(line => line.End))), lower) is { } move)
            {
                Tell(move);
                TextRoom.Do(edit, page, shape, move);
                pushed = null;
                (now, laid) = Lay(before = List(edit.Get, edit.ChangeDict(page), shape, out _));
            }
            else
                isFull = true;
        }

        if (pushed is not null)
            Tell(null);
        // Without room below, everything else stays as it is. The line gets too long, and somebody is told.
        if (isFull && wrap is not null)
        {
            (wrap, chosen, range) = (null, alone, some);
            (now, laid) = Lay(before);
        }

        var dict = edit.ChangeDict(page);
        (now, laid) = Lay(before = List(edit.Get, dict, shape, out var all));
        var part = now[0].Cells.First(cell => cell.Show is not null).Show!.Part;
        if (now.SelectMany(line => line.Cells).Any(cell => cell.Show is { } show && !ReferenceEquals(show.Part, part)))
            throw new TextProblemException(TextProblem.Special);
        var first = now[0].Last;
        var (ux, uy) = first.Direction;
        var (zero, to) = (shape.ToFile(new PointD(0, 0)), shape.ToFile(new PointD(style.Right, style.Down)));
        double alongBy = (to.X - zero.X) * ux + (to.Y - zero.Y) * uy, acrossBy = (to.Y - zero.Y) * ux - (to.X - zero.X) * uy;

        var puts = new Dictionary<(Show, int), Placing>();
        foreach (var put in laid.SelectMany(line => line.Letters))
            puts[(put.Show, put.Index)] = put with { Along = put.Along + alongBy, Across = put.Across + acrossBy };
        bool isSameLines = laid.Count == now.Count;
        var marks = new PdfDict();
        var pieces = new List<(long Start, long End, byte[] Text)>();
        if (isSameLines)
            foreach (var (line, made) in now.Zip(laid))
            {
                double factor = range is null ? made.Size / line.Size : 1;
                double Along(double at) => At(made, at) + alongBy;
                // Small letters above the line that are not a part of the words, such as the dots of some accents.
                var own = OnTheirOwn(before.Where(one => !now.Contains(one)), line);
                foreach (var other in all.Where(other => !puts.ContainsKey((other.Show, other.Index)) && !own.Contains((other.Show, other.Index)) && ReferenceEquals(other.Show.Part, part) && IsRider(other, line.Baseline, line.UsualSize) && other.Along >= line.Start - 0.1 * line.Size && other.End <= line.End + line.Size && other.Angle == all.First(one => ReferenceEquals(one.Show, line.Last)).Angle).ToList())
                    puts[(other.Show, other.Index)] = new Placing(other.Show, other.Index, Along(other.Along), made.Baseline + (other.Across - line.Baseline) * factor + acrossBy, factor, null, null, range is null);
                double[] turn = [ux, -uy, uy, ux, 0, 0], unturn = [ux, uy, -uy, ux, 0, 0];
                double[] Moved(double from, double until)
                {
                    double by = (Along(until) - Along(from)) / Math.Max(1e-6, until - from);
                    return Multiply(Multiply(turn, [by, 0, 0, factor, Along(from) - from * by, made.Baseline + acrossBy - line.Baseline * factor]), unturn);
                }

                if (part.Name is null)
                    foreach (var rule in line.Rules)
                    {
                        var at = Seen(line, rule.Box);
                        string color = style.Color is { } ink && range is null ? $"{ink.Fill} {ink.Stroke} " : "";
                        pieces.Add((rule.Start, rule.End, [.. Encoding.Latin1.GetBytes("q " + color + TextRoom.Matrix(rule, Moved(at.Left, at.Right))), .. part.Data.AsSpan((int)rule.Start, (int)(rule.End - rule.Start)), .. " Q "u8]));
                    }

                foreach (var (note, box, at) in NotesOn(edit, dict, line))
                {
                    double[] m = Moved(at.Left, at.Right);
                    PointD Go(double x, double y) => new(x * m[0] + y * m[2] + m[4], x * m[1] + y * m[3] + m[5]);
                    Notes.Place(edit, note, shape, shape.ToView(RectD.Around(Go(box.Left, box.Top), Go(box.Right, box.Bottom))));
                }
            }

        foreach (var show in all.Select(letter => letter.Show).Distinct().Where(show => ReferenceEquals(show.Part, part)))
            if (Enumerable.Range(0, show.Glyphs.Count).Any(i => puts.ContainsKey((show, i))))
                pieces.Add((show.Start, show.End, Rewrite(show, i => puts.GetValueOrDefault((show, i)), style.Color, marks, edit)));
        TextLines.Put(edit, dict, part, Join(part.Data, pieces), marks);

        var areas = laid.Select(line => Area(first, line.Start + alongBy, line.End + alongBy, line.Baseline + acrossBy, line.Size, shape)).ToList();
        var around = now.Select(line => line.Area).Concat(areas).Aggregate((a, b) => a.Union(b)).Grow(Math.Max(now[0].Size, laid[0].Size) * 0.4 + 1);
        foreach (var (line, area) in laid.Zip(areas))
            changed.Add(new TextFlow.Changed(line.Baseline, line.Start, around, area, Raised.Plain(line.Text)));
        // Whether it runs into something, or over the edge of the page.
        var others = before.Where(line => !now.Contains(line)).Select(line => line.Area.Grow(-0.12 * line.Size)).ToList();
        bool isTooLong = areas.Exists(area => others.Exists(other => other.Touches(area.Grow(-0.12 * laid[0].Size)) && !now.Any(line => line.Area.Touches(other))));
        return new TextChange(areas[0], fonts.Values.Any(font => font is { Name: null }), isTooLong)
        {
            IsCut = areas.Exists(area => area.Left < -1 || area.Top < -1 || area.Right > shape.Width + 1 || area.Bottom > shape.Height + 1)
        };

        (List<TextLine> Now, List<Laid> Laid) Lay(List<TextLine> lines)
        {
            var found = chosen.Select(line => lines.Find(other => other.Inner == line.Inner && Math.Abs(other.Baseline - line.Baseline - sunk) < 0.02 && Math.Abs(other.Start - line.Start) < 0.02) ?? throw new TextProblemException(TextProblem.Unsafe)).ToList();
            return (found, LayOut(edit, edit.ChangeDict(page), lines, found, style, range, fonts, wrap));
        }

        // What moved, seen from the page as it was: all that is below the lines that change.
        void Tell(TextRoom.Move? next)
        {
            var (moves, by) = (new List<TextRoom.Move>(), pushed?.By ?? 0);
            if (next is not null)
                moves.Add(new TextRoom.Move(next.Band with { Top = next.Band.Top - by, Bottom = next.Band.Bottom - by }, by + next.By));
            if (pushed is not null)
            {
                // Where the lines go further down into what was free, there is nothing of what moved.
                double from = next is not null ? next.Band.Bottom - by + 0.5 : now[^1].Area.Bottom + Math.Max(0, lower) - by + 1;
                // The rest of the row, such as its dot, went along too.
                changed.Add(new TextFlow.Changed(double.NaN, double.NaN, pushed.Band.Union(pushed.After).Grow(1), pushed.After, ""));
                if (pushed.Band.Bottom > from + 1)
                    moves.Add(pushed with { Band = pushed.Band with { Top = from } });
            }

            changed.AddRange(moves.Select(move => new TextFlow.Changed(double.NaN, double.NaN, move.Band.Union(move.After).Grow(1), move.After, "", move)));
        }
    }

    /// <summary>Where a place along a line is, once its letters are somewhere else.</summary>
    private static double At(Laid line, double along)
    {
        var (cell, start, end) = line.Cells.Find(one => along <= one.Cell.End) is { Cell: not null } found ? found : line.Cells[^1];
        double width = cell.End - cell.Start, by = width > 1e-6 && along >= cell.Start && along <= cell.End ? (end - start) / width : 1;
        return along < cell.Start ? start - (cell.Start - along) : along > cell.End ? end + along - cell.End : start + (along - cell.Start) * by;
    }

    private static List<Laid> LayOut(PdfFile.Edit edit, PdfDict dict, List<TextLine> lines, List<TextLine> now, TextStyle style, (int Start, int Length)? range, Dictionary<PageFont, StyleFont?> fonts, Flow? wrap)
    {
        bool IsIn(int letter) => range is not { } only || letter >= only.Start && letter < only.Start + only.Length;
        // How big the letters are now that get another size. The largest ones of those that are chosen, or what most of the line has.
        double was2 = now[0].UsualSize;
        if (range is not null)
        {
            var (sizes, at) = (new List<double>(), 0);
            foreach (var cell in now.SelectMany(line => line.Cells))
            {
                if (IsIn(at) && cell.IsBase && !string.IsNullOrWhiteSpace(cell.Text))
                    sizes.Add(cell.Show!.Height);
                at += Raised.Plain(cell.Text).Length;
            }

            was2 = sizes.Count > 0 ? sizes.Max() : was2;
        }

        // The whole of the lines changes its size together, and with only some letters the rest stays.
        double factor = style.Size is { } size ? size / was2 : 1, step = range is null ? factor : 1;
        string all = string.Concat(now.SelectMany(line => line.Cells).Where(cell => cell.Show is not null).Select(cell => Raised.Plain(cell.Text)));
        StyleFont? FontOf(Show show)
        {
            if (!style.HasFont || show.Font is not { } own)
                return null;
            if (!fonts.TryGetValue(own, out var known))
                fonts[own] = known = Styled(edit, show, own, style, all);
            return known;
        }

        // Each letter with the room that it takes.
        var drawn = new Dictionary<string, PageFont>(StringComparer.Ordinal);
        (double Width, Func<double, double, Placing?> Make) Letter(Cell cell, TextLine line, bool isIn)
        {
            double by = isIn ? factor : 1, width = cell.End - cell.Start;
            if (cell.Show is not { } show)
                return (width * by, (_, _) => null);
            var glyph = show.Glyphs[cell.Index];
            var at = show.At(glyph.X, show.Rise);
            var (ux, uy) = show.Direction;
            double above = at.Y * ux - at.X * uy - line.Baseline;
            var font = isIn ? FontOf(show) : null;
            if (font is not null && string.IsNullOrWhiteSpace(cell.Text) && font.Font.CodeOf(" ") is { } empty)
                // As wide as before, but in the new font too, because letters that are typed here later look like it.
                return (width * by, (along, across) => new Placing(show, cell.Index, along, across + above * by, by, font, [(font.Font, font.Name ?? "", empty)], true));
            if (font is null || string.IsNullOrWhiteSpace(cell.Text))
                return (width * by, (along, across) => new Placing(show, cell.Index, along, across + above * by, by, null, null, isIn));
            var letters = new List<(PageFont, string, int)>();
            double wide = 0;
            string text = Raised.Plain(cell.Text);
            foreach (string letter in OwnCode(font.Font, text) is not null ? [text] : text.Normalize(NormalizationForm.FormKC).EnumerateRunes().Select(rune => rune.ToString()))
            {
                var from = font.Font;
                if (OwnCode(from, letter) is not { } code)
                {
                    from = drawn.GetValueOrDefault(letter) ?? (drawn[letter] = PageFont.Drawn(letter) ?? throw new TextProblemException(TextProblem.MissingLetter, letter));
                    code = from.CodeOf(letter)!.Value;
                }

                letters.Add((from, ReferenceEquals(from, font.Font) && font.Name is { } name ? name : "", code));
                wide += (from.Width(code) * show.Size + show.Letter) * show.Stretch * show.Scale * by;
            }

            return (wide, (along, across) => new Placing(show, cell.Index, along, across + above * by, by, font, letters, true));
        }

        Laid Set(TextLine line, double start, double baseline, double side, int letter = 0)
        {
            var cells = new List<(Cell, double, double)>();
            var makes = new List<Func<double, double, Placing?>>();
            double at = 0, tall = 0;
            foreach (var (i, cell) in line.Cells.Index())
            {
                int length = Raised.Plain(cell.Text).Length;
                bool isIn = IsIn(letter);
                if (cell.IsBase)
                    tall = Math.Max(tall, cell.Show!.Height * (isIn ? factor : 1));
                letter += length;
                var (width, make) = Letter(cell, line, isIn);
                // Pairs of letters that stand closer together.
                double gap = i > 0 ? cell.Start - line.Cells[i - 1].End : 0;
                at += gap * (isIn ? factor : 1);
                cells.Add((cell, at, at + width));
                makes.Add(make);
                at += width;
            }

            double from = start - side * (at - (line.End - line.Start));
            return new Laid([.. makes.Zip(cells).Select(one => one.First(one.Second.Item2 + from, baseline)).OfType<Placing>()], [.. cells.Select(one => (one.Item1, one.Item2 + from, one.Item3 + from))], baseline, range is null ? line.Size * factor : tall > 0 ? tall : line.Size, line.Inner);
        }

        double down = now[0].IsMirrored ? 1 : -1;
        if (now.Count == 1 && wrap is null)
            return [Set(now[0], now[0].Start, now[0].Baseline, SideOf(lines, now[0]))];
        double side = now.Count == 1 ? 0 : SideOf(lines, now[1]) == SideOf(lines, now[0]) ? SideOf(lines, now[0]) : 0;
        double Lower(int i) => now[0].Baseline + (now[i].Baseline - now[0].Baseline) * step;
        int before = 0;
        var plain = now.Select((line, i) =>
        {
            var set = Set(line, side == 0 ? now[0].Start + (line.Start - now[0].Start) * step : line.Start, Lower(i), side, before);
            before += line.Cells.Sum(cell => Raised.Plain(cell.Text).Length);
            return set;
        }).ToList();
        double limit = (wrap?.Edge ?? now.Max(line => line.End)) + 0.02 * now[0].Size;
        bool isCut = now.SkipLast(1).Any(line => line.Text[^1] is '-' or '\u2010' or '\u00AD');
        // What stands on the words belongs to them, and can't be cut in two.
        if (side != 0 || isCut || step == 1 && plain.TrueForAll(line => line.End <= limit) || now.Any(line => line.Rules.Count > 0 || NotesOn(edit, dict, line).Any()))
            return plain;

        var made = new List<Laid>();
        double leading = wrap is null ? (now[^1].Baseline - now[0].Baseline) / (now.Count - 1) * step : wrap.Leading, second = wrap?.Second ?? now[1].Start, x = now[0].Start, space = 0;
        var (puts, places, words) = (new List<Placing>(), new List<(Cell, double, double)>(), new StringBuilder());
        void Finish()
        {
            double high = range is null ? now[0].Size * factor : puts.Select(put => put.Show.Height * put.Factor).DefaultIfEmpty(now[0].Size).Max();
            // Only a line with much larger letters goes further down, so that they don't run into the line above them.
            double baseline = made.Count == 0 ? now[0].Baseline
                : made[^1].Baseline + (range is null ? leading : Math.Sign(leading) * Math.Max(Math.Abs(leading), 0.95 * high + 0.2 * made[^1].Size));
            made.Add(new Laid([.. puts.Select(put => put with { Across = put.Across + baseline })], [.. places], baseline, high, words.ToString()));
            puts.Clear();
            places.Clear();
            words.Clear();
        }

        foreach (var (line, was) in now.Zip(plain))
        {
            double natural = 0.26 * line.UsualSize * step;
            for (int i = 0; i < was.Cells.Count;)
            {
                int end = i;
                while (end < was.Cells.Count && !string.IsNullOrWhiteSpace(was.Cells[end].Cell.Text))
                    end++;
                double width = was.Cells[end - 1].End - was.Cells[i].Start;
                if (places.Count > 0 && x + space + width > limit)
                {
                    Finish();
                    (x, space) = (second, 0);
                }

                double by = x + space - was.Cells[i].Start;
                if (places.Count > 0)
                {
                    words.Append(' ');
                    places.Add((places[^1].Item1 with { Start = 0, End = 0, Text = " " }, x, x + space));
                }

                void Take(int from, int until)
                {
                    foreach (var (cell, start, stop) in was.Cells.Skip(from).Take(until - from))
                        if (cell.Show is { } show && was.Letters.Find(put => ReferenceEquals(put.Show, show) && put.Index == cell.Index) is { } put)
                            puts.Add(put with { Along = put.Along + by, Across = put.Across - was.Baseline });
                }

                Take(i, end);
                foreach (var (cell, start, stop) in was.Cells.Skip(i).Take(end - i))
                {
                    places.Add((cell, start + by, stop + by));
                    words.Append(cell.Text);
                }

                x += space + width;
                i = end;
                while (end < was.Cells.Count && string.IsNullOrWhiteSpace(was.Cells[end].Cell.Text))
                    end++;
                // The spaces themselves go behind the word, where they are not seen.
                Take(i, end);
                i = end;
                space = natural;
            }
        }

        Finish();
        return made;
    }

    /// <summary>The font of the file that looks as wanted, when it has every letter, and otherwise one that every reader has.</summary>
    private static StyleFont? Styled(PdfFile.Edit edit, Show show, PageFont own, TextStyle style, string letters)
    {
        bool bold = style.IsBold ?? own.IsBold, italic = style.IsItalic ?? own.IsItalic;
        if (style.Kind is { } kind)
            return new StyleFont(PageFont.Standard(kind == LetterKind.Typewriter, kind == LetterKind.Serif, bold, italic), null);
        if (bold == own.IsBold && italic == own.IsItalic)
            return null;
        string family = FontNames.Read(own.Name, 0, 0).Family;
        if (family.Length > 0 && edit.Dict(show.Part.Resources?.Get("Font")) is { } there)
            foreach (var (name, value) in there)
                if (edit.Dict(value) is { } about && PageFont.Read(edit.Get, about) is { IsKnown: true } font && font.IsBold == bold && font.IsItalic == italic && FontNames.Read(font.Name, 0, 0).Family == family
                    && letters.EnumerateRunes().All(rune => Rune.IsWhiteSpace(rune) || OwnCode(font, rune.ToString()) is not null))
                    return new StyleFont(font, name);
        if (own.Twin(bold, italic) is { } twin && HasAll(twin, letters))
            return new StyleFont(twin, null);
        return new StyleFont(PageFont.Standard(own.IsFixed, own.IsSerif, bold, italic), null);
    }

    /// <summary>The same command, with some of its letters in another place or with another look. After it, the pen is where it was.</summary>
    private static byte[] Rewrite(Show show, Func<int, Placing?> put, Ink? color, PdfDict fonts, PdfFile.Edit edit)
    {
        var output = new StringBuilder();
        static string N(double value) => PdfWriter.Format(value);
        if (show.Word == "\"")
            output.Append($"{N(show.Space)} Tw {N(show.Letter)} Tc ");
        if (show.Word is "'" or "\"")
            output.Append("T* ");
        string own = new PdfNameText(show.FontName).ToString(), fill = show.FillAgain, usual = $"{own} {N(show.Size)} Tf {N(show.Rise)} Ts ", state = usual;
        double pen = 0, size = show.Size;
        bool isOpen = false, isColored = false;
        var codes = new List<byte>();
        void Flush()
        {
            if (codes.Count > 0)
                output.Append($"<{Convert.ToHexString([.. codes])}>");
            codes.Clear();
        }

        void Be(string wanted, double large, bool hasColor)
        {
            if (wanted == state && hasColor == isColored)
                return;
            Flush();
            if (isOpen)
                output.Append("] TJ ");
            isOpen = false;
            if (wanted != state)
                output.Append(wanted);
            if (hasColor != isColored)
                output.Append(hasColor ? color!.Value.Fill : fill).Append(' ');
            (state, size, isColored) = (wanted, large, hasColor);
        }

        void Open()
        {
            if (!isOpen)
                output.Append('[');
            isOpen = true;
        }

        void MoveTo(double x)
        {
            if (Math.Abs(x - pen) < 0.0005 * Math.Abs(size * show.Stretch))
                return;
            Flush();
            Open();
            output.Append(N(Math.Round(-(x - pen) * 1000 / (size * show.Stretch), 3))).Append(' ');
            pen = x;
        }

        double[] m = show.Place;
        var (ux, uy) = show.Direction;
        double area = m[0] * m[3] - m[1] * m[2];
        if (Math.Abs(area) < 1e-9)
            throw new TextProblemException(TextProblem.Unsafe);
        for (int i = 0; i < show.Glyphs.Count; i++)
        {
            var glyph = show.Glyphs[i];
            if (put(i) is not { } wanted)
            {
                Be(usual, show.Size, false);
                MoveTo(glyph.X);
                Open();
                codes.AddRange(show.Font!.BytesOf(glyph.Code));
                pen += glyph.Advance;
                continue;
            }

            double x = wanted.Along * ux - wanted.Across * uy - m[4], y = wanted.Along * uy + wanted.Across * ux - m[5];
            double at = (x * m[3] - y * m[2]) / area, rise = Math.Round((y * m[0] - x * m[1]) / area, 3), large = show.Size * wanted.Factor;
            if (!double.IsFinite(at + rise))
                throw new TextProblemException(TextProblem.Unsafe);
            foreach (var (from, name, code) in wanted.Letters ?? [(show.Font!, own, glyph.Code)])
            {
                string called = wanted.Letters is null ? own : name.Length > 0 ? new PdfNameText(name).ToString() : "/" + from.Key;
                if (called != own && name.Length == 0 && !fonts.ContainsKey(called[1..]))
                    fonts[called[1..]] = from.ToDict(edit);
                Be($"{called} {N(large)} Tf {N(rise)} Ts ", large, color is not null && wanted.IsChanged);
                MoveTo(at);
                Open();
                codes.AddRange(from.BytesOf(code));
                pen += Advance(from, code, large, show.Letter, show.Space, show.Stretch);
                at = pen;
            }
        }

        Be(usual, show.Size, false);
        MoveTo(show.Length);
        Flush();
        if (isOpen)
            output.Append("] TJ ");
        return Encoding.Latin1.GetBytes(output.ToString());
    }

    /// <summary>The links and marks that lie on the words of a line.</summary>
    private static IEnumerable<(PdfRef Note, RectD Box, RectD At)> NotesOn(PdfFile.Edit edit, PdfDict page, TextLine line)
    {
        foreach (var item in edit.Array(page.Get("Annots")) ?? [])
        {
            if (item is not PdfRef note || edit.Dict(note) is not { } about || (edit.Get(about.Get("Subtype")) as PdfName)?.Value is not ("Link" or "Highlight" or "Underline" or "StrikeOut" or "Squiggly") || edit.Array(about.Get("Rect")) is not { Count: 4 } place)
                continue;
            var box = Fields.Rect(place);
            var at = Seen(line, box);
            if (at.Height <= 2.2 * line.Size && Math.Abs((at.Top + at.Bottom) / 2 - 0.25 * line.Size) <= 0.5 * line.Size && at.Left >= line.Start - 0.5 * line.Size && at.Right <= line.End + 0.5 * line.Size)
                yield return (note, box, at);
        }
    }
}
