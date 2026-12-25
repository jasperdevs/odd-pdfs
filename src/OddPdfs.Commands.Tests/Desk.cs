using System.Text;
using System.Text.Json;
using Odd.Commands;
using OddPdfs.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Tests;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;

namespace OddPdfs.Commands.Tests;

/// <summary>A folder to work in, and a computer that isn't there: no printer, window, or path of a real one is touched.</summary>
internal sealed class Desk : IDisposable
{
    /// <summary>The shared options read their names the first time somebody asks. Two tests at once would get in each other's way.</summary>
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void ReadNames()
    {
        // Two of them, --help and --version, can only be found by looking.
        var shared = typeof(Option).GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Select(field => field.GetValue(null)).OfType<Option>();
        foreach (var option in PdfCommands.Create(new Host { Data = "" }).Commands.SelectMany(command => command.Options).Concat(shared))
            _ = option.Name + option.Short + option.HasValue + option.Many;
    }

    public string Folder { get; } = Directory.CreateTempSubdirectory("oddpdfs-commands-").FullName;
    public string Data => In("settings");
    public List<string> Opened { get; } = [];
    public List<IReadOnlyList<string>> Told { get; } = [];
    public List<IReadOnlyList<string>> Asked { get; } = [];
    public List<bool> InTerminal { get; } = [];
    public Dictionary<string, string> Environment { get; } = [];
    public FakeApp? App { get; set; } = new();
    public bool HasWindow { get; set; }

    public string In(string name) => Path.Combine(Folder, name);

    public string Put(string name, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(In(name))!);
        File.WriteAllBytes(In(name), data);
        return In(name);
    }

    public string Pages(string name, params string[] lines) => Put(name, Samples.Pages(lines));

    public string[] Texts(string name)
    {
        using var document = PdfDocument.Open(In(name));
        return document.Texts();
    }

    /// <summary>In a script, or with <paramref name="answers"/> in a terminal.</summary>
    public async Task<Said> Do(string[] typed, string? answers = null, byte[]? input = null, CancellationToken stop = default, Action? whenAsked = null)
    {
        var (output, error, piped) = (new StringWriter { NewLine = "\n" }, new Listener(whenAsked) { NewLine = "\n" }, new MemoryStream());
        using var terminal = new Terminal(output, error, answers, input is null ? null : new MemoryStream(input), piped);
        var host = new Host
        {
            Parts = App,
            AskApp = words =>
            {
                Asked.Add(words);
                return Task.FromResult(42);
            },
            Data = Data,
            OpenWindow = files => Opened.AddRange(files.Count == 0 ? ["the window"] : files),
            IsWindowOpen = () => HasWindow,
            TellWindow = what =>
            {
                if (HasWindow)
                    Told.Add(what);
                return HasWindow;
            },
            UseInTerminal = on =>
            {
                InTerminal.Add(on);
                return null;
            },
            Environment = name => Environment.GetValueOrDefault(name),
        };
        int code = await PdfCommands.RunAsync(typed, host, terminal, stop);
        return new Said(code, output.ToString(), error.ToString(), piped.ToArray());
    }

    /// <summary>It has to work, and says nothing on the way that it should not.</summary>
    public async Task<Said> Works(params string[] typed)
    {
        var said = await Do(typed);
        Assert.True(said.Code == 0, $"{string.Join(' ', typed)} ended with {said.Code}: {said.Error}{said.Out}");
        return said;
    }

    public void Dispose() => Directory.Delete(Folder, recursive: true);
}

/// <summary>Does something as soon as a question is there.</summary>
internal sealed class Listener(Action? asked) : StringWriter
{
    private bool _isDone;

    public override void Write(string? value)
    {
        base.Write(value);
        if (_isDone || value?.Contains('?') != true)
            return;
        _isDone = true;
        asked?.Invoke();
    }
}

internal sealed record Said(int Code, string Out, string Error, byte[] Piped)
{
    public string[] Lines => Out.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>One object on each line.</summary>
    public JsonElement[] Json => [.. Lines.Select(line => JsonDocument.Parse(line).RootElement)];
}

/// <summary>What only the app has, made up.</summary>
internal sealed class FakeApp : IAppParts
{
    public List<(string Title, PrintJob Job)> Printed { get; } = [];
    public string? Newer { get; set; }
    public bool IsUpdated { get; private set; }

    public string NoLanguages => "There is no language here.";
    public double LargestPicture => 4000;
    public IReadOnlyList<(string Tag, string Name)> Languages() => [("en-US", "English"), ("de-DE", "Deutsch")];
    public Task<IReadOnlyList<(string Text, RectD Area)>> ReadTextAsync(PageImage picture, string language, CancellationToken stop) =>
        Task.FromResult<IReadOnlyList<(string, RectD)>>([("Scanned", new RectD(100, 100, 400, 150)), (language, new RectD(420, 100, 600, 150))]);
    public Signature? Type(string text, int style, string color) => text.Any(char.IsLetter) ? new Signature { Path = "M0 0 L100 0 L100 30 L0 30 Z", Width = 100, Height = 30, Color = color } : null;
    public IReadOnlyList<string> Printers() => ["Office", "Microsoft Print to PDF"];
    public void Print(PdfDocument document, string title, PrintJob job, IProgress<double>? progress, CancellationToken stop) => Printed.Add((title, job));
    public bool CanUpdate { get; set; } = true;
    public Task<string?> FindUpdateAsync() => Task.FromResult(Newer);
    public Task UpdateAsync(Action<int> progress, CancellationToken stop)
    {
        IsUpdated = true;
        return Task.CompletedTask;
    }
}
