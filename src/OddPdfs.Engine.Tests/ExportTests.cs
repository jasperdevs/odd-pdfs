using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using OddPdfs.Engine.Export;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Tests;

/// <summary>What comes out is opened again and read: the zip, the XML in it, and the order that Word wants it in.</summary>
public sealed class ExportTests : IDisposable
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private readonly string _folder = Directory.CreateTempSubdirectory("oddpdfs-export-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private string In(string name) => Path.Combine(_folder, name);

    private ExportResult Export(byte[] pdf, ExportKind kind, string name, ExportOptions? options = null)
    {
        using var document = Samples.Open(pdf);
        return ExportJob.Write(document, kind, [.. Enumerable.Range(0, document.View.PageCount)], In(name), options ?? new ExportOptions());
    }

    private string Read(byte[] pdf, ExportKind kind, ExportOptions? options = null)
    {
        string name = Guid.NewGuid() + ExportJob.EndingOf(kind);
        Export(pdf, kind, name, options);
        return File.ReadAllText(In(name)).ReplaceLineEndings("\n");
    }

    private Dictionary<string, byte[]> Word(byte[] pdf, ExportOptions? options = null)
    {
        string name = Guid.NewGuid() + ".docx";
        Export(pdf, ExportKind.Word, name, options);
        var parts = Unpacked(In(name));
        WordRules.Check(parts);
        return parts;
    }

    internal static Dictionary<string, byte[]> Unpacked(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var data = new MemoryStream();
            using var from = entry.Open();
            from.CopyTo(data);
            return data.ToArray();
        });
    }

    private static XElement Body(Dictionary<string, byte[]> parts) => Xml(parts["word/document.xml"]).Root!.Element(W + "body")!;
    private static XDocument Xml(byte[] data) => XDocument.Load(new MemoryStream(data), LoadOptions.PreserveWhitespace);
    private static string TextOf(XElement element) => string.Concat(element.Descendants().Where(part => part.Name == W + "t" || part.Name == W + "tab" && part.Parent!.Name == W + "r").Select(part => part.Name == W + "tab" ? "\t" : part.Value));
    private static string? StyleOf(XElement paragraph) => (string?)paragraph.Element(W + "pPr")?.Element(W + "pStyle")?.Attribute(W + "val");

    private const string Long = "The flat is on the second floor of the house in Easton.";

    /// <summary>A title, two paragraphs of which the first has a cut word, a list, a table with lines, and a drawing.</summary>
    private static Sheet Report() => new Sheet()
        .Text(24, 60, 80, "The year in the garden", "F2")
        .Text(11, 60, 120, "We went through all the numbers twice, once in the morning and once in the after-")
        .Text(11, 60, 134, "noon, and they were the same both times, so that nobody has to do it again until the")
        .Text(11, 60, 148, "next year.")
        .Text(11, 60, 172, "Most of what we planned is done. ").Text(11, 225, 172, "This is important.", "F2")
        .Text(16, 60, 210, "What is left", "F2")
        .Text(11, 60, 235, "\\225").Text(11, 78, 235, "Paint the door")
        .Text(11, 60, 250, "\\225").Text(11, 78, 250, "Cut the tree")
        .Text(11, 60, 275, "1. Buy paint").Text(11, 60, 290, "2. Open the can")
        .Grid(60, 320, [100, 100], [20, 20, 20])
        .Text(11, 65, 334, "What", "F2").Text(11, 165, 334, "Price", "F2")
        .Text(11, 65, 354, "Rent").Text(11, 165, 354, "940.00")
        .Text(11, 65, 374, "Paint, green").Text(11, 165, 374, "85.50")
        .Draw("0.2 0.6 0.3 rg 100 300 m 200 420 l 300 300 l h f 0.9 0.7 0.1 rg 260 380 m 300 420 340 380 300 340 c h f");

    [Fact]
    public void Word_has_headings_paragraphs_lists_tables_and_pictures()
    {
        var parts = Word(Report().Pdf());
        var body = Body(parts);
        var paragraphs = body.Elements(W + "p").ToList();
        Assert.Equal([("Heading1", "The year in the garden"), ("Heading2", "What is left")], paragraphs.Where(one => StyleOf(one)?.StartsWith("Heading") == true).Select(one => (StyleOf(one)!, TextOf(one))));
        Assert.Contains("We went through all the numbers twice, once in the morning and once in the afternoon, and they were the same both times, so that nobody has to do it again until the next year.", paragraphs.Select(TextOf));

        var important = body.Descendants(W + "r").Single(run => TextOf(run).Contains("important"));
        Assert.NotNull(important.Element(W + "rPr")!.Element(W + "b"));
        Assert.Null(body.Descendants(W + "r").Single(run => TextOf(run).StartsWith("Most")).Element(W + "rPr")?.Element(W + "b"));

        // Real lists, whose signs Word writes itself.
        var lists = paragraphs.Where(one => one.Element(W + "pPr")?.Element(W + "numPr") is not null).ToList();
        Assert.Equal(["Paint the door", "Cut the tree", "Buy paint", "Open the can"], lists.Select(TextOf));
        Assert.Equal(2, lists.Select(one => (string)one.Element(W + "pPr")!.Element(W + "numPr")!.Element(W + "numId")!.Attribute(W + "val")!).Distinct().Count());

        var rows = body.Element(W + "tbl")!.Elements(W + "tr").Select(row => row.Elements(W + "tc").Select(TextOf).ToArray()).ToArray();
        Assert.Equal([["What", "Price"], ["Rent", "940.00"], ["Paint, green", "85.50"]], rows);
        Assert.NotNull(body.Element(W + "tbl")!.Elements(W + "tr").First().Element(W + "trPr")?.Element(W + "tblHeader"));

        var picture = parts.Single(part => part.Key.StartsWith("word/media/"));
        Assert.Single(body.Descendants(W + "drawing"));
        // 240 by 120 points at 200 dots per inch, and a little around it.
        var image = Editing.Pictures.Read(picture.Value)!;
        Assert.InRange(image.Width, 640, 700);
        Assert.InRange(image.Height, 320, 370);
    }

    [Fact]
    public void The_paper_is_as_large_as_in_the_pdf()
    {
        var size = Body(Word(Report().Pdf())).Element(W + "sectPr")!.Element(W + "pgSz")!;
        Assert.Equal((Sheet.Width * 20, Sheet.Height * 20), ((int)size.Attribute(W + "w")!, (int)size.Attribute(W + "h")!));
    }

    [Fact]
    public void Paragraphs_of_one_line_stay_apart_in_a_file_that_has_mostly_those()
    {
        const string wide = "Repairs that cost less than fifty dollars are paid by the tenant, and all of the others by the owner";
        string[] rest = [wide + ".", wide + " of the flat.", "Noise is to be avoided.", "The owner may visit.", "Water is included.", "Pets are fine.", "Bikes go to the cellar."];
        var sheet = new Sheet().Text(11, 40, 60, wide + " of the flat,").Text(11, 40, 74.5, "as it was before.");
        for (int i = 0; i < rest.Length; i++)
            sheet.Text(11, 40, 97 + i * 22.5, rest[i]);
        Assert.Equal([wide + " of the flat, as it was before.", .. rest], Body(Word(sheet.Pdf())).Elements(W + "p").Select(TextOf).Where(text => text.Length > 0));
    }

    [Fact]
    public void Pictures_can_be_left_out()
    {
        var parts = Word(Report().Pdf(), new ExportOptions { Pictures = false });
        Assert.DoesNotContain(parts.Keys, name => name.StartsWith("word/media/"));
        Assert.Empty(Body(parts).Descendants(W + "drawing"));
        Assert.Equal([In("plain.md")], Export(Report().Pdf(), ExportKind.Markdown, "plain.md", new ExportOptions { Pictures = false }).Files);
    }

    [Fact]
    public void Markdown_has_the_same_parts()
    {
        var made = Export(Report().Pdf(), ExportKind.Markdown, "report.md");
        string text = File.ReadAllText(In("report.md")).ReplaceLineEndings("\n");
        Assert.Contains("# The year in the garden\n", text);
        Assert.Contains("\n## What is left\n", text);
        Assert.Contains("**This is important.**", text);
        Assert.Contains("- Paint the door\n- Cut the tree\n\n1. Buy paint\n2. Open the can\n", text);
        Assert.Contains("| What | Price |\n| --- | ", text);
        Assert.Contains("| Rent | 940.00 |", text);
        Assert.Contains("](report%20pictures/picture%201.png)", text);
        Assert.Equal([In("report.md"), Path.Combine(In("report pictures"), "picture 1.png")], made.Files);
        Assert.All(made.Files, file => Assert.True(File.Exists(file)));
        Assert.Equal((1, 1), (made.Tables, made.Pictures));
    }

    [Fact]
    public void Signs_of_markdown_in_the_text_stay_text()
    {
        string text = Read(new Sheet().Text(11, 60, 100, "Use *stars* and snake_case_names and [brackets] here.").Pdf(), ExportKind.Markdown);
        Assert.Contains(@"\*stars\*", text);
        Assert.Contains(@"\[brackets\]", text);
    }

    [Fact]
    public void Plain_text_has_all_words_and_no_signs()
    {
        string text = Read(Report().Pdf(), ExportKind.Text);
        Assert.StartsWith("The year in the garden\n", text);
        Assert.Contains("in the afternoon, and", text);
        Assert.Contains("Rent\t940.00\n", text);
        Assert.DoesNotContain("**", text);
    }

    [Fact]
    public void Two_columns_are_read_one_after_the_other()
    {
        var sheet = new Sheet();
        for (int i = 0; i < 12; i++)
            sheet.Text(10, 60, 100 + i * 13, $"left {(char)('a' + i)} with words that fill the column").Text(10, 320, 100 + i * 13, $"right {(char)('a' + i)} with words that fill the column");
        foreach (var kind in new[] { ExportKind.Markdown, ExportKind.Text })
        {
            string text = Read(sheet.Pdf(), kind);
            Assert.True(text.IndexOf("left l", StringComparison.Ordinal) is > 0 and var last && last < text.IndexOf("right a", StringComparison.Ordinal), text);
            Assert.DoesNotContain("|", text);
        }
    }

    /// <summary>The bullet of the last line before two columns is not the first thing in the left one.</summary>
    [Fact]
    public void A_list_above_two_columns_keeps_its_bullets()
    {
        var sheet = new Sheet();
        for (int i = 0; i < 3; i++)
            sheet.Text(10, 78, 100 + i * 15, "\\225").Text(10, 86, 100 + i * 15, $"Item {(char)('a' + i)} has enough words in it to go over the middle of the page, and on.");
        for (int i = 0; i < 8; i++)
            sheet.Text(10, 60, 180 + i * 13, $"left {(char)('a' + i)} with words that fill the column").Text(10, 320, 180 + i * 13, $"right {(char)('a' + i)} with words that fill the column");
        string text = Read(sheet.Pdf(), ExportKind.Markdown);
        Assert.Equal(3, text.Split('\n').Count(line => line.StartsWith("- Item", StringComparison.Ordinal)));
        Assert.DoesNotContain("\u2022", text);
    }

    private static byte[] Book(int pages = 6) => Sheet.Pdf([.. Enumerable.Range(1, pages).Select(page => new Sheet()
        .Text(8, 60, 30, "The big book of flats").Text(8, 290, 815, $"{page}")
        .Text(11, 60, 100, $"This is what stands on page number {(char)('A' + page - 1)}, and it ends here."))]);

    [Fact]
    public void What_repeats_on_every_page_is_left_out_or_kept()
    {
        foreach (var kind in new[] { ExportKind.Markdown, ExportKind.Word })
        {
            string text = kind == ExportKind.Word ? TextOf(Body(Word(Book()))) : Read(Book(), kind);
            Assert.DoesNotContain("big book", text);
            Assert.DoesNotMatch(@"\d", text);
            Assert.Contains("number F, and", text);
        }

        Assert.Equal(6, Read(Book(), ExportKind.Markdown, new ExportOptions { KeepHeaders = true }).Split("big book").Length - 1);
        Assert.Equal(6, Read(Book(), ExportKind.Text).Split("big book").Length - 1);
    }

    [Fact]
    public void A_paragraph_and_a_table_go_on_over_the_end_of_a_page()
    {
        var first = new Sheet();
        for (int i = 0; i < 50; i++)
            first.Text(11, 60, 60 + i * 14.5, "These words fill the whole line of the page from the left side to the right side of");
        var second = new Sheet().Text(11, 60, 60, "it, and here they come to an end.");
        string text = Read(Sheet.Pdf(first, second), ExportKind.Markdown);
        Assert.Contains("right side of it, and here", text);

        Sheet Half(int from)
        {
            var sheet = new Sheet().Grid(60, 60, [100, 100], [.. Enumerable.Repeat(20, 36)]).Text(11, 65, 74, "Name", "F2").Text(11, 165, 74, "Number", "F2");
            for (int i = 1; i < 36; i++)
                sheet.Text(11, 65, 74 + i * 20, "Row").Text(11, 165, 74 + i * 20, $"{from + i}");
            return sheet;
        }

        using var document = Samples.Open(Sheet.Pdf(Half(100), Half(135)));
        var made = ExportJob.Write(document, ExportKind.Tables, [0, 1], In("long.csv"), new ExportOptions());
        Assert.Equal((1, 0), (made.Tables, made.EmptyPages.Count));
        var lines = File.ReadAllLines(In("long.csv"));
        Assert.Equal(["Name,Number", .. Enumerable.Range(101, 70).Select(number => $"Row,{number}")], lines);
    }

    [Fact]
    public void A_table_without_lines_is_found_by_its_columns()
    {
        var sheet = new Sheet().Text(11, 60, 60, Long);
        string[][] rows = [["Name", "City", "Born"], ["Jane Doe", "Easton", "1980"], ["Max", "Weston", "1975"], ["Ann Other", "Southon", "2001"]];
        for (int i = 0; i < rows.Length; i++)
            for (int j = 0; j < 3; j++)
                sheet.Text(11, 60 + j * 140, 100 + i * 16, rows[i][j]);
        Export(sheet.Pdf(), ExportKind.Tables, "names.csv");
        Assert.Equal(rows.Select(row => string.Join(',', row)), File.ReadAllLines(In("names.csv")));
    }

    [Fact]
    public void Tables_are_files_that_excel_reads()
    {
        var sheet = new Sheet().Grid(60, 60, [200, 100], [20, 20]).Text(11, 65, 74, "Say \"yes\"").Text(11, 265, 74, "a, b").Text(11, 65, 94, "caf\\351").Text(11, 265, 94, "1")
            .Text(11, 60, 200, Long).Grid(60, 260, [200, 100], [20, 20]).Text(11, 65, 274, "x").Text(11, 265, 274, "y").Text(11, 65, 294, "z").Text(11, 265, 294, "2");
        var made = Export(sheet.Pdf(), ExportKind.Tables, "all.csv");
        Assert.Equal([In("all 1.csv"), In("all 2.csv")], made.Files);
        byte[] data = File.ReadAllBytes(In("all 1.csv"));
        Assert.Equal([0xEF, 0xBB, 0xBF], data[..3]);
        Assert.Equal("\"Say \"\"yes\"\"\",\"a, b\"\r\ncaf\u00E9,1\r\n", Encoding.UTF8.GetString(data[3..]));
    }

    [Fact]
    public void Without_a_table_there_is_no_file()
    {
        var made = Export(new Sheet().Text(11, 60, 60, Long).Pdf(), ExportKind.Tables, "none.csv");
        Assert.Empty(made.Files);
        Assert.Equal(0, made.Tables);
        Assert.Empty(Directory.GetFiles(_folder));
    }

    [Fact]
    public void A_scan_is_a_picture_and_is_named()
    {
        var pages = Sheet.Pdf(new Sheet().Photo(0, 0, Sheet.Width, Sheet.Height), new Sheet().Text(11, 60, 60, Long), new Sheet());
        var made = Export(pages, ExportKind.Word, "scan.docx");
        Assert.Equal([0], made.PicturePages);
        Assert.Equal([2], made.EmptyPages);
        var parts = Unpacked(In("scan.docx"));
        WordRules.Check(parts);
        Assert.Single(parts.Keys, name => name.StartsWith("word/media/"));
        Assert.Contains(Long, TextOf(Body(parts)));
        Assert.Empty(Export(Sheet.Pdf(new Sheet().Photo(0, 0, Sheet.Width, Sheet.Height)), ExportKind.Text, "scan.txt").Files);
    }

    [Fact]
    public void Links_can_be_followed()
    {
        var pdf = new Sheet().Text(11, 60, 100, "Read more on").Text(11, 130, 100, "our page").Link(128, 88, 180, 104, "https://example.com/a?b=1&c=2").Pdf();
        Assert.Contains("[our page](https://example.com/a?b=1&c=2)", Read(pdf, ExportKind.Markdown));
        var parts = Word(pdf);
        var link = Body(parts).Descendants(W + "hyperlink").Single();
        Assert.Equal("our page", TextOf(link).Trim());
        XNamespace r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        var relation = Xml(parts["word/_rels/document.xml.rels"]).Root!.Elements().Single(one => (string)one.Attribute("Id")! == (string)link.Attribute(r + "id")!);
        Assert.Equal(("https://example.com/a?b=1&c=2", "External"), ((string)relation.Attribute("Target")!, (string)relation.Attribute("TargetMode")!));
    }

    [Fact]
    public void Text_from_the_right_stays_in_its_order()
    {
        // Written from the left to the right, as every PDF does it: the last letter comes first.
        const string hebrew = "\u05E9\u05DC\u05D5\u05DD \u05E2\u05D5\u05DC\u05DD";
        string seen = string.Concat(hebrew.Reverse().Select(letter => letter == ' ' ? ' ' : (char)(letter - 0x05D0 + 'A')));
        var pdf = new Sheet().Text(14, 400, 100, seen, "F4").Pdf();
        Assert.Contains(hebrew, Read(pdf, ExportKind.Text));
        var paragraph = Body(Word(pdf)).Elements(W + "p").First();
        Assert.Equal(hebrew, TextOf(paragraph).Trim());
        Assert.NotNull(paragraph.Element(W + "pPr")!.Element(W + "bidi"));
        Assert.All(paragraph.Elements(W + "r"), run => Assert.NotNull(run.Element(W + "rPr")!.Element(W + "rtl")));
    }

    [Fact]
    public void Letters_that_xml_does_not_allow_are_no_problem()
    {
        // F5 says that its letters are a bell, a sign that is none, and the first half of a pair.
        var body = Body(Word(new Sheet().Text(11, 60, 100, "a < b & c > d \"e\"").Text(11, 60, 140, "ABCD", "F5").Pdf()));
        Assert.Contains("a < b & c > d \"e\"", TextOf(body));
    }

    [Fact]
    public void A_new_page_only_begins_where_the_old_one_was_ended()
    {
        var full = new Sheet();
        for (int i = 0; i < 50; i++)
            full.Text(11, 60, 60 + i * 14.5, i % 5 == 4 ? "and that is all." : "These words fill the whole line of the page from the left side to the right side of");
        var next = new Sheet().Text(11, 60, 60, "Another paragraph begins here.");
        int Breaks(params Sheet[] sheets) => Body(Word(Sheet.Pdf(sheets))).Descendants().Count(one => one.Name == W + "pageBreakBefore" || one.Name == W + "br" && (string?)one.Attribute(W + "type") == "page");
        Assert.Equal(0, Breaks(full, next));
        Assert.Equal(1, Breaks(next, next));
        Assert.Equal(1, Breaks(full, new Sheet().Text(24, 60, 80, "Chapter two", "F2").Text(11, 60, 120, Long)));
    }

    [Fact]
    public void An_old_file_is_only_replaced_when_somebody_says_so()
    {
        File.WriteAllText(In("report.docx"), "mine");
        Assert.Throws<IOException>(() => Export(Report().Pdf(), ExportKind.Word, "report.docx"));
        Assert.Equal("mine", File.ReadAllText(In("report.docx")));

        // One old picture is enough to leave all of it alone.
        Directory.CreateDirectory(In("report pictures"));
        File.WriteAllText(Path.Combine(In("report pictures"), "picture 1.png"), "mine");
        Assert.Throws<IOException>(() => Export(Report().Pdf(), ExportKind.Markdown, "report.md"));
        Assert.False(File.Exists(In("report.md")));

        var asked = new List<string>();
        Export(Report().Pdf(), ExportKind.Word, "report.docx", new ExportOptions { MayReplace = path => { asked.Add(path); return true; } });
        Assert.Equal([In("report.docx")], asked);
        WordRules.Check(Unpacked(In("report.docx")));
    }

    [Fact]
    public void It_can_be_stopped_and_leaves_nothing_behind()
    {
        using var document = Samples.Open(Book());
        using var stop = new CancellationTokenSource();
        File.WriteAllText(In("book.docx"), "mine");
        var progress = new Told(value => stop.Cancel());
        Assert.ThrowsAny<OperationCanceledException>(() => ExportJob.Write(document, ExportKind.Word, [0, 1, 2, 3], In("book.docx"), new ExportOptions { MayReplace = _ => true }, progress, stop.Token));
        Assert.Equal("mine", File.ReadAllText(In("book.docx")));
        Assert.Single(Directory.GetFileSystemEntries(_folder));
    }

    [Fact]
    public void It_says_how_far_it_is()
    {
        using var document = Samples.Open(Report().Pdf());
        var told = new List<double>();
        ExportJob.Write(document, ExportKind.Word, [0], In("a.docx"), new ExportOptions(), new Told(told.Add));
        Assert.Equal(1, told[^1]);
        Assert.Equal(told.Order(), told);
    }

    private sealed class Told(Action<double> tell) : IProgress<double>
    {
        public void Report(double value) => tell(value);
    }

    [Fact]
    public void Pages_come_in_the_order_they_are_wanted()
    {
        using var document = Samples.Open(Book());
        ExportJob.Write(document, ExportKind.Text, [3, 0], In("two.txt"), new ExportOptions());
        string text = File.ReadAllText(In("two.txt"));
        Assert.True(text.IndexOf("number D", StringComparison.Ordinal) is >= 0 and var first && first < text.IndexOf("number A", StringComparison.Ordinal));
        Assert.DoesNotContain("number B", text);
    }

    [Fact]
    public void A_selection_can_be_a_table()
    {
        using var document = Samples.Open(Report().Pdf());
        var text = document.View.GetText(0);
        int start = text.Text.IndexOf("What", text.Text.IndexOf("can", StringComparison.Ordinal), StringComparison.Ordinal), end = text.Text.IndexOf("85.50", StringComparison.Ordinal) + 5;
        Assert.Equal([["What", "Price"], ["Rent", "940.00"], ["Paint, green", "85.50"]], PageLayout.TableOf(text, start, end - start));
        // Also when it is none, or not there at all.
        Assert.NotNull(PageLayout.TableOf(text, 0, 10));
        Assert.Empty(PageLayout.TableOf(text, text.Text.Length + 5, 10));
    }

    [Fact]
    public void Cards_with_words_are_text_and_not_pictures()
    {
        var sheet = new Sheet();
        string[] days = ["Monday", "Tuesday", "Wednesday"], names = ["Nora", "Tomas", "Ines"];
        for (int i = 0; i < 3; i++)
        {
            int bottom = Sheet.Height - 140 - i * 60;
            sheet.Draw(FormattableString.Invariant($"0.93 g 66 {bottom} m 460 {bottom} l 466 {bottom + 6} l 466 {bottom + 44} l 60 {bottom + 44} l 60 {bottom + 6} l h f 0 g")).Text(12, 80, 123 + i * 60, days[i], "F2").Text(12, 260, 123 + i * 60, names[i]);
        }

        using var document = Samples.Open(sheet.Pdf());
        var page = PageLayout.Read(document.View, 0);
        Assert.Equal([["Monday", "Nora"], ["Tuesday", "Tomas"], ["Wednesday", "Ines"]], Assert.IsType<Table>(Assert.Single(page.Blocks)).Texts());
    }

    [Fact]
    public void A_list_can_have_numbers_without_a_point()
    {
        var sheet = new Sheet();
        for (int i = 0; i < 3; i++)
            sheet.Text(12, 60, 101 + i * 34, $"{i + 1}").Text(10, 78, 100 + i * 34, "This item has so many words in it that they do not all have room on one line of the page,")
                .Text(10, 78, 113 + i * 34, "and go on below.");
        string text = Read(sheet.Pdf(), ExportKind.Markdown);
        Assert.Equal(3, text.Split('\n').Count(line => line.Length > 3 && char.IsDigit(line[0]) && line.EndsWith("page, and go on below.")));
    }

    [Fact]
    public void Lines_to_sign_on_and_single_sentences_stay_as_they_are()
    {
        byte[] pdf = new Sheet().Text(9, 60, 30, "12/25/26, 2:12 AM").Text(9, 250, 30, "Agreement").Text(12, 60, 100, "Both sides can end this with a notice of two months, in writing.").Text(12, 60, 124, "The owner may visit after asking.")
            .Text(12, 60, 148, "Noise is to be avoided.").Text(12, 60, 200, "Signature: ______________________").Text(9, 60, 770, "file:///C:/papers/agreement.html").Text(9, 520, 770, "1/1").Pdf();
        Assert.Equal(["Both sides can end this with a notice of two months, in writing.", "The owner may visit after asking.", "Noise is to be avoided.", "Signature: ______________________"],
            Body(Word(pdf)).Elements(W + "p").Select(TextOf).Where(text => text.Length > 0));
        Assert.Contains("1/1", Read(pdf, ExportKind.Text, new ExportOptions { KeepHeaders = true }));
    }

    [Fact]
    public void A_hundred_pages_are_quick()
    {
        byte[] pdf = Sheet.Pdf([.. Enumerable.Range(0, 100).Select(page =>
        {
            var sheet = new Sheet().Text(16, 60, 60, $"Chapter {page + 1}", "F2");
            for (int i = 0; i < 48; i++)
                sheet.Text(10.5, 60, 90 + i * 14.5, "These words fill the whole line of the page from the left side to the right side of it");
            return sheet;
        })]);
        Export(new Sheet().Text(11, 60, 60, Long).Pdf(), ExportKind.Word, "first.docx"); // Everything is loaded once.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Export(pdf, ExportKind.Word, "long.docx");
        // It takes about a second. The rest is for computers that have other things to do.
        Assert.True(watch.Elapsed.TotalSeconds < 25, watch.Elapsed.ToString());
    }
}

/// <summary>Word repairs or refuses a file whose parts are in another order than the standard has them. This knows the parts that are written here.</summary>
internal static class WordRules
{
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main", R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>In the order of ISO 29500-1, shortened to nothing: a name that is missing here is a mistake as well.</summary>
    private static readonly Dictionary<string, string[]> Orders = new()
    {
        ["pPr"] = ["pStyle", "keepNext", "keepLines", "pageBreakBefore", "framePr", "widowControl", "numPr", "suppressLineNumbers", "pBdr", "shd", "tabs", "suppressAutoHyphens", "kinsoku", "wordWrap", "overflowPunct", "topLinePunct", "autoSpaceDE", "autoSpaceDN", "bidi", "adjustRightInd", "snapToGrid", "spacing", "ind", "contextualSpacing", "mirrorIndents", "suppressOverlap", "jc", "textDirection", "textAlignment", "textboxTightWrap", "outlineLvl", "divId", "cnfStyle", "rPr", "sectPr", "pPrChange"],
        ["rPr"] = ["rStyle", "rFonts", "b", "bCs", "i", "iCs", "caps", "smallCaps", "strike", "dstrike", "outline", "shadow", "emboss", "imprint", "noProof", "snapToGrid", "vanish", "webHidden", "color", "spacing", "w", "kern", "position", "sz", "szCs", "highlight", "u", "effect", "bdr", "shd", "fitText", "vertAlign", "rtl", "cs", "em", "lang", "eastAsianLayout", "specVanish", "oMath"],
        ["tbl"] = ["tblPr", "tblGrid", "tr"],
        ["tblPr"] = ["tblStyle", "tblpPr", "tblOverlap", "bidiVisual", "tblStyleRowBandSize", "tblStyleColBandSize", "tblW", "jc", "tblCellSpacing", "tblInd", "tblBorders", "shd", "tblLayout", "tblCellMar", "tblLook"],
        ["tr"] = ["tblPrEx", "trPr", "tc"],
        ["tcPr"] = ["cnfStyle", "tcW", "gridSpan", "hMerge", "vMerge", "tcBorders", "shd", "noWrap", "tcMar", "textDirection", "tcFitText", "vAlign", "hideMark"],
        ["sectPr"] = ["headerReference", "footerReference", "footnotePr", "endnotePr", "type", "pgSz", "pgMar", "paperSrc", "pgBorders", "lnNumType", "pgNumType", "cols", "formProt", "vAlign", "noEndnote", "titlePg", "textDirection", "bidi", "rtlGutter", "docGrid"],
        ["style"] = ["name", "aliases", "basedOn", "next", "link", "autoRedefine", "hidden", "uiPriority", "semiHidden", "unhideWhenUsed", "qFormat", "locked", "personal", "personalCompose", "personalReply", "rsid", "pPr", "rPr", "tblPr", "trPr", "tcPr", "tblStylePr"],
        ["lvl"] = ["start", "numFmt", "lvlRestart", "pStyle", "isLgl", "suff", "lvlText", "lvlPicBulletId", "legacy", "lvlJc", "pPr", "rPr"],
        ["numbering"] = ["numPicBullet", "abstractNum", "num"],
        ["numPr"] = ["ilvl", "numId"],
    };

    public static void Check(Dictionary<string, byte[]> parts)
    {
        var known = Load("[Content_Types].xml").Root!.Elements().ToList();
        foreach (string name in parts.Keys.Where(name => name != "[Content_Types].xml"))
            Assert.True(known.Any(one => (string?)one.Attribute("PartName") == "/" + name || (string?)one.Attribute("Extension") == Path.GetExtension(name).TrimStart('.')), $"nobody says what {name} is");
        foreach (var (name, _) in parts.Where(part => part.Key.EndsWith(".xml") && part.Key.StartsWith("word/")))
            foreach (var element in Load(name).Descendants())
            {
                if (element.Name.Namespace != W)
                    continue;
                if (Orders.TryGetValue(element.Name.LocalName, out var order))
                {
                    var places = element.Elements().Select(child => (child.Name.LocalName, Place: Array.IndexOf(order, child.Name.LocalName))).ToList();
                    Assert.True(places.TrueForAll(one => one.Place >= 0) && places.Select(one => one.Place).Order().SequenceEqual(places.Select(one => one.Place)), $"{name}: {element.Name.LocalName} has {string.Join(", ", places.Select(one => one.LocalName))}");
                    if (element.Name.LocalName.EndsWith("Pr"))
                        Assert.True(places.DistinctBy(one => one.LocalName).Count() == places.Count || element.Name.LocalName == "sectPr", $"{name}: twice the same in {element.Name.LocalName}");
                }

                switch (element.Name.LocalName)
                {
                    case "pPr" or "rPr" or "tcPr" or "tblPr" when element.Parent!.Name.LocalName is "p" or "r" or "tc" or "tbl":
                        Assert.Same(element, element.Parent.Elements().First());
                        break;
                    case "tc":
                        // A cell without a paragraph at its end is what Word complains about most.
                        Assert.Equal(W + "p", element.Elements().Last().Name);
                        break;
                    case "tr":
                        Assert.Equal(element.Parent!.Element(W + "tblGrid")!.Elements().Count(), element.Elements(W + "tc").Sum(cell => (int?)cell.Element(W + "tcPr")?.Element(W + "gridSpan")?.Attribute(W + "val") ?? 1));
                        break;
                    case "body":
                        Assert.Equal(W + "sectPr", element.Elements().Last().Name);
                        // Two tables without anything between them become one.
                        Assert.DoesNotContain(element.Elements(W + "tbl"), table => table.ElementsAfterSelf().FirstOrDefault()?.Name != W + "p");
                        break;
                    case "t" when element.Value.Length > 0 && (element.Value[0] == ' ' || element.Value[^1] == ' '):
                        Assert.Equal("preserve", (string?)element.Attribute(XNamespace.Xml + "space"));
                        break;
                }
            }

        var styles = Load("word/styles.xml").Root!.Elements(W + "style").Select(style => (string)style.Attribute(W + "styleId")!).ToHashSet();
        var document = Load("word/document.xml");
        foreach (var used in document.Descendants().Where(one => one.Name.LocalName is "pStyle" or "rStyle" or "tblStyle" && one.Name.Namespace == W))
            Assert.Contains((string)used.Attribute(W + "val")!, styles);
        var lists = parts.ContainsKey("word/numbering.xml") ? Load("word/numbering.xml").Root!.Elements(W + "num").Select(one => (string)one.Attribute(W + "numId")!).ToHashSet() : [];
        foreach (var used in document.Descendants(W + "numId"))
            Assert.Contains((string)used.Attribute(W + "val")!, lists);
        var relations = Load("word/_rels/document.xml.rels").Root!.Elements().ToList();
        Assert.Equal(relations.Count, relations.Select(one => (string)one.Attribute("Id")!).Distinct().Count());
        foreach (var relation in relations.Where(one => (string?)one.Attribute("TargetMode") != "External"))
            Assert.True(parts.ContainsKey("word/" + (string)relation.Attribute("Target")!), (string)relation.Attribute("Target")!);
        foreach (var used in document.Descendants().Attributes().Where(one => one.Name.Namespace == R))
            Assert.Contains(used.Value, relations.Select(one => (string)one.Attribute("Id")!));
        var numbers = document.Descendants().Where(one => one.Name.LocalName == "docPr").Select(one => (string)one.Attribute("id")!).ToList();
        Assert.Equal(numbers.Count, numbers.Distinct().Count());

        XDocument Load(string name) => XDocument.Load(new MemoryStream(parts[name]));
    }
}
