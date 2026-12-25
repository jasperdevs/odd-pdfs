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
    internal sealed record Changed(double Across, double Start, RectD Around, RectD Area, string Text);

    /// <param name="isEmpty">Whether nothing is drawn in a place of the page as it is shown.</param>
    /// <param name="changed">All changes of this page. A line that is changed again is in it once.</param>
    /// <exception cref="TextProblemException" />
    public static TextChange Change(PdfFile.Edit edit, PdfRef page, PageShape shape, TextLine line, string text, Func<RectD, bool> isEmpty, List<Changed> changed)
    {
        text = string.Join(' ', text.Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries)).Normalize();
        var (steps, below) = line.Problem == TextProblem.None ? Plan(TextLines.List(edit, page, shape), shape, line, text, isEmpty) : ([(line, text, 0)], []);
        var made = new List<Changed>();
        var done = new List<TextChange>();
        foreach (var (at, wanted, cut) in steps)
        {
            // Words that go to the next line go first. So what is left keeps its look and its spaces.
            var now = at;
            int kept = TextLines.SameAtEnd(at, wanted + at.Text[^Math.Min(cut, at.Text.Length)..]) - cut;
            if (cut > 0 && kept > 0 && at.Text[..^cut].TrimEnd() is { Length: > 0 } rest && rest != wanted)
            {
                TextLines.Change(edit, page, shape, at, rest);
                now = TextLines.List(edit, page, shape).First(other => other.Text == rest && Math.Abs(other.Baseline - at.Baseline) < 0.01 && Math.Abs(other.Start - at.Start) < 0.01);
            }

            var one = TextLines.Change(edit, page, shape, now, wanted);
            done.Add(one);
            made.Add(new Changed(at.Baseline, at.Start, at.Area.Union(one.Area).Grow(at.Size * 0.4 + 1), one.Area, wanted));
        }

        foreach (var (like, across, wanted) in below)
        {
            var one = TextLines.Add(edit, page, shape, like, across, wanted);
            done.Add(one);
            made.Add(new Changed(across, like.Start, one.Area.Grow(like.Size * 0.4 + 1), one.Area, wanted));
        }

        foreach (var one in made)
        {
            int before = changed.FindIndex(other => Math.Abs(other.Across - one.Across) < 0.01 && Math.Abs(other.Start - one.Start) < 0.01);
            if (before < 0)
                changed.Add(one);
            else
                changed[before] = one with { Around = one.Around.Union(changed[before].Around) };
        }

        return new TextChange(done[0].Area, done.Exists(one => one.UsesOtherFont), done.Exists(one => one.IsTooLong));
    }

    private static (List<(TextLine Line, string Text, int Cut)> Steps, List<(TextLine Like, double Across, string Text)> Below) Plan(IReadOnlyList<TextLine> lines, PageShape shape, TextLine line, string text, Func<RectD, bool> isEmpty)
    {
        var steps = new List<(TextLine, string, int)>();
        var below = new List<(TextLine, double, string)>();
        var (now, want) = (line, text);
        // A number of a table, or a title in the middle. There is nothing that its words could go on in.
        if (TextLines.SideOf(lines, line) != 0)
            return ([(line, text, 0)], below);
        double down = line.IsMirrored ? 1 : -1;
        var alike = lines.Where(other => other.Problem == TextProblem.None && other.IsMirrored == line.IsMirrored && Math.Abs(other.Angle - line.Angle) < 0.6 && Math.Abs(other.Size - line.Size) < 0.06 * line.Size).ToList();
        double Gap(TextLine from, TextLine to) => (to.Baseline - from.Baseline) * down;
        TextLine? Next(TextLine from) => alike.Where(other => Gap(from, other) > 0.8 * line.Size && Gap(from, other) < 2.2 * line.Size && other.Start < from.End && other.End > from.Start).MinBy(other => Gap(from, other));

        // The first line of a paragraph often starts further in, and the first line of a list further out.
        var next = Next(line);
        double start = next is not null && Math.Abs(next.Start - line.Start) < 4 * line.Size ? next.Start : line.Start;
        var column = alike.Where(other => Math.Abs(other.Start - start) < 0.3 * line.Size
            // A line above two columns is wider than each of them.
            && (line.EndsAtEdge || other.End < line.End + line.Room)).ToList();
        if (column.Count == 0)
            column.Add(line);
        double limit = Math.Max(line.End, column.Max(other => other.End));
        // One long line does not make a column, and a table is none.
        var full = column.Append(line).Distinct().Where(other => other.End >= limit - 0.2 * (limit - start)).ToList();
        bool isColumn = full.Count(other => other.Text.Length >= 25) >= 2 || full.Count(other => other.Text.Length >= 12 && other.Text.Contains(' ', StringComparison.Ordinal)) >= 4;
        if (!isColumn)
        {
            if (!line.EndsAtEdge)
                return ([(line, text, 0)], below);
            // As much empty paper as on the other side.
            limit = Math.Max(line.End, line.End + line.Room - Math.Clamp(line.Margin, line.Size, 6 * line.Size));
        }

        limit += 0.02 * line.Size;
        var gaps = column.Select(other => Next(other) is { } after && column.Contains(after) ? Gap(other, after) : double.NaN).Where(gap => !double.IsNaN(gap)).ToList();
        double leading = gaps.Count > 0 ? gaps.Min() : 1.2 * line.Size;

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
            if (next is not null && column.Contains(next) && Gap(now, next) < 1.15 * leading && !StartsItem(next.Text) && TextLines.WidthOf(now, " " + next.Text.Split(' ')[0]) is { } word && (now.End + word > limit || now.Text.Length > 12 && now.Text[^1] is '-' or '\u2010' or '\u00AD' && char.IsLower(now.Text[^2]) && char.IsLower(next.Text[0])) && TextLines.IsSameLook(now, leaving, next))
            {
                steps.Add((now, want[..cut], leaving));
                string rest = want[cut..].TrimStart();
                want = IsCut(rest) || cutsWords && IsCut(rest.Replace('-', '\u00AD')) && char.IsLower(next.Text[0]) ? rest[..^1] + next.Text : rest + (rest.Length > 1 && rest[^1] == '-' && rest[^2] != ' ' ? "" : " ") + next.Text;
                now = next;
                continue;
            }

            // A line of its own, when the paper below is empty. Otherwise it gets too long, and somebody is told.
            if (!TextLines.IsSameLook(now, leaving, null))
                break;
            var (across, left, added) = (now.Baseline, want[cut..].TrimStart(), new List<(TextLine, double, string)>());
            while (left.Length > 0)
            {
                across += down * leading;
                int? stop = TextLines.WidthOf(now, left) <= limit - now.Start ? left.Length : Cut(left, length => TextLines.WidthOf(now, left[..length]) <= limit - now.Start);
                if (stop is not { } to || TextLines.WidthOf(now, left[..to]) is not { } width)
                    break;
                var area = TextLines.AreaBelow(now, across, now.Start + width, shape);
                var paper = new RectD(0, 0, shape.Width, shape.Height);
                var room = area.Grow(0.1 * line.Size);
                if (room.Left < paper.Left || room.Top < paper.Top || room.Right > paper.Right || room.Bottom > paper.Bottom || lines.Any(other => Overlap(other.Area, room)) || !isEmpty(room))
                    break;
                added.Add((now, across, left[..to]));
                left = left[to..].TrimStart();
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
        return (steps, below);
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
