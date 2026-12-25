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
        var (steps, below, move) = line.Problem == TextProblem.None
            ? Plan(TextLines.List(edit, page, shape), shape, line, text, isEmpty, canMove ? Room : null)
            : ([(line, text, 0)], [], null);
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

        foreach (var (like, across, wanted, start) in below)
        {
            var one = TextLines.Add(edit, page, shape, like, across, wanted, start);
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

        return new TextChange(done[0].Area, done.Exists(one => one.UsesOtherFont), done.Exists(one => one.IsTooLong))
        {
            IsCut = done.Exists(one => one.Area.Left < -1 || one.Area.Top < -1 || one.Area.Right > shape.Width + 1 || one.Area.Bottom > shape.Height + 1)
        };
    }

    private static (List<(TextLine Line, string Text, int Cut)> Steps, List<(TextLine Like, double Across, string Text, double Start)> Below, TextRoom.Move? Move) Plan(IReadOnlyList<TextLine> lines, PageShape shape, TextLine line, string text, Func<RectD, bool> isEmpty, Func<TextLine, (double, double), double, bool, TextRoom.Move?>? moves)
    {
        var steps = new List<(TextLine, string, int)>();
        var below = new List<(TextLine, double, string, double)>();
        line = lines.FirstOrDefault(other => other.Inner == line.Inner && Math.Abs(other.Baseline - line.Baseline) < 0.01 && Math.Abs(other.Start - line.Start) < 0.01) ?? line;
        var (now, want) = (line, text);
        TextRoom.Move? move = null;
        // A number of a table, or a title in the middle. There is nothing that its words could go on in.
        if (TextLines.SideOf(lines, line) != 0)
            return ([(line, text, 0)], below, null);
        double down = line.IsMirrored ? 1 : -1;
        var alike = lines.Where(other => other.Problem == TextProblem.None && other.IsMirrored == line.IsMirrored && Math.Abs(other.Angle - line.Angle) < 0.6 && Math.Abs(other.Size - line.Size) < 0.06 * line.Size).ToList();
        double Gap(TextLine from, TextLine to) => (to.Baseline - from.Baseline) * down;
        TextLine? Next(TextLine from) => from.HasFloor ? null : alike.Where(other => Gap(from, other) > 0.8 * line.Size && Gap(from, other) < 2.2 * line.Size && other.Start < from.End && other.End > from.Start).MinBy(other => Gap(from, other));

        // The first line of a paragraph often starts further in, and the first line of a list further out.
        var next = Next(line);
        double start = next is not null && Math.Abs(next.Start - line.Start) < 4 * line.Size ? next.Start : line.Start;
        var column = alike.Where(other => Math.Abs(other.Start - start) < 0.3 * line.Size
            // A line above two columns is wider than each of them.
            && (line.EndsAtEdge || other.End < line.End + line.Room)).ToList();
        if (column.Count == 0)
            column.Add(line);
        var gaps = column.Select(other => Next(other) is { } after && column.Contains(after) ? Gap(other, after) : double.NaN).Where(gap => !double.IsNaN(gap)).ToList();
        double leading = gaps.Count > 0 ? gaps.Min() : 1.2 * line.Size;
        double limit = Math.Max(line.End, column.Max(other => other.End));
        // One long line does not make a column, and a table is none.
        var full = column.Append(line).Distinct().Where(other => other.End >= limit - 0.2 * (limit - start)).ToList();
        // Above or below another cell, the words are not a column.
        bool isCell = !line.EndsAtEdge && column.Count(other => other.HasFloor) * 4 >= column.Count;
        bool isColumn = !isCell && (full.Count(other => other.Text.Length >= 25) >= 2 || full.Count(other => other.Text.Length >= 12 && other.Text.Contains(' ', StringComparison.Ordinal)) >= 4 || IsFull(Paragraph(line)));
        bool isRow = false;
        if (!isColumn)
        {
            // As much empty paper as on the other side. In a table, the row gets higher.
            limit = Math.Max(line.End, line.End + line.Room - (line.EndsAtEdge ? Math.Clamp(line.Margin, line.Size, 6 * line.Size) : 0.3 * line.Size));
            isRow = !line.EndsAtEdge;
            // And no further than the other lines of the page go.
            if (!isRow && lines.Where(other => other != line && other.EndsAtEdge && other.IsMirrored == line.IsMirrored && Math.Abs(other.Angle - line.Angle) < 0.6 && other.End > start + 0.6 * (limit - start)).Select(other => other.End).DefaultIfEmpty(limit).Max() is var most && most < limit)
                limit = Math.Max(line.End, most);
        }
        else if (Paragraph(line) is var near && near.Count >= 3)
        {
            // Lines that stand together can be narrower than others that begin at the same place.
            double edge = near.Max(other => other.End);
            if (near.Count(other => edge - other.End < 0.05 * line.Size) >= 2 || near.Count >= 5 && edge - start < 0.8 * (limit - start))
                limit = Math.Max(edge, line.End);
        }

        limit += 0.02 * line.Size;

        // A word at the end of a line is only cut there when the page does so in several places. Otherwise it is one like "well-known".
        bool cutsWords = alike.Count(other => other.Text.Length > 12 && other.Text[^1] is '-' or '\u2010' or '\u00AD' && char.IsLower(other.Text[^2])) >= 3;
        int gone = 0;
        while (true)
        {
            if (TextLines.EndOf(now, want, want.Length) is not { } end || end <= limit || Cut(want, length => TextLines.EndOf(now, want, length) <= limit) is not { } cut)
                break;
            // How many letters of the line as it is now leave it.
            int leaving = Math.Min(want.Length - cut, TextLines.SameAtEnd(now, want));
            next = Next(now);
            if (next is not null && column.Contains(next) && GoesOn(now, next) && !StartsItem(next.Inner) && TextLines.WidthOf(now, " " + next.Inner.Split(' ')[0]) is { } word && (now.End + word > limit || now.Inner.Length > 12 && now.Inner[^1] is '-' or '\u2010' or '\u00AD' && char.IsLower(now.Inner[^2]) && char.IsLower(next.Inner[0])) && TextLines.IsSameLook(now, leaving, next))
            {
                steps.Add((now, want[..cut], leaving));
                string rest = want[cut..].TrimStart();
                want = IsCut(rest) || cutsWords && IsCut(rest.Replace('-', '\u00AD')) && char.IsLower(next.Inner[0]) ? rest[..^1] + next.Inner : rest + (rest.Length > 1 && rest[^1] == '-' && rest[^2] != ' ' ? "" : " ") + next.Inner;
                now = next;
                continue;
            }

            // A line of its own, when the paper below is empty. Otherwise it gets too long, and somebody is told.
            if (!TextLines.IsSameLook(now, leaving, null))
                break;
            var (across, left, added, free) = (now.Baseline, want[cut..].TrimStart(), new List<(TextLine, double, string, double)>(), -1);
            // As far apart as the lines of the same paragraph.
            var own = Paragraph(now);
            double step = own.Count > 1 ? Enumerable.Range(1, own.Count - 1).Min(i => Gap(own[i - 1], own[i])) : leading;
            // In a list, the words stand below the words, and not below the dot.
            double begin = StartsItem(now.Inner) ? now.Cells.SkipWhile(cell => !string.IsNullOrWhiteSpace(cell.Text)).FirstOrDefault(cell => !string.IsNullOrWhiteSpace(cell.Text))?.Start ?? now.Start : now.Start;
            while (left.Length > 0)
            {
                across += down * step;
                int? stop = TextLines.WidthOf(now, left) <= limit - begin ? left.Length : Cut(left, length => TextLines.WidthOf(now, left[..length]) <= limit - begin);
                if (stop is not { } to || TextLines.WidthOf(now, left[..to]) is not { } width)
                    break;
                var area = TextLines.AreaBelow(now, across, begin, begin + width, shape);
                var paper = new RectD(0, 0, shape.Width, shape.Height);
                var room = area.Grow(0.1 * line.Size);
                if (free < 0 && (room.Left < paper.Left || room.Top < paper.Top || room.Right > paper.Right || room.Bottom > paper.Bottom || lines.Any(other => Overlap(other.Area, room)) || !isEmpty(room)))
                {
                    if (moves is null || Math.Abs(line.Angle) > 0.1 || added.Count >= 40)
                        break;
                    free = added.Count;
                }

                added.Add((now, across, left[..to], begin));
                left = left[to..].TrimStart();
            }

            // Lines that have no empty paper get it when what is there moves down. It also moves when it would stand too close.
            if (left.Length == 0 && moves is not null && Math.Abs(line.Angle) < 0.1)
            {
                TextRoom.Move? Down(int count) => moves(now, (Math.Min(start, line.Start), limit), count * step, isRow);
                var last = TextLines.AreaBelow(now, across, begin, limit, shape);
                if (free >= 0 && (move = Down(added.Count) ?? (free > 0 ? Down(added.Count - free) : null)) is null)
                    break;
                if (free < 0 && !isEmpty(last with { Top = last.Bottom, Bottom = Math.Min(shape.Height, last.Bottom + 0.7 * line.Size) }))
                    move = Down(added.Count);
            }

            if (left.Length == 0)
            {
                below = added;
                gone = leaving;
                want = want[..cut];
            }

            break;
        }

        steps.Add((now, want, gone));
        return (steps, below, move);

        // The lines of a paragraph are as far apart as those around them, and often closer than those of another one.
        bool GoesOn(TextLine from, TextLine to)
        {
            double gap = Gap(from, to);
            if (gap < 1.15 * leading)
                return true;
            if (gap > 1.7 * line.Size)
                return false;
            return Next(to) is not { } after || Gap(to, after) > 1.15 * gap || alike.Any(other => other != from && Math.Abs(Gap(other, from) - gap) < 0.03 * line.Size && other.Start < from.End && other.End > from.Start);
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
            for (var one = from; Next(one) is { } after && GoesOn(one, after) && Math.Abs(after.Start - start) < 0.3 * line.Size; one = after)
                found.Add(after);
            for (var one = from; alike.Where(other => Next(other) == one).MinBy(other => Gap(other, one)) is { } before && GoesOn(before, one) && Math.Abs(before.Start - start) < 4 * line.Size; one = before)
                found.Insert(0, before);
            return found;
        }
    }

    /// <summary>
    /// The lines that belong together: as large and as far apart as each other, below each other, and each but the last one
    /// so full that the next word had no room.
    /// </summary>
    internal static List<TextLine> ParagraphOf(IReadOnlyList<TextLine> lines, TextLine line)
    {
        line = lines.FirstOrDefault(other => other.Inner == line.Inner && Math.Abs(other.Baseline - line.Baseline) < 0.01 && Math.Abs(other.Start - line.Start) < 0.01) ?? line;
        double down = line.IsMirrored ? 1 : -1, size = line.Size;
        var alike = lines.Where(other => other.Problem == TextProblem.None && other.IsMirrored == line.IsMirrored && Math.Abs(other.Angle - line.Angle) < 0.6 && Math.Abs(other.Size - size) < 0.06 * size).ToList();
        double Gap(TextLine from, TextLine to) => (to.Baseline - from.Baseline) * down;
        TextLine? Next(TextLine from) => from.HasFloor ? null : alike.Where(other => Gap(from, other) > 0.8 * size && Gap(from, other) < 1.9 * size && other.Start < from.End && other.End > from.Start).MinBy(other => Gap(from, other));
        double side = TextLines.SideOf(lines, line);
        // First what stands below each other at the same distance, and then what goes on from line to line.
        var block = Together((from, to, gap) => Math.Abs(Gap(from, to) - gap) <= 0.08 * size && Math.Abs(from.Start - to.Start) <= (side == 0 ? 4 * size : double.MaxValue));
        double edge = block.Max(other => other.End);
        return Together((from, to, _) => block.Contains(from) && block.Contains(to) && (side != 0
            // Lines in the middle, or at the right, are a title or an address. How long they are says nothing.
            ? TextLines.SideOf(lines, to) == side && TextLines.SideOf(lines, from) == side && Gap(from, to) < 1.6 * size
            : !StartsItem(to.Inner) && (from.Text[^1] is '-' or '\u2010' or '\u00AD' || TextLines.WidthOf(from, " " + to.Inner.Split(' ')[0]) is { } word && from.End + word > edge - 0.5 * size)));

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
    private static bool StartsItem(string text)
    {
        string first = text.Split(' ')[0];
        return first is "-" or "–" or "—" or "*" or "o" || first.Length > 0 && "•◦▪■●○‣·".Contains(first[0], StringComparison.Ordinal) || first.Length is > 1 and < 5 && first[^1] is '.' or ')' && first[..^1].All(char.IsAsciiDigit) || first.Length == 2 && first[1] is ')' && char.IsAsciiLetter(first[0]);
    }
}
