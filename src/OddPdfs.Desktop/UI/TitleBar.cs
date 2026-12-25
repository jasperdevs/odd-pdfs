using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using OddSnap.Toolkit;

namespace OddPdfs.UI;

/// <summary>Lets the tabs be at the very top of the window, beside its buttons.</summary>
internal static class TitleBar
{
    public static double Height => SystemLook.IsMac ? OddSnap.UI.OddSnapWindowChrome.HasTallTitleBar ? 52 : 40 : 46;

    /// <returns>What the buttons of the window take on the left and on the right.</returns>
    public static (double Left, double Right) Extend(Window window)
    {
        window.ExtendsIntoTitleBar = true;
        window.TitleBarHeight = Height;
        WindowChrome.SetWindowChrome(window, new WindowChrome { CaptionHeight = Height });
        if (SystemLook.IsMac)
            return (OddSnap.UI.OddSnapWindowChrome.HasTallTitleBar ? 86 : 78, 40);

        // GNOME and the others say themselves which button is on which side.
        var sides = Desktop.Current.WindowButtons.Split(':');
        double Room(string names) => names.Split(',').Count(name => name.Trim() is "minimize" or "maximize" or "close") * 36 is > 0 and var width ? width + 14 : 8;
        return (Room(sides[0]), Math.Max(Room(sides.Length > 1 ? sides[1] : ""), Desktop.Current.WindowButtons.Contains("close") ? 0 : 50) + 32);
    }

    /// <summary>The name is not written on top of the window.</summary>
    /// <returns>Where the window can begin, below its buttons.</returns>
    public static double HideName(Window window)
    {
        window.Title = "";
        Extend(window);
        return SystemLook.IsMac ? 44 : 46;
    }

    // The glass of the side panel, the way OddSnap has it in its settings (PutSidebarOnGlass).

    /// <summary>On a Mac the side panel goes up to the top of the window, and its buttons are on it.</summary>
    public static bool SideReachesTop => SystemLook.IsMac;

    /// <summary>In macOS 26 it is a panel with some room around it. Before and after, it is the left side of the window.</summary>
    internal static bool SideIsPanel => Desktop.Current.Glass == GlassKind.Liquid && !OperatingSystem.IsMacOSVersionAtLeast(27) && !IsNewest;

    /// <summary>For pictures of the newest macOS that are made elsewhere.</summary>
    internal static bool IsNewest { get; set; }

    /// <summary>The room around a side panel, on every side.</summary>
    public static double SideMargin => SideReachesTop && SideIsPanel ? 8 : 0;

    /// <summary>The system puts its own glass there on a Mac. Elsewhere, and with less transparency, it is a color.</summary>
    /// <param name="isMenu">The menu of the settings, which GNOME gives a color of its own as well.</param>
    public static void DressSide(Border side, bool isMenu = false)
    {
        side.SetResourceReference(Border.BackgroundProperty, SideReachesTop || isMenu ? "SidebarBackgroundBrush" : "SolidBackgroundFillColorBaseBrush");
        if (!SideReachesTop)
            return;
        side.CornerRadius = new CornerRadius(SideIsPanel ? 18 : 0);
        side.Margin = new Thickness(SideMargin);
        side.Padding = new Thickness(0, SideIsPanel ? 46 : Desktop.Current.Glass == GlassKind.Liquid ? 52 : 40, 0, 0);
        side.ClipToBounds = true;
    }
}
