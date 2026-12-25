using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using OddSnap.UI;
using ComboBox = System.Windows.Controls.ComboBox;
using ContextMenu = System.Windows.Controls.ContextMenu;
using MenuItem = System.Windows.Controls.MenuItem;
using ToolTip = System.Windows.Controls.ToolTip;

namespace OddPdfs.UI;

/// <summary>"Size of the app" also counts for what opens over a window: menus, lists, and tips. Each has a window of its own, so it doesn't grow with the one below.</summary>
internal static class MenuSizes
{
    private static bool _isKnown;
    private static ContextMenu? _last;

    /// <summary>What it offers is for the file as it is now, so that file must not be exchanged meanwhile.</summary>
    public static bool IsMenuOpen => _last is { IsOpen: true };

    public static void Register()
    {
        if (_isKnown)
            return;
        _isKnown = true;
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler((sender, _) => Scale(_last = (ContextMenu)sender)));
        EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler((sender, _) => Scale((ToolTip)sender)));
        EventManager.RegisterClassHandler(typeof(MenuItem), MenuItem.SubmenuOpenedEvent, new RoutedEventHandler((sender, _) => ScaleList((MenuItem)sender)));
    }

    /// <summary>The list of a box.</summary>
    public static ComboBox Follow(ComboBox box)
    {
        box.DropDownOpened += (_, _) => ScaleList(box);
        return box;
    }

    /// <summary>Escape is for the list that is open, and only then for its window.</summary>
    public static bool CloseList(DependencyObject inside)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(inside); i++)
        {
            var child = VisualTreeHelper.GetChild(inside, i);
            if (child is ComboBox { IsDropDownOpen: true } box)
            {
                box.IsDropDownOpen = false;
                return true;
            }

            if (CloseList(child))
                return true;
        }

        return false;
    }

    private static void Scale(FrameworkElement element)
    {
        double now = UiScale.Current;
        if (element.LayoutTransform is ScaleTransform known ? Math.Abs(known.ScaleX - now) > 0.001 : now != 1)
            element.LayoutTransform = now == 1 ? Transform.Identity : new ScaleTransform(now, now);
    }

    private static void ScaleList(DependencyObject from)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
            if (VisualTreeHelper.GetChild(from, i) is not System.Windows.Controls.Primitives.Popup popup)
                ScaleList(VisualTreeHelper.GetChild(from, i));
            else if (popup.Child is FrameworkElement list)
#if WINDOWS
                // Windows makes it larger with what it belongs to. WPF-UI does the same once more, which would be too much.
                list.LayoutTransform = Transform.Identity;
#else
                Scale(list);
#endif
    }
}
