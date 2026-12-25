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
using Panel = System.Windows.Controls.Panel;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace OddPdfs.UI;

internal enum Tool { Select, Hand, Highlight, Underline, StrikeOut, Pen, Text, Note, Rectangle, Oval, Line, Arrow, BlackOut, Place, Edit, Field, Link, Crop, Snap }

/// <summary>A place in the file that stays where it is on the screen while the size of the pages changes.</summary>
/// <param name="X">Where on the page, in points.</param>
/// <param name="Y">Where on the page, in points.</param>
/// <param name="At">Where that is in the window.</param>
internal readonly record struct Anchor(int Page, double X, double Y, Point At);

/// <summary>
/// The pages of a file below each other. Only what can be seen is drawn: the surface is as large as the window and moves
/// along while scrolling, so a file with thousands of pages is as quick as one with two.
/// </summary>
internal sealed partial class Reader : Grid
{
    public const double SmallestZoom = 10, LargestZoom = 800, FitWidth = 0, FitPage = -1;
    private const double Gap = 12, Edge = 20;

    private readonly OpenFile _file;
    private readonly ScrollViewer _scroller = new()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, CanContentScroll = false
    };
    private readonly PagePanel _panel;
    private readonly PageSurface _surface;
    private readonly System.Windows.Threading.DispatcherTimer _settled = new() { Interval = TimeSpan.FromMilliseconds(120) };

    private (double Width, double Height)[] _sizes = [];
    private double[] _tops = [];
    private int[] _rowOf = [];
    private (double Top, double Width, double Height, int First, int Count)[] _rows = [];
    private double _extentWidth, _extentHeight, _scale = Unit, _zoom = SettingsStore.Now.DefaultZoom;
    private int _current, _fitted;
    private Size _room;
    private bool _twoPages = SettingsStore.Now.TwoPages, _coverAlone = SettingsStore.Now.CoverAlone, _isActive = true;

    static partial void HideCorner(ScrollViewer scroller);

    /// <summary>One page at a time on a black screen, for showing them.</summary>
    private readonly bool _isShow;

    /// <summary>What was done when the file changes. Kept, so that it can be taken away again.</summary>
    private readonly Action _readFields;

    public Reader(OpenFile file, bool isShow = false)
    {
        (_file, _isShow) = (file, isShow);
        if (isShow)
        {
            _twoPages = false;
            _scroller.VerticalScrollBarVisibility = _scroller.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
        }

        HideCorner(_scroller);
        ClipToBounds = true;
        LocalizationService.SetIsLeftToRight(this, true);
        _surface = new PageSurface(this);
        _panel = new PagePanel(this) { Children = { _surface } };
        _scroller.Content = _panel;
        Children.Add(_scroller);
        ReadSizes();
        _scroller.ScrollChanged += (_, _) =>
        {
            var room = new Size(_scroller.ViewportWidth, _scroller.ViewportHeight);
            if (room != _room)
            {
                _room = room;
                Resized();
            }

            // What was under the mouse goes away with the page.
            if (_scroller.VerticalOffset != _toldAt)
                StopTelling();
            _toldAt = _scroller.VerticalOffset;
            _panel.InvalidateArrange();
            _surface.InvalidateVisual();
            Ask();
            Scrolls?.Invoke();
        };
        _settled.Tick += (_, _) =>
        {
            _settled.Stop();
            TellReaders();
        };
        file.Changed += FileChanged;
        file.MarksChanged += Redraw;
        file.FieldsRead += _readFields = () => { ChooseMade(); Redraw(); };
        file.Renderer.Drawn += PageDrawn;
        _autoScroll.Tick += (_, _) => ScrollWhileDragging();
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
                return;
            ComeBack();
            Ask();
        };
    }

    /// <summary>The file goes on without this one.</summary>
    public void Leave()
    {
        StopGliding();
        IsActive = false;
        _file.Changed -= FileChanged;
        _file.MarksChanged -= Redraw;
        _file.FieldsRead -= _readFields;
        _file.Renderer.Drawn -= PageDrawn;
    }

    public OpenFile File => _file;
    public UIElement KeyTarget => _surface;
    public double Scale => _scale;
    public double Percent => _scale / Unit * 100;

    /// <summary>A point of the page in its real size. "Size of the app" makes buttons and texts larger, and not the pages.</summary>
    private static double Unit => 96 / 72d / Math.Max(0.1, UiScale.Current);
    public int CurrentPage => _current;

    /// <summary>The page that is looked at, or the size, is another one now.</summary>
    public event Action? Moved;

    /// <summary>The pages are somewhere else in the window now.</summary>
    public event Action? Scrolls;

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX * UiScale.Current;
    private double Whole(double value) => Math.Round(value * Dpi) / Dpi;
    private bool IsDark => SettingsStore.Now.DarkPages == DarkPages.On || SettingsStore.Now.DarkPages == DarkPages.WithApp && Theme.IsDark;

    // Where the pages are

    private void ReadSizes()
    {
        _sizes = _file.Document.Sizes;
        _current = Math.Clamp(_current, 0, Math.Max(0, _sizes.Length - 1));
        _fitted = Math.Clamp(_fitted, 0, Math.Max(0, _sizes.Length - 1));
        LayOut();
    }

    /// <summary>In which row a page is, and with the cover alone the pages that face each other in a book are beside each other.</summary>
    private int RowOf(int page) => !_twoPages ? page : (page + (_coverAlone ? 1 : 0)) / 2;

    private (int First, int Count) PagesOf(int row)
    {
        int across = _twoPages ? 2 : 1, begin = row * across - (_twoPages && _coverAlone ? 1 : 0), first = Math.Max(0, begin);
        return (first, Math.Min(_sizes.Length, begin + across) - first);
    }

    private void LayOut()
    {
        double dpi = Dpi;
        var rows = new (double, double, double, int, int)[_sizes.Length == 0 ? 0 : RowOf(_sizes.Length - 1) + 1];
        _tops = new double[_sizes.Length];
        _rowOf = new int[_sizes.Length];
        double top = _isShow ? 0 : Edge, widest = 0;
        for (int row = 0; row < rows.Length; row++)
        {
            var (first, count) = PagesOf(row);
            double width = (count - 1) * Gap, height = 0;
            for (int page = first; page < first + count; page++)
            {
                width += Whole(_sizes[page].Width * _scale);
                height = Math.Max(height, Whole(_sizes[page].Height * _scale));
                _tops[page] = top;
                _rowOf[page] = row;
            }

            if (_isShow)
            {
                // Each has the screen for itself.
                double all = Math.Max(height, _scroller.ViewportHeight);
                double inMiddle = Math.Round((top + (all - height) / 2) * dpi) / dpi;
                for (int page = first; page < first + count; page++)
                    _tops[page] = inMiddle;
                rows[row] = (inMiddle, width, height, first, count);
                widest = Math.Max(widest, width);
                top += all;
                continue;
            }

            rows[row] = (top, width, height, first, count);
            widest = Math.Max(widest, width);
            top = Math.Round((top + height + Gap) * dpi) / dpi;
        }

        _rows = rows;
        (_extentWidth, _extentHeight) = _isShow ? (widest, top) : (widest + 2 * Edge, top - Gap + Edge);
        _panel.InvalidateMeasure();
        _surface.InvalidateVisual();
    }

    /// <summary>Where a page is, counted from the upper left corner of all of them.</summary>
    private Rect PlaceOf(int page)
    {
        var row = _rows[_rowOf[page]];
        double left = (Math.Max(_extentWidth, _scroller.ViewportWidth) - row.Width) / 2;
        for (int other = row.First; other < page; other++)
            left += Whole(_sizes[other].Width * _scale) + Gap;
        return new Rect(Whole(left), row.Top, Math.Max(1, Whole(_sizes[page].Width * _scale)), Math.Max(1, Whole(_sizes[page].Height * _scale)));
    }

    private Vector Scrolled => new(Whole(_scroller.HorizontalOffset), Whole(_scroller.VerticalOffset));

    /// <summary>Where a page is in the window now.</summary>
    private Rect PlaceInView(int page)
    {
        var place = PlaceOf(page);
        place.Offset(-Scrolled.X, -Scrolled.Y);
        return place;
    }

    private (int First, int Last) VisiblePages(double more = 0)
    {
        if (_rows.Length == 0)
            return (0, -1);
        double top = _scroller.VerticalOffset - more, bottom = _scroller.VerticalOffset + _scroller.ViewportHeight + more;
        int first = RowAt(top), last = RowAt(bottom);
        return (_rows[first].First, _rows[last].First + _rows[last].Count - 1);
    }

    private int RowAt(double y)
    {
        int low = 0, high = _rows.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            if (_rows[middle].Top - Gap / 2 <= y)
                low = middle;
            else
                high = middle - 1;
        }

        return low;
    }

    /// <summary>The page at a place in the window, or the closest one, and where on it that is, in points.</summary>
    private (int Page, PointD At) PageAt(Point p)
    {
        var all = p + Scrolled;
        var row = _rows[RowAt(all.Y)];
        int best = row.First;
        double distance = double.MaxValue;
        for (int page = row.First; page < row.First + row.Count; page++)
        {
            var place = PlaceOf(page);
            double off = Math.Max(0, Math.Max(place.Left - all.X, all.X - place.Right));
            if (off < distance)
                (best, distance) = (page, off);
        }

        var at = PlaceOf(best);
        return (best, new PointD((all.X - at.X) / _scale, (all.Y - at.Y) / _scale));
    }

    private bool IsOnPage(int page, PointD at) => at.X >= 0 && at.Y >= 0 && at.X <= _sizes[page].Width && at.Y <= _sizes[page].Height;

    private static Rect ToView(RectD area, Rect page, double scale) =>
        new(page.X + area.Left * scale, page.Y + area.Top * scale, Math.Max(0, area.Width * scale), Math.Max(0, area.Height * scale));

    // Going somewhere

    public double Zoom
    {
        get => _zoom;
        set
        {
            SetZoom(value, null);
            // Whoever asks for the whole page wants to see all of it, and not the end of one and the start of the next.
            if (value == FitPage && _wantedPlace is null)
                GoTo(_fitted);
        }
    }

    public bool TwoPages
    {
        get => _twoPages;
        set => PutSideBySide(value, _coverAlone);
    }

    /// <summary>With two pages side by side, the first one has a row for itself.</summary>
    public bool CoverAlone
    {
        get => _coverAlone;
        set => PutSideBySide(_twoPages, value);
    }

    private void PutSideBySide(bool two, bool cover)
    {
        if (_isShow || (_twoPages, _coverAlone) == (two, cover))
            return;
        int page = _current;
        bool isSame = !two && !_twoPages;
        (_twoPages, _coverAlone) = (two, cover);
        if (isSame)
            return;
        _fitted = page;
        _scale = ScaleFor(_zoom);
        LayOut();
        UpdateLayout();
        GoTo(page);
        Moved?.Invoke();
    }

    private double ScaleFor(double zoom)
    {
        if (zoom > 0)
            return Math.Clamp(zoom, SmallestZoom, LargestZoom) / 100 * Unit;
        if (_sizes.Length == 0 || _scroller.ViewportWidth <= 0)
            return _scale;
        int across = _twoPages ? 2 : 1;
        var (first, count) = PagesOf(RowOf(_fitted));
        double width = 0, height = 1;
        for (int page = first; page < first + count; page++)
            (width, height) = (width + _sizes[page].Width, Math.Max(height, _sizes[page].Height));
        // A page that is alone in its row is as large as the ones that are beside each other.
        if (_sizes.Length > 1)
            width *= (double)across / Math.Max(1, count);
        double wide = (_scroller.ViewportWidth - (_isShow ? 0 : 2 * Edge) - (across - 1) * Gap) / Math.Max(1, width);
        double scale = zoom == FitPage ? Math.Min(wide, (_scroller.ViewportHeight - (_isShow ? 0 : 2 * Gap)) / height) : Math.Min(wide, 2 * Unit);
        return Math.Clamp(scale, SmallestZoom / 100 * Unit, LargestZoom / 100 * Unit);
    }

    private void SetZoom(double zoom, Point? around)
    {
        if (_sizes.Length == 0)
            return;
        var at = around ?? new Point(_scroller.ViewportWidth / 2, Math.Min(_scroller.ViewportHeight / 2, 200));
        var anchor = AnchorAt(at);
        _zoom = zoom > 0 ? Math.Clamp(zoom, SmallestZoom, LargestZoom) : zoom;
        _fitted = _current;
        Rescale(ScaleFor(_zoom), anchor);
        if (zoom <= 0)
            Center(_fitted);
    }

    /// <summary>A page that has room in the window is in its middle, also when another one is much wider.</summary>
    private void Center(int page)
    {
        var place = PlaceOf(Math.Clamp(page, 0, _sizes.Length - 1));
        if (place.Width > _scroller.ViewportWidth + 2)
            return;
        _scroller.ScrollToHorizontalOffset(Math.Max(0, place.X + (place.Width - _scroller.ViewportWidth) / 2));
        UpdateLayout();
    }

    /// <summary>Larger or smaller by one step, as the buttons and the keys do.</summary>
    public void Step(bool larger, Point? around = null)
    {
        double[] steps = [10, 15, 20, 25, 33, 50, 67, 75, 90, 100, 110, 125, 150, 175, 200, 250, 300, 400, 500, 600, 800];
        double now = Percent;
        SetZoom(larger ? steps.FirstOrDefault(step => step > now + 0.5, LargestZoom) : steps.LastOrDefault(step => step < now - 0.5, SmallestZoom), around);
    }

    private Anchor AnchorAt(Point at)
    {
        var (page, on) = PageAt(at);
        return new Anchor(page, on.X, on.Y, at);
    }

    private void Rescale(double scale, Anchor anchor)
    {
        _scale = scale;
        StopGliding();
        EndTyping();
        LayOut();
        UpdateLayout();
        var place = PlaceOf(Math.Min(anchor.Page, _sizes.Length - 1));
        _scroller.ScrollToHorizontalOffset(Math.Max(0, place.X + anchor.X * _scale - anchor.At.X));
        _scroller.ScrollToVerticalOffset(Math.Max(0, place.Y + anchor.Y * _scale - anchor.At.Y));
        UpdateLayout();
        Ask();
        Moved?.Invoke();
    }

    private void Resized()
    {
        if (_sizes.Length == 0 || _scroller.ViewportWidth <= 0)
            return;
        _room = new Size(_scroller.ViewportWidth, _scroller.ViewportHeight);
        double scale = ScaleFor(_zoom);
        if (_wantedPlace is { } wanted)
        {
            _wantedPlace = null;
            _scale = scale;
            LayOut();
            UpdateLayout();
            GoTo(wanted.Page, wanted.Down);
            Ask();
            Moved?.Invoke();
            return;
        }

        if (Math.Abs(scale - _scale) > 1e-6 || _isShow)
            Rescale(scale, AnchorAt(new Point(_scroller.ViewportWidth / 2, 0)));
        else
        {
            // Whether there is something to scroll depends on the room, too.
            _panel.InvalidateMeasure();
            UpdateLayout();
        }

        Center(_zoom <= 0 ? _fitted : _current);
    }

    private (int Page, double Down)? _wantedPlace;

    /// <summary>Goes to where someone was, when the pages changed while something else was in front.</summary>
    private void ComeBack()
    {
        if (_wantedPlace is null || !IsVisible || _scroller.ViewportWidth <= 0)
            return;
        (System.Windows.Window.GetWindow(this) as UIElement ?? this).UpdateLayout();
        Resized();
    }

    /// <summary>Shows a page as soon as there is a window to show it in.</summary>
    /// <param name="down">How far down the page, from 0 to 1.</param>
    public void StartAt(int page, double down, double zoom)
    {
        _zoom = zoom;
        _fitted = _current = Math.Clamp(page, 0, Math.Max(0, _sizes.Length - 1));
        _wantedPlace = (_current, down);
        Resized();
    }

    /// <param name="down">How far down the page, from 0 to 1.</param>
    public void GoTo(int page, double down = 0)
    {
        if (page < 0 || page >= _sizes.Length)
            return;
        StopGliding();
        var place = PlaceOf(page);
        double y = down > 0 ? place.Y + down * place.Height - 24 : _isShow ? place.Y - Math.Max(0, (_scroller.ViewportHeight - place.Height) / 2) : place.Y - Gap / 2;
        _scroller.ScrollToVerticalOffset(Math.Clamp(y, 0, Math.Max(0, _extentHeight - _scroller.ViewportHeight)));
        if (place.Width <= _scroller.ViewportWidth)
            _scroller.ScrollToHorizontalOffset(Math.Max(0, (_extentWidth - _scroller.ViewportWidth) / 2));
        UpdateLayout();
        if (_current != page && y + _scroller.ViewportHeight >= _extentHeight)
            SetCurrent(page); // the last ones can't get to the top
    }

    /// <summary>Scrolls until an area can be seen well, and not at all if it can be already.</summary>
    public void Reveal(int page, RectD area)
    {
        if (page >= _sizes.Length)
            return;
        StopGliding();
        var place = PlaceOf(page);
        var wanted = ToView(area, place, _scale);
        var seen = new Rect(Scrolled.X, Scrolled.Y, _scroller.ViewportWidth, _scroller.ViewportHeight);
        if (wanted.Top < seen.Top + 40 || wanted.Bottom > seen.Bottom - 40)
            _scroller.ScrollToVerticalOffset(Math.Max(0, wanted.Top - Math.Max(40, (seen.Height - wanted.Height) / 3)));
        if (wanted.Left < seen.Left + 10 || wanted.Right > seen.Right - 10)
            _scroller.ScrollToHorizontalOffset(Math.Max(0, wanted.Left - Math.Max(10, (seen.Width - wanted.Width) / 2)));
        UpdateLayout();
    }

    /// <summary>Where someone is, to come back to it.</summary>
    public (int Page, double Down) Place
    {
        get
        {
            if (_wantedPlace is { } wanted)
                return wanted;
            if (_sizes.Length == 0)
                return default;
            var (page, at) = PageAt(new Point(_scroller.ViewportWidth / 2, 24));
            return _current != page && _scroller.VerticalOffset + _scroller.ViewportHeight >= _extentHeight - 1 ? (_current, 0) : (page, Math.Clamp(at.Y / Math.Max(1, _sizes[page].Height), 0, 1));
        }
    }

    // Back to where someone came from

    private readonly List<(int Page, double Down)> _before = [], _after = [];

    /// <summary>Goes to a page from far away, as a link does, and remembers the way back.</summary>
    /// <summary>Whether a part of this page is in the window.</summary>
    public bool Sees(int page) => page >= 0 && page < _sizes.Length && PlaceInView(page) is var place && place.Bottom > 24 && place.Top < _scroller.ViewportHeight - 24;

    public void JumpTo(int page, double down = 0)
    {
        var here = Place;
        if (here.Page != page || Math.Abs(here.Down - down) > 0.3)
        {
            _before.Add(here);
            _after.Clear();
            if (_before.Count > 100)
                _before.RemoveAt(0);
        }

        GoTo(page, down);
    }

    public void GoBack() => Return(_before, _after);
    public void GoForward() => Return(_after, _before);

    private void Return(List<(int Page, double Down)> from, List<(int Page, double Down)> to)
    {
        if (from.Count == 0)
            return;
        var (page, down) = from[^1];
        from.RemoveAt(from.Count - 1);
        to.Add(Place);
        page = Math.Clamp(page, 0, Math.Max(0, _sizes.Length - 1));
        GoTo(page);
        ScrollBy(0, down * PlaceOf(page).Height);
    }

    /// <summary>Where a place of a page is in <see cref="KeyTarget"/> now. For tests.</summary>
    internal Point OnScreen(int page, double x, double y)
    {
        var place = PlaceInView(page);
        return new Point(place.X + x * _scale, place.Y + y * _scale);
    }

    private void ScrollBy(double x, double y)
    {
        StopGliding();
        if (x != 0)
            _scroller.ScrollToHorizontalOffset(_scroller.HorizontalOffset + x);
        if (y != 0)
            _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset + y);
    }

    /// <summary>The window above the pages is higher or lower now. They stay where they are on the screen.</summary>
    public void Shift(double by)
    {
        if (_zoom != FitPage && !_isShow && Math.Abs(by) > 0.5)
            ScrollBy(0, by);
    }

    private void SetCurrent(int page)
    {
        if (_current == page)
            return;
        _current = page;
        _settled.Stop();
        _settled.Start();
        Moved?.Invoke();
    }

    /// <summary>What a screen reader says about it.</summary>
    private void TellReaders()
    {
        if (_current >= _file.PageCount)
            return;
        AutomationProperties.SetName(_surface, Ui.T("Page {0} of {1}", _current + 1, _file.PageCount));
        try
        {
            // When it isn't read yet, this is called again once it is.
            string text = _file.Renderer.TextIfRead(_current)?.Text ?? "";
            AutomationProperties.SetHelpText(_surface, text.Length > 4000 ? text[..4000] : text);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or PdfFormatException)
        {
            // It is being changed. The next move says it.
        }
    }

    // Pictures of the pages

    /// <summary>When another file is in front, this one needs no pictures.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value)
                return;
            _isActive = value;
            if (value)
            {
                ComeBack();
                Ask();
            }
            else
                _file.Renderer.Rest();
        }
    }

    private double _lastOffset;
    private bool _goesUp;

    private void Ask()
    {
        if (!_isActive || !IsVisible || _sizes.Length == 0 || _scroller.ViewportHeight <= 0)
            return;
        // The page that takes the middle of the upper half is the one that is read.
        var (page, _) = PageAt(new Point(_scroller.ViewportWidth / 2, _scroller.ViewportHeight * 0.35));
        if (_scroller.VerticalOffset <= 1)
            page = 0;
        if (_scroller.VerticalOffset + _scroller.ViewportHeight < _extentHeight - 1 || _rowOf[_current] < _rowOf[page] || PlaceInView(_current).Top > _scroller.ViewportHeight)
            SetCurrent(page);

        double pixels = _scale * Dpi;
        bool dark = IsDark;
        var (first, last) = VisiblePages();
        var jobs = new List<Job>();
        void Add(int index)
        {
            var (width, height) = _sizes[index];
            double all = width * pixels * height * pixels;
            double scale = all <= PageRenderer.MostPixels ? pixels : Math.Sqrt(PageRenderer.MostPixels / 2 / (width * height));
            jobs.Add(new Job(index, PictureKind.Page, scale, default, dark));
        }

        for (int index = first; index <= last; index++)
            Add(index);
        for (int index = first; index <= last; index++)
            if (DetailOf(index, pixels) is { Width: > 0 } area)
                jobs.Add(new Job(index, PictureKind.Detail, pixels, area, dark));
        // The next ones, so they are there when someone gets to them, most of all where the scrolling goes.
        _goesUp = _scroller.VerticalOffset == _lastOffset ? _goesUp : _scroller.VerticalOffset < _lastOffset;
        _lastOffset = _scroller.VerticalOffset;
        int across = _twoPages ? 2 : 1;
        foreach (int more in (int[])[1, 2, -1, 3, 4])
            for (int side = 0; side < across; side++)
            {
                int ahead = (more > 0) != _goesUp ? last + (Math.Abs(more) - 1) * across + side + 1 : first - (Math.Abs(more) - 1) * across - side - 1;
                if (ahead >= 0 && ahead < _sizes.Length)
                    Add(ahead);
            }

        _file.Renderer.Want(this, jobs);
    }

    /// <summary>The part of a very large page to draw in full, in its pixels. It moves in steps, not with every bit of scrolling.</summary>
    private Int32Rect DetailOf(int page, double pixels)
    {
        var (width, height) = _sizes[page];
        if (width * pixels * height * pixels <= PageRenderer.MostPixels)
            return default;
        const int step = 256;
        double dpi = Dpi;
        var place = PlaceInView(page);
        var seen = Rect.Intersect(place, new Rect(0, 0, _scroller.ViewportWidth, _scroller.ViewportHeight));
        if (seen.IsEmpty)
            return default;
        int most = (int)Math.Round(width * pixels), highest = (int)Math.Round(height * pixels);
        int left = Math.Max(0, (int)((seen.Left - place.Left) * dpi) / step * step), top = Math.Max(0, (int)((seen.Top - place.Top) * dpi) / step * step);
        int right = Math.Min(most, ((int)((seen.Right - place.Left) * dpi) / step + 1) * step), bottom = Math.Min(highest, ((int)((seen.Bottom - place.Top) * dpi) / step + 1) * step);
        return right > left && bottom > top ? new Int32Rect(left, top, right - left, bottom - top) : default;
    }

    private void PageDrawn(int page)
    {
        if (page == _current && !_settled.IsEnabled && AutomationProperties.GetHelpText(_surface).Length == 0 && _file.Renderer.IsRead(page))
            TellReaders();
        var (first, last) = VisiblePages();
        if (page >= first && page <= last)
            _surface.InvalidateVisual();
    }

    private void Redraw() => _surface.InvalidateVisual();

    /// <summary>Settings or the colors of the system are others now.</summary>
    public void LookChanged()
    {
        _surface.InvalidateVisual();
        Ask();
    }

    private void FileChanged(int?[]? moved)
    {
        EndTyping(keep: false);
        ClearSelection();
        SelectNote(null);
        Choose(null);
        _crop = null;
        var anchor = _scroller.ViewportHeight > 0 && _sizes.Length > 0 ? AnchorAt(new Point(_scroller.ViewportWidth / 2, 0)) : default;
        var sizes = _sizes;
        ReadSizes();
        // Other pages, or the same ones with another size, as after cropping.
        if (anchor != default && (moved is not null || !sizes.AsSpan().SequenceEqual(_sizes)))
        {
            int page = moved is null ? anchor.Page : Array.IndexOf(moved, anchor.Page);
            page = page >= 0 ? page : Math.Min(anchor.Page, _sizes.Length - 1);
            if (IsVisible)
                Rescale(ScaleFor(_zoom), anchor with { Page = page });
            else
                // It can't be scrolled while nobody sees it.
                _wantedPlace ??= (page, Math.Clamp(anchor.Y / Math.Max(1, _sizes[page].Height), 0, 1));
        }
        else
        {
            UpdateLayout();
            Ask();
        }

        SelectPlaced();
        Moved?.Invoke();
        TellReaders();
    }

    /// <summary>As large as all pages together. It holds the surface, and the boxes that are typed in.</summary>
    private sealed class PagePanel(Reader reader) : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (UIElement child in Children)
                // A field has the room that it has on the page. In a wider one, the words would not follow the place where someone types.
                child.Measure(reader._typing is { Field: not null } typing && ReferenceEquals(child, typing.Box) ? new Size(typing.Area.Width * reader._scale, typing.Area.Height * reader._scale) : child is PageSurface ? new Size(Math.Max(0, reader._scroller.ViewportWidth), Math.Max(0, reader._scroller.ViewportHeight)) : new Size(double.PositiveInfinity, double.PositiveInfinity));
            // A page that was made as wide as the window may be a part of a pixel wider, which is nothing to scroll.
            return new Size(reader._extentWidth <= reader._scroller.ViewportWidth + 2 ? 0 : reader._extentWidth, reader._extentHeight);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            foreach (UIElement child in Children)
            {
                if (child is PageSurface)
                    child.Arrange(new Rect(reader.Scrolled.X, reader.Scrolled.Y, Math.Max(0, reader._scroller.ViewportWidth), Math.Max(0, reader._scroller.ViewportHeight)));
                else if (reader._typing is { } typing && ReferenceEquals(child, typing.Box))
                    child.Arrange(reader.PlaceOfTyping(typing));
                else if (reader._typing is { } at && ReferenceEquals(child, reader._grip))
                    child.Arrange(reader.PlaceOfGrip(at));
            }

            return finalSize;
        }
    }
}
