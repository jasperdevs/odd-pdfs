using System.Reflection;
using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Commands;

/// <summary>Everything OddPDFs does, as commands. The program for the terminal, the window, and the tests use this list.</summary>
public static partial class PdfCommands
{
    public const string Name = "oddpdfs";

    public static string Version { get; } = typeof(PdfCommands).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "";

    public static CommandLine Create(Host host) => new(Name, "reads, changes, signs, and blacks out PDFs.",
        [.. Arranging(host), .. Changing(host), .. Making(host), .. Marks(host), .. Writing(host), .. Exporting(host), .. Reading(host), .. AppCommands(host)]) { Version = Version, Explain = Problems.Explain };

    /// <summary>The whole program: what was typed goes in, and the exit code comes out.</summary>
    public static async Task<int> RunAsync(string[] typed, Host host, Terminal? terminal = null, CancellationToken stop = default)
    {
        using var own = terminal is null ? new Terminal() : null;
        terminal ??= own!;
        typed = WithPipedNames(typed, terminal);
        host.StartOver(typed);
        // Without a terminal nobody could answer.
        if (terminal is { InIsPipe: false, ErrorIsPipe: false } asked)
            host.AskPassword ??= question => Passwords.Ask(asked, question, hidden: own is not null);
        int code = await Create(host).RunAsync(typed, terminal, stop).ConfigureAwait(false);
        return host.Code ?? code;
    }

    /// <summary>The names that come through the pipe for "--files-from -", as if they were typed. The app may have to do the command, and a pipe can be read only once.</summary>
    private static string[] WithPipedNames(string[] typed, Terminal terminal)
    {
        int end = Array.IndexOf(typed, "--"), at = Array.IndexOf(typed, Option.FilesFrom.Name), joined = Array.IndexOf(typed, Option.FilesFrom.Name + "=-");
        bool isAlone = joined >= 0;
        at = isAlone ? joined : at;
        if (end < 0)
            end = typed.Length;
        if (at < 0 || at >= end || !isAlone && (at + 1 >= end || typed[at + 1] != "-"))
            return typed;
        var names = new List<string>();
        while (terminal.In.ReadLine() is { } line)
            if (line.Length > 0)
                names.Add(line);
        return [.. typed[..at], .. typed[(at + (isAlone ? 1 : 2))..end], "--", .. typed[Math.Min(typed.Length, end + 1)..], .. names];
    }

    /// <summary>Does it here when this program has what it takes, and else has the app do all of it.</summary>
    private static Func<Run, Task> InApp(Host host, string what, Func<Run, IAppParts, Task> work, Func<Run, bool>? needs = null) => async run =>
    {
        if (host.Parts is { } parts)
        {
            await work(run, parts).ConfigureAwait(false);
            return;
        }

        if (needs?.Invoke(run) == false)
        {
            await work(run, null!).ConfigureAwait(false);
            return;
        }

        await HandOverAsync(host, what).ConfigureAwait(false);
    };

    private static async Task HandOverAsync(Host host, string what)
    {
        if (host.AskApp is not { } ask)
            throw new NeedsApp(what);
        host.Code = await ask(host.Typed).ConfigureAwait(false);
    }
}

/// <summary>What to tell someone about a problem. The texts of .NET are in English and name classes.</summary>
internal static class Problems
{
    /// <returns>Null for what is nobody's fault but ours.</returns>
    public static string? Explain(Exception problem) => problem switch
    {
        PasswordNeededException => "The password is not right.",
        PdfFormatException => "This file is damaged, or it is not a PDF.",
        FileChangedException => "Another program changed this file. Open it again to go on with the new version.",
        FileNotFoundException or DirectoryNotFoundException => "There is no such file.",
        UnauthorizedAccessException => "There is no permission for this file or folder.",
        IOException io when (io.HResult & 0xFFFF) is 112 or 39 || io.HResult == 28 => "There is not enough space on the disk.",
        IOException io when (io.HResult & 0xFFFF) is 32 or 33 => "Another program is using this file.",
        IOException io when (io.HResult & 0xFFFF) is 80 or 183 => "There is a file with this name already.",
        IOException => problem.Message,
        OutOfMemoryException => "There is not enough memory for this.",
        NeedsApp => problem.Message,
        _ => null,
    };

    /// <summary>What one file can do wrong while the others go on.</summary>
    public static bool IsOfFile(Exception problem) => problem is IOException or UnauthorizedAccessException or PdfFormatException or PasswordNeededException or OutOfMemoryException
        or InvalidOperationException or ArithmeticException or ArgumentException;
}
