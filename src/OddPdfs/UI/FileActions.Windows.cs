using System.Diagnostics;
using System.IO;
using OddSnap.Services;

namespace OddPdfs.UI;

internal static class FileActions
{
    /// <summary>False in tests and wherever no window may open.</summary>
    internal static bool AreAllowed { get; set; } = true;

    /// <param name="path">A file to point at, or a folder to open.</param>
    public static void ShowInFolder(string path)
    {
        if (!AreAllowed)
            return;
        try
        {
            var start = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            start.Arguments = Directory.Exists(path) ? $"\"{path}\"" : $"/select,\"{path}\"";
            using var _ = Process.Start(start);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("show-in-folder", ex);
        }
    }
}
