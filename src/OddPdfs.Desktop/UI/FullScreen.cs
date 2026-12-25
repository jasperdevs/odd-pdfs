using System.Windows;

namespace OddPdfs.UI;

internal static class FullScreen
{
    public static void Fill(Window window) => window.WindowStyle = WindowStyle.None;

    /// <summary>A space of its own on a Mac, and over the bars of the desktop on Linux.</summary>
    public static void Shown(Window window)
    {
        if (window.HostWindow is { } host)
            host.WindowState = Avalonia.Controls.WindowState.FullScreen;
    }
}
