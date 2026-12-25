using System.Windows;
using System.Windows.Controls;

namespace OddPdfs.UI;

/// <summary>
/// A list of rows that are all as high as each other. Only those that can be seen are there, so it doesn't matter
/// whether it has ten rows or a hundred thousand.
/// </summary>
internal sealed class LongList : ScrollViewer
{
    private readonly Func<int, ToolButton> _make;
    private readonly double _height;
    private readonly Border _above = new(), _below = new();
    private readonly StackPanel _rows = new() { Margin = new Thickness(8, 4, 8, 12) };
    private int _count, _first, _on = -1;

    /// <param name="make">Makes the row with this number.</param>
    public LongList(double height, Func<int, ToolButton> make)
    {
        (_height, _make) = (height, make);
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;
        Content = new StackPanel { Children = { _above, _rows, _below } };
        ScrollChanged += (_, _) => Fill(false);
        SizeChanged += (_, _) => Fill(false);
    }

    public int Count => _count;

    /// <summary>The rows that are there now, from this one on.</summary>
    internal (int First, IReadOnlyList<ToolButton> Rows) Shown => (_first, [.. _rows.Children.OfType<ToolButton>()]);

    /// <param name="before">How many of the new ones are above those that were there. What is seen stays where it is.</param>
    public void Resize(int count, int before = 0)
    {
        _count = count;
        if (_on >= 0)
            _on += before;
        if (before > 0 && (VerticalOffset > 0 || _on >= 0))
        {
            double to = VerticalOffset + before * _height;
            Fill(true, to);
            UpdateLayout();
            ScrollToVerticalOffset(to);
        }
        else
        {
            Fill(before > 0);
        }
    }

    public void Clear()
    {
        (_count, _on) = (0, -1);
        ScrollToVerticalOffset(0);
        Fill(true, 0);
    }

    /// <summary>Marks a row as the one where someone is, and shows it.</summary>
    public void Choose(int row)
    {
        _on = row;
        double top = row * _height, room = ViewportHeight;
        double to = VerticalOffset;
        if (room > 0 && (top < to || top + _height + _rows.Margin.Top > to + room))
            to = Math.Max(0, top - (room - _height) / 2);
        Fill(false, to);
        if (to != VerticalOffset)
        {
            UpdateLayout();
            ScrollToVerticalOffset(to);
        }

        Mark();
    }

    private void Mark()
    {
        for (int i = 0; i < _rows.Children.Count; i++)
            ((ToolButton)_rows.Children[i]).IsOn = _first + i == _on;
    }

    private void Fill(bool anew, double? at = null)
    {
        const int spare = 4;
        double top = at ?? VerticalOffset, room = ViewportHeight > 0 ? ViewportHeight : 600;
        int first = Math.Clamp((int)(top / _height) - spare, 0, Math.Max(0, _count - 1)), end = Math.Clamp((int)((top + room) / _height) + 1 + spare, first, _count);
        if (!anew && first == _first && end == _first + _rows.Children.Count)
        {
            _below.Height = (_count - end) * _height;
            return;
        }

        if (anew || first >= _first + _rows.Children.Count || end <= _first)
        {
            _rows.Children.Clear();
            _first = first;
        }

        while (_first < first)
        {
            _rows.Children.RemoveAt(0);
            _first++;
        }

        while (_first > first)
            _rows.Children.Insert(0, Row(--_first));
        while (_first + _rows.Children.Count > end)
            _rows.Children.RemoveAt(_rows.Children.Count - 1);
        while (_first + _rows.Children.Count < end)
            _rows.Children.Add(Row(_first + _rows.Children.Count));
        _above.Height = first * _height;
        _below.Height = (_count - end) * _height;
        Mark();
    }

    private ToolButton Row(int number)
    {
        var row = _make(number);
        row.Height = _height;
        return row;
    }
}
