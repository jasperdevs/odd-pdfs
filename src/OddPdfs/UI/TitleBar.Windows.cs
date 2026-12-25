using System.Windows;
using System.Windows.Controls;
using OddSnap.UI;

namespace OddPdfs.UI;

/// <summary>Lets the tabs be at the very top of the window, beside its buttons.</summary>
internal static partial class TitleBar
{
    public const double Height = 40;

    /// <returns>What the buttons of the window take on the left and on the right.</returns>
    public static (double Left, double Right) Extend(Window window)
    {
        OddSnapWindowChrome.ExtendIntoTitleBar(window);
        OddSnapWindowChrome.SetTitleBarHeight(window, Height);
        return (8, 3 * 46 + 40);
    }

    /// <summary>On a Mac the side panel goes up to the top of the window, and its buttons are on it.</summary>
    public static bool SideReachesTop => false;

    /// <summary>The room around a side panel, on every side.</summary>
    public static double SideMargin => 0;

    /// <summary>The name stays in the taskbar, and is not written on top of the window.</summary>
    /// <returns>How much of the window is below its buttons.</returns>
    public static double HideName(Window window)
    {
        window.SourceInitialized += (_, _) =>
        {
            const uint caption = 1; // WTNCA_NODRAWCAPTION
            ulong options = caption | (ulong)caption << 32;
            _ = SetWindowThemeAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle, 1, ref options, sizeof(ulong)); // WTA_NONCLIENT
        };
        return 0;
    }

    [System.Runtime.InteropServices.LibraryImport("uxtheme.dll")]
    private static partial int SetWindowThemeAttribute(IntPtr window, int attribute, ref ulong options, int size);

    public static void DressSide(Border side) => side.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
}
