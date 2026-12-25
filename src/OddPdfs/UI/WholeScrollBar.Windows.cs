using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MouseEventHandler = System.Windows.Input.MouseEventHandler;
using Orientation = System.Windows.Controls.Orientation;
using Point = System.Windows.Point;
using ScrollBar = System.Windows.Controls.Primitives.ScrollBar;

namespace OddPdfs.UI;

/// <summary>
/// The scroll bars can be used in their whole width. Windows draws them narrower than their place, and what is beside the
/// drawing does nothing. In a large window that is the edge of the screen, where the mouse ends up when it is moved fast.
/// </summary>
internal static class WholeScrollBar
{
    private static ScrollBar? _held;
    private static Point _start;
    private static double _from;
    private static bool _isKnown;

    public static void Register()
    {
        if (_isKnown)
            return;
        _isKnown = true;
        EventManager.RegisterClassHandler(typeof(ScrollBar), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((sender, e) => e.Handled = Take((ScrollBar)sender, e.OriginalSource as DependencyObject, e.GetPosition((ScrollBar)sender))));
        EventManager.RegisterClassHandler(typeof(ScrollBar), UIElement.MouseMoveEvent, new MouseEventHandler((sender, e) => Pull((ScrollBar)sender, e.GetPosition((ScrollBar)sender))));
        EventManager.RegisterClassHandler(typeof(ScrollBar), UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((sender, _) => ((ScrollBar)sender).ReleaseMouseCapture()));
        EventManager.RegisterClassHandler(typeof(ScrollBar), UIElement.LostMouseCaptureEvent, new MouseEventHandler((sender, _) => { if (sender == _held) _held = null; }));
    }

    /// <returns>Whether it was beside the drawing. Everything else the bar does by itself.</returns>
    internal static bool Take(ScrollBar bar, DependencyObject? hit, Point at)
    {
        for (; hit is not null && hit != bar; hit = VisualTreeHelper.GetParent(hit))
            if (hit is Thumb or RepeatButton)
                return false;
        if (bar.Track is not { Thumb: { IsVisible: true } thumb } track)
            return false;
        bool isUpright = bar.Orientation == Orientation.Vertical;
        double Along(Point point) => isUpright ? point.Y : point.X;
        double place = Along(at), first = Along(track.TranslatePoint(default, bar)), top = Along(thumb.TranslatePoint(default, bar));
        double length = isUpright ? track.ActualHeight : track.ActualWidth, size = isUpright ? thumb.ActualHeight : thumb.ActualWidth;
        if (place < first || place > first + length)
        {
            // Beside the arrow at its end.
            bool isStart = place < first;
            (isUpright ? isStart ? ScrollBar.LineUpCommand : ScrollBar.LineDownCommand : isStart ? ScrollBar.LineLeftCommand : ScrollBar.LineRightCommand).Execute(null, bar);
            return true;
        }

        if (place >= top && place <= top + size)
        {
            (_held, _start, _from) = (bar, at, bar.Value);
            bar.CaptureMouse();
        }
        else
        {
            bool isBack = place < top;
            (isUpright ? isBack ? ScrollBar.PageUpCommand : ScrollBar.PageDownCommand : isBack ? ScrollBar.PageLeftCommand : ScrollBar.PageRightCommand).Execute(null, bar);
        }

        return true;
    }

    internal static void Pull(ScrollBar bar, Point at)
    {
        if (bar != _held || bar.Track is not { } track)
            return;
        double value = Math.Clamp(_from + track.ValueFromDistance(at.X - _start.X, at.Y - _start.Y), bar.Minimum, bar.Maximum);
        (bar.Orientation == Orientation.Vertical ? ScrollBar.ScrollToVerticalOffsetCommand : ScrollBar.ScrollToHorizontalOffsetCommand).Execute(value, bar);
    }
}
