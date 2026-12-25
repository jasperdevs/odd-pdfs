using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>A word of one of two files that are compared.</summary>
/// <param name="Key">What has to be the same. In a header, the number of the page is only a sign here.</param>
/// <param name="Text">As it is read.</param>
/// <param name="More">The second half of a word that goes on in the next line, or the other letters of one that is slanted.</param>
/// <param name="HasSpace">Whether there is a space before it. Chinese and Japanese have none.</param>
internal record struct ComparedWord(string Key, string Text, int Page, RectD Area, RectD[]? More, bool HasSpace, bool IsBroken, bool IsEdge)
{
    public readonly IEnumerable<RectD> Areas => More is null ? [Area] : More.Prepend(Area);

    /// <summary>Everything that its letters can reach. The areas of slanted ones are only their middle, so that they don't lie over each other.</summary>
    public readonly IEnumerable<RectD> Reach => More is null || IsBroken ? Areas : Areas.Select(area => area.Grow(0.9 * Math.Min(area.Width, area.Height)));
}

/// <summary>The words of one of two files that are compared, and what became of each.</summary>
internal sealed partial class ComparedText
{
    public required PdfView View { get; init; }
    public required ComparedWord[] Words { get; init; }

    /// <summary>Where the words of each page begin, and the end of all as the last one.</summary>
    public required int[] Starts { get; init; }

    /// <summary>For each word the same one in the other file, or -1.</summary>
    public int[] Match { get; private set; } = [];

    /// <summary>For each page the one of the other file beside it, or -1.</summary>
    public int[] Partner { get; private set; } = [];

    /// <summary>Pages that the other file doesn't have at all.</summary>
    public bool[] IsAlone { get; private set; } = [];
    public int PageCount => Starts.Length - 1;

    /// <summary>Places that are reported already, such as fields with another value.</summary>
    public Dictionary<int, List<RectD>> Known { get; } = [];

    [GeneratedRegex("[0-9]+")]
    private static partial Regex Digits();

    /// <summary>Reads both, and finds out what only looks different: words cut by the end of a line, and numbers of pages.</summary>
    public static (ComparedText A, ComparedText B) Read(PdfView a, PdfView b, Action<double> progress, CancellationToken stop)
    {
        int done = 0, all = a.PageCount + b.PageCount;
        // Most words come again and again, and in both files.
        var pool = new Dictionary<string, string>();
        ComparedText Of(PdfView view)
        {
            var words = new List<ComparedWord>();
            var starts = new int[view.PageCount + 1];
            for (int page = 0; page < view.PageCount; page++)
            {
                stop.ThrowIfCancellationRequested();
                AddPage(words, view.GetText(page), page, pool);
                starts[page + 1] = words.Count;
                progress((double)++done / all);
            }

            return new ComparedText { View = view, Words = [.. words], Starts = starts, Match = Minus(words.Count), Partner = Minus(view.PageCount), IsAlone = new bool[view.PageCount] };
        }

        var (one, other) = (Of(a), Of(b));
        Join(one, other);
        FindEdges(one, other);
        return (one, other);
    }

    private static int[] Minus(int count)
    {
        var list = new int[count];
        Array.Fill(list, -1);
        return list;
    }

    // Words

    private static void AddPage(List<ComparedWord> words, PageText text, int page, Dictionary<string, string> pool)
    {
        bool isOpen = false;
        int first = words.Count;
        foreach (var (start, length, area) in text.WordPlaces())
        {
            string word = Plain(text.Text.Substring(start, length));
            if (word.Length == 0)
                continue;
            // The other half of a word from the line before.
            if (isOpen && char.IsLower(word[0]) && area.Top > words[^1].Area.Middle.Y)
            {
                var half = words[^1];
                string whole = half.Text + word;
                words[^1] = half with { Key = whole, Text = whole, More = [area], IsBroken = true };
                isOpen = false;
                continue;
            }

            isOpen = word.Length > 1 && word[^1] == '-' && char.IsLetter(word[^2]);
            if (IsSlanted(text, start, length, area))
            {
                // The area around all of it would be most of the page, for a watermark.
                var letters = text.Areas[start..(start + length)].Where(letter => !letter.IsEmpty).Select(letter => letter.Grow(-0.3 * Math.Min(letter.Width, letter.Height))).ToArray();
                words.Add(new ComparedWord(word, word, page, letters[0], letters[1..], true, false, false));
                isOpen = false;
                continue;
            }

            int at = 0, from = words.Count;
            foreach (int end in Ends(word))
            {
                string part = word[at..end];
                if (!pool.TryGetValue(part, out var known))
                    pool[part] = known = part;
                bool follows = words.Count > first && (words.Count > from || IsWithoutSpaces(part[0]) && IsWithoutSpaces(words[^1].Text[^1]));
                words.Add(new ComparedWord(known, known, page, end - at == word.Length ? area : AreaOf(text, start, length, word.Length, at, end), null, !follows, false, false));
                at = end;
            }
        }
    }

    /// <summary>Whether the letters go up or down along the word, so that they fill only a small part of the area around it.</summary>
    private static bool IsSlanted(PageText text, int start, int length, RectD area) =>
        length > 2 && area.Height > text.Areas[start].Height * 1.6 && text.Areas.AsSpan(start, length) is var letters && Math.Abs(letters[^1].Middle.Y - letters[0].Middle.Y) > Math.Max(letters[0].Height, letters[^1].Height) * 0.6 && Math.Abs(letters[^1].Middle.X - letters[0].Middle.X) > Math.Max(letters[0].Width, letters[^1].Width) * 0.6;

    /// <summary>The place of a part of a word. When letters were taken together, it is a good guess.</summary>
    private static RectD AreaOf(PageText text, int start, int length, int letters, int from, int to)
    {
        int first = start + from * length / letters, last = Math.Max(first + 1, start + to * length / letters);
        return text.Areas[first..last].Where(area => !area.IsEmpty).DefaultIfEmpty(text.Areas[start]).Aggregate((one, other) => one.Union(other));
    }

    /// <summary>Letters that are one sign in some fonts, and signs that nobody sees.</summary>
    private static string Plain(string word)
    {
        if (word.All(letter => letter < '\u00AD'))
            return word;
        var plain = new StringBuilder(word.Length);
        for (int i = 0; i < word.Length; i++)
        {
            char letter = word[i];
            // This hyphen only shows at the end of a line.
            if (letter == '\u00AD' && i < word.Length - 1 || letter is '\u200B' or '\u200C' or '\u200D' or '\uFEFF')
                continue;
            plain.Append(letter switch
            {
                '\u00AD' or '\u2010' or '\u2011' => "-", '\uFB00' => "ff", '\uFB01' => "fi", '\uFB02' => "fl", '\uFB03' => "ffi", '\uFB04' => "ffl", '\uFB05' or '\uFB06' => "st", _ => letter.ToString()
            });
        }

        try
        {
            return plain.ToString().Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return plain.ToString(); // Half of a letter, from a broken font.
        }
    }

    /// <summary>Scripts that have no spaces. There every letter counts as a word, or a whole line would be one.</summary>
    private static bool IsWithoutSpaces(char letter) => letter is >= '\u0E00' and <= '\u0EFF' or >= '\u1000' and <= '\u109F' or >= '\u1780' and <= '\u17FF' or >= '\u2E80' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF' or >= '\uFF00' and <= '\uFFEF';

    private static IEnumerable<int> Ends(string word)
    {
        for (int i = 1; i < word.Length; i++)
            if ((IsWithoutSpaces(word[i]) || IsWithoutSpaces(word[i - 1])) && CharUnicodeInfo.GetUnicodeCategory(word[i]) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.Surrogate))
                yield return i;
        yield return word.Length;
    }

    /// <summary>A hyphen at the end of a line belongs to the word, or only to the line. The words in the middle of a line know.</summary>
    private static void Join(ComparedText a, ComparedText b)
    {
        static string Bare(string word) => word.Trim([.. ".,;:!?()[]\"'\u201C\u201D\u2018\u2019"]);
        var known = a.Words.Concat(b.Words).Where(word => !word.IsBroken && word.Text.Contains('-')).Select(word => Bare(word.Text)).ToHashSet();
        foreach (var text in (ComparedText[])[a, b])
            for (int i = 0; i < text.Words.Length; i++)
                if (text.Words[i] is { IsBroken: true } word && !known.Contains(Bare(word.Text)))
                {
                    int half = word.Text.LastIndexOf('-');
                    string whole = word.Text.Remove(half, 1);
                    text.Words[i] = word with { Key = whole, Text = whole };
                }
    }

    // Headers and footers

    /// <summary>
    /// Lines that come again at the edge of the pages. When a page is added, the text flows on around them, and every
    /// number of a page after it is another one. That is no change that anybody wants to read about.
    /// </summary>
    private static void FindEdges(ComparedText a, ComparedText b)
    {
        const double edge = 0.12;
        var lines = new Dictionary<string, List<(ComparedText Text, int Page, int Start, int End)>>();
        foreach (var text in (ComparedText[])[a, b])
        {
            for (int page = 0; page < text.PageCount; page++)
            {
                double height = text.View.GetSize(page).Height;
                for (int start = text.Starts[page], end; start < text.Starts[page + 1]; start = end)
                {
                    var line = text.Words[start].Area;
                    for (end = start + 1; end < text.Starts[page + 1] && text.Words[end].Area.Middle.Y is var y && y > line.Top && y < line.Bottom; end++) { }
                    bool isTop = line.Middle.Y < height * edge;
                    if (!isTop && line.Middle.Y < height * (1 - edge) || end - start > 40)
                        continue;
                    string key = (isTop ? "top " : "bottom ") + Digits().Replace(string.Join(' ', text.Words[start..end].Select(word => word.Text)), "#");
                    if (!lines.TryGetValue(key, out var list))
                        lines[key] = list = [];
                    list.Add((text, page, start, end));
                }
            }
        }

        var found = new List<(ComparedText Text, int Page, int Start, int End)>();
        foreach (var list in lines.Values.Where(list => list.Count > 2))
        {
            var pages = list.Select(line => (line.Text, line.Page)).ToHashSet();
            // On the page before or after it too, or on every second one, as in a book.
            var again = pages.Where(place => new[] { -2, -1, 1, 2 }.Any(step => pages.Contains((place.Text, place.Page + step)))).ToHashSet();
            if (again.Count > 2)
                found.AddRange(list.Where(line => again.Contains((line.Text, line.Page))));
        }

        foreach (var group in found.GroupBy(line => line.Text))
        {
            var text = group.Key;
            var numbers = group.SelectMany(line => text.Words[line.Start..line.End].SelectMany(word => Digits().Matches(word.Text)).Select(match => (line.Page, Number: Read(match.Value)))).ToList();
            // How much more than its place in the file the number of a page is.
            var shift = numbers.CountBy(number => number.Number - number.Page).OrderByDescending(count => count.Value).FirstOrDefault();
            var totals = new[] { text.PageCount, text.PageCount - 1 + shift.Key }.Where(total => numbers.Count(number => number.Number == total) > 1).ToHashSet();
            foreach (var (_, page, start, end) in group)
            {
                bool hasNumber = false;
                for (int i = start; i < end; i++)
                {
                    string key = Digits().Replace(text.Words[i].Text, match =>
                    {
                        int number = Read(match.Value);
                        bool isPage = shift.Value > 1 && number == page + shift.Key;
                        if (isPage && !(hasNumber && totals.Contains(number)))
                        {
                            hasNumber = true;
                            return "\u0001";
                        }

                        return totals.Contains(number) ? "\u0002" : match.Value;
                    });
                    text.Words[i] = text.Words[i] with { Key = key, IsEdge = true };
                }
            }
        }

        static int Read(string digits) => int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : int.MinValue / 2;
    }

    // What is found

    /// <summary>These words as somebody would write them down.</summary>
    public string TextOf(IReadOnlyList<int> words)
    {
        var text = new StringBuilder();
        foreach (int word in words)
        {
            if (text.Length > 0 && Words[word].HasSpace)
                text.Append(' ');
            text.Append(Words[word].Text);
        }

        return text.ToString();
    }

    /// <summary>Where these words are: for each page one area for each line.</summary>
    public IReadOnlyList<DifferencePlace> PlacesOf(IReadOnlyList<int> words)
    {
        var places = new List<DifferencePlace>();
        foreach (var page in words.GroupBy(word => Words[word].Page))
        {
            var areas = new List<RectD>();
            int before = -2;
            foreach (int word in page)
            {
                var area = Words[word].Area;
                if (before == word - 1 && Words[before].More is null && Words[word].More is null && area.Middle.Y > areas[^1].Top && area.Middle.Y < areas[^1].Bottom)
                    areas[^1] = areas[^1].Union(area);
                else
                    areas.Add(area);
                areas.AddRange(Words[word].More ?? []);
                before = word;
            }

            places.Add(new DifferencePlace(page.Key, areas));
        }

        return places;
    }
}
