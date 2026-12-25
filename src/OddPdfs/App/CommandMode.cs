using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Odd.Commands;
using OddPdfs.Commands;
using OddPdfs.Services;
using OddPdfs.UI;
using OddSnap.Services;

namespace OddPdfs;

/// <summary>
/// The app as a command, without any window. On Linux and macOS a link with the name oddpdfs starts it this way. On
/// Windows command\oddpdfs.exe does, for the few things that only the app has.
/// </summary>
internal static partial class CommandMode
{
    /// <summary>For tests and scripts: everything behind it is a command.</summary>
    private const string Switch = "--terminal";

    /// <summary>Says to the app that it is started for its window, even when somebody gave it the name of the command.</summary>
    private const string Window = "ODDPDFS_WINDOW";

    /// <returns>What was typed, or null when the window is wanted.</returns>
    public static string[]? WordsOf(string[] args)
    {
        if (args is [TerminalProgram.Switch, var file])
        {
            try
            {
                string[] words = JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(file)) ?? [];
                File.Delete(file);
                return words;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return ["help"];
            }
        }

        return args is [Switch, ..] ? args[1..] : IsCalledSo() ? args : null;
    }

    public static int Run(string[] words)
    {
        FindTerminal();
        bool isTest = Environment.GetEnvironmentVariable(TerminalProgram.DataVariable) is { Length: > 0 };
        if (isTest)
            AppStoragePaths.Override = Path.GetFullPath(Environment.GetEnvironmentVariable(TerminalProgram.DataVariable)!);
        if (Environment.GetEnvironmentVariable("ODDPDFS_UPDATE_SOURCE") is { Length: > 0 } source)
            Updates.Source = source;
        Updates.KnowInstall();
        Letters.Register();
        PictureKinds.Register();
        AppDiagnostics.Enabled = false; // What goes wrong is said in the terminal.
        string data = AppStoragePaths.DataDirectory;
        return PdfCommands.RunAsync(words, new Host
        {
            Parts = AppParts.Now,
            Data = data,
            IsPortable = AppStoragePaths.IsPortable,
            OpenWindow = OpenWindow,
            TellWindow = what => RunningWindow.IsOpen(data) && RunningWindow.Tell(data, what),
            IsInTerminal = () => InTerminal.IsOn,
            IsWindowOpen = () => RunningWindow.IsOpen(data),
            UseInTerminal = InTerminal.IsPossible ? InTerminal.Set : null,
        }).GetAwaiter().GetResult();
    }

    /// <summary>Whether it was started by the name of the command. Never on Windows, where that is a program of its own.</summary>
    private static bool IsCalledSo()
    {
        if (OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable(Window) is not null)
            return false;
        // An AppImage starts what is in it with another name, and says here how it was called itself.
        string? name = Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } ? Environment.GetEnvironmentVariable("ARGV0") : FirstWord();
        return Path.GetFileName(name) == PdfCommands.Name;
    }

    private static string? FirstWord()
    {
        try
        {
            return OperatingSystem.IsMacOS() ? FirstWordOnMac() : File.ReadAllText("/proc/self/cmdline").Split('\0')[0];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    private static unsafe string? FirstWordOnMac() => System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)(**NSGetArgv()));

    [System.Runtime.InteropServices.LibraryImport("libSystem", EntryPoint = "_NSGetArgv")]
    private static unsafe partial byte*** NSGetArgv();

    /// <summary>A program with windows has no terminal on Windows until it asks for the one it was started in.</summary>
    static partial void FindTerminal();

    private static void OpenWindow(IReadOnlyList<string> files)
    {
        string program = Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image ? image : Environment.ProcessPath!;
        int bundle = program.IndexOf(".app/", StringComparison.Ordinal);
        // The window goes on when the terminal closes, and nobody waits for its pipes.
        var start = OperatingSystem.IsWindows() ? new ProcessStartInfo(program) { UseShellExecute = true }
            : OperatingSystem.IsMacOS() && bundle > 0 ? new ProcessStartInfo("/usr/bin/open") { ArgumentList = { "-a", program[..(bundle + 4)] } }
            : new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", "nohup \"$0\" \"$@\" < /dev/null > /dev/null 2>&1 &", program } };
        foreach (string file in files)
            start.ArgumentList.Add(file);
        if (!start.UseShellExecute)
            start.Environment[Window] = "1";
        using var process = Process.Start(start);
        if (!OperatingSystem.IsWindows())
            process?.WaitForExit(10_000);
    }
}

/// <summary>Whether oddpdfs works in every new terminal of this person.</summary>
internal static class InTerminal
{
    /// <summary>What a terminal would start, or null when this copy has nothing that stays where it is.</summary>
    private static string? Program
    {
        get
        {
            // A copy with other settings is there to try something out.
            if (AppStoragePaths.Override is not null)
                return null;
            string running = Environment.ProcessPath ?? "";
            if (OperatingSystem.IsWindows())
                return Path.Combine(AppContext.BaseDirectory, "command", PdfCommands.Name + ".exe") is var command && File.Exists(command) ? command : null;
            if (OperatingSystem.IsMacOS())
                return running.Contains(".app/", StringComparison.Ordinal) && !running.Contains("/AppTranslocation/", StringComparison.Ordinal) && !running.StartsWith("/Volumes/", StringComparison.Ordinal) ? running : null;
            return Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image ? image : null;
        }
    }

    /// <summary>For tests: takes the place of the path of this computer, which no test may change.</summary>
    internal static Func<bool, string?>? Instead { get; set; }

    public static bool IsPossible => Instead is not null || Program is not null;

    /// <summary>What Settings shows. Until somebody decides, an installed copy does it and a portable one doesn't.</summary>
    public static bool IsOn => IsPossible && (SettingsStore.Now.UseInTerminal ?? !AppStoragePaths.IsPortable && !NeedsProfile);

    /// <summary>Whether somebody has to add a line to a file of the terminal first. Only a Mac doesn't look in ~/.local/bin by itself.</summary>
    public static bool NeedsProfile => OperatingSystem.IsMacOS() && !HasProfileLine();

    public const string ProfileLine = "export PATH=\"$HOME/.local/bin:$PATH\"";
    private static string Profile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".zprofile");

    private static bool HasProfileLine()
    {
        try
        {
            return File.Exists(Profile) && File.ReadAllText(Profile).Contains("/.local/bin", StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Puts the command on the path of this person, or takes it off.</summary>
    /// <returns>What to know about it.</returns>
    public static string? Set(bool on)
    {
        if (Instead is { } instead)
            return instead(on);
        if (Program is not { } program)
            return null;
        if (!on)
        {
            OnPath.Remove(PdfCommands.Name, program);
            return Ui.T("New terminals don't know oddpdfs any more.");
        }

        bool isFound = OnPath.Add(PdfCommands.Name, program);
        if (NeedsProfile)
        {
            File.AppendAllText(Profile, (File.Exists(Profile) && File.ReadAllText(Profile) is { Length: > 0 } text && !text.EndsWith('\n') ? "\n" : "") + "\n# For oddpdfs in the terminal\n" + ProfileLine + "\n");
            return Ui.T("This added a line to ~/.zprofile. oddpdfs works in every terminal that you open from now on.");
        }

        return Ui.T(isFound || OperatingSystem.IsMacOS() ? "oddpdfs works in every terminal that you open from now on." : "The link is in ~/.local/bin. If your terminal doesn't look there yet, sign in again.");
    }

    /// <summary>When the app starts: an AppImage has no setup that could do this, and may be somewhere else now.</summary>
    public static void Refresh()
    {
        // On a Mac somebody is asked first, because a file of theirs changes.
        if (OperatingSystem.IsWindows() || Program is null || !IsOn || NeedsProfile)
            return;
        try
        {
            OnPath.Add(PdfCommands.Name, Program!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.LogWarning("in-terminal", ex.Message);
        }
    }
}
