using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using OddSnap.Services;

namespace OddPdfs.Services;

/// <summary>Opening PDFs with OddPDFs when they are double-clicked. Only when the user asks for it.</summary>
internal static partial class OpenWith
{
    private const string Id = "com.jasperdevs.oddpdfs";

    /// <summary>What starts OddPDFs. An AppImage unpacks itself somewhere else every time, so that is the image itself.</summary>
    private static string Program => Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } image ? image : Environment.ProcessPath ?? "";

    public static bool IsPossible => !OperatingSystem.IsMacOS() || Program.Contains(".app/", StringComparison.Ordinal);

    public static string About => OperatingSystem.IsMacOS() ? "Then a double-click on a PDF opens it here." : "Then a double-click on a PDF opens it here. It also puts OddPDFs in the menu of apps.";

    /// <returns>What happened.</returns>
    public static string? Choose()
    {
        if (!UI.FileActions.AreAllowed)
            return null;
        try
        {
            if (OperatingSystem.IsMacOS())
            {
                nint kind = Text("com.adobe.pdf"), app = Text(Id);
                int problem = LSSetDefaultRoleHandlerForContentType(kind, -1, app);
                CFRelease(kind);
                CFRelease(app);
                return problem == 0 ? "PDFs open with OddPDFs now." : "macOS didn't change it. In the Finder, select a PDF, choose File > Get Info, and set it under Open with.";
            }

            string data = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } folder ? folder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            WriteEntry(data, Program);
            using var process = Process.Start(new ProcessStartInfo("xdg-mime") { ArgumentList = { "default", Id + ".desktop", "application/pdf" }, RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            return process is not null && process.WaitForExit(10_000) && process.ExitCode == 0 ? "PDFs open with OddPDFs now." : "OddPDFs is in the menu of apps now. Which app opens PDFs is in the settings of your system.";
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("open-with", ex);
            return "That didn't work. Which app opens PDFs is in the settings of your system.";
        }
    }

    /// <summary>The entry in the menu of a Linux desktop, which also says what the app opens.</summary>
    internal static void WriteEntry(string data, string program)
    {
        string icon = Path.Combine(data, "icons", "hicolor", "256x256", "apps", Id + ".png"), entry = Path.Combine(data, "applications", Id + ".desktop");
        Directory.CreateDirectory(Path.GetDirectoryName(icon)!);
        Directory.CreateDirectory(Path.GetDirectoryName(entry)!);
        using (var picture = Assembly.GetExecutingAssembly().GetManifestResourceStream("Assets/oddpdfs.png")!)
        using (var file = File.Create(icon))
            picture.CopyTo(file);
        // As the rules for entries want it: in quotes, with these four characters escaped, and % doubled.
        string quoted = program.Replace(@"\", @"\\\\").Replace("\"", "\\\\\"").Replace("`", "\\\\`").Replace("$", "\\\\$").Replace("%", "%%");
        File.WriteAllText(entry, $"""
            [Desktop Entry]
            Type=Application
            Name=OddPDFs
            Comment=Read, sign, arrange, and black out PDFs
            Exec="{quoted}" %F
            Icon={Id}
            Terminal=false
            Categories=Office;Viewer;
            MimeType=application/pdf;
            StartupWMClass=OddPDFs

            """.Replace("\r\n", "\n"));
    }

    private static nint Text(string text) => CFStringCreateWithCString(0, text, 0x08000100);

    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint CFStringCreateWithCString(nint allocator, string text, uint encoding);

    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static partial void CFRelease(nint thing);

    [LibraryImport("/System/Library/Frameworks/CoreServices.framework/CoreServices")]
    private static partial int LSSetDefaultRoleHandlerForContentType(nint kind, int role, nint app);
}
