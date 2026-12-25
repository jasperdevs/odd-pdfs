using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Tests;

/// <summary>Chapters, links, fields, stamps, cropping, pictures, and what a file says about itself.</summary>
public class MakingTests
{
    private static string Tree(PdfDocument document)
    {
        static string Show(IReadOnlyList<OutlineItem> items) => string.Join(' ', items.Select(item => item.Title + (item.Page >= 0 ? item.Page + 1 : 0) + (item.Children.Count > 0 ? "(" + Show(item.Children) + ")" : "")));
        return Show(document.View.GetOutline());
    }

    [Fact]
    public void ChaptersAreAddedMovedNamedAndDeleted()
    {
        using var document = Samples.Open(Samples.Pages("One", "Two", "Three"));
        void Do(Action<PdfFile.Edit> change) => document.Change("Chapters", change);
        IReadOnlyList<int> Add(string title, int page, int[]? behind = null, bool inside = false)
        {
            IReadOnlyList<int> path = [];
            Do(edit => path = Chapters.Add(edit, title, document.PageList[page], document.View.GetShape(page), 50, behind, inside));
            return path;
        }

        Assert.Equal([0], Add("A", 0));
        Assert.Equal([1], Add("C", 2));
        Assert.Equal([1], Add("B", 1, [0]));
        Assert.Equal([1, 0], Add("b", 1, [1], true));
        Assert.Equal("A1 B2(b2) C3", Tree(document));
        Do(edit => Assert.Equal([0, 0], Chapters.Move(edit, [1], ChapterMove.In)));
        Assert.Equal("A1(B2(b2)) C3", Tree(document));
        Do(edit => Assert.Equal([0, 1], Chapters.Move(edit, [0, 0, 0], ChapterMove.Out)));
        Assert.Equal("A1(B2 b2) C3", Tree(document));
        Do(edit => Assert.Equal([0], Chapters.Move(edit, [1], ChapterMove.Up)));
        Do(edit => Assert.Null(Chapters.Move(edit, [0], ChapterMove.Up)));
        Assert.Equal("C3 A1(B2 b2)", Tree(document));
        Do(edit => Assert.Null(Chapters.MoveTo(edit, [1], [1, 0], ChapterPlace.Inside)));
        Do(edit => Assert.Null(Chapters.MoveTo(edit, [1], [0], ChapterPlace.Behind)));
        Do(edit => Assert.Equal([0, 0], Chapters.MoveTo(edit, [1], [0], ChapterPlace.Inside)));
        Assert.Equal("C3(A1(B2 b2))", Tree(document));
        Do(edit => Assert.Equal([1], Chapters.MoveTo(edit, [0, 0, 0], [0], ChapterPlace.Behind)));
        Assert.Equal("C3(A1(b2)) B2", Tree(document));
        Do(edit => Assert.Equal([0, 0, 0], Chapters.MoveTo(edit, [1], [0, 0, 0], ChapterPlace.Before)));
        Do(edit => Assert.Equal([1], Chapters.MoveTo(edit, [0, 0], [0], ChapterPlace.Behind)));
        Assert.Equal("C3 A1(B2 b2)", Tree(document));
        Do(edit => Chapters.Rename(edit, [1, 1], "Caf\u00E9 \u0416"));
        Do(edit => Chapters.Aim(edit, [1, 1], document.PageList[0], document.View.GetShape(0), 20));
        using var saved = Samples.Open(document.Bytes());
        Assert.Equal("C3 A1(B2 Caf\u00E9 \u04161)", Tree(saved));
        Assert.Equal(20, saved.View.GetOutline()[1].Children[1].Y!.Value, 0.5);
        saved.Change("Chapters", edit => Chapters.Delete(edit, [1]));
        saved.Change("Chapters", edit => Chapters.Delete(edit, [0]));
        Assert.Equal("", Tree(saved));
    }

    [Theory]
    [InlineData("example.com/a b", null)]
    [InlineData("example.com/a", "https://example.com/a")]
    [InlineData("HTTP://example.com", "http://example.com/")]
    [InlineData("anna@example.com", "mailto:anna@example.com")]
    [InlineData("tel:+4930123", "tel:+4930123")]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("file:///c:/x", null)]
    [InlineData("word", null)]
    public void OnlyRealAddressesBecomeLinks(string typed, string? address) => Assert.Equal(address, Links.Address(typed));

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(270)]
    public void LinksAreAddedReplacedAndRemoved(int degrees)
    {
        using var document = Samples.Open(Samples.Turned(degrees));
        var (page, shape, area) = (document.PageList[0], document.View.GetShape(0), new RectD(20, 30, 90, 50));
        document.Change("Link", edit => Links.Add(edit, page, shape, area, "https://example.com/"));
        document.Change("Link", edit => Links.Add(edit, page, shape, area, page, shape, 12));
        document.Change("Link", edit => Links.Add(edit, page, shape, new RectD(20, 80, 90, 100), "https://example.com/two"));
        using var saved = Samples.Open(document.Bytes());
        var links = saved.View.GetLinks(0);
        Assert.Equal([(0, null), (-1, "https://example.com/two")], links.Select(link => (link.Page, link.Address)));
        Assert.True(links[0].Area.Grow(1).Contains(new PointD(20, 30)) && links[0].Area.Grow(1).Contains(new PointD(90, 50)));
        saved.Change("Link", edit => Assert.True(Links.Remove(edit, saved.PageList[0], shape, area)));
        Assert.Single(saved.View.GetLinks(0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    public void CroppingShowsAPartAndCanBeTakenBack(int degrees)
    {
        using var document = Samples.Open(Samples.Turned(degrees));
        var page = document.PageList[0];
        var before = document.View.GetSize(0);
        var ink = Crop.Find(document.View, 0, 10)!.Value;
        document.Change("Crop", edit => Crop.Set(edit, page, document.View.GetShape(0), ink));
        Assert.Equal(ink.Width, document.View.GetSize(0).Width, 0.1);
        Assert.Equal(ink.Height, document.View.GetSize(0).Height, 0.1);
        Assert.Equal(ink.Width, document.Sizes[0].Width, 0.1);
        Assert.Equal("Turned", document.TextOf(0).Trim());
        Assert.True(document.InkIn(0, new RectD(0, 0, ink.Width, 8)) == 0);
        Assert.True(Crop.IsSet(document.File, page));
        document.Change("Whole", edit => Crop.Clear(edit, page));
        Assert.False(Crop.IsSet(document.File, page));
        Assert.True(document.View.GetSize(0).Width >= before.Width);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public void FieldsAreMadeNamedAndFilledIn(int degrees)
    {
        using var document = Samples.Open(Samples.Turned(degrees));
        var (page, shape) = (document.PageList[0], document.View.GetShape(0));
        document.Change("Fields", edit =>
        {
            Fields.Create(edit, page, shape, FieldKind.Text, new RectD(10, 10, 110, 30), "Name");
            Fields.Create(edit, page, shape, FieldKind.CheckBox, new RectD(10, 40, 24, 54), "Yes");
            Assert.Equal("Name 2", Fields.Create(edit, page, shape, FieldKind.Combo, new RectD(10, 60, 110, 80), "Name", options: ["Small", "Large"]).Name);
        });
        FieldPlace Field(string name) => document.GetFields().Single(field => field.Name == name);
        Assert.Equal(["Name", "Yes", "Name 2"], document.GetFields().Select(field => field.Name));
        Assert.Equal(100, Field("Name").Area.Width, 0.1);
        document.Change("Fill", edit =>
        {
            Fields.Fill(edit, Field("Name"), "Ada");
            Fields.Fill(edit, Field("Yes"), Field("Yes").On);
            Fields.Fill(edit, Field("Name 2"), "Large");
        });
        document.Change("Describe", edit => Fields.Describe(edit, Field("Name 2"), "Size", ["Large", "Huge"]));
        document.Change("Move", edit => Fields.Place(edit, Field("Yes"), shape, new RectD(130, 40, 150, 60)));
        using var saved = Samples.Open(document.Bytes());
        Assert.Equal(["Ada", "Yes", "Large"], saved.GetFields().Select(field => field.Value));
        Assert.Equal("Size", saved.GetFields()[2].Name);
        Assert.True(saved.InkIn(0, new RectD(13, 12, 60, 28)) > 10);
        Assert.True(saved.InkIn(0, new RectD(132, 42, 148, 58)) > 10);
        saved.Change("Delete", edit => Fields.Delete(edit, saved.PageList[0], saved.GetFields()[0]));
        Assert.Equal(["Yes", "Size"], saved.GetFields().Select(field => field.Name));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public void StampsAreUprightAndStayOnThePage(int degrees)
    {
        using var document = Samples.Open(Samples.Turned(degrees));
        document.Change("Stamp", edit => Notes.StampWords(edit, document.PageList[0], document.View.GetShape(0), new PointD(5, 5), "PAID", "25 December 2026, Ada", new Ink(200, 30, 30)));
        using var saved = Samples.Open(document.Bytes());
        var note = Assert.Single(saved.GetNotes(0));
        Assert.Equal(0, note.Area.Left, 0.5);
        Assert.Equal(0, note.Area.Top, 0.5);
        Assert.True(note.Area.Width > note.Area.Height);
        Assert.Contains("PAID", note.Text);
        Assert.True(saved.InkIn(0, note.Area) > 300);
    }

    [Fact]
    public void WhatTheFileSaysAboutItselfIsChangedInBothPlaces()
    {
        const string xmp = "<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description xmlns:dc='http://purl.org/dc/elements/1.1/' xmlns:pdfaid='http://www.aiim.org/pdfa/ns/id/' pdfaid:part='2'><dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Old</rdf:li></rdf:Alt></dc:title><dc:creator><rdf:Seq><rdf:li>One</rdf:li><rdf:li>Two</rdf:li></rdf:Seq></dc:creator></rdf:Description></rdf:RDF></x:xmpmeta>";
        using var document = Samples.Open(Samples.Pages(["One"], "/Metadata 6 0 R", Samples.Stream(xmp, "/Type/Metadata/Subtype/XML")));
        document.Change("About", edit => AboutFile.Set(edit, new Dictionary<string, string> { ["Title"] = "R&D $1", ["Author"] = "Ada \u0416", ["Subject"] = "" }));
        var bytes = document.Bytes();
        using var saved = Samples.Open(bytes);
        Assert.Equal(("R&D $1", "Ada \u0416", ""), (saved.View.GetAbout("Title"), saved.View.GetAbout("Author"), saved.View.GetAbout("Subject")));
        string about = saved.File.Text(saved.File.Catalog.Get("Metadata"))!;
        Assert.Contains("R&amp;D $1</rdf:li>", about);
        Assert.DoesNotContain("Two", about);
        Assert.Contains("pdfaid:part='2'", about);
    }

    [Theory]
    [InlineData(3.4, 0)]
    [InlineData(-1.2, 0)]
    [InlineData(0.6, 90)]
    [InlineData(0, 0)]
    public void ScansThatLieCrookedAreStraightened(double degrees, int rotation)
    {
        var sheet = new Sheet();
        for (int i = 0; i < 24; i++)
            sheet.Text(11, 70, 80 + i * 24, "The rent is paid on the first day of each month, and the water is a part of it."[..(i % 4 == 3 ? 30 : 78)]);
        using var page = Samples.Open(sheet.Pdf());
        var picture = page.View.DrawPage(0, 150 / 72d);
        using var document = Samples.Open(Samples.Pages(["One"]));
        var reference = document.PageList[0];
        document.Change("Scan", edit =>
        {
            var (sin, cos) = Math.SinCos(-degrees * Math.PI / 180);
            var dict = edit.ChangeDict(reference);
            string turn = string.Join(' ', new[] { cos, sin, -sin, cos }.Select(value => value.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture)));
            dict["MediaBox"] = PdfArray.Numbers(0, 0, Sheet.Width, Sheet.Height);
            dict["Rotate"] = (long)rotation;
            dict["Contents"] = edit.Add(new PdfStream([], System.Text.Encoding.ASCII.GetBytes(FormattableString.Invariant($"1 0 0 1 {Sheet.Width / 2} {Sheet.Height / 2} cm {turn} 0 0 cm {Sheet.Width} 0 0 {Sheet.Height} {-Sheet.Width / 2} {-Sheet.Height / 2} cm /Im Do"))));
            dict["Resources"] = new PdfDict { ["XObject"] = new PdfDict { ["Im"] = Pictures.Add(edit, Pictures.ToPng(picture))!.Value.Reference } };
        });
        var tilt = Scans.TiltOf(document.View, 0);
        if (degrees == 0)
        {
            Assert.Null(tilt);
            return;
        }

        Assert.Equal(degrees, tilt!.Value, 0.15);
        document.Change("Straighten", edit => Scans.Straighten(edit, reference, document.View.GetShape(0), tilt.Value));
        Assert.Null(Scans.TiltOf(document.View, 0));
    }

    [Fact]
    public void PicturesAreSavedAsTheyAreInTheFile()
    {
        byte[] photo = Samples.Photo(300, 200), other = Samples.Photo(120, 90, 2);
        var clear = new Pictures.Raw(40, 20, [.. Enumerable.Range(0, 40 * 20).SelectMany(i => (byte[])[200, (byte)i, 10, (byte)(i % 40 * 6)])]);
        using var document = Samples.Open(Samples.Pages(["One"]));
        var (page, shape) = (document.PageList[0], document.View.GetShape(0));
        document.Change("Add", edit =>
        {
            Notes.Stamp(edit, page, shape, new RectD(20, 60, 80, 100), Pictures.Add(edit, photo)!.Value.Reference, "Picture");
            Notes.Stamp(edit, page, shape, new RectD(100, 60, 140, 80), Pictures.Add(edit, clear), "Picture");
        });
        IReadOnlyList<Note> Added() => Notes.List(document.File, document.PageList, 0, shape);
        (byte[] Data, bool IsPhoto) Saved(PagePicture picture) => PagePictures.Save(document.File, document.View, 0, picture);
        Assert.Equal(photo, Saved(PagePictures.Of(document.File, Added()[0])!).Data);
        Assert.Equal(clear.Rgba, Pictures.Read(Saved(PagePictures.Of(document.File, Added()[1])!).Data)!.Rgba);

        // Another one in its place keeps its shape.
        document.Change("Replace", edit => Notes.ReplacePicture(edit, page, shape, Added()[0], Pictures.Add(edit, other)!.Value.Reference, 0.75));
        var now = Added().Single(note => PagePictures.Of(document.File, note)!.Width == 120);
        Assert.Equal((new PointD(50, 80), 40, 53.3), (new PointD(Math.Round(now.Area.Middle.X, 1), Math.Round(now.Area.Middle.Y, 1)), Math.Round(now.Area.Height, 1), Math.Round(now.Area.Width, 1)));
        Assert.Equal(other, Saved(PagePictures.Of(document.File, now)!).Data);

        // Once they are a part of the page they are in groups, and are found and saved the same.
        document.Change("Flatten", edit => Notes.Flatten(edit, document.PageList[0]));
        var all = PagePictures.All(document.File, document.PageList[0], shape);
        Assert.Equal([40, 120], all.Select(picture => picture.Width).Order());
        Assert.Equal(other, Saved(all.Single(picture => picture.Width == 120)).Data);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public void PicturesOfThePageAreMovedReplacedAndTakenOut(int degrees)
    {
        const string red = "\u00FF\u0000\u0000";
        using var document = Samples.Open(Samples.Pdf(
        [
            "<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 1/Kids[4 0 R]>>", "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            $"<</Type/Page/Parent 2 0 R/MediaBox[0 0 400 300]/Rotate {degrees}/Resources<</Font<</F1 3 0 R>>/XObject<</Im1 6 0 R>>>>/Contents 5 0 R>>",
            Samples.Stream("q 2 0 0 2 10 10 cm q 50 0 0 40 20 30 cm /Im1 Do Q Q BT /F1 12 Tf 200 250 Td (Text) Tj ET"),
            Samples.Stream(red, "/Type/XObject/Subtype/Image/Width 1/Height 1/BitsPerComponent 8/ColorSpace/DeviceRGB")
        ]));
        var (page, shape) = (document.PageList[0], document.View.GetShape(0));
        PagePicture Picture() => Assert.Single(PagePictures.List(document.File, page, shape));
        (int, int, int) Color(PointD at) => document.ColorAt(0, at.X, at.Y);
        var first = Picture().Area;
        Assert.Equal(100 * 80, first.Width * first.Height, 1);
        Assert.Equal((255, 0, 0), Color(first.Middle));
        var place = new RectD(10, 10, 60, 40);
        document.Change("Move", edit => PagePictures.Place(edit, page, shape, Picture(), place));
        Assert.Equal(place.Left, Picture().Area.Left, 0.1);
        Assert.Equal(place.Bottom, Picture().Area.Bottom, 0.1);
        Assert.Equal((255, 255, 255), Color(first.Middle));
        Assert.Equal((255, 0, 0), Color(place.Middle));
        document.Change("Replace", edit => PagePictures.Replace(edit, page, shape, Picture(), edit.Add(new PdfStream(new PdfDict { ["Type"] = new PdfName("XObject"), ["Subtype"] = new PdfName("Image"), ["Width"] = 1L, ["Height"] = 1L, ["BitsPerComponent"] = 8L, ["ColorSpace"] = new PdfName("DeviceRGB") }, [0, 0, 255]))));
        Assert.Equal((0, 0, 255), Color(place.Middle));
        Assert.Equal((255, 255, 255), Color(new PointD(place.Left + 3, place.Middle.Y)));
        document.Change("Out", edit => PagePictures.TakeOut(edit, page, shape, Picture()));
        Assert.Equal((255, 255, 255), Color(place.Middle));
        Assert.Contains("Text", document.TextOf(0));
        Assert.Empty(PagePictures.List(document.File, page, shape));
    }
}
