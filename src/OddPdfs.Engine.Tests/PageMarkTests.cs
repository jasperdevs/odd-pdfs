using System.Text;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Tests;

/// <summary>Page numbers, headers, footers, and watermarks: at the right place on every kind of page, and gone again without a trace.</summary>
public sealed class PageMarkTests
{
    internal static readonly MarkOptions Numbers = new(MarkKind.PageNumbers) { Distance = 36, Footer = new(Middle: "{page} of {pages}") };

    internal static void Add(PdfDocument document, MarkOptions options, params int[] on)
    {
        var pages = document.PageList;
        var view = document.View;
        document.Change("Marks", edit => PageMarks.Add(edit, pages, view.GetShape, on.Length > 0 ? on : Enumerable.Range(0, pages.Count), options));
    }

    private static int Remove(PdfDocument document, MarkKind kind)
    {
        int count = 0;
        var pages = document.PageList;
        document.Change("Remove", edit => count = PageMarks.Remove(edit, pages, kind));
        return count;
    }

    private static MarkKind Has(PdfDocument document) => PageMarks.Has(document.File, document.PageList);
    private static byte[] Picture(PdfDocument document, int page = 0) => document.View.DrawPage(page, 1).Pixels;

    /// <summary>What the streams of a page say, one after the other.</summary>
    internal static string Content(PdfDocument document, int page)
    {
        var file = document.File;
        var contents = file.Resolve(file.Dict(document.PageList[page])!.Get("Contents"));
        return string.Concat((contents as PdfArray ?? PdfArray.Of(contents)).Select(part => Encoding.Latin1.GetString(file.Unpack((PdfStream)file.Resolve(part)!))));
    }

    private static RectD Place(PdfDocument document, int page, string text)
    {
        var read = document.View.GetText(page);
        var found = Assert.Single(read.Find(text));
        return Assert.Single(read.LinesOf(found.Start, found.Length));
    }

    [Fact]
    public void Page_numbers_are_text_in_the_middle_of_the_lower_edge()
    {
        using var document = Samples.Open(Samples.Pages("one", "two", "three"));
        Add(document, Numbers);
        Assert.Equal(["1 of 3", "2 of 3", "3 of 3"], Enumerable.Range(0, 3).Select(page => document.TextOf(page).Split('\n')[^1].Trim()));
        var place = Place(document, 1, "2 of 3");
        Assert.InRange(place.Middle.X, 198, 202);
        Assert.InRange(300 - place.Bottom, 30, 40);
        Assert.Contains("/Artifact <</Type /Pagination /Subtype /Footer", Content(document, 0));
    }

    [Theory]
    [InlineData(0), InlineData(90), InlineData(180), InlineData(270)]
    public void They_are_upright_on_pages_that_are_turned_and_cut_off(int degrees)
    {
        using var document = Samples.Open(Samples.Turned(degrees));
        Add(document, new MarkOptions(MarkKind.HeaderFooter) { Distance = 36, Header = new("LeftTop", "", "RightTop"), Footer = new(Right: "RightEnd") });
        var (width, height) = document.View.GetSize(0);
        RectD left = Place(document, 0, "LeftTop"), right = Place(document, 0, "RightTop"), end = Place(document, 0, "RightEnd");
        // Wider than tall, so it isn't lying on its side.
        Assert.All([left, right, end], area => Assert.True(area.Width > area.Height * 2, area.ToString()));
        Assert.InRange(left.Left, 34, 38);
        Assert.InRange(left.Top, 28, 38);
        Assert.InRange(width - right.Right, 34, 38);
        Assert.InRange(width - end.Right, 34, 38);
        Assert.InRange(height - end.Bottom, 30, 40);
        // The letters are not upside down or mirrored: the first one is on the left.
        var text = document.View.GetText(0);
        var (start, length) = text.Find("LeftTop").Single();
        Assert.True(text.Areas[start].Left < text.Areas[start + length - 1].Left);
        Assert.True(document.InkIn(0, left) > 20);
    }

    [Fact]
    public void Numbers_begin_where_somebody_wants()
    {
        using var document = Samples.Open(Samples.Pages("a", "b", "c", "d"));
        Add(document, Numbers with { SkipFirst = true });
        Assert.DoesNotContain("of", document.TextOf(0));
        Assert.Contains("2 of 4", document.TextOf(1));
        // Again, from the third page on, which is number 1 now. The second one keeps what it had.
        Add(document, Numbers with { FirstNumber = 1 }, 2, 3);
        Assert.Contains("2 of 4", document.TextOf(1));
        Assert.Contains("1 of 2", document.TextOf(2));
        Assert.DoesNotContain("3 of 4", document.TextOf(2));
        Assert.Contains("2 of 2", document.TextOf(3));
    }

    [Fact]
    public void Adding_again_replaces_and_removing_leaves_the_page_as_it_was()
    {
        using var document = Samples.Open(Samples.Pages("one", "two"));
        byte[] before = Picture(document);
        string content = Content(document, 0);
        Add(document, Numbers);
        Add(document, Numbers with { Footer = new(Middle: "Page {page}") });
        Assert.DoesNotContain("1 of 2", document.TextOf(0));
        Assert.Contains("Page 1", document.TextOf(0));
        Add(document, new MarkOptions(MarkKind.Watermark) { Text = "DRAFT" });
        Assert.Equal(MarkKind.PageNumbers | MarkKind.Watermark, Has(document));

        // Saved, opened again, and something else added in between.
        using var again = Samples.Open(document.Bytes());
        Assert.Equal(MarkKind.PageNumbers | MarkKind.Watermark, Has(again));
        Assert.Equal(2, Remove(again, MarkKind.PageNumbers));
        Assert.Equal(MarkKind.Watermark, Has(again));
        Assert.DoesNotContain("Page 1", again.TextOf(0));
        Assert.Equal(2, Remove(again, MarkKind.All));
        Assert.Equal(MarkKind.None, Has(again));
        Assert.Equal(content, Content(again, 0));
        Assert.Equal(before, Picture(again));
        byte[] bytes = again.Bytes();
        Assert.False(Samples.Has(Samples.Everything(bytes), "OddMark") || Samples.Has(Samples.Everything(bytes), "OddWatermark"));
        Assert.Equal(0, Remove(again, MarkKind.All));
    }

    /// <summary>Text that is flattened into the page after us lies around our part. Ours can still be taken out from between.</summary>
    [Fact]
    public void What_others_add_later_stays_when_ours_goes()
    {
        using var document = Samples.Open(Samples.Pages("one"));
        Add(document, Numbers);
        var (page, shape) = (document.PageList[0], document.View.GetShape(0));
        document.Change("Text", edit =>
        {
            Notes.Write(edit, page, shape, new RectD(50, 150, 250, 170), "added later", default, 14);
            Notes.Flatten(edit, page);
        });
        int ink = document.InkIn(0, new RectD(50, 150, 250, 175));
        Assert.True(ink > 50);
        Remove(document, MarkKind.PageNumbers);
        Assert.DoesNotContain("1 of 1", document.TextOf(0));
        Assert.Contains("one", document.TextOf(0));
        Assert.Equal(ink, document.InkIn(0, new RectD(50, 150, 250, 175)));
    }

    [Fact]
    public void A_wide_header_gets_smaller_instead_of_running_into_something()
    {
        using var document = Samples.Open(Samples.Pages("one"));
        string name = string.Join(' ', Enumerable.Repeat("A long title", 5));
        Add(document, new MarkOptions(MarkKind.HeaderFooter) { Distance = 36, Header = new("{file}", "Middle", "{date}"), File = name, Date = "2026-12-25" });
        RectD left = Place(document, 0, name), middle = Place(document, 0, "Middle"), right = Place(document, 0, "2026-12-25");
        Assert.True(left.Right < middle.Left && middle.Right < right.Left, $"{left} {middle} {right}");
        Assert.InRange(left.Left, 30, 40);
    }

    [Fact]
    public void A_watermark_fits_the_page_and_is_pale()
    {
        foreach (string text in new[] { "DRAFT", "X", "Not for anybody outside of this house", "Two\nlines" })
        {
            using var document = Samples.Open(Samples.Turned(90));
            byte[] before = Picture(document);
            Add(document, new MarkOptions(MarkKind.Watermark) { Text = text });
            var image = document.View.DrawPage(0, 1);
            var (left, top, right, bottom) = (image.Width, image.Height, 0, 0);
            for (int i = 0; i < before.Length; i += 4)
            {
                if (Math.Abs(image.Pixels[i] - before[i]) < 8)
                    continue;
                // At a strength of 20 percent, black on white is not darker than this.
                Assert.True(before[i] < 255 || image.Pixels[i] >= 200);
                (left, top, right, bottom) = (Math.Min(left, i / 4 % image.Width), Math.Min(top, i / 4 / image.Width), Math.Max(right, i / 4 % image.Width), Math.Max(bottom, i / 4 / image.Width));
            }

            Assert.True(left > 5 && top > 5 && right < image.Width - 5 && bottom < image.Height - 5, $"{text}: {left} {top} {right} {bottom} of {image.Width} {image.Height}");
            Assert.True(right - left > image.Width / 5, text);
            Assert.InRange((left + right) / 2d, image.Width / 2d - 15, image.Width / 2d + 15);
            Assert.InRange((top + bottom) / 2d, image.Height / 2d - 20, image.Height / 2d + 20);
        }
    }

    [Fact]
    public void A_watermark_behind_leaves_what_is_on_the_page_untouched()
    {
        byte[] page = Samples.Pdf(["<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 1/Kids[3 0 R]>>", "<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]/Contents 4 0 R>>", Samples.Stream("1 0 0 rg 80 80 40 40 re f")]);
        var solid = new MarkOptions(MarkKind.Watermark) { Picture = Pictures.ToPng(new PageImage(4, 4, [.. Enumerable.Repeat(new byte[] { 200, 0, 0, 255 }, 16).SelectMany(one => one)])), Angle = 0, Strength = 1 };
        using var document = Samples.Open(page);
        Add(document, solid with { Behind = true });
        Assert.Equal((255, 0, 0), document.ColorAt(0, 100, 100));
        Assert.Equal((0, 0, 200), document.ColorAt(0, 50, 50));
        Add(document, solid);
        Assert.Equal((0, 0, 200), document.ColorAt(0, 100, 100));
        Add(document, solid with { Strength = 0.5 });
        Assert.InRange(document.ColorAt(0, 100, 100).R, 120, 135);
        Remove(document, MarkKind.Watermark);
        Assert.Equal((255, 0, 0), document.ColorAt(0, 100, 100));
        Assert.Equal((255, 255, 255), document.ColorAt(0, 50, 50));
    }

    [Theory]
    [InlineData("locked-aes-256.pdf"), InlineData("locked-rc4-40.pdf")]
    public void A_locked_file_stays_locked(string name)
    {
        byte[] data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Files", name));
        using var document = Samples.Open(data, "boss");
        Add(document, Numbers);
        byte[] saved = document.Bytes();
        Assert.Throws<PasswordNeededException>(() => Samples.Open(saved));
        using var again = Samples.Open(saved, "reader");
        Assert.Contains("1 of", again.TextOf(0));
        Assert.Equal(MarkKind.PageNumbers, Has(again));
    }

    /// <summary>All pages of many files share what they draw with. A copy for each page would add up.</summary>
    [Fact]
    public void Five_hundred_pages_stay_small()
    {
        using var document = Samples.Open(Samples.Pages([.. Enumerable.Range(1, 500).Select(page => $"Page {page}")]));
        long before = document.Measure();
        document.Change("Nothing", edit => Pages.Rotate(edit, document.PageList[0], 0));
        before = document.Measure();
        Add(document, new MarkOptions(MarkKind.Watermark) { Text = "DRAFT" });
        Assert.InRange(document.Measure() - before, 0, 500 * 60);
        document.Undo();
        Assert.Equal(MarkKind.None, Has(document));
    }
}

/// <summary>Not beside other tests, because what draws letters is there once for all of them.</summary>
[Collection("Alone")]
public sealed class PageMarkShapeTests
{
    [Fact]
    public void Letters_that_Helvetica_lacks_are_drawn_as_shapes()
    {
        var before = Fields.Shaper;
        Fields.Shaper = new Boxes();
        try
        {
            using var document = Samples.Open(Samples.Turned(270));
            PageMarkTests.Add(document, new MarkOptions(MarkKind.HeaderFooter) { Distance = 36, Footer = new(Left: "\u65E5\u672C {page}") });
            Assert.DoesNotContain("Tj", PageMarkTests.Content(document, 0)[PageMarkTests.Content(document, 0).IndexOf("/Artifact", StringComparison.Ordinal)..]);
            var (_, height) = document.View.GetSize(0);
            Assert.True(document.InkIn(0, new RectD(36, height - 48, 76, height - 36)) > 200);
            PageMarkTests.Add(document, PageMarkTests.Numbers);
            Assert.Contains("1 of 1", document.TextOf(0));
        }
        finally
        {
            Fields.Shaper = before;
        }
    }

    [Fact]
    public void LettersThatNoFontHasAreDrawn()
    {
        var before = Fields.Shaper;
        Fields.Shaper = new Boxes();
        try
        {
            using var document = Samples.Open(TextLineTests.Page("BT /F1 12 Tf 40 250 Td (The town of Lodz) Tj ET"));
            Assert.True(TextLineTests.Change(document, "The town of Lodz", "The town of \u0141\u00F3d\u017A").UsesOtherFont);
            Assert.True(document.InkIn(0, new RectD(100, 40, 125, 52)) > 60);
            using var saved = Samples.Open(document.Bytes());
            Assert.Equal(["The town of \u0141\u00F3d\u017A"], TextLineTests.Lines(saved));
            Assert.Contains("\u0141\u00F3d\u017A", saved.TextOf(0));
            TextLineTests.Change(saved, "The town of \u0141\u00F3d\u017A", "The \u0141 town of \u0141\u00F3d\u017A");
            Assert.Equal(["The \u0141 town of \u0141\u00F3d\u017A"], TextLineTests.Lines(saved));
        }
        finally
        {
            Fields.Shaper = before;
        }
    }

    [Fact]
    public void LettersThatTheFileLeftOutComeFromTheInstalledFont()
    {
        var before = Fields.Shaper;
        Fields.Shaper = new Boxes();
        try
        {
            // The file has only a, b, c, and the space, as wide as in the font that is installed. In the second one they are wider.
            foreach (var (wide, isSame) in ((int, bool)[])[(556, true), (600, false)])
            {
                string widths = string.Join(' ', Enumerable.Range(32, 91).Select(code => "abc ".Contains((char)code) ? $"{wide}" : "0"));
                using var document = Samples.Open(TextLineTests.Page("BT /F3 12 Tf 40 250 Td (abc cab) Tj ET", "/Resources<</Font<</F3 7 0 R>>>>", $"<</Type/Font/Subtype/TrueType/BaseFont/ABCDEF+Mill-Bold/FirstChar 32/LastChar 122/Encoding/WinAnsiEncoding/FontDescriptor 8 0 R/ToUnicode 9 0 R/Widths[{widths}]>>",
                    "<</Type/FontDescriptor/FontName/ABCDEF+Mill-Bold/Flags 32/Ascent 905/Descent -212/ItalicAngle 0/StemV 80/CapHeight 700/FontBBox[0 -200 1000 900]>>",
                    Samples.Stream("1 begincodespacerange <00> <FF> endcodespacerange 2 beginbfchar <20> <0020> <61> <0061> endbfchar 1 beginbfrange <62> <63> <0062> endbfrange")));
                Assert.Equal(!isSame, TextLineTests.Change(document, "abc cab", "abc dcab").UsesOtherFont);
                if (!isSame)
                    continue;
                Assert.Equal(40 + 8 * 0.556 * 12, document.GetTextLines(0)[0].Area.Right, 0.1);
                using var saved = Samples.Open(document.Bytes());
                Assert.Contains("abc dcab", saved.TextOf(0));
                // Each letter is where the others of its line are, for marking it and for blacking it out.
                var places = saved.View.GetText(0);
                var (there, came) = (places.Areas[places.Text.IndexOf('a', StringComparison.Ordinal)], places.Areas[places.Text.IndexOf('d', StringComparison.Ordinal)]);
                Assert.Equal((there.Top, there.Bottom, 0.556 * 12), (came.Top, came.Bottom, came.Width), (a, b) => Math.Abs(a.Item1 - b.Item1) + Math.Abs(a.Item2 - b.Item2) + Math.Abs(a.Item3 - b.Item3) < 0.8);
                // Letters that came this way can be typed on, and are still in the same font.
                Assert.False(TextLineTests.Change(saved, "abc dcab", "abc deed cab").UsesOtherFont);
                Assert.False(TextLineTests.Change(saved, "abc deed cab", "abc deefd cab").UsesOtherFont);
                Assert.Equal("Mill", saved.GetTextLines(0)[0].Family);
                saved.StyleText("Look", 0, saved.GetTextLines(0)[0], new TextStyle { IsBold = false });
                Assert.Equal(["abc deefd cab"], TextLineTests.Lines(saved));
                Assert.DoesNotContain("Helvetica", string.Join(' ', saved.GetTextLines(0)[0].Family));
            }
        }
        finally
        {
            Fields.Shaper = before;
        }
    }

    /// <summary>Each letter is a box, as wide as it is tall. And one font is installed.</summary>
    private sealed class Boxes : ITextShaper
    {
        public double Measure(string line, double size, TextLook look = default) => line.Length * size * 0.8;
        public string Outline(string line, double size, TextLook look = default) => string.Join(' ', line.Select((_, i) => FormattableString.Invariant($"{i * size * 0.8} 0 {size * 0.7} {size * 0.7} re")));
        public (string Path, double Width)? Letter(string family, bool isBold, bool isItalic, string letter) => family == "Mill" ? ("0 0 500 700 re", 556) : null;
    }
}
