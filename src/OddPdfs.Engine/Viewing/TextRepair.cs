using System.Globalization;
using System.Text;

namespace OddPdfs.Engine.Viewing;

/// <summary>
/// Makes text of what PDFium finds on a page. Two things come out of it that nobody wrote: letters that are drawn in
/// several pieces, as browsers do with Thai, are there once for every piece, and some words from right to left are backwards.
/// </summary>
internal static class TextRepair
{
    /// <param name="Span">The part of the page that says itself what its text is, or 0.</param>
    /// <param name="Piece">What was drawn.</param>
    /// <param name="IsGuess">A space or a line break that PDFium put there because of a gap.</param>
    internal readonly record struct Letter(string Text, RectD Area, nint Span, nint Piece, bool IsGuess);

    /// <summary>
    /// Old LaTeX files draw their letters as small pictures and don't say what they mean. Most come out right anyway, but
    /// "ffi" and its relatives have numbers in them that mean nothing anywhere else, and "office" could not be found.
    /// </summary>
    internal static string? Joined(uint code) => code switch { 27 => "ff", 28 => "fi", 29 => "fl", 30 => "ffi", 31 => "ffl", _ => null };

    /// <summary>PDFium begins a new line for raised letters, such as the "st" in 1st, and again after them. They stay in their line.</summary>
    public static int JoinRaised(char[] text, RectD[] areas, int length)
    {
        int end = 0;
        for (int i = 0; i < length; i++)
        {
            if (text[i] == '\r' && i + 2 < length && text[i + 1] == '\n' && end > 0 && Beside(areas[end - 1], areas[i + 2]) is { } gap)
            {
                // What was left out between the two words was only a space.
                if (gap > 0.15 * Math.Max(areas[end - 1].Height, areas[i + 2].Height) && text[end - 1] != ' ' && text[i + 2] != ' ')
                    (text[end], areas[end++]) = (' ', new RectD(areas[end - 2].Right, areas[end - 2].Top, areas[i + 2].Left, areas[end - 2].Bottom));
                i++;
                continue;
            }

            (text[end], areas[end++]) = (text[i], areas[i]);
        }

        return end;

        // One of them is smaller, stands at the height of the other one, and follows right after it.
        static double? Beside(RectD a, RectD b)
        {
            double low = Math.Min(a.Height, b.Height), high = Math.Max(a.Height, b.Height), gap = b.Left - a.Right;
            return low > 0 && low < 0.9 * high && Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top) > 0.5 * low && gap > -0.1 * high && gap < 0.4 * high ? gap : null;
        }
    }

    /// <summary>
    /// Letters that stand wide apart, as in some titles, are words again. PDFium puts a space between any two of them.
    /// </summary>
    /// <param name="gaps">Where these spaces are, each behind a letter that stands alone.</param>
    /// <returns>How much text there is then.</returns>
    public static int Tighten(char[] text, RectD[] areas, int length, List<int> gaps)
    {
        var gone = NotSpaces(text, areas, length, gaps);
        int to = 0;
        for (int from = 0; from < length; from++)
            if (!gone.Contains(from))
                (text[to], areas[to++]) = (text[from], areas[from]);
        return to;
    }

    private static HashSet<int> NotSpaces(char[] text, RectD[] areas, int length, List<int> gaps)
    {
        var gone = new HashSet<int>();
        for (int first = 0; first < gaps.Count;)
        {
            int last = first;
            while (last + 1 < gaps.Count && gaps[last + 1] == gaps[last] + 2)
                last++;
            var run = gaps.GetRange(first, last - first + 1).Where(at => at + 1 < length && !char.IsWhiteSpace(text[at + 1])).ToList();
            first = last + 1;
            if (run.Count < 4 || run.Count(at => char.IsLetter(text[at - 1])) * 2 < run.Count)
                continue;
            double high = areas[run[0] - 1].Height;
            double Wide(int at) => areas[at + 1].Left - areas[at - 1].Right;
            double usual = run.Select(Wide).Order().ElementAt(run.Count / 2);
            if (usual > 0.02 * high && usual < 0.6 * high)
                gone.UnionWith(run.Where(at => Wide(at) < usual + 0.15 * high));
        }

        return gone;
    }

    public static PageText Apply(List<Letter> letters)
    {
        letters = Once(letters);
        char At(int i) => letters[i].Text is [var only] ? only : '-';
        var gaps = Enumerable.Range(1, Math.Max(0, letters.Count - 1)).Where(i => letters[i].IsGuess && At(i) == ' ' && char.IsLetterOrDigit(At(i - 1)) && (i == 1 || char.IsWhiteSpace(At(i - 2)))).ToList();
        if (gaps.Count >= 4 && NotSpaces([.. Enumerable.Range(0, letters.Count).Select(At)], [.. letters.Select(letter => letter.Area)], letters.Count, gaps) is { Count: > 0 } gone)
            letters = [.. letters.Where((_, i) => !gone.Contains(i))];
        TurnWords(letters);
        var text = new StringBuilder(letters.Count);
        var areas = new List<RectD>(letters.Count);
        foreach (var letter in letters)
        {
            text.Append(letter.Text);
            for (int i = 0; i < letter.Text.Length; i++)
                areas.Add(letter.Area);
        }

        return new PageText(text.ToString(), [.. areas]);
    }

    private static List<Letter> Once(List<Letter> letters)
    {
        // Where a span is as a whole, and which of its pieces came first.
        var spans = new Dictionary<nint, (nint First, bool IsRepeated, RectD Area)>();
        foreach (var letter in letters)
        {
            if (letter.Span == 0 || letter.IsGuess || letter.Area.IsEmpty)
                continue;
            spans[letter.Span] = spans.TryGetValue(letter.Span, out var there)
                ? (there.First, there.IsRepeated || there.First != letter.Piece, there.Area.Union(letter.Area))
                : (letter.Piece, false, letter.Area);
        }

        if (!spans.Values.Any(span => span.IsRepeated))
            return letters;
        var kept = new List<Letter>(letters.Count);
        var guesses = new List<Letter>();
        bool skipped = false;
        foreach (var letter in letters)
        {
            if (letter.IsGuess || letter.Text is "\r" or "\n")
            {
                guesses.Add(letter);
                continue;
            }

            var now = letter;
            if (letter.Span != 0 && spans.TryGetValue(letter.Span, out var span) && span.IsRepeated)
            {
                if (letter.Piece != span.First)
                {
                    skipped = true;
                    continue;
                }

                // Every letter of it is where all of its pieces are. For blacking out that is on the safe side.
                now = letter with { Area = span.Area };
            }

            // Gaps around a piece that was only a repetition are none, unless the line really ends there.
            if (!skipped || kept.Count == 0 || !IsSameLine(kept[^1].Area, now.Area))
                kept.AddRange(guesses);
            guesses.Clear();
            skipped = false;
            kept.Add(now);
        }

        if (!skipped)
            kept.AddRange(guesses);
        return kept;
    }

    private static bool IsSameLine(RectD a, RectD b) => a.IsEmpty || b.IsEmpty || Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top) > 0.3 * Math.Min(a.Height, b.Height);

    /// <summary>Hebrew, Arabic and their neighbors, but not their numbers, which go from left to right.</summary>
    internal static bool IsFromTheRight(char c) => !char.IsDigit(c) && c is (>= '\u0590' and <= '\u08FF') or (>= '\uFB1D' and <= '\uFDFF') or (>= '\uFE70' and <= '\uFEFE');

    private static bool IsMark(string letter) => CharUnicodeInfo.GetUnicodeCategory(letter, 0) is UnicodeCategory.NonSpacingMark;

    /// <summary>In a word from right to left, the next letter is further to the left.</summary>
    private static void TurnWords(List<Letter> letters)
    {
        for (int start = 0; start < letters.Count; start++)
        {
            if (!IsFromTheRight(letters[start].Text[0]) || letters[start].Area.IsEmpty)
                continue;
            int end = start + 1;
            while (end < letters.Count && IsFromTheRight(letters[end].Text[0]) && !letters[end].Area.IsEmpty && IsSameLine(letters[start].Area, letters[end].Area))
                end++;
            var word = letters.GetRange(start, end - start);
            var signs = word.Where(letter => !IsMark(letter.Text)).ToList();
            int forward = 0, backward = 0;
            for (int i = 1; i < signs.Count; i++)
            {
                double step = signs[i].Area.Middle.X - signs[i - 1].Area.Middle.X;
                if (step < -0.01)
                    forward++;
                else if (step > 0.01)
                    backward++;
            }

            if (backward > forward)
            {
                // Marks go right after the letter that they are over.
                var order = word.Select((letter, at) =>
                {
                    bool isMark = IsMark(letter.Text);
                    var over = isMark && signs.Count > 0 ? signs.MinBy(sign => Math.Abs(sign.Area.Middle.X - letter.Area.Middle.X)) : letter;
                    return (Letter: letter, over.Area.Middle.X, IsMark: isMark, At: at);
                }).OrderByDescending(item => item.X).ThenBy(item => item.IsMark).ThenBy(item => item.At);
                int to = start;
                foreach (var item in order)
                    letters[to++] = item.Letter;
            }

            start = end - 1;
        }
    }

    /// <summary>A word as it stands on paper, from left to right. That is how letters are written into a PDF.</summary>
    internal static string OnPaper(string word)
    {
        if (!word.Any(IsFromTheRight))
            return word;
        var parts = new List<string>();
        var signs = StringInfo.GetTextElementEnumerator(word);
        while (signs.MoveNext())
        {
            string sign = signs.GetTextElement();
            // Numbers and other alphabets keep their direction.
            bool goesOn = parts.Count > 0 && !IsFromTheRight(sign[0]) && char.IsLetterOrDigit(sign[0]) && char.IsLetterOrDigit(parts[^1][^1]) && !IsFromTheRight(parts[^1][0]);
            if (goesOn)
                parts[^1] += sign;
            else
                parts.Add(sign);
        }

        parts.Reverse();
        return string.Concat(parts);
    }
}
