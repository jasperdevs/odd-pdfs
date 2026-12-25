using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace OddSnap;

public partial class App
{
    /// <summary>
    /// The scroll bars go away after a moment, and come back when something is scrolled. Whoever moves the mouse to where
    /// they were wants to use them, so then they come back too.
    /// </summary>
    internal static void BringScrollBarsBack()
    {
        if (_scrollBarsComeBack)
            return;
        _scrollBarsComeBack = true;
        EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.PreviewMouseMoveEvent, new System.Windows.Input.MouseEventHandler((sender, e) =>
        {
            const double reach = 14;
            var viewer = (ScrollViewer)sender;
            var at = e.GetPosition(viewer);
            if (e.LeftButton == MouseButtonState.Pressed)
                return;
            // There and back again: nothing moves, but it counts as scrolling.
            if (at.X >= viewer.ActualWidth - reach && viewer.ScrollableHeight > 0.5 && viewer.VerticalScrollBarVisibility is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible)
            {
                double now = viewer.VerticalOffset;
                viewer.ScrollToVerticalOffset(now > 0.01 ? now - 0.01 : now + 0.01);
                viewer.ScrollToVerticalOffset(now);
            }
            else if (at.Y >= viewer.ActualHeight - reach && viewer.ScrollableWidth > 0.5 && viewer.HorizontalScrollBarVisibility is ScrollBarVisibility.Auto or ScrollBarVisibility.Visible)
            {
                double now = viewer.HorizontalOffset;
                viewer.ScrollToHorizontalOffset(now > 0.01 ? now - 0.01 : now + 0.01);
                viewer.ScrollToHorizontalOffset(now);
            }
        }));
    }

    static partial void PrepareWindows() => BringScrollBarsBack();

    private static bool _scrollBarsComeBack;
}
