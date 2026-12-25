using System.Windows;
using OddSnap.UI;

namespace OddPdfs.UI;

/// <summary>Lets the tabs be at the very top of the window, beside its buttons.</summary>
internal static class TitleBar
{
    public const double Height = 40;

    /// <returns>What the buttons of the window take on the left and on the right.</returns>
    public static (double Left, double Right) Extend(Window window)
    {
        OddSnapWindowChrome.ExtendIntoTitleBar(window);
        OddSnapWindowChrome.SetTitleBarHeight(window, Height);
        return (8, 3 * 46 + 40);
    }
}
