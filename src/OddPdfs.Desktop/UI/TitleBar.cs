using System.Windows;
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
}
