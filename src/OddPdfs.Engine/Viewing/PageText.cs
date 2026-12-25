using System.Globalization;

namespace OddPdfs.Engine.Viewing;

/// <summary>The letters of a page in the order they are read, and where each of them is on the page as it is shown.</summary>
public sealed record PageText(string Text, RectD[] Areas)
{
    public static readonly PageText Empty = new("", []);

    /// <summary>One area for each line between these two letters, for marking them.</summary>
    public IReadOnlyList<RectD> LinesOf(int start, int length)
    {
        var lines = new List<RectD>();
        RectD? line = null;
        for (int i = Math.Max(0, start); i < Math.Min(Text.Length, start + length); i++)
        {
            var area = Areas[i];
            if (Text[i] is '\r' or '\n')
            {
                Close();
                continue;
            }

            if (area.IsEmpty)
                continue;
            if (line is { } now && (area.Middle.Y < now.Top || area.Middle.Y > now.Bottom))
                Close();
            line = line?.Union(area) ?? area;
        }

        Close();
        return lines;

        void Close()
        {
            if (line is { } done)
                lines.Add(done);
            line = null;
        }
    }

    /// <summary>The letter at this place, or the nearest one. Null on a page without text.</summary>
    /// <param name="within">How far away it may be, in points.</param>
    public int? At(PointD point, double within = double.PositiveInfinity)
    {
        int? best = null;
        double least = double.PositiveInfinity;
        for (int i = 0; i < Areas.Length; i++)
        {
            var area = Areas[i];
            if (area.IsEmpty)
                continue;
            double x = Math.Max(0, Math.Max(area.Left - point.X, point.X - area.Right)), y = Math.Max(0, Math.Max(area.Top - point.Y, point.Y - area.Bottom));
            // The end of the same line is nearer than the line below.
            double distance = Math.Sqrt(x * x + y * y * 9);
            if (distance < least && Math.Max(x, y) <= within)
                (least, best) = (distance, i);
        }

        return best;
    }

    /// <summary>Where a selection begins that starts at this point: before the letter or after it.</summary>
    public int? PlaceAt(PointD point, double within = double.PositiveInfinity)
    {
        if (At(point, within) is not { } letter)
            return null;
        bool toTheLeft = letter < Text.Length && Text[letter] is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFE';
        return point.X > Areas[letter].Middle.X != toTheLeft ? letter + 1 : letter;
    }

    public (int Start, int Length) WordAt(int index)
    {
        if (Text.Length == 0)
            return (0, 0);
        index = Math.Clamp(index, 0, Text.Length - 1);
        bool IsWord(char c) => char.IsLetterOrDigit(c) || c is '_' or '\'' or '\u2019' || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
        int start = index, end = index + 1;
        if (!IsWord(Text[index]))
            return (index, 1);
        while (start > 0 && IsWord(Text[start - 1]))
            start--;
        while (end < Text.Length && IsWord(Text[end]))
            end++;
        return (start, end - start);
    }

    /// <summary>
    /// Every place where this is written, whatever its case and accents are, also when it goes on in the next line.
    /// </summary>
    public IReadOnlyList<(int Start, int Length)> Find(string wanted, bool wholeWords = false, bool exact = false)
    {
        wanted = OneLine(wanted, out _).Trim();
        if (wanted.Length == 0)
            return [];
        var line = OneLine(Text, out var places);
        var compare = CultureInfo.InvariantCulture.CompareInfo;
        var how = exact ? CompareOptions.Ordinal : CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType;
        var found = new List<(int, int)>();
        for (int from = 0; from < line.Length;)
        {
            int at = compare.IndexOf(line.AsSpan(from), wanted, how, out int length);
            if (at < 0 || length == 0)
                break;
            at += from;
            int start = places[at], end = places[at + length - 1] + 1;
            bool isPart = wholeWords && (at > 0 && char.IsLetterOrDigit(line[at - 1]) || at + length < line.Length && char.IsLetterOrDigit(line[at + length]));
            if (!isPart)
                found.Add((start, end - start));
            from = at + Math.Max(1, length);
        }

        return found;
    }

    /// <summary>With one space for each gap, and without the hyphens at the ends of lines.</summary>
    private static string OneLine(string text, out int[] places)
    {
        var line = new System.Text.StringBuilder(text.Length);
        var from = new List<int>(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '-' or '\u00AD' && i > 0 && char.IsLetter(text[i - 1]) && i + 1 < text.Length && text[i + 1] is '\r' or '\n')
            {
                int next = i + 1;
                while (next < text.Length && char.IsWhiteSpace(text[next]))
                    next++;
                if (next < text.Length && char.IsLower(text[next]))
                {
                    i = next - 1;
                    continue;
                }
            }

            if (char.IsWhiteSpace(c))
            {
                if (line.Length == 0 || line[^1] == ' ')
                    continue;
                c = ' ';
            }

            line.Append(c);
            from.Add(i);
        }

        places = [.. from];
        return line.ToString();
    }

    /// <summary>The words of the page and where they are, for writing them again.</summary>
    public IEnumerable<(string Text, RectD Area)> Words() => WordPlaces().Select(word => (Text.Substring(word.Start, word.Length), word.Area));

    internal IEnumerable<(int Start, int Length, RectD Area)> WordPlaces()
    {
        int start = -1;
        RectD area = default;
        for (int i = 0; i <= Text.Length; i++)
        {
            bool ends = i == Text.Length || char.IsWhiteSpace(Text[i]) || Areas[i].IsEmpty
                || start >= 0 && Math.Abs(Areas[i].Middle.Y - area.Middle.Y) > area.Height;
            if (ends && start >= 0)
            {
                yield return (start, i - start, area);
                start = -1;
            }

            if (i < Text.Length && !char.IsWhiteSpace(Text[i]) && !Areas[i].IsEmpty)
            {
                area = start < 0 ? Areas[i] : area.Union(Areas[i]);
                if (start < 0)
                    start = i;
            }
        }
    }
}
