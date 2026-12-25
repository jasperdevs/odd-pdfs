using System.Globalization;
using System.Text;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>Looks means that the words are the same, and something else is not: a picture, a line, or a color.</summary>
public enum DifferenceKind { Gone, New, Changed, Looks, PageGone, PageNew }

/// <param name="Page">Counted from 0.</param>
/// <param name="Areas">On the page as it is shown, one for each line of text.</param>
public sealed record DifferencePlace(int Page, IReadOnlyList<RectD> Areas);

/// <summary>One thing that is not the same in both files.</summary>
/// <param name="Before">The text of the old file. Empty when there was none, or when it is no text.</param>
/// <param name="BeforePlaces">Where it is in the old file. More than one when it goes on on the next page.</param>
public sealed record Difference(DifferenceKind Kind, string Before, string After, IReadOnlyList<DifferencePlace> BeforePlaces, IReadOnlyList<DifferencePlace> AfterPlaces);

/// <summary>Two pages that belong together, counted from 0. Null when the other file has none for it.</summary>
public sealed record PagePair(int? Before, int? After);

/// <summary>What is different in two files, in the order of the pages.</summary>
public sealed record Comparison(IReadOnlyList<PagePair> Pages, IReadOnlyList<Difference> Differences);

/// <summary>What is written on a page of changes. The app gives them in its language.</summary>
public sealed record CompareTexts
{
    public string Old { get; init; } = "Old";
    public string New { get; init; } = "New";

    /// <summary>{0} is the name of the file or "Old", and {1} the number of the page.</summary>
    public string Page { get; init; } = "{0}, page {1}";
    public string NoPage { get; init; } = "{0}: no such page";
    public string TextGone { get; init; } = "Gone: {0}";
    public string TextNew { get; init; } = "New: {0}";
    public string TextBefore { get; init; } = "Before: {0}";
    public string TextAfter { get; init; } = "Now: {0}";
    public string Looks { get; init; } = "This looks different.";
    public string PageGone { get; init; } = "This page is gone.";
    public string PageNew { get; init; } = "This page is new.";

    /// <summary>For the outline. Null writes it in English.</summary>
    public Func<int, string>? Count { get; init; }
}

/// <summary>Finds what changed from one file to another, and shows it.</summary>
public static class Compare
{
    // Finding

    /// <summary>
    /// Finds which pages belong together, and what is different on them. The text of both files is compared as a whole, so
    /// a new page or a new paragraph doesn't make everything after it different.
    /// </summary>
    public static Comparison Find(PdfDocument before, PdfDocument after, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        // Before asking for the view, because reading a broken file gives it another one.
        var (oldFields, newFields) = (FieldsOf(before), FieldsOf(after));
        var (a, b) = ComparedText.Read(before.View, after.View, done => progress?.Report(done * 0.4), stop);
        var gaps = MatchText(a, b, stop);
        PairPages(a, b, stop);
        FindMoved(a, b);
        FindAlone(a);
        FindAlone(b);
        progress?.Report(0.45);

        // Each with the place it has in the list of pages.
        var pages = ListPages(a, b);
        var (placeA, placeB) = (new int[a.PageCount], new int[b.PageCount]);
        for (int i = 0; i < pages.Count; i++)
        {
            if (pages[i].Before is { } old)
                placeA[old] = i;
            if (pages[i].After is { } made)
                placeB[made] = i;
        }

        var found = new List<(int Place, Difference Difference)>();
        void Add(Difference difference) => found.Add((difference.AfterPlaces.Count > 0 ? placeB[difference.AfterPlaces[0].Page] : placeA[difference.BeforePlaces[0].Page], difference));
        for (int page = 0; page < a.PageCount; page++)
            if (a.IsAlone[page])
                Add(new Difference(DifferenceKind.PageGone, TextOf(a, page), "", [WholePage(a, page)], []));
        for (int page = 0; page < b.PageCount; page++)
            if (b.IsAlone[page])
                Add(new Difference(DifferenceKind.PageNew, "", TextOf(b, page), [], [WholePage(b, page)]));
        foreach (var (gone, made) in gaps.Concat(EdgeGaps(a, b)))
        {
            List<int> left = [.. gone.Where(word => a.Match[word] < 0 && !a.IsAlone[a.Words[word].Page])], right = [.. made.Where(word => b.Match[word] < 0 && !b.IsAlone[b.Words[word].Page])];
            if (left.Count + right.Count == 0)
                continue;
            string old = a.TextOf(left), now = b.TextOf(right);
            // Some programs put spaces into words, or hyphens at the ends of lines that nobody can tell from others.
            // And a number of a page can be taken for one in only one of the files.
            if (left.Count > 0 && right.Count > 0 && (old == now || Bare(left, a) == Bare(right, b)))
                continue;
            Add(new Difference(left.Count == 0 ? DifferenceKind.New : right.Count == 0 ? DifferenceKind.Gone : DifferenceKind.Changed, old, now, a.PlacesOf(left), b.PlacesOf(right)));
        }

        foreach (var field in FieldChanges(oldFields, newFields, a, b))
            Add(field);

        var looks = new ComparedLooks(a, b);
        for (int i = 0; i < pages.Count; i++)
        {
            stop.ThrowIfCancellationRequested();
            var (old, now) = pages[i];
            List<RectD> left = old is { } one && !a.IsAlone[one] ? looks.Find(true, one) : [], right = now is { } other && !b.IsAlone[other] ? looks.Find(false, other) : [];
            if (left.Count + right.Count > 0)
                Add(new Difference(DifferenceKind.Looks, "", "", left.Count > 0 ? [new DifferencePlace(old!.Value, left)] : [], right.Count > 0 ? [new DifferencePlace(now!.Value, right)] : []));
            progress?.Report(0.45 + 0.55 * (i + 1) / pages.Count);
        }

        return new Comparison(pages, [.. found.OrderBy(one => one.Place).Select(one => one.Difference)]);
    }

    private static string Bare(List<int> words, ComparedText from) => string.Concat(words.Select(word => from.Words[word].Key.Length > 1 ? from.Words[word].Key.TrimEnd('-') : from.Words[word].Key));

    private static string TextOf(ComparedText text, int page) => text.TextOf([.. Enumerable.Range(text.Starts[page], text.Starts[page + 1] - text.Starts[page])]);

    private static DifferencePlace WholePage(ComparedText text, int page)
    {
        var places = text.PlacesOf([.. Enumerable.Range(text.Starts[page], text.Starts[page + 1] - text.Starts[page])]);
        var (width, height) = text.View.GetSize(page);
        return places.Count > 0 ? places[0] : new DifferencePlace(page, [new RectD(0, 0, width, height)]);
    }

    private static Dictionary<string, int> Number(ComparedText a, ComparedText b)
    {
        var numbers = new Dictionary<string, int>();
        foreach (var word in a.Words.Concat(b.Words))
            numbers.TryAdd(word.Key, numbers.Count);
        return numbers;
    }

    /// <summary>Compares the text without headers and footers, as if it were one long page.</summary>
    /// <returns>What is between the words that are the same.</returns>
    private static List<(List<int> Gone, List<int> New)> MatchText(ComparedText a, ComparedText b, CancellationToken stop)
    {
        var numbers = Number(a, b);
        static int[] Body(ComparedText text) => [.. Enumerable.Range(0, text.Words.Length).Where(word => !text.Words[word].IsEdge)];
        int[] one = Body(a), other = Body(b);
        var match = WordDiff.Match([.. one.Select(word => numbers[a.Words[word].Key])], [.. other.Select(word => numbers[b.Words[word].Key])], stop);
        var gaps = Gaps(match, other.Length, place => a.Words[one[place]].Text.Length, (aLow, aHigh, bLow, bHigh) =>
            IsBorder(a, one, aLow) && IsBorder(b, other, bLow) || IsBorder(a, one, aHigh) && IsBorder(b, other, bHigh));
        static bool IsBorder(ComparedText text, int[] body, int place) => place == 0 || place == body.Length || text.Words[body[place - 1]].Page != text.Words[body[place]].Page;
        foreach (var (aLow, aHigh, bLow, bHigh) in gaps)
        {
            Array.Fill(match, -1, aLow, aHigh - aLow);
        }

        for (int i = 0; i < match.Length; i++)
            if (match[i] >= 0)
                (a.Match[one[i]], b.Match[other[match[i]]]) = (other[match[i]], one[i]);
        return [.. gaps.Select(gap => (one[gap.ALow..gap.AHigh].ToList(), other[gap.BLow..gap.BHigh].ToList()))];
    }

    /// <summary>
    /// The parts that are not the same. A short word that two sentences only share by chance, such as "the", would cut one
    /// change into many, so it becomes a part of the change.
    /// </summary>
    /// <param name="isSure">Whether these same words begin or end a page in both files, which is hardly by chance.</param>
    private static List<(int ALow, int AHigh, int BLow, int BHigh)> Gaps(int[] match, int otherLength, Func<int, int> lengthOf, Func<int, int, int, int, bool> isSure)
    {
        const int mostWords = 4;
        var gaps = new List<(int ALow, int AHigh, int BLow, int BHigh)>();
        int atA = 0, atB = 0;
        for (int i = 0; i <= match.Length; i++)
        {
            if (i < match.Length && match[i] < 0)
                continue;
            int there = i < match.Length ? match[i] : otherLength;
            if (i > atA || there > atB)
            {
                var gap = (ALow: atA, AHigh: i, BLow: atB, BHigh: there);
                while (gaps.Count > 0 && gaps[^1] is var last && gap.ALow - last.AHigh <= mostWords)
                {
                    int same = Enumerable.Range(last.AHigh, gap.ALow - last.AHigh).Sum(lengthOf);
                    // Counted in words of usual length, because the other file is only known by its places here.
                    int Size((int ALow, int AHigh, int BLow, int BHigh) part) => Math.Max(part.AHigh - part.ALow, part.BHigh - part.BLow) * 5;
                    if (same > Size(last) || same > Size(gap) || isSure(last.AHigh, gap.ALow, last.BHigh, gap.BLow))
                        break;
                    gaps.RemoveAt(gaps.Count - 1);
                    gap = (last.ALow, gap.AHigh, last.BLow, gap.BHigh);
                }

                gaps.Add(gap);
            }

            (atA, atB) = (i + 1, there + 1);
        }

        return gaps;
    }

    // Pages

    /// <summary>Puts pages beside each other that have the most words in common, and then those between them that look the same.</summary>
    private static void PairPages(ComparedText a, ComparedText b, CancellationToken stop)
    {
        var common = new Dictionary<(int A, int B), int>();
        for (int i = 0; i < a.Words.Length; i++)
            if (a.Match[i] >= 0)
                System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(common, (a.Words[i].Page, b.Words[a.Match[i]].Page), out _)++;
        int Count(ComparedText text, int page) => text.Starts[page + 1] - text.Starts[page];
        var pairs = common.Where(pair => pair.Value >= 0.15 * Math.Min(Count(a, pair.Key.A), Count(b, pair.Key.B))).Select(pair => (pair.Key.A, pair.Key.B, Words: pair.Value)).OrderBy(pair => pair.A).ThenByDescending(pair => pair.B).ToList();

        // The best way through all of them that never goes back. For each page of the new file, the best way that ends before it.
        var best = new int[b.PageCount + 1];
        Array.Fill(best, -1);
        var (sums, from) = (new long[pairs.Count], new int[pairs.Count]);
        for (int i = 0; i < pairs.Count; i++)
        {
            from[i] = -1;
            for (int at = pairs[i].B; at > 0; at -= at & -at)
                if (best[at] >= 0 && (from[i] < 0 || sums[best[at]] > sums[from[i]]))
                    from[i] = best[at];
            sums[i] = pairs[i].Words + (from[i] >= 0 ? sums[from[i]] : 0);
            for (int at = pairs[i].B + 1; at <= b.PageCount; at += at & -at)
                if (best[at] < 0 || sums[i] > sums[best[at]])
                    best[at] = i;
        }

        for (int i = sums.Length == 0 ? -1 : Array.IndexOf(sums, sums.Max()); i >= 0; i = from[i])
            (a.Partner[pairs[i].A], b.Partner[pairs[i].B]) = (pairs[i].B, pairs[i].A);

        // Pages whose text only went to the pages around them stay without a partner. The rest is new, or has no text.
        bool IsOpen(ComparedText text, int page) => text.Partner[page] < 0 && 2 * Enumerable.Range(text.Starts[page], Count(text, page)).Count(word => text.Match[word] >= 0) <= Count(text, page);
        for (int atA = 0, atB = 0; atA <= a.PageCount; atA++)
        {
            if (atA < a.PageCount && a.Partner[atA] < 0)
                continue;
            int startA = atA;
            while (startA > 0 && a.Partner[startA - 1] < 0)
                startA--;
            int endB = atA < a.PageCount ? a.Partner[atA] : b.PageCount;
            PairByLooks(a, b, [.. Enumerable.Range(startA, atA - startA).Where(page => IsOpen(a, page))], [.. Enumerable.Range(atB, endB - atB).Where(page => IsOpen(b, page))], stop);
            // From here on, the ones above have partners too, and are not looked at again.
            atB = endB + 1;
        }
    }

    private static void PairByLooks(ComparedText a, ComparedText b, List<int> one, List<int> other, CancellationToken stop)
    {
        if (one.Count == 0 || other.Count == 0)
            return;
        const int few = 10;
        static int Count(ComparedText text, int page) => text.Starts[page + 1] - text.Starts[page];
        byte[] Tiny(ComparedText text, int page)
        {
            stop.ThrowIfCancellationRequested();
            return Count(text, page) > few ? [] : ComparedLooks.Tiny(text.View, page);
        }

        if (one.Count == other.Count && one.Count == 1 || (long)one.Count * other.Count > 9_000_000)
        {
            for (int i = 0; i < Math.Min(one.Count, other.Count); i++)
                (a.Partner[one[i]], b.Partner[other[i]]) = (other[i], one[i]);
            return;
        }

        var (left, right) = (one.Select(page => Tiny(a, page)).ToList(), other.Select(page => Tiny(b, page)).ToList());
        var sums = new float[one.Count + 1, other.Count + 1];
        var likeness = new float[one.Count, other.Count];
        for (int i = one.Count - 1; i >= 0; i--)
        {
            stop.ThrowIfCancellationRequested();
            for (int k = other.Count - 1; k >= 0; k--)
            {
                // Pages of text look alike from afar, and these have no words in common. For others it is the square, so that
                // one page that is the same counts more than two that are a little alike.
                double alike = Count(a, one[i]) > few || Count(b, other[k]) > few ? 0.2 : ComparedLooks.Likeness(left[i], right[k]);
                likeness[i, k] = (float)(alike * alike);
                sums[i, k] = Math.Max(likeness[i, k] + sums[i + 1, k + 1], Math.Max(sums[i + 1, k], sums[i, k + 1]));
            }
        }

        for (int i = 0, k = 0; i < one.Count && k < other.Count;)
        {
            if (sums[i, k] == likeness[i, k] + sums[i + 1, k + 1])
            {
                (a.Partner[one[i]], b.Partner[other[k]]) = (other[k], one[i]);
                (i, k) = (i + 1, k + 1);
            }
            else if (sums[i, k] == sums[i + 1, k])
                i++;
            else
                k++;
        }
    }

    /// <summary>
    /// Programs write the parts of a page in any order. A word that is at the same place on both pages is the same one,
    /// also when it comes at another time.
    /// </summary>
    private static void FindMoved(ComparedText a, ComparedText b)
    {
        const double near = 3;
        for (int page = 0; page < a.PageCount; page++)
        {
            if (a.Partner[page] is not (>= 0 and var partner))
                continue;
            var open = Enumerable.Range(b.Starts[partner], b.Starts[partner + 1] - b.Starts[partner]).Where(word => b.Match[word] < 0 && !b.Words[word].IsEdge).ToLookup(word => b.Words[word].Key);
            if (open.Count == 0)
                continue;
            var found = new Dictionary<int, int>();
            for (int i = a.Starts[page]; i < a.Starts[page + 1]; i++)
            {
                if (a.Match[i] >= 0 || a.Words[i].IsEdge)
                    continue;
                PointD here = a.Words[i].Area.Middle;
                foreach (int word in open[a.Words[i].Key])
                    if (b.Words[word].Area.Middle is var there && Math.Abs(here.X - there.X) <= near && Math.Abs(here.Y - there.Y) <= near)
                        found[i] = word;
            }

            // One "and" in quite different text can be at the same place by chance. So the word before or after it has to be
            // the same too, or it stands alone.
            bool IsKnown(ComparedText text, int word, int first, int end) => word < first || word >= end || text.Match[word] >= 0;
            var sure = found.Where(pair => found.GetValueOrDefault(pair.Key - 1, -1) == pair.Value - 1 || found.GetValueOrDefault(pair.Key + 1, -1) == pair.Value + 1
                || IsKnown(a, pair.Key - 1, a.Starts[page], a.Starts[page + 1]) && IsKnown(a, pair.Key + 1, a.Starts[page], a.Starts[page + 1])).ToList();
            foreach (var (word, same) in sure)
                (a.Match[word], b.Match[same]) = (same, word);
        }
    }

    /// <summary>Pages without a partner whose words are nowhere else.</summary>
    private static void FindAlone(ComparedText text)
    {
        for (int page = 0; page < text.PageCount; page++)
        {
            var words = Enumerable.Range(text.Starts[page], text.Starts[page + 1] - text.Starts[page]).Where(word => !text.Words[word].IsEdge).ToList();
            text.IsAlone[page] = text.Partner[page] < 0 && words.Count(word => text.Match[word] >= 0) <= words.Count * 0.2;
        }
    }

    private static List<PagePair> ListPages(ComparedText a, ComparedText b)
    {
        var pages = new List<PagePair>();
        int atB = 0;
        for (int page = 0; page < a.PageCount; page++)
        {
            if (a.Partner[page] is >= 0 and var partner)
            {
                for (; atB < partner; atB++)
                    pages.Add(new PagePair(null, atB));
                pages.Add(new PagePair(page, atB++));
            }
            else
                pages.Add(new PagePair(page, null));
        }

        for (; atB < b.PageCount; atB++)
            pages.Add(new PagePair(null, atB));
        return pages;
    }

    /// <summary>Headers and footers, which are only compared with those of the page beside it.</summary>
    private static IEnumerable<(List<int> Gone, List<int> New)> EdgeGaps(ComparedText a, ComparedText b)
    {
        var numbers = Number(a, b);
        static int[] Edge(ComparedText text, int page) => [.. Enumerable.Range(text.Starts[page], text.Starts[page + 1] - text.Starts[page]).Where(word => text.Words[word].IsEdge)];
        for (int page = 0; page < a.PageCount; page++)
        {
            if (a.Partner[page] is not (>= 0 and var partner))
                continue;
            int[] one = Edge(a, page), other = Edge(b, partner);
            var match = WordDiff.Match([.. one.Select(word => numbers[a.Words[word].Key])], [.. other.Select(word => numbers[b.Words[word].Key])]);
            for (int i = 0; i < match.Length; i++)
                if (match[i] >= 0)
                    (a.Match[one[i]], b.Match[other[match[i]]]) = (other[match[i]], one[i]);
            foreach (var (aLow, aHigh, bLow, bHigh) in Gaps(match, other.Length, _ => 1000, (_, _, _, _) => false))
                yield return ([.. one[aLow..aHigh]], [.. other[bLow..bHigh]]);
        }
    }

    // Forms

    private static IReadOnlyList<FieldPlace> FieldsOf(PdfDocument document)
    {
        try
        {
            return document.GetFields();
        }
        catch (PdfFormatException)
        {
            return []; // Too broken to change, but not to look at.
        }
    }

    /// <summary>What is filled in is not in the text of a page.</summary>
    private static IEnumerable<Difference> FieldChanges(IReadOnlyList<FieldPlace> before, IReadOnlyList<FieldPlace> after, ComparedText a, ComparedText b)
    {
        static string ValueOf(FieldPlace field) => field.Kind switch
        {
            _ when field.IsPassword => "",
            FieldKind.CheckBox or FieldKind.Radio => field.IsOn ? $"{field.Name}: {field.On}" : "",
            FieldKind.Button or FieldKind.Signature => "",
            _ => string.Join('\n', field.Value.Split('\n').Select(one => field.Options.FirstOrDefault(option => option.Value == one).Shown is { Length: > 0 } shown ? shown : one))
        };
        static void Know(ComparedText text, FieldPlace field)
        {
            if (!text.Known.TryGetValue(field.Page, out var areas))
                text.Known[field.Page] = areas = [];
            areas.Add(field.Area);
        }

        var waiting = after.GroupBy(field => field.Name).ToDictionary(group => group.Key, group => new Queue<FieldPlace>(group));
        foreach (var old in before)
        {
            if (waiting.GetValueOrDefault(old.Name)?.TryDequeue(out var now) != true || now is null || ValueOf(old) is var one && ValueOf(now) is var other && one == other)
                continue;
            Know(a, old);
            Know(b, now);
            yield return new Difference(one.Length == 0 ? DifferenceKind.New : other.Length == 0 ? DifferenceKind.Gone : DifferenceKind.Changed, one, other,
                one.Length > 0 ? [new DifferencePlace(old.Page, [old.Area])] : [], other.Length > 0 ? [new DifferencePlace(now.Page, [now.Area])] : []);
        }
    }

    // Showing

    private static readonly Ink Red = new(255, 170, 170), Green = new(160, 232, 160), Amber = new(255, 210, 110);

    /// <summary>
    /// Makes a new document with the pages side by side, the old one on the left and the new one on the right. Every change
    /// is a highlight with its text in it, so the list of notes is the list of changes.
    /// </summary>
    /// <param name="onlyChanged">Leaves out pages where nothing changed.</param>
    public static PdfDocument Show(PdfDocument before, PdfDocument after, Comparison comparison, string beforeName = "", string afterName = "", bool onlyChanged = false, CompareTexts? texts = null, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        texts ??= new CompareTexts();
        var (oldFile, newFile) = (before.Copy(), after.Copy());
        var (oldPlaces, newPlaces) = (PlacesByPage(comparison, true), PlacesByPage(comparison, false));
        var pairs = comparison.Pages.Where(pair => !onlyChanged || pair.Before is { } old && oldPlaces.Contains(old) || pair.After is { } now && newPlaces.Contains(now)).ToList();
        if (pairs.Count == 0)
            pairs = [.. comparison.Pages.Take(1)];
        var oldShapes = pairs.Where(pair => pair.Before is not null).ToDictionary(pair => pair.Before!.Value, pair => before.View.GetShape(pair.Before!.Value));
        var newShapes = pairs.Where(pair => pair.After is not null).ToDictionary(pair => pair.After!.Value, pair => after.View.GetShape(pair.After!.Value));

        return PdfDocument.Create((edit, sheets) =>
        {
            const double margin = 18, label = 22;
            var olds = Sheets.AsPictures(edit, oldFile, oldShapes, done => progress?.Report(done * 0.45), stop);
            var news = Sheets.AsPictures(edit, newFile, newShapes, done => progress?.Report(0.45 + done * 0.45), stop);
            Sheets.ForgetTheRest(edit);
            var font = edit.Add(StandardFont.Helvetica());
            var chapters = new List<(string Title, PdfRef Sheet)>();
            foreach (var (old, now) in pairs)
            {
                stop.ThrowIfCancellationRequested();
                PageShape? left = old is { } one ? oldShapes[one] : null, right = now is { } other ? newShapes[other] : null;
                double leftWidth = (left ?? right)!.Width, rightWidth = (right ?? left)!.Width, tall = Math.Max(left?.Height ?? 0, right?.Height ?? 0);
                double width = leftWidth + rightWidth + margin * 3, height = tall + margin + label;
                var content = new StringBuilder();
                var names = new PdfDict();
                Half(margin, left, leftWidth, old is { } a ? olds[a].Reference : null, "Old", texts.Old, beforeName, old);
                Half(margin * 2 + leftWidth, right, rightWidth, now is { } b ? news[b].Reference : null, "New", texts.New, afterName, now);
                var sheet = Sheets.AddSheet(edit, width, height, content.ToString(), new PdfDict { ["XObject"] = names, ["Font"] = new PdfDict { ["Helv"] = font } },
                    (now is { } c ? news[c].Group : null) ?? (old is { } d ? olds[d].Group : null));
                sheets.Add(sheet);

                var shape = new PageShape(width, height, 0, 0, 0);
                // The left page and the right one of the same change after each other, as in the list of notes.
                var here = (old is { } e ? oldPlaces[e].Select(place => (place.Index, IsOld: true, place.Difference, place.Areas)) : []).Concat(now is { } f ? newPlaces[f].Select(place => (place.Index, IsOld: false, place.Difference, place.Areas)) : []).OrderBy(place => place.Index).ToList();
                foreach (var (_, isOld, difference, areas) in here)
                {
                    var page = (isOld ? left : right)!;
                    double x = isOld ? margin : margin * 2 + leftWidth;
                    var lines = areas.Select(area => area.Intersect(new RectD(0, 0, page.Width, page.Height))).Where(area => !area.IsEmpty).Select(area => new RectD(area.Left + x, area.Top + label, area.Right + x, area.Bottom + label)).ToList();
                    if (lines.Count > 0)
                        Notes.Mark(edit, sheet, shape, NoteKind.Highlight, lines, difference.Kind == DifferenceKind.Looks ? Amber : isOld ? Red : Green, TextOf(difference, isOld, texts));
                }

                if (here.Count > 0)
                    chapters.Add((now is { } g ? Named(texts.Page, texts.New, g + 1) : Named(texts.Page, texts.Old, old!.Value + 1), sheet));

                void Half(double x, PageShape? page, double room, PdfRef? picture, string name, string which, string file, int? number)
                {
                    string said = number is { } known ? Named(texts.Page, file.Length > 0 ? $"{which}: {file}" : which, known + 1) : Named(texts.NoPage, which, 0);
                    Label(content, said, number is { } plain ? Named(texts.Page, which, plain + 1) : which, x, height - label + 7, room);
                    if (page is null || picture is not { } reference)
                        return;
                    names[name] = reference;
                    double bottom = height - label - page.Height;
                    content.Append($"q 1 0 0 1 {N(x)} {N(bottom)} cm /{name} Do Q\nq 0.75 G 0.5 w {N(x)} {N(bottom)} {N(page.Width)} {N(page.Height)} re S Q\n");
                }
            }

            int count = comparison.Differences.Count;
            AddOutline(edit, texts.Count?.Invoke(count) ?? (count == 0 ? "No changes" : count == 1 ? "1 change" : $"{count} changes"), sheets[0], chapters);
            progress?.Report(1);
        }, lockedLike: after.Lock is null && before.Lock is not null ? before : after);
    }

    private static string N(double value) => PdfWriter.Format(value);
    private static string Named(string text, string name, int page) => text.Replace("{1}", page.ToString(CultureInfo.InvariantCulture)).Replace("{0}", name);

    private static ILookup<int, (int Index, Difference Difference, IReadOnlyList<RectD> Areas)> PlacesByPage(Comparison comparison, bool isOld) => comparison.Differences
        .SelectMany((difference, index) => (isOld ? difference.BeforePlaces : difference.AfterPlaces).Select(place => (place.Page, Place: (index, difference, place.Areas)))).ToLookup(place => place.Page, place => place.Place);

    private static string TextOf(Difference difference, bool isOld, CompareTexts texts) => difference.Kind switch
    {
        DifferenceKind.Looks => texts.Looks,
        DifferenceKind.PageGone => texts.PageGone,
        DifferenceKind.PageNew => texts.PageNew,
        DifferenceKind.Changed => isOld ? texts.TextBefore.Replace("{0}", difference.Before) : texts.TextAfter.Replace("{0}", difference.After),
        _ => isOld ? texts.TextGone.Replace("{0}", difference.Before) : texts.TextNew.Replace("{0}", difference.After)
    };

    /// <param name="otherwise">Without the name of the file, when nobody here can write that.</param>
    private static void Label(StringBuilder content, string text, string otherwise, double x, double y, double room)
    {
        const double size = 9;
        bool isSimple = StandardFont.CanWrite(text);
        if (!isSimple && Fields.Shaper is null)
            (text, isSimple) = (otherwise, StandardFont.CanWrite(otherwise));
        double Measure(string piece) => isSimple ? StandardFont.Width(piece) * size : Fields.Shaper?.Measure(piece, size) ?? 0;
        // A long name loses its middle, because the number of the page is at the end.
        if (Measure(text) > room)
        {
            int cut = text.Length / 2, gone = 1;
            string shorter = text;
            while (gone < text.Length && Measure(shorter = text[..Math.Max(0, cut - gone / 2)] + "\u2026" + text[Math.Min(text.Length, cut + (gone + 1) / 2)..]) > room)
                gone++;
            text = shorter;
        }

        if (isSimple)
            content.Append($"BT 0.35 g /Helv {N(size)} Tf {N(x)} {N(y)} Td {Fields.Literal(StandardFont.Encode(text))} Tj ET\n");
        else if (Fields.Shaper?.Outline(text, size) is { } path)
            content.Append($"q 0.35 g 1 0 0 1 {N(x)} {N(y)} cm {path} f Q\n");
    }

    /// <summary>How many changes there are, and below that the pages that have some.</summary>
    private static void AddOutline(PdfFile.Edit edit, string title, PdfRef first, List<(string Title, PdfRef Sheet)> chapters)
    {
        PdfRef root = edit.Add(null), all = edit.Add(null);
        PdfDict Item(string name, PdfRef parent, PdfRef sheet) => new() { ["Title"] = PdfString.Text(name), ["Parent"] = parent, ["Dest"] = PdfArray.Of(sheet, new PdfName("Fit")) };
        var top = Item(title, root, first);
        var items = chapters.Select(chapter => edit.Add(Item(chapter.Title, all, chapter.Sheet))).ToList();
        for (int i = 0; i < items.Count; i++)
        {
            if (i > 0)
                edit.Dict(items[i])!["Prev"] = items[i - 1];
            if (i < items.Count - 1)
                edit.Dict(items[i])!["Next"] = items[i + 1];
        }

        if (items.Count > 0)
            (top["First"], top["Last"], top["Count"]) = (items[0], items[^1], (long)items.Count);
        edit.Set(all, top);
        edit.Set(root, new PdfDict { ["Type"] = new PdfName("Outlines"), ["First"] = all, ["Last"] = all, ["Count"] = (long)items.Count + 1 });
        edit.Catalog["Outlines"] = root;
        // So that the list is there when the file is opened elsewhere.
        edit.Catalog["PageMode"] = new PdfName("UseOutlines");
    }
}
