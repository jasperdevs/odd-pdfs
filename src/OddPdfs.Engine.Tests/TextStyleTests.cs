using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Viewing;
using static OddPdfs.Engine.Tests.TextLineTests;

namespace OddPdfs.Engine.Tests;

/// <summary>Another color, size, font, or place for text that is a part of a page.</summary>
public class TextStyleTests
{
    private const string Three = "BT /F1 12 Tf 40 250 Td (Above) Tj 0 -20 Td (The rent is 940 euros) Tj 0 -20 Td (Below) Tj ET";
    private const string Paragraph = "BT /F1 12 Tf 14 TL 40 250 Td (Anyone who lives in the town can have a card, and it) Tj T* (does not cost anything. You need a letter that shows) Tj T* (where you live, and a picture of yourself.) Tj 0 -30 Td (Another paragraph) Tj ET";

    private static TextChange Style(PdfDocument document, string line, TextStyle style, bool isParagraph = false, (int, int)? range = null, string? text = null) =>
        document.StyleText("Look", 0, document.GetTextLines(0).First(other => other.Text == line), style, text, isParagraph, range);

    private static TextLine Line(PdfDocument document, string text) => document.GetTextLines(0).First(line => line.Text == text);

    private static uint ColorOf(PdfDocument document, RectD area) => document.View.LookOf(0, area).Color & 0xFFFFFF;

    [Fact]
    public void AnotherColor()
    {
        using var document = Samples.Open(Page(Three));
        var change = Style(document, "The rent is 940 euros", new TextStyle { Color = new Ink(200, 0, 0) });
        Assert.False(change.UsesOtherFont || change.IsTooLong || change.IsCut);
        using var saved = Samples.Open(document.Bytes());
        Assert.Equal(["Above", "The rent is 940 euros", "Below"], Lines(saved));
        Assert.Equal(0xC80000u, ColorOf(saved, Line(saved, "The rent is 940 euros").Area));
        Assert.Equal(0u, ColorOf(saved, Line(saved, "Below").Area));
        // The words can be changed afterwards, and keep the color.
        Change(saved, "The rent is 940 euros", "The rent is 1,120 euros");
        Assert.Equal(0xC80000u, ColorOf(saved, Line(saved, "The rent is 1,120 euros").Area));
        document.Undo();
        Assert.Equal(0u, ColorOf(document, Line(document, "The rent is 940 euros").Area));
    }

    [Fact]
    public void InAFileThatWritesNoSpaces()
    {
        using var document = Samples.Open(Page("q 0 0 0 rg\nBT\n40 250 Td /F1 12 Tf[(The)-250(rent)]TJ\nET\nQ"));
        Style(document, "The rent", new TextStyle { Color = new Ink(200, 0, 0) });
        Assert.Equal(0xC80000u, ColorOf(document, Line(document, "The rent").Area));
    }

    [Fact]
    public void AnotherSizeAndPlace()
    {
        using var document = Samples.Open(Page(Three));
        var before = Line(document, "The rent is 940 euros");
        Style(document, before.Text, new TextStyle { Size = 18 });
        var after = Line(document, before.Text);
        Assert.Equal(18, after.Size, 0.05);
        Assert.Equal(before.Area.Left, after.Area.Left, 0.1);
        Assert.Equal(before.Area.Width * 1.5, after.Area.Width, 0.5);
        Style(document, before.Text, new TextStyle { Right = 100, Down = 60 });
        var moved = Line(document, before.Text);
        Assert.Equal(after.Area.Left + 100, moved.Area.Left, 0.1);
        Assert.Equal(after.Area.Top + 60, moved.Area.Top, 0.1);
        Assert.Equal(["Above", "Below", before.Text], Lines(document));
    }

    [Fact]
    public void BoldInTheFontOfTheFileOrOneLikeIt()
    {
        using var document = Samples.Open(Page(Three));
        double thin = Line(document, "The rent is 940 euros").Area.Width;
        Assert.True(Style(document, "The rent is 940 euros", new TextStyle { IsBold = true }).UsesOtherFont);
        var line = Line(document, "The rent is 940 euros");
        Assert.True(document.View.LookOf(0, line.Area).IsBold);
        Assert.InRange(line.Area.Width, thin + 1, thin * 1.2);
        // What is typed into it later is bold too, also after a space.
        Change(document, line.Text, "The rent is now here");
        Assert.True(document.View.LookOf(0, document.View.GetText(0).Areas[document.View.GetText(0).Text.IndexOf("here", StringComparison.Ordinal)]).IsBold);
        document.Undo();
        // And back again.
        Style(document, line.Text, new TextStyle { IsBold = false });
        Assert.Equal(thin, Line(document, line.Text).Area.Width, 0.1);

        using var own = Samples.Open(Page(Three, "/Resources<</Font<</F1 3 0 R/B1 7 0 R>>>>", "<</Type/Font/Subtype/Type1/BaseFont/Helvetica-Bold/Encoding/WinAnsiEncoding>>"));
        Assert.False(Style(own, "The rent is 940 euros", new TextStyle { IsBold = true }).UsesOtherFont);
        Assert.True(own.View.LookOf(0, Line(own, "The rent is 940 euros").Area).IsBold);
    }

    [Fact]
    public void OnlySomeOfTheWords()
    {
        using var document = Samples.Open(Page(Three));
        double width = Line(document, "The rent is 940 euros").Area.Width;
        Style(document, "The rent is 940 euros", new TextStyle { IsBold = true, Color = new Ink(0, 0, 220) }, range: (12, 3));
        var line = Line(document, "The rent is 940 euros");
        var text = document.View.GetText(0);
        int at = text.Text.IndexOf("940", StringComparison.Ordinal);
        Assert.Equal(0x0000DCu, ColorOf(document, text.Areas[at].Union(text.Areas[at + 2])));
        Assert.Equal(0u, ColorOf(document, text.Areas[at + 5].Union(text.Areas[at + 8])));
        Assert.Equal(width, line.Area.Width, 1);
    }

    [Fact]
    public void AParagraphIsWrappedAgain()
    {
        using var document = Samples.Open(Page(Paragraph));
        var before = document.GetTextLines(0);
        var paragraph = document.GetParagraph(0, before[1]);
        Assert.Equal(before.Take(3).Select(line => line.Text), paragraph.Select(line => line.Text));
        var change = Style(document, before[1].Text, new TextStyle { Size = 15 }, isParagraph: true);
        Assert.False(change.IsTooLong || change.IsCut);
        var after = document.GetTextLines(0);
        Assert.Equal("Another paragraph", after[^1].Text);
        Assert.Equal(string.Join(' ', before.Take(3).Select(line => line.Text)), string.Join(' ', after.SkipLast(1).Select(line => line.Text)));
        Assert.InRange(after.Count, 5, 6);
        double edge = before.Max(line => line.Area.Right);
        Assert.All(after.SkipLast(1), line => Assert.True(line.Area.Right < edge + 1 && Math.Abs(line.Size - 15) < 0.05));
        // What is below made room.
        Assert.True(after[^1].Area.Top > before[^1].Area.Top + 10);
        // Smaller again.
        Style(document, after[0].Text, new TextStyle { Size = 12 }, isParagraph: true);
        Assert.Equal(string.Join(' ', before.Select(line => line.Text)), string.Join(' ', Lines(document)));
    }

    [Fact]
    public void WhatHasRoomEnoughStaysWhereItIs()
    {
        using var document = Samples.Open(Page(Paragraph.Replace("0 -30 Td (Another paragraph)", "0 -160 Td (Page 1)", StringComparison.Ordinal)));
        var before = Line(document, "Page 1");
        Style(document, document.GetTextLines(0)[0].Text, new TextStyle { Size = 15 }, isParagraph: true);
        Assert.Equal(before.Area.Top, Line(document, "Page 1").Area.Top, 0.01);
    }

    [Fact]
    public void AParagraphMovesWithItsLines()
    {
        using var document = Samples.Open(Page(Paragraph));
        var before = document.GetTextLines(0);
        Style(document, before[0].Text, new TextStyle { Right = 20, Down = 120, Color = new Ink(0, 120, 0) }, isParagraph: true);
        var after = document.GetTextLines(0);
        Assert.Equal(before.Count, after.Count);
        foreach (var line in before.Take(3))
        {
            var now = after.First(other => other.Text == line.Text);
            Assert.Equal(line.Area.Left + 20, now.Area.Left, 0.1);
            Assert.Equal(line.Area.Top + 120, now.Area.Top, 0.1);
        }
    }

    [Fact]
    public void UnderlinesAndLinksGoAlong()
    {
        using var document = Samples.Open(Page(Three + " 40 228 112 0.7 re f"));
        document.Change("Link", edit => Links.Add(edit, document.PageList[0], document.View.GetShape(0), new RectD(40, 60, 100, 73), "https://example.com/"));
        var line = Line(document, "The rent is 940 euros");
        var rule = Assert.Single(line.Rules);
        Style(document, line.Text, new TextStyle { Size = 18, Color = new Ink(200, 0, 0), Down = 80 });
        var now = Line(document, line.Text);
        Assert.Equal(rule.Box.Width * 1.5, Assert.Single(now.Rules).Box.Width, 0.5);
        var link = Assert.Single(document.View.GetLinks(0));
        Assert.Equal(90, link.Area.Width, 1);
        Assert.InRange(link.Area.Top, 130, 150);
    }

    [Theory]
    [InlineData("q 0.5 0 0 0.5 0 0 cm BT /F1 24 Tf 80 500 Td (Turned) Tj 200 0 Td (Rest) Tj ET Q")]
    [InlineData("BT 0 1 -1 0 100 100 Tm /F1 12 Tf (Turned) Tj 100 0 Td (Rest) Tj ET")]
    [InlineData("q 1 0 0 -1 0 300 cm BT 1 0 0 -1 40 50 Tm /F1 12 Tf (Turned) Tj 100 0 Td (Rest) Tj ET Q")]
    [InlineData("BT 1 0 0.3 1 40 250 Tm /F1 12 Tf 2 Tc 90 Tz (Turned) Tj 100 0 Td (Rest) Tj ET")]
    public void InEveryDirection(string content)
    {
        using var document = Samples.Open(Page(content));
        var (line, rest) = (Line(document, "Turned"), Line(document, "Rest"));
        Style(document, "Turned", new TextStyle { Right = 30, Down = 20 });
        var now = Line(document, "Turned");
        Assert.Equal(line.Area.Left + 30, now.Area.Left, 0.2);
        Assert.Equal(line.Area.Top + 20, now.Area.Top, 0.2);
        Style(document, "Turned", new TextStyle { Size = 6, IsBold = true });
        Assert.Equal(6, Line(document, "Turned").Size, 0.05);
        Assert.Equal(rest.Area.Left, Line(document, "Rest").Area.Left, 0.1);
        Assert.Equal(rest.Area.Top, Line(document, "Rest").Area.Top, 0.1);
    }

    [Fact]
    public void OtherWordsAtTheSameTime()
    {
        using var document = Samples.Open(Page(Three));
        Style(document, "The rent is 940 euros", new TextStyle { Kind = LetterKind.Serif, Size = 14 }, text: "The rent is 1,120 euros");
        Assert.Equal(["Above", "The rent is 1,120 euros", "Below"], Lines(document));
        Assert.True(document.View.LookOf(0, Line(document, "The rent is 1,120 euros").Area).HasSerifs);
    }

    [Fact]
    public void SaysWhenItRunsIntoSomething()
    {
        const string page = "BT /F1 12 Tf 40 250 Td (The rent) Tj 80 0 Td (Beside it) Tj ET";
        using var document = Samples.Open(Page(page));
        Assert.True(Style(document, "The rent", new TextStyle { Size = 24 }).IsTooLong);
        using var other = Samples.Open(Page(page));
        Assert.True(Style(other, "Beside it", new TextStyle { Right = 260 }).IsCut);
    }
}
