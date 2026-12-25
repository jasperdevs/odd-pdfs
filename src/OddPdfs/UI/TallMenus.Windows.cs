using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OddPdfs.UI;

/// <summary>A menu that is taller than the screen can be scrolled. Without this its last entries are cut off, and nothing says so.</summary>
internal static class TallMenus
{
    private static bool _isKnown;

    /// <summary>The menus that are scrolled. They begin at the top each time.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ContextMenu, ScrollViewer> Known = [];

    public static void Register()
    {
        if (_isKnown)
            return;
        _isKnown = true;
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler((sender, _) => LetScroll((ContextMenu)sender)));
    }

    private static void LetScroll(ContextMenu menu)
    {
        menu.UpdateLayout();
        if (Known.TryGetValue(menu, out var scroller))
            scroller.ScrollToTop();
        if (FrameOf(menu) is not { Child: System.Windows.Controls.Panel { IsItemsHost: true } entries } frame || entries.ActualHeight <= frame.ActualHeight + 1)
            return;
        frame.Child = null;
        frame.Child = scroller = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, CanContentScroll = false, Content = entries };
        Known.AddOrUpdate(menu, scroller);
    }

    private static Border? FrameOf(DependencyObject from)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is Border { Child: System.Windows.Controls.Panel { IsItemsHost: true } } frame)
                return frame;
            if (FrameOf(child) is { } inner)
                return inner;
        }

        return null;
    }
}
