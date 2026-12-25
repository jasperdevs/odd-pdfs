using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Cursors = System.Windows.Input.Cursors;
using DataFormats = System.Windows.DataFormats;
using DragDropEffects = System.Windows.DragDropEffects;
using DragEventArgs = System.Windows.DragEventArgs;
using FlowDirection = System.Windows.FlowDirection;
using IDataObject = System.Windows.IDataObject;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Panel = System.Windows.Controls.Panel;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace OddPdfs.UI;

/// <summary>
/// Small pictures of all pages: one column beside the reader, or the whole window for putting pages in order. Pages are
/// chosen with a click, Ctrl and Shift as in a folder, and dragged to where they belong. Files can be dropped between them.
/// </summary>
internal sealed class PageGrid : Grid
{
    private const double Label = 24, Gap = 12;

    private readonly OpenFile _file;
    private readonly bool _isPanel;
    private readonly ScrollViewer _scroller = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, CanContentScroll = false };
    private readonly Sheet _sheet;
    private readonly Extent _extent;
    private readonly HashSet<int> _selected = [];
    private readonly System.Windows.Threading.DispatcherTimer _autoScroll = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private (double Width, double Height)[] _sizes = [];
    private int _columns = 1, _cursor, _from = -1, _pressed = -1, _current = -1;
    private int? _dropAt;
    private double _pictureWidth = 132;
    private bool _isDragging, _isActive;
    private Point _pressedAt, _pointer;
    private Size _room;
    private int[]? _toSelect;

    public PageGrid(OpenFile file, bool isPanel)
    {
        (_file, _isPanel) = (file, isPanel);
        LocalizationService.SetIsLeftToRight(this, true);
        ClipToBounds = true;
        _sheet = new Sheet(this);
        _extent = new Extent(this) { Children = { _sheet } };
        _scroller.Content = _extent;
        Children.Add(_scroller);
        if (!isPanel)
            _pictureWidth = 168;
        ReadSizes();
        _scroller.ScrollChanged += (_, _) =>
        {
            var room = new Size(_scroller.ViewportWidth, _scroller.ViewportHeight);
            if (room != _room)
            {
                _room = room;
                Arrange();
                if (_current >= 0 && _isPanel)
                    Reveal(_current);
                ShowBegin();
            }
            else if (!_isPlacing && Math.Abs(_scroller.VerticalOffset - _placedAt) > 1)
                FindBegin();

            _extent.InvalidateArrange();
            _sheet.InvalidateVisual();
            Ask();
        };
        _autoScroll.Tick += (_, _) => ScrollWhileDragging();
        file.Renderer.Drawn += _ => { if (_isActive && IsVisible) _sheet.InvalidateVisual(); };
        file.Changed += FileChanged;
        IsVisibleChanged += (_, _) => { if (IsVisible) Ask(); };
        AllowDrop = true;
        DragOver += Over;
        DragLeave += (_, _) => ShowDrop(null);
        Drop += Dropped;
        ShowSelection();
    }

    /// <summary>The pages that are chosen, from the first to the last.</summary>
    public IReadOnlyList<int> Selected => [.. _selected.Order()];

    public event Action? SelectionChanged;

    /// <summary>A click on a page beside the reader, or a double click in the large view.</summary>
    public event Action<int>? Opened;

    /// <summary>Pages were dragged in front of another one.</summary>
    public event Action<IReadOnlyList<int>, int>? Reordered;

    /// <summary>Files were dropped in front of a page.</summary>
    public event Action<string[], int>? FilesDropped;

    public event Action? CopyWanted;
    public event Action? PasteWanted;

    /// <summary>Pages that are dragged beside the pictures, where they are on the screen, and whether they were let go there.</summary>
    public event Func<IReadOnlyList<int>, Point, bool, bool>? Carried;
    private bool _isOutside;

    public event Action? MenuWanted;
    public event Action? DeleteWanted;

    public UIElement KeyTarget => _sheet;

    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            if (value)
                Ask();
            else
                _file.Renderer.Want(this, []);
        }
    }

    public double PictureWidth
    {
        get => _pictureWidth;
        set
        {
            _pictureWidth = Math.Clamp(value, 80, 420);
            Arrange();
            ShowBegin();
            Ask();
        }
    }

    /// <summary>The page that the reader shows.</summary>
    public int Current
    {
        get => _current;
        set
        {
            if (_current == value)
                return;
            _current = value;
            if (_isPanel && _selected.Count <= 1)
            {
                _selected.Clear();
                if (value >= 0 && value < _sizes.Length)
                    _selected.Add(value);
                (_cursor, _from) = (value, value);
                Reveal(value);
            }

            _sheet.InvalidateVisual();
        }
    }

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX * UiScale.Current;
    private double CellWidth => _pictureWidth + 2 * Gap;

    /// <summary>As high as most pages need, so a few long ones don't leave holes.</summary>
    private double PictureHeight { get; set; } = 180;
    private double CellHeight => PictureHeight + Label + Gap;
    private int RowCount => (_sizes.Length + _columns - 1) / _columns;

    private void ReadSizes()
    {
        var view = _file.Document.View;
        _sizes = [.. Enumerable.Range(0, view.PageCount).Select(view.GetSize)];
        _selected.RemoveWhere(page => page >= _sizes.Length);
        _cursor = Math.Clamp(_cursor, 0, Math.Max(0, _sizes.Length - 1));
        Arrange();
    }

    private void Arrange()
    {
        _columns = _isPanel ? 1 : Math.Max(1, (int)((_scroller.ViewportWidth - Gap) / CellWidth));
        double usual = _sizes.Length == 0 ? 1.41 : _sizes.Take(200).Select(size => size.Height / Math.Max(1, size.Width)).Order().ElementAt(Math.Min(_sizes.Length, 200) / 2);
        PictureHeight = Math.Round(_pictureWidth * Math.Clamp(usual, 0.5, 1.6));
        _extent.InvalidateMeasure();
        _sheet.InvalidateVisual();
    }

    private Rect CellOf(int page)
    {
        double left = Math.Max(0, (_scroller.ViewportWidth - _columns * CellWidth) / 2);
        return new Rect(left + page % _columns * CellWidth, Gap / 2 + page / _columns * CellHeight, CellWidth, CellHeight);
    }

    private Rect PictureOf(int page)
    {
        var cell = CellOf(page);
        double scale = Math.Min(_pictureWidth / _sizes[page].Width, PictureHeight / _sizes[page].Height), dpi = Dpi;
        double Whole(double value) => Math.Round(value * dpi) / dpi;
        double width = Whole(Math.Max(4, _sizes[page].Width * scale)), height = Whole(Math.Max(4, _sizes[page].Height * scale));
        return new Rect(Whole(cell.X + (cell.Width - width) / 2), Whole(cell.Y + Gap / 2 + (PictureHeight - height) / 2), width, height);
    }

    /// <summary>The middle of a page as it is shown now. For tests.</summary>
    internal Point OnScreen(int page)
    {
        var cell = CellOf(page);
        return new Point(cell.X + cell.Width / 2, cell.Y + cell.Height / 2 - _scroller.VerticalOffset);
    }

    private int? PageAt(Point p)
    {
        for (int page = FirstVisible; page <= LastVisible; page++)
        {
            var cell = CellOf(page);
            cell.Offset(0, -_scroller.VerticalOffset);
            if (Rect.Inflate(cell, -Gap / 3, 0).Contains(p))
                return page;
        }

        return null;
    }

    /// <summary>In front of which page something would go that is let go here.</summary>
    private int PlaceAt(Point p)
    {
        double y = p.Y + _scroller.VerticalOffset - Gap / 2;
        if (_columns == 1)
            return Math.Clamp((int)Math.Round(y / CellHeight), 0, _sizes.Length);
        int row = Math.Clamp((int)(y / CellHeight), 0, Math.Max(0, RowCount - 1));
        double left = Math.Max(0, (_scroller.ViewportWidth - _columns * CellWidth) / 2);
        int column = Math.Clamp((int)Math.Round((p.X - left) / CellWidth), 0, _columns);
        return Math.Clamp(row * _columns + column, 0, _sizes.Length);
    }

    private int FirstVisible => Math.Clamp((int)(_scroller.VerticalOffset / CellHeight) * _columns, 0, Math.Max(0, _sizes.Length - 1));
    private int LastVisible => Math.Min(_sizes.Length - 1, ((int)((_scroller.VerticalOffset + _scroller.ViewportHeight) / CellHeight) + 1) * _columns - 1);

    /// <summary>The first and the last page that is seen now.</summary>
    public (int First, int Last) Shown => (FirstVisible, LastVisible);

    private void Reveal(int page)
    {
        if (page < 0 || page >= _sizes.Length || _scroller.ViewportHeight <= 0)
            return;
        var cell = CellOf(page);
        if (cell.Top < _scroller.VerticalOffset)
            _scroller.ScrollToVerticalOffset(cell.Top - Gap);
        else if (cell.Bottom > _scroller.VerticalOffset + _scroller.ViewportHeight)
            _scroller.ScrollToVerticalOffset(cell.Bottom - _scroller.ViewportHeight + Gap);
    }

    private void Ask()
    {
        if (!_isActive || !IsVisible || _sizes.Length == 0)
            return;
        double dpi = Dpi;
        bool dark = SettingsStore.Now.DarkPages == DarkPages.On || SettingsStore.Now.DarkPages == DarkPages.WithApp && Theme.IsDark;
        _file.Renderer.Want(this, [.. Enumerable.Range(FirstVisible, Math.Max(0, LastVisible - FirstVisible + 1))
            .Select(page => new Job(page, PictureKind.Small, PictureOf(page).Width * dpi / _sizes[page].Width, default, dark))]);
    }

    public void LookChanged()
    {
        _sheet.InvalidateVisual();
        Ask();
    }

    private void FileChanged(int?[]? moved)
    {
        if (moved is not null)
        {
            var before = _selected.ToHashSet();
            _selected.Clear();
            for (int page = 0; page < moved.Length; page++)
                if (moved[page] is { } was && before.Contains(was))
                    _selected.Add(page);
            if (!_isPanel)
                _current = Array.IndexOf(moved, _current);
        }

        if (_toSelect is { } wanted)
        {
            _toSelect = null;
            _selected.Clear();
            _selected.UnionWith(wanted);
            _cursor = _from = wanted.Length > 0 ? wanted[0] : 0;
        }

        ReadSizes();
        ShowSelection();
        _extent.UpdateLayout();
        FindBegin();
        Ask();
    }

    /// <summary>Chooses these pages once the change that makes them is done.</summary>
    public void SelectNext(IEnumerable<int> pages) => _toSelect = [.. pages];

    /// <summary>Shows this page in the middle, and the arrow keys go on from it. Nothing is chosen.</summary>
    public void BeginAt(int page)
    {
        if (page < 0 || page >= _sizes.Length)
            return;
        (_cursor, _from, _current) = (page, page, page);
        _begin = (page, 0);
        ShowBegin();
        _sheet.InvalidateVisual();
    }

    /// <summary>A page that stays where it is when the window or the pictures get another size, and how far it is from the middle, in rows.</summary>
    private (int Page, double Off)? _begin;
    private double _placedAt = -1;
    private bool _isPlacing;

    private void FindBegin()
    {
        if (_isPanel || _sizes.Length == 0 || _room.Height <= 0)
            return;
        double middle = _scroller.VerticalOffset + _scroller.ViewportHeight / 2;
        double Off(int page) => ((CellOf(page).Top + CellOf(page).Bottom) / 2 - middle) / CellHeight;
        // The page that somebody works with, when it is seen, and otherwise the row in the middle.
        int seen = _cursor >= FirstVisible && _cursor <= LastVisible && Math.Abs(Off(_cursor)) * CellHeight < _scroller.ViewportHeight / 2 ? _cursor : Math.Clamp((int)((middle - Gap / 2) / CellHeight) * _columns, 0, _sizes.Length - 1);
        _begin = (seen, Off(seen));
        _placedAt = _scroller.VerticalOffset;
    }

    /// <summary>How many pages are in a row is only known once there is room for them, and changes with it.</summary>
    private void ShowBegin()
    {
        if (_isPanel || _begin is not var (page, off) || page >= _sizes.Length || _room.Height <= 0)
            return;
        // With more or less room for rows, one that was at the edge would be out of sight.
        double most = Math.Max(0, (_scroller.ViewportHeight / CellHeight - 1) / 2);
        _isPlacing = true;
        try
        {
            _extent.UpdateLayout();
            var cell = CellOf(page);
            _scroller.ScrollToVerticalOffset(Math.Max(0, (cell.Top + cell.Bottom - _scroller.ViewportHeight) / 2 - Math.Clamp(off, -most, most) * CellHeight));
            _scroller.UpdateLayout();
            _placedAt = _scroller.VerticalOffset;
        }
        finally
        {
            _isPlacing = false;
        }
    }

    /// <summary>Chooses only this page, and shows it.</summary>
    public void GoTo(int page)
    {
        if (page < 0 || page >= _sizes.Length)
            return;
        _selected.Clear();
        _selected.Add(page);
        (_cursor, _from) = (page, page);
        Reveal(page);
        _sheet.InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    public void SelectAll()
    {
        _selected.UnionWith(Enumerable.Range(0, _sizes.Length));
        ShowSelection();
    }

    private void Select(int page, bool add, bool range)
    {
        if (range && _from >= 0)
        {
            if (!add)
                _selected.Clear();
            for (int i = Math.Min(_from, page); i <= Math.Max(_from, page); i++)
                _selected.Add(i);
        }
        else if (add)
        {
            if (!_selected.Remove(page))
                _selected.Add(page);
            _from = page;
        }
        else
        {
            _selected.Clear();
            _selected.Add(page);
            _from = page;
        }

        _cursor = page;
        ShowSelection();
    }

    private void ShowSelection()
    {
        string which = _selected.Count switch
        {
            0 => Ui.T("Pages"),
            1 => Ui.T("Page {0} of {1}", _selected.First() + 1, _sizes.Length),
            _ => Ui.T("{0} pages chosen", _selected.Count),
        };
        AutomationProperties.SetName(_sheet, which);
        _sheet.InvalidateVisual();
        SelectionChanged?.Invoke();
    }

    // The mouse, keys and files

    private void Pressed(MouseButtonEventArgs e, Point p)
    {
        _sheet.Focus();
        e.Handled = true;
        bool add = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), range = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (PageAt(p) is not { } page)
        {
            if (e.ChangedButton == MouseButton.Left && !_isPanel)
            {
                _selected.Clear();
                ShowSelection();
            }

            return;
        }

        if (e.ChangedButton == MouseButton.Right)
        {
            if (!_selected.Contains(page))
                Select(page, false, false);
            MenuWanted?.Invoke();
            return;
        }

        if (e.ChangedButton != MouseButton.Left)
            return;
        if (e.ClickCount == 2 && !add && !range)
        {
            Opened?.Invoke(page);
            return;
        }

        _pressedAt = p;
        _pressed = page;
        // One of several that are chosen may be the start of dragging them all.
        if (!_selected.Contains(page) || add || range)
        {
            Select(page, add, range);
            if (add)
                _pressed = -1;
        }

        if (_isPanel && !add && !range)
            Opened?.Invoke(page);
        _sheet.CaptureMouse();
    }

    private void PointerMoved(Point p)
    {
        _pointer = p;
        if (!_sheet.IsMouseCaptured || _pressed < 0)
            return;
        if (!_isDragging && (p - _pressedAt).Length > 6)
        {
            _isDragging = true;
            _autoScroll.Start();
            _sheet.Cursor = Cursors.SizeAll;
        }

        if (!_isDragging)
            return;
        bool wasOutside = _isOutside;
        _isOutside = p.X < 0 || p.Y < 0 || p.X > _sheet.ActualWidth || p.Y > _sheet.ActualHeight;
        ShowDrop(DropAt(p));
        if (_isOutside || wasOutside)
            Carried?.Invoke(Selected, _sheet.PointToScreen(p), false);
    }

    /// <summary>Above the pages are the tabs of the other files, and nothing is put in another order there.</summary>
    private int? DropAt(Point p) => p.Y < 0 ? null : PlaceAt(p);

    private void ShowDrop(int? at)
    {
        if (_dropAt == at)
            return;
        _dropAt = at;
        _sheet.InvalidateVisual();
    }

    private void Released(Point p)
    {
        bool wasDragging = _isDragging;
        int? at = DropAt(p);
        int pressed = _pressed;
        bool isOutside = _isOutside;
        EndDragging();
        _sheet.ReleaseMouseCapture();
        if (wasDragging && isOutside && Selected.Count > 0 && Carried?.Invoke(Selected, _sheet.PointToScreen(p), true) == true)
            return;
        if (wasDragging && at is { } place)
        {
            var pages = Selected;
            // Next to themselves they are where they were.
            bool isSame = pages.Count > 0 && pages[^1] - pages[0] == pages.Count - 1 && place >= pages[0] && place <= pages[^1] + 1;
            if (!isSame && pages.Count > 0)
                Reordered?.Invoke(pages, place);
        }
        else if (pressed >= 0 && _selected.Count > 1 && Keyboard.Modifiers == ModifierKeys.None && PageAt(p) == pressed)
        {
            Select(pressed, false, false);
        }
    }

    private void EndDragging()
    {
        (_isDragging, _isOutside, _pressed) = (false, false, -1);
        _autoScroll.Stop();
        _sheet.Cursor = Cursors.Arrow;
        ShowDrop(null);
    }

    private void ScrollWhileDragging()
    {
        const double near = 36;
        double by = _pointer.Y < near ? _pointer.Y - near : _pointer.Y > _scroller.ViewportHeight - near ? _pointer.Y - _scroller.ViewportHeight + near : 0;
        if (by == 0 || _pointer.Y < -near)
            return;
        _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset + Math.Clamp(by, -40, 40) / 2);
        ShowDrop(DropAt(_pointer));
    }

    private void KeyPressed(KeyEventArgs e)
    {
        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        void To(int page)
        {
            page = Math.Clamp(page, 0, Math.Max(0, _sizes.Length - 1));
            Select(page, false, shift);
            Reveal(page);
            if (_isPanel && !shift)
                Opened?.Invoke(page);
        }

        if (_sizes.Length == 0)
            return;
        int screen = Math.Max(1, (int)(_scroller.ViewportHeight / CellHeight)) * _columns;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape when _isDragging:
                EndDragging();
                break;
            case Key.Left when !control: To(_cursor - 1); break;
            case Key.Right when !control: To(_cursor + 1); break;
            case Key.Up when !control: To(_cursor - _columns); break;
            case Key.Down when !control: To(_cursor + _columns); break;
            case Key.PageUp: To(_cursor - screen); break;
            case Key.PageDown: To(_cursor + screen); break;
            case Key.Home: To(0); break;
            case Key.End: To(_sizes.Length - 1); break;
            // Without a mouse, pages are moved with Ctrl and the arrows.
            case Key.Left or Key.Up when control && _selected.Count > 0:
                if (_selected.Min() > 0)
                    Reordered?.Invoke(Selected, _selected.Min() - (e.Key == Key.Up ? Math.Min(_columns, _selected.Min()) : 1));
                break;
            case Key.Right or Key.Down when control && _selected.Count > 0:
                if (_selected.Max() < _sizes.Length - 1)
                    Reordered?.Invoke(Selected, Math.Min(_sizes.Length, _selected.Max() + 1 + (e.Key == Key.Down ? _columns : 1)));
                break;
            case Key.A when control: SelectAll(); break;
            case Key.C or Key.Insert when control && _selected.Count > 0: CopyWanted?.Invoke(); break;
            case Key.V when control: PasteWanted?.Invoke(); break;
            case Key.Insert when shift: PasteWanted?.Invoke(); break;
            case Key.Enter: Opened?.Invoke(_cursor); break;
            case Key.Delete or Key.Back when _selected.Count > 0: DeleteWanted?.Invoke(); break;
            default: e.Handled = false; break;
        }
    }

    private void Over(object sender, DragEventArgs e)
    {
        e.Handled = true;
        bool fits = Dropping.FilesOf(e.Data).Length > 0;
        e.Effects = fits ? DragDropEffects.Copy : DragDropEffects.None;
        ShowDrop(fits ? PlaceAt(e.GetPosition(_sheet)) : null);
    }

    private void Dropped(object sender, DragEventArgs e)
    {
        e.Handled = true;
        int place = _dropAt ?? _sizes.Length;
        ShowDrop(null);
        var files = Dropping.FilesOf(e.Data);
        if (files.Length > 0)
            Dispatcher.BeginInvoke(() => FilesDropped?.Invoke(files, place));
    }

    private void Draw(DrawingContext drawing, Size size)
    {
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(size));
        if (_sizes.Length == 0)
            return;
        var text = TryFindResource("TextFillColorPrimaryBrush") as Brush ?? Brushes.Gray;
        var quiet = TryFindResource("TextFillColorSecondaryBrush") as Brush ?? Brushes.Gray;
        var accent = TryFindResource("AccentFillColorDefaultBrush") as Brush ?? Brushes.DodgerBlue;
        var chosen = TryFindResource("SubtleFillColorSecondaryBrush") as Brush ?? Brushes.Transparent;
        double line = 1 / Dpi;
        var edge = new Pen(Theme.Brush(Theme.IsDark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(46, 0, 0, 0)), line);
        var typeface = new Typeface(UiChrome.UiFontFamily, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        for (int page = FirstVisible; page <= LastVisible; page++)
        {
            var (cell, place) = (CellOf(page), PictureOf(page));
            cell.Offset(0, -_scroller.VerticalOffset);
            place.Offset(0, -Math.Round(_scroller.VerticalOffset * Dpi) / Dpi);
            bool isChosen = _selected.Contains(page);
            if (isChosen)
                drawing.DrawRoundedRectangle(chosen, null, new Rect(cell.X + 2, cell.Y, cell.Width - 4, cell.Height - 4), 6, 6);
            drawing.PushOpacity(_isDragging && isChosen ? 0.4 : 1);
            var picture = _file.Renderer.Get(page, PictureKind.Small);
            drawing.DrawRectangle(picture is { Dark: true } ? Theme.Brush(DarkPage.Paper) : Brushes.White, edge, place);
            if (picture is { } there)
                drawing.DrawImage(there.Image, place);
            if (isChosen)
                drawing.DrawRoundedRectangle(null, new Pen(accent, 2), Rect.Inflate(place, 3, 3), 3, 3);
            drawing.Pop();
            var number = new FormattedText((page + 1).ToString(System.Globalization.CultureInfo.CurrentCulture), System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, Sizes.SmallText,
                page == _current || isChosen ? text : quiet, Dpi);
            drawing.DrawText(number, new Point(cell.X + (cell.Width - number.Width) / 2, cell.Y + Gap / 2 + PictureHeight + 6));
        }

        if (_dropAt is not { } at)
            return;
        // Behind the last one of a row there is no cell of its own.
        bool atEnd = at == _sizes.Length || _columns > 1 && at % _columns == 0 && at > 0 && PlaceAt(_pointer) == at && _pointer.X > CellOf(at - 1).Left;
        var next = CellOf(Math.Clamp(atEnd ? at - 1 : at, 0, _sizes.Length - 1));
        next.Offset(0, -_scroller.VerticalOffset);
        if (_columns == 1)
            drawing.DrawRoundedRectangle(accent, null, new Rect(next.X + 8, (atEnd ? next.Bottom : next.Top) - 3, next.Width - 16, 3), 1.5, 1.5);
        else
            drawing.DrawRoundedRectangle(accent, null, new Rect((atEnd ? next.Right : next.Left) - 1.5, next.Y + 4, 3, PictureHeight + 6), 1.5, 1.5);
    }

    private sealed class Extent(PageGrid grid) : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            grid._sheet.Measure(availableSize);
            return new Size(0, grid.RowCount * grid.CellHeight + Gap);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            grid._sheet.Arrange(new Rect(0, grid._scroller.VerticalOffset, Math.Max(0, grid._scroller.ViewportWidth), Math.Max(0, grid._scroller.ViewportHeight)));
            return finalSize;
        }
    }

    private sealed class Sheet : Panel
    {
        private readonly PageGrid _grid;

        public Sheet(PageGrid grid)
        {
            Background = System.Windows.Media.Brushes.Transparent; // without one, the mouse goes through it on Linux and macOS
            _grid = grid;
            Focusable = true;
            FocusVisualStyle = null;
            ClipToBounds = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }

        protected override Size MeasureOverride(Size availableSize) => new(0, 0);
        protected override Size ArrangeOverride(Size finalSize) => finalSize;
        protected override void OnRender(DrawingContext drawing) => _grid.Draw(drawing, RenderSize);
        protected override void OnMouseDown(MouseButtonEventArgs e) => _grid.Pressed(e, e.GetPosition(this));
        protected override void OnMouseMove(MouseEventArgs e) => _grid.PointerMoved(e.GetPosition(this));
        protected override void OnMouseUp(MouseButtonEventArgs e) => _grid.Released(e.GetPosition(this));
        protected override void OnLostMouseCapture(MouseEventArgs e) => _grid.EndDragging();
        protected override void OnKeyDown(KeyEventArgs e) => _grid.KeyPressed(e);
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(Sheet owner) : System.Windows.Automation.Peers.FrameworkElementAutomationPeer(owner)
        {
            protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => System.Windows.Automation.Peers.AutomationControlType.Pane;
            protected override string GetClassNameCore() => nameof(PageGrid);
        }
    }
}

/// <summary>Files that are dragged into the window.</summary>
internal static class Dropping
{
    private static readonly string[] PictureEndings = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".webp", ".heic", ".heif"];

    public static bool IsPicture(string path) => PictureEndings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    public static bool IsPdf(string path) => Path.GetExtension(path).Equals(".pdf", StringComparison.OrdinalIgnoreCase);
    public static string PictureFilter => string.Join(';', PictureEndings.Select(ending => "*" + ending));

    public static string[] FilesOf(IDataObject? data)
    {
        try
        {
            return data?.GetDataPresent(DataFormats.FileDrop) == true && data.GetData(DataFormats.FileDrop) is string[] files ? [.. files.Where(path => IsPdf(path) || IsPicture(path))] : [];
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return [];
        }
    }
}
