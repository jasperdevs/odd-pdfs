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
}
