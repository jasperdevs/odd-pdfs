using System.Text;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Export;

/// <summary>Text on one line without a wide gap in it.</summary>
internal sealed class Piece
{
    public required RectD Area { get; init; }
    public required double Baseline { get; init; }
    public required double Size { get; init; }
    public required IReadOnlyList<TextRun> Runs { get; init; }

    /// <summary>A line ends where the first word of the next one has no room.</summary>
    public required double FirstWord { get; init; }
    public required bool IsRightToLeft { get; init; }
    public string Text => _text ??= string.Concat(Runs.Select(run => run.Text));
    private string? _text;
}

/// <summary>What is on a page before anybody knows what it means.</summary>
internal sealed record PageParts(int Page, double Width, double Height, List<Piece> Pieces, List<Piece> Turned, List<PageMark> Marks)
{
    /// <summary>There is nothing to read on it, only something to see.</summary>
    public bool IsPicture { get; init; }
}

/// <summary>Reads pages into pieces of text. Which piece belongs to which paragraph or table is found out later.</summary>
internal static class PageReader
{
    /// <summary>A gap as wide as a letter is high. Between two words it is a quarter of that.</summary>
    private const double Gap = 1;

    /// <param name="fields">What is written in the fields of a form, which is not a part of the page.</param>
    public static PageParts Read(PdfView view, int page, IEnumerable<(RectD Area, string Text)>? fields = null)
    {
        var letters = view.GetLetters(page);
        var shape = view.GetShape(page);
        var marks = view.GetMarks(page);
        bool hasLetters = letters.Text.Text.Length > 0;
        var links = hasLetters ? view.GetLinks(page).Where(link => link.Address is not null).ToList() : [];
        var pieces = Pieces(letters, links, marks, new RectD(0, 0, shape.Width, shape.Height), Gap, out var turned);
        foreach (var (area, text) in fields ?? [])
        {
            var lines = text.ReplaceLineEndings("\n").Split('\n');
            double height = area.Height / lines.Length, size = Math.Round(Math.Clamp(height * 0.7, 6, 11));
            for (int i = 0; i < lines.Length; i++)
                if (Clean(lines[i]) is { Length: > 0 } line)
                {
                    double top = area.Top + height * i + Math.Max(0, (height - size * 1.2) / 2), width = Math.Min(area.Width, line.Length * size * 0.5);
                    pieces.Add(new Piece
                    {
                        Area = new RectD(area.Left, top, area.Left + width, top + size * 1.2), Baseline = top + size, Size = size, FirstWord = width, IsRightToLeft = IsFromTheRight(line),
                        Runs = [new TextRun(line, false, false, size, "", 0, null, 0)]
                    });
                }
        }

        // The same measure as for reading scans, so that the app never says two different things about a page.
        bool isEmpty = pieces.Concat(turned).Sum(piece => piece.Text.Count(char.IsLetterOrDigit)) <= 8;
        double paper = shape.Width * shape.Height;
        bool isPicture = isEmpty && (marks.Where(mark => mark.Kind == DrawnKind.Picture).Sum(mark => mark.Area.Width * mark.Area.Height) > paper * 0.35 || marks.Count(mark => mark.Kind == DrawnKind.Drawing) > 40);
        return new PageParts(page, shape.Width, shape.Height, pieces, turned, marks) { IsPicture = isPicture };
    }

    /// <summary>For a selection, where nothing is known but the letters and their places.</summary>
    public static List<Piece> Pieces(PageText text, int start, int length)
    {
        start = Math.Clamp(start, 0, text.Text.Length);
        length = Math.Clamp(length, 0, text.Text.Length - start);
        var areas = text.Areas.AsSpan(start, length).ToArray();
        var letters = new PageLetters(new PageText(text.Text.Substring(start, length), areas), [.. areas.Select(area => LetterStyle.Plain with { Size = area.IsEmpty ? 0 : area.Height / 1.15 })], [.. areas.Select(area => area.Bottom - area.Height * 0.2)]);
        // Somebody says that it is a table, so a smaller gap is enough.
        return Pieces(letters, [], [], new RectD(double.MinValue, double.MinValue, double.MaxValue, double.MaxValue), 0.8, out _);
    }

    private static List<Piece> Pieces(PageLetters letters, List<PageLink> links, List<PageMark> marks, RectD paper, double gap, out List<Piece> turned)
    {
        var (text, looks, baselines) = letters;
        var pieces = new List<Piece>();
        var others = turned = [];
        var borders = marks.Where(mark => mark.Kind == DrawnKind.Line && mark.Area.Height > mark.Area.Width).Select(mark => mark.Area).ToList();
        int hidden = 0, seen = 0;
        for (int i = 0; i < looks.Length; i++)
            if (!text.Areas[i].IsEmpty)
                _ = looks[i].IsHidden ? hidden++ : seen++;
        // What nobody can see is the text of a scan, or something that was left behind.
        bool isScan = hidden > seen;
        double usual = 0;
        if (isScan)
        {
            var sizes = looks.Where(look => look.IsHidden).Select(look => look.Size).Order().ToList();
            usual = Math.Round(sizes[sizes.Count / 2]);
        }

        var line = new List<int>();
        RectD around = default;
        double angle = 0;
        for (int i = 0; i <= text.Text.Length; i++)
        {
            if (i == text.Text.Length || text.Text[i] is '\r' or '\n')
            {
                End();
                continue;
            }

            var area = text.Areas[i];
            if (char.IsWhiteSpace(text.Text[i]) || area.IsEmpty)
            {
                if (line.Count > 0)
                    line.Add(i);
                continue;
            }

            if (looks[i].IsHidden && !isScan || !area.Touches(paper))
                continue;
            if (line.Count > 0 && (Math.Abs(looks[i].Angle - angle) > 3 || Math.Abs(angle) <= 5 && (area.Middle.Y < around.Top || area.Middle.Y > around.Bottom)))
                End();
            (around, angle) = line.Count == 0 ? (area, looks[i].Angle) : (around.Union(area), angle);
            line.Add(i);
        }

        return pieces;

        void End()
        {
            while (line.Count > 0 && (char.IsWhiteSpace(text.Text[line[^1]]) || text.Areas[line[^1]].IsEmpty && !char.IsLowSurrogate(text.Text[line[^1]])))
                line.RemoveAt(line.Count - 1);
            if (line.Count == 0)
                return;
            if (Math.Abs(angle) > 5)
                others.Add(Make(line));
            else
                Split();
            line.Clear();
        }

        // Where paper shows between the letters, whichever way they run.
        void Split()
        {
            var signs = line.Where(at => !char.IsWhiteSpace(text.Text[at]) && !text.Areas[at].IsEmpty).ToList();
            bool isInOrder = true;
            for (int i = 1; i < signs.Count && isInOrder; i++)
                isInOrder = text.Areas[signs[i]].Left >= text.Areas[signs[i - 1]].Left;
            if (!isInOrder)
                signs.Sort((a, b) => text.Areas[a].Left.CompareTo(text.Areas[b].Left));
            var cuts = new List<double>();
            double right = text.Areas[signs[0]].Right;
            for (int i = 1; i < signs.Count; i++)
            {
                var next = text.Areas[signs[i]];
                double size = Math.Max(looks[signs[i]].Size, looks[signs[i - 1]].Size), space = next.Left - right;
                // The number of a list often stands closer to its text than one column to the next.
                bool isAfterNumber = i <= 3 && space > 0.6 * size && signs.Take(i).All(at => char.IsAsciiDigit(text.Text[at]));
                if (space > gap * size || isAfterNumber || space > -1 && borders.Any(border => border.Middle.X > right - 1 && border.Middle.X < next.Left + 1 && border.Top < next.Middle.Y && border.Bottom > next.Middle.Y))
                    cuts.Add((right + next.Left) / 2);
                right = Math.Max(right, next.Right);
            }

            if (cuts.Count == 0)
            {
                pieces.Add(Make(line));
                return;
            }

            var parts = new List<int>[cuts.Count + 1];
            int last = 0;
            foreach (int at in line)
            {
                var area = text.Areas[at];
                if (!area.IsEmpty && !char.IsWhiteSpace(text.Text[at]))
                    last = cuts.Count(cut => cut < area.Middle.X);
                (parts[last] ??= []).Add(at);
            }

            foreach (var part in parts)
                if (part is not null)
                    pieces.Add(Make(part));
        }

        // T e x t   l i k e   t h i s: a gap between two letters is only the end of a word when it is wider than most.
        List<int> Closed(List<int> part)
        {
            var signs = part.Where(at => !char.IsWhiteSpace(text.Text[at]) && !text.Areas[at].IsEmpty).ToList();
            if (signs.Count < 6 || part.Count - signs.Count < signs.Count * 0.7)
                return part;
            var gaps = signs.Skip(1).Zip(signs, (next, before) => text.Areas[next].Left - text.Areas[before].Right).ToList();
            double most = gaps.Order().ElementAt(gaps.Count / 2);
            // Without a wider gap these are words of one letter, as in a formula.
            int wide = gaps.Count(space => space > most * 1.8);
            if (most <= 0 || wide == 0 || signs.Count < (wide + 1) * 2.5 || gaps.Any(space => space < 0))
                return part;
            var kept = new List<int>();
            for (int i = 0; i < signs.Count; i++)
            {
                if (i > 0 && gaps[i - 1] > most * 1.8 && signs[i] - signs[i - 1] > 1)
                    kept.Add(signs[i] - 1);
                kept.Add(signs[i]);
            }

            return kept;
        }

        Piece Make(List<int> part)
        {
            part = Closed(part);
            RectD area = default;
            var weights = new Dictionary<(double Size, double Baseline), int>();
            foreach (int at in part)
            {
                if (text.Areas[at].IsEmpty || char.IsWhiteSpace(text.Text[at]))
                    continue;
                area = area.IsEmpty ? text.Areas[at] : area.Union(text.Areas[at]);
                var key = (Size(at), Math.Round(baselines[at], 1));
                weights[key] = weights.GetValueOrDefault(key) + 1;
            }

            var (size, baseline) = weights.Count == 0 ? (10, area.Bottom) : weights.MaxBy(weight => weight.Value).Key;
            var runs = new List<TextRun>();
            var now = new StringBuilder();
            TextRun? look = null;
            LetterStyle? before = null;
            double beforeBaseline = double.NaN, wordEnd = double.NaN;
            bool isWordOver = false;
            string? address = null;
            while (part.Count > 1 && char.IsWhiteSpace(text.Text[part[^1]]))
                part.RemoveAt(part.Count - 1);
            foreach (int at in part)
            {
                char letter = text.Text[at];
                if (char.IsWhiteSpace(letter))
                {
                    isWordOver |= look is not null;
                    if (look is not null && (now.Length > 0 ? now[^1] : runs[^1].Text[^1]) != ' ')
                        now.Append(' ');
                    continue;
                }

                string clean = Clean(letter);
                if (clean.Length == 0)
                    continue;
                var place = text.Areas[at];
                if (!isWordOver && !place.IsEmpty)
                    wordEnd = double.IsNaN(wordEnd) ? place.Width : wordEnd + place.Width;
                string? to = links.Count == 0 ? null : place.IsEmpty ? address : links.Find(link => link.Area.Contains(place.Middle))?.Address;
                if (look is null || !ReferenceEquals(before, looks[at]) || to != address || baselines[at] != beforeBaseline)
                {
                    var how = looks[at];
                    double own = Size(at);
                    int raised = own < size * 0.85 && Math.Abs(baselines[at] - baseline) > size * 0.08 && Math.Abs(how.Angle) <= 5 ? Math.Sign(baseline - baselines[at]) : 0;
                    var next = new TextRun("", how.IsBold, how.IsItalic, raised != 0 ? size : own, how.Family, how.IsHidden ? 0 : how.Color, to, raised);
                    if (look is null || !look.LooksLike(next))
                    {
                        Close();
                        look = next;
                    }

                    (before, address, beforeBaseline) = (how, to, baselines[at]);
                }

                now.Append(clean);
            }

            Close();
            string all = string.Concat(runs.Select(run => run.Text));
            return new Piece { Area = area, Baseline = baseline, Size = size, Runs = runs, FirstWord = double.IsNaN(wordEnd) ? 0 : wordEnd, IsRightToLeft = IsFromTheRight(all) };

            void Close()
            {
                if (look is not null && now.Length > 0)
                    runs.Add(look with { Text = now.ToString() });
                now.Clear();
            }
        }

        double Size(int at) => usual > 0 && looks[at].Size > usual * 0.65 && looks[at].Size < usual * 1.5 ? usual : Math.Round(looks[at].Size * 2) / 2;
    }

    private static string Clean(string text) => string.Concat(text.Select(letter => char.IsWhiteSpace(letter) ? " " : Clean(letter))).Trim();

    /// <summary>Without what only a printer needs: letters that are joined, and signs that nobody sees.</summary>
    private static string Clean(char letter) => letter switch
    {
        '\uFB00' => "ff", '\uFB01' => "fi", '\uFB02' => "fl", '\uFB03' => "ffi", '\uFB04' => "ffl", '\uFB05' or '\uFB06' => "st",
        < ' ' or (>= '\u007F' and < '\u00A0') or '\uFFFE' or '\uFFFF' or '\uFEFF' or '\uFFFD' => "",
        _ => letter.ToString()
    };

    public static bool IsFromTheRight(string text)
    {
        int right = 0, left = 0;
        foreach (char letter in text)
            if (TextRepair.IsFromTheRight(letter))
                right++;
            else if (char.IsLetter(letter))
                left++;
        return right > left;
    }
}
