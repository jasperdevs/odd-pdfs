using OddPdfs.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Tests;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Commands.Tests;

/// <summary>The commands for what goes on every page, for sheets, and for comparing. What they make is opened again and looked at.</summary>
public sealed class MarkCommandTests : IDisposable
{
    private readonly Desk _desk = new();

    public void Dispose() => _desk.Dispose();

    private string In(string name) => _desk.In(name);

    private string[] Words(string name, int page = 0) => _desk.Texts(name)[page].Split([' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

    [Fact]
    public async Task Page_numbers_are_written_replaced_and_removed()
    {
        string a = _desk.Pages("a.pdf", "one", "two", "three");
        Assert.Equal([In("b.pdf")], (await _desk.Works("page-numbers", a, "-o", In("b.pdf"))).Lines);
        Assert.Equal([["one", "1"], ["two", "2"], ["three", "3"]], Enumerable.Range(0, 3).Select(page => Words("b.pdf", page)));
        await _desk.Works("page-numbers", In("b.pdf"), "--text", "Page {page} of {pages}", "--place", "top-right", "--first", "7", "--not-first", "--size", "8", "--color", "red", "--distance", "10mm", "-o", In("c.pdf"));
        Assert.Equal(["one"], Words("c.pdf"));
        Assert.Equal(["Page", "8", "of", "9", "two"], Words("c.pdf", 1).OrderBy(word => word == "two"));
        await _desk.Works("page-numbers", In("c.pdf"), "--remove", "-o", In("d.pdf"));
        Assert.Equal(["one", "two", "three"], _desk.Texts("d.pdf"));
        Assert.Contains("none", (await _desk.Works("page-numbers", a, "--remove", "-o", In("e.pdf"))).Error);
        Assert.Equal(2, (await _desk.Do(["page-numbers", a, "--text", "Page", "-o", In("f.pdf")])).Code);
        Assert.Equal(["one", "two", "three"], _desk.Texts("a.pdf"));
    }

    [Fact]
    public async Task Headers_and_footers_fill_in_the_name_and_the_date()
    {
        string a = _desk.Pages("Annual report.pdf", "one", "two"), b = _desk.Pages("b.pdf", "three");
        await _desk.Works("header-footer", a, b, "--header-left", "{file}", "--header-right", "{date}", "--footer", "Page {page}\\nof {pages}", "--pages", "1", "-o", In("marked/"));
        string text = string.Join(' ', Words("marked/Annual report.pdf"));
        Assert.Contains("Annual report", text);
        Assert.Contains(DateTime.Now.Year.ToString(System.Globalization.CultureInfo.InvariantCulture) + "-", text);
        Assert.Contains("Page 1 of 2", text);
        Assert.Equal(["two"], Words("marked/Annual report.pdf", 1));
        await _desk.Works("header-footer", In("marked/b.pdf"), "--remove", "-o", In("plain.pdf"));
        Assert.Equal(["three"], Words("plain.pdf"));
        Assert.Equal(2, (await _desk.Do(["header-footer", a, "-o", In("c.pdf")])).Code);
    }

    [Fact]
    public async Task A_watermark_is_text_or_a_picture()
    {
        string a = _desk.Pages("a.pdf", "one"), picture = _desk.Put("logo.png", Pictures.ToPng(new PageImage(2, 1, [0, 0, 255, 255, 0, 0, 255, 255])));
        await _desk.Works("watermark", a, "--text", "DRAFT", "--turn", "0", "-o", In("b.pdf"));
        Assert.Contains("DRAFT", Words("b.pdf"));
        await _desk.Works("watermark", In("b.pdf"), "--picture", picture, "--strength", "100", "--behind", "-o", In("c.pdf"));
        Assert.Equal(["one"], Words("c.pdf"));
        using (var made = PdfDocument.Open(In("c.pdf")))
        {
            Assert.Equal((255, 0, 0), made.ColorAt(0, 200, 150));
            // Half of the page, and not more.
            Assert.Equal((255, 255, 255), made.ColorAt(0, 90, 150));
        }

        await _desk.Works("watermark", In("c.pdf"), "--remove", "-o", In("d.pdf"));
        using (var made = PdfDocument.Open(In("d.pdf")))
            Assert.Equal((255, 255, 255), made.ColorAt(0, 200, 150));
        Assert.Equal(2, (await _desk.Do(["watermark", a, "-o", In("e.pdf")])).Code);
        Assert.Equal(2, (await _desk.Do(["watermark", a, "--text", "x", "--picture", picture, "-o", In("e.pdf")])).Code);
    }

    /// <summary>The small program has no fonts of the system, so the app does it.</summary>
    [Fact]
    public async Task Other_alphabets_go_to_the_app()
    {
        _desk.App = null;
        string a = _desk.Pages("a.pdf", "one");
        Assert.Equal(42, (await _desk.Do(["watermark", a, "--text", "\u65E5\u672C", "-o", In("b.pdf")])).Code);
        Assert.Equal(42, (await _desk.Do(["header-footer", _desk.Pages("\u65E5\u672C.pdf", "one"), "--header", "{file}", "-o", In("b.pdf")])).Code);
        Assert.Equal(2, _desk.Asked.Count);
        await _desk.Works("page-numbers", a, "-o", In("b.pdf"));
    }

    [Fact]
    public async Task Marks_ask_before_a_signature_breaks_and_keep_the_password()
    {
        string signed = _desk.Put("signed.pdf", Samples.Signed()), a = _desk.Pages("a.pdf", "secret");
        Assert.Equal(3, (await _desk.Do(["page-numbers", signed, "-o", In("b.pdf")])).Code);
        await _desk.Works("page-numbers", signed, "--yes", "-o", In("b.pdf"));
        _desk.Environment["ODDPDFS_NEW_PASSWORD"] = "open sesame";
        await _desk.Works("lock", a, "-o", In("locked.pdf"));
        Assert.Equal(1, (await _desk.Do(["page-numbers", In("locked.pdf"), "-o", In("c.pdf")])).Code);
        _desk.Environment["ODDPDFS_PASSWORD"] = "open sesame";
        await _desk.Works("page-numbers", In("locked.pdf"), "-o", In("c.pdf"));
        await _desk.Works("sheets", In("locked.pdf"), "-o", In("d.pdf"));
        await _desk.Works("compare", In("locked.pdf"), In("locked.pdf"));
        foreach (string name in new[] { "c.pdf", "d.pdf" })
            Assert.Throws<PasswordNeededException>(() => PdfDocument.Open(In(name)));
        using var open = PdfDocument.Open(In("c.pdf"), "open sesame");
        Assert.Contains("1", open.TextOf(0));
    }

    [Fact]
    public async Task Sheets_and_booklets()
    {
        string a = _desk.Pages("a.pdf", [.. Enumerable.Range(1, 5).Select(page => $"P{page}")]);
        await _desk.Works("sheets", a, "--per", "4", "--frames", "-o", In("b.pdf"));
        Assert.Equal(["P1", "P2", "P3", "P4"], Words("b.pdf"));
        Assert.Equal(["P5"], Words("b.pdf", 1));
        await _desk.Works("sheets", a, "--booklet", "--paper", "a4", "-o", In("c.pdf"));
        using (var made = PdfDocument.Open(In("c.pdf")))
        {
            Assert.Equal(4, made.View.PageCount);
            Assert.Equal((842, 595), (Math.Round(made.View.GetSize(0).Width), Math.Round(made.View.GetSize(0).Height)));
        }

        Assert.Equal(["P1"], Words("c.pdf"));
        Assert.Equal(["P2"], Words("c.pdf", 1));
        await _desk.Works("sheets", a, "--pages", "2-3", "-o", In("d.pdf"));
        // Two short words above each other are read as one that goes down.
        Assert.Equal("P2P3", string.Concat(Words("d.pdf")));
        Assert.Equal(2, (await _desk.Do(["sheets", a, "--per", "3", "-o", In("e.pdf")])).Code);
        Assert.Equal(2, (await _desk.Do(["sheets", a, "--per", "4", "--booklet", "-o", In("e.pdf")])).Code);
    }

    [Fact]
    public async Task Compare_says_what_changed_and_ends_like_diff()
    {
        string a = _desk.Pages("a.pdf", "Pay within 30 days", "Same here", "Going away"), b = _desk.Pages("b.pdf", "Pay within 14 days", "Quite another page", "Same here");
        var same = await _desk.Do(["compare", a, a]);
        Assert.Equal((0, ""), (same.Code, same.Out));
        Assert.Contains("No changes.", same.Error);
        var said = await _desk.Do(["compare", a, b]);
        Assert.Equal(1, said.Code);
        Assert.Equal(["page 1: 30 -> 14", "page 2 is new", "old page 3 is gone"], said.Lines);
        var json = (await _desk.Do(["compare", a, b, "--json"])).Json;
        Assert.Equal(["changed", "page new", "page gone"], json.Select(one => one.GetProperty("kind").GetString()));
        Assert.Equal(("30", "14", 1), (json[0].GetProperty("before").GetString(), json[0].GetProperty("after").GetString(), json[0].GetProperty("newPlaces")[0].GetProperty("page").GetInt32()));
        Assert.True(json[0].GetProperty("oldPlaces")[0].GetProperty("areas")[0].GetProperty("width").GetDouble() > 5);
        Assert.Equal(2, (await _desk.Do(["compare", a, In("nowhere.pdf")])).Code);
        Assert.Contains("broken.pdf", (await _desk.Do(["compare", a, _desk.Put("broken.pdf", [1, 2, 3])])).Error);
    }

    [Fact]
    public async Task Compare_makes_a_file_with_the_changes_as_notes()
    {
        string a = _desk.Pages("a.pdf", "Pay within 30 days", "Same here"), b = _desk.Pages("b.pdf", "Pay within 14 days", "Same here");
        var said = await _desk.Do(["compare", a, b, "-o", In("changes.pdf")]);
        Assert.Equal((1, In("changes.pdf"), ""), (said.Code, string.Join("\n", said.Lines), said.Lines.Length == 0 ? said.Error : ""));
        Assert.Equal(["Before: 30", "Now: 14"], (await _desk.Works("notes", In("changes.pdf"), "--json")).Json.Select(note => note.GetProperty("text").GetString()));
        Assert.Equal(2, _desk.Texts("changes.pdf").Length);
        await _desk.Do(["compare", a, b, "-o", In("changes.pdf"), "--only-changed", "--yes"]);
        Assert.Single(_desk.Texts("changes.pdf"));
        var piped = await _desk.Do(["compare", a, "-", "-o", "-"], input: File.ReadAllBytes(b));
        using var made = Samples.Open(piped.Piped);
        Assert.Equal(2, made.GetNotes(0).Count);
        Assert.Equal(2, (await _desk.Do(["compare", a, b, "--only-changed"])).Code);
    }
}
