using System.Text;

namespace OddPdfs.Engine.Editing;

/// <summary>
/// Small letters above or below the line, such as in "2nd" or "m2". While a line is changed, they are written with signs that
/// no file uses, which say how small they are and on which side. So they stay what they are, also in the next line.
/// </summary>
internal static class Raised
{
    private const int First = 0xF0000, Letters = 0x2800;
    private static readonly double[] Ratios = [0.5, 0.58, 0.65, 0.72, 0.78, 0.83];

    /// <summary>Null when these letters can't be written like this.</summary>
    public static string? Mark(string text, double ratio, bool isAbove)
    {
        if (text.Length == 0 || text.Any(c => c >= Letters || char.IsWhiteSpace(c)))
            return null;
        int style = Array.IndexOf(Ratios, Ratios.MinBy(one => Math.Abs(one - ratio))) + (isAbove ? 0 : Ratios.Length);
        return string.Concat(text.Select(c => new Rune(First + style * Letters + c).ToString()));
    }

    /// <summary>Whether it is one of these signs.</summary>
    public static bool Is(Rune rune) => rune.Value >= First;

    public static bool Has(string text) => text.EnumerateRunes().Any(Is);

    /// <summary>The letter, how large it is next to the others, and how far above them it stands. Below is less than 0.</summary>
    public static (string Letter, double Ratio, double Rise) Read(Rune rune)
    {
        var (style, letter) = Math.DivRem(rune.Value - First, Letters);
        return (((char)letter).ToString(), Ratios[Math.Min(style % Ratios.Length, Ratios.Length - 1)], style < Ratios.Length ? 0.35 : -0.15);
    }

    public static string Plain(string text) => Has(text) ? string.Concat(text.EnumerateRunes().Select(rune => Is(rune) ? Read(rune).Letter : rune.ToString())) : text;

    /// <summary>What somebody typed, with these signs where the line has them.</summary>
    /// <param name="cells">The letters of the line as it is.</param>
    public static string Keep(IReadOnlyList<string> cells, string text)
    {
        if (!cells.Any(Has))
            return text;
        var plain = cells.Select(Plain).ToList();
        int first = 0, last = cells.Count, from = 0, to = text.Length;
        while (first < last && plain[first].Length <= to - from && string.CompareOrdinal(text, from, plain[first], 0, plain[first].Length) == 0)
            from += plain[first++].Length;
        while (last > first && plain[last - 1].Length <= to - from && string.CompareOrdinal(text, to - plain[last - 1].Length, plain[last - 1], 0, plain[last - 1].Length) == 0)
            to -= plain[--last].Length;
        string before = string.Concat(cells.Take(first)), after = string.Concat(cells.Skip(last)), typed = text[from..to];
        if (typed.Length == 0)
            return before + after;

        // "2nd" that becomes "3rd" is raised in the same way.
        string old = string.Concat(cells);
        var (words, now) = (Words(old, before.Length, old.Length - after.Length), Words(before + typed + after, before.Length, before.Length + typed.Length));
        string whole = before + typed + after;
        for (int i = now.Count - 1, was = words.Count - 1; i >= 0; i--)
        {
            // The same word as before, or the one that stands in its place.
            string word = Plain(whole[now[i].Start..now[i].End]);
            int same = Enumerable.Range(0, was + 1).LastOrDefault(j => Plain(old[words[j].Start..words[j].End]) == word, -1);
            string? alike = same >= 0 ? old[words[same].Start..words[same].End] : words.Count == now.Count ? Alike(old[words[i].Start..words[i].End], word) : null;
            if (same >= 0)
                was = same - 1;
            if (alike is not null)
                whole = whole[..now[i].Start] + alike + whole[now[i].End..];
        }

        return whole;
    }

    private static List<(int Start, int End)> Words(string text, int from, int to)
    {
        while (from > 0 && text[from - 1] != ' ')
            from--;
        while (to < text.Length && text[to] != ' ')
            to++;
        var words = new List<(int, int)>();
        for (int i = from; i < to; i++)
            if (text[i] != ' ')
            {
                int end = text.IndexOf(' ', i) is >= 0 and var space ? Math.Min(space, to) : to;
                words.Add((i, end));
                i = end;
            }

        return words;
    }

    /// <summary>A new word whose end is raised as in the old one, or null when they are not of the same kind.</summary>
    private static string? Alike(string old, string now)
    {
        var runes = old.EnumerateRunes().ToList();
        int begin = runes.FindIndex(Is);
        if (begin < 1)
            return null;
        int stop = runes.FindIndex(begin, rune => !Is(rune));
        if (runes.Skip(stop < 0 ? runes.Count : stop).Any(rune => Is(rune) || Rune.IsLetterOrDigit(rune)))
            return null;
        string start = string.Concat(runes.Take(begin));
        bool isNumber = char.IsDigit(start[^1]), raisesNumber = char.IsDigit(Read(runes[begin]).Letter[0]);
        int end = now.Length;
        while (end > 0 && !char.IsLetterOrDigit(now[end - 1]))
            end--;
        int at = end;
        while (at > 0 && char.IsLetterOrDigit(now[at - 1]) && char.IsDigit(now[at - 1]) == raisesNumber)
            at--;
        if (isNumber == raisesNumber)
            at = now.StartsWith(start, StringComparison.Ordinal) ? start.Length : end;
        if (at == 0 || at >= end || isNumber != raisesNumber && char.IsDigit(now[at - 1]) != isNumber)
            return null;
        var (_, ratio, rise) = Read(runes[begin]);
        return Mark(now[at..end], ratio, rise > 0) is { } raised ? now[..at] + raised + now[end..] : null;
    }
}
