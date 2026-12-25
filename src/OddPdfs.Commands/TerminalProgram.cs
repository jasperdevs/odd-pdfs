using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Services;

namespace OddPdfs.Commands;

/// <summary>
/// The program that people type. On Windows it is in a folder of its own beside the app, command\oddpdfs.exe, because
/// Windows takes oddpdfs.exe and OddPDFs.exe for the same file. It does nearly everything itself, with the engine of the
/// app. What only the app has, the app does, without a window and in the same terminal.
/// </summary>
public static partial class TerminalProgram
{
    /// <summary>Another folder for settings, as --data for the app. Then the path of this person stays as it is, too.</summary>
    public const string DataVariable = "ODDPDFS_DATA";

    /// <summary>How the app is asked for a command: this, and a file with the words, which it deletes.</summary>
    public const string Switch = "--terminal-file";
    private const string AppName = "OddPDFs.exe";

    public static Task<int> RunAsync(string[] typed)
    {
        string own = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), beside = Path.GetDirectoryName(own) ?? own;
        string? app = Environment.GetEnvironmentVariable("ODDPDFS_APP") is { Length: > 0 } said ? said
            : Path.GetFileName(own).Equals("command", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(beside, AppName)) ? Path.Combine(beside, AppName) : null;
        if (app is not null)
            ShareEngine(Path.GetDirectoryName(app)!);
        var (data, isPortable) = DataOf(app is null ? own : Path.GetDirectoryName(app)!);
        bool isTest = Environment.GetEnvironmentVariable(DataVariable) is { Length: > 0 } chosen;
        if (isTest)
            data = Path.GetFullPath(Environment.GetEnvironmentVariable(DataVariable)!);
        return PdfCommands.RunAsync(typed, new Host
        {
            Data = data,
            IsPortable = isPortable || isTest,
            AskApp = app is not null && OperatingSystem.IsWindows() ? words => Task.Run(() => StartApp(app, words)) : null,
            OpenWindow = app is null ? null : files => OpenApp(app, files),
            TellWindow = what => RunningWindow.IsOpen(data) && RunningWindow.Tell(data, what),
            IsInTerminal = () => app is not null && !isPortable && !isTest,
            IsWindowOpen = () => RunningWindow.IsOpen(data),
            UseInTerminal = app is null || isTest ? null : on =>
            {
                if (on)
                    OnPath.Add(PdfCommands.Name, Environment.ProcessPath!);
                else
                    OnPath.Remove(PdfCommands.Name, Environment.ProcessPath!);
                return on ? $"{PdfCommands.Name} works in every terminal that you open from now on." : $"New terminals don't know {PdfCommands.Name} any more.";
            },
        });
    }

    /// <summary>PDFium and the Rust engine are there once, beside the app.</summary>
    private static void ShareEngine(string folder)
    {
        Share(typeof(PdfDocument).Assembly, "pdfium");
        Share(typeof(Odd.Core.Engine).Assembly, "odd_engine");

        void Share(System.Reflection.Assembly user, string library)
        {
            string file = Path.Combine(folder, library + ".dll");
            if (File.Exists(file))
                NativeLibrary.SetDllImportResolver(user, (name, assembly, path) => name.StartsWith(library, StringComparison.OrdinalIgnoreCase) ? NativeLibrary.Load(file) : 0);
        }
    }

    /// <summary>Where the app keeps its settings. The same as in AppStoragePaths, which asks Velopack.</summary>
    internal static (string Data, bool IsPortable) DataOf(string app)
    {
        string root = Path.GetDirectoryName(app) ?? app;
        if (!File.Exists(Path.Combine(root, "Update.exe")))
            return (Path.Combine(app, "OddPDFs Data"), true);
        return File.Exists(Path.Combine(root, ".portable")) ? (Path.Combine(root, "OddPDFs Data"), true)
            : (Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "OddPDFs"), false);
    }

    private static void OpenApp(string app, IReadOnlyList<string> files)
    {
        // Through the shell of Windows, so that the window doesn't hold on to the pipes of this program.
        var start = new ProcessStartInfo(app) { UseShellExecute = true };
        foreach (string file in files)
            start.ArgumentList.Add(file);
        using var _ = Process.Start(start);
    }

    // The app in the same terminal

    private static int StartApp(string app, IReadOnlyList<string> words)
    {
        // In a file, because a list of many names is longer than Windows allows.
        string file = Path.Combine(Path.GetTempPath(), $"oddpdfs-{Guid.NewGuid():N}.json");
        File.WriteAllBytes(file, JsonSerializer.SerializeToUtf8Bytes([.. words], WordsJson.Default.StringArray));
        try
        {
            return !OperatingSystem.IsWindows() ? throw new PlatformNotSupportedException() : Start($"\"{app}\" {Switch} \"{file}\"");
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// Process.Start gives the pipes of this program to a windowed program only when it makes new ones. This one
    /// hands over the terminal as it is, so that questions, Ctrl+C, and progress work as they do here.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static unsafe int Start(string line)
    {
        nint self = GetCurrentProcess();
        var handles = stackalloc nint[3];
        for (int i = 0; i < 3; i++)
        {
            nint from = GetStdHandle(-10 - i);
            if (from is 0 or -1 || !DuplicateHandle(self, from, self, out handles[i], 0, true, 2))
                handles[i] = 0;
        }

        var start = new StartupInfo { Size = sizeof(StartupInfo), Flags = 0x100, In = handles[0], Out = handles[1], Error = handles[2] };
        try
        {
            fixed (char* letters = (line + "\0").ToCharArray())
            {
                if (!CreateProcess(null, letters, 0, 0, true, 0, 0, null, start, out var made))
                    throw new IOException($"The app did not start: {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");
                CloseHandle(made.Thread);
                WaitForSingleObject(made.Process, uint.MaxValue);
                bool isKnown = GetExitCodeProcess(made.Process, out uint code);
                CloseHandle(made.Process);
                return isKnown ? (int)code : 1;
            }
        }
        finally
        {
            for (int i = 0; i < 3; i++)
                if (handles[i] != 0)
                    CloseHandle(handles[i]);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, ReservedSize;
        public nint ReservedMore, In, Out, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public nint Process, Thread;
        public int ProcessId, ThreadId;
    }

    [LibraryImport("kernel32")] private static partial nint GetCurrentProcess();
    [LibraryImport("kernel32")] private static partial nint GetStdHandle(int which);
    [LibraryImport("kernel32")] private static partial uint WaitForSingleObject(nint handle, uint milliseconds);

    [LibraryImport("kernel32", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DuplicateHandle(nint fromProcess, nint from, nint toProcess, out nint to, uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint options);

    [LibraryImport("kernel32", EntryPoint = "CreateProcessW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CreateProcess(string? program, char* line, nint process, nint thread, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint flags, nint environment, string? folder, in StartupInfo start, out ProcessInfo made);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetExitCodeProcess(nint process, out uint code);

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}

[System.Text.Json.Serialization.JsonSerializable(typeof(string[]))]
internal sealed partial class WordsJson : System.Text.Json.Serialization.JsonSerializerContext;
