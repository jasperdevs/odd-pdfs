using System.Text.RegularExpressions;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Export;

/// <summary>The pieces that stand beside each other.</summary>
internal sealed class Line
{
    public required List<Piece> Pieces { get; init; }
    public required RectD Area { get; init; }
    public required double Baseline { get; init; }
    public required double Size { get; init; }
    public required bool IsBold { get; init; }
    public required bool IsRightToLeft { get; init; }
    public ListMarks.Found? Mark { get; set; }

    /// <summary>Where the text begins that comes after the bullet or number.</summary>
    public double Inner { get; set; }
    public string Text => _text ??= string.Join(' ', Pieces.Select(piece => piece.Text));
    private string? _text;

    /// <summary>From the top to the bottom, and each line from where it is read.</summary>
    public static List<Line> Of(IEnumerable<Piece> pieces)
    {
        var lines = new List<List<Piece>>();
        foreach (var piece in pieces.OrderBy(piece => piece.Baseline))
        {
            // A small letter above the line, or a word in another font, can stand a little higher.
            var same = lines.Count == 0 ? null : lines.AsEnumerable().Reverse().Take(3).FirstOrDefault(line => Math.Abs(line[^1].Baseline - piece.Baseline) < Math.Min(line[^1].Size, piece.Size) * 0.35
                && line.All(other => other.Area.Intersect(piece.Area).Width < piece.Size * 0.3));
            if (same is null)
                lines.Add([piece]);
            else
                same.Add(piece);
        }

        return [.. lines.Select(Make)];
    }

    private static Line Make(List<Piece> pieces)
    {
        bool isFromTheRight = pieces.Sum(piece => piece.IsRightToLeft ? piece.Text.Length : -piece.Text.Length) > 0;
        pieces.Sort((a, b) => isFromTheRight ? b.Area.Right.CompareTo(a.Area.Right) : a.Area.Left.CompareTo(b.Area.Left));
        var most = pieces.MaxBy(piece => piece.Text.Length)!;
        return new Line
        {
            Pieces = pieces, Area = pieces.Select(piece => piece.Area).Aggregate((a, b) => a.Union(b)), Baseline = most.Baseline, Size = most.Size, IsRightToLeft = isFromTheRight,
            IsBold = pieces.All(piece => piece.Runs.All(run => run.IsBold || !run.Text.Any(char.IsLetterOrDigit)))
        };
    }
}

/// <summary>Makes paragraphs of lines.</summary>
internal static partial class Paragraphs
{
    // What comes after them is a page number or a price. A line to write on has nothing after it.
    [GeneratedRegex(@"\s*(?:[.\u2026\u00B7_] ?){4,}\s*(?=[^\s.\u2026\u00B7_]\S{0,11}$)")]
    private static partial Regex Dots();

    [GeneratedRegex(@"_{4,}\s*$")]
    private static partial Regex LineToWriteOn();

    /// <param name="bounds">From where to where a line can go here: a column, or the whole page between its margins.</param>
    public static List<Paragraph> Build(List<Line> lines, RectD bounds, int page, List<RectD> dots)
    {
        FindMarks(lines, dots);
        var pitches = Pitches(lines);
        var made = new List<Paragraph>();
        for (int first = 0; first < lines.Count;)
        {
            // Lines that are as far from each other as in one paragraph. How wide the widest of them is says where a line had to end.
            int end = first + 1;
            while (end < lines.Count && IsNear(lines[end - 1], lines[end], pitches))
                end++;
            var block = lines.GetRange(first, end - first);
            double widest = block.Max(line => line.Area.Width), left = block.Min(line => line.Area.Left), right = block.Max(line => line.Area.Right);
            bool isCentered = IsCentered(block, bounds);
            // Lines that end long before the paper does were ended by somebody, as in an address.
            bool isBroken = block.Count > 1 && widest < bounds.Width * (isCentered ? 0.6 : 0.35);
            // Lines far from each other that all end with a sentence are paragraphs of one line. With so few of them, how far that is says nothing.
            isBroken |= block.Count > 1 && Enumerable.Range(1, block.Count - 1).All(i => block[i].Baseline - block[i - 1].Baseline > block[i].Size * 1.7 && EndsSentence(block[i - 1].Text));
            int start = 0;
            for (int i = 1; i <= block.Count; i++)
                if (i == block.Count || isBroken || IsNew(block, i, start, left, right, widest, isCentered))
                {
                    double gap = start == 0 && first > 0 ? Math.Max(0, block[0].Baseline - lines[first - 1].Baseline - Math.Max(pitches.GetValueOrDefault(block[0].Size, block[0].Size * 1.2), pitches.GetValueOrDefault(lines[first - 1].Size))) : 0;
                    made.Add(Make(block.GetRange(start, i - start), bounds, page, isCentered, gap));
                    start = i;
                }

            first = end;
        }

        return WithLevels(made);
    }

    public static IReadOnlyList<Paragraph> InCell(List<Piece> pieces, RectD cell, int page)
    {
        if (pieces.Count == 0)
            return [];
        var made = Build(Line.Of(pieces), cell, page, []);
        // In a cell, both sides are known, so a number at the right side is there on purpose.
        double left = pieces.Min(piece => piece.Area.Left) - cell.Left, right = cell.Right - pieces.Max(piece => piece.Area.Right);
        var side = Math.Abs(left - right) < 2.5 && left > 9 ? TextSide.Center : right < left - 4 && right < 14 ? TextSide.End : TextSide.Start;
        return [.. made.Select(paragraph => paragraph with { Side = paragraph.IsRightToLeft && side != TextSide.Center ? TextSide.Start : side, Indent = paragraph.Mark is null ? 0 : paragraph.Indent, FirstLine = 0, Gap = 0 })];
    }

    /// <summary>How far apart the lines of one paragraph are, for each size of letters.</summary>
    private static Dictionary<double, double> Pitches(List<Line> lines)
    {
        // Lines that were ended by somebody say nothing about it. In a file of short paragraphs those are most of them.
        double left = lines.Count == 0 ? 0 : lines.Min(line => line.Area.Left), right = lines.Count == 0 ? 0 : lines.Max(line => line.Area.Right);
        bool GoesOn(int i) => (lines[i].IsRightToLeft ? lines[i - 1].Area.Left - left : right - lines[i - 1].Area.Right) <= lines[i].Pieces[0].FirstWord + lines[i].Size * 0.55;
        var found = Pitches(lines, GoesOn);
        foreach (var (size, pitch) in Pitches(lines, _ => true))
            found.TryAdd(size, pitch);
        return found;
    }

    private static Dictionary<double, double> Pitches(List<Line> lines, Func<int, bool> counts)
    {
        var all = new Dictionary<double, List<double>>();
        for (int i = 1; i < lines.Count; i++)
        {
            if (!counts(i))
                continue;
            double pitch = lines[i].Baseline - lines[i - 1].Baseline;
            if (lines[i].Size != lines[i - 1].Size || pitch <= 1 || pitch > lines[i].Size * 2.1)
                continue;
            if (!all.TryGetValue(lines[i].Size, out var some))
                all[lines[i].Size] = some = [];
            some.Add(pitch);
        }

        return all.ToDictionary(some => some.Key, some =>
        {
            some.Value.Sort();
            return some.Value[some.Value.Count / 5];
        });
    }

    private static bool IsNear(Line above, Line below, Dictionary<double, double> pitches)
    {
        double size = Math.Max(above.Size, below.Size), pitch = below.Baseline - above.Baseline;
        return Math.Abs(above.Size - below.Size) <= size * 0.12 && above.IsRightToLeft == below.IsRightToLeft && pitch < pitches.GetValueOrDefault(below.Size, size * 1.45) * 1.22 + 0.5;
    }

    private static bool IsNew(List<Line> block, int at, int start, double left, double right, double widest, bool isCentered)
    {
        Line above = block[at - 1], now = block[at];
        if (now.Mark is not null || ListMarks.IsBox(now.Text) || above.IsBold != now.IsBold || HasDots(above) || HasDots(now) || LineToWriteOn().IsMatch(above.Text))
            return true;
        // The first word would have had room in the line above, so somebody ended that one.
        double word = now.Pieces[0].FirstWord + now.Size * 0.25;
        double room = isCentered ? widest - above.Area.Width : now.IsRightToLeft ? above.Area.Left - left : right - above.Area.Right;
        if (room > word + now.Size * 0.3)
            return true;
        if (isCentered || above.Mark is not null)
            return false;
        double In(Line line) => line.IsRightToLeft ? right - line.Area.Right : line.Area.Left - left;
        double step = In(now) - In(above), least = now.Size * 0.8;
        if (step > least && step < now.Size * 6)
            // Moved in: a new paragraph, unless all other lines are, as in a list of books.
            return at + 1 >= block.Count || In(block[at + 1]) < In(now) - least;
        return step < -least && at - 1 > start;
    }

    private static bool EndsSentence(string text) => text.TrimEnd().TrimEnd('"', '\u201D', '\u2019', ')') is [.., '.' or '!' or '?' or ':'];

    private static bool HasDots(Line line) => Dots().IsMatch(line.Text);

    private static bool IsCentered(List<Line> block, RectD bounds) => block.All(line => line.Mark is null && Math.Abs(line.Area.Middle.X - bounds.Middle.X) < 3)
        && block.Min(line => line.Area.Left) - bounds.Left > 8 && (block.Count == 1 ? block[0].Area.Left - bounds.Left > 14 : block.Max(line => line.Area.Left) - block.Min(line => line.Area.Left) > 3 || block[0].Area.Left - bounds.Left > bounds.Width * 0.12);

    private static void FindMarks(List<Line> lines, List<RectD> dots)
    {
        var open = new List<(double Left, ListMarks.Found Mark)>();
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            double begin = line.IsRightToLeft ? -line.Area.Right : line.Area.Left;
            var mark = ListMarks.Read(line);
            if (mark is null)
            {
                foreach (var dot in dots)
                    if (Math.Abs(dot.Middle.Y - line.Area.Middle.Y) < line.Size * 0.35 && (line.IsRightToLeft ? dot.Left - line.Area.Right : line.Area.Left - dot.Right) is var gap && gap > 1 && gap < line.Size * 1.8)
                    {
                        (line.Mark, line.Inner) = (new ListMarks.Found(ListKind.Bullet, 1, "", 0), line.Area.Left);
                        break;
                    }

                continue;
            }

            if (mark.Kind != ListKind.Bullet)
            {
                // A line can begin with a number that ends a sentence, or with the first letter of a name. In a list, another one comes before or after it.
                int before = open.FindLastIndex(other => Math.Abs(other.Left - begin) < line.Size * 1.2 && ListMarks.Follows(mark, other.Mark));
                bool isNext = before >= 0;
                bool goesOn = !isNext && lines.Skip(i + 1).Take(40).Any(other => Math.Abs((other.IsRightToLeft ? -other.Area.Right : other.Area.Left) - begin) < line.Size * 1.2 && ListMarks.Read(other) is { } later && ListMarks.Follows(later, mark));
                if (!isNext && !goesOn)
                    continue;
                if (isNext && ListMarks.Follows(mark, open[before].Mark) && open[before].Mark.Kind == ListKind.SmallRoman)
                    mark = mark with { Kind = ListKind.SmallRoman, Number = open[before].Mark.Number + 1 };
                if (isNext)
                    open.RemoveRange(before, open.Count - before);
                open.Add((begin, mark));
            }

            line.Mark = mark;
            line.Inner = line.Pieces.Count > 1 && line.Pieces[0].Text.Length <= mark.Length ? line.Pieces[1].Area.Left : line.Area.Left + line.Pieces[0].FirstWord + line.Size * 0.3;
        }
    }

    private static Paragraph Make(List<Line> lines, RectD bounds, int page, bool isCentered, double gap)
    {
        var runs = new List<TextRun>();
        foreach (var line in lines)
        {
            int skip = line.Mark?.Length ?? 0;
            double? end = null;
            foreach (var piece in line.Pieces)
            {
                // Far from what is before it: at the other side of the page, as a date can be.
                bool isFar = end is { } last && runs.Count > 0 && lines.Count == 1 && (line.IsRightToLeft ? last - piece.Area.Right : piece.Area.Left - last) > line.Size * 2.5 && line.Mark is null;
                var own = piece.Runs;
                if (skip > 0)
                {
                    int all = piece.Text.Length + 1;
                    own = Without(own, skip);
                    skip = Math.Max(0, skip - all);
                }

                Append(runs, own, isFar ? '\t' : end is null ? null : ' ');
                end = line.IsRightToLeft ? piece.Area.Left : piece.Area.Right;
            }
        }

        bool hasDots = false;
        if (lines.Count == 1 && runs.Count > 0 && Dots().Match(string.Concat(runs.Select(run => run.Text))) is { Success: true, Index: > 0 } match)
        {
            hasDots = true;
            string all = string.Concat(runs.Select(run => run.Text));
            runs = [.. Part(runs, 0, match.Index), runs[^1] with { Text = "\t" + all[(match.Index + match.Length)..] }];
        }

        var first = lines[0];
        bool isRight = first.IsRightToLeft;
        double In(Line line) => isRight ? bounds.Right - line.Area.Right : line.Area.Left - bounds.Left;
        double Out(Line line) => isRight ? line.Area.Left - bounds.Left : bounds.Right - line.Area.Right;
        double indent = lines.Count > 1 ? lines.Skip(1).Min(In) : In(first), firstLine = lines.Count > 1 ? In(first) - indent : 0;
        var side = TextSide.Start;
        if (isCentered)
            side = TextSide.Center;
        else if (first.Mark is null && lines.All(line => Out(line) < 3) && lines.All(line => In(line) > bounds.Width * 0.25) && !runs.Any(run => run.Text.Contains('\t')))
            side = TextSide.End;
        else if (lines.Count >= 3 && lines.SkipLast(1).Max(Out) - lines.SkipLast(1).Min(Out) < 1.5)
            side = TextSide.Both;
        if (first.Mark is not null)
            (indent, firstLine) = (isRight ? bounds.Right - first.Area.Right : first.Inner - bounds.Left, 0);
        else if (side is TextSide.Center or TextSide.End)
            (indent, firstLine) = (0, 0);
        else if (Math.Abs(firstLine) < 4)
            firstLine = 0;
        if (indent < 6 || indent > bounds.Width * 0.6)
            indent = 0;
        return new Paragraph
        {
            Area = lines.Select(line => line.Area).Aggregate((a, b) => a.Union(b)), Page = page, Runs = runs, Side = side, IsRightToLeft = isRight, Indent = Math.Round(indent), FirstLine = Math.Round(firstLine), Gap = gap, Lines = lines.Count, HasDots = hasDots,
            Pitch = lines.Count > 1 ? (lines[^1].Baseline - lines[0].Baseline) / (lines.Count - 1) : 0, Mark = first.Mark is { } mark ? new ListMark(mark.Kind, 0, mark.Number, mark.Around) : null
        };
    }

    private static List<TextRun> Without(IReadOnlyList<TextRun> runs, int letters) => Part(runs, letters, int.MaxValue);

    private static List<TextRun> Part(IReadOnlyList<TextRun> runs, int start, int end)
    {
        var part = new List<TextRun>();
        int at = 0;
        foreach (var run in runs)
        {
            int from = Math.Clamp(start - at, 0, run.Text.Length), to = Math.Clamp(end - at, 0, run.Text.Length);
            if (to > from)
                part.Add(run with { Text = run.Text[from..to] });
            at += run.Text.Length;
        }

        return part;
    }

    /// <summary>Puts text behind other text, as one word where a hyphen at the end of a line cut it.</summary>
    /// <param name="between">Null for the next line.</param>
    public static void Append(List<TextRun> runs, IReadOnlyList<TextRun> more, char? between)
    {
        more = [.. more.Where(run => run.Text.Length > 0)];
        if (more.Count == 0)
            return;
        if (runs.Count > 0)
        {
            char last = runs[^1].Text[^1], next = more[0].Text[0];
            string? end = null;
            if (between is null && last is '-' or '\u2010' or '\u00AD')
            {
                bool isCut = runs[^1].Text.Length > 1 ? char.IsLetter(runs[^1].Text[^2]) : runs.Count > 1 && char.IsLetter(runs[^2].Text[^1]);
                end = isCut && char.IsLower(next) || last == '\u00AD' ? runs[^1].Text[..^1] : runs[^1].Text;
            }
            else if (between is null && IsWithoutSpaces(last) && IsWithoutSpaces(next) || last is ' ' or '\t' || next == ' ')
                end = runs[^1].Text;
            if (end == "")
                runs.RemoveAt(runs.Count - 1);
            else if (between == '\t')
                runs[^1] = runs[^1] with { Text = runs[^1].Text.TrimEnd() + "\t" };
            else
                runs[^1] = runs[^1] with { Text = end ?? runs[^1].Text + " " };
        }

        foreach (var run in more)
        {
            var clean = run.Text.Contains('\u00AD') ? run with { Text = run.Text[..^1].Replace("\u00AD", "") + run.Text[^1] } : run;
            if (runs.Count > 0 && runs[^1].LooksLike(clean))
                runs[^1] = runs[^1] with { Text = runs[^1].Text + clean.Text };
            else
                runs.Add(clean);
        }
    }

    /// <summary>Chinese and Japanese have no spaces between their words.</summary>
    private static bool IsWithoutSpaces(char letter) => letter is >= '\u3000' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF' or >= '\uFF00' and <= '\uFF60';

    /// <summary>A list that is moved in further than the one before it is inside of that.</summary>
    private static List<Paragraph> WithLevels(List<Paragraph> paragraphs)
    {
        for (int first = 0; first < paragraphs.Count; first++)
        {
            if (paragraphs[first].Mark is null)
                continue;
            int end = first + 1;
            while (end < paragraphs.Count && (paragraphs[end].Mark is not null || paragraphs[end].Indent >= paragraphs[first].Indent - 2 && paragraphs[end].Indent > 0 && end + 1 < paragraphs.Count && paragraphs[end + 1].Mark is not null))
                end++;
            var steps = new List<double>();
            for (int i = first; i < end; i++)
            {
                if (paragraphs[i].Mark is not { } mark)
                    continue;
                double indent = paragraphs[i].Indent;
                while (steps.Count > 0 && steps[^1] > indent + 5)
                    steps.RemoveAt(steps.Count - 1);
                if (steps.Count == 0 || indent > steps[^1] + 5)
                    steps.Add(indent);
                paragraphs[i] = paragraphs[i] with { Mark = mark with { Level = Math.Min(8, steps.Count - 1) } };
            }

            first = end - 1;
        }

        return paragraphs;
    }
}
