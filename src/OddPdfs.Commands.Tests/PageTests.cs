using System.Text.Json;
using System.Text.RegularExpressions;
using Odd.Commands;
using OddPdfs.Commands;

namespace OddPdfs.Commands.Tests;

/// <summary>The pages about the commands say what is true.</summary>
public sealed partial class PageTests
{
    private static readonly string Root = AppContext.BaseDirectory[..AppContext.BaseDirectory.LastIndexOf(Path.DirectorySeparatorChar + "src" + Path.DirectorySeparatorChar, StringComparison.Ordinal)];
    private static readonly CommandLine Program = PdfCommands.Create(new Host { Data = Root });

    /// <summary>To write it anew: UPDATE_COMMANDS=1 dotnet test src/OddPdfs.Commands.Tests</summary>
    [Fact]
    public void The_page_of_commands_is_up_to_date()
    {
        string file = Path.Combine(Root, "docs", "COMMANDS.md"), page = (Help.Markdown(Program, "The commands of OddPDFs") + "\n" + About()).ReplaceLineEndings("\n");
        if (Environment.GetEnvironmentVariable("UPDATE_COMMANDS") is not null)
            File.WriteAllText(file, page);
        Assert.Equal(page, File.ReadAllText(file).ReplaceLineEndings("\n"));
    }

    /// <summary>What a script has to know: the names in --json, from the classes that write them.</summary>
    private static string About()
    {
        var results = new (string Commands, Type Type)[]
        {
            ("every command that makes a file", typeof(MadeFile)), ("info", typeof(FileInfoResult)), ("text", typeof(PageTextResult)), ("find", typeof(FoundResult)), ("contents", typeof(ChapterResult)), ("links", typeof(LinkResult)),
            ("fields", typeof(FieldResult)), ("page-pictures", typeof(PagePictureResult)), ("notes", typeof(NoteResult)), ("signatures", typeof(SignatureResult)), ("languages", typeof(LanguageResult)), ("print", typeof(PrintedResult)), ("printers", typeof(PrinterResult)), ("recent", typeof(RecentResult)),
            ("settings", typeof(SettingResult)), ("update", typeof(UpdateResult)), ("compare", typeof(ChangeResult)), ("a place", typeof(PlaceResult)), ("an area", typeof(AreaResult)),
        };
        var text = new System.Text.StringBuilder("## Passwords\n\nA password is never a part of the command, because others on the same computer could read it there. It comes from a file with `--password-file`, from the pipe with `--password-file -`, or from the variable `ODDPDFS_PASSWORD`. For a new password it is `--new-password-file` and `ODDPDFS_NEW_PASSWORD`. In a terminal, `oddpdfs` asks for it.\n\n## What --json writes\n\nOne object on each line. These names stay as they are. New ones may come.\n\n| Command | Names |\n| --- | --- |\n");
        foreach (var (commands, type) in results)
            text.Append($"| {commands} | {string.Join(", ", type.GetProperties().Select(property => $"`{char.ToLowerInvariant(property.Name[0])}{property.Name[1..]}`"))} |\n");
        return text + "\nPages and numbers count from 1. Places are in points from the top left of the page, and 72 points are an inch. Sizes of files are in bytes.\n\nWindows PowerShell 5.1 changes a file on its way through a pipe. PowerShell 7.4 and newer, the Command Prompt, and every other shell leave it as it is.\n";
    }

    [Fact]
    public async Task Every_command_is_explained()
    {
        using var desk = new Desk();
        foreach (var command in Program.Commands)
        {
            string help = (await desk.Works("help", command.Name)).Out;
            Assert.All(help.Split('\n'), line => Assert.True(line.TrimEnd('\r').Length <= 80 || line.Contains("  oddpdfs "), line));
            Assert.NotEmpty(command.Examples);
            Assert.EndsWith(".", command.About);
        }
    }

    [Fact]
    public void Every_command_has_a_test()
    {
        string tests = string.Concat(Directory.EnumerateFiles(Path.Combine(Root, "src", "OddPdfs.Commands.Tests"), "*CommandTests.cs", SearchOption.TopDirectoryOnly).Select(File.ReadAllText));
        Assert.Empty(Program.Commands.Where(command => !tests.Contains($"\"{command.Name}\"")).Select(command => command.Name));
    }

    /// <summary>The commands on the website and in the README, tried with files of these names.</summary>
    [Fact]
    public async Task The_website_and_the_readme_show_commands_that_work()
    {
        string readme = File.ReadAllText(Path.Combine(Root, "README.md"));
        foreach (var command in JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, "site", "src", "data", "commands.json"))).RootElement.EnumerateArray())
        {
            using var desk = new Desk();
            foreach (string name in new[] { "contract.pdf", "annex.pdf", "letter.pdf" })
                desk.Pages(name, "The invoice of Jane Doe");
            desk.Environment["ODDPDFS_NEW_PASSWORD"] = "open sesame";
            string line = command.GetProperty("line").GetString()!;
            Assert.Contains($"\n{line}\n", readme.ReplaceLineEndings("\n"));
            var typed = Word().Matches(line).Select(match => match.Value.Trim('"')).ToList();
            Assert.Equal("oddpdfs", typed[0]);
            await desk.Works([.. typed.Skip(1).Select(word => word.Contains(".pdf") || word.EndsWith('/') ? desk.In(word) : word)]);
        }
    }

    /// <summary>
    /// What the window can do is read from the names of its menus, buttons, tools, and settings. When one is new, this
    /// fails until docs/FEATURES.md says which command does the same, or why none can.
    /// </summary>
    [Fact]
    public void Every_feature_has_a_command()
    {
        var rows = File.ReadAllLines(Path.Combine(Root, "docs", "FEATURES.md")).Where(line => line.StartsWith("| ", StringComparison.Ordinal)).Skip(2).Select(line => line.Split('|')).ToList();
        var said = rows.SelectMany(row => row[1].Split(',', StringSplitOptions.TrimEntries)).ToHashSet();
        var features = new HashSet<string>();
        foreach (string file in new[] { "OddPdfs", "OddPdfs.Desktop" }.SelectMany(project => Directory.GetFiles(Path.Combine(Root, "src", project, "UI"), "*.cs")))
            foreach (Match match in Label().Matches(File.ReadAllText(file)))
                features.Add(string.Concat(match.Groups.Values.Skip(1).Select(group => group.Value)).TrimEnd('.'));
        Assert.True(features.Count > 80, "The names of the window were not found.");
        Assert.Empty(features.Except(said).Order());
        Assert.Empty(said.Except(features).Order());

        var known = Program.Commands.Select(command => command.Name).Append("help").ToHashSet();
        var used = new HashSet<string>();
        foreach (var row in rows)
        {
            var commands = Typed().Matches(row[2]).Select(match => match.Groups[1].Value).ToList();
            Assert.True(commands.Count > 0 || row[2].Trim().EndsWith('.'), $"No command and no reason: {row[1]}");
            Assert.Empty(commands.Except(known));
            used.UnionWith(commands);
        }

        Assert.Empty(known.Except(used).Except(["help", "completions"]).Order());
    }

    [GeneratedRegex("""(?:\bEntry|\bAdd|ToolButton|\bCard|\bChoices)\((?:(?:Icons\.\w+|null), )?(?:Ui\.)?(?:T\()?"([A-Z][^"]+)"|\bAddTool\(Tool\.\w+, Icons\.\w+, "([^"]+)"|\(Tool\.\w+, Icons\.\w+, "([^"]+)"\)""")]
    private static partial Regex Label();

    [GeneratedRegex("\"[^\"]+\"|\\S+")]
    private static partial Regex Word();

    [GeneratedRegex("`oddpdfs ([a-z-]+)")]
    private static partial Regex Typed();
}
