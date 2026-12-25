using OddPdfs.Engine.Editing;

namespace OddPdfs.Engine.Tests;

/// <summary>Changing the text that is a part of a page.</summary>
public class TextLineTests
{
    private const string Fonts = "/Resources<</Font<</F1 3 0 R/F2 6 0 R>>>>";

    internal static byte[] Page(string content, string about = "", params string[] more) => Samples.Pdf(
    [
        "<</Type/Catalog/Pages 2 0 R>>",
        "<</Type/Pages/Count 1/Kids[4 0 R]>>",
        "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
        $"<</Type/Page/Parent 2 0 R/MediaBox[0 0 400 300]{(about.Contains("/Resources", StringComparison.Ordinal) ? "" : Fonts)}{about}/Contents 5 0 R>>",
        Samples.Stream(content),
        "<</Type/Font/Subtype/Type1/BaseFont/Times-Roman/Encoding/WinAnsiEncoding>>",
        .. more
    ]);

    internal static string[] Lines(PdfDocument document) => [.. document.GetTextLines(0).Select(line => line.Text)];

    internal static TextChange Change(PdfDocument document, string from, string to) =>
        document.ChangeText("Change", 0, document.GetTextLines(0).Single(line => line.Text == from), to);

    [Fact]
    public void FindsTheLines()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 40 250 Td (The first line) Tj 0 -20 Td [(The sec)20(ond)-250(line)] TJ 200 0 Td (Beside it) Tj /F2 12 Tf 1 0 0 1 40 200 Tm 14 TL (Third) Tj (Fourth) ' ET"));
        Assert.Equal(["The first line", "The second line", "Beside it", "Third", "Fourth"], Lines(document));
        var first = document.GetTextLines(0)[0];
        Assert.Equal(TextProblem.None, first.Problem);
        Assert.InRange(first.Area.Left, 39.5, 40.5);
        Assert.InRange(first.Area.Bottom, 50, 54);
        Assert.InRange(first.Room, 270, 300);
    }

    [Theory]
    [InlineData("The rent is 940 euros", "The rent is 1,120 euros")]
    [InlineData("The rent is 940 euros", "Rent: 940 euros")]
    [InlineData("The rent is 940 euros", "The rent is 940 euros a month")]
    [InlineData("The rent is 940 euros", "The rent")]
    [InlineData("The rent is 940 euros", "Something else altogether")]
    [InlineData("The rent is 940 euros", "X The rent is 940 euros")]
    public void ChangesOnlyThatLine(string from, string to)
    {
        using var document = Samples.Open(Page($"BT /F1 12 Tf 40 250 Td (Above) Tj 0 -20 Td ({from}) Tj 0 -20 Td (Below) Tj ET 1 0 0 rg 40 100 50 50 re f"));
        var change = Change(document, from, to);
        Assert.False(change.UsesOtherFont);
        Assert.False(change.IsTooLong);
        using var saved = Samples.Open(document.Bytes());
        Assert.Equal(["Above", to, "Below"], Lines(saved));
        Assert.Equal((255, 0, 0), saved.ColorAt(0, 60, 180));
        document.Undo();
        Assert.Equal(["Above", from, "Below"], Lines(document));
    }

    [Fact]
    public void SaysWhatReplacingLeft()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 40 250 Td (An old boat and an old) Tj 0 -14 Td (boat again, as pho-) Tj 0 -14 Td (tographed) Tj ET"));
        var (count, left, _) = document.ReplaceText("Replace", "old boat", "old boot", [0]);
        Assert.Equal(1, count);
        Assert.Equal((0, TextProblem.Apart), Assert.Single(left));
        (count, left, _) = document.ReplaceText("Replace", "photographed", "seen", [0]);
        Assert.Equal(0, count);
        Assert.Equal((0, TextProblem.Apart), Assert.Single(left));
        Assert.Equal((0, 0), (document.ReplaceText("Replace", "again", "too", [0]).Left.Count, document.ReplaceText("Replace", "nowhere", "too", [0]).Left.Count));
    }

    /// <summary>As LaTeX makes them without its newer fonts: every letter is a picture, and "ffi" has the number 30.</summary>
    [Fact]
    public void FindsWordsWhoseLettersArePictures()
    {
        string letters = "<</Type/Font/Subtype/Type3/FontBBox[0 -2 8 8]/FontMatrix[0.1 0 0 0.1 0 0]/FirstChar 27/LastChar 122/Widths[" + string.Join(' ', Enumerable.Repeat("6", 96)) + "]/Encoding<</Differences[27/a27/a28/a29/a30/a31 97" + string.Concat(Enumerable.Range(97, 26).Select(code => $"/a{code}")) + "]>>/CharProcs<<"
            + string.Concat(Enumerable.Range(27, 5).Concat(Enumerable.Range(97, 26)).Select(code => $"/a{code} 8 0 R")) + ">>/Resources<<>>>>";
        using var document = Samples.Open(Page("BT /T 12 Tf 40 250 Td (e\\036cient) Tj 0 -20 Td (a\\033ord \\034rst) Tj 0 -20 Td (plain) Tj ET", "/Resources<</Font<</T 7 0 R>>>>", letters, Samples.Stream("6 0 0 0 5 7 d1 0 0 5 7 re f")));
        var text = document.View.GetText(0);
        Assert.Contains("efficient", text.Text);
        Assert.Contains("afford", text.Text);
        Assert.Contains("first", text.Text);
        Assert.Equal(text.Text.Length, text.Areas.Length);
        Assert.Single(text.Find("efficient", wholeWords: true));
        Assert.False(text.Areas[text.Text.IndexOf("ffi", StringComparison.Ordinal) + 1].IsEmpty);
        var (count, left, _) = document.ReplaceText("Replace", "plain", "simple", [0]);
        Assert.Equal(0, count);
        Assert.Equal((0, TextProblem.UnknownLetters), Assert.Single(left));
    }

    [Fact]
    public void WhatFollowsMovesAlongAndWhatIsBesideItStays()
    {
        // Pieces in several commands, a jump to another column in the same one, and text after it that has no place of its own.
        using var document = Samples.Open(Page("BT /F1 12 Tf 40 250 Td (One ) Tj /F2 12 Tf (two) Tj /F1 12 Tf [( three)-9000(Column)] TJ ( end) Tj 0 -20 Td (Next) Tj ET"));
        Assert.Equal(["One two three", "Column end", "Next"], Lines(document));
        double column = document.GetTextLines(0)[1].Area.Left, three = document.View.GetText(0).Areas[8].Left;
        Change(document, "One two three", "One twenty three");
        Assert.Equal(["One twenty three", "Column end", "Next"], Lines(document));
        Assert.Equal(column, document.GetTextLines(0)[1].Area.Left, 0.05);
        Assert.True(document.View.GetText(0).Areas[11].Left > three + 10);
    }

    [Theory]
    // The numbers of a table end at the same place, also when all of them are as wide.
    [InlineData("230.50", "12230.50", 1, "Price", "1.00", "230.50", "45.00")]
    [InlineData("230.50", "230", 1, "Total price", "130.50", "230.50", "999.99")]
    [InlineData("$230.50", "$1,230.50", 1, "$130.50", "$230.50", "$330.75")]
    // Something else in the middle of a line, with letters that move to both sides.
    [InlineData("A wedding", "A big wedding", 0.5, "Jane and John", "A wedding", "Saturday")]
    // Codes of the same length begin at the same place.
    [InlineData("1002", "10025", 0, "1001", "1002", "1003")]
    public void NumbersKeepTheirEndAndTitlesTheirMiddle(string from, string to, double side, params string[] lines)
    {
        const double Place = 250;
        double Width(string text) { using var one = Samples.Open(Page($"BT /F1 12 Tf 40 250 Td ({text}) Tj ET")); return one.GetTextLines(0)[0].Area.Width; }
        string number(double value) => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
        string content = string.Concat(lines.Select((text, i) => $"BT /F1 12 Tf 60 {250 - 20 * i} Td (Row {(char)('A' + i)}{new string('m', i)}) Tj ET BT /F1 12 Tf {number(Place - Width(text) * side)} {250 - 20 * i} Td ({text}) Tj ET\n"));
        using var document = Samples.Open(Page(content));
        var before = document.GetTextLines(0);
        Assert.False(Change(document, from, to).IsTooLong);
        var after = document.GetTextLines(0);
        Assert.Equal([.. before.Select(line => line.Text == from ? to : line.Text)], after.Select(line => line.Text));
        for (int i = 0; i < before.Count; i++)
        {
            double hold = before[i].Text == from ? side : 0;
            Assert.Equal(before[i].Area.Left + before[i].Area.Width * hold, after[i].Area.Left + after[i].Area.Width * hold, 0.1);
        }

        Assert.Equal(to, string.Concat(document.View.GetText(0).Text.Split('\n', '\r').Where(line => line.Contains(to, StringComparison.Ordinal)).Select(_ => to).Take(1)));
    }

    [Fact]
    public void ATitleStaysInTheMiddleOfThePageAndAParagraphAtItsBeginning()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 186.33 250 Td (Hello) Tj ET " + "BT /F1 12 Tf 60 200 Td (The first line starts further) Tj ET BT /F1 12 Tf 40 186 Td 1.2 Tw (in than all the others do it) Tj ET"));
        var before = document.GetTextLines(0)[0].Area;
        Change(document, "Hello", "Hello again");
        Assert.Equal(before.Middle.X, document.GetTextLines(0)[0].Area.Middle.X, 0.3);
        double left = document.GetTextLines(0)[1].Area.Left;
        Change(document, "The first line starts further", "The first line starts a little further");
        Assert.Equal(left, document.GetTextLines(0)[1].Area.Left, 0.05);
    }

    [Fact]
    public void AWordCanGoAndAWholeLineToo()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 40 250 Td (One two) Tj (Gone) ' 0 -30 Td (Last) Tj ET"));
        document.ChangeText("Change", 0, document.GetTextLines(0)[^1], "");
        Assert.DoesNotContain("Last", Lines(document));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void WorksOnTurnedPages(int degrees)
    {
        using var document = Samples.Open(Samples.Turned(degrees));
        var line = Assert.Single(document.GetTextLines(0));
        Assert.Equal("Turned", line.Text);
        Assert.True(document.View.GetText(0).Areas.Where(area => !area.IsEmpty).All(area => line.Area.Grow(3).Contains(area.Middle)));
        document.ChangeText("Change", 0, line, "Turned over");
        Assert.Equal("Turned over", document.TextOf(0).Trim());
    }

    [Fact]
    public void LettersThatTheFontIsMissingComeFromAnother()
    {
        // This font says that it has only these letters.
        const string font = "<</Type/Font/Subtype/TrueType/BaseFont/ABCDEF+Arial/FirstChar 32/LastChar 122/Encoding/WinAnsiEncoding/FontDescriptor 8 0 R/ToUnicode 9 0 R/Widths[{0}]>>";
        string widths = string.Join(' ', Enumerable.Range(32, 91).Select(code => "abc ".Contains((char)code) ? "556" : "0"));
        using var document = Samples.Open(Page("BT /F3 12 Tf 40 250 Td (abc cab) Tj ET", "/Resources<</Font<</F3 7 0 R>>>>", string.Format(System.Globalization.CultureInfo.InvariantCulture, font, widths),
            "<</Type/FontDescriptor/FontName/ABCDEF+Arial/Flags 32/Ascent 905/Descent -212/ItalicAngle 0/StemV 80/CapHeight 700/FontBBox[0 -200 1000 900]>>",
            Samples.Stream("1 begincodespacerange <00> <FF> endcodespacerange 2 beginbfchar <20> <0020> <61> <0061> endbfchar 1 beginbfrange <62> <63> <0062> endbfrange")));
        Assert.False(Change(document, "abc cab", "abc cba").UsesOtherFont);
        Assert.True(Change(document, "abc cba", "abc xyz cba").UsesOtherFont);
        Assert.Equal(["abc xyz cba"], Lines(document));
        // A word is in one font, also when only one of its letters is missing.
        Assert.Equal(1, document.GetTextLines(0)[0].Cells.Skip(4).Take(3).Select(cell => cell.Show!.FontName).Distinct().Count());
        Change(document, "abc xyz cba", "abc xyz cxba");
        var cells = document.GetTextLines(0)[0].Cells;
        Assert.Single(cells.Skip(8).Select(cell => cell.Show!.FontName).Distinct());
        Assert.NotEqual(cells[0].Show!.FontName, cells[8].Show!.FontName);
        document.Undo();
        var problem = Assert.Throws<TextProblemException>(() => Change(document, "abc xyz cba", "abc \u0416 cba"));
        Assert.Equal((TextProblem.MissingLetter, "\u0416"), (problem.Problem, problem.Letter));
        Assert.Equal(["abc xyz cba"], Lines(document));
    }

    [Fact]
    public void SaysWhyALineStays()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 3 Tr 40 250 Td (Behind a scan) Tj 0 Tr 0 -20 Td (Twice) Tj ET BT /F1 12 Tf 40.3 230 Td (Twice) Tj ET q /Look Do Q q 1 0 0 1 0 -40 cm /Look Do Q /Span <</ActualText (Other)>> BDC BT /F1 12 Tf 40 80 Td (Words) Tj ET EMC",
            "/Resources<</Font<</F1 3 0 R>>/XObject<</Look 7 0 R>>>>", Samples.Stream("BT /F1 12 Tf 40 200 Td (In two places) Tj ET", "/Type/XObject/Subtype/Form/BBox[0 0 400 300]/Resources<</Font<</F1 3 0 R>>>>")));
        var problems = document.GetTextLines(0).Select(line => line.Problem).ToList();
        Assert.Equal([TextProblem.Hidden, TextProblem.Special, TextProblem.Shared, TextProblem.Shared, TextProblem.Special], problems);
        Assert.Throws<TextProblemException>(() => document.ChangeText("Change", 0, document.GetTextLines(0)[0], "New"));
        Assert.False(document.CanUndo);
    }

    [Fact]
    public void TextInAFormThatIsShownOnceCanBeChanged()
    {
        using var document = Samples.Open(Page("q 1 0 0 1 10 10 cm /Look Do Q", "/Resources<</XObject<</Look 7 0 R>>>>", Samples.Stream("BT /F1 12 Tf 40 200 Td (In a form) Tj ET", "/Type/XObject/Subtype/Form/BBox[0 0 400 300]/Resources<</Font<</F1 3 0 R>>>>")));
        Change(document, "In a form", "In another form");
        using var saved = Samples.Open(document.Bytes());
        Assert.Equal(["In another form"], Lines(saved));
    }

    [Fact]
    public void ASmallNumberGoesAlong()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 40 250 Td (Words) Tj /F1 7 Tf 5 Ts (1) Tj /F1 12 Tf 0 Ts ( and more) Tj ET"));
        double before = document.View.GetText(0).Areas[5].Left;
        Change(document, "Words1 and more", "Many words1 and more");
        Assert.True(document.View.GetText(0).Areas.Zip(document.TextOf(0)).First(letter => letter.Second == '1').First.Left > before + 15);
    }

    [Fact]
    public void SaysWhenALineIsTooLong()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 40 250 Td (Short) Tj 100 0 Td (Beside) Tj -100 -14 Td (Below) Tj ET"));
        Assert.True(Change(document, "Short", "Not short at all any more").IsTooLong);
        document.Undo();
        // With empty paper below, the last words go there.
        Assert.False(Change(document, "Below", "Below, with " + string.Join(' ', Enumerable.Repeat("more", 20))).IsTooLong);
        Assert.Equal(5, Lines(document).Length);
    }

    /// <summary>A paragraph as other programs write it: every line ends where the next word has no room.</summary>
    private const string Paragraph = "BT /F1 12 Tf 14 TL 40 250 Td (Our library is open on every day of the week, also) Tj T* (on holidays. You can borrow ten books for a month) Tj T* (and give them back at any of our four houses.) Tj T* T* (Ask us for a card.) Tj ET";

    [Fact]
    public void WordsWithoutRoomGoOnInTheNextLine()
    {
        using var document = Samples.Open(Page(Paragraph));
        var change = Change(document, "Our library is open on every day of the week, also", "Our big old library is open on every day of the week, also");
        Assert.False(change.IsTooLong);
        var lines = Lines(document);
        Assert.Equal("Our big old library is open on every day of the week, also on holidays. You can borrow ten books for a month and give them back at any of our four houses. Ask us for a card.", string.Join(' ', lines));
        // The last word has a line of its own now, and what follows is as far away as before.
        Assert.Equal(["houses.", "Ask us for a card."], lines[^2..]);
        Assert.Equal(28, document.GetTextLines(0)[^1].Area.Top - document.GetTextLines(0)[^2].Area.Top, 0.6);
        Assert.All(document.GetTextLines(0), line => Assert.True(line.Area.Right < 330));
        using var saved = Samples.Open(document.Bytes());
        Assert.Equal(lines, Lines(saved));
        document.Undo();
        Assert.StartsWith("Our library", Lines(document)[0], StringComparison.Ordinal);
    }

    [Fact]
    public void TheLinesOfACellStay()
    {
        // The cell is hardly wider than its number, so its lower line could be an underline.
        using var document = Samples.Open(Page("BT /F1 12 Tf 42 250 Td (940.00) Tj 80 0 Td (Rent) Tj ET 40 247 41 0.8 re f 81 247 60 0.8 re f 40 265 101 0.8 re f 40 247 0.8 18 re f 81 247 0.8 18 re f"));
        Assert.Empty(document.GetTextLines(0)[0].Rules);
        double Ink() => document.InkIn(0, new RectD(38, 52.2, 145, 55));
        double before = Ink();
        Change(document, "940.00", "1,940.00");
        Assert.Equal(before, Ink(), 0.01);
    }

    [Fact]
    public void WhatHasNoRoomInTheLastLineGetsALineOfItsOwn()
    {
        using var document = Samples.Open(Page(Paragraph + " 1 0 0 rg 40 60 50 50 re f"));
        var change = Change(document, "Ask us for a card.", "Ask us for a card. It costs nothing, and we send it to your home when you can not come to us. Children need a letter from their parents.");
        Assert.False(change.IsTooLong);
        var lines = document.GetTextLines(0);
        Assert.Equal(6, lines.Count);
        Assert.EndsWith("a letter from their parents.", string.Join(' ', lines.Select(line => line.Text)), StringComparison.Ordinal);
        Assert.All(lines, line => Assert.InRange(line.Area.Left, 38, 42));
        Assert.All(lines, line => Assert.True(line.Area.Right < 330));
        // The lines keep the same distance.
        Assert.Equal(14, lines[4].Area.Top - lines[3].Area.Top, 1);
        // Nothing is written over the red square, so then the line is too long.
        Assert.True(Change(document, lines[5].Text, string.Join(' ', Enumerable.Repeat("There is much more to say about this.", 9))).IsTooLong);
    }

    [Theory]
    // An address: the next line is no part of it.
    [InlineData("BT /F1 12 Tf 14 TL 40 250 Td (12 Long Street) Tj T* (Springfield) Tj T* (Dear Sam,) Tj ET", "12 Long Street", "12 Very Long Street, second house", 3)]
    // A table: there is something beside it.
    [InlineData("BT /F1 12 Tf 14 TL 40 250 Td (Apples) Tj T* (Bananas) Tj T* (Pears) Tj ET BT /F1 12 Tf 14 TL 200 250 Td (12.50) Tj T* (8.00) Tj T* (3.20) Tj ET", "Bananas", "Bananas from the island", 6)]
    public void OtherLinesStayWhereTheyAre(string content, string from, string to, int count)
    {
        using var document = Samples.Open(Page(content));
        var before = Lines(document);
        Change(document, from, to);
        Assert.Equal(before.Select(line => line == from ? to : line), Lines(document));
        Assert.Equal(count, before.Length);
    }

    [Fact]
    public void WhatIsBelowMovesDownWhenThereIsNoRoom()
    {
        // A list. What follows is another item, then something drawn and a link, and far below the number of the page.
        using var document = Samples.Open(Page("BT /F1 12 Tf 14 TL 40 250 Td (- Bring your own cup, a warm coat, and a small bag) Tj T* (- Tell us before the start whether you can come or not) Tj T* (- Pay at the door) Tj ET 0.5 w 40 205 m 200 205 l S q 0.5 0 0 0.5 0 0 cm 1 0 0 rg 100 340 60 40 re f Q BT /F1 12 Tf 40 20 Td (Page 1) Tj ET"));
        document.Change("link", edit => Links.Add(edit, document.PageList[0], document.View.GetShape(0), new RectD(40, 72, 200, 84), "https://example.com/"));
        var before = document.GetTextLines(0);
        double red = document.InkIn(0, new RectD(50, 109, 80, 131));
        Assert.False(Change(document, before[0].Text, "- Bring your own cup, a very warm coat, and a small bag for it all").IsTooLong);
        var lines = document.GetTextLines(0);
        Assert.Equal(["- Bring your own cup, a very warm coat, and a small bag for it all", before[1].Text, before[2].Text, "Page 1"], [lines[0].Text + " " + lines[1].Text, .. lines.Skip(2).Select(line => line.Text)]);
        // Below the words, and not below the dash.
        Assert.Equal(lines[0].Cells[2].Start, lines[1].Start, 0.1);
        Assert.All(lines.Skip(2).Take(2).Zip(before.Skip(1)), pair => Assert.Equal(14, pair.First.Area.Top - pair.Second.Area.Top, 0.6));
        Assert.Equal(before[3].Area, lines[4].Area);
        Assert.Equal(red, document.InkIn(0, new RectD(50, 123, 80, 145)), red * 0.05);
        Assert.Equal(86, document.View.GetLinks(0).Single().Area.Top, 0.6);
        // Once more, with lines that moved already.
        Assert.False(Change(document, lines[1].Text, lines[1].Text + " " + string.Join(' ', Enumerable.Repeat("the things that you need", 3))).IsTooLong);
        Assert.Equal(6, document.GetTextLines(0).Count);
        using var saved = Samples.Open(document.Bytes());
        Assert.Equal(Lines(document), Lines(saved));
    }

    [Fact]
    public void WhatStandsBesideStaysWhereItIs()
    {
        // Two columns: only the one with the change moves.
        using var document = Samples.Open(Page("BT /F1 12 Tf 14 TL 40 250 Td (The town opens a) Tj T* (new house for all) Tj T* (of its people, and) Tj T* (also for all of) Tj T* (its books.) Tj 0 -24 Td (It is a big one.) Tj ET BT /F1 12 Tf 14 TL 180 250 Td (Volunteers meet) Tj T* (on Thursday) Tj T* (in the evening,) Tj T* (with cake) Tj T* (and with tea) Tj T* (or milk) Tj T* (and sugar.) Tj ET"));
        var before = document.GetTextLines(0);
        Change(document, "its books.", "its books, its maps, and its old letters.");
        var lines = document.GetTextLines(0);
        Assert.Equal("also for all of its books, its maps, and its old letters. It is a big one.", string.Join(' ', lines.Where(line => line.Area.Left < 150).Skip(3).Select(line => line.Text)));
        Assert.All(lines, line => Assert.False(line.Area.Left < 150 && line.Area.Right > 150));
        foreach (var line in before.Where(line => line.Area.Left > 150))
            Assert.Equal(line.Area, lines.Single(other => other.Text == line.Text).Area);
        Assert.Equal(28, lines.Single(line => line.Text == "It is a big one.").Area.Top - before.Single(line => line.Text == "It is a big one.").Area.Top, 0.6);
    }

    [Fact]
    public void ALineUnderAWordGoesAlong()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 40 250 Td (Look at the plan before noon) Tj ET 0.6 w 102.8 248 m 125.5 248 l S 20 100 200 1 re f"));
        document.Change("link", edit => Links.Add(edit, document.PageList[0], document.View.GetShape(0), new RectD(100, 38, 125, 54), "https://example.com/"));
        var plan = document.GetTextLines(0)[0].Rules.Single().Box;
        Change(document, "Look at the plan before noon", "Have a look at the plan before noon");
        var line = document.GetTextLines(0)[0];
        double by = line.Area.Width - StandardFont.Width("Look at the plan before noon") * 12;
        Assert.Equal(plan.Left + by, Assert.Single(line.Rules).Box.Left, 0.2);
        Assert.Equal(plan.Width, line.Rules[0].Box.Width, 0.2);
        Assert.Equal(100 + by, document.View.GetLinks(0).Single().Area.Left, 0.2);
        // The word itself gets longer, and then it goes.
        Change(document, line.Text, "Have a look at the plannings before noon");
        Assert.True(document.GetTextLines(0)[0].Rules.Single().Box.Width > plan.Width + 20);
        Change(document, "Have a look at the plannings before noon", "Have a look at the before noon");
        Assert.Empty(document.GetTextLines(0)[0].Rules);
    }

    [Fact]
    public void ALineOfATableEndsTheRoom()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 40 250 Td (940.00) Tj ET 0.5 w 36 244 44 18 re S"));
        Assert.Equal(80 - document.GetTextLines(0)[0].End, document.GetTextLines(0)[0].Room, 0.1);
        Assert.True(Change(document, "940.00", "12,940.75").IsTooLong);
    }

    /// <summary>Two columns and three rows, with their lines drawn in the ways that programs do it.</summary>
    private static string Table(int way)
    {
        const string words = "BT /F1 12 Tf 46 246 Td (Wall paint, white) Tj 160 0 Td (3) Tj -160 -24 Td (Paint roller) Tj 160 0 Td (1) Tj -160 -24 Td (Sum) Tj 160 0 Td (4) Tj -166 -40 Td (Please pay within 14 days.) Tj ET ";
        double[] rows = [264, 240, 216, 192], columns = [40, 200, 240];
        string N(FormattableString text) => FormattableString.Invariant(text);
        string drawn = way switch
        {
            // A frame around every cell.
            0 => string.Concat(Enumerable.Range(0, 3).SelectMany(row => Enumerable.Range(0, 2).Select(column => N($"{columns[column]} {rows[row + 1]} {columns[column + 1] - columns[column]} 24 re S ")))),
            // All lines of the table at once.
            1 => string.Concat(rows.Select(row => N($"40 {row} m 240 {row} l "))) + string.Concat(columns.Select(column => N($"{column} 264 m {column} 192 l "))) + "S",
            // Thin boxes with a color, and a color behind the first row, in other coordinates.
            _ => "q 0.5 0 0 -0.5 0 300 cm 0.8 g 80 72 400 48 re f 0 g " + string.Concat(rows.Select(row => N($"80 {2 * (300 - row)} 400 1.6 re f "))) + string.Concat(columns.Select(column => string.Concat(Enumerable.Range(0, 3).Select(row => N($"{2 * column} {72 + 48 * row} 1.6 48 re f "))))) + "Q "
        };
        // What has a color behind it has to come later.
        return "0 G 0.8 w " + drawn + " 0 g " + words;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void TheRowOfATableGetsHigher(int way)
    {
        using var document = Samples.Open(Page(Table(way)));
        var others = document.GetTextLines(0).Where(line => line.Text != "Wall paint, white").ToDictionary(line => line.Text, line => line.Area);
        var change = Change(document, "Wall paint, white", "Wall paint, white, matte and washable");
        Assert.False(change.IsTooLong);
        var lines = document.GetTextLines(0);
        Assert.Contains(lines, line => line.Text == "washable" || line.Text == "and washable");
        Assert.All(lines.Where(line => line.Text.Contains("wash", StringComparison.Ordinal) || line.Text.StartsWith("Wall", StringComparison.Ordinal)), line => Assert.True(line.Area.Right < 200 && line.Area.Bottom < 75));
        // The number beside it stays, and the rows below go down together.
        Assert.Equal(others["3"].Top, lines.First(line => line.Text == "3").Area.Top, 0.01);
        double by = lines.First(line => line.Text == "Sum").Area.Top - others["Sum"].Top;
        Assert.InRange(by, 13, 16);
        foreach (string text in (string[])["Paint roller", "1", "4", "Please pay within 14 days."])
            Assert.Equal(others[text].Top + by, lines.First(line => line.Text == text).Area.Top, 0.05);
        // The upright lines have no gap, and the level ones are where the rows end now.
        foreach (double x in (double[])[40, 200, 240])
            for (double y = 40; y < 105; y += 4)
                Assert.True(document.InkIn(0, new RectD(x - 1, y, x + 2, y + 2)) > 0, $"{x} {y}");
        foreach (double y in (double[])[60 + by, 84 + by, 108 + by])
            Assert.True(document.InkIn(0, new RectD(100, y - 1.5, 110, y + 1.5)) > 0.1, $"{y}");
    }

    [Fact]
    public void ALineThatGetsTooWideWithItsNewLookGoesOnInItsParagraph()
    {
        PdfDocument Open() => Samples.Open(new Sheet().Text(11, 60, 100, "This agreement is between Maria Lopez, the owner, and Tom Baker, the tenant. Both").Text(11, 60, 115, "have read it and agree to what is written here.").Text(11, 60, 140, "Below it stays.").Pdf());
        using (var document = Open())
        {
            // The whole line in another size.
            Assert.False(document.StyleText("Look", 0, document.GetTextLines(0)[0], new TextStyle { Size = 16 }).IsTooLong);
            var lines = document.GetTextLines(0);
            Assert.Equal(["This agreement is between Maria Lopez, the owner, and Tom Baker,", "the tenant. Both have read it and agree to what is written here.", "Below it stays."], lines.Select(line => line.Text));
            Assert.Equal([16, 11, 11], lines.Select(line => Math.Round(line.UsualSize)));
            Assert.All(lines.Zip(lines.Skip(1)), pair => Assert.True(pair.Second.Area.Top > pair.First.Area.Bottom - 2));
        }

        using (var document = Open())
        {
            // Only some of its words, and then one of them and another one again. Each gets the size that was asked for.
            foreach (var (words, size) in ((string, double)[])[("Maria Lopez", 20), ("owner", 14), ("Maria", 11)])
            {
                var line = document.GetTextLines(0)[0];
                document.StyleText("Look", 0, line, new TextStyle { Size = size }, range: (line.Text.IndexOf(words, StringComparison.Ordinal), words.Length));
            }

            var now = document.GetTextLines(0)[0];
            double SizeOf(string word) => now.PartOf(now.Text.IndexOf(word, StringComparison.Ordinal), word.Length, document.View.GetShape(0))!.Value.Size;
            Assert.Equal([11, 20, 14, 11], ((string[])["Maria", "Lopez", "owner", "between"]).Select(word => Math.Round(SizeOf(word), 1)));
        }
    }

    [Theory]
    [InlineData(0), InlineData(1), InlineData(2)]
    public void AThingOfAListThatGetsLongerStaysOne(int kind)
    {
        string[] texts = ["Chives, which come back every spring", "Runner beans, along the wall", "Marigolds between everything else", "Lettuce, a few seeds every second week"];
        var sheet = new Sheet().Text(11, 64, 80, "Start small. A bed as wide as your arm is long can be weeded without stepping on it, and that").Text(11, 64, 97, "matters more than the soil you buy for it.");
        for (int i = 0; i < texts.Length; i++)
        {
            double at = 140 + i * 21;
            // A dot that is drawn, one that stands alone, and one in the line itself.
            if (kind == 0)
                sheet.Draw(FormattableString.Invariant($"0 g 68 {Sheet.Height - at + 2} 3.5 3.5 re f"));
            else if (kind == 1)
                sheet.Text(11, 66, at, "-");
            sheet.Text(11, kind == 2 ? 66 : 82, at, kind == 2 ? "- " + texts[i] : texts[i]);
        }

        for (int i = 0; i < texts.Length; i++)
        {
            using var document = Samples.Open(sheet.Pdf());
            var before = document.GetTextLines(0);
            var line = before.Single(one => one.Text.EndsWith(texts[i], StringComparison.Ordinal));
            // The page has room for this beside it.
            Assert.False(document.ChangeText("Text", 0, line, line.Text + " and again in the fall").IsTooLong);
            Assert.Equal(before.Count, document.GetTextLines(0).Count);
            document.Undo();
            document.ChangeText("Text", 0, line, line.Text + " and again in the fall, when the days get short and the first cold nights are near");
            var lines = document.GetTextLines(0);
            Assert.Equal(before.Count + 1, lines.Count);
            foreach (string other in texts.Where(other => other != texts[i]))
                Assert.Single(lines, one => one.Text.EndsWith(other, StringComparison.Ordinal));
            var added = Assert.Single(lines, one => one.Text.EndsWith("near", StringComparison.Ordinal));
            Assert.Equal(line.Cells.First(cell => cell.Text == texts[i][..1]).Start, added.Start, 0.5);
        }
    }

    [Fact]
    public void ALargeWordAndBackLeavesTheOtherLinesAsTheyWere()
    {
        var sheet = new Sheet().Text(11, 60, 80, "Above it stays.");
        string[] texts = ["The rent is paid on the first day of each month and", "the tenant keeps the rooms clean and in good order.", "Small repairs are done by the tenant, and large ones", "are done by the owner within two weeks."];
        for (int i = 0; i < texts.Length; i++)
            sheet.Text(11, 60, 110 + i * 14, texts[i]);
        using var document = Samples.Open(sheet.Text(11, 60, 200, "Below it moves.").Pdf());
        string[] before = [.. document.GetTextLines(0).Select(line => line.Text)];
        for (int at = 1; at <= 4; at++)
        {
            foreach (double size in (double[])[48, 11])
            {
                var line = document.GetTextLines(0)[at];
                string word = texts[at - 1].Split(' ')[2];
                document.StyleText("Look", 0, line, new TextStyle { Size = size }, range: (line.Text.IndexOf(word, StringComparison.Ordinal), word.Length));
                var lines = document.GetTextLines(0);
                Assert.Equal(string.Join(' ', before), string.Join(' ', lines.Select(one => one.Text)));
                Assert.Equal("Above it stays.", lines[0].Text);
                Assert.All(lines.Zip(lines.Skip(1)), pair => Assert.True(pair.Second.Area.Top > pair.First.Area.Bottom - 3, $"{word} {size}: {pair.First.Text} / {pair.Second.Text}"));
                for (int i = 0; i < before.Length; i++)
                    if (i != at && i < lines.Count)
                        Assert.All(lines.Where(one => one.Text == before[i]), one => Assert.Equal(11, one.UsualSize, 0.1));
            }

            document.Undo();
            document.Undo();
            Assert.Equal(before, document.GetTextLines(0).Select(line => line.Text));
        }
    }

    [Fact]
    public void NumbersAndTitlesGetMoreLinesToo()
    {
        static double Wide(double size, string text) => StandardFont.Width(text) * size;
        Sheet Made()
        {
            var sheet = new Sheet().Grid(72, 120, [160, 80, 80], [18, 18, 18, 18]).Text(18, (595 - Wide(18, "Invoice")) / 2, 60, "Invoice").Text(11, 72, 90, "For the wood and the paint that somebody ordered at the first of May in the shop beside the harbor")
                .Text(10, 78, 132, "Item").Text(10, 78, 150, "Oak shelf").Text(10, 78, 168, "Brass hook").Text(10, 78, 186, "Paint").Text(11, 72, 230, "Pay within 14 days.");
            foreach (var (right, down, text) in ((int, int, string)[])[(306, 132, "Quantity"), (306, 150, "2"), (306, 168, "12"), (306, 186, "3"), (386, 132, "Price"), (386, 150, "49.50"), (386, 168, "3.20"), (386, 186, "21.00")])
                sheet.Text(10, right - Wide(10, text), down, text);
            return sheet;
        }

        foreach (var (old, now, parts) in ((string, string, string[])[])[("Quantity", "Quantity ordered by customer", ["Quantity", "ordered by", "customer"]), ("12", "12 boxes of 100 pieces", ["12 boxes of 100", "pieces"])])
        {
            using var document = Samples.Open(Made().Pdf());
            var before = document.GetTextLines(0).ToDictionary(line => line.Text, line => line.Area);
            Assert.False(Change(document, old, now).IsTooLong);
            var after = document.GetTextLines(0);
            Assert.All(parts, part => Assert.Equal(306, after.First(line => line.Text == part).Area.Right, 0.6));
            Assert.Equal(before["Price"].Left, after.First(line => line.Text == "Price").Area.Left, 0.05);
            Assert.Equal(before["Pay within 14 days."].Top + 12 * (parts.Length - 1), after.First(line => line.Text == "Pay within 14 days.").Area.Top, 1.5);
        }

        using var titled = Samples.Open(Made().Pdf());
        Assert.False(Change(titled, "Invoice", "Invoice for all the wood and all the paint that came to the shop in May").IsTooLong);
        var lines = titled.GetTextLines(0).Where(line => line.Size > 17).ToList();
        Assert.Equal(2, lines.Count);
        Assert.All(lines, line => Assert.Equal(595 / 2d, line.Area.Middle.X, 1.0));
    }

    [Fact]
    public void AWordThatIsReplacedEverywhereWrapsAtTheEndOfAParagraph()
    {
        var sheet = new Sheet();
        string[] lines = ["The flat is on the second floor of the house. It has three rooms, a kitchen, a bathroom,", "and a cellar. The tenant gets two sets of keys on the first day of the first month."];
        for (int i = 0; i < 3; i++)
            sheet.Text(11, 72, 100 + i * 60, lines[0]).Text(11, 72, 115 + i * 60, lines[1]);
        using var document = Samples.Open(sheet.Pdf());
        double edge = document.GetTextLines(0).Max(line => line.Area.Right);
        var (count, left, tooLong) = document.ReplaceText("Replace", "sets of keys", "sets of keys for the front door", [0]);
        Assert.Equal((3, 0, 0), (count, left.Count, tooLong.Count));
        var after = document.GetTextLines(0);
        Assert.Equal(9, after.Count);
        Assert.All(after, line => Assert.True(line.Area.Right < edge + 1));
        // The new lines are read where they stand, and not after everything else.
        string read = System.Text.RegularExpressions.Regex.Replace(document.TextOf(0), @"\s+", " ");
        Assert.Equal(3, read.Split("for the front door on the first day of the first month. The flat").Length + (read.TrimEnd().EndsWith("of the first month.", StringComparison.Ordinal) ? 0 : 100));
    }

    [Fact]
    public void CellsThatAreCloseTogetherStayApart()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 42 250 Td (Heating) Tj 47 0 Td (85.50) Tj ET 0.5 w 40 244 46 18 re S 86 244 40 18 re S"));
        Assert.Equal(["Heating", "85.50"], Lines(document));
        Change(document, "Heating", "Heating and water");
        Assert.Equal(["Heating", "85.50", "and", "water"], Lines(document));
    }

    [Fact]
    public void BoldWordsStayBoldAndSpacesAtTheEndGoAlong()
    {
        using var document = Samples.Open(Page("BT 14 TL 40 250 Td /F1 12 Tf (Our library is ) Tj /F2 12 Tf (open) Tj /F1 12 Tf ( on every day of the week, also ) Tj T* (on holidays. You can borrow ten books for a month ) Tj T* (and give them back at any of our four houses. ) Tj ET"));
        Change(document, "Our library is open on every day of the week, also", "Our big old library is open on every day of the week, also");
        var lines = document.GetTextLines(0);
        Assert.Equal("Our big old library is open on every day of the week, also on holidays. You can borrow ten books for a month and give them back at any of our four houses.", string.Join(' ', lines.Select(line => line.Text)));
        Assert.True(lines[0].Area.Right < 330);
        Assert.Equal(4, lines[0].Cells.Count(cell => cell.Show?.FontName == "F2"));
    }

    [Fact]
    public void WordsThatWereCutAtTheEndOfALineAreWholeAgain()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 14 TL 40 250 Td (Our library is open on every day of the week, al-) Tj T* (so on holidays. You can borrow ten books for a mon-) Tj T* (th and give them back at any of the four hou-) Tj T* (ses.) Tj ET"));
        Change(document, "Our library is open on every day of the week, al-", "Our big old library and its garden is open on every day of the week, al-");
        Assert.Equal("Our big old library and its garden is open on every day of the week, also on holidays. You can borrow ten books for a month and give them back at any of the four houses.", string.Join(' ', Lines(document)));
    }

    private const string Raising = "BT /F1 12 Tf 14 TL 40 250 Td (The garden is open on the 1) Tj /F1 8 Tf 4 Ts (st) Tj /F1 12 Tf 0 Ts ( and the 2) Tj /F1 8 Tf 4 Ts (nd) Tj /F1 12 Tf 0 Ts ( ) Tj T* (of May, and it has 90 m) Tj /F1 8 Tf 4 Ts (2) Tj /F1 12 Tf 0 Ts ( of roses) Tj T* (and trees for everybody in our town, and) Tj T* (for its guests.) Tj ET";

    private static double[] Raised(PdfDocument document) => [.. document.GetTextLines(0).SelectMany(line => line.Cells).Where(cell => cell.Show is not null && !cell.IsBase).Select(cell => Math.Round(cell.Show!.Size))];

    [Fact]
    public void RaisedLettersGoOnInTheNextLineToo()
    {
        using var document = Samples.Open(Page(Raising));
        Assert.Equal(["The garden is open on the 1st and the 2nd", "of May, and it has 90 m2 of roses", "and trees for everybody in our town, and", "for its guests."], Lines(document));
        Change(document, "The garden is open on the 1st and the 2nd", "The old rose garden is open on the 1st and the 2nd");
        Assert.Equal("The old rose garden is open on the 1st and the 2nd of May, and it has 90 m2 of roses and trees for everybody in our town, and for its guests.", string.Join(' ', Lines(document)));
        Assert.Contains("2nd", Lines(document)[1], StringComparison.Ordinal);
        Assert.Equal([8, 8, 8, 8, 8], Raised(document));
        // As every other program reads it.
        Assert.Contains("2nd of May", document.View.GetText(0).Text.ReplaceLineEndings(" "), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("The garden is open on the 1st and the 3rd", 5)]
    [InlineData("The plot is open on the 21st and the 2nd", 5)]
    [InlineData("The garden is open on the 1st and 2nd", 5)]
    [InlineData("The garden is open on the 1st", 3)]
    [InlineData("The garden is open", 1)]
    [InlineData("The garden is not open on Sunday", 1)]
    public void RaisedLettersStayAsTheyAre(string text, int raised)
    {
        using var document = Samples.Open(Page(Raising));
        Change(document, "The garden is open on the 1st and the 2nd", text);
        Assert.Equal([text, "of May, and it has 90 m2 of roses", "and trees for everybody in our town, and", "for its guests."], Lines(document));
        Assert.Equal(raised, Raised(document).Length);
    }

    [Fact]
    public void ColumnsThatStandCloseTogetherAreTwo()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 14 TL 40 250 Td (The town opens) Tj T* (a new house for all) Tj T* (books in autumn,) Tj T* (and it is big) Tj ET BT /F1 12 Tf 14 TL 154 250 Td (Volunteers meet) Tj T* (on Thursday) Tj T* (in the evening,) Tj T* (with cake) Tj ET"));
        Assert.Contains("a new house for all", Lines(document));
        Assert.Equal(8, Lines(document).Length);
    }

    [Fact]
    public void TheDotsOfAListCanComeAfterItsWords()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 14 TL 52 250 Td (Bring a cup) Tj T* (Bring a coat) Tj ET BT /F1 12 Tf 14 TL 40 250 Td (- ) Tj T* (- ) Tj ET"));
        Change(document, "- Bring a coat", "- Bring a warm coat");
        Assert.Contains("- Bring a warm coat", Lines(document));
    }

    [Fact]
    public void AColumnBelowAWideLineKeepsItsWidth()
    {
        using var document = Samples.Open(Page("BT /F1 9 Tf 12 TL 40 270 Td (A line over both columns, which is much wider than each one of them is.) Tj T* T* (The house was closed for some) Tj T* (months. It has brighter rooms,) Tj T* (quiet corners, and a garden.) Tj ET BT /F1 9 Tf 12 TL 180 246 Td (Come on every Thursday, and) Tj T* (bring your friends and some) Tj T* (cake for everyone.) Tj ET"));
        Assert.False(Change(document, "The house was closed for some", "The old house was closed for some").IsTooLong);
        Assert.Contains("some months. It has brighter", Lines(document));
        Assert.Contains("bring your friends and some", Lines(document));
    }

    [Fact]
    public void TheColumnBesideCanStandHigherOrLower()
    {
        using var document = Samples.Open(Page("BT /F1 9 Tf 12 TL 40 246 Td (The house was closed for some) Tj T* (months. It has brighter rooms,) Tj T* (quiet corners, and a garden.) Tj ET BT /F1 9 Tf 12 TL 180 242 Td (Come on every Thursday, and) Tj T* (bring your friends and some) Tj T* (cake for everyone.) Tj ET"));
        Assert.InRange(document.GetTextLines(0).Single(line => line.Text.StartsWith("The house", StringComparison.Ordinal)).Room, 5, 30);
        Assert.False(Change(document, "The house was closed for some", "The old house was closed for some").IsTooLong);
        Assert.Contains("some months. It has brighter", Lines(document));
    }

    [Theory]
    [InlineData("Free coffee is here", "Free cocoa is here")]
    [InlineData("Free coffee is here", "Free coffee and tea are here")]
    [InlineData("Free coffee is here", "No free coffee is here")]
    [InlineData("Free coffee is here", "Free coffin is here")]
    [InlineData("Free coffee is here", "Free")]
    public void LettersThatTheFileExplainsCanBeChanged(string from, string to)
    {
        // Chrome draws "ff" as one letter, and says beside it what it is. Here an "x" stands for it.
        using var document = Samples.Open(Page("BT /F1 12 Tf 40 250 Td (Free co) Tj /Span<</ActualText(ff)>>BDC (x) Tj EMC (ee is here) Tj 0 -20 Td (Below) Tj ET"));
        Assert.Equal([from, "Below"], Lines(document));
        Change(document, from, to);
        Assert.Equal([to, "Below"], Lines(document));
    }

    [Fact]
    public void WordsThatCanNotBeSeenAreSaid()
    {
        // As a spreadsheet writes its cells.
        using var document = Samples.Open(Page("q 38 240 60 20 re W n BT /F1 12 Tf 40 250 Td (Rent) Tj ET Q BT /F1 12 Tf 40 200 Td (Below) Tj ET"));
        Assert.False(Change(document, "Rent", "Rents").IsCut);
        Assert.True(Change(document, "Rents", "Rents of all months").IsCut);
        Assert.True(Change(document, "Below", new string('W', 40)).IsCut);
    }

    [Fact]
    public void ReplacingEverywhereMovesWhatIsBelow()
    {
        string text = "BT /F1 12 Tf 14 TL 40 250 Td (Our library is open in the month of May, also in) Tj T* (the evening. It is closed on all other days of May.) Tj 0 -24 Td (The garden is open until May.) Tj ET";
        using var document = Samples.Open(Page(text));
        var (count, left, tooLong) = document.ReplaceText("Replace", "May", "September and also October", [0]);
        Assert.Equal((3, 0, 0), (count, left.Count, tooLong.Count));
        Assert.Equal("Our library is open in the month of September and also October, also in the evening. It is closed on all other days of September and also October. The garden is open until September and also October.", string.Join(' ', Lines(document)));
        Assert.All(document.GetTextLines(0), line => Assert.True(line.Area.Right < 390));
        document.Undo();
        Assert.Equal(3, Lines(document).Length);
    }

    [Fact]
    public void ReplacingLeavesAPlaceWithoutRoom()
    {
        using var document = Samples.Open(Page("BT /F1 12 Tf 40 250 Td (Our May) Tj 0 -14 Td (An1) Tj 100 0 Td (An2) Tj ET BT /F1 12 Tf 40 6 Td (" + string.Join(' ', Enumerable.Repeat("The May", 7)) + ") Tj ET"));
        var (count, left, _) = document.ReplaceText("Replace", "May", "month of September", [0]);
        Assert.Equal(1, count);
        Assert.Equal([(0, TextProblem.NoRoom)], left);
        Assert.Contains("Our month of September", Lines(document));
    }

    [Fact]
    public void ReplacingEverywhereLetsWordsGoOnToo()
    {
        using var document = Samples.Open(Page(Paragraph));
        var (count, left, _) = document.ReplaceText("Replace", "o", "ooo", [0]);
        Assert.Empty(left);
        string text = string.Join(' ', Lines(document));
        Assert.Equal(count * 3, text.Count(c => c == 'o'));
        Assert.Contains("fooour hooouses.", text, StringComparison.Ordinal);
        Assert.Contains("Ask us fooor a card.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongFileWithOddCommandsStaysWhole()
    {
        using var document = Samples.Open(Page("q 0.5 0 0 0.5 0 0 cm BT /F1 24 Tf 2 Tc 3 Tw 90 Tz 30 TL 80 500 Td (Spaced out words) Tj 5 1 (and quoted) \" T* (then more) Tj ET Q BI /W 1 /H 1 /BPC 8 /CS /G ID x EI BT /F1 12 Tf 40 50 Td (After a picture) Tj ET"));
        Assert.Contains("After a picture", Lines(document));
        Change(document, "Spaced out words", "Spaced out new words");
        Change(document, "After a picture", "After the picture");
        Assert.Contains("Spaced out new words", Lines(document));
        Assert.Contains("After the picture", Lines(document));
    }
}
