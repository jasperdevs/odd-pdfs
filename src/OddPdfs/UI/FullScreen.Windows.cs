using System.Windows;

namespace OddPdfs.UI;

internal static class FullScreen
{
    /// <summary>Over the whole screen, also where the taskbar is.</summary>
    public static void Fill(Window window)
    {
        window.WindowStyle = WindowStyle.None;
        window.ResizeMode = ResizeMode.NoResize;
        window.WindowState = WindowState.Maximized;
    }

    public static void Shown(Window window) { }
}
