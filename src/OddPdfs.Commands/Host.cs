using OddPdfs.Engine;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;

namespace OddPdfs.Commands;

/// <summary>What to print, and how. Null leaves it to the printer.</summary>
/// <param name="Pages">Counted from 0.</param>
/// <param name="Sides">one, both, or short: turned at the short edge.</param>
/// <param name="File">For a printer that writes a file instead of using paper.</param>
/// <param name="Size">Null for the real size or smaller when it doesn't fit, "real" for always the real size, and "paper" for as large as the paper.</param>
public sealed record PrintJob(string? Printer, int Copies, IReadOnlyList<int> Pages, string? Sides, string? File, string? Size = null);

/// <summary>
/// What only the app has: the fonts and the text reader of the system, printers, and updates. On Linux and macOS the
/// command is the app itself. On Windows the command is a small program, and hands these few over to the app.
/// </summary>
public interface IAppParts
{
    /// <summary>What to do when there is no language to read text in.</summary>
    string NoLanguages { get; }

    /// <summary>The longest side of a picture that text can be read in.</summary>
    double LargestPicture { get; }
    IReadOnlyList<(string Tag, string Name)> Languages();

    /// <returns>The words with their places in the pixels of the picture.</returns>
    Task<IReadOnlyList<(string Text, RectD Area)>> ReadTextAsync(PageImage picture, string language, CancellationToken stop);

    /// <summary>A name in handwriting. Null when it has no letters.</summary>
    /// <param name="style">From 1.</param>
    Signature? Type(string text, int style, string color);

    /// <summary>The one that is usually used comes first.</summary>
    IReadOnlyList<string> Printers();
    void Print(PdfDocument document, string title, PrintJob job, IProgress<double>? progress, CancellationToken stop);

    /// <summary>Whether this copy can put a newer one in its place.</summary>
    bool CanUpdate { get; }

    /// <returns>The newer version, or null.</returns>
    Task<string?> FindUpdateAsync();

    /// <summary>Loads the newer version, and puts it in place once this program has ended.</summary>
    Task UpdateAsync(Action<int> progress, CancellationToken stop);
}

/// <summary>What is around the commands. Tests have one of their own, so that no test ever opens a window or changes this computer.</summary>
public sealed class Host
{
    /// <summary>Here, or null when another program has them. See <see cref="AskApp"/>.</summary>
    public IAppParts? Parts { get; init; }

    /// <summary>Has the app do a whole command, and gives its exit code. Null when there is no app beside this program.</summary>
    public Func<IReadOnlyList<string>, Task<int>>? AskApp { get; init; }

    /// <summary>The folder with the settings and the signatures.</summary>
    public required string Data { get; init; }

    /// <summary>A copy that keeps its settings beside itself.</summary>
    public bool IsPortable { get; init; }

    /// <summary>Opens the window with these files.</summary>
    public Action<IReadOnlyList<string>>? OpenWindow { get; init; }

    /// <summary>Tells the window that is open about something. False when none is.</summary>
    public Func<IReadOnlyList<string>, bool> TellWindow { get; init; } = _ => false;
    public Func<bool> IsWindowOpen { get; init; } = () => false;

    /// <summary>Puts the command on the path of this person, or takes it off. Gives something to say, or null. Null when this copy can't.</summary>
    public Func<bool, string?>? UseInTerminal { get; init; }

    /// <summary>Whether the command is on the path as long as nobody decided that.</summary>
    public Func<bool> IsInTerminal { get; init; } = () => false;

    /// <summary>Asks for a password without showing it. Null when nobody could answer.</summary>
    public Func<string, string?>? AskPassword { get; set; }
    public Func<string, string?> Environment { get; init; } = System.Environment.GetEnvironmentVariable;

    public string SettingsPath => Path.Combine(Data, "settings.json");
    internal SignatureFolder Signatures => new(Path.Combine(Data, "signatures"));

    // For the command that runs now.

    internal IReadOnlyList<string> Typed { get; set; } = [];

    /// <summary>What came through the pipe, once it was read. It comes only once.</summary>
    internal byte[]? Piped { get; set; }

    private readonly Dictionary<int, IReadOnlyList<string>> _files = [];

    /// <summary>The files of the command. Some are looked at twice, and what is wrong with them is said once.</summary>
    internal IReadOnlyList<string> Files(Odd.Commands.Run run, int skip = 0) => _files.TryGetValue(skip, out var known) ? known : _files[skip] = run.Files(skip);

    internal void StartOver(IReadOnlyList<string> typed)
    {
        (Typed, Piped, Code) = (typed, null, null);
        _files.Clear();
    }

    /// <summary>The exit code of the app, when it did the work.</summary>
    internal int? Code { get; set; }
}

/// <summary>The app has to do this command, because it has something that is not here.</summary>
internal sealed class NeedsApp(string what) : Exception($"{what} needs the app OddPDFs, and it is not beside this program.");
