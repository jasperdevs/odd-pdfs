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
using Color = System.Windows.Media.Color;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace OddPdfs.UI;

internal sealed partial class Reader
{
    private static readonly Color Found = Color.FromArgb(110, 255, 205, 40), FoundNow = Color.FromArgb(150, 255, 130, 20), Fillable = Color.FromArgb(34, 60, 130, 246);
    private const double HandleSize = 8;

    /// <summary>What the search found, by page, and the one that was gone to last.</summary>
    private IReadOnlyDictionary<int, IReadOnlyList<(int Start, int Length)>> _hits = new Dictionary<int, IReadOnlyList<(int Start, int Length)>>();
    // Where that is on the pages that were looked at.
    private readonly Dictionary<int, IReadOnlyList<RectD>[]> _hitAreas = [];
    private (int Page, int Index) _hit = (-1, -1);
    private bool _showsHits = true;

    /// <summary>Whether what was found has a color. Whoever closes the search is done with it.</summary>
    public bool ShowsHits
    {
        get => _showsHits;
        set
        {
            if (_showsHits == value)
                return;
            _showsHits = value;
            Redraw();
        }
    }

    /// <param name="hits">More can come into it, see <see cref="HitsCame"/>.</param>
    public void ShowHits(IReadOnlyDictionary<int, IReadOnlyList<(int Start, int Length)>> hits)
    {
        _hits = hits;
        _hitAreas.Clear();
        _hit = (-1, -1);
        Redraw();
    }

    /// <summary>Something was found on these pages. Only when one of them is shown, there is something to draw.</summary>
    public void HitsCame(IEnumerable<int> pages)
    {
        var (first, last) = VisiblePages();
        if (pages.Any(page => page >= first && page <= last))
            Redraw();
    }

    private IReadOnlyList<RectD>[] HitsOn(int page)
    {
        if (!_showsHits)
            return [];
        if (_hitAreas.TryGetValue(page, out var areas))
            return areas;
        if (_hits.GetValueOrDefault(page) is not { } hits)
            return [];
        if (_hitAreas.Count > 200)
            _hitAreas.Clear();
        var text = _file.Renderer.TextOf(page);
        return _hitAreas[page] = [.. hits.Select(hit => text.LinesOf(hit.Start, hit.Length))];
    }

    public void ShowHit(int page, int index)
    {
        _hit = (page, index);
        ShowsHits = true;
        if (HitsOn(page) is var list && index < list.Length && list[index].Count > 0)
            Reveal(page, list[index].Aggregate((a, b) => a.Union(b)));
        Redraw();
    }

    /// <summary>Selects what was found and is shown now.</summary>
    public void SelectHit()
    {
        var (page, index) = _hit;
        if (_tool != Tool.Select || _hits.GetValueOrDefault(page) is not { } hits || index < 0 || index >= hits.Count)
            return;
        var (start, length) = hits[index];
        // Words in fields and in notes are behind the text of the page, and have a place of their own.
        if (start + length > _file.Renderer.TextOf(page).Text.Length)
            return;
        (_selectFrom, _selectTo) = ((page, start), (page, start + length));
        Redraw();
    }

    private (int Page, IReadOnlyList<RectD> Areas) _spoken = (-1, []);

    /// <summary>The sentence that is read out loud now. Page -1 is none.</summary>
    public void ShowSpoken(int page, IReadOnlyList<RectD> areas)
    {
        _spoken = (page, areas);
        if (page >= 0 && areas.Count > 0)
            Reveal(page, areas.Aggregate((a, b) => a.Union(b)));
        Redraw();
    }

    /// <summary>Where reading out loud begins: at the selected text, or at what is at the top of the window.</summary>
    public (int Page, int Place) WhereToRead()
    {
        if (HasSelection && _selectFrom is { } a && _selectTo is { } b)
            return a.Page < b.Page || a.Page == b.Page && a.Place < b.Place ? a : b;
        var (page, at) = PageAt(new Point(_scroller.ViewportWidth / 2, 8));
        return page < _current ? (_current, 0) : (page, at.Y <= 0 ? 0 : _file.Renderer.TextOf(page).PlaceAt(new PointD(0, at.Y)) ?? 0);
    }

    /// <summary>Where a new chapter leads: to the selected text, or to the page that is read. Its first words are a name for it.</summary>
    public (int Page, double Y, string Words) PlaceForChapter()
    {
        // What was selected somewhere else in the file is long forgotten.
        if (HasSelection && _selectFrom is { } a && _selectTo is { } b && Sees(Math.Min(a.Page, b.Page)))
        {
            int page = Math.Min(a.Page, b.Page);
            var (start, length) = SelectedOn(page);
            var lines = _file.Renderer.TextOf(page).LinesOf(start, length);
            string words = System.Text.RegularExpressions.Regex.Replace(SelectedText, @"\s+", " ").Trim();
            return (page, lines.Count > 0 ? Math.Max(0, lines[0].Top - 6) : 0, words.Length > 80 ? words[..80].TrimEnd() : words);
        }

        return (_current, 0, "");
    }

    /// <summary>What the pages lie on.</summary>
    internal static Color Desk => Theme.Contrast is not null ? Theme.BgPrimary : Theme.IsDark ? Color.FromRgb(24, 24, 25) : Color.FromRgb(233, 233, 236);

    private Color AccentColor => (TryFindResource("AccentFillColorDefaultBrush") as SolidColorBrush)?.Color ?? Theme.AccentFill;

    private static SolidColorBrush Paint(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>Whether every page in the window is drawn as sharp as it gets, and not enlarged from a smaller picture.</summary>
    internal bool IsSharp
    {
        get
        {
            var (first, last) = VisiblePages();
            for (int page = first; page <= last; page++)
            {
                if ((_file.Renderer.Get(page, PictureKind.Detail) ?? _file.Renderer.Get(page, PictureKind.Page)) is not { } picture || picture.Scale < _scale * Dpi * 0.99)
                    return false;
            }
            return _sizes.Length > 0;
        }
    }

    private void Draw(DrawingContext drawing, Size size)
    {
        drawing.DrawRectangle(Paint(_isShow ? Colors.Black : Desk), null, new Rect(size));
        if (_sizes.Length == 0)
            return;
        bool dark = IsDark;
        double line = 1 / Dpi;
        var paper = Paint(dark ? DarkPage.Paper : Colors.White);
        var edge = new Pen(Paint(dark || Theme.IsDark ? Color.FromArgb(30, 255, 255, 255) : Color.FromArgb(38, 0, 0, 0)), line);
        var (first, last) = VisiblePages();
        if (_isActive)
            _file.Renderer.Hurry(Enumerable.Range(first, last - first + 1), page => Math.Min(_scale * Dpi, Math.Sqrt(350_000 / (_sizes[page].Width * _sizes[page].Height))), dark);
        for (int page = first; page <= last; page++)
        {
            var place = PlaceInView(page);
            if (place.Bottom < 0 || place.Top > size.Height || place.Right < 0 || place.Left > size.Width)
                continue;
            drawing.DrawRectangle(paper, null, place);
            var whole = _file.Renderer.Get(page, PictureKind.Page) ?? _file.Renderer.Get(page, PictureKind.Small);
            if (whole is { } picture)
                drawing.DrawImage(picture.Image, place);
            if (_file.Renderer.Get(page, PictureKind.Detail) is { } detail && _sizes[page].Width * _scale * Dpi * _sizes[page].Height * _scale * Dpi > PageRenderer.MostPixels)
            {
                double unit = _scale / detail.Scale;
                drawing.PushClip(new RectangleGeometry(place));
                drawing.DrawImage(detail.Image, new Rect(place.X + detail.Area.X * unit, place.Y + detail.Area.Y * unit, detail.Area.Width * unit, detail.Area.Height * unit));
                drawing.Pop();
            }

            drawing.DrawRectangle(null, edge, new Rect(place.X - line / 2, place.Y - line / 2, place.Width + line, place.Height + line));
            DrawOver(drawing, page, place);
        }

        DrawDrag(drawing);
    }

    private void DrawOver(DrawingContext drawing, int page, Rect place)
    {
        void Fill(RectD area, Brush brush) => drawing.DrawRectangle(brush, null, ToView(area, place, _scale));

        if (_tool is Tool.Select or Tool.Text or Tool.Field && _file.Fields is { Count: > 0 } fields)
        {
            var brush = Paint(Fillable);
            foreach (var field in fields)
                if (field.Page == page && !field.IsReadOnly && field.Kind is not (FieldKind.Button or FieldKind.Signature))
                    Fill(field.Area, brush);
        }

        if (_tool == Tool.Select && AtField is { } at && at.Page == page)
            drawing.DrawRectangle(null, new Pen(Paint(AccentColor), 2), ToView(at.Area.Grow(2), place, _scale));

        if (HitsOn(page) is { Length: > 0 } hits)
        {
            var (brush, now) = (Paint(Found), Paint(FoundNow));
            for (int i = 0; i < hits.Length; i++)
                foreach (var area in hits[i])
                    Fill(area, _hit == (page, i) ? now : brush);
        }

        if (_spoken.Page == page)
        {
            var accent = AccentColor;
            var brush = Paint(Color.FromArgb(60, accent.R, accent.G, accent.B));
            foreach (var area in _spoken.Areas)
                Fill(area.Grow(1), brush);
        }

        if (SelectedOn(page) is { Length: > 0 } range && _file.Renderer.TextIfRead(page) is { } text)
        {
            var accent = AccentColor;
            var brush = Paint(Color.FromArgb(90, accent.R, accent.G, accent.B));
            foreach (var area in text.LinesOf(range.Start, range.Length))
                Fill(area, brush);
        }

        var marks = _file.MarksOf(page);
        if (marks.Count > 0)
        {
            var brush = Paint(Color.FromArgb(150, 0, 0, 0));
            var pen = new Pen(Paint(Color.FromRgb(0xE0, 0x3A, 0x40)), 1.5);
            foreach (var mark in marks)
                drawing.DrawRectangle(brush, pen, ToView(mark, place, _scale));
        }

        DrawEditing(drawing, page, place);
        if (_note is { } note && note.Page == page)
        {
            if (_drag is Drag.MoveNote or Drag.ResizeNote)
                DrawCarried(drawing, page, place, note.Area, _noteArea);
            if (CanAim(note) && _drag != Drag.MoveNote)
                DrawEnds(drawing, note);
            else
                DrawFrame(drawing, ToView(_noteArea, place, _scale), CanResize(note));
        }
    }

    /// <summary>What is moved comes along with the mouse, cut out of the picture of the page. Until then it is also where it was.</summary>
    private void DrawCarried(DrawingContext drawing, int page, Rect place, RectD from, RectD to)
    {
        if (from == to || from.Width < 1 || from.Height < 1 || (_file.Renderer.Get(page, PictureKind.Page) ?? _file.Renderer.Get(page, PictureKind.Small)) is not { } picture)
            return;
        var (old, now) = (ToView(from, place, _scale), ToView(to, place, _scale));
        double wider = now.Width / old.Width, higher = now.Height / old.Height;
        drawing.PushClip(new RectangleGeometry(now));
        drawing.PushOpacity(0.8);
        drawing.DrawImage(picture.Image, new Rect(now.X - (old.X - place.X) * wider, now.Y - (old.Y - place.Y) * higher, place.Width * wider, place.Height * higher));
        drawing.Pop();
        drawing.Pop();
    }

    private void DrawFrame(DrawingContext drawing, Rect area, bool handles)
    {
        var accent = Paint(AccentColor);
        drawing.DrawRectangle(null, new Pen(accent, 1.5), Rect.Inflate(area, 2, 2));
        if (!handles)
            return;
        var white = Paint(Colors.White);
        foreach (var corner in Corners(area))
            drawing.DrawEllipse(white, new Pen(accent, 1.5), corner, HandleSize / 2, HandleSize / 2);
    }

    private Point[] EndsOnScreen(int page)
    {
        var place = PlaceInView(page);
        return [new(place.X + _ends.From.X * _scale, place.Y + _ends.From.Y * _scale), new(place.X + _ends.To.X * _scale, place.Y + _ends.To.Y * _scale)];
    }

    /// <summary>A line is held at its ends, and has no frame around it.</summary>
    private void DrawEnds(DrawingContext drawing, Note note)
    {
        var ends = EndsOnScreen(note.Page);
        var pen = new Pen(Paint(AccentColor), 1.5);
        if (_drag == Drag.AimNote)
        {
            var color = Color.FromRgb(note.Color.R, note.Color.G, note.Color.B);
            drawing.DrawLine(new Pen(Paint(color), Math.Max(1, note.Size * _scale)), ends[0], ends[1]);
        }

        foreach (var end in ends)
            drawing.DrawEllipse(Paint(Colors.White), pen, end, HandleSize / 2, HandleSize / 2);
    }

    private static Point[] Corners(Rect area) => [new(area.Left - 2, area.Top - 2), new(area.Right + 2, area.Top - 2), new(area.Right + 2, area.Bottom + 2), new(area.Left - 2, area.Bottom + 2)];

    /// <summary>What is being drawn right now, before it is part of the file.</summary>
    private void DrawDrag(DrawingContext drawing)
    {
        if (_drag == Drag.Pen && _stroke.Count > 0)
        {
            var place = PlaceInView(_dragPage);
            var color = Ui.ToColor(SettingsStore.Now.PenColor);
            var pen = new Pen(Paint(color), SettingsStore.Now.PenWidth * _scale) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            foreach (var stroke in _strokes.Append(_stroke))
                DrawStroke(drawing, pen, stroke, place);
        }
        else if (_strokes.Count > 0)
        {
            var place = PlaceInView(_dragPage);
            var pen = new Pen(Paint(Ui.ToColor(SettingsStore.Now.PenColor)), SettingsStore.Now.PenWidth * _scale) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            foreach (var stroke in _strokes)
                DrawStroke(drawing, pen, stroke, place);
        }

        if (_drag == Drag.Box)
        {
            var place = PlaceInView(_dragPage);
            var (from, to) = (new Point(place.X + _from.X * _scale, place.Y + _from.Y * _scale), new Point(place.X + _to.X * _scale, place.Y + _to.Y * _scale));
            var area = new Rect(from, to);
            var pen = new Pen(Paint(Ui.ToColor(SettingsStore.Now.PenColor)), Math.Max(1, SettingsStore.Now.PenWidth * _scale));
            switch (_tool)
            {
                case Tool.BlackOut:
                    foreach (var marked in AreasToBlackOut())
                        drawing.DrawRectangle(Paint(Color.FromArgb(150, 0, 0, 0)), new Pen(Paint(Color.FromRgb(0xE0, 0x3A, 0x40)), 1.5), new Rect(place.X + marked.Left * _scale, place.Y + marked.Top * _scale, marked.Width * _scale, marked.Height * _scale));
                    break;
                case Tool.Rectangle:
                    drawing.DrawRectangle(Inner(), pen, area);
                    break;
                case Tool.Oval:
                    drawing.DrawEllipse(Inner(), pen, new Point(area.X + area.Width / 2, area.Y + area.Height / 2), area.Width / 2, area.Height / 2);
                    break;
                case Tool.Line or Tool.Arrow:
                    drawing.DrawLine(pen, from, to);
                    break;
                default:
                    drawing.DrawRectangle(null, new Pen(Paint(AccentColor), 1), area);
                    break;
            }
        }

        Brush? Inner() => SettingsStore.Now.FillsShapes && Ui.ToColor(SettingsStore.Now.PenColor) is var color ? Paint(Color.FromArgb(64, color.R, color.G, color.B)) : null;

        if (_tool == Tool.Place && _placing is { } placing && _pointer is { } pointer)
        {
            var (page, at) = PageAt(pointer);
            var place = PlaceInView(page);
            var area = ToView(AreaForPlacing(page, at, placing), place, _scale);
            drawing.PushOpacity(0.7);
            placing.Draw(drawing, area);
            drawing.Pop();
            DrawFrame(drawing, area, false);
        }
    }

    private void DrawStroke(DrawingContext drawing, Pen pen, List<PointD> stroke, Rect place) =>
        DrawLine(drawing, pen, [.. stroke.Select(p => new Point(place.X + p.X * _scale, place.Y + p.Y * _scale))]);

    /// <summary>A line drawn by hand, round where the mouse only gave corners. The engine writes it the same way.</summary>
    internal static void DrawLine(DrawingContext drawing, Pen pen, IReadOnlyList<Point> stroke)
    {
        if (stroke.Count == 0)
            return;
        if (stroke.Count == 1)
        {
            drawing.DrawEllipse(pen.Brush, null, stroke[0], pen.Thickness / 2, pen.Thickness / 2);
            return;
        }

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(stroke[0], false, false);
            for (int i = 0; i < stroke.Count - 1; i++)
            {
                Point before = stroke[Math.Max(0, i - 1)], from = stroke[i], to = stroke[i + 1], after = stroke[Math.Min(stroke.Count - 1, i + 2)];
                Point a = new(from.X + (to.X - before.X) / 6, from.Y + (to.Y - before.Y) / 6), b = new(to.X - (after.X - from.X) / 6, to.Y - (after.Y - from.Y) / 6);
                // In short straight pieces: the Toolkit has no curves here.
                int pieces = Math.Clamp((int)((to - from).Length / 3), 1, 24);
                for (int piece = 1; piece <= pieces; piece++)
                {
                    double t = (double)piece / pieces, u = 1 - t;
                    context.LineTo(new Point(u * u * u * from.X + 3 * u * u * t * a.X + 3 * u * t * t * b.X + t * t * t * to.X, u * u * u * from.Y + 3 * u * u * t * a.Y + 3 * u * t * t * b.Y + t * t * t * to.Y), true, true);
                }
            }
        }

        drawing.DrawGeometry(null, pen, geometry);
    }

    /// <summary>The part of the pages that can be seen. All it does is hand on what happens.</summary>
    private sealed class PageSurface : System.Windows.Controls.Panel
    {
        private readonly Reader _reader;

        public PageSurface(Reader reader)
        {
            Background = System.Windows.Media.Brushes.Transparent; // without one, the mouse goes through it on Linux and macOS
            _reader = reader;
            Focusable = true;
            FocusVisualStyle = null;
            ClipToBounds = true;
            AllowDrop = false;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
            AutomationProperties.SetName(this, Ui.T("Pages"));
        }

        protected override Size MeasureOverride(Size availableSize) => new(0, 0);
        protected override Size ArrangeOverride(Size finalSize) => finalSize;
        protected override void OnRender(DrawingContext drawing) => _reader.Draw(drawing, RenderSize);
        protected override void OnMouseDown(MouseButtonEventArgs e) => _reader.Pressed(e, e.GetPosition(this));
        protected override void OnMouseMove(MouseEventArgs e) => _reader.PointerMoved(e.GetPosition(this));
        protected override void OnMouseUp(MouseButtonEventArgs e) => _reader.Released(e, e.GetPosition(this));
        protected override void OnMouseLeave(MouseEventArgs e) => _reader.PointerLeft();
        protected override void OnLostMouseCapture(MouseEventArgs e) => _reader.LostPointer();
        protected override void OnMouseWheel(MouseWheelEventArgs e) => _reader.Wheeled(e, e.GetPosition(this));
        protected override void OnKeyDown(KeyEventArgs e) => _reader.KeyPressed(e);
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(PageSurface owner) : System.Windows.Automation.Peers.FrameworkElementAutomationPeer(owner)
        {
            protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => System.Windows.Automation.Peers.AutomationControlType.Pane;
            protected override string GetClassNameCore() => nameof(Reader);
        }
    }
}
