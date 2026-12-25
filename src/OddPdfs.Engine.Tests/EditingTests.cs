using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Tests;

public class EditingTests
{
    [Fact]
    public void PutsFilesTogether()
    {
        using var document = Samples.Open(Samples.Pages("One", "Two"));
        var other = PdfFile.Load(new MemorySource(Samples.Turned(90)));
        document.Change("Add", edit =>
        {
            var pages = document.PageList.ToList();
            pages.InsertRange(1, Pages.Import(edit, other, [0, 0]));
            pages.Add(Pages.AddBlank(edit, 200, 100));
            Pages.Set(edit, pages);
        });
        using var saved = Samples.Open(document.Bytes());
        Assert.Equal(["One", "Turned", "Turned", "Two", ""], saved.Texts());
        Assert.Equal((300, 400), saved.View.GetSize(1));
        Assert.Equal((200, 100), saved.View.GetSize(4));
    }

    [Fact]
    public void KeepsFormsWhenFilesArePutTogether()
    {
        using var document = Samples.Open(Samples.Form());
        document.Change("Fill", edit => Fields.Fill(edit, document.GetFields().First(field => field.Name == "name"), "First"));
        var other = PdfFile.Load(new MemorySource(Samples.Form()));
        document.Change("Add", edit => Pages.Set(edit, [.. document.PageList, .. Pages.Import(edit, other, [0])]));
        using var saved = Samples.Open(document.Bytes());
        var names = saved.GetFields().Select(field => (field.Page, field.Name)).ToList();
        Assert.Contains((0, "name"), names);
        Assert.Contains((1, "name 2"), names);
        saved.Change("Fill", edit => Fields.Fill(edit, saved.GetFields().First(field => field.Name == "name 2"), "Second"));
        Assert.Equal(["First", "Second"], saved.GetFields().Where(field => field.Kind == FieldKind.Text).Select(field => field.Value));
        Assert.Equal(10, names.Count);
    }

    [Fact]
    public void APartKeepsTheTitleAndHasNoLinksToPagesThatAreGone()
    {
        using var document = Samples.Open(Samples.Pdf(
        [
            "<</Type/Catalog/Pages 2 0 R/Dests<</three[5 0 R/Fit]>>>>",
            "<</Type/Pages/Count 3/Kids[3 0 R 4 0 R 5 0 R]/MediaBox[0 0 300 400]>>",
            "<</Type/Page/Parent 2 0 R/Annots[<</Type/Annot/Subtype/Link/Rect[10 10 60 30]/Dest[4 0 R/Fit]>><</Type/Annot/Subtype/Link/Rect[70 10 90 30]/A<</S/GoTo/D/three>>>><</Type/Annot/Subtype/Link/Rect[100 10 160 30]/A<</S/URI/URI(https://example.com/a)>>>>]>>",
            "<</Type/Page/Parent 2 0 R>>",
            "<</Type/Page/Parent 2 0 R>>"
        ]));
        document.Change("About", edit => AboutFile.Set(edit, new Dictionary<string, string> { ["Title"] = "Garden", ["Author"] = "Jane" }));
        Assert.Equal(3, document.View.GetLinks(0).Count);
        using var part = PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, document.Copy(), [0, 1])), lockedLike: document);
        Assert.Equal(("Garden", "Jane"), (part.View.GetAbout("Title"), part.View.GetAbout("Author")));
        Assert.Equal([1, -1], part.View.GetLinks(0).Select(link => link.Address is null ? link.Page : -1));
    }

    [Fact]
    public void CopiesAPage()
    {
        using var document = Samples.Open(Samples.Pages("One", "Two"));
        document.Change("Copy", edit => Pages.Set(edit, [document.PageList[0], Pages.Duplicate(edit, document.PageList[0]), document.PageList[1]]));
        document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[1], -90));
        using var saved = Samples.Open(document.Bytes());
        Assert.Equal(["One", "One", "Two"], saved.Texts());
        Assert.Equal((400, 300), saved.View.GetSize(0));
        Assert.Equal((300, 400), saved.View.GetSize(1));
    }

    [Fact]
    public void ForgetsTheFieldsOfRemovedPages()
    {
        using var document = Samples.Open(Samples.Pages("Plain"));
        var form = PdfFile.Load(new MemorySource(Samples.Form()));
        document.Change("Add", edit => Pages.Set(edit, [.. document.PageList, .. Pages.Import(edit, form, [0])]));
        Assert.Equal(5, document.GetFields().Count);
        document.Change("Delete", edit => Pages.Set(edit, [document.PageList[0]]));
        Assert.False(document.File.Catalog.ContainsKey("AcroForm"));
        Assert.False(Samples.Has(Samples.Everything(document.Bytes()), "Your name"));
    }

    [Theory]
    [InlineData("WinAnsiEncoding")]
    [InlineData("PDFDocEncoding")]
    public void FillsInAForm(string encoding)
    {
        // With the second one, the font of the form is not used, but one of our own.
        using var document = Samples.Open(System.Text.Encoding.Latin1.GetBytes(System.Text.Encoding.Latin1.GetString(Samples.Form()).Replace("/WinAnsiEncoding", "/" + encoding)));
        var fields = document.GetFields();
        Assert.Equal([FieldKind.Text, FieldKind.CheckBox, FieldKind.Radio, FieldKind.Radio, FieldKind.Combo], fields.Select(field => field.Kind));
        Assert.Equal(new RectD(100, 25, 300, 50), fields[0].Area);
        Assert.Equal("Your name", fields[0].Hint);
        Assert.Equal([("s", "Small"), ("l", "Large")], fields[4].Options);
        document.Change("Fill", edit =>
        {
            Fields.Fill(edit, fields[0], "J\u00F6rg O'Neil (1)");
            Fields.Fill(edit, fields[1], fields[1].On);
            Fields.Fill(edit, fields[3], fields[3].On);
            Fields.Fill(edit, fields[4], "l");
        }, onlyNotes: true);
        using var saved = Samples.Open(document.Bytes());
        var after = saved.GetFields();
        Assert.Equal("J\u00F6rg O'Neil (1)", after[0].Value);
        Assert.Equal([true, false, true], after.Skip(1).Take(3).Select(field => field.IsOn));
        Assert.Equal("l", after[4].Value);
        // Other readers show nothing when a font has a name that is not listed.
        foreach (var field in (FieldPlace[])[after[0], after[4]])
        {
            var look = (PdfStream)saved.File.Resolve(saved.File.Dict(saved.File.Dict(field.Reference)!["AP"])!["N"])!;
            var fonts = saved.File.Dict(saved.File.Dict(look.Dict["Resources"])!["Font"])!;
            Assert.Contains($"/{Assert.Single(fonts).Key} ", System.Text.Encoding.Latin1.GetString(saved.File.Unpack(look)));
        }

        // It can be seen, by a reader that only shows what is there.
        Assert.True(saved.InkIn(0, after[0].Area.Grow(-3)) > 100);
        Assert.True(saved.InkIn(0, after[1].Area) > 20);
        Assert.Equal((255, 0, 0), saved.ColorAt(0, after[3].Area.Middle.X, after[3].Area.Middle.Y));
        Assert.Equal((255, 255, 255), saved.ColorAt(0, after[2].Area.Middle.X, after[2].Area.Middle.Y));
        Assert.True(saved.InkIn(0, after[4].Area) > 50);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void PutsNotesWhereTheyBelong(int degrees)
    {
        using var document = Samples.Open(Samples.Turned(degrees));
        var shape = document.View.GetShape(0);
        var place = new RectD(20, 20, 120, 60);
        var ink = new Ink(200, 30, 40);
        var between = new RectD(130, 102, 199, 128);
        int before = document.InkIn(0, between);
        document.Change("Notes", edit =>
        {
            var page = document.PageList[0];
            Notes.Shape(edit, page, shape, NoteKind.Rectangle, new PointD(20, 20), new PointD(120, 60), ink, 3);
            Notes.Write(edit, page, shape, new RectD(20, 80, 200, 100), "Written here", ink, 14);
            Notes.Draw(edit, page, shape, [[new(20, 130), new(60, 150), new(100, 130)]], ink, 4);
            Notes.Comment(edit, page, shape, new PointD(200, 20), "A note", ink);
            Notes.StampDrawing(edit, page, shape, new RectD(150, 130, 250, 170), [[new(0.1, 0.9), new(0.5, 0.1), new(0.9, 0.9)]], ink, 0.05, "Signature");
        }, onlyNotes: true);
        using var saved = Samples.Open(document.Bytes());
        var notes = saved.GetNotes(0);
        Assert.Equal([NoteKind.Rectangle, NoteKind.Text, NoteKind.Ink, NoteKind.Note, NoteKind.Picture], notes.Select(note => note.Kind));
        Assert.Equal(["Written here", "A note"], notes.Where(note => note.Text.Length > 0).Select(note => note.Text));
        Assert.InRange(notes[0].Area.Left, 18, 19);
        Assert.InRange(notes[0].Area.Bottom, 61, 62);
        // Everything it draws is inside of its own area, upright, and in its color.
        Assert.Equal((200, 30, 40), saved.ColorAt(0, 70, 20));
        foreach (var note in notes)
            Assert.True(saved.InkIn(0, note.Area) > 30, note.Kind.ToString());
        Assert.Equal(before, saved.InkIn(0, between));
        // The signature is a roof: its top is in the middle, wherever the page is turned to.
        Assert.True(saved.InkIn(0, new RectD(190, 130, 210, 142)) > 0);
        Assert.Equal(document.InkIn(0, new RectD(190, 160, 210, 172)), saved.InkIn(0, new RectD(190, 160, 210, 172)));
    }

    /// <summary>Other words, another color, and larger letters are what every reader shows, and it stays the same note.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public void TextOnThePageIsWrittenAnew(int degrees)
    {
        using var document = Samples.Open(Samples.Turned(degrees));
        var shape = document.View.GetShape(0);
        var red = new Ink(200, 30, 40);
        document.Change("Text", edit => Notes.Write(edit, document.PageList[0], shape, new RectD(20, 80, 80, 100), "Hello", red, 14, "Jane"), onlyNotes: true);
        var note = Assert.Single(document.GetNotes(0));
        Assert.Equal((red, 14, "Jane"), (note.Color, note.Size, note.Author));
        document.Change("Text", edit => Notes.Rewrite(edit, document.PageList[0], shape, note.Reference, new RectD(20, 80, 250, 100), "Hello world abc", note.Color, note.Size), onlyNotes: true);
        using var saved = Samples.Open(document.Bytes());
        var now = Assert.Single(saved.GetNotes(0));
        Assert.Equal(note.Reference, Assert.Single(document.GetNotes(0)).Reference);
        Assert.Equal(("Hello world abc", red, 14, "Jane"), (now.Text, now.Color, now.Size, now.Author));
        // The drawing itself has the new words.
        saved.Change("Fix", edit => Notes.Flatten(edit, saved.PageList[0]));
        Assert.Contains("Hello world abc", saved.TextOf(0));

        // Twice as large with the mouse, and then changed: the letters stay as large as they are.
        document.Change("Size", edit => Notes.Place(edit, note.Reference, shape, new RectD(20, 80, 20 + now.Area.Width * 2, 80 + now.Area.Height * 2)));
        Assert.Equal(28, Assert.Single(document.GetNotes(0)).Size, 1.0);
    }

    [Fact]
    public void NotesGetAnotherColor()
    {
        using var document = Samples.Open(Samples.Pages("Hello there"));
        var shape = document.View.GetShape(0);
        Ink yellow = new(255, 216, 77), green = new(0, 160, 40);
        document.Change("Notes", edit =>
        {
            var page = document.PageList[0];
            Notes.Mark(edit, page, shape, NoteKind.Highlight, [new RectD(20, 150, 120, 170)], yellow, "Kept", "Jane");
            Notes.Draw(edit, page, shape, [[new(20, 220), new(60, 220), new(100, 220)]], yellow, 8);
            Notes.Shape(edit, page, shape, NoteKind.Rectangle, new PointD(150, 150), new PointD(200, 200), yellow, 6);
            Notes.Write(edit, page, shape, new RectD(20, 240, 200, 260), "Written", yellow, 14);
            Notes.StampDrawing(edit, page, shape, new RectD(150, 230, 250, 270), [[new(0.1, 0.9), new(0.9, 0.1)]], yellow, 0.05, "Signature");
        }, onlyNotes: true);
        var notes = document.GetNotes(0);
        document.Change("Color", edit =>
        {
            foreach (var note in notes)
                Assert.Equal(note.Kind != NoteKind.Picture, Notes.Recolor(edit, document.PageList[0], shape, note, green));
        }, onlyNotes: true);
        using var saved = Samples.Open(document.Bytes());
        var now = saved.GetNotes(0);
        Assert.Equal(notes.Select(note => (note.Text, note.Author, note.Area, note.Size)), now.Select(note => (note.Text, note.Author, note.Area, note.Size)));
        Assert.All(now.Where(note => note.Kind != NoteKind.Picture), note => Assert.Equal(green, note.Color));
        foreach (var place in (PointD[])[new(70, 160), new(60, 220), new(150, 175)])
            Assert.Equal((0, 160, 40), saved.ColorAt(0, place.X, place.Y));
    }

    [Fact]
    public void HighlightsSoThatTheTextCanBeRead()
    {
        using var document = Samples.Open(Samples.Pages("Hello there"));
        var text = document.View.GetText(0);
        var lines = text.LinesOf(0, 5);
        var line = Assert.Single(lines);
        document.Change("Highlight", edit => Notes.Mark(edit, document.PageList[0], document.View.GetShape(0), NoteKind.Highlight, lines, new Ink(255, 230, 0), "Hello"), onlyNotes: true);
        Assert.Equal((255, 230, 0), document.ColorAt(0, line.Left + 0.5, line.Top + 2));
        Assert.True(document.InkIn(0, line) > 100);
        var note = Assert.Single(document.GetNotes(0));
        Assert.Equal(NoteKind.Highlight, note.Kind);
        Assert.InRange(Assert.Single(note.Lines).Left, line.Left - 0.01, line.Left + 0.01);
        document.Change("Delete", edit => Notes.Delete(edit, document.PageList[0], note.Reference));
        Assert.Empty(document.GetNotes(0));
        Assert.Equal((255, 255, 255), document.ColorAt(0, line.Left + 0.5, line.Top + 2));
    }

    [Fact]
    public void MovesNotesAndMakesThemPermanent()
    {
        using var document = Samples.Open(Samples.Turned(90));
        var shape = document.View.GetShape(0);
        document.Change("Draw", edit => Notes.Shape(edit, document.PageList[0], shape, NoteKind.Oval, new PointD(20, 20), new PointD(60, 60), new Ink(0, 0, 255), 4), onlyNotes: true);
        document.Change("Move", edit => Notes.Place(edit, document.GetNotes(0)[0].Reference, shape, new RectD(200, 300, 280, 380)));
        Assert.Equal(0, document.InkIn(0, new RectD(10, 10, 70, 70)));
        int ink = document.InkIn(0, new RectD(195, 295, 285, 385));
        Assert.True(ink > 200);
        document.Change("Permanent", edit => Notes.Flatten(edit, document.PageList[0]));
        Assert.Empty(document.GetNotes(0));
        Assert.InRange(document.InkIn(0, new RectD(195, 295, 285, 385)), ink * 0.95, ink * 1.05);
        Assert.Equal("Turned", document.TextOf(0).Trim());
    }

    [Fact]
    public void MakesAFilledFormPermanent()
    {
        using var document = Samples.Open(Samples.Form());
        document.Change("Fill", edit => Fields.Fill(edit, document.GetFields()[0], "Permanent"));
        document.Change("Flatten", edit => Notes.Flatten(edit, document.PageList[0]));
        using var saved = Samples.Open(document.Bytes());
        Assert.Empty(saved.GetFields());
        Assert.False(saved.File.Catalog.ContainsKey("AcroForm"));
        Assert.Contains("Permanent", saved.TextOf(0));
    }

    [Fact]
    public void BlacksOutForGood()
    {
        using var document = Samples.Open(Samples.Secrets());
        Assert.Contains(Samples.Secret, document.TextOf(0));
        Assert.True(Samples.Has(Samples.Everything(document.Bytes()), Samples.Secret));
        var text = document.View.GetText(0);
        var (start, length) = text.Find(Samples.Secret)[0];
        var areas = text.LinesOf(start, length);
        document.BlackOut("Black out", new Dictionary<int, IReadOnlyList<RectD>> { [0] = areas });

        var saved = document.Bytes();
        // Not as it is, not unpacked, not as UTF-16, not as hexadecimal.
        Assert.False(Samples.Has(Samples.Everything(saved), Samples.Secret));
        Assert.False(Samples.Has(Samples.Everything(saved), "Zebra"));
        Assert.False(Samples.Has(Samples.Everything(saved), "Somebody"));
        using var after = Samples.Open(saved);
        Assert.Equal((0, 0, 0), after.ColorAt(0, areas[0].Middle.X, areas[0].Middle.Y));
        // The rest is still there, can be read, and can be found where it is.
        Assert.Contains("Public line", after.TextOf(0));
        Assert.Contains("stays", after.TextOf(0));
        Assert.DoesNotContain("Zebra", after.TextOf(0));
        Assert.Equal("Second page", after.TextOf(1).Trim());
        var before = text.LinesOf(text.Find("Public line")[0].Start, 11)[0];
        var found = after.View.GetText(0);
        var now = found.LinesOf(found.Find("Public line")[0].Start, 11)[0];
        Assert.InRange(now.Left, before.Left - 3, before.Left + 3);
        Assert.InRange(now.Right, before.Right - 3, before.Right + 3);
        Assert.InRange(now.Middle.Y, before.Middle.Y - 5, before.Middle.Y + 5);
        Assert.True(after.InkIn(0, before) > 200);
        Assert.Empty(after.GetFields());
        Assert.Equal("About \u2588\u2588\u2588", Assert.Single(after.View.GetOutline()).Title);
    }

    [Theory]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void BlacksOutOnTurnedPages(int degrees)
    {
        using var document = Samples.Open(Samples.Turned(degrees));
        var text = document.View.GetText(0);
        var area = text.LinesOf(0, 6).Aggregate((a, b) => a.Union(b));
        document.BlackOut("Black out", new Dictionary<int, IReadOnlyList<RectD>> { [0] = [area] });
        using var after = Samples.Open(document.Bytes());
        Assert.Equal("", after.TextOf(0).Trim());
        Assert.Equal((0, 0, 0), after.ColorAt(0, area.Middle.X, area.Middle.Y));
        Assert.Equal((255, 255, 255), after.ColorAt(0, 5, 5));
        Assert.Equal(document.View.GetSize(0), after.View.GetSize(0));
    }

    [Fact]
    public void ThereIsNoWayBackAfterSavingWhatWasBlackedOut()
    {
        string path = Path.Combine(Path.GetTempPath(), $"oddpdfs-test-{Guid.NewGuid():N}.pdf");
        try
        {
            File.WriteAllBytes(path, Samples.Secrets());
            using var document = PdfDocument.Open(path);
            document.BlackOut("Black out", new Dictionary<int, IReadOnlyList<RectD>> { [0] = [new RectD(0, 0, 400, 300)] });
            Assert.True(document.CanUndo);
            document.Save();
            Assert.False(document.CanUndo);
            Assert.Equal("", document.TextOf(0).Trim());
            document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 90));
            document.Save();
            Assert.False(Samples.Has(Samples.Everything(File.ReadAllBytes(path)), Samples.Secret));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void WritesHiddenWordsInEveryScript()
    {
        string[] words = ["Hello", "\u041F\u0440\u0438\u0432\u0435\u0442", "\u6F22\u5B57", "\u0645\u0631\u062D\u0628\u0627", "Stra\u00DFe"];
        using var document = Samples.Open(Samples.Turned(90));
        var empty = document.InkIn(0, new RectD(0, 0, 300, 400));
        document.Change("Words", edit => PageContent.AppendWords(edit, document.PageList[0], document.View.GetShape(0), words.Select((word, i) => (word, new RectD(30, 20 + i * 30, 130, 40 + i * 30)))));
        using var saved = Samples.Open(document.Bytes());
        var text = saved.View.GetText(0);
        foreach (var word in words.Where(word => word[0] is < '\u0600' or > '\u06FF'))
        {
            var (start, length) = Assert.Single(text.Find(word));
            var area = Assert.Single(text.LinesOf(start, length));
            int row = Array.IndexOf(words, word);
            Assert.InRange(area.Left, 28, 33);
            Assert.InRange(area.Right, 125, 135);
            Assert.InRange(area.Middle.Y, 22 + row * 30, 38 + row * 30);
        }

        Assert.Equal(5, text.Text.Count(c => c is >= '\u0600' and <= '\u06FF'));
        // Nobody sees them.
        Assert.Equal(empty, saved.InkIn(0, new RectD(0, 0, 300, 400)));
    }

    [Fact]
    public void MakesFilesSmaller()
    {
        var photo = Samples.Photo(1600, 1200);
        using var document = PdfDocument.Create((edit, pages) =>
        {
            pages.Add(Pictures.AddPage(edit, photo, PictureSheet.A4)!.Value);
            // The same picture once more.
            pages.Add(Pictures.AddPage(edit, photo, PictureSheet.A4)!.Value);
        });
        long before = document.Bytes().Length, last = before;
        Assert.True(before > photo.Length * 2);
        foreach (var options in (SmallerOptions[])[SmallerOptions.Lossless, SmallerOptions.Light, SmallerOptions.Medium, SmallerOptions.Strong])
        {
            var copy = document.Copy();
            var edit = copy.Begin();
            Smaller.Apply(edit, options);
            edit.Commit();
            using var smaller = Samples.Open(PdfWriter.ToBytes(copy));
            long size = smaller.Bytes().Length;
            Assert.True(size < last, $"{options}: {size} is not less than {last}");
            last = size;
            var (r, g, b) = smaller.ColorAt(1, 300, 400);
            var (r0, g0, b0) = document.ColorAt(1, 300, 400);
            Assert.True(Math.Abs(r - r0) + Math.Abs(g - g0) + Math.Abs(b - b0) < 60);
        }

        Assert.True(last < before / 10);
        // The document itself is as it was.
        Assert.False(document.CanUndo);
    }

    [Fact]
    public void MakesPagesOfPictures()
    {
        var pixels = new byte[40 * 20 * 4];
        for (int i = 0; i < pixels.Length; i += 4)
            (pixels[i], pixels[i + 3]) = (255, (byte)(i / 4 % 40 < 20 ? 255 : 0)); // the left half red, the right half clear
        using var png = new MemoryStream();
        new StbImageWriteSharp.ImageWriter().WritePng(pixels, 40, 20, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, png);
        using var document = PdfDocument.Create((edit, pages) =>
        {
            pages.Add(Pictures.AddPage(edit, png.ToArray())!.Value);
            pages.Add(Pictures.AddPage(edit, Samples.Photo(300, 200), PictureSheet.Letter)!.Value);
            Assert.Null(Pictures.AddPage(edit, "no picture"u8.ToArray()));
        });
        Assert.True(document.IsUnsaved);
        Assert.Equal((30, 15), document.View.GetSize(0));
        Assert.Equal((255, 0, 0), document.ColorAt(0, 7, 7));
        Assert.Equal((255, 255, 255), document.ColorAt(0, 22, 7));
        Assert.Equal((792, 612), document.View.GetSize(1));
        var image = document.View.DrawPage(1, 1);
        Assert.Equal([0x89, 0x50], Pictures.ToPng(image)[..2]);
        Assert.Equal((792, 612), Pictures.ReadJpeg(Pictures.ToJpeg(image)) is { } made ? (made.Width, made.Height) : default);
    }
}
