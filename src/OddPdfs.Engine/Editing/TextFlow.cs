using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>
/// Changes a line, and lets the words that have no room in it go on in the next lines of its paragraph. A file does not say
/// what a paragraph is. So a line only counts as going on when its next word had no room, and everything else stays.
/// </summary>
internal static class TextFlow
{
    /// <summary>A line that was changed: where the page may look different, where the text is now, and what it says.</summary>
    /// <param name="Moved">What moved down to make room. Then the text is not looked at one by one.</param>
    internal sealed record Changed(double Across, double Start, RectD Around, RectD Area, string Text, TextRoom.Move? Moved = null);

    /// <param name="isEmpty">Whether nothing is drawn in a place of the page as it is shown.</param>
    /// <param name="canMove">Whether what is below may move down to make room.</param>
    /// <param name="changed">All changes of this page. A line that is changed again is in it once.</param>
    /// <exception cref="TextProblemException" />
    public static TextChange Change(PdfFile.Edit edit, PdfRef page, PageShape shape, TextLine line, string text, Func<RectD, bool> isEmpty, List<Changed> changed, bool canMove = false)
    {
        text = string.Join(' ', text.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Normalize();
        text = Raised.Keep([.. line.Cells.Select(cell => cell.Text)], text);
        var (steps, below, move, isLong) = line.Problem == TextProblem.None
            ? Plan(TextLines.List(edit, page, shape), shape, line, text, isEmpty, canMove ? Room : null)
            : ([(line, text, 0)], [], null, false);
        TextRoom.Move? Room(TextLine above, (double, double) column, double by, bool isRow)
        {
            var (_, drawings, top) = TextLines.Read(edit.Get, edit.ChangeDict(page));
            var lines = TextLines.List(edit, page, shape);
            return isRow ? TextRoom.FindRow(lines, drawings, top.Data, shape, above, by) : TextRoom.Find(lines, drawings, shape, above, column, by);
        }

        if (move is not null)
        {
            changed.Add(new Changed(double.NaN, double.NaN, move.Band.Union(move.After).Grow(1), move.After, "", move));
            TextRoom.Do(edit, page, shape, move);
        }

        var made = new List<Changed>();
        var done = new List<TextChange>();
        foreach (var (at, wanted, cut) in steps)
        {
            // Words that go to the next line go first. So what is left keeps its look and its spaces.
            var now = at;
            int kept = TextLines.SameAtEnd(at, wanted + at.Inner[^Math.Min(cut, at.Inner.Length)..]) - cut;
            if (cut > 0 && kept > 0 && at.Inner[..^cut].TrimEnd() is { Length: > 0 } rest && rest != wanted)
            {
                TextLines.Change(edit, page, shape, at, rest);
                now = TextLines.List(edit, page, shape).First(other => other.Inner == rest && Math.Abs(other.Baseline - at.Baseline) < 0.01 && Math.Abs(other.Start - at.Start) < 0.01);
            }

            var one = TextLines.Change(edit, page, shape, now, wanted);
            done.Add(one);
            made.Add(new Changed(at.Baseline, at.Start, at.Area.Union(one.Area).Grow(at.Size * 0.4 + 1), one.Area, Raised.Plain(wanted)));
        }

        var behind = below.Count > 0 ? TextLines.AddBehind(edit, page, shape, below[0].Like, [.. below.Select(one => (one.Across, one.Text, one.Start))]) : null;
        foreach (var (i, (like, across, wanted, start)) in below.Index())
        {
            var one = behind?[i] ?? TextLines.Add(edit, page, shape, like, across, wanted, start);
            done.Add(one);
            made.Add(new Changed(across, start, one.Area.Grow(like.Size * 0.4 + 1), one.Area, Raised.Plain(wanted)));
        }

        foreach (var one in made)
        {
            int before = changed.FindIndex(other => Math.Abs(other.Across - one.Across) < 0.01 && Math.Abs(other.Start - one.Start) < 0.01);
            if (before < 0)
                changed.Add(one);
            else
                changed[before] = one with { Around = one.Around.Union(changed[before].Around) };
        }

        // Next to a much larger word, the lines beside it stand at other heights, and nothing says how much room there is.
        if (line.Size > 1.15 * line.UsualSize && !isLong)
        {
            var own = steps.Select(step => step.Line.Baseline).Concat(below.Select(one => one.Across)).ToList();
            var others = TextLines.List(edit, page, shape).Where(other => !own.Exists(at => Math.Abs(at - other.Baseline) < 0.01)).Select(other => other.Area.Grow(-0.12 * other.UsualSize)).ToList();
            isLong = done.Exists(one => others.Exists(other => other.Touches(one.Area.Grow(-0.12 * line.UsualSize)) && !other.Touches(line.Area)));
        }

        return new TextChange(done[0].Area, done.Exists(one => one.UsesOtherFont), isLong || done.Exists(one => one.IsTooLong))
        {
            IsCut = done.Exists(one => one.Area.Left < -1 || one.Area.Top < -1 || one.Area.Right > shape.Width + 1 || one.Area.Bottom > shape.Height + 1)
        };
    }

    /// <summary>Where a line goes on when its look makes it too wide. Null where that can't be said, as in a table.</summary>
    internal static TextLines.Flow? FlowOf(IReadOnlyList<TextLine> lines, TextLine line)
    {
        if (TextLines.SideOf(lines, line) != 0)
            return null;
        var room = new List<(double Start, double Limit, double Leading, bool IsRow)>();
        Plan(lines, null!, line, line.Text, _ => false, null, room);
        if (room is not [var (start, limit, leading, isRow)] || isRow)
            return null;
        var paragraph = ParagraphOf(lines, line);
        int at = paragraph.FindIndex(one => one.Baseline == line.Baseline && one.Start == line.Start);
        double begin = at >= 0 && at + 1 < paragraph.Count ? paragraph[at + 1].Start : BeginOf(line, Math.Min(start, line.Start));
        double step = paragraph.Count > 1 ? Math.Abs(paragraph[^1].Baseline - paragraph[0].Baseline) / (paragraph.Count - 1) : leading;
        return at < 0 ? null : new TextLines.Flow([.. paragraph.Skip(at)], limit, begin, line.IsMirrored ? step : -step);
    }

    /// <summary>In a list, the words stand below the words, and not below the dot.</summary>
    private static double BeginOf(TextLine line, double start) => StartsItem(line.Inner) ? line.Cells.SkipWhile(cell => !string.IsNullOrWhiteSpace(cell.Text)).FirstOrDefault(cell => !string.IsNullOrWhiteSpace(cell.Text))?.Start ?? start : start;

    /// <param name="room">When only the room of the line is asked for: where its paragraph begins and ends, and how far apart the lines are.</param>
    private static (List<(TextLine Line, string Text, int Cut)> Steps, List<(TextLine Like, double Across, string Text, double Start)> Below, TextRoom.Move? Move, bool IsLong) Plan(IReadOnlyList<TextLine> lines, PageShape shape, TextLine line, string text, Func<RectD, bool> isEmpty, Func<TextLine, (double, double), double, bool, TextRoom.Move?>? moves, List<(double Start, double Limit, double Leading, bool IsRow)>? room = null)
    {
        var steps = new List<(TextLine, string, int)>();
        var below = new List<(TextLine, double, string, double)>();
        line = lines.FirstOrDefault(other => other.Inner == line.Inner && Math.Abs(other.Baseline - line.Baseline) < 0.01 && Math.Abs(other.Start - line.Start) < 0.01) ?? line;
        var (now, want) = (line, text);
        TextRoom.Move? move = null;
        // A number of a table, or a title in the middle. Its words don't go on in the next line, but they can get lines of their own.
        if (TextLines.SideOf(lines, line) is not 0 and var side)
            return Held(lines, shape, line, text, side, isEmpty, moves);
        // One large word doesn't make a paragraph of large words.
        double down = line.IsMirrored ? 1 : -1, size = line.UsualSize;
        var alike = lines.Where(other => other.Problem == TextProblem.None && other.IsMirrored == line.IsMirrored && Math.Abs(other.Angle - line.Angle) < 0.6 && Math.Abs(other.UsualSize - line.UsualSize) < 0.06 * line.UsualSize).ToList();
        double Gap(TextLine from, TextLine to) => (to.Baseline - from.Baseline) * down;
        TextLine? Next(TextLine from) => from.HasFloor ? null : alike.Where(other => Gap(from, other) > 0.8 * size && Gap(from, other) < 2.2 * size && other.Start < from.End && other.End > from.Start).MinBy(other => Gap(from, other));

        // The first line of a paragraph often starts further in, and the first line of a list further out.
        var next = Next(line);
        double start = next is not null && Math.Abs(next.Start - line.Start) < 4 * size ? next.Start : line.Start;
        var column = alike.Where(other => Math.Abs(other.Start - start) < 0.3 * size
            // A line above two columns is wider than each of them.
            && (line.EndsAtEdge || other.End < line.End + line.Room)).ToList();
        if (column.Count == 0)
            column.Add(line);
        var gaps = column.Select(other => Next(other) is { } after && column.Contains(after) ? Gap(other, after) : double.NaN).Where(gap => !double.IsNaN(gap)).ToList();
        double leading = gaps.Count > 0 ? gaps.Min() : 1.2 * size;
        double limit = Math.Max(line.End, column.Max(other => other.End));
        // One long line does not make a column, and a table is none.
        var full = column.Append(line).Distinct().Where(other => other.End >= limit - 0.2 * (limit - start)).ToList();
        // Above or below another cell, the words are not a column.
        bool isCell = !line.EndsAtEdge && column.Count(other => other.HasFloor) * 4 >= column.Count;
        bool isColumn = !isCell && (full.Count(other => other.Text.Length >= 25) >= 2 || full.Count(other => other.Text.Length >= 12 && other.Text.Contains(' ', StringComparison.Ordinal)) >= 4 || IsFull(Paragraph(line)));
        // Things of a list that all fit in one line don't say how wide the list may be.
        if (isColumn && StartsItem(line) && column.Count(StartsItem) >= 2 && !column.Exists(other => Next(other) is { } after && column.Contains(after) && StartsItem(other) && !StartsItem(after) && GoesOn(other, after)))
            isColumn = false;
        bool isRow = false;
        if (!isColumn)
        {
            // As much empty paper as on the other side. In a table, the row gets higher.
            limit = Math.Max(line.End, line.End + line.Room - (line.EndsAtEdge ? Math.Clamp(line.Margin, size, 6 * size) : 0.3 * size));
            isRow = !line.EndsAtEdge;
            // And no further than the other lines of the page go.
            if (!isRow && lines.Where(other => other != line && other.EndsAtEdge && other.IsMirrored == line.IsMirrored && Math.Abs(other.Angle - line.Angle) < 0.6 && other.End > start + 0.6 * (limit - start)).Select(other => other.End).DefaultIfEmpty(limit).Max() is var most && most < limit)
                limit = Math.Max(line.End, most);
        }
        else if (Paragraph(line) is var near && near.Count >= 3)
        {
            // Lines that stand together can be narrower than others that begin at the same place.
            double edge = near.Max(other => other.End);
            if (near.Count(other => edge - other.End < 0.05 * size) >= 2 || near.Count >= 5 && edge - start < 0.8 * (limit - start))
                limit = Math.Max(edge, line.End);
        }

        if (room is not null)
        {
            room.Add((start, limit, leading, isRow));
            return ([], [], null, false);
        }

        limit += 0.02 * size;

        // A word at the end of a line is only cut there when the page does so in several places. Otherwise it is one like "well-known".
        bool cutsWords = alike.Count(other => other.Text.Length > 12 && other.Text[^1] is '-' or '\u2010' or '\u00AD' && char.IsLower(other.Text[^2])) >= 3;
        int gone = 0;
        bool isLong = false;
        while (true)
        {
            if (TextLines.EndOf(now, want, want.Length) is not { } end || end <= limit || Cut(want, length => TextLines.EndOf(now, want, length) <= limit) is not { } cut)
                break;
            // How many letters of the line as it is now leave it.
            int leaving = Math.Min(want.Length - cut, TextLines.SameAtEnd(now, want));
            next = Next(now);
            if (next is not null && column.Contains(next) && GoesOn(now, next) && !StartsItem(next) && TextLines.WidthOf(now, " " + next.Inner.Split(' ')[0]) is { } word && (now.End + word > limit || now.Inner.Length > 12 && now.Inner[^1] is '-' or '\u2010' or '\u00AD' && char.IsLower(now.Inner[^2]) && char.IsLower(next.Inner[0])) && TextLines.IsSameLook(now, leaving, next))
            {
                steps.Add((now, want[..cut], leaving));
                string rest = want[cut..].TrimStart();
                want = IsCut(rest) || cutsWords && IsCut(rest.Replace('-', '\u00AD')) && char.IsLower(next.Inner[0]) ? rest[..^1] + next.Inner : rest + (rest.Length > 1 && rest[^1] == '-' && rest[^2] != ' ' ? "" : " ") + next.Inner;
                now = next;
                continue;
            }

            // A line of its own, when the paper below is empty. Otherwise it gets too long, and somebody is told.
            isLong = true;
            if (!TextLines.IsSameLook(now, leaving, null))
                break;
            // As far apart as the lines of the same paragraph.
            var own = Paragraph(now);
            double step = own.Count > 1 ? Enumerable.Range(1, own.Count - 1).Min(i => Gap(own[i - 1], own[i])) : leading;
            // The things of a list are often further apart than the lines of one, which are like those of the other text.
            if (own.Count == 1 && StartsItem(now))
                step = Math.Min(step, alike.Select(other => Next(other) is { } after && !StartsItem(after) && Math.Abs(after.Start - other.Start) < 0.3 * size ? Gap(other, after) : double.NaN).Where(gap => gap > 1.05 * size && gap < 1.7 * size).DefaultIfEmpty(1.35 * size).Min());
            double begin = BeginOf(now, now.Start);
            if (Below(lines, shape, now, want[cut..].TrimStart(), limit - begin, _ => begin, step, (Math.Min(start, line.Start), limit), isRow, isEmpty, moves) is { } made)
            {
                (below, move) = made;
                gone = leaving;
                want = want[..cut];
                isLong = false;
            }

            break;
        }

        steps.Add((now, want, gone));
        return (steps, below, move, isLong);

        // The lines of a paragraph are as far apart as those around them, and often closer than those of another one.
        bool GoesOn(TextLine from, TextLine to)
        {
            double gap = Gap(from, to);
            if (gap < 1.15 * leading)
                return true;
            if (gap > 1.7 * size)
                return false;
            return Next(to) is not { } after || Gap(to, after) > 1.15 * gap || alike.Any(other => other != from && Math.Abs(Gap(other, from) - gap) < 0.03 * size && other.Start < from.End && other.End > from.Start);
        }

        // In a narrow column, most lines end where the first word of the next one had no room. The cells of a table don't.
        bool IsFull(List<TextLine> together)
        {
            int ends = Enumerable.Range(1, together.Count - 1).Count(i => TextLines.WidthOf(together[i - 1], " " + together[i].Text.Split(' ')[0]) is { } word && together[i - 1].End + word > limit && together[i - 1].Text.Contains(' ', StringComparison.Ordinal));
            return ends >= 2 && ends * 10 >= (together.Count - 1) * 6;
        }

        List<TextLine> Paragraph(TextLine from)
        {
            var found = new List<TextLine> { from };
            for (var one = from; Next(one) is { } after && !StartsItem(after) && GoesOn(one, after) && Math.Abs(after.Start - start) < 0.3 * size; one = after)
                found.Add(after);
            for (var one = from; !StartsItem(one) && alike.Where(other => Next(other) == one).MinBy(other => Gap(other, one)) is { } before && GoesOn(before, one) && Math.Abs(before.Start - start) < 4 * size; one = before)
                found.Insert(0, before);
            return found;
        }
    }

    /// <summary>Lines of their own for words that have no room, below a line and above everything else. Null when there is no paper for them.</summary>
    /// <param name="wide">How wide they can be.</param>
    /// <param name="begin">Where one begins that is as wide as this.</param>
    /// <param name="column">From where to where the lines around them go.</param>
    private static (List<(TextLine Like, double Across, string Text, double Start)> Added, TextRoom.Move? Move)? Below(IReadOnlyList<TextLine> lines, PageShape shape, TextLine line, string left, double wide, Func<double, double> begin, double step, (double Left, double Right) column, bool isRow, Func<RectD, bool> isEmpty, Func<TextLine, (double, double), double, bool, TextRoom.Move?>? moves)
    {
        var added = new List<(TextLine, double, string, double)>();
        var paper = new RectD(0, 0, shape.Width, shape.Height);
        double across = line.Baseline, tall = line.Last.Height, first = step;
        if (line.Size > 1.15 * line.UsualSize)
        {
            // The new lines look like the last letters of this one.
            step = Math.Max(step, 1.15 * tall);
            first = Math.Max(step, 0.2 * line.Size + 0.95 * tall);
        }

        int free = -1;
        bool canMove = moves is not null && Math.Abs(line.Angle) < 0.1;
        while (left.Length > 0)
        {
            across += (line.IsMirrored ? 1 : -1) * (added.Count == 0 ? first : step);
            int? stop = TextLines.WidthOf(line, left) <= wide ? left.Length : Cut(left, length => TextLines.WidthOf(line, left[..length]) <= wide);
            if (stop is not { } to || TextLines.WidthOf(line, left[..to]) is not { } width)
                return null;
            var room = TextLines.AreaBelow(line, across, begin(width), begin(width) + width, shape).Grow(0.1 * line.Size);
            if (free < 0 && (room.Left < paper.Left || room.Top < paper.Top || room.Right > paper.Right || room.Bottom > paper.Bottom || lines.Any(other => Overlap(other.Area, room)) || !isEmpty(room)))
            {
                if (!canMove || added.Count >= 40)
                    return null;
                free = added.Count;
            }

            added.Add((line, across, left[..to], begin(width)));
            left = left[to..].TrimStart();
        }

        // Lines that have no empty paper get it when what is there moves down. It also moves when it would stand too close.
        TextRoom.Move? Down(int count) => moves!(line, column, first + (count - 1) * step, isRow);
        if (free >= 0)
            return (Down(added.Count) ?? (free > 0 ? Down(added.Count - free) : null)) is { } move ? (added, move) : null;
        var last = TextLines.AreaBelow(line, across, begin(wide), column.Right, shape);
        return (added, canMove && !isEmpty(last with { Top = last.Bottom, Bottom = Math.Min(shape.Height, last.Bottom + 0.7 * line.Size) }) ? Down(added.Count) : null);
    }

    /// <summary>The same for a line that is held at its end or in its middle. All of its lines stand in the same way.</summary>
    private static (List<(TextLine Line, string Text, int Cut)> Steps, List<(TextLine Like, double Across, string Text, double Start)> Below, TextRoom.Move? Move, bool IsLong) Held(IReadOnlyList<TextLine> lines, PageShape shape, TextLine line, string text, double side, Func<RectD, bool> isEmpty, Func<TextLine, (double, double), double, bool, TextRoom.Move?>? moves)
    {
        double size = line.Size, had = line.End - line.Start;
        var alike = lines.Where(other => other != line && other.IsMirrored == line.IsMirrored && Math.Abs(other.Angle - line.Angle) < 0.6).ToList();
        var beside = alike.Where(other => Math.Abs(other.Baseline - line.Baseline) < 0.8 * size).ToList();
        bool isWalled = line.Before < line.Margin - 1 && !line.EndsAtEdge;
        // Without lines between the cells, nobody knows how high a row may get.
        if (!isWalled && beside.Count > 0)
            return ([(line, text, 0)], [], null, false);
        double before = isWalled ? Math.Min(line.Before, beside.Where(other => other.End < line.Start + 0.1 * size).Select(other => line.Start - other.End).Append(double.MaxValue).Min()) - 0.3 * size : line.Start - alike.Select(other => other.Start).Append(line.Start).Min();
        double after = isWalled ? line.Room - 0.3 * size : alike.Select(other => other.End).Append(line.End).Max() - line.End;
        double wide = had + (side == 1 ? Math.Max(0, before) : 2 * Math.Max(0, Math.Min(before, after))) + 0.02 * size;
        if (TextLines.EndOf(line, text, text.Length) is not { } end || end - line.Start <= wide || Cut(text, length => TextLines.EndOf(line, text, length) - line.Start <= wide) is not { } cut)
            return ([(line, text, 0)], [], null, false);
        int leaving = Math.Min(text.Length - cut, TextLines.SameAtEnd(line, text));
        double from = side == 1 ? line.End - wide : (line.Start + line.End - wide) / 2;
        if (!TextLines.IsSameLook(line, leaving, null) || Below(lines, shape, line, text[cut..].TrimStart(), wide, width => side == 1 ? line.End - width : (line.Start + line.End - width) / 2, 1.2 * size, (from, from + wide), isWalled, isEmpty, moves) is not { } made)
            return ([(line, text, 0)], [], null, true);
        return ([(line, text[..cut], leaving)], made.Added, made.Move, false);
    }

    /// <summary>
    /// The lines that belong together: as large and as far apart as each other, below each other, and each but the last one
    /// so full that the next word had no room.
    /// </summary>
    internal static List<TextLine> ParagraphOf(IReadOnlyList<TextLine> lines, TextLine line)
    {
        line = lines.FirstOrDefault(other => other.Inner == line.Inner && Math.Abs(other.Baseline - line.Baseline) < 0.01 && Math.Abs(other.Start - line.Start) < 0.01) ?? line;
        double down = line.IsMirrored ? 1 : -1, size = line.UsualSize;
        var alike = lines.Where(other => other.Problem == TextProblem.None && other.IsMirrored == line.IsMirrored && Math.Abs(other.Angle - line.Angle) < 0.6 && Math.Abs(other.UsualSize - size) < 0.06 * size).ToList();
        double Gap(TextLine from, TextLine to) => (to.Baseline - from.Baseline) * down;
        TextLine? Next(TextLine from) => from.HasFloor ? null : alike.Where(other => Gap(from, other) > 0.8 * size && Gap(from, other) < 1.9 * size && other.Start < from.End && other.End > from.Start).MinBy(other => Gap(from, other));
        double side = TextLines.SideOf(lines, line);
        // First what stands below each other at the same distance, and then what goes on from line to line.
        var block = Together((from, to, gap) => Math.Abs(Gap(from, to) - gap) <= 0.08 * size && Math.Abs(from.Start - to.Start) <= (side == 0 ? 4 * size : double.MaxValue));
        double edge = block.Max(other => other.End);
        return Together((from, to, _) => block.Contains(from) && block.Contains(to) && (side != 0
            // Lines in the middle, or at the right, are a title or an address. How long they are says nothing.
            ? TextLines.SideOf(lines, to) == side && TextLines.SideOf(lines, from) == side && Gap(from, to) < 1.6 * size
            : !StartsItem(to) && (from.Text[^1] is '-' or '\u2010' or '\u00AD' || TextLines.WidthOf(from, " " + to.Inner.Split(' ')[0]) is { } word && from.End + word > edge - 0.5 * size)));

        List<TextLine> Together(Func<TextLine, TextLine, double, bool> belongs)
        {
            var found = new List<TextLine> { line };
            double gap = double.NaN;
            bool Belongs(TextLine from, TextLine to) => belongs(from, to, double.IsNaN(gap) ? Gap(from, to) : gap);
            while (Next(found[^1]) is { } after && Belongs(found[^1], after))
            {
                gap = double.IsNaN(gap) ? Gap(found[^1], after) : gap;
                found.Add(after);
            }

            while (alike.Where(other => Next(other) == found[0]).MinBy(other => Gap(other, found[0])) is { } before && Belongs(before, found[0]))
            {
                gap = double.IsNaN(gap) ? Gap(before, found[0]) : gap;
                found.Insert(0, before);
            }

            return found;
        }
    }

    private static bool IsCut(string text) => text.Length > 1 && text[^1] == '\u00AD' && char.IsLower(text[^2]);

    private static bool Overlap(RectD a, RectD b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    /// <summary>The end of the last word that has room, or null when not even the first one has.</summary>
    private static int? Cut(string text, Func<int, bool> fits)
    {
        for (int at = text.LastIndexOf(' '); at > 0; at = text.LastIndexOf(' ', at - 1))
            if (text[..at].TrimEnd().Length is > 0 and var length && fits(length))
                return length;
        return null;
    }

    /// <summary>A line of a list belongs to nothing above it.</summary>
    internal static bool StartsItem(TextLine line) => line.HasDot || StartsItem(line.Inner);

    private static bool StartsItem(string text)
    {
        string first = text.Split(' ')[0];
        return first is "-" or "–" or "—" or "*" or "o" || first.Length > 0 && "•◦▪■●○‣·".Contains(first[0], StringComparison.Ordinal) || first.Length is > 1 and < 5 && first[^1] is '.' or ')' && first[..^1].All(char.IsAsciiDigit) || first.Length == 2 && first[1] is ')' && char.IsAsciiLetter(first[0]);
    }
}
