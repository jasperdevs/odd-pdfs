using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Tests;

/// <summary>Several pages on a sheet: each in its place, upright, and with everything that is seen on it.</summary>
public sealed class SheetTests
{
    private static string[] Names(int count) => [.. Enumerable.Range(1, count).Select(page => $"P{page}.")];

    private static PointD Where(PdfDocument document, int sheet, string text)
    {
        var read = document.View.GetText(sheet);
        var found = Assert.Single(read.Find(text));
        return Assert.Single(read.LinesOf(found.Start, found.Length)).Middle;
    }

    [Theory]
    [InlineData(2, 3, 1, 2), InlineData(4, 2, 2, 2), InlineData(6, 2, 2, 3), InlineData(9, 1, 3, 3), InlineData(16, 1, 4, 4)]
    public void Pages_are_in_reading_order(int per, int sheets, int columns, int rows)
    {
        using var document = Samples.Open(Samples.Pages(Names(per == 2 ? 5 : per == 4 ? 7 : per == 6 ? 8 : per)));
        byte[] before = document.Bytes();
        using var made = Sheets.Make(document, new SheetOptions(per));
        Assert.Equal(sheets, made.View.PageCount);
        for (int i = 0; i < document.View.PageCount; i++)
        {
            var (width, height) = made.View.GetSize(i / per);
            var at = Where(made, i / per, $"P{i + 1}.");
            int column = (int)(at.X / width * columns), row = (int)(at.Y / height * rows);
            Assert.Equal(i % per, row * columns + column);
        }

        Assert.Equal(before, document.Bytes());
        Assert.False(document.IsUnsaved);
    }

    [Fact]
    public void Paper_is_as_large_as_wanted_and_lies_when_that_is_better()
    {
        using var slides = Samples.Open(Samples.Pages(Names(4)));
        using (var two = Sheets.Make(slides, new SheetOptions(2, Paper: SheetPaper.A4)))
            Assert.Equal((595, 842), Rounded(two.View.GetSize(0)));
        using (var four = Sheets.Make(slides, new SheetOptions(4, Paper: SheetPaper.Letter)))
            Assert.Equal((792, 612), Rounded(four.View.GetSize(0)));
        using (var four = Sheets.Make(slides, new SheetOptions(4)))
            Assert.Equal((400, 300), Rounded(four.View.GetSize(0)));
        static (int, int) Rounded((double Width, double Height) size) => ((int)Math.Round(size.Width), (int)Math.Round(size.Height));
    }

    [Theory]
    [InlineData(1), InlineData(4), InlineData(5), InlineData(8), InlineData(11)]
    public void A_booklet_reads_in_order_once_it_is_folded(int count)
    {
        var order = Sheets.BookletOrder(count);
        Assert.Equal(0, order.Count % 4);
        // Fold it: the sheets lie in each other, and each has a front with two pages and a back with two.
        int sheets = order.Count / 4;
        var read = new List<int?>();
        for (int sheet = 0; sheet < sheets; sheet++)
            read.AddRange([order[sheet * 4 + 1], order[sheet * 4 + 2]]);
        for (int sheet = sheets - 1; sheet >= 0; sheet--)
            read.AddRange([order[sheet * 4 + 3], order[sheet * 4]]);
        Assert.Equal([.. Enumerable.Range(0, count).Select(page => (int?)page), .. Enumerable.Repeat((int?)null, order.Count - count)], read);

        using var document = Samples.Open(Samples.Pages(Names(count)));
        using var made = Sheets.Make(document, new SheetOptions(Booklet: true, Paper: SheetPaper.A4));
        Assert.Equal(sheets * 2, made.View.PageCount);
        for (int i = 0; i < order.Count; i++)
            if (order[i] is { } page)
                Assert.Equal(i % 2 == 1, Where(made, i / 2, $"P{page + 1}.").X > 842 / 2d);
    }

    [Theory]
    [InlineData(0), InlineData(90), InlineData(180), InlineData(270)]
    public void Turned_and_cut_off_pages_look_as_before(int degrees)
    {
        // With something in the part that is cut off, and marks in two corners.
        string content = "BT /F1 24 Tf 100 200 Td (Turned) Tj ET 0 0 1 rg 50 30 20 20 re f 1 0 0 rg 430 310 20 20 re f 0 1 0 rg 0 0 45 400 re f";
        byte[] page = Samples.Pdf(["<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 1/Kids[4 0 R]>>", "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            $"<</Type/Page/Parent 2 0 R/MediaBox[0 0 500 400]/CropBox[50 30 450 330]/Rotate {degrees}/Resources<</Font<</F1 3 0 R>>>>/Contents 5 0 R>>", Samples.Stream(content)]);
        using var document = Samples.Open(page);
        var (width, height) = document.View.GetSize(0);
        using var made = Sheets.Make(document, new SheetOptions(2, Frames: true));
        var (sheetWidth, sheetHeight) = made.View.GetSize(0);
        // The page is in the first half, in its middle. Compare it with the page itself.
        bool isAbove = sheetHeight > sheetWidth;
        double margin = Math.Min(14, Math.Min(sheetWidth, sheetHeight) * 0.03), gap = margin * 10 / 14;
        double cellWidth = isAbove ? sheetWidth - margin * 2 : (sheetWidth - margin * 2 - gap) / 2, cellHeight = isAbove ? (sheetHeight - margin * 2 - gap) / 2 : sheetHeight - margin * 2;
        double scale = Math.Min(cellWidth / width, cellHeight / height), left = margin + (cellWidth - width * scale) / 2, top = margin + (cellHeight - height * scale) / 2;
        foreach (var (x, y) in ((double, double)[])[(10, 10), (width - 10, height - 10), (width - 10, 10), (10, height - 10), (width / 2, height / 3)])
            Assert.Equal(document.ColorAt(0, x, y), made.ColorAt(0, left + x * scale, top + y * scale));
        Assert.Equal((255, 255, 255), made.ColorAt(0, left - 3, top + height * scale / 2));
        var text = made.View.GetText(0);
        var (start, length) = text.Find("Turned").Single();
        var old = document.View.GetText(0);
        Assert.InRange(text.Areas[start].Middle.X, left + old.Areas[0].Middle.X * scale - 1, left + old.Areas[0].Middle.X * scale + 1);
        Assert.InRange(text.Areas[start + length - 1].Middle.Y, top + old.Areas[5].Middle.Y * scale - 1, top + old.Areas[5].Middle.Y * scale + 1);
    }

    [Fact]
    public void Notes_and_what_is_filled_in_are_on_the_sheet()
    {
        using var document = Samples.Open(Samples.Form());
        var fields = document.GetFields();
        document.Change("Fill in", edit =>
        {
            Fields.Fill(edit, fields.First(field => field.Name == "name"), "Jane Doe");
            Notes.Mark(edit, document.PageList[0], document.View.GetShape(0), NoteKind.Highlight, [new RectD(200, 200, 390, 290)], new Ink(0, 255, 0), "with words");
        });
        using var made = Sheets.Make(document, new SheetOptions(2));
        using var again = Samples.Open(made.Bytes());
        Assert.Contains("Jane Doe", again.TextOf(0));
        Assert.Empty(again.GetNotes(0));
        Assert.Empty(again.GetFields());
        // Two pages of 400 x 300 above each other on a sheet of 300 x 400.
        Assert.Equal((300, 400), again.View.GetSize(0));
        Assert.Contains(Enumerable.Range(150, 120), x => again.ColorAt(0, x, 170) == (0, 255, 0));
        Assert.Equal("Jane Doe", document.GetFields().First(field => field.Name == "name").Value);
    }

    [Fact]
    public void Only_some_pages_also_twice_and_of_a_locked_file()
    {
        byte[] data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Files", "locked-aes-256.pdf"));
        using (var locked = Samples.Open(data, "boss"))
        using (var made = Sheets.Make(locked, new SheetOptions(4)))
        {
            byte[] saved = made.Bytes();
            Assert.Throws<PasswordNeededException>(() => Samples.Open(saved));
            using var again = Samples.Open(saved, "reader");
            Assert.Contains("Locked text", again.TextOf(0));
        }

        using var document = Samples.Open(Samples.Pages(Names(5)));
        using var some = Sheets.Make(document, new SheetOptions(2, Pages: [4, 1, 4]));
        Assert.Equal(["P5. P2.", "P5."], some.Texts().Select(text => string.Join(' ', text.Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))));
    }

    [Fact]
    public void Pages_with_bookmarks_and_an_empty_page_work_too()
    {
        using var document = Samples.Open(Samples.Pages(["one", "two"], "/Outlines 8 0 R", "<</Type/Outlines/First 9 0 R/Last 9 0 R/Count 1>>", "<</Title(Second)/Parent 8 0 R/Dest[6 0 R/Fit]>>"));
        document.Change("Blank", edit => Pages.Set(edit, [.. document.PageList, Pages.AddBlank(edit, 400, 300)]));
        using var made = Sheets.Make(document, new SheetOptions(4, Frames: true));
        Assert.Equal(1, made.View.PageCount);
        Assert.Empty(made.View.GetOutline());
        // The pages themselves are not left in the file.
        var file = PdfFile.Load(new MemorySource(made.Bytes()));
        Assert.Single(file.Numbers, number => file.Get(number) is PdfDict dict && dict.IsName("Type", "Page"));
    }

    [Fact]
    public void It_can_be_stopped()
    {
        using var document = Samples.Open(Samples.Pages(Names(3)));
        Assert.Throws<OperationCanceledException>(() => Sheets.Make(document, new SheetOptions(2), stop: new CancellationToken(true)));
    }
}
