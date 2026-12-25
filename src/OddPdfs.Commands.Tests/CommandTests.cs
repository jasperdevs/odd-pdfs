using System.Text;
using OddPdfs.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Tests;
using OddPdfs.Services;

namespace OddPdfs.Commands.Tests;

/// <summary>Every command does what it says. What it makes is opened again and looked at.</summary>
public sealed class CommandTests : IDisposable
{
    private readonly Desk _desk = new();

    public void Dispose() => _desk.Dispose();

    private string In(string name) => _desk.In(name);

    private static byte[] Drawing(int width = 60, int height = 30)
    {
        // White paper with a dark line on it.
        var picture = new byte[width * height * 4];
        Array.Fill(picture, (byte)255);
        for (int x = 10; x < width - 10; x++)
            for (int y = height / 2 - 2; y < height / 2 + 2; y++)
                picture.AsSpan((y * width + x) * 4, 3).Fill(20);
        return Pictures.ToPng(new OddPdfs.Engine.Viewing.PageImage(width, height, picture));
    }

    // Reading

    [Fact]
    public async Task Info_says_what_a_file_is()
    {
        string a = _desk.Pages("a.pdf", "one", "two"), form = _desk.Put("form.pdf", Samples.Form());
        var said = await _desk.Works("info", a, form, "--json");
        Assert.Equal((a, 2, false), (said.Json[0].GetProperty("file").GetString(), said.Json[0].GetProperty("pages").GetInt32(), said.Json[0].GetProperty("hasPassword").GetBoolean()));
        Assert.True(said.Json[1].GetProperty("fields").GetInt32() >= 4);
        Assert.Contains("Pages", (await _desk.Works("info", a)).Out);
    }

    [Fact]
    public async Task Text_and_find_read_the_pages()
    {
        string a = _desk.Pages("a.pdf", "The red house", "A blue door", "red and blue");
        Assert.Equal(["A blue door"], (await _desk.Works("text", a, "--pages", "2")).Lines.Select(line => line.Trim()).Where(line => line.Length > 0));
        var found = await _desk.Works("find", "RED", a, "--json");
        Assert.Equal([1, 3], found.Json.Select(one => one.GetProperty("page").GetInt32()));
        Assert.Equal(1, (await _desk.Do(["find", "RED", a, "--exact"])).Code);
        Assert.Equal(1, (await _desk.Do(["find", "hous", a, "--whole-words"])).Code);
        // What somebody filled in or added is found too, and it can be blacked out.
        await _desk.Works("fill", _desk.Put("form.pdf", Samples.Form()), "name=Ada Harbour", "-o", In("filled.pdf"));
        await _desk.Works("write", In("filled.pdf"), "--text", "Paid by Ada", "--at", "100,300", "-o", In("written.pdf"));
        Assert.Equal(2, (await _desk.Works("find", "ada", In("written.pdf"), "--json")).Json.Count());
        Assert.Contains("Ada Harbour", (await _desk.Works("text", In("written.pdf"))).Out);
        var left = await _desk.Do(["change-text", In("written.pdf"), "--find", "Ada", "--with", "Eva", "-o", In("eva.pdf")]);
        Assert.True((left.Error + left.Out).Contains("in a field or in text that was added"), left.Error + left.Out);
        await _desk.Works("black-out", In("written.pdf"), "--text", "Ada", "-o", In("covered.pdf"));
        Assert.Equal(1, (await _desk.Do(["find", "ada", In("covered.pdf")])).Code);
    }

    [Fact]
    public async Task Contents_links_fields_and_notes_are_lists()
    {
        string book = _desk.Put("book.pdf", Samples.Pages(["one", "two"], "/Outlines 8 0 R",
            "<</Type/Outlines/First 9 0 R/Last 9 0 R/Count 1>>", "<</Title(Second)/Parent 8 0 R/Dest[6 0 R/Fit]>>"));
        var chapter = (await _desk.Works("contents", book, "--json")).Json.Single();
        Assert.Equal(("Second", 2), (chapter.GetProperty("title").GetString(), chapter.GetProperty("page").GetInt32()));
        Assert.Empty((await _desk.Do(["links", book])).Lines);
        string form = _desk.Put("form.pdf", Samples.Form());
        Assert.Contains("color", (await _desk.Works("fields", form)).Out);
        await _desk.Works("note", book, "--text", "Why?", "-o", In("noted.pdf"));
        var note = (await _desk.Works("notes", In("noted.pdf"), "--json")).Json.Single();
        Assert.Equal(("Why?", 1, 1), (note.GetProperty("text").GetString(), note.GetProperty("page").GetInt32(), note.GetProperty("number").GetInt32()));
    }

    // Arranging

    [Fact]
    public async Task Merge_makes_one_of_files_and_pictures()
    {
        string a = _desk.Pages("a.pdf", "one"), b = _desk.Pages("b.pdf", "two", "three"), picture = _desk.Put("c.png", Drawing());
        var said = await _desk.Works("merge", a, b, picture, "-o", In("all.pdf"));
        Assert.Equal([In("all.pdf")], said.Lines);
        Assert.Equal(["one", "two", "three", ""], _desk.Texts("all.pdf"));

        // Each file is a chapter, and the chapters that it had are in it.
        await _desk.Works("add-chapter", b, "Inside", "--page", "2", "-o", In("chapters.pdf"));
        await _desk.Works("merge", a, In("chapters.pdf"), picture, "-o", In("named.pdf"));
        using (var made = PdfDocument.Open(In("named.pdf")))
        {
            var chapters = made.View.GetOutline();
            Assert.Equal([("a", 0), ("chapters", 1), ("c", 3)], chapters.Select(chapter => (chapter.Title, chapter.Page)));
            Assert.Equal(("Inside", 2), (Assert.Single(chapters[1].Children).Title, chapters[1].Children[0].Page));
        }

        await _desk.Works("merge", a, In("chapters.pdf"), "--no-chapters", "-o", In("plain.pdf"));
        using (var made = PdfDocument.Open(In("plain.pdf")))
            Assert.Equal(("Inside", 2), (Assert.Single(made.View.GetOutline()).Title, made.View.GetOutline()[0].Page));
    }

    /// <summary>They are read until the new one is complete, which can be long after they were opened.</summary>
    [Fact]
    public async Task Merge_does_not_mix_the_old_and_the_new_of_a_file()
    {
        string a = _desk.Pages("a.pdf", "one"), b = _desk.Pages("b.pdf", "two");
        _desk.Pages("all.pdf", "as before");
        var said = await _desk.Do(["merge", a, b, "-o", In("all.pdf")], answers: "y\n", whenAsked: () => _desk.Pages("b.pdf", "something else"));
        Assert.Equal(1, said.Code);
        Assert.Contains("b.pdf", said.Error);
        Assert.Equal(["as before"], _desk.Texts("all.pdf"));
        Assert.Equal(3, Directory.GetFiles(_desk.Folder, "*", SearchOption.TopDirectoryOnly).Length);
        Assert.Equal(0, (await _desk.Do(["merge", a, b, "-o", In("all.pdf")], answers: "y\n")).Code);
        Assert.Equal(["one", "something else"], _desk.Texts("all.pdf"));
    }

    [Fact]
    public async Task Split_has_all_ways_of_the_window()
    {
        string a = _desk.Pages("a.pdf", "one", "two", "three");
        Assert.Equal(3, (await _desk.Works("split", a, "-o", In("each"))).Lines.Length);
        Assert.Equal(2, (await _desk.Works("split", a, "--every", "2", "-o", In("twos"))).Lines.Length);
        var parts = await _desk.Works("split", a, "--pages", "1-2,3", "-o", In("parts"));
        using var first = PdfDocument.Open(parts.Lines[0]);
        Assert.Equal(["one", "two"], first.Texts());
        Assert.NotEqual(0, (await _desk.Do(["split", a, "--chapters", "-o", In("chapters")])).Code);
    }

    [Fact]
    public async Task Pages_can_be_arranged()
    {
        string a = _desk.Pages("a.pdf", "one", "two", "three", "four");
        async Task Gives(string[] pages, params string[] typed)
        {
            await _desk.Works([typed[0], a, .. typed[1..], "-o", In("new.pdf"), "--yes"]);
            Assert.Equal(pages, _desk.Texts("new.pdf"));
        }

        await Gives(["three", "one"], "extract", "--pages", "3,1");
        await Gives(["one", "four"], "delete", "--pages", "2-3");
        await Gives(["three", "four", "one", "two"], "move", "--pages", "3-4", "--to", "1");
        await Gives(["two", "three", "four", "one"], "move", "--pages", "1", "--to", "last");
        await Gives(["one", "one", "two", "three", "four"], "duplicate", "--pages", "1");
        await Gives(["one", "", "two", "three", "four"], "blank", "--after", "1");
        await Gives(["one", "two", "three", "four"], "turn", "--to", "left", "--pages", "2");
        using (var turned = PdfDocument.Open(In("new.pdf")))
            Assert.Equal((400, 300), (turned.View.GetSize(1).Height, turned.View.GetSize(1).Width));
        string b = _desk.Pages("b.pdf", "extra"), picture = _desk.Put("c.png", Drawing());
        await Gives(["extra", "", "one", "two", "three", "four"], "add", b, picture, "--after", "0");
    }

    [Fact]
    public async Task Pictures_of_pages_have_the_size_that_was_asked_for()
    {
        string a = _desk.Pages("a.pdf", "one", "two");
        var said = await _desk.Works("pictures", a, "--dpi", "72", "-o", In("pictures"));
        Assert.Equal(2, said.Lines.Length);
        Assert.Equal((400, 300), Pictures.Read(File.ReadAllBytes(said.Lines[0])) is { } read ? (read.Width, read.Height) : default);
        await _desk.Works("pictures", a, "--pages", "1", "--dpi", "72", "--area", "10,20,50,30", "-o", In("part.png"));
        Assert.Equal((50, 30), Pictures.Read(File.ReadAllBytes(In("part.png"))) is { } part ? (part.Width, part.Height) : default);
        await _desk.Works("pictures", a, "--pages", "1", "--kind", "jpeg", "-o", In("cover.jpg"));
        Assert.Equal([0xFF, 0xD8], File.ReadAllBytes(In("cover.jpg"))[..2]);
    }

    // Making

    [Fact]
    public async Task Text_is_changed_everywhere_or_not_at_all()
    {
        string a = _desk.Pages("a.pdf", "The red house", "A blue door", "red and red");
        await _desk.Works("change-text", a, "--find", "red", "--with", "green", "-o", In("new.pdf"));
        Assert.Equal(["The green house", "A blue door", "green and green"], _desk.Texts("new.pdf"));
        await _desk.Works("change-text", a, "--find", "RED", "--remove", "--pages", "3", "-o", In("none.pdf"));
        Assert.Equal(["The red house", "A blue door", "and"], _desk.Texts("none.pdf").Select(text => text.Trim()));
        var said = await _desk.Do(["change-text", a, "--find", "yellow", "--with", "x", "-o", In("not.pdf")]);
        Assert.Equal(1, said.Code);
        Assert.False(File.Exists(In("not.pdf")));
        Assert.Equal(2, (await _desk.Do(["change-text", a, "--find", "red", "-o", In("not.pdf")])).Code);
    }

    [Fact]
    public async Task Text_of_a_page_gets_another_look_or_place()
    {
        string a = _desk.Pages("a.pdf", "The red house", "A blue door", "red and red");
        await _desk.Works("change-look", a, "--find", "red", "--color", "#C80000", "--bold", "-o", In("look.pdf"));
        Assert.Equal(_desk.Texts("a.pdf"), _desk.Texts("look.pdf"));
        using (var document = PdfDocument.Open(In("look.pdf")))
        {
            var text = document.View.GetText(0);
            int at = text.Text.IndexOf("red", StringComparison.Ordinal);
            Assert.Equal(0xC80000u, document.View.LookOf(0, text.Areas[at].Union(text.Areas[at + 2])).Color & 0xFFFFFF);
            Assert.Equal(0u, document.View.LookOf(0, text.Areas[0].Union(text.Areas[2])).Color & 0xFFFFFF);
        }

        await _desk.Works("change-look", a, "--find", "house", "--line", "--size", "40", "--move", "-10,20", "--pages", "1", "-o", In("moved.pdf"));
        using (PdfDocument before = PdfDocument.Open(a), after = PdfDocument.Open(In("moved.pdf")))
        {
            Assert.Equal(40, after.GetTextLines(0)[0].Size, 0.1);
            Assert.Equal(before.GetTextLines(0)[0].Area.Left - 10, after.GetTextLines(0)[0].Area.Left, 0.2);
        }

        await _desk.Works("change-look", a, "--find", "door", "--paragraph", "--font", "book", "-o", In("book.pdf"));
        Assert.Equal(1, (await _desk.Do(["change-look", a, "--find", "yellow", "--bold", "-o", In("not.pdf")])).Code);
        Assert.Equal(2, (await _desk.Do(["change-look", a, "--find", "red", "-o", In("not.pdf")])).Code);
        Assert.Equal(2, (await _desk.Do(["change-look", a, "--find", "red", "--bold", "--not-bold", "-o", In("not.pdf")])).Code);
        Assert.False(File.Exists(In("not.pdf")));
    }

    [Fact]
    public async Task Pictures_of_pages_are_listed_moved_and_removed()
    {
        await _desk.Works("merge", _desk.Pages("a.pdf", "one"), _desk.Put("c.png", Drawing()), "-o", In("both.pdf"));
        var picture = (await _desk.Works("page-pictures", In("both.pdf"), "--json")).Json.Single();
        Assert.Equal((1, 2, 60, 30), (picture.GetProperty("number").GetInt32(), picture.GetProperty("page").GetInt32(), picture.GetProperty("width").GetInt32(), picture.GetProperty("height").GetInt32()));
        await _desk.Works("save-pictures", In("both.pdf"), "-o", In("inside"));
        Assert.Contains("no scanned page", (await _desk.Do(["straighten", In("both.pdf"), "-o", In("straight.pdf")])).Error);
        var saved = Pictures.Read(File.ReadAllBytes(Assert.Single(Directory.GetFiles(In("inside")))))!;
        Assert.Equal((60, 30), (saved.Width, saved.Height));
        Assert.Equal(1, (await _desk.Do(["save-pictures", In("a.pdf"), "-o", In("nothing")])).Code);
        await _desk.Works("change-picture", In("both.pdf"), "1", "--at", "5,6", "--width", "20", "-o", In("moved.pdf"));
        var area = (await _desk.Works("page-pictures", In("moved.pdf"), "--json")).Json.Single().GetProperty("area");
        Assert.Equal((5, 6, 20, 10), (area.GetProperty("left").GetDouble(), area.GetProperty("top").GetDouble(), area.GetProperty("width").GetDouble(), area.GetProperty("height").GetDouble()));
        await _desk.Works("change-picture", In("both.pdf"), "1", "--with", _desk.Put("d.png", Drawing(80, 40)), "-o", In("other.pdf"));
        Assert.Equal(80, (await _desk.Works("page-pictures", In("other.pdf"), "--json")).Json.Single().GetProperty("width").GetInt32());
        await _desk.Works("change-picture", In("both.pdf"), "1", "--remove", "-o", In("gone.pdf"));
        Assert.Empty((await _desk.Do(["page-pictures", In("gone.pdf")])).Lines);
    }

    [Fact]
    public async Task Pages_are_cropped_and_made_whole_again()
    {
        string a = _desk.Pages("a.pdf", "one", "two");
        (double, double) Size(string name, int page)
        {
            using var document = PdfDocument.Open(In(name));
            var (width, height) = document.View.GetSize(page);
            return (Math.Round(width), Math.Round(height));
        }

        await _desk.Works("crop", a, "--area", "10,20,200,100", "--pages", "2", "-o", In("new.pdf"));
        Assert.Equal((200, 100), Size("new.pdf", 1));
        Assert.Equal((400, 300), Size("new.pdf", 0));
        await _desk.Works("crop", In("new.pdf"), "--whole", "-o", In("whole.pdf"));
        Assert.Equal((400, 300), Size("whole.pdf", 1));
        await _desk.Works("crop", a, "--white", "-o", In("white.pdf"));
        Assert.True(Size("white.pdf", 0).Item1 < 200);
        Assert.Equal(2, (await _desk.Do(["crop", a, "-o", In("x.pdf")])).Code);
    }

    [Fact]
    public async Task A_stamp_is_a_note_on_the_page()
    {
        string a = _desk.Pages("a.pdf", "one", "two");
        await _desk.Works("stamp", a, "--text", "Paid", "--date", "--page", "2", "--color", "green", "-o", In("new.pdf"));
        Assert.Equal(2, (await _desk.Works("notes", In("new.pdf"), "--json")).Json.Single().GetProperty("page").GetInt32());
    }

    [Fact]
    public async Task Chapters_are_added_changed_and_deleted()
    {
        string a = _desk.Pages("a.pdf", "one", "two", "three");
        async Task<string> Now(string name) => string.Join("|", (await _desk.Do(["contents", In(name)])).Lines.Select(line => line.Trim()));
        await _desk.Works("add-chapter", a, "Third", "--page", "3", "-o", In("1.pdf"));
        await _desk.Works("add-chapter", In("1.pdf"), "First", "-o", In("2.pdf"));
        Assert.Equal("1  First  1|2  Third  3", await Now("2.pdf"));
        await _desk.Works("add-chapter", In("2.pdf"), "Inside", "--page", "2", "--in", "1", "-o", In("3.pdf"));
        Assert.Equal("1  First  1|1.1  Inside  2|2  Third  3", await Now("3.pdf"));
        await _desk.Works("change-chapter", In("3.pdf"), "1.1", "--title", "Second", "--to", "out", "-o", In("4.pdf"));
        Assert.Equal("1  First  1|2  Second  2|3  Third  3", await Now("4.pdf"));
        await _desk.Works("delete-chapters", In("4.pdf"), "1", "3", "-o", In("5.pdf"));
        Assert.Equal("1  Second  2", await Now("5.pdf"));
        // One without headings says so, and one that has chapters keeps them.
        Assert.NotEqual(0, (await _desk.Do(["find-chapters", In("5.pdf"), "-o", In("x.pdf")])).Code);
        Assert.NotEqual(0, (await _desk.Do(["find-chapters", _desk.Pages("plain.pdf", "one"), "-o", In("x.pdf")])).Code);
        Assert.NotEqual(0, (await _desk.Do(["change-chapter", In("4.pdf"), "7", "--title", "x", "-o", In("x.pdf")])).Code);
    }

    [Fact]
    public async Task Links_are_added_and_deleted()
    {
        string a = _desk.Pages("a.pdf", "one", "two");
        await _desk.Works("add-link", a, "--area", "1:10,200,50,20", "--address", "example.com", "-o", In("1.pdf"));
        await _desk.Works("add-link", In("1.pdf"), "--area", "1:10,240,50,20", "--to", "last", "-o", In("2.pdf"));
        var links = (await _desk.Works("links", In("2.pdf"), "--json")).Json;
        Assert.Equal(["https://example.com", null], links.Select(link => link.GetProperty("address").GetString()?.TrimEnd('/')));
        Assert.Equal(2, links[1].GetProperty("toPage").GetInt32());
        await _desk.Works("delete-links", In("2.pdf"), "1", "-o", In("3.pdf"));
        Assert.Single((await _desk.Works("links", In("3.pdf"))).Lines);
        await _desk.Works("delete-links", In("2.pdf"), "--all", "-o", In("4.pdf"));
        Assert.Empty((await _desk.Do(["links", In("4.pdf")])).Lines);
    }

    [Fact]
    public async Task Fields_are_made_changed_filled_in_and_deleted()
    {
        string a = _desk.Pages("a.pdf", "one", "two");
        await _desk.Works("add-field", a, "Town", "--area", "1:20,100,200,20", "-o", In("1.pdf"));
        await _desk.Works("add-field", In("1.pdf"), "Size", "--kind", "dropdown", "--choices", "Small, Large", "--area", "2:20,100,200,20", "-o", In("2.pdf"));
        await _desk.Works("change-field", In("2.pdf"), "Town", "--name", "City", "-o", In("3.pdf"));
        await _desk.Works("fill", In("3.pdf"), "City=Rome", "Size=Large", "-o", In("4.pdf"));
        var fields = (await _desk.Works("fields", In("4.pdf"), "--json")).Json;
        Assert.Equal([("City", "Rome"), ("Size", "Large")], fields.Select(field => (field.GetProperty("name").GetString(), field.GetProperty("value").GetString())));
        await _desk.Works("delete-fields", In("4.pdf"), "City", "-o", In("5.pdf"));
        Assert.Single((await _desk.Works("fields", In("5.pdf"), "--json")).Json);
        Assert.Equal(2, (await _desk.Do(["add-field", a, "X", "--kind", "dropdown", "--area", "1:20,100,200,20", "-o", In("x.pdf")])).Code);
    }

    [Fact]
    public async Task What_a_file_says_about_itself_is_changed()
    {
        string a = _desk.Pages("a.pdf", "one");
        await _desk.Works("about", a, "--title", "Grüner Garten", "--author", "Jane Doe", "-o", In("new.pdf"));
        var said = (await _desk.Works("info", In("new.pdf"), "--json")).Json.Single();
        Assert.Equal(("Grüner Garten", "Jane Doe"), (said.GetProperty("title").GetString(), said.GetProperty("author").GetString()));
        await _desk.Works("about", In("new.pdf"), "--remove", "author", "-o", In("without.pdf"));
        Assert.False((await _desk.Works("info", In("without.pdf"), "--json")).Json.Single().TryGetProperty("author", out var author) && author.GetString() is not null);
    }

    // Changing

    [Fact]
    public async Task Smaller_never_gives_a_larger_file()
    {
        string a = await PhotoPdf("a.pdf");
        foreach (string how in new[] { "light", "medium", "strong", "tidy" })
            await _desk.Works("smaller", a, "--how", how, "-o", In($"{how}.pdf"));
        Assert.True(new FileInfo(In("strong.pdf")).Length < new FileInfo(a).Length / 2);
        var only = (await _desk.Works("smaller", a, "-o", In("no.pdf"), "--dry-run", "--json")).Json.Single();
        Assert.False(only.GetProperty("written").GetBoolean());
        Assert.False(File.Exists(In("no.pdf")));
    }

    private async Task<string> PhotoPdf(string name)
    {
        await _desk.Works("merge", _desk.Put("photo.jpg", Samples.Photo(1600, 1200)), "-o", In(name));
        return In(name);
    }

    [Fact]
    public async Task Black_out_leaves_nothing_behind()
    {
        string a = _desk.Put("a.pdf", Samples.Secrets());
        await _desk.Works("black-out", a, "--text", Samples.Secret, "-o", In("public.pdf"));
        Assert.False(Samples.Has(Samples.Everything(File.ReadAllBytes(In("public.pdf"))), Samples.Secret));
        Assert.Contains("Public line", _desk.Texts("public.pdf")[0]);

        await _desk.Works("black-out", a, "--area", "2:0,0,100%,100%", "-o", In("area.pdf"));
        Assert.Equal("", _desk.Texts("area.pdf")[1]);

        // Where the same can still be read is said, for people and for scripts.
        string twice = _desk.Pages("twice.pdf", "Code Zebrafish9", "Again Zebrafish9");
        var half = await _desk.Do(["black-out", twice, "--text", Samples.Secret, "--pages", "1", "-o", In("half.pdf"), "--json"]);
        Assert.Equal(1, half.Code);
        Assert.Equal([2], half.Json.Single().GetProperty("stillReadableOn").EnumerateArray().Select(page => page.GetInt32()));
        Assert.Contains("on page 2.", half.Error);

        var none = await _desk.Do(["black-out", a, "--text", "nowhere", "-o", In("none.pdf")]);
        Assert.Equal(1, none.Code);
        Assert.False(File.Exists(In("none.pdf")), "A file that looks done and isn't would be the worst of all.");
    }

    [Fact]
    public async Task A_form_is_filled_in_and_fixed()
    {
        string form = _desk.Put("form.pdf", Samples.Form());
        await _desk.Works("fill", form, "name=Jane Doe", "agree=on", "color=blue", "size=Large", "-o", In("filled.pdf"));
        var fields = (await _desk.Works("fields", In("filled.pdf"), "--json")).Json.ToLookup(field => field.GetProperty("name").GetString(), field => field.GetProperty("value").GetString());
        Assert.Contains("Jane Doe", fields["name"]);
        Assert.Contains("blue", fields["color"]);
        _desk.Put("values.json", "{\"name\": \"Otto\", \"agree\": true}"u8.ToArray());
        await _desk.Works("fill", form, "--values", In("values.json"), "--flatten", "-o", In("fixed.pdf"));
        Assert.Contains("Otto", _desk.Texts("fixed.pdf")[0]);
        await _desk.Works("flatten", In("filled.pdf"), "-o", In("flat.pdf"));
        Assert.Contains("Jane Doe", _desk.Texts("flat.pdf")[0]);
        Assert.Empty((await _desk.Do(["fields", In("flat.pdf")])).Lines);
        var wrong = await _desk.Do(["fill", form, "nmae=x", "-o", In("wrong.pdf")]);
        Assert.NotEqual(0, wrong.Code);
        Assert.False(File.Exists(In("wrong.pdf")));
    }

    [Fact]
    public async Task Scanned_pages_become_searchable()
    {
        string scan = await PhotoPdf("scan.pdf");
        await _desk.Works("searchable", scan, "--language", "de", "-o", In("text.pdf"));
        Assert.Contains("Scanned", _desk.Texts("text.pdf")[0]);
        Assert.Contains("de-DE", (await _desk.Works("languages")).Out);
        Assert.Equal(2, (await _desk.Do(["searchable", scan, "--language", "xx", "-o", In("no.pdf")])).Code);
    }

    [Fact]
    public async Task A_password_goes_on_and_off_and_is_never_in_the_command()
    {
        string a = _desk.Pages("a.pdf", "secret"), password = _desk.Put("password.txt", "open sesame\n"u8.ToArray());
        await _desk.Works("lock", a, "--new-password-file", password, "-o", In("locked.pdf"));
        var closed = await _desk.Do(["text", In("locked.pdf")]);
        Assert.Equal((1, ""), (closed.Code, closed.Out));
        Assert.Contains("--password-file", closed.Error);
        Assert.Contains("secret", (await _desk.Works("text", In("locked.pdf"), "--password-file", password)).Out);
        Assert.Contains("secret", (await _desk.Do(["text", In("locked.pdf"), "--password-file", "-"], input: "open sesame\r\n"u8.ToArray())).Out);
        // Asked in a terminal, and once more after a wrong one.
        Assert.Contains("secret", (await _desk.Do(["text", In("locked.pdf")], answers: "wrong\nopen sesame\n")).Out);
        _desk.Environment["ODDPDFS_PASSWORD"] = "open sesame";
        await _desk.Works("unlock", In("locked.pdf"), "-o", In("open.pdf"));
        Assert.Equal(["secret"], _desk.Texts("open.pdf"));
        // Without a password there is nothing to lock with, and nobody to ask.
        Assert.Equal(2, (await _desk.Do(["lock", a, "-o", In("no.pdf")])).Code);
        Assert.False(File.Exists(In("no.pdf")));
    }

    // Writing on pages

    [Fact]
    public async Task Text_is_marked()
    {
        string a = _desk.Pages("a.pdf", "Pay it by Friday");
        foreach (var (command, kind) in new[] { ("highlight", "highlight"), ("underline", "underline"), ("strike-out", "strike") })
        {
            await _desk.Works(command, a, "--text", "friday", "--color", "red", "-o", In(command + ".pdf"));
            Assert.Contains(kind, (await _desk.Works("notes", In(command + ".pdf"))).Out, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Things_are_put_on_a_page_changed_and_deleted()
    {
        string a = _desk.Pages("a.pdf", "one", "two"), picture = _desk.Put("logo.png", Drawing());
        await _desk.Works("note", a, "--page", "2", "--text", "Really?", "--author", "Jane", "-o", In("1.pdf"));
        await _desk.Works("write", In("1.pdf"), "--text", "Added", "--at", "50%,20mm", "--size", "14", "-o", In("2.pdf"));
        await _desk.Works("draw", "arrow", In("2.pdf"), "--from", "10,10", "--to", "100,80", "-o", In("3.pdf"));
        await _desk.Works("draw", "pen", In("3.pdf"), "--points", "50,50 80,90 120,60", "-o", In("4.pdf"));
        await _desk.Works("add-picture", In("4.pdf"), picture, "--at", "20,20", "--width", "80", "-o", In("5.pdf"));
        var notes = (await _desk.Works("notes", In("5.pdf"), "--json")).Json;
        Assert.Equal(5, notes.Length);
        Assert.Contains(notes, note => note.GetProperty("author").GetString() == "Jane" && note.GetProperty("page").GetInt32() == 2);

        int NumberOf(string text) => notes.Single(note => note.GetProperty("text").GetString() == text).GetProperty("number").GetInt32();
        await _desk.Works("change-note", In("5.pdf"), NumberOf("Added").ToString(), "--text", "Changed", "-o", In("6.pdf"));
        Assert.Contains("Changed", (await _desk.Works("notes", In("6.pdf"))).Out);
        await _desk.Works("change-note", In("5.pdf"), NumberOf("Really?").ToString(), "--at", "200,100", "-o", In("7.pdf"));
        Assert.Equal(200, (await _desk.Works("notes", In("7.pdf"), "--json")).Json.Single(note => note.GetProperty("text").GetString() == "Really?").GetProperty("area").GetProperty("left").GetDouble(), 1);

        await _desk.Works("change-note", In("5.pdf"), NumberOf("Added").ToString(), "--color", "red", "-o", In("red.pdf"));
        Assert.Equal("#E03131", (await _desk.Works("notes", In("red.pdf"), "--json")).Json.Single(note => note.GetProperty("text").GetString() == "Added").GetProperty("color").GetString());

        async Task<double> Height(string file) => (await _desk.Works("notes", In(file), "--json")).Json.Single(note => note.GetProperty("text").GetString() == "Added").GetProperty("area").GetProperty("height").GetDouble();
        await _desk.Works("change-note", In("5.pdf"), NumberOf("Added").ToString(), "--size", "40", "-o", In("large.pdf"));
        await _desk.Works("change-note", In("5.pdf"), NumberOf("Added").ToString(), "--size", "20", "-o", In("small.pdf"));
        Assert.Equal(2, await Height("large.pdf") / await Height("small.pdf"), 0.3);
        await _desk.Works("draw", "rectangle", _desk.Pages("shape.pdf", "Shape"), "--from", "50,50", "--to", "150,120", "-o", In("shape-1.pdf"));
        await _desk.Works("change-note", In("shape-1.pdf"), "1", "--thickness", "9", "-o", In("shape-2.pdf"));
        Assert.Equal(2, (await _desk.Do(["change-note", In("shape-1.pdf"), "1", "--size", "9", "-o", In("no.pdf")])).Code);
        Assert.Equal(2, (await _desk.Do(["change-note", In("5.pdf"), NumberOf("Added").ToString(), "--thickness", "9", "-o", In("no.pdf")])).Code);

        // The font of text, the inside of a shape, and the ends of a line.
        await _desk.Works("change-note", In("5.pdf"), NumberOf("Added").ToString(), "--font", "typewriter", "--bold", "--side", "right", "-o", In("font.pdf"));
        using (var made = PdfDocument.Open(In("font.pdf")))
            Assert.Equal(new TextLook(LetterKind.Typewriter, true, TextSide.Right), made.GetNotes(0).Single(note => note.Text == "Added").Look);
        await _desk.Works("write", a, "--text", "Bold", "--at", "50,50", "--font", "book", "--bold", "-o", In("bold.pdf"));
        using (var made = PdfDocument.Open(In("bold.pdf")))
            Assert.Equal(new TextLook(LetterKind.Serif, true), made.GetNotes(0).Single().Look);
        await _desk.Works("draw", "oval", a, "--from", "50,50", "--to", "150,120", "--fill", "-o", In("fill.pdf"));
        await _desk.Works("change-note", In("fill.pdf"), "1", "--no-fill", "-o", In("no-fill.pdf"));
        using (PdfDocument filled = PdfDocument.Open(In("fill.pdf")), empty = PdfDocument.Open(In("no-fill.pdf")))
            Assert.Equal((true, false), (filled.GetNotes(0).Single().IsFilled, empty.GetNotes(0).Single().IsFilled));
        await _desk.Works("draw", "arrow", a, "--from", "10,10", "--to", "100,80", "-o", In("aim-1.pdf"));
        await _desk.Works("change-note", In("aim-1.pdf"), "1", "--to", "150,120", "--color", "green", "-o", In("aim-2.pdf"));
        using (var made = PdfDocument.Open(In("aim-2.pdf")))
        {
            var ends = made.GetNotes(0).Single().Ends!.Value;
            Assert.Equal((10, 10, 150, 120), (Math.Round(ends.From.X), Math.Round(ends.From.Y), Math.Round(ends.To.X), Math.Round(ends.To.Y)));
        }

        Assert.Equal(2, (await _desk.Do(["write", a, "--text", "x", "--at", "5,5", "--font", "comic", "-o", In("no.pdf")])).Code);
        Assert.Equal(2, (await _desk.Do(["change-note", In("shape-1.pdf"), "1", "--bold", "-o", In("no.pdf")])).Code);
        Assert.Equal(2, (await _desk.Do(["change-note", In("shape-1.pdf"), "1", "--to", "9,9", "-o", In("no.pdf")])).Code);
        await _desk.Works("delete-notes", In("5.pdf"), "1", "-o", In("8.pdf"));
        Assert.Equal(4, (await _desk.Works("notes", In("8.pdf"))).Lines.Length);
        await _desk.Works("delete-notes", In("5.pdf"), "--all", "-o", In("9.pdf"));
        Assert.Empty((await _desk.Do(["notes", In("9.pdf")])).Lines);
    }

    [Fact]
    public async Task A_signature_is_a_picture_a_typed_name_or_one_that_was_kept()
    {
        string a = _desk.Pages("a.pdf", "Contract"), picture = _desk.Put("me.png", Drawing(200, 80));
        await _desk.Works("sign", a, "--picture", picture, "--at", "100,150", "-o", In("1.pdf"));
        await _desk.Works("sign", a, "--text", "Jane Doe", "--color", "blue", "--at", "60%,60%", "-o", In("2.pdf"));
        await _desk.Works("signatures", "--picture", picture);
        Assert.Single((await _desk.Works("signatures")).Lines);
        await _desk.Works("sign", a, "--kept", "1", "--at", "100,150", "-o", In("3.pdf"));
        foreach (string made in new[] { "1.pdf", "2.pdf", "3.pdf" })
            Assert.Single((await _desk.Works("notes", In(made))).Lines);
        Assert.Equal(3, (await _desk.Do(["signatures", "--remove", "1"])).Code);
        await _desk.Works("signatures", "--remove", "1", "--yes");
        Assert.Empty((await _desk.Do(["signatures"])).Lines);
    }

    [Fact]
    public async Task A_digital_signature_is_not_broken_without_a_yes()
    {
        string signed = _desk.Put("signed.pdf", Samples.Signed());
        var said = await _desk.Do(["turn", signed, "-o", In("turned.pdf")]);
        Assert.Equal(3, said.Code);
        Assert.False(File.Exists(In("turned.pdf")));
        await _desk.Works("turn", signed, "-o", In("turned.pdf"), "--yes");
    }

    // The app

    [Fact]
    public async Task Print_goes_to_the_printer_with_what_was_asked_for()
    {
        string a = _desk.Pages("a.pdf", "one", "two", "three");
        Assert.Equal(["Office", "Microsoft Print to PDF"], (await _desk.Works("printers")).Lines);
        await _desk.Works("print", a, "--dry-run");
        Assert.Empty(_desk.App!.Printed);
        await _desk.Works("print", a, "--pages", "2-", "--copies", "2", "--sides", "both", "--size", "real");
        var (title, job) = _desk.App.Printed.Single();
        Assert.Equal(("a.pdf", 2, "both", "real"), (title, job.Copies, job.Sides, job.Size));
        Assert.Equal([1, 2], job.Pages);
        // This one would open a window to ask for a name.
        Assert.Equal(2, (await _desk.Do(["print", a, "--printer", "Microsoft Print to PDF"])).Code);
        Assert.Equal(2, (await _desk.Do(["print", a, "--printer", "Kitchen"])).Code);
        Assert.Single(_desk.App.Printed);
    }

    [Fact]
    public async Task Every_setting_can_be_read_and_changed()
    {
        Assert.Equal(SettingNames.All.Count, (await _desk.Works("settings")).Lines.Length);
        foreach (var setting in SettingNames.All)
        {
            string value = setting.Choices?[^1] ?? (setting.Name == "language" ? "en" : "Jane Doe");
            Assert.Equal([value], (await _desk.Works("settings", setting.Name, value)).Lines);
            Assert.Equal([value], (await _desk.Works("settings", setting.Name)).Lines);
        }

        Assert.Equal([false], _desk.InTerminal);
        Assert.Equal(2, (await _desk.Do(["settings", "name", "--reset", "--yes"])).Code);
        await _desk.Works("settings", "--reset", "--yes");
        Assert.Equal(["off"], (await _desk.Works("settings", "dark-pages")).Lines);
        Assert.Empty((await _desk.Works("settings", "name")).Lines);
        Assert.Equal(2, (await _desk.Do(["settings", "dark-pages", "purple"])).Code);
        Assert.Equal(2, (await _desk.Do(["settings", "colour"])).Code);
        // An open window takes it itself, or it would write its own over it.
        _desk.HasWindow = true;
        await _desk.Works("settings", "name", "Otto");
        Assert.Equal(["--setting", "name", "Otto"], _desk.Told.Single());
    }

    [Fact]
    public async Task Open_recent_and_update_are_for_the_app()
    {
        string a = _desk.Pages("a.pdf", "one");
        await _desk.Works("open", a);
        await _desk.Works("open");
        Assert.Equal([a, "the window"], _desk.Opened);
        Assert.Equal(1, (await _desk.Do(["open", In("none.pdf")])).Code);

        var settings = new Settings();
        settings.Recent.Add(new RecentFile { Path = a, Opened = DateTime.UtcNow });
        SettingsFile.Save(Path.Combine(_desk.Data, "settings.json"), settings);
        Assert.Equal([a], (await _desk.Works("recent")).Lines);
        Assert.Equal(3, (await _desk.Do(["recent", "--clear"])).Code);
        await _desk.Works("recent", "--remove", a);
        Assert.Empty((await _desk.Do(["recent"])).Lines);

        Assert.Contains("newest version", (await _desk.Works("update")).Out);
        _desk.App!.Newer = "9.9.9";
        Assert.Contains("9.9.9", (await _desk.Works("update", "--check")).Out);
        Assert.Equal(3, (await _desk.Do(["update"])).Code);
        Assert.False(_desk.App.IsUpdated);
        await _desk.Works("update", "--yes");
        Assert.True(_desk.App.IsUpdated);
    }

    [Fact]
    public async Task Completions_and_help_are_there()
    {
        foreach (string shell in new[] { "powershell", "bash", "zsh", "fish" })
            Assert.Contains("black-out", (await _desk.Works("completions", shell)).Out + (await _desk.Works("help")).Out);
        Assert.Contains("--new-password-file", (await _desk.Works("help", "lock")).Out);
    }

    // As in every script

    [Fact]
    public async Task Pipes_go_in_and_out()
    {
        byte[] file = Samples.Pages("one", "two");
        var said = await _desk.Do(["extract", "-", "--pages", "2", "-o", "-"], input: file);
        Assert.Equal((0, ""), (said.Code, said.Out));
        using var document = Samples.Open(said.Piped);
        Assert.Equal(["two"], document.Texts());
        string a = _desk.Pages("a.pdf", "one"), b = _desk.Pages("b.pdf", "two");
        Assert.Equal(0, (await _desk.Do(["merge", "--files-from", "-", "-o", In("all.pdf")], input: Encoding.UTF8.GetBytes($"{a}\n{b}\n"))).Code);
        Assert.Equal(["one", "two"], _desk.Texts("all.pdf"));
    }

    [Fact]
    public async Task One_bad_file_does_not_stop_the_others()
    {
        string a = _desk.Pages("a.pdf", "one"), bad = _desk.Put("bad.pdf", "no pdf"u8.ToArray()), b = _desk.Pages("b.pdf", "two");
        var said = await _desk.Do(["turn", a, bad, In("missing.pdf"), b, "-o", In("turned")]);
        Assert.Equal(1, said.Code);
        Assert.Equal([In(Path.Combine("turned", "a.pdf")), In(Path.Combine("turned", "b.pdf"))], said.Lines);
        Assert.Contains($"oddpdfs: {bad}: ", said.Error);
        Assert.Contains($"oddpdfs: {In("missing.pdf")}: There is no such file.", said.Error);
    }

    [Fact]
    public async Task Nothing_is_replaced_without_a_yes()
    {
        string a = _desk.Pages("a.pdf", "one", "two");
        Assert.Equal(3, (await _desk.Do(["delete", a, "--pages", "1", "-o", a])).Code);
        Assert.Equal(3, (await _desk.Do(["delete", a, "--pages", "1", "-o", a], answers: "\n")).Code);
        Assert.Equal(["one", "two"], _desk.Texts("a.pdf"));
        Assert.Equal(0, (await _desk.Do(["delete", a, "--pages", "1", "-o", a], answers: "y\n")).Code);
        Assert.Equal(["two"], _desk.Texts("a.pdf"));
        // The file is there, and only the folder for the result isn't.
        var said = await _desk.Do(["turn", a, "-o", In(Path.Combine("none", "b.pdf"))]);
        Assert.Equal(2, said.Code);
        Assert.Contains("There is no folder", said.Error);
    }

    [Fact]
    public async Task Ctrl_C_leaves_no_half_file()
    {
        string a = _desk.Pages("a.pdf", "one");
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Equal(130, (await _desk.Do(["merge", a, a, "-o", In("all.pdf")], stop: stop.Token)).Code);
        Assert.Equal(["a.pdf"], Directory.GetFiles(_desk.Folder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task The_app_does_what_only_the_app_can()
    {
        string a = _desk.Pages("a.pdf", "one");
        _desk.App = null;
        Assert.Equal(42, (await _desk.Do(["print", a])).Code);
        Assert.Equal(42, (await _desk.Do(["sign", a, "--text", "Jane", "-o", In("b.pdf")])).Code);
        Assert.Equal([["print", a], ["sign", a, "--text", "Jane", "-o", In("b.pdf")]], _desk.Asked);
        // Everything else needs no app.
        await _desk.Works("turn", a, "-o", In("c.pdf"));
        await _desk.Works("sign", a, "--picture", _desk.Put("me.png", Drawing(200, 80)), "--at", "100,100", "-o", In("d.pdf"));
        Assert.Equal(2, _desk.Asked.Count);
    }

    [Fact]
    public void What_a_dialog_copies_is_a_real_command()
    {
        Assert.Equal("oddpdfs split a.pdf --pages 1-3,5 -o a", Copied.Split("a.pdf", 2, "", "1-3, 5").Replace("'", ""));
        Assert.Equal("oddpdfs print a.pdf --pages 1-3 --copies 2 --size real", Copied.Print("a.pdf", null, "1-3", 2, null, "real").Replace("'", ""));
        Assert.Equal("oddpdfs merge a.pdf b.pdf -o merged.pdf", Copied.Merge(["a.pdf", "b.pdf"]));
        Assert.Equal("oddpdfs pictures a.pdf --kind jpeg --dpi 96 -o a", Copied.Pictures("a.pdf", true, 96, ""));
        Assert.Contains("smaller a.pdf --how strong", Copied.Smaller("a.pdf", "strong"));
        Assert.Contains("searchable a.pdf --language de --all", Copied.Searchable("a.pdf", "de", true));
    }
}
