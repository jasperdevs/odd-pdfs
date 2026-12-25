using OddSnap.Services;
using OddSnap.Toolkit;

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
            Desktop.Current.ShowInFolder(path);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("show-in-folder", ex);
        }
    }
}
