using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using OddSnap.Services;

namespace OddPdfs.Services;

/// <summary>
/// Tells Windows that OddPDFs opens PDFs, so that it is in "Open with" and among the default apps. It never takes the
/// place of another app: only the user can do that, in the settings of Windows.
/// </summary>
internal static partial class OpenWith
{
    private const string Kind = "OddPDFs.pdf", Key = @"Software\OddPDFs\Capabilities";

    public static bool IsPossible => true;

    public static string About => "Windows asks which app opens PDFs. Choose OddPDFs there.";

    /// <summary>After the setup and after every update. Only for the user, so it needs no administrator.</summary>
    public static void Register() => Register(Registry.CurrentUser, Environment.ProcessPath ?? "");

    internal static void Register(RegistryKey root, string program)
    {
        void Set(string key, string name, string value)
        {
            using var to = root.CreateSubKey(key);
            to.SetValue(name, value);
        }

        string open = $"\"{program}\" \"%1\"";
        Set($@"Software\Classes\{Kind}", "", "PDF");
        Set($@"Software\Classes\{Kind}\DefaultIcon", "", $"\"{program}\",0");
        Set($@"Software\Classes\{Kind}\shell\open\command", "", open);
        Set(@"Software\Classes\.pdf\OpenWithProgids", Kind, "");
        Set(@"Software\Classes\Applications\OddPDFs.exe", "FriendlyAppName", AppIdentity.Name);
        Set(@"Software\Classes\Applications\OddPDFs.exe\shell\open\command", "", open);
        Set(@"Software\Classes\Applications\OddPDFs.exe\SupportedTypes", ".pdf", "");
        Set(Key, "ApplicationName", AppIdentity.Name);
        Set(Key, "ApplicationDescription", "Read, sign, arrange, and black out PDFs");
        Set(Key + @"\FileAssociations", ".pdf", Kind);
        Set(@"Software\RegisteredApplications", AppIdentity.Name, Key);
        if (ReferenceEquals(root, Registry.CurrentUser))
            SHChangeNotify(0x08000000, 0, 0, 0); // the kinds of files changed
    }

    public static void Remove() => Remove(Registry.CurrentUser);

    internal static void Remove(RegistryKey root)
    {
        root.DeleteSubKeyTree($@"Software\Classes\{Kind}", false);
        root.DeleteSubKeyTree(@"Software\Classes\Applications\OddPDFs.exe", false);
        root.DeleteSubKeyTree(@"Software\OddPDFs", false);
        using (var with = root.OpenSubKey(@"Software\Classes\.pdf\OpenWithProgids", true))
            with?.DeleteValue(Kind, false);
        using (var registered = root.OpenSubKey(@"Software\RegisteredApplications", true))
            registered?.DeleteValue(AppIdentity.Name, false);
        if (ReferenceEquals(root, Registry.CurrentUser))
            SHChangeNotify(0x08000000, 0, 0, 0);
    }

    /// <returns>What happened, or null when there is nothing to say.</returns>
    public static string? Choose()
    {
        if (!UI.FileActions.AreAllowed)
            return null;
        try
        {
            // A portable copy isn't known to Windows until somebody wants this.
            Register();
            using var _ = Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=" + AppIdentity.Name) { UseShellExecute = true });
            return null;
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("open-with", ex);
            return "The settings of the system can't be opened.";
        }
    }

    [LibraryImport("shell32.dll")]
    private static partial void SHChangeNotify(int what, uint how, nint first, nint second);
}
