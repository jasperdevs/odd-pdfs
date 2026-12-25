using System.Text;
using OddPdfs.Engine.Tests;

namespace OddPdfs.Commands.Tests;

/// <summary>What the command makes of a PDF for other programs.</summary>
public sealed class ExportCommandTests : IDisposable
{
    private readonly Desk _desk = new();

    public void Dispose() => _desk.Dispose();

    private string In(string name) => _desk.In(name);

    private static Sheet Prices() => new Sheet().Text(20, 60, 60, "Prices", "F2").Text(11, 60, 100, "All of them are in euros, and with taxes.")
        .Grid(60, 120, [100, 100], [20, 20]).Text(11, 65, 134, "What", "F2").Text(11, 165, 134, "Price", "F2").Text(11, 65, 154, "Rent").Text(11, 165, 154, "940.00");

    private static Sheet Drawn() => Prices().Draw("1 0 0 rg 100 300 m 200 420 l 300 300 l h f");
    private static Sheet Scan() => new Sheet().Photo(0, 0, Sheet.Width, Sheet.Height);

    [Fact]
    public async Task The_ending_of_the_name_says_what_to_make()
    {
        string pdf = _desk.Put("prices.pdf", Prices().Pdf());
        foreach (var (name, first) in new[] { ("a.docx", "PK"), ("a.md", "# Prices"), ("a.txt", "Prices"), ("a.csv", "\u00EF\u00BB\u00BFWhat,Price") })
        {
            var said = await _desk.Works("export", pdf, "-o", In(name));
            Assert.Equal([In(name)], said.Lines);
            Assert.StartsWith(first, Encoding.Latin1.GetString(File.ReadAllBytes(In(name))));
        }

        Assert.Contains("--as word, markdown, text, or tables", (await _desk.Do(["export", pdf, "-o", In("a.xyz")])).Error);
        // The name says one thing and the option another.
        Assert.Equal(2, (await _desk.Do(["export", pdf, "--as", "word", "-o", In("b.csv")])).Code);
        Assert.Equal(2, (await _desk.Do(["export", pdf, "--as", "pictures", "-o", In("b")])).Code);
    }

    [Fact]
    public async Task Several_files_go_into_a_folder()
    {
        string a = _desk.Put("a.pdf", Prices().Pdf()), b = _desk.Put("b.pdf", Prices().Pdf());
        await _desk.Works("export", a, b, "--as", "word", "-o", In("made"));
        Assert.Equal(["a.docx", "b.docx"], Directory.GetFiles(In("made")).Select(Path.GetFileName).Order());
    }

    [Fact]
    public async Task Pages_pictures_and_headers_can_be_chosen()
    {
        string pdf = _desk.Put("a.pdf", Sheet.Pdf([.. Enumerable.Range(0, 5).Select(i => Drawn().Text(8, 60, 30, "The big book").Text(11, 60, 600, $"This is page {(char)('A' + i)}."))]));
        await _desk.Works("export", pdf, "--pages", "2-3", "--no-pictures", "-o", In("a.md"));
        string text = File.ReadAllText(In("a.md"));
        Assert.Contains("page B", text);
        Assert.Contains("page C", text);
        Assert.DoesNotContain("page A", text);
        Assert.False(Directory.Exists(In("a pictures")));

        await _desk.Works("export", pdf, "-o", In("b.md"));
        Assert.DoesNotContain("big book", File.ReadAllText(In("b.md")));
        Assert.Equal(5, Directory.GetFiles(In("b pictures")).Length);
        await _desk.Works("export", pdf, "--keep-headers", "-o", In("c.md"));
        Assert.Contains("big book", File.ReadAllText(In("c.md")));
    }

    [Fact]
    public async Task An_old_file_is_only_replaced_when_somebody_says_so()
    {
        string pdf = _desk.Put("a.pdf", Prices().Pdf());
        File.WriteAllText(In("a.txt"), "mine");
        Assert.NotEqual(0, (await _desk.Do(["export", pdf, "-o", In("a.txt")])).Code);
        Assert.NotEqual(0, (await _desk.Do(["export", pdf, "-o", In("a.txt")], answers: "n\n")).Code);
        Assert.Equal("mine", File.ReadAllText(In("a.txt")));
        await _desk.Works("export", pdf, "-o", In("a.txt"), "--yes");
        Assert.StartsWith("Prices", File.ReadAllText(In("a.txt")));
    }

    [Fact]
    public async Task A_dry_run_writes_nothing()
    {
        string pdf = _desk.Put("a.pdf", Drawn().Pdf());
        var said = await _desk.Works("export", pdf, "-o", In("a.md"), "--dry-run", "--json");
        Assert.Equal(2, said.Json.Length);
        Assert.All(said.Json, one => Assert.True(!one.GetProperty("written").GetBoolean() && one.GetProperty("bytes").GetInt64() > 0));
        Assert.Equal([pdf], Directory.GetFileSystemEntries(_desk.Folder));
    }

    [Fact]
    public async Task It_goes_into_the_pipe_and_comes_from_one()
    {
        var said = await _desk.Do(["export", "-", "--as", "markdown", "-o", "-"], input: Drawn().Pdf());
        Assert.Equal(0, said.Code);
        Assert.StartsWith("# Prices", Encoding.UTF8.GetString(said.Piped));
        Assert.Empty(Directory.GetFileSystemEntries(_desk.Folder));
        Assert.StartsWith("PK", Encoding.Latin1.GetString((await _desk.Do(["export", "-", "--as", "word", "-o", "-"], input: Drawn().Pdf())).Piped));
    }

    [Fact]
    public async Task It_says_what_it_could_not_do()
    {
        string scan = _desk.Put("scan.pdf", Sheet.Pdf(Prices(), Scan())), only = _desk.Put("only.pdf", Scan().Pdf()), plain = _desk.Pages("plain.pdf", "No table here");
        Assert.Contains("Page 2 of", (await _desk.Works("export", scan, "-o", In("a.docx"))).Error);
        var none = await _desk.Do(["export", only, "-o", In("only.txt")]);
        Assert.NotEqual(0, none.Code);
        Assert.Contains("searchable", none.Error);
        none = await _desk.Do(["export", plain, "-o", In("plain.csv")]);
        Assert.NotEqual(0, none.Code);
        Assert.Contains("No table was found", none.Error);
        Assert.False(File.Exists(In("only.txt")) || File.Exists(In("plain.csv")));
    }

    [Fact]
    public async Task A_locked_file_wants_its_password_and_the_right_to_copy()
    {
        string pdf = _desk.Put("a.pdf", Prices().Pdf());
        _desk.Environment["ODDPDFS_NEW_PASSWORD"] = "open sesame";
        await _desk.Works("lock", pdf, "-o", In("locked.pdf"));
        Assert.NotEqual(0, (await _desk.Do(["export", In("locked.pdf"), "-o", In("a.txt")])).Code);
        _desk.Environment["ODDPDFS_PASSWORD"] = "open sesame";
        await _desk.Works("export", In("locked.pdf"), "-o", In("a.txt"));
        Assert.StartsWith("Prices", File.ReadAllText(In("a.txt")));
    }
}
