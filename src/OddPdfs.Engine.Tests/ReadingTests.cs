using OddPdfs.Engine.Editing;
using System.Text;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Tests;

public class ReadingTests
{
    private static byte[] Alphabets => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Files", "alphabets.pdf"));

    [Theory]
    [InlineData("الحديقة")]
    [InlineData("النباتات")]
    [InlineData("הצמחים")]
    [InlineData("מדריך לגינה")]
    [InlineData("植物浇水")]
    [InlineData("水をやり")]
    [InlineData("ต้นไม้")]
    [InlineData("คู่มือสวน")]
    [InlineData("دليل الحديقة")]
    [InlineData("12 שעות")]
    [InlineData("في الصباح الباكر")]
    [InlineData("اسقِ")]
    [InlineData("растения")]
    [InlineData("grosse")]
    [InlineData("facade")]
    [InlineData("first")]
    public void FindsAndBlacksOutWordsOfEveryAlphabet(string word)
    {
        using var document = Samples.Open(Alphabets);
        var text = document.View.GetText(0);
        var hit = Assert.Single(text.Find(word, false, false));
        var lines = text.LinesOf(hit.Start, hit.Length);
        Assert.Single(lines);
        Assert.InRange(lines[0].Width, 10, 260);
        document.BlackOut("Black out", new Dictionary<int, IReadOnlyList<RectD>> { [0] = lines });
        Assert.Empty(document.View.GetText(0).Find(word, false, false));
        // The rest can still be found.
        Assert.Single(document.View.GetText(0).Find(word == "растения" ? "植物浇水" : "растения", false, false));
    }

    [Fact]
    public void ReadsTextAndSize()
    {
        using var document = Samples.Open(Samples.Pages("Hello there", "Second"));
        Assert.Equal(["Hello there", "Second"], document.Texts());
        Assert.Equal((400, 300), document.View.GetSize(0));
        // The text stands 100 below the upper edge.
        var area = document.View.GetText(0).Areas[0];
        Assert.InRange(area.Bottom, 98, 108);
        Assert.InRange(area.Left, 38, 42);
    }

    [Theory]
    [InlineData(0, 400, 300)]
    [InlineData(90, 300, 400)]
    [InlineData(180, 400, 300)]
    [InlineData(270, 300, 400)]
    public void KnowsWhereThingsAreOnTurnedPages(int degrees, double width, double height)
    {
        using var document = Samples.Open(Samples.Turned(degrees));
        var shape = document.View.GetShape(0);
        Assert.Equal((width, height, degrees), (shape.Width, shape.Height, shape.Rotation));
        foreach (var point in (PointD[])[new(0, 0), new(100, 50), new(width, height)])
        {
            var back = shape.ToView(shape.ToFile(point));
            Assert.Equal((point.X, point.Y), (Math.Round(back.X, 6), Math.Round(back.Y, 6)));
        }

        // Where the letters are said to be is where the ink is.
        var text = document.View.GetText(0);
        Assert.Equal("Turned", text.Text.Trim());
        var area = text.Areas[0].Union(text.Areas[5]);
        int inside = document.InkIn(0, area.Grow(1)), all = document.InkIn(0, new RectD(0, 0, width, height));
        Assert.True(all > 200);
        Assert.Equal(all, inside);
    }

    [Fact]
    public void FindsTextWhateverItsCaseAndAccents()
    {
        var text = new PageText("Das Caf\u00E9 ist na-\r\nt\u00FCrlich ge\u00F6ffnet", new RectD[36]);
        Assert.Equal((4, 4), Assert.Single(text.Find("cafe")));
        Assert.Single(text.Find("nat\u00FCrlich"));
        Assert.Single(text.Find("IST  NATURLICH"));
        Assert.Empty(text.Find("caf", wholeWords: true));
        Assert.Empty(text.Find(" "));
    }

    [Fact]
    public void FollowsLinksAndOutline()
    {
        using var document = Samples.Open(Samples.Pdf(
        [
            "<</Type/Catalog/Pages 2 0 R/Outlines 6 0 R>>",
            "<</Type/Pages/Count 2/Kids[3 0 R 4 0 R]/MediaBox[0 0 400 300]>>",
            "<</Type/Page/Parent 2 0 R/Annots[<</Type/Annot/Subtype/Link/Rect[10 10 60 30]/Dest[4 0 R/XYZ 0 200 0]>><</Type/Annot/Subtype/Link/Rect[100 10 160 30]/A<</S/URI/URI(https://example.com/a)>>>><</Type/Annot/Subtype/Link/Rect[200 10 260 30]/A<</S/Launch/F(calc.exe)>>>>]>>",
            "<</Type/Page/Parent 2 0 R>>",
            "null",
            "<</Type/Outlines/First 7 0 R/Last 7 0 R/Count 1>>",
            // It says that it comes after itself.
            "<</Title(Chapter)/Parent 6 0 R/Dest[4 0 R/Fit]/Next 7 0 R/First 8 0 R/Last 8 0 R>>",
            "<</Title<FEFF6F225B57>/Parent 7 0 R/Dest[3 0 R/Fit]>>"
        ]));
        var links = document.View.GetLinks(0);
        Assert.Equal(2, links.Count);
        Assert.Equal((1, 100), (links[0].Page, links[0].Y));
        Assert.Equal("https://example.com/a", links[1].Address);
        Assert.Equal(new RectD(10, 270, 60, 290), links[0].Area);
        var chapter = Assert.Single(document.View.GetOutline());
        Assert.Equal(("Chapter", 1), (chapter.Title, chapter.Page));
        Assert.Equal("\u6F22\u5B57", Assert.Single(chapter.Children).Title);
    }

    [Fact]
    public void BlackOutCoversWholeWords()
    {
        // Two lines with letters 10 wide and 10 high: "Maria Lopez" and "lives here".
        const string said = "Maria Lopez\nlives here";
        var text = new PageText(said, [.. said.Select((c, i) => c == '\n' ? default : i < 12 ? new RectD(i * 10, 20, i * 10 + 10, 30) : new RectD((i - 12) * 10, 32, (i - 12) * 10 + 10, 42))]);
        // A little too low, and not to the end of the word.
        Assert.Equal(new RectD(59.5, 19.5, 110.5, 31.8), Assert.Single(text.Cover(new RectD(62, 24, 100, 33))));
        // Only just touched is still meant when nothing else is there.
        Assert.True(Assert.Single(text.Cover(new RectD(62, 12, 108, 22))).Contains(new PointD(105, 29.9)));
        // Over both lines, the words that stand out are covered too.
        var both = text.Cover(new RectD(65, 18, 95, 44));
        Assert.All((PointD[])[new(61, 25), new(109, 25), new(61, 37), new(99, 37)], at => Assert.Contains(both, area => area.Contains(at)));
        Assert.DoesNotContain(both, area => area.Contains(new PointD(45, 25)) || area.Contains(new PointD(45, 37)) || area.Contains(new PointD(109, 37)));
        // A place without text stays as it was drawn.
        Assert.Equal(new RectD(200, 100, 220, 130), Assert.Single(text.Cover(new RectD(200, 100, 220, 130))));
    }

    [Fact]
    public void WhatLiesOnAPageIsReadToo()
    {
        using var document = Samples.Open(Samples.Form());
        var field = document.GetFields().First(field => field.Name == "name");
        document.Change("Fill in", edit => Fields.Fill(edit, field, "Harbour Lane"));
        document.Change("Text", edit => Notes.Write(edit, document.PageList[0], document.View.GetShape(0), new RectD(100, 100, 300, 120), "Written by me", new Ink(0, 0, 0), 12));
        foreach (int turn in (int[])[0, 90])
        {
            document.Turn = turn;
            var (form, own) = (document.View.GetAllText(field.Page), document.View.GetAllText(0));
            var (start, length) = Assert.Single(form.Find("harbour lane"));
            var place = document.GetFields().First(field => field.Name == "name").Area;
            Assert.All(form.LinesOf(start, length), area => Assert.True(place.Grow(2).Contains(area.Middle), $"{place} {area}"));
            (start, length) = Assert.Single(own.Find("by me"));
            if (turn == 0)
                Assert.InRange(Assert.Single(own.LinesOf(start, length)).Middle.Y, 100, 120);
            Assert.StartsWith(document.View.GetText(0).Text, own.Text, StringComparison.Ordinal);
            Assert.Empty(document.View.GetText(0).Find("by me"));
        }

        document.Turn = 0;
        var text = document.View.GetAllText(field.Page);
        var hit = text.Find("harbour")[0];
        Assert.Empty(document.BlackOut("Black out", new Dictionary<int, IReadOnlyList<RectD>> { [field.Page] = text.LinesOf(hit.Start, hit.Length) }));
        Assert.Empty(document.View.GetAllText(field.Page).Find("harbour"));
        Assert.False(Samples.Has(document.Bytes(), "Harbour"));
    }

    [Fact]
    public void BesideATitleInTheMiddleTheTitleIsMeant()
    {
        // The title is 100 to 200, and the line below begins further left.
        const string words = "Title\nBelow";
        var areas = Enumerable.Range(0, words.Length).Select(i => i < 5 ? new RectD(100 + i * 20, 10, 120 + i * 20, 24) : i == 5 ? default : new RectD(10 + (i - 6) * 20, 26, 30 + (i - 6) * 20, 40)).ToArray();
        var text = new PageText(words, areas);
        Assert.Equal(0, text.PlaceAt(new PointD(12, 20)));
        Assert.Equal(5, text.PlaceAt(new PointD(290, 15)));
        Assert.Equal(6, text.PlaceAt(new PointD(12, 33)));
    }

    [Fact]
    public void WideLettersAreWords()
    {
        // Each letter is put in its own place, as a browser does it for a title with wide letters.
        const string title = "OUR SPRING LIST";
        var content = new System.Text.StringBuilder("BT /F1 12 Tf ");
        double x = 60;
        foreach (char letter in title)
        {
            if (letter != ' ')
                content.Append(System.Globalization.CultureInfo.InvariantCulture, $"1 0 0 1 {x:0.###} 700 Tm ({letter}) Tj ");
            x += StandardFont.Width(letter.ToString()) * 12 + 3;
        }

        using var document = Samples.Open(new Sheet().Draw(content.Append("ET").ToString()).Pdf());
        Assert.Equal(title, document.View.GetText(0).Text.Trim());
        Assert.Equal(title, document.GetTextLines(0).Single().Text);
        document.ChangeText("Change", 0, document.GetTextLines(0).Single(), "OUR SUMMER LIST");
        Assert.Equal("OUR SUMMER LIST", document.View.GetText(0).Text.Trim());
        // Numbers of a table that stand alone are not one number.
        using var table = Samples.Open(new Sheet().Draw("BT /F1 12 Tf " + string.Concat(Enumerable.Range(0, 6).Select(i => $"1 0 0 1 {60 + i * 14} 700 Tm ({i + 1}) Tj ")) + "ET").Pdf());
        Assert.Equal("1 2 3 4 5 6", table.View.GetText(0).Text.Trim());
    }

    [Fact]
    public void RaisedLettersStayInTheirLine()
    {
        using var document = Samples.Open(new Sheet().Draw("BT /F1 12 Tf 60 700 Td (The 1) Tj /F1 7 Tf 5 Ts (st) Tj /F1 12 Tf 0 Ts ( and 2) Tj /F1 7 Tf 5 Ts (nd) Tj /F1 12 Tf 0 Ts ( of May) Tj 0 -14 Td (The next line) Tj ET").Pdf());
        Assert.Equal("The 1st and 2nd of May\r\nThe next line", document.TextOf(0).Trim());
        Assert.Single(document.View.GetText(0).Find("1st and 2nd of"));
    }

    [Fact]
    public void FarBesideTheEndOfALineThatLineIsMeant()
    {
        // Two columns. In the left one a long line and a short one, and in the right one two long ones.
        const string words = "aaaaaaaaaa\nbb\ncccccccccc\ndddddddddd";
        var starts = new[] { (0, 10d, 10d), (11, 10d, 24d), (14, 120d, 10d), (25, 120d, 24d) };
        var areas = Enumerable.Range(0, words.Length).Select(i => starts.Last(one => one.Item1 <= i) is var (at, x, y) && words[i] != '\n' ? new RectD(x + (i - at) * 10, y, x + (i - at) * 10 + 10, y + 12) : default).ToArray();
        var text = new PageText(words, areas);
        Assert.Equal(13, text.PlaceAt(new PointD(100, 30)));
        Assert.Equal(13, text.PlaceAt(new PointD(60, 30)));
        Assert.Equal(25, text.PlaceAt(new PointD(117, 30)));
        Assert.Equal(35, text.PlaceAt(new PointD(300, 30)));
        // Below a short line, and with the end of the longer one above it nearer than its own.
        Assert.Equal(13, text.PlaceAt(new PointD(105, 41)));
        Assert.Equal(35, text.PlaceAt(new PointD(240, 41)));
        Assert.Equal(5, text.PlaceAt(new PointD(61, 15)));
    }

    [Theory]
    [InlineData("Rent 12,940.75 a month.", 8, "12,940.75")]
    [InlineData("Rent 12,940.75 a month.", 7, "12,940.75")]
    [InlineData("Rent 940. Then", 6, "940")]
    [InlineData("Rent 940. Then", 8, ".")]
    public void ANumberIsOneWord(string text, int at, string word)
    {
        var (start, length) = new PageText(text, new RectD[text.Length]).WordAt(at);
        Assert.Equal(word, text.Substring(start, length));
    }

    [Fact]
    public void RepairsAFileWithoutATable()
    {
        var broken = Samples.Pdf(["<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 1/Kids[3 0 R]>>", "<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 100]>>"], withTable: false);
        Assert.Throws<PdfFormatException>(() => PdfFile.Load(new MemorySource(broken)));
        using var document = Samples.Open(broken);
        document.Change("Turn", edit => Editing.Pages.Rotate(edit, document.PageList[0], 90));
        Assert.Equal((100, 200), document.View.GetSize(0));
        using var again = Samples.Open(document.Bytes());
        Assert.Equal((100, 200), again.View.GetSize(0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RescuesWhatIsLeftOfHalfAFile(bool packed)
    {
        var data = Samples.Pages("One", "Two", "Three");
        if (packed)
            data = PdfWriter.ToBytes(PdfFile.Load(new MemorySource(data)));
        // In the middle of the last page's text, or of the table.
        int end = packed ? data.AsSpan().LastIndexOf("/XRef"u8) : data.AsSpan().IndexOf("(Three)"u8);
        using var document = Samples.Open(data[..end]);
        Assert.Equal(["One", "Two"], document.Texts()[..2]);
        Assert.Equal((true, packed ? 0 : 1), (document.IsIncomplete, document.LostPages));
        document.Change("Turn", edit => Editing.Pages.Rotate(edit, document.PageList[0], 90));
        using var again = Samples.Open(document.Bytes());
        Assert.Equal(3, again.View.PageCount);
        Assert.False(again.IsIncomplete);
    }

    [Fact]
    public void RepairsAWrongTable()
    {
        // As after a mail program that changed the ends of the lines.
        var text = Encoding.Latin1.GetString(Samples.Pages("One", "Two")).Replace("%PDF-1.6\n", "%PDF-1.6\r\n\r\n");
        using var document = Samples.Open(Encoding.Latin1.GetBytes(text));
        document.Change("Delete", edit => Editing.Pages.Set(edit, [document.PageList[1]]));
        Assert.Equal(["Two"], document.Texts());
    }

    [Theory]
    [InlineData("")]
    [InlineData("This is no PDF at all.")]
    [InlineData("%PDF-1.7\n%%EOF")]
    public void SaysWhenAFileIsNoPdf(string content) =>
        Assert.Throws<PdfFormatException>(() => Samples.Open(Encoding.ASCII.GetBytes(content)));

    [Fact]
    public void NeverCrashesOnBrokenFiles()
    {
        var random = new Random(7);
        byte[][] files = [Samples.Pages("One", "Two"), Samples.Form(), Samples.Secrets(), PdfWriter.ToBytes(PdfFile.Load(new MemorySource(Samples.Form())))];
        for (int i = 0; i < 400; i++)
        {
            var data = (byte[])files[i % files.Length].Clone();
            for (int k = random.Next(1, 12); k > 0; k--)
                data[random.Next(data.Length)] = (byte)random.Next(256);
            if (i % 5 == 0)
                data = data[..random.Next(1, data.Length)];
            try
            {
                using var document = Samples.Open(data);
                document.View.GetText(0);
                document.View.DrawPage(0, 0.5);
                document.GetFields();
                document.Change("Turn", edit => Editing.Pages.Rotate(edit, document.PageList[0], 90));
                document.Bytes();
            }
            catch (Exception ex) when (ex is PdfFormatException or PasswordNeededException)
            {
                // Saying that it can't be read is fine.
            }
        }
    }

    [Fact]
    public void StopsDrawingWhenAsked()
    {
        using var document = Samples.Open(Samples.Pages("One"));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.False(document.View.Draw(0, 1, 0, 0, 400, 300, new byte[400 * 300 * 4], stop: stop));
    }

    [Fact]
    public void DrawsAPartLikeTheWhole()
    {
        using var document = Samples.Open(Samples.Pages("Hello there"));
        var whole = document.View.DrawPage(0, 2);
        var part = new byte[200 * 100 * 4];
        Assert.True(document.View.Draw(0, 2, 60, 150, 200, 100, part));
        for (int y = 0; y < 100; y++)
            Assert.True(whole.Pixels.AsSpan(((y + 150) * whole.Width + 60) * 4, 800).SequenceEqual(part.AsSpan(y * 800, 800)), $"Line {y}");
    }
}

public class PageRangesTests
{
    [Theory]
    [InlineData("1-3, 7", new[] { 0, 1, 2, 6 })]
    [InlineData("9-", new[] { 8, 9 })]
    [InlineData("-2", new[] { 0, 1 })]
    [InlineData("3-1", new[] { 2, 1, 0 })]
    [InlineData("4;4", new[] { 3, 3 })]
    public void Reads(string text, int[] pages) => Assert.Equal(pages, PageRanges.Read(text, 10));

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("11")]
    [InlineData("a")]
    [InlineData("1-2-3")]
    [InlineData("-")]
    public void RefusesWhatItDoesNotUnderstand(string text) => Assert.Null(PageRanges.Read(text, 10));

    [Fact]
    public void Writes() => Assert.Equal("1-3, 5, 8-9", PageRanges.Write([0, 1, 2, 4, 7, 8]));
}
