using System.Text;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Tests;

/// <summary>What a stranger found when they tried to lose, leak or break something with this app.</summary>
public sealed class ReviewTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("oddpdfs-review-").FullName;
    private string In(string name) => Path.Combine(_folder, name);
    public void Dispose() => Directory.Delete(_folder, true);

    private const string Field = "<</Fields[6 0 R 7 0 R]/DA(/Helv 12 Tf 0 g)>>";

    /// <summary>Filled in and marked by a program that leaves the drawing to others.</summary>
    private static byte[] WithoutPictures() => Samples.Pdf(
    [
        $"<</Type/Catalog/Pages 2 0 R/AcroForm{Field}>>",
        "<</Type/Pages/Count 1/Kids[4 0 R]>>",
        "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
        "<</Type/Page/Parent 2 0 R/MediaBox[0 0 400 300]/Resources<</Font<</F1 3 0 R>>>>/Contents 5 0 R/Annots[6 0 R 7 0 R 8 0 R 9 0 R 10 0 R 11 0 R 12 0 R]>>",
        Samples.Stream("BT /F1 12 Tf 40 280 Td (Page) Tj ET"),
        "<</Type/Annot/Subtype/Widget/FT/Tx/T(name)/V(Grace Hopper)/Rect[40 240 240 260]/F 4>>",
        "<</Type/Annot/Subtype/Widget/FT/Btn/T(agree)/V/Yes/AS/Yes/Rect[40 200 60 220]/F 4>>",
        "<</Type/Annot/Subtype/Square/C[1 0 0]/BS<</W 3>>/Rect[100 190 140 230]>>",
        "<</Type/Annot/Subtype/Ink/C[0 0 1]/InkList[[200 200 220 220 240 200]]/BS<</W 4>>/Rect[195 195 245 225]>>",
        "<</Type/Annot/Subtype/FreeText/DA(/Helv 14 Tf 0 0.5 0 rg)/Contents(Typed on it)/Rect[40 140 200 170]>>",
        "<</Type/Annot/Subtype/Text/Contents(Opens on click)/Rect[300 140 320 160]>>",
        "<</Type/Annot/Subtype/FileAttachment/FS<</F(a.txt)>>/Rect[300 100 320 120]>>"
    ]);

    /// <summary>What another program wrote is changed too, with its own look.</summary>
    [Fact]
    public void NotesOfOthersAreChangedAndGetAnotherColor()
    {
        using var document = Samples.Open(WithoutPictures());
        var (shape, purple) = (document.View.GetShape(0), new Ink(123, 47, 190));
        var before = document.GetNotes(0);
        var text = before.Single(note => note.Kind == NoteKind.Text);
        Assert.Equal((new Ink(0, 128, 0), 14), (text.Color, text.Size));
        document.Change("Text", edit =>
        {
            var page = document.PageList[0];
            Notes.Rewrite(edit, page, shape, text.Reference, text.Area, "Typed anew", text.Color, text.Size);
            foreach (var note in before.Where(Notes.HasColor).Where(note => note != text))
                Assert.True(Notes.Recolor(edit, page, shape, note, purple));
        }, onlyNotes: true);
        using var saved = Samples.Open(document.Bytes());
        var after = saved.GetNotes(0);
        Assert.Equal(before.Select(note => note.Reference.Number), after.Select(note => note.Reference.Number));
        Assert.Equal("Typed anew", after.Single(note => note.Kind == NoteKind.Text).Text);
        Assert.Equal((123, 47, 190), saved.ColorAt(0, 101, 90));
        Assert.Equal(purple, after.Single(note => note.Kind == NoteKind.Ink).Color);
        Assert.True(saved.InkIn(0, new RectD(195, 70, 245, 105)) > 20);
        saved.Change("Fix", edit => Notes.Flatten(edit, saved.PageList[0]));
        Assert.Contains("Typed anew", saved.TextOf(0));
        Assert.DoesNotContain("Typed on it", saved.TextOf(0));
    }

    [Fact]
    public void WhatHasNoPictureIsDrawnBeforeItBecomesPartOfThePage()
    {
        using var document = Samples.Open(WithoutPictures());
        document.Change("Fix", edit => Notes.Flatten(edit, document.PageList[0]));
        using var saved = Samples.Open(document.Bytes());
        Assert.Contains("Grace Hopper", saved.TextOf(0));
        Assert.Contains("Typed on it", saved.TextOf(0));
        foreach (var area in (RectD[])[new(40, 80, 60, 100), new(98, 68, 142, 112), new(195, 70, 245, 105)])
            Assert.True(saved.InkIn(0, area) > 20, area.ToString());
        Assert.Empty(saved.GetFields());
        // These have more to them than what is on the page.
        Assert.Equal([NoteKind.Note, NoteKind.Other], saved.GetNotes(0).Select(note => note.Kind).Order());
    }

    private const string Name = "Zebulon Quackenbush";

    private static byte[] Leaks() => Samples.Pdf(
    [
        $"<</Type/Catalog/Pages 2 0 R/AcroForm<</Fields[8 0 R 9 0 R 10 0 R]>>/Outlines 15 0 R/PageLabels<</Nums[0<</P(L {Name})>>]>>/OCProperties<</OCGs[14 0 R]/D<</Order[14 0 R]>>>>/Names<</Dests<</Names[(place)[6 0 R/Fit](to {Name})[6 0 R/Fit]]>>>>/DPartRoot<</X({Name})>>/Private({Name})>>",
        "<</Type/Pages/Count 2/Kids[4 0 R 6 0 R]/MediaBox[0 0 400 300]/Resources<</Font<</F1 3 0 R>>/Properties<</L 14 0 R>>>>>>",
        "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
        "<</Type/Page/Parent 2 0 R/Contents 5 0 R/Annots[18 0 R]>>",
        Samples.Stream($"BT /F1 20 Tf 40 200 Td (Tenant {Name} pays) Tj ET BT /F1 20 Tf 40 100 Td (Other words) Tj ET"),
        $"<</Type/Page/Parent 2 0 R/Contents 7 0 R/Private({Name})/Annots[9 0 R 10 0 R 11 0 R 12 0 R 13 0 R]>>",
        Samples.Stream("BT /F1 20 Tf 40 200 Td (Second) Tj ET"),
        $"<</FT/Tx/T(nowhere)/V(1 {Name})>>",
        $"<</Type/Annot/Subtype/Widget/FT/Tx/T(hidden)/V(2 {Name})/F 2/Rect[0 0 9 9]>>",
        $"<</Type/Annot/Subtype/Widget/FT/Tx/T(tip {Name})/TU(3 {Name})/DV(4 {Name})/V(shown)/F 4/Rect[40 40 200 60]>>",
        $"<</Type/Annot/Subtype/FileAttachment/Contents(5 {Name})/FS<</F(a.txt)/EF<</F 17 0 R>>>>/Rect[300 40 320 60]>>",
        $"<</Type/Annot/Subtype/Text/Contents(6 {Name})/T({Name})/Rect[340 40 360 60]>>",
        $"<</Type/Annot/Subtype/Link/A<</S/URI/URI(mailto:zebulon%2equackenbush@example.com)>>/Rect[340 80 360 90]>>",
        $"<</Type/OCG/Name(7 {Name})>>",
        "<</Type/Outlines/First 16 0 R/Last 16 0 R/Count 1>>",
        $"<</Title(Mail)/Parent 15 0 R/A<</S/URI/URI(mailto:{Name})>>>>",
        Samples.Stream($"attached {Name}"),
        $"<</Type/Annot/Subtype/Link/Dest(to {Name})/Rect[40 95 100 115]>>"
    ]);

    [Fact]
    public void WhatWasBlackedOutIsNowhereElse()
    {
        using var document = Samples.Open(Leaks());
        var text = document.View.GetText(0);
        var (start, length) = text.Find(Name)[0];
        var left = document.BlackOut("Black out", new Dictionary<int, IReadOnlyList<RectD>> { [0] = text.LinesOf(start, length) });
        Assert.Empty(left);
        var saved = document.Bytes();
        var all = Encoding.Latin1.GetString(Samples.Everything(saved)) + Encoding.BigEndianUnicode.GetString(Samples.Everything(saved));
        Assert.DoesNotContain("Zebulon", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Quackenbush", all, StringComparison.OrdinalIgnoreCase);
        using var after = Samples.Open(saved);
        Assert.Contains("Other words", after.TextOf(0));
        // What is not about it stays.
        Assert.Equal("shown", Assert.Single(after.GetFields()).Value);
        Assert.Equal(1, Assert.Single(after.View.GetLinks(0)).Page);
        Assert.Equal("Mail", Assert.Single(after.View.GetOutline()).Title);
        Assert.Contains("\u2588", Assert.Single(after.GetNotes(1)).Text);
    }

    [Fact]
    public void SaysWhereTheSameCanStillBeRead()
    {
        using var document = Samples.Open(Samples.Pages("Meet Ada Lovelace now", "Nothing", "and Ada Lovelace again"));
        var text = document.View.GetText(0);
        var left = document.BlackOut("Black out", new Dictionary<int, IReadOnlyList<RectD>> { [0] = text.LinesOf(5, 12) });
        Assert.Equal([2], left);
    }

    private static readonly string Files = Path.Combine(AppContext.BaseDirectory, "Files");

    /// <summary>One file in each of the ways that PDFs were locked in the last thirty years, made by another program.</summary>
    public static TheoryData<string> Locks => new(Directory.GetFiles(Files, "locked-*.pdf").Select(path => Path.GetFileName(path)!).Order());

    [Theory]
    [MemberData(nameof(Locks))]
    public void EveryPasswordGoesOnWorking(string name)
    {
        var data = File.ReadAllBytes(Path.Combine(Files, name));
        foreach (var opened in (string[])["reader", "boss"])
        {
            using var document = Samples.Open(data, opened);
            Assert.Equal(opened == "boss", document.Rights == Rights.All);
            document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 90));
            Assert.Contains("Locked text", document.TextOf(0));
            Assert.False(document.KeepsOnlyOnePassword);
            var saved = document.Bytes();
            Assert.Throws<PasswordNeededException>(() => Samples.Open(saved));
            foreach (var password in (string[])["reader", "boss"])
            {
                using var again = Samples.Open(saved, password);
                Assert.Contains("Locked text", again.TextOf(0));
                Assert.Equal((792, 612), again.View.GetSize(0));
                Assert.Equal(password == "boss", again.Rights == Rights.All);
                Assert.Equal("A title", again.View.GetAbout("Title"));
            }

            // What is taken out of it is locked too.
            using var part = PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, document.Copy(), [0])), lockedLike: document);
            var taken = part.Bytes();
            Assert.Throws<PasswordNeededException>(() => Samples.Open(taken));
            foreach (var password in (string[])["reader", "boss"])
                using (var again = Samples.Open(taken, password))
                    Assert.Contains("Locked text", again.TextOf(0));
        }
    }

    [Fact]
    public void ASignedAndLockedFileKeepsItsSignature()
    {
        var data = File.ReadAllBytes(Path.Combine(Files, "signed-and-locked.pdf"));
        using var document = Samples.Open(data, "reader");
        Assert.Equal(1, document.SignatureCount);
        document.Change("Note", edit => Notes.Comment(edit, document.PageList[0], document.View.GetShape(0), new PointD(50, 50), "Seen", default), onlyNotes: true);
        Assert.True(document.KeepsSignatures);
        var saved = document.Bytes();
        Assert.True(saved.AsSpan().StartsWith(data));
        using var again = Samples.Open(saved, "boss");
        Assert.Equal("Seen", Assert.Single(again.GetNotes(0)).Text);
        Assert.Equal(1, again.SignatureCount);
    }

    [Fact]
    public void KnowsWhatTheSignatureAllows()
    {
        using (var usual = Samples.Open(Samples.Signed()))
            Assert.Equal(SignedFor.FillingInAndNotes, usual.SignedFor);
        var text = Encoding.Latin1.GetString(Samples.Signed());
        foreach (int level in (int[])[1, 2, 3])
        {
            // Broken places do not matter: PDFium puts them right.
            using var strict = Samples.Open(Encoding.Latin1.GetBytes(text.Replace("/Type/Catalog", "/Type/Catalog/Perms<</DocMDP 7 0 R>>").Replace("/Contents<00112233>", $"/Contents<00112233>/Reference[<</TransformMethod/DocMDP/TransformParams<</P {level}>>>>]")));
            Assert.Equal((SignedFor)level, strict.SignedFor);
        }
    }

    [Fact]
    public void AFileThatIsWrittenIntoMeanwhileIsNotMixedUp()
    {
        string path = In("a.pdf");
        File.WriteAllBytes(path, Samples.Pages("First version"));
        using var document = PdfDocument.Open(path);
        document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 90));
        // In place, as many programs do it.
        using (var other = new FileStream(path, FileMode.Open, System.IO.FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            other.Write(Samples.Pages("Second, longer one", "With two pages"));
        Assert.Throws<FileChangedException>(() => document.Save());
        document.Save(In("b.pdf"));
        using (var saved = PdfDocument.Open(In("b.pdf")))
            Assert.Equal(["First version"], saved.Texts());

        using var late = PdfDocument.Open(path);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        Assert.Throws<FileChangedException>(() => late.Change("Turn", edit => Pages.Rotate(edit, late.PageList[0], 90)));
    }

    [Fact]
    public void APageThatWouldTakeForeverIsNotShown()
    {
        var objects = new List<string> { "<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 2/Kids[3 0 R 4 0 R]/MediaBox[0 0 400 300]>>", "<</Type/Page/Parent 2 0 R/Resources<</XObject<</F 6 0 R>>>>/Contents 5 0 R>>", "<</Type/Page/Parent 2 0 R>>", Samples.Stream("/F Do") };
        for (int i = 6; i < 40; i++)
            objects.Add(Samples.Stream(string.Concat(Enumerable.Repeat("/F Do ", 10)), $"/Type/XObject/Subtype/Form/BBox[0 0 9 9]/Resources<</XObject<</F {i + 1} 0 R>>>>"));
        objects.Add(Samples.Stream("0 0 1 1 re f", "/Type/XObject/Subtype/Form/BBox[0 0 9 9]"));
        using var document = Samples.Open(Samples.Pdf(objects));
        Assert.Throws<PdfFormatException>(() => document.View.DrawPage(0, 1));
        Assert.Equal((400, 300), document.View.GetSize(0));
        Assert.Equal(400, document.View.DrawPage(1, 1).Width);
    }

    [Theory]
    [InlineData("[0 0 0]", "[0 2000000000]")]
    [InlineData("[1 -2 1]", "[0 5]")]
    [InlineData("[1 2 1]", "[0 2000000000]")]
    public void ATableWithoutAnEndIsNotRead(string widths, string index)
    {
        string text = $"%PDF-1.5\n1 0 obj\n<</Type/XRef/W{widths}/Index{index}/Size 2000000000/Root 2 0 R/Length 8>>\nstream\nabcdefgh\nendstream\nendobj\nstartxref\n9\n%%EOF\n";
        Assert.Throws<PdfFormatException>(() => PdfFile.Load(new MemorySource(Encoding.Latin1.GetBytes(text))));
    }

    [Fact]
    public void WhatIsTooBrokenIsNeverSaidToBeSaved()
    {
        // The list of pages leads to itself.
        using var document = Samples.Open(Samples.Pdf(["<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 3/Kids[3 0 R 2 0 R 2 0 R]/MediaBox[0 0 99 99]>>", "<</Type/Page/Parent 2 0 R>>"]));
        for (int i = 0; i < 2; i++)
        {
            try
            {
                document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 90));
            }
            catch (PdfFormatException)
            {
                Assert.False(document.IsUnsaved);
                Assert.False(document.CanUndo);
                continue;
            }

            using var saved = Samples.Open(document.Bytes());
            Assert.Equal(document.View.PageCount, saved.View.PageCount);
        }
    }

    private static byte[] WithBookmarks() => Samples.Pages(["One", "Two", "Three"], "/Outlines 10 0 R/Dests<</there[8 0 R/Fit]>>",
        "<</Type/Outlines/First 11 0 R/Last 14 0 R/Count 3>>",
        "<</Title(First)/Parent 10 0 R/Next 12 0 R/Dest[4 0 R/Fit]>>",
        "<</Title(Second)/Parent 10 0 R/Prev 11 0 R/Next 14 0 R/Dest[6 0 R/XYZ 0 200 0]/First 13 0 R/Last 13 0 R/Count -1>>",
        "<</Title(Below)/Parent 12 0 R/A<</S/GoTo/D/there>>>>",
        "<</Title(Web)/Parent 10 0 R/Prev 12 0 R/A<</S/URI/URI(https://example.com)>>>>");

    [Fact]
    public void BookmarksGoWithTheirPages()
    {
        static string Of(IReadOnlyList<OutlineItem> items) => string.Join(' ', items.Select(item => $"{item.Title}:{item.Page}" + (item.Children.Count > 0 ? $"({Of(item.Children)})" : "")));
        using (var document = Samples.Open(WithBookmarks()))
        {
            Assert.Equal("First:0 Second:1(Below:2) Web:-1", Of(document.View.GetOutline()));
            document.Change("Delete", edit => Pages.Set(edit, [document.PageList[0], document.PageList[2]]));
            Assert.Equal("First:0 Second:1(Below:1) Web:-1", Of(document.View.GetOutline()));
            document.Change("Delete", edit => Pages.Set(edit, [document.PageList[0]]));
            Assert.Equal("First:0 Web:-1", Of(document.View.GetOutline()));
            Assert.False(Samples.Has(Samples.Everything(document.Bytes()), "Second"));
        }

        var from = PdfFile.Load(new MemorySource(WithBookmarks()));
        using var part = PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, from, [2, 1])));
        Assert.Equal("Second:1(Below:0)", Of(part.View.GetOutline()));
        using var merged = PdfDocument.Create((edit, pages) =>
        {
            pages.AddRange(Pages.Import(edit, from, [0, 1, 2]));
            pages.AddRange(Pages.Import(edit, from, [0, 1, 2]));
        });
        Assert.Equal("First:0 Second:1(Below:2) Web:-1 First:3 Second:4(Below:5) Web:-1", Of(merged.View.GetOutline()));
    }

    [Fact]
    public void TinyNumbersStayAsTheyAre()
    {
        var objects = new[] { "<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 1/Kids[3 0 R]>>", "<</Type/Page/Parent 2 0 R/MediaBox[0 0 99 99]/Test[0.000001 -0.0000025 123.4567891 1000000]>>" };
        using var document = Samples.Open(Samples.Pdf(objects));
        document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 90));
        Assert.True(Samples.Has(Samples.Everything(document.Bytes()), "0.000001 -0.0000025 123.4567891 1000000"));
    }

    [Theory]
    [InlineData("0 0 14400000 2")]
    [InlineData("0 0 9000000 9000000")]
    [InlineData("0 0 1 90000000")]
    public void PagesOfEverySizeCanBeBlackedOut(string box)
    {
        using var document = Samples.Open(Samples.Pdf(["<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 1/Kids[3 0 R]>>", $"<</Type/Page/Parent 2 0 R/MediaBox[{box}]>>"]));
        document.BlackOut("Black out", new Dictionary<int, IReadOnlyList<RectD>> { [0] = [new RectD(0, 0, 1, 1)] });
        using var saved = Samples.Open(document.Bytes());
        Assert.Equal(1, saved.View.PageCount);
    }

    [Fact]
    public void AProtectedFileIsNotReplaced()
    {
        string path = In("a.pdf");
        File.WriteAllBytes(path, Samples.Pages("One"));
        using var document = PdfDocument.Open(path);
        document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 90));
        var before = File.ReadAllBytes(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            Assert.Throws<UnauthorizedAccessException>(() => document.Save());
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.True(document.IsUnsaved);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    // The second look

    private const string Text1 = "BT /F1 20 Tf 40 200 Td (First page) Tj ET";

    private static string Everything(PdfDocument document)
    {
        var all = Samples.Everything(document.Bytes());
        return Encoding.Latin1.GetString(all) + Encoding.BigEndianUnicode.GetString(all);
    }

    private static IReadOnlyList<int> Black(PdfDocument document, string text, int page = 0)
    {
        var words = document.View.GetText(page);
        var (start, length) = words.Find(text)[0];
        return document.BlackOut("Black out", new Dictionary<int, IReadOnlyList<RectD>> { [page] = words.LinesOf(start, length) });
    }

    /// <summary>Two pages with one list of what they draw with, in which only the first one uses the part with the name.</summary>
    [Theory]
    [InlineData("", "/Resources 8 0 R")]
    [InlineData("/Resources 8 0 R", "")]
    public void NoOtherPageKeepsWhatWasBlackedOut(string above, string own)
    {
        using var document = Samples.Open(Samples.Pdf(
        [
            "<</Type/Catalog/Pages 2 0 R>>",
            $"<</Type/Pages/Count 2/Kids[4 0 R 6 0 R]/MediaBox[0 0 400 300]{above}>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            $"<</Type/Page/Parent 2 0 R/Contents 5 0 R{own}>>",
            Samples.Stream(Text1 + " q 1 0 0 1 40 100 cm /Secret Do Q q 50 0 0 50 300 100 cm /Photo Do Q"),
            $"<</Type/Page/Parent 2 0 R/Contents 7 0 R{own}>>",
            Samples.Stream("BT /F1 20 Tf 40 200 Td (Second page) Tj ET /Outer Do"),
            "<</Font<</F1 3 0 R>>/XObject<</Secret 9 0 R/Photo 10 0 R/Outer 11 0 R/Inner#20one 12 0 R>>>>",
            Samples.Stream($"BT /F1 20 Tf 0 0 Td ({Name}) Tj ET", "/Type/XObject/Subtype/Form/BBox[0 0 300 30]/Resources<</Font<</F1 3 0 R>>>>"),
            Samples.Stream("PHOTOPHOTOPHOTO!", "/Type/XObject/Subtype/Image/Width 4/Height 4/BitsPerComponent 8/ColorSpace/DeviceGray"),
            // Has a list, but not all that it uses: the rest comes from the page.
            Samples.Stream("/Inner#20one Do", "/Type/XObject/Subtype/Form/BBox[0 0 400 300]/Resources<</Font<</F1 3 0 R>>>>"),
            Samples.Stream("1 0 0 rg 300 20 60 60 re f", "/Type/XObject/Subtype/Form/BBox[0 0 400 300]")
        ]));
        Assert.Empty(Black(document, Name));
        using var after = Samples.Open(document.Bytes());
        var all = Everything(after);
        Assert.DoesNotContain("Quackenbush", all);
        Assert.DoesNotContain("PHOTOPHOTO", all);
        Assert.Contains("Second page", after.TextOf(1));
        Assert.True(after.InkIn(1, new RectD(305, 225, 355, 275)) > 1000);
    }

    [Fact]
    public void ABlackedOutNameIsFoundHoweverItIsWritten()
    {
        string[] titles = ["Zebulon-Quackenbush", "ZEBULONQUACKENBUSH", "Zebulon Quacken\u00ADbush", "Zebu\u200Blon", "Ze\u0301bulon Quackenbush"];
        using var document = Samples.Open(Samples.Pages([$"Tenant {Name} pays", "Second"], "/Outlines 8 0 R/AcroForm<</Fields[14 0 R 15 0 R]>>",
        [
            "<</Type/Outlines/First 9 0 R/Last 13 0 R/Count 5>>",
            .. titles.Select((title, i) => $"<</Title<FEFF{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(title))}>/Parent 8 0 R{(i > 0 ? $"/Prev {8 + i} 0 R" : "")}{(i < 4 ? $"/Next {10 + i} 0 R" : "")}/Dest[6 0 R/Fit]>>"),
            $"<</Type/Annot/Subtype/Widget/FT/Btn/Ff 65536/T(mail)/F 4/Rect[40 40 90 60]/MK<</CA(Mail {Name})>>/AP<</N 16 0 R>>>>",
            "<</Type/Annot/Subtype/Widget/FT/Btn/Ff 32768/T(who)/F 4/Rect[140 40 160 60]/V/Zebulon#20Quackenbush/AS/Zebulon#20Quackenbush/AP<</N<</Zebulon#20Quackenbush 16 0 R/Off 17 0 R>>>>>>",
            Samples.Stream("1 0 0 rg 0 0 20 20 re f", "/Type/XObject/Subtype/Form/BBox[0 0 20 20]"),
            Samples.Stream("", "/Type/XObject/Subtype/Form/BBox[0 0 20 20]")
        ]));
        document.Change("Add", edit =>
        {
            var page = edit.ChangeDict(document.PageList[1]);
            page["Annots"] = PdfArray.Of(new PdfRef(14), new PdfRef(15));
            page["Contents"] = PdfArray.Of(page.Get("Contents"), edit.Add(new PdfStream([], Encoding.ASCII.GetBytes($"/Figure <</Alt (Photo of {Name})/MCID 3>> BDC 1 0 0 rg 300 20 60 60 re f EMC"))));
        });
        Assert.Empty(Black(document, Name));
        using var after = Samples.Open(document.Bytes());
        var all = Everything(after);
        foreach (var word in (string[])["Zebulon", "Quacken", "ZEBULON", "bush"])
            Assert.DoesNotContain(word, all);
        Assert.Contains("/MCID 3", all);
        // Everything still works as before.
        Assert.True(after.InkIn(1, new RectD(305, 225, 355, 275)) > 1000);
        var chosen = after.GetFields().Single(field => field.Kind == FieldKind.Radio);
        Assert.True(chosen.IsOn);
        Assert.NotEqual("Off", chosen.Value);
        Assert.True(after.InkIn(1, chosen.Area) > 100);
    }

    [Theory]
    [InlineData("Name: Zebulon Quackenbush born in Ohio", "of Zebulon Quackenbush", true)]
    [InlineData("Zebulon Quackenbush", "Mr. Quackenbush says", true)]
    [InlineData("Card 4111 1111 1111 1234", "4111-1111-1111-1234", true)]
    [InlineData("The tenant pays the rent on time", "The tenant and the rent", false)]
    [InlineData("the notice period of three months applies here", "a notice period of three months applies too", true)]
    [InlineData("Ann", "Annual", false)]
    public void SaysWhenAPartOfItCanStillBeRead(string gone, string elsewhere, bool isTold)
    {
        using var document = Samples.Open(Samples.Pages(gone, elsewhere));
        Assert.Equal(isTold ? [1] : [], document.BlackOut("Black out", new Dictionary<int, IReadOnlyList<RectD>> { [0] = [new RectD(0, 0, 400, 300)] }));
    }

    [Fact]
    public void LooksAtStampsToo()
    {
        using var document = Samples.Open(Samples.Pages(Name, "Second"));
        document.Change("Stamp", edit =>
        {
            var look = edit.Add(new PdfStream(new PdfDict { ["Type"] = new PdfName("XObject"), ["Subtype"] = new PdfName("Form"), ["BBox"] = PdfArray.Numbers(0, 0, 300, 30), ["Resources"] = new PdfDict { ["Font"] = new PdfDict { ["F1"] = new PdfRef(3) } } }, Encoding.ASCII.GetBytes($"BT /F1 14 Tf 0 5 Td (Seen by {Name}) Tj ET")));
            Notes.AddTo(edit, document.PageList[1], edit.Add(new PdfDict { ["Type"] = new PdfName("Annot"), ["Subtype"] = new PdfName("Stamp"), ["F"] = 4L, ["Contents"] = PdfString.Text("a stamp"), ["Rect"] = PdfArray.Numbers(40, 40, 340, 70), ["AP"] = new PdfDict { ["N"] = look } }));
        });
        Assert.Equal([1], Black(document, Name));
    }

    [Fact]
    public void AWordOverTwoLinesIsOneWord()
    {
        using var document = Samples.Open(Samples.Pdf(
        [
            "<</Type/Catalog/Pages 2 0 R/Outlines 6 0 R>>",
            "<</Type/Pages/Count 1/Kids[4 0 R]/MediaBox[0 0 400 300]>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            "<</Type/Page/Parent 2 0 R/Contents 5 0 R/Resources<</Font<</F1 3 0 R>>>>>>",
            Samples.Stream("BT /F1 14 Tf 72 200 Td (Mr Quacken-) Tj 0 -20 Td (bush pays) Tj ET"),
            "<</Type/Outlines/First 7 0 R/Last 7 0 R/Count 1>>",
            "<</Title(About Quackenbush)/Parent 6 0 R/Dest[4 0 R/Fit]>>"
        ]));
        Assert.Empty(Black(document, "Quackenbush"));
        Assert.DoesNotContain("Quackenbush", Everything(document));
        Assert.Contains("pays", document.TextOf(0));
    }

    /// <summary>The end of a line that goes up the page.</summary>
    [Fact]
    public void SidewaysTextIsBlackedOutToo()
    {
        using var document = Samples.Open(Samples.Pdf(
        [
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Count 1/Kids[4 0 R]/MediaBox[0 0 400 300]>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            "<</Type/Page/Parent 2 0 R/Contents 5 0 R/Resources<</Font<</F1 3 0 R>>>>>>",
            Samples.Stream("BT /F1 12 Tf 0 1 -1 0 100 20 Tm (ACCOUNT-DE89370400440532013000-SECRET) Tj ET BT /F1 12 Tf 200 100 Td (Other) Tj ET")
        ]));
        var text = document.View.GetText(0);
        var last = text.Areas[text.Text.IndexOf("SECRET", StringComparison.Ordinal) + 3];
        document.BlackOut("Black out", new Dictionary<int, IReadOnlyList<RectD>> { [0] = [new RectD(last.Left - 5, last.Top, last.Right + 5, last.Bottom)] });
        Assert.DoesNotContain("SECRET", document.TextOf(0));
        Assert.Contains("Other", document.TextOf(0));
    }

    [Fact]
    public void LinksThatSayNothingStay()
    {
        using var document = Samples.Open(Samples.Pages(Name));
        document.Change("Links", edit =>
        {
            foreach (var (address, left) in ((string, double)[])[("https://example.org/keep", 40), ("https://example.org/?who=zebulon%20quackenbush", 200)])
                Notes.AddTo(edit, document.PageList[0], edit.Add(new PdfDict { ["Type"] = new PdfName("Annot"), ["Subtype"] = new PdfName("Link"), ["Rect"] = PdfArray.Numbers(left, 20, left + 50, 40), ["A"] = new PdfDict { ["S"] = new PdfName("URI"), ["URI"] = PdfString.Text(address) } }));
        });
        Black(document, Name);
        Assert.Equal("https://example.org/keep", Assert.Single(document.View.GetLinks(0), link => link.Address is not null).Address);
        Assert.DoesNotContain("quackenbush", Everything(document), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WordsThatOnlyShowWhenANoteIsOpenedAreNotLost()
    {
        using var document = Samples.Open(Samples.Pages("Text"));
        document.Change("Notes", edit =>
        {
            var page = document.PageList[0];
            var shape = document.View.GetShape(0);
            Notes.Mark(edit, page, shape, NoteKind.Highlight, [new RectD(40, 80, 90, 105)], new Ink(255, 255, 0), "Change this sum");
            Notes.Mark(edit, page, shape, NoteKind.Highlight, [new RectD(140, 80, 190, 105)], new Ink(255, 255, 0));
            edit.Catalog["AcroForm"] = new PdfDict { ["Fields"] = PdfArray.Of(Hidden(edit, page, "code", "4711"), Hidden(edit, page, "nothing", "")) };
        });
        document.Change("Fix", edit => Notes.Flatten(edit, document.PageList[0]));
        using var after = Samples.Open(document.Bytes());
        Assert.Equal("Change this sum", Assert.Single(after.GetNotes(0)).Text);
        var all = Everything(after);
        Assert.Contains("(4711)", all);
        Assert.DoesNotContain("(nothing)", all);

        static PdfRef Hidden(PdfFile.Edit edit, PdfRef page, string name, string value)
        {
            var made = edit.Add(new PdfDict { ["Type"] = new PdfName("Annot"), ["Subtype"] = new PdfName("Widget"), ["FT"] = new PdfName("Tx"), ["T"] = PdfString.Text(name), ["V"] = PdfString.Text(value), ["F"] = 2L, ["Rect"] = PdfArray.Numbers(0, 0, 9, 9) });
            Notes.AddTo(edit, page, made);
            return made;
        }
    }

    [Fact]
    public void AnOldPictureOfAFieldIsMadeAgain()
    {
        using var document = Samples.Open(Samples.Pages(["Text"], "/AcroForm<</Fields[6 0 R 7 0 R]/NeedAppearances true>>",
            "<</Type/Annot/Subtype/Widget/FT/Tx/T(a)/V(New value)/DA(/Helv 12 Tf 0 g)/F 4/Rect[40 40 200 60]/AP<</N 8 0 R>>>>",
            "<</Type/Annot/Subtype/Widget/FT/Tx/T(b)/F 4/Rect[40 100 200 130]/MK<</BG[1 0 0]>>>>",
            Samples.Stream("BT /F1 12 Tf 2 5 Td (Old value) Tj ET", "/Type/XObject/Subtype/Form/BBox[0 0 160 20]/Resources<</Font<</F1 3 0 R>>>>")));
        document.Change("Fix", edit =>
        {
            edit.ChangeDict(document.PageList[0])["Annots"] = PdfArray.Of(new PdfRef(6), new PdfRef(7));
            Notes.Flatten(edit, document.PageList[0]);
        });
        Assert.Contains("New value", document.TextOf(0));
        Assert.DoesNotContain("Old value", document.TextOf(0));
        Assert.True(document.InkIn(0, new RectD(45, 175, 195, 195)) > 1000);
    }

    [Theory]
    [InlineData("<</Type/Annot/Subtype/Square/IC[0 0 1]/C[1 0 0]/Rect[100 100 200 200]>>")]
    [InlineData("<</Type/Annot/Subtype/Circle/IC[0 0 1]/Rect[100 100 200 200]>>")]
    [InlineData("<</Type/Annot/Subtype/Polygon/IC[0 0 1]/Vertices[100 100 200 100 200 200 100 200]/Rect[100 100 200 200]>>")]
    [InlineData("<</Type/Annot/Subtype/FreeText/C[0 0 1]/DA(/Helv 9 Tf 1 g)/Contents(Hi)/Rect[100 100 200 200]>>")]
    public void WhatIsFilledStaysFilled(string note)
    {
        using var document = Samples.Open(Samples.Pages(["Text"], "", note));
        document.Change("Fix", edit =>
        {
            edit.ChangeDict(document.PageList[0])["Annots"] = PdfArray.Of(new PdfRef(6));
            Notes.Flatten(edit, document.PageList[0]);
        });
        var picture = document.View.DrawPage(0, 1);
        var middle = picture.Pixels.AsSpan((160 * picture.Width + 150) * 4, 3).ToArray();
        Assert.True(middle.Max() > 200 && middle.Min() < 50, string.Join(' ', middle));
        Assert.Empty(document.GetNotes(0));
    }

    /// <summary>A lock can be for the attachments alone, or for everything but them.</summary>
    [Theory]
    [InlineData("Identity", "StdCF")]
    [InlineData("StdCF", "Identity")]
    public void AttachmentsCanHaveALockOfTheirOwn(string others, string files)
    {
        var lockOf = new Encryption("open", "owner").Dict;
        lockOf["StmF"] = lockOf["StrF"] = new PdfName(others);
        lockOf["EFF"] = new PdfName(files);
        var opened = Encryption.Open(lockOf, [], "open")!.For(7);
        var attachment = new PdfDict { ["Type"] = new PdfName("EmbeddedFile") };
        byte[] data = [1, 2, 3, 4];
        Assert.Equal(files == "Identity", opened.Encrypt(data, attachment).AsSpan().SequenceEqual(data));
        Assert.Equal(others == "Identity", opened.Encrypt(data, new PdfDict()).AsSpan().SequenceEqual(data));
        Assert.Equal(data, opened.Decrypt(opened.Encrypt(data, attachment), attachment));
    }

    /// <summary>Parts without a list of their own, and letters that are drawings made of letters.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NobodyWaitsForeverForAPage(bool isFont)
    {
        const int depth = 12;
        var objects = new List<string>
        {
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Count 1/Kids[3 0 R]/MediaBox[0 0 400 300]>>",
            isFont ? "<</Type/Page/Parent 2 0 R/Contents 4 0 R/Resources<</Font<</T 5 0 R>>>>>>"
                : $"<</Type/Page/Parent 2 0 R/Contents 4 0 R/Resources<</XObject<<{string.Concat(Enumerable.Range(0, depth).Select(i => $"/F{i} {5 + i} 0 R"))}>>>>>>",
            Samples.Stream(isFont ? "BT /T 1 Tf (a) Tj ET" : "/F0 Do")
        };
        for (int i = 0; i < depth; i++)
        {
            bool isLast = i == depth - 1;
            if (!isFont)
            {
                objects.Add(Samples.Stream(isLast ? "0 0 1 1 re f" : string.Concat(Enumerable.Repeat($"/F{i + 1} Do ", 10)), "/Type/XObject/Subtype/Form/BBox[0 0 400 300]"));
                continue;
            }

            objects.Add($"<</Type/Font/Subtype/Type3/FontBBox[0 0 1 1]/FontMatrix[1 0 0 1 0 0]/FirstChar 97/LastChar 97/Widths[1]/Encoding<</Differences[97/a]>>/CharProcs<</a {6 + i * 2} 0 R>>/Resources<<{(isLast ? "" : $"/Font<</T {7 + i * 2} 0 R>>")}>>>>");
            objects.Add(Samples.Stream(isLast ? "1 0 d0 0 0 1 1 re f" : i % 2 == 0 ? "1 0 d0 BT /T 1 Tf (\\141aaaaaaaaa) Tj ET" : "1 0 d0 BT /T 1 Tf <61616161616161616161> Tj ET"));
        }

        using var document = Samples.Open(Samples.Pdf(objects));
        Assert.Throws<PdfFormatException>(() => document.View.DrawPage(0, 1));
    }

    [Fact]
    public void AttachmentsComeAlongWhenFilesAreJoined()
    {
        var file = Samples.Pages(["Text"], "/Names<</EmbeddedFiles<</Names[(a.txt)6 0 R]>>>>", "<</Type/Filespec/F(a.txt)/EF<</F 7 0 R>>>>", Samples.Stream("attached words", "/Type/EmbeddedFile"));
        using var one = Samples.Open(file);
        using var both = PdfDocument.Create((edit, pages) =>
        {
            pages.AddRange(Pages.Import(edit, one.Copy(), [0]));
            pages.AddRange(Pages.Import(edit, one.Copy(), [0]));
        });
        var names = both.File.Array(both.File.Dict(both.File.Dict(both.File.Catalog.Get("Names"))!.Get("EmbeddedFiles"))!.Get("Names"))!;
        Assert.Equal(["a 2.txt", "a.txt"], names.Where((_, i) => i % 2 == 0).Select(both.File.Text));
        Assert.Equal("attached words", both.File.Text(both.File.Dict(both.File.Dict(names[1])!.Get("EF"))!.Get("F")));
    }

    /// <summary>One page of many that share a list is not as large as all of them.</summary>
    [Fact]
    public void APageTakesOnlyWhatItUses()
    {
        using var document = Samples.Open(Samples.Pdf(
        [
            "<</Type/Catalog/Pages 2 0 R>>",
            "<</Type/Pages/Count 2/Kids[3 0 R 4 0 R]/MediaBox[0 0 400 300]/Resources<</XObject<</One 7 0 R/Two 8 0 R>>>>>>",
            "<</Type/Page/Parent 2 0 R/Contents 5 0 R>>",
            "<</Type/Page/Parent 2 0 R/Contents 6 0 R>>",
            Samples.Stream("/One Do"),
            Samples.Stream("/Two Do"),
            Samples.Stream("1 0 0 rg 0 0 11 11 re f", "/Type/XObject/Subtype/Form/BBox[0 0 400 300]"),
            Samples.Stream("0 0 1 rg 0 0 22 22 re f", "/Type/XObject/Subtype/Form/BBox[0 0 400 300]")
        ]));
        using var part = PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, document.Copy(), [1])));
        var all = Encoding.Latin1.GetString(Samples.Everything(part.Bytes()));
        Assert.Contains("22 22 re", all);
        Assert.DoesNotContain("11 11 re", all);
    }

    /// <summary>A new large file is read from a temporary one. What was saved from it is another file, with its parts at other places.</summary>
    [Theory]
    [InlineData("lock")]
    [InlineData("move")]
    [InlineData("delete")]
    public void ALargeNewFileCanBeSavedAgainAndAgain(string first)
    {
        long before = PdfDocument.Large;
        PdfDocument.Large = 100;
        try
        {
            using var from = Samples.Open(Samples.Pages("one", "two", "three"));
            using var made = PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, from.Copy(), [0, 1, 2])));
            string path = Path.Combine(_folder, "large.pdf");
            string[] left = first switch { "move" => ["three", "one", "two"], "delete" => ["two", "three"], _ => ["one", "two", "three"] };
            var list = made.PageList;
            if (first == "lock")
                made.SetLock("Lock", new PasswordLock("open", null));
            else
                made.Change(first, edit => Pages.Set(edit, first == "move" ? [list[2], list[0], list[1]] : [list[1], list[2]]));
            made.Save(path);
            for (int i = 0; i < 2; i++)
            {
                made.Change("Turn", edit => Pages.Rotate(edit, made.PageList[0], 90));
                Assert.Equal(left, made.Texts());
                made.Save();
                using var saved = PdfDocument.Open(path, first == "lock" ? "open" : null);
                Assert.Equal(left, saved.Texts());
            }

            while (made.CanUndo)
                made.Undo();
            Assert.Equal(["one", "two", "three"], made.Texts());
        }
        finally
        {
            PdfDocument.Large = before;
        }
    }

    /// <summary>What was read from a file that somebody writes into meanwhile may be half of the old and half of the new.</summary>
    [Fact]
    public void KnowsWhenAFileWasChangedWhileItWasRead()
    {
        string path = Path.Combine(_folder, "source.pdf");
        File.WriteAllBytes(path, Samples.Pages("one", "two"));
        using var from = PdfDocument.Open(path);
        var part = from.Copy();
        Assert.False(from.IsOvertaken());
        File.WriteAllBytes(path, Samples.Pages("six", "ten"));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        Assert.True(from.IsOvertaken());
        Assert.Throws<FileChangedException>(() => PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, part, [0], staysOpen: true)), lockedLike: from));
    }

    private sealed class Huge : IByteSource
    {
        public long Length => 5_000_000_000;
        public int Read(long offset, Span<byte> target) => throw new InvalidOperationException("It is not even looked at.");
        public void Dispose() { }
    }

    [Fact]
    public void SaysThatAFileIsTooLargeForWindows()
    {
        if (OperatingSystem.IsWindows())
            Assert.Throws<FileTooLargeException>(() => PdfDocument.Open(new Huge()));
    }
}
