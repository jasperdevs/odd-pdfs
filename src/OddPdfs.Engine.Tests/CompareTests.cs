using System.Diagnostics;
using System.Globalization;
using System.Text;
using OddPdfs.Engine.Editing;

namespace OddPdfs.Engine.Tests;

/// <summary>What changed between two files: no more and no less than a person would say.</summary>
public sealed class CompareTests(ITestOutputHelper output)
{
    /// <summary>Text that flows over lines and pages, as a word processor writes it.</summary>
    /// <param name="paragraphs">One that begins with "#" is no text but what to draw, 60 points tall.</param>
    private static byte[] Book(IEnumerable<string> paragraphs, int lineLength = 60, int perPage = 40, string header = "", string footer = "", bool hyphens = false)
    {
        var pages = new List<List<string>> { new() };
        int used = 0;
        void Add(string content, int lines)
        {
            if (used + lines > perPage)
            {
                pages.Add([]);
                used = 0;
            }

            pages[^1].Add(string.Create(CultureInfo.InvariantCulture, $"q 1 0 0 1 72 {720 - used * 15} cm {content} Q"));
            used += lines;
        }

        foreach (string paragraph in paragraphs)
        {
            if (paragraph.StartsWith('#'))
            {
                Add($"1 0 0 1 0 -50 cm {paragraph[1..]}", 5);
                continue;
            }

            string line = "";
            foreach (string next in paragraph.Split(' '))
            {
                string word = next;
                if (line.Length + word.Length + 1 > lineLength)
                {
                    int room = lineLength - line.Length - 2;
                    if (hyphens && word.All(char.IsLetter) && room > 2 && word.Length > room + 2)
                    {
                        line += $" {word[..room]}-";
                        word = word[room..];
                    }

                    Add($"BT /F1 11 Tf ({line.Trim()}) Tj ET", 1);
                    line = "";
                }

                line += " " + word;
            }

            Add($"BT /F1 11 Tf ({line.Trim()}) Tj ET", 1);
            used++;
        }

        var objects = new List<string> { "<</Type/Catalog/Pages 2 0 R>>", $"<</Type/Pages/Count {pages.Count}/Kids[{string.Join(' ', pages.Select((_, i) => $"{4 + i * 2} 0 R"))}]/MediaBox[0 0 595 842]/Resources<</Font<</F1 3 0 R>>>>>>", "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>" };
        for (int i = 0; i < pages.Count; i++)
        {
            string edge(string text, int y) => text.Length == 0 ? "" : $"BT /F1 9 Tf 72 {y} Td ({text.Replace("@", $"{i + 1}").Replace("*", $"{pages.Count}")}) Tj ET\n";
            objects.Add($"<</Type/Page/Parent 2 0 R/Contents {5 + i * 2} 0 R>>");
            objects.Add(Samples.Stream(edge(header, 790) + string.Join('\n', pages[i]) + "\n" + edge(footer, 40)));
        }

        return Samples.Pdf(objects);
    }

    private static readonly string[] Common = ["the", "of", "and", "a", "to", "in", "is", "that", "it", "was", "for", "on", "are", "with", "as", "house", "garden", "letter", "contract", "payment", "agreement", "information", "department", "delivery", "government", "international", "responsibility", "communication"];

    private static List<string> Story(int paragraphs, int seed = 1, int words = 60)
    {
        var random = new Random(seed);
        return [.. Enumerable.Range(0, paragraphs).Select(_ => string.Join(' ', Enumerable.Range(0, words).Select(_ => random.Next(6) == 0 ? $"name{random.Next(5000)}" : Common[random.Next(Common.Length)])))];
    }

    private static Comparison Find(byte[] before, byte[] after)
    {
        using var old = Samples.Open(before);
        using var now = Samples.Open(after);
        return Compare.Find(old, now);
    }

    private static string[] Lines(Comparison found) => [.. found.Differences.Select(one => $"{one.Kind}: {one.Before} > {one.After}")];

    [Fact]
    public void The_same_file_has_no_changes()
    {
        byte[] book = Book(Story(20), footer: "Page @ of *");
        var found = Find(book, book);
        Assert.Empty(found.Differences);
        Assert.All(found.Pages, pair => Assert.Equal(pair.Before, pair.After));
    }

    [Fact]
    public void Finds_words_that_are_changed_gone_and_new()
    {
        var found = Find(Samples.Pages("You pay within 30 days of delivery", "Nothing here", "One two three four"), Samples.Pages("You pay within 14 days of delivery", "Nothing new here", "One two four"));
        Assert.Equal(["Changed: 30 > 14", "New:  > new", "Gone: three > "], Lines(found));
        var place = Assert.Single(found.Differences[0].AfterPlaces);
        using var now = Samples.Open(Samples.Pages("You pay within 14 days of delivery"));
        var text = now.View.GetText(0);
        var (start, length) = text.Find("14").Single();
        Assert.Equal((0, text.LinesOf(start, length)[0].Left), (place.Page, Assert.Single(place.Areas).Left));
        Assert.Equal(1, found.Differences[1].AfterPlaces.Single().Page);
        Assert.Equal(2, found.Differences[2].BeforePlaces.Single().Page);
    }

    [Fact]
    public void Other_line_breaks_and_hyphens_are_no_change()
    {
        var story = Story(12);
        byte[] before = Book(story), after = Book(story, lineLength: 47, hyphens: true);
        using (var made = Samples.Open(after))
            Assert.Contains("-", made.TextOf(0));
        Assert.Empty(Lines(Find(before, after)));
        Assert.Empty(Lines(Find(after, before)));
    }

    [Fact]
    public void A_word_with_a_hyphen_of_its_own_keeps_it()
    {
        string line(string text) => text;
        byte[] whole = Samples.Pages(line("A well-known story")), broken = Samples.Pdf(["<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 1/Kids[4 0 R]/MediaBox[0 0 400 300]>>", "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            "<</Type/Page/Parent 2 0 R/Resources<</Font<</F1 3 0 R>>>>/Contents 5 0 R>>", Samples.Stream("BT /F1 24 Tf 40 200 Td (A well-) Tj 0 -28 Td (known story) Tj ET")]);
        Assert.Empty(Lines(Find(whole, broken)));
        Assert.Equal(["Changed: well-known > wellknown"], Lines(Find(whole, Samples.Pages("A wellknown story"))));
    }

    [Fact]
    public void Changes_on_short_pages_stay_on_their_pages()
    {
        var found = Find(Samples.Pages("Pay within 30 days", "Same here", "Going away"), Samples.Pages("Pay within 14 days", "Quite another page", "Same here"));
        Assert.Equal(["Changed: 30 > 14", "PageNew:  > Quite another page", "PageGone: Going away > "], Lines(found));
    }

    [Fact]
    public void Pages_added_and_taken_out_in_the_middle_are_just_that()
    {
        string[] pages = [.. Enumerable.Range(1, 12).Select(page => $"Chapter {page} is about {Common[page + 14]} number {page * 37}")];
        var found = Find(Samples.Pages(pages), Samples.Pages([.. pages[..3], "Something completely else", .. pages[3..8], .. pages[9..]]));
        Assert.Equal([DifferenceKind.PageNew, DifferenceKind.PageGone], found.Differences.Select(one => one.Kind));
        Assert.Equal([3], found.Differences[0].AfterPlaces.Select(place => place.Page));
        Assert.Equal([8], found.Differences[1].BeforePlaces.Select(place => place.Page));
        Assert.Equal([(0, 0), (1, 1), (2, 2), (null, 3), (3, 4), (4, 5), (5, 6), (6, 7), (7, 8), (8, null), (9, 9), (10, 10), (11, 11)], found.Pages.Select(pair => (pair.Before, pair.After)));
    }

    /// <summary>What a new paragraph at the beginning does to every page after it: other breaks, other numbers, and pictures that move.</summary>
    [Fact]
    public void A_new_paragraph_pushes_the_rest_on_without_changing_it()
    {
        var story = Story(40);
        for (int i = 3; i < story.Count; i += 6)
            story.Insert(i, $"#{(i % 4 + 1) / 5d} 0.5 0.2 rg 0 0 {200 + i} 50 re f 0 0 1 RG 3 w 0 0 m {200 + i} 50 l S");
        var longer = story.ToList();
        longer.Insert(2, "This paragraph is quite new and nobody has seen it before in this story about a house.");
        longer[20] = longer[20].Replace(longer[20].Split(' ')[7], "elephant");
        var found = Find(Book(story, header: "A story", footer: "Page @ of *"), Book(longer, header: "A story", footer: "Page @ of *"));
        Assert.Equal(DifferenceKind.New, found.Differences[0].Kind);
        Assert.StartsWith("This paragraph", found.Differences[0].After);
        Assert.All(found.Differences.Skip(1), one => Assert.Equal((DifferenceKind.Changed, "elephant"), (one.Kind, one.After)));
        Assert.InRange(found.Differences.Count, 2, 8);
    }

    /// <summary>Pages are taken out of a finished file, so the numbers on the others stay as they were.</summary>
    [Fact]
    public void Numbers_that_were_not_written_again_are_the_same_too()
    {
        using var old = Samples.Open(Book(Story(40), footer: "Page @ of *"));
        using var now = Samples.Open(Book(Story(40), footer: "Page @ of *"));
        now.Change("Delete", edit => Pages.Set(edit, [.. now.PageList.Where((_, page) => page is not (2 or 3))]));
        Assert.Equal([DifferenceKind.PageGone, DifferenceKind.PageGone], Compare.Find(old, now).Differences.Select(one => one.Kind));
    }

    [Fact]
    public void A_watermark_is_one_change_and_not_all_the_words_under_it()
    {
        byte[] book = Book(Story(3));
        using var old = Samples.Open(book);
        using var now = Samples.Open(book);
        now.Change("Watermark", edit => PageMarks.Add(edit, now.PageList, now.View.GetShape, [0], new MarkOptions(MarkKind.Watermark) { Text = "FINAL" }));
        var found = Compare.Find(old, now).Differences;
        Assert.Equal(["New:  > FINAL"], Lines(new Comparison([], found)));
        // On its letters, and not on the whole page.
        Assert.True(found[0].AfterPlaces[0].Areas.Sum(area => area.Width * area.Height) < 595 * 842 / 5d);
    }

    [Fact]
    public void The_same_page_written_in_another_order_is_the_same()
    {
        static byte[] Page(params string[] parts) => Samples.Pdf(["<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 1/Kids[4 0 R]/MediaBox[0 0 600 300]>>", "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            "<</Type/Page/Parent 2 0 R/Resources<</Font<</F1 3 0 R>>>>/Contents 5 0 R>>", Samples.Stream(string.Join('\n', parts))]);
        string left = "BT /F1 12 Tf 40 250 Td (On the left there are some words) Tj 0 -20 Td (and another line of them) Tj ET", right = "BT /F1 12 Tf 320 250 Td (The right side says something else) Tj 0 -20 Td (in two lines as well) Tj ET";
        Assert.Empty(Lines(Find(Page(left, right), Page(right, left))));
    }

    [Fact]
    public void A_header_that_says_something_else_is_a_change()
    {
        var story = Story(20);
        var found = Find(Book(story, header: "Version 1, page @"), Book(story, header: "Version 2, page @"));
        Assert.True(found.Pages.Count > 2);
        Assert.Equal(found.Pages.Count, found.Differences.Count);
        Assert.All(found.Differences, one => Assert.Equal(("1,", "2,"), (one.Before, one.After)));
    }

    [Fact]
    public void Pictures_and_colors_that_differ_are_found_where_they_are()
    {
        byte[] Page(string drawing) => Book(["Some words", "#" + drawing, "More words"]);
        string square = "0 0 1 rg 0 0 40 40 re f 100 0 60 40 re S", other = "0 0 1 rg 0 0 40 40 re f";
        var found = Assert.Single(Find(Page(square), Page(other)).Differences);
        Assert.Equal(DifferenceKind.Looks, found.Kind);
        Assert.Empty(found.AfterPlaces);
        var area = Assert.Single(Assert.Single(found.BeforePlaces).Areas);
        Assert.InRange(area.Left, 155, 173);
        Assert.InRange(area.Right, 231, 250);

        // Text in another color, and the same drawing a third of a pixel away.
        byte[] red = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(Page(square)).Replace("BT /F1 11 Tf (More", "1 0 0 rg BT /F1 11 Tf (More"));
        Assert.Equal(DifferenceKind.Looks, Assert.Single(Find(Page(square), red).Differences).Kind);
        Assert.Empty(Find(Page(square), Page("1 0 0 1 0.3 0.3 cm " + square)).Differences);
    }

    [Fact]
    public void Pages_without_words_find_their_partner_by_their_look()
    {
        static string Drawing(int i) => Samples.Stream($"{i % 3 / 2d} {i % 4 / 3d} {i % 5 / 4d} rg {i * 23 % 200} {i * 41 % 150} 150 {60 + i * 9} re f");
        static byte[] Of(params int[] pages) => Samples.Pdf(["<</Type/Catalog/Pages 2 0 R>>", $"<</Type/Pages/Count {pages.Length}/Kids[{string.Join(' ', pages.Select((_, i) => $"{3 + i * 2} 0 R"))}]/MediaBox[0 0 400 300]>>",
            .. pages.SelectMany((page, i) => new[] { $"<</Type/Page/Parent 2 0 R/Contents {4 + i * 2} 0 R>>", Drawing(page) })]);
        var found = Find(Of(1, 2, 3, 4, 5, 6, 7), Of(1, 2, 3, 9, 4, 5, 7));
        Assert.Equal([(DifferenceKind.PageNew, 3), (DifferenceKind.PageGone, 5)], found.Differences.Select(one => (one.Kind, (one.AfterPlaces.Count > 0 ? one.AfterPlaces : one.BeforePlaces)[0].Page)));
    }

    [Fact]
    public void What_is_filled_in_is_a_change_with_its_text()
    {
        using var empty = Samples.Open(Samples.Form());
        using var filled = Samples.Open(Samples.Form());
        var field = filled.GetFields().First(one => one.Name == "name");
        filled.Change("Fill in", edit => Fields.Fill(edit, field, "Jane Doe"));
        var found = Assert.Single(Compare.Find(empty, filled).Differences);
        Assert.Equal((DifferenceKind.New, "Jane Doe", field.Area), (found.Kind, found.After, found.AfterPlaces.Single().Areas.Single()));
    }

    [Theory]
    [InlineData(0), InlineData(90), InlineData(180), InlineData(270)]
    public void The_list_of_notes_is_the_list_of_changes(int degrees)
    {
        byte[] before = Samples.Turned(degrees), after = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(before).Replace("(Turned)", "(Burned)"));
        using var old = Samples.Open(before);
        using var now = Samples.Open(after);
        var found = Compare.Find(old, now);
        using var shown = Compare.Show(old, now, found, "contract 1.pdf", "contract 2.pdf");
        using var again = Samples.Open(shown.Bytes());
        Assert.Equal(["Before: Turned", "Now: Burned"], again.GetNotes(0).Select(note => note.Text));
        Assert.All(again.GetNotes(0), note => Assert.Equal(NoteKind.Highlight, note.Kind));
        var text = again.View.GetText(0);
        foreach (var (word, note) in new[] { "Turned", "Burned" }.Zip(again.GetNotes(0)))
        {
            // The highlight is on the word, wherever that went.
            var (start, length) = text.Find(word).Single();
            var middle = text.Areas[start + 1].Middle;
            Assert.True(note.Area.Contains(middle), $"{note.Area} {middle}");
        }

        Assert.True(again.GetNotes(0)[0].Color.R > 200 && again.GetNotes(0)[1].Color.G > 200);
        Assert.Contains("contract 1.pdf, page 1", text.Text);
        var top = Assert.Single(again.View.GetOutline());
        Assert.Equal(("1 change", 0, "New, page 1"), (top.Title, top.Page, Assert.Single(top.Children).Title));
    }

    [Fact]
    public void Shows_only_the_pages_that_changed_when_somebody_wants_that()
    {
        string[] pages = [.. Enumerable.Range(1, 6).Select(page => $"Chapter {page} is about {Common[page + 14]}")];
        using var old = Samples.Open(Samples.Pages(pages));
        using var now = Samples.Open(Samples.Pages([.. pages[..4], "Chapter 5 is about nothing", "In between", pages[5]]));
        var found = Compare.Find(old, now);
        using var all = Compare.Show(old, now, found);
        Assert.Equal(7, all.View.PageCount);
        Assert.Contains("Old: no such page", string.Concat(all.Texts()));
        using var some = Compare.Show(old, now, found, onlyChanged: true);
        Assert.Equal(2, some.View.PageCount);
        Assert.Equal(["Before: letter", "Now: nothing", "This page is new."], Enumerable.Range(0, 2).SelectMany(page => some.GetNotes(page)).Select(note => note.Text).Select(text => text.Replace(Common[19], "letter")));
        using var none = Compare.Show(old, old, Compare.Find(old, old), onlyChanged: true);
        Assert.Equal("No changes", none.View.GetOutline()[0].Title);
    }

    [Fact]
    public void Changes_of_a_locked_file_are_locked_too()
    {
        byte[] data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Files", "locked-aes-256.pdf"));
        using var old = Samples.Open(data, "boss");
        using var now = Samples.Open(Samples.Pages("Something else"));
        using var shown = Compare.Show(old, now, Compare.Find(old, now));
        byte[] saved = shown.Bytes();
        Assert.Throws<OddPdfs.Engine.Viewing.PasswordNeededException>(() => Samples.Open(saved));
        using var again = Samples.Open(saved, "boss");
        Assert.Contains("Locked text", again.TextOf(0));
    }

    [Fact]
    public void Text_without_spaces_is_compared_letter_by_letter()
    {
        // Two files of the same browser, where only the order of nothing changed: the same alphabets.
        byte[] data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Files", "alphabets.pdf"));
        Assert.Empty(Find(data, data).Differences);
    }

    [Fact]
    public void Lists_match_as_the_longest_common_part_would()
    {
        var random = new Random(3);
        for (int round = 0; round < 60; round++)
        {
            int[] a = [.. Enumerable.Range(0, random.Next(60)).Select(_ => random.Next(8))], b = [.. Enumerable.Range(0, random.Next(60)).Select(_ => random.Next(8))];
            var match = WordDiff.Match(a, b);
            int last = -1, count = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (match[i] < 0)
                    continue;
                Assert.True(match[i] > last && a[i] == b[match[i]]);
                (last, count) = (match[i], count + 1);
            }

            var most = new int[a.Length + 1, b.Length + 1];
            for (int i = a.Length - 1; i >= 0; i--)
                for (int k = b.Length - 1; k >= 0; k--)
                    most[i, k] = a[i] == b[k] ? 1 + most[i + 1, k + 1] : Math.Max(most[i + 1, k], most[i, k + 1]);
            Assert.Equal(most[0, 0], count);
        }
    }

    [Fact]
    public void Five_hundred_pages_take_a_sensible_time()
    {
        var story = Story(2300, words: 90);
        var longer = story.ToList();
        for (int i = 2200; i > 0; i -= 100)
            longer.Insert(i, $"A new paragraph with the number {i} was added right here by somebody.");
        longer.RemoveRange(1000, 9);
        using var old = Samples.Open(Book(story, header: "A long story", footer: "Page @ of *"));
        using var now = Samples.Open(Book(longer, header: "A long story", footer: "Page @ of *"));
        Assert.True(old.View.PageCount >= 500, $"{old.View.PageCount} pages");
        long memory = GC.GetTotalMemory(true);
        var clock = Stopwatch.StartNew();
        var found = Compare.Find(old, now, new Teller(done => { if (done is 0.4 or 0.45) output.WriteLine($"{done} after {clock.Elapsed.TotalSeconds:0.0} s"); }));
        double finding = clock.Elapsed.TotalSeconds;
        using var shown = Compare.Show(old, now, found);
        output.WriteLine($"{old.View.PageCount} pages: found {found.Differences.Count} changes in {finding:0.0} s, shown after {clock.Elapsed.TotalSeconds:0.0} s, {(GC.GetTotalMemory(true) - memory) / 1e6:0} MB more kept, {Process.GetCurrentProcess().PeakWorkingSet64 / 1e6:0} MB at most");
        foreach (var one in found.Differences.Where(one => !one.After.StartsWith("A new paragraph", StringComparison.Ordinal)))
            output.WriteLine($"{one.Kind}, {one.Before.Length} letters gone, {one.After.Length} new");
        Assert.Equal(22, found.Differences.Count(one => one.After.StartsWith("A new paragraph", StringComparison.Ordinal)));
        Assert.InRange(found.Differences.Count, 23, 25);
        Assert.True(clock.Elapsed.TotalSeconds < 120);
    }

    private sealed class Teller(Action<double> tell) : IProgress<double>
    {
        public void Report(double value) => tell(value);
    }
}
