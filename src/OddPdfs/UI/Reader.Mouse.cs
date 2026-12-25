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
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace OddPdfs.UI;

/// <summary>A signature or a picture on its way to a page.</summary>
/// <param name="Name">For the undo button and the note itself.</param>
/// <param name="Ratio">Height for each unit of width.</param>
/// <param name="Width">How wide it is at first, in points.</param>
/// <param name="Draw">Shows it while it hangs on the pointer.</param>
/// <param name="Put">Makes it part of the file.</param>
internal sealed record Placeable(string Name, double Ratio, double Width, Action<DrawingContext, Rect> Draw, Func<PdfFile.Edit, PdfRef, PageShape, RectD, PdfRef> Put);

internal sealed partial class Reader
{
    private enum Drag { None, Pan, SelectText, MarkText, Pen, Box, MoveNote, ResizeNote, AimNote, MovePiece, ResizePiece, MoveCrop, ResizeCrop }

    private Tool _tool = Tool.Select;
    private Drag _drag;
    private Point _panFrom, _pressedAt;
    private Point? _pointer;
    private int _dragPage, _corner;
    private PointD _from, _to;
    private bool _hasMoved;
    private PageLink? _pressedLink;
    private readonly List<PointD> _stroke = [];
    private readonly List<List<PointD>> _strokes = [];

    /// <summary>Whether something is drawn or moved right now, which isn't in the file yet.</summary>
    public bool IsInHand => _drag != Drag.None || _strokes.Count > 0;
    private Placeable? _placing;
    private readonly System.Windows.Threading.DispatcherTimer _autoScroll = new() { Interval = TimeSpan.FromMilliseconds(30) };

    // The selected text goes from one place to another, which may be on different pages and in either order.
    private (int Page, int Place)? _selectFrom, _selectTo;

    private Note? _note;
    private RectD _noteArea;
    /// <summary>Where the ends of the selected line or arrow are, while one of them is moved.</summary>
    private (PointD From, PointD To) _ends;
    private (int Page, PdfRef Reference)? _justPlaced;

    public Tool Tool
    {
        get => _tool;
        set
        {
            if (value != Tool.Place)
                _placing = null;
            if (_tool == value)
                return;
            FinishStrokes();
            EndTyping();
            _tool = value;
            if (value is not (Tool.Select or Tool.Hand or Tool.Snap))
                _file.KeepAsItIs();
            Choose(null);
            _crop = null;
            if (value != Tool.Select)
            {
                SelectNote(null);
                if (value is not (Tool.Highlight or Tool.Underline or Tool.StrikeOut or Tool.BlackOut))
                    ClearSelection();
            }

            ToolChanged?.Invoke();
            ShowCursor();
            Redraw();
        }
    }

    public event Action? ToolChanged;

    /// <summary>Someone asks for the note at the pointer to be read or written.</summary>
    public event Action<int, PointD, Note?>? NoteWanted;
    public event Action? CropWanted;

    /// <summary>The right button, with what is there: a place on a page.</summary>
    public event Action<int, PointD, Note?>? MenuWanted;

    /// <summary>Hangs it on the pointer. The next click puts it down.</summary>
    public void Take(Placeable what)
    {
        Tool = Tool.Place;
        _placing = what;
        _surface.Focus();
        Redraw();
    }

    private RectD AreaForPlacing(int page, PointD at, Placeable what)
    {
        var (width, height) = _sizes[page];
        double wide = Math.Min(what.Width, width * 0.9), high = wide * what.Ratio;
        if (high > height * 0.9)
            (wide, high) = (height * 0.9 / what.Ratio, height * 0.9);
        double left = Math.Clamp(at.X - wide / 2, 0, width - wide), top = Math.Clamp(at.Y - high / 2, 0, height - high);
        return new RectD(left, top, left + wide, top + high);
    }

    // Selected text

    private (int Start, int Length) SelectedOn(int page)
    {
        if (_selectFrom is not { } a || _selectTo is not { } b || a == b)
            return default;
        if (a.Page > b.Page || a.Page == b.Page && a.Place > b.Place)
            (a, b) = (b, a);
        if (page < a.Page || page > b.Page)
            return default;
        int length = _file.Renderer.TextIfRead(page)?.Text.Length ?? 0;
        int start = page == a.Page ? a.Place : 0, end = page == b.Page ? Math.Min(b.Place, length) : length;
        return (Math.Min(start, end), Math.Max(0, end - start));
    }

    public bool HasSelection => _selectFrom is { } a && _selectTo is { } b && a != b;

    public string SelectedText
    {
        get
        {
            if (!HasSelection)
                return "";
            var text = new System.Text.StringBuilder();
            foreach (int page in SelectedPages())
            {
                var all = _file.Renderer.TextOf(page);
                var (start, length) = SelectedOn(page);
                if (text.Length > 0 && length > 0)
                    text.AppendLine();
                text.Append(all.Text.AsSpan(Math.Min(start, all.Text.Length), Math.Min(length, all.Text.Length - Math.Min(start, all.Text.Length))));
            }

            return text.ToString();
        }
    }

    private IEnumerable<int> SelectedPages()
    {
        if (_selectFrom is not { } a || _selectTo is not { } b)
            yield break;
        for (int page = Math.Min(a.Page, b.Page); page <= Math.Max(a.Page, b.Page); page++)
        {
            _ = _file.Renderer.TextOf(page);
            yield return page;
        }
    }

    public void ClearSelection()
    {
        if (_selectFrom is null)
            return;
        (_selectFrom, _selectTo) = (null, null);
        OfferSelection(false);
        Redraw();
    }

    /// <summary>Whether text was just selected with the mouse, so that what can be done with it is offered beside it.</summary>
    public bool OffersSelection { get; private set; }

    public event Action? SelectionOffered;

    public void OfferSelection(bool offers)
    {
        if (OffersSelection == offers)
            return;
        OffersSelection = offers;
        SelectionOffered?.Invoke();
    }

    /// <summary>The first and the last line of what is selected, with their pages.</summary>
    public ((int Page, RectD Area) First, (int Page, RectD Area) Last)? EndsOfSelection
    {
        get
        {
            (int Page, RectD Area)? first = null, last = null;
            foreach (int page in SelectedPages())
            {
                var (start, length) = SelectedOn(page);
                var lines = _file.Renderer.TextOf(page).LinesOf(start, length);
                if (lines.Count == 0)
                    continue;
                first ??= (page, lines[0]);
                last = (page, lines[^1]);
            }

            return first is { } a && last is { } b ? (a, b) : null;
        }
    }

    public void SelectAll()
    {
        if (_sizes.Length == 0)
            return;
        int last = _sizes.Length - 1;
        _selectFrom = (0, 0);
        _selectTo = (last, _file.Renderer.TextOf(last).Text.Length);
        OfferSelection(false);
        Redraw();
    }

    /// <summary>With tabs between the cells, so that a spreadsheet puts each into a cell of its own.</summary>
    public string SelectedTable => string.Join(Environment.NewLine, SelectedPages().SelectMany(page =>
    {
        var (start, length) = SelectedOn(page);
        return OddPdfs.Engine.Export.PageLayout.TableOf(_file.Renderer.TextOf(page), start, length);
    }).Select(row => string.Join('\t', row.Select(cell => cell.Replace('\t', ' ').ReplaceLineEndings(" ")))));

    public async Task CopyTableAsync()
    {
        if (!HasSelection || !_file.May(Rights.Copy))
            return;
        try
        {
            await Copying.SetText(SelectedTable);
            _file.Say(Ui.T("Copied. Paste it into a spreadsheet."));
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("copy.table", ex.Message, ex);
        }
    }

    public async Task CopyAsync()
    {
        if (!HasSelection || !_file.May(Rights.Copy))
            return;
        try
        {
            await Copying.SetText(SelectedText);
            _file.Say(Ui.T("Copied"));
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("copy", ex.Message, ex);
        }
    }

    /// <summary>Marks what is selected, or marks it to be blacked out.</summary>
    /// <summary>What is selected becomes a link.</summary>
    public void LinkSelection()
    {
        // On the page where it begins. A link leads from one place.
        if (SelectedPages().FirstOrDefault(-1) is not (>= 0 and var page))
            return;
        var (start, length) = SelectedOn(page);
        if (length > 0 && _file.Renderer.TextOf(page).LinesOf(start, length) is { Count: > 0 } lines)
            LinkWanted?.Invoke(page, [.. lines.Select(line => line.Grow(1))], null);
    }

    public void MarkSelection(NoteKind? kind)
    {
        if (!HasSelection)
            return;
        var areas = new List<(int Page, IReadOnlyList<RectD> Lines, string Text)>();
        foreach (int page in SelectedPages())
        {
            var (start, length) = SelectedOn(page);
            var text = _file.Renderer.TextOf(page);
            if (length > 0 && text.LinesOf(start, length) is { Count: > 0 } lines)
                areas.Add((page, lines, text.Text.Substring(start, Math.Min(length, text.Text.Length - start))));
        }

        ClearSelection();
        if (areas.Count == 0)
            return;
        if (kind is not { } wanted)
        {
            foreach (var (page, lines, _) in areas)
                _file.AddMarks(page, lines.Select(line => line.Grow(0.5)));
            return;
        }

        var color = Ui.ToInk(wanted == NoteKind.Highlight ? SettingsStore.Now.MarkColor : SettingsStore.Now.PenColor);
        string name = wanted switch { NoteKind.Underline => "Underline", NoteKind.StrikeOut => "Strike out", _ => "Highlight" };
        var shapes = areas.ToDictionary(area => area.Page, area => _file.Document.View.GetShape(area.Page));
        _file.Edit(name, (edit, pages) =>
        {
            foreach (var (page, lines, _) in areas)
                Notes.Mark(edit, pages[page], shapes[page], wanted, lines, color, author: SettingsStore.Now.Author);
        }, Rights.Annotate, onlyNotes: true);
    }

    // Notes

    public Note? SelectedNote => _note;

    private static bool CanMove(Note note) => note.Kind is NoteKind.Text or NoteKind.Note or NoteKind.Picture or NoteKind.Ink or NoteKind.Rectangle or NoteKind.Oval or NoteKind.Line or NoteKind.Arrow;
    private static bool CanResize(Note note) => note.Kind is NoteKind.Text or NoteKind.Picture or NoteKind.Ink or NoteKind.Rectangle or NoteKind.Oval;

    /// <summary>Whether its ends can go somewhere else.</summary>
    private static bool CanAim(Note note) => note is { Kind: NoteKind.Line or NoteKind.Arrow, Ends: not null } && Notes.HasThickness(note);

    public void SelectNote(Note? note)
    {
        if (_note == note)
            return;
        _note = note;
        _noteArea = note?.Area ?? default;
        _ends = note?.Ends ?? default;
        Redraw();
        NoteSelected?.Invoke();
    }

    public event Action? NoteSelected;

    /// <summary>What was put on a page a moment ago is selected, so it can be moved right away.</summary>
    private void SelectPlaced()
    {
        if (_justPlaced is not { } placed)
            return;
        _justPlaced = null;
        SelectNote(_file.NotesOf(placed.Page).FirstOrDefault(note => note.Reference == placed.Reference));
    }

    private Note? NoteAt(int page, PointD at)
    {
        var notes = _file.NotesOf(page);
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            var note = notes[i];
            if (note.Lines.Count > 0 ? note.Lines.Any(line => line.Contains(at)) : note.Area.Grow(2).Contains(at))
                return note;
        }

        return null;
    }

    /// <summary>Changes how a note looks. It stays selected, so the next change goes to the same one.</summary>
    /// <returns>False when nobody knows how, and null when the file may not be changed.</returns>
    public bool? ChangeLook(Note note, string name, Func<PdfFile.Edit, PdfRef, PageShape, bool> change)
    {
        var shape = _file.Document.View.GetShape(note.Page);
        bool isDone = false;
        _justPlaced = (note.Page, note.Reference);
        return _file.Edit(name, (edit, pages) => isDone = change(edit, pages[note.Page], shape), Rights.Annotate, onlyNotes: true) ? isDone : null;
    }

    /// <summary>A note is about to be gone.</summary>
    public event Action<Note>? NoteDeleted;

    public void DeleteNote()
    {
        if (_note is not { } note)
            return;
        SelectNote(null);
        NoteDeleted?.Invoke(note);
        _file.Edit("Delete note", (edit, pages) => Notes.Delete(edit, pages[note.Page], note.Reference), Rights.Annotate, onlyNotes: true);
    }

    private int CornerAt(Point p)
    {
        if (_note is not { } note)
            return -1;
        if (CanAim(note))
            return Array.FindIndex(EndsOnScreen(note.Page), end => (end - p).Length <= HandleSize);
        if (!CanResize(note))
            return -1;
        return CornerOf(note.Page, _noteArea, p);
    }

    // What happens on the pages

    private void Pressed(MouseButtonEventArgs e, Point p)
    {
        if (_sizes.Length == 0)
            return;
        EndTyping();
        StopGliding();
        _surface.Focus();
        LookForNote(null);
        _pressedAt = p;
        _hasMoved = false;
        _pressedLink = null;
        e.Handled = true;
        var (page, at) = PageAt(p);
        if (e.ChangedButton == MouseButton.Right)
        {
            if (_drag != Drag.None)
                return;
            var there = _tool is Tool.Select or Tool.Hand && IsOnPage(page, at) ? NoteAt(page, at) : null;
            if (there is not null)
                SelectNote(there);
            MenuWanted?.Invoke(page, at, there);
            return;
        }

        if (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Left && (_tool == Tool.Hand || Keyboard.IsKeyDown(Key.Space)))
        {
            Begin(Drag.Pan);
            _panFrom = p;
            _surface.Cursor = Cursors.SizeAll;
            return;
        }

        if (e.ChangedButton == MouseButton.XButton1)
            GoBack();
        else if (e.ChangedButton == MouseButton.XButton2)
            GoForward();
        if (e.ChangedButton != MouseButton.Left)
            return;
        _dragPage = page;
        (_from, _to) = (at, at);
        AtField = null;
        switch (_tool)
        {
            case Tool.Select:
                PressedToSelect(page, at, p, e.ClickCount);
                break;
            case Tool.Highlight or Tool.Underline or Tool.StrikeOut:
                BeginSelecting(page, at, Drag.MarkText, e.ClickCount);
                break;
            case Tool.Pen:
                if (_strokes.Count > 0 && _strokePage != page)
                    FinishStrokes();
                _strokePage = page;
                _finishStrokes?.Stop();
                _stroke.Clear();
                _stroke.Add(Inside(page, at));
                Begin(Drag.Pen);
                Redraw();
                break;
            case Tool.Rectangle or Tool.Oval or Tool.Line or Tool.Arrow:
                Begin(Drag.Box);
                break;
            case Tool.BlackOut:
                if (_file.MarksOf(page).LastOrDefault(mark => mark.Contains(at)) is { IsEmpty: false } mark)
                    _file.RemoveMark(page, mark);
                else
                    Begin(Drag.Box);
                break;
            case Tool.Edit or Tool.Field:
                PressedToEdit(page, at, p);
                break;
            case Tool.Link:
                PressedToLink(page, at);
                break;
            case Tool.Crop:
                PressedToCrop(page, at, p);
                break;
            case Tool.Snap when IsOnPage(page, at):
                Begin(Drag.Box);
                break;
            case Tool.Text when IsOnPage(page, at) && NoteAt(page, at) is { Kind: NoteKind.Text } written:
                TypeInto(written);
                break;
            case Tool.Text when IsOnPage(page, at):
                TypeAt(page, at);
                break;
            case Tool.Note when IsOnPage(page, at):
                NoteWanted?.Invoke(page, at, null);
                break;
            case Tool.Place when _placing is { } placing && IsOnPage(page, at):
                PutDown(page, at, placing);
                break;
        }
    }

    private void Begin(Drag drag)
    {
        _drag = drag;
        if (drag is not (Drag.Pan or Drag.SelectText))
            _file.KeepAsItIs();
        _surface.CaptureMouse();
        if (drag is Drag.SelectText or Drag.MarkText or Drag.Box or Drag.MoveNote or Drag.MovePiece)
            _autoScroll.Start();
    }

    private PointD Inside(int page, PointD at) => new(Math.Clamp(at.X, 0, _sizes[page].Width), Math.Clamp(at.Y, 0, _sizes[page].Height));

    private void PressedToSelect(int page, PointD at, Point p, int clicks)
    {
        if (CornerAt(p) is >= 0 and var corner)
        {
            _corner = corner;
            Begin(_note is { } held && CanAim(held) ? Drag.AimNote : Drag.ResizeNote);
            return;
        }

        if (IsOnPage(page, at))
        {
            var note = NoteAt(page, at);
            if (note is not null && note.Kind != NoteKind.Highlight && note.Kind != NoteKind.Underline && note.Kind != NoteKind.StrikeOut)
            {
                SelectNote(note);
                ClearSelection();
                if (clicks == 2 && note.Kind == NoteKind.Text)
                    TypeInto(note);
                else if (note.Kind == NoteKind.Note)
                {
                    if (CanMove(note))
                        Begin(Drag.MoveNote);
                    _opensNote = clicks == 1;
                }
                else if (CanMove(note))
                    Begin(Drag.MoveNote);
                return;
            }

            if (FieldAt(page, at) is { } field)
            {
                SelectNote(null);
                Use(field, at);
                return;
            }

            _pressedLink = _file.Document.View.GetLinks(page).LastOrDefault(link => link.Area.Contains(at));
        }

        SelectNote(null);
        BeginSelecting(page, at, Drag.SelectText, clicks);
    }

    private bool _opensNote;

    private void BeginSelecting(int page, PointD at, Drag drag, int clicks)
    {
        OfferSelection(false);
        var text = _file.Renderer.TextOf(page);
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && _selectFrom is not null && clicks == 1)
            _selectTo = (page, text.PlaceAt(at) ?? 0);
        else if (clicks >= 2 && text.At(at, 12) is { } letter)
        {
            var (start, length) = clicks == 2 ? text.WordAt(letter) : LineAt(text, letter);
            (_selectFrom, _selectTo) = ((page, start), (page, start + length));
        }
        else
        {
            int place = text.PlaceAt(at) ?? 0;
            (_selectFrom, _selectTo) = ((page, place), (page, place));
        }

        Begin(drag);
        Redraw();
    }

    private static (int Start, int Length) LineAt(PageText text, int letter)
    {
        int start = letter > 0 ? text.Text.LastIndexOf('\n', letter - 1) + 1 : 0;
        int end = text.Text.IndexOf('\n', letter);
        return (start, (end < 0 ? text.Text.Length : end) - start);
    }

    private void PointerMoved(Point p)
    {
        _pointer = p;
        LookForNote(p);
        if (_drag == Drag.None)
        {
            ShowCursor();
            if (_tool is Tool.Place or Tool.Edit)
                Redraw();
            return;
        }

        if ((p - _pressedAt).Length > 3)
            _hasMoved = true;
        switch (_drag)
        {
            case Drag.Pan:
                ScrollBy(_panFrom.X - p.X, _panFrom.Y - p.Y);
                _panFrom = p;
                break;
            case Drag.SelectText or Drag.MarkText when _hasMoved:
                var (page, at) = PageAt(p);
                if (_file.Renderer.TextOf(page).PlaceAt(at) is { } place)
                    _selectTo = (page, place);
                Redraw();
                break;
            case Drag.Pen:
                var next = Inside(_dragPage, On(_dragPage, p));
                var last = _stroke[^1];
                if (Math.Abs(next.X - last.X) + Math.Abs(next.Y - last.Y) > 0.6 / _scale)
                    _stroke.Add(next);
                Redraw();
                break;
            case Drag.Box:
                _to = Inside(_dragPage, On(_dragPage, p));
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    _to = Straight(_from, _to, _tool is Tool.Line or Tool.Arrow);
                Redraw();
                break;
            case Drag.MoveNote when _hasMoved && _note is { } note:
                _opensNote = false;
                var now = On(note.Page, p);
                var (width, height) = _sizes[note.Page];
                double x = Math.Clamp(now.X - _from.X, -note.Area.Left, Math.Max(-note.Area.Left, width - note.Area.Right));
                double y = Math.Clamp(now.Y - _from.Y, -note.Area.Top, Math.Max(-note.Area.Top, height - note.Area.Bottom));
                _noteArea = new RectD(note.Area.Left + x, note.Area.Top + y, note.Area.Right + x, note.Area.Bottom + y);
                Redraw();
                break;
            case Drag.MovePiece or Drag.ResizePiece when Chosen is { } piece:
                MovePiece(piece, p);
                break;
            case Drag.MoveCrop or Drag.ResizeCrop:
                MoveCrop(p);
                break;
            case Drag.AimNote when _note is { } note:
                var end = Inside(note.Page, On(note.Page, p));
                var other = _corner == 0 ? _ends.To : _ends.From;
                if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    end = Straight(other, end, isLine: true);
                _ends = _corner == 0 ? (end, other) : (other, end);
                Redraw();
                break;
            case Drag.ResizeNote when _note is { } note:
                _noteArea = Resized(note.Area, note.Kind is NoteKind.Picture or NoteKind.Ink or NoteKind.Text, Inside(note.Page, On(note.Page, p)));
                Redraw();
                break;
        }
    }

    // What a note says, for whoever rests on it with the mouse

    private System.Windows.Threading.DispatcherTimer? _rest;
    private Note? _under;

    /// <summary>The note that the mouse rests on, and where the mouse is. Null when it left.</summary>
    public event Action<Note?, Point>? NoteTold;

    private PageLink? _underLink;

    /// <summary>Somebody waits over a link, and wants to know where it leads.</summary>
    public event Action<PageLink, Point>? LinkTold;

    private double _toldAt;

    private void StopTelling()
    {
        (_under, _underLink) = (null, null);
        _rest?.Stop();
        NoteTold?.Invoke(null, default);
    }

    private void LookForNote(Point? p)
    {
        Note? under = null;
        PageLink? link = null;
        if (p is { } at && _drag == Drag.None && _typing is null && _tool is Tool.Select or Tool.Hand && _sizes.Length > 0 && PageAt(at) is var (page, on) && IsOnPage(page, on))
        {
            _file.AskForNotes(page, () => LookForNote(_pointer));
            if (_file.NotesIfRead(page) is not null && NoteAt(page, on) is { Kind: not NoteKind.Text, Text.Length: > 0 } note)
                under = note;
            else
                link = LinksOf(page).LastOrDefault(one => one.Area.Contains(on));
        }

        if (under?.Reference == _under?.Reference && under?.Page == _under?.Page && link == _underLink)
            return;
        (_under, _underLink) = (under, link);
        NoteTold?.Invoke(null, default);
        _rest?.Stop();
        if (under is null && link is null)
            return;
        if (_rest is null)
        {
            _rest = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _rest.Tick += (_, _) =>
            {
                _rest.Stop();
                if (_under is { } told && _pointer is { } now && _drag == Drag.None)
                    NoteTold?.Invoke(told, now);
                else if (_underLink is { } leads && _pointer is { } here && _drag == Drag.None)
                    LinkTold?.Invoke(leads, here);
            };
        }

        _rest.Start();
    }

    private PointD On(int page, Point p)
    {
        var place = PlaceInView(page);
        return new PointD((p.X - place.X) / _scale, (p.Y - place.Y) / _scale);
    }

    /// <summary>With Shift: a square, a circle, or a line that is level, upright or halfway between.</summary>
    private static PointD Straight(PointD from, PointD to, bool isLine)
    {
        double x = to.X - from.X, y = to.Y - from.Y;
        if (isLine)
        {
            double angle = Math.Round(Math.Atan2(y, x) / (Math.PI / 4)) * Math.PI / 4, length = Math.Sqrt(x * x + y * y);
            return new PointD(from.X + Math.Cos(angle) * length, from.Y + Math.Sin(angle) * length);
        }

        double side = Math.Max(Math.Abs(x), Math.Abs(y));
        return new PointD(from.X + Math.CopySign(side, x), from.Y + Math.CopySign(side, y));
    }

    private RectD Resized(RectD a, bool keepsRatio, PointD to)
    {
        const double least = 8;
        // The corner across from it stays where it is.
        bool left = _corner is 0 or 3, top = _corner is 0 or 1;
        double x = left ? a.Right : a.Left, y = top ? a.Bottom : a.Top;
        double width = Math.Max(least, left ? x - to.X : to.X - x), height = Math.Max(least, top ? y - to.Y : to.Y - y);
        if (keepsRatio)
        {
            double ratio = a.Height / Math.Max(0.01, a.Width);
            width = Math.Max(least, Math.Max(width, height / Math.Max(0.01, ratio)));
            height = width * ratio;
        }

        return new RectD(left ? x - width : x, top ? y - height : y, left ? x : x + width, top ? y : y + height);
    }

    private void Released(MouseButtonEventArgs e, Point p)
    {
        e.Handled = true;
        var drag = _drag;
        _drag = Drag.None;
        _autoScroll.Stop();
        _surface.ReleaseMouseCapture();
        switch (drag)
        {
            case Drag.SelectText when !_hasMoved && e.ClickCount <= 1 && !HasSelection:
                ClearSelection();
                if (_pressedLink is { } link)
                    Follow(link);
                else if (PageAt(p) is var (page, at) && IsOnPage(page, at))
                    SelectNote(NoteAt(page, at));
                break;
            case Drag.SelectText when HasSelection:
                OfferSelection(true);
                break;
            case Drag.MarkText:
                MarkSelection(_tool switch { Tool.Underline => NoteKind.Underline, Tool.StrikeOut => NoteKind.StrikeOut, _ => NoteKind.Highlight });
                break;
            case Drag.Pen:
                _strokes.Add([.. _stroke]);
                _stroke.Clear();
                FinishStrokesSoon();
                break;
            case Drag.Box:
                PutShape();
                break;
            case Drag.MovePiece or Drag.ResizePiece when Chosen is { } piece:
                PutPiece(piece, _pieceArea);
                break;
            case Drag.MoveCrop or Drag.ResizeCrop:
                ChoiceChanged?.Invoke();
                break;
            case Drag.MoveNote or Drag.ResizeNote when _note is { } note && _noteArea != note.Area:
                var area = _noteArea;
                var shape = _file.Document.View.GetShape(note.Page);
                _justPlaced = (note.Page, note.Reference);
                if (!_file.Edit(drag == Drag.MoveNote ? "Move" : "Change size", (edit, pages) =>
                {
                    // Text gets other letters, and a frame keeps its line. Everything else is a picture that grows.
                    if (drag == Drag.ResizeNote && note is { Kind: NoteKind.Text, IsOurs: true })
                        Notes.SetSize(edit, pages[note.Page], shape, note, new PointD(area.Left, area.Top), Math.Clamp(Math.Round(note.Size * area.Width / Math.Max(1, note.Area.Width), 1), 4, 144));
                    else if (drag != Drag.ResizeNote || note.Kind is not (NoteKind.Rectangle or NoteKind.Oval) || !Notes.Reshape(edit, pages[note.Page], shape, note, area, note.Size))
                        Notes.Place(edit, note.Reference, shape, area);
                }, Rights.Annotate, onlyNotes: true))
                    _noteArea = note.Area;
                break;
            case Drag.AimNote when _note is { Ends: { } before } note && _ends != before && Math.Abs(_ends.From.X - _ends.To.X) + Math.Abs(_ends.From.Y - _ends.To.Y) > 2:
                var (from, to) = _ends;
                var onPage = _file.Document.View.GetShape(note.Page);
                _justPlaced = (note.Page, note.Reference);
                if (!_file.Edit("Move", (edit, pages) => Notes.Aim(edit, pages[note.Page], onPage, note, from, to), Rights.Annotate, onlyNotes: true))
                    _ends = before;
                break;
            case Drag.AimNote when _note is { Ends: { } before }:
                _ends = before;
                break;
            case Drag.MoveNote when _opensNote && _note is { } note:
                NoteWanted?.Invoke(note.Page, new PointD(note.Area.Left, note.Area.Top), note);
                break;
        }

        _opensNote = false;
        ShowCursor();
        Redraw();
    }

    public event Action<PageLink>? LinkFollowed;
    private void Follow(PageLink link) => LinkFollowed?.Invoke(link);

    private void PointerLeft()
    {
        _pointer = null;
        LookForNote(null);
        if (_tool is Tool.Place or Tool.Edit)
            Redraw();
    }

    private void LostPointer()
    {
        if (_drag == Drag.None)
            return;
        // Something else took it, like another window. Nothing is changed then.
        _drag = Drag.None;
        _autoScroll.Stop();
        _stroke.Clear();
        if (_note is { } note)
            (_noteArea, _ends) = (note.Area, note.Ends ?? default);
        if (Chosen is { } piece)
            _pieceArea = piece.Area;
        Redraw();
    }

    private void ScrollWhileDragging()
    {
        if (_pointer is not { } p || !_hasMoved)
            return;
        double Off(double at, double end) => at < 0 ? at : at > end ? at - end : 0;
        double x = Off(p.X, _scroller.ViewportWidth), y = Off(p.Y, _scroller.ViewportHeight);
        if (x == 0 && y == 0)
            return;
        ScrollBy(Math.Clamp(x / 3, -40, 40), Math.Clamp(y / 3, -40, 40));
        PointerMoved(p);
    }

    // Drawing

    private int _strokePage;
    private System.Windows.Threading.DispatcherTimer? _finishStrokes;

    /// <summary>Letters have several strokes. What is drawn without a pause belongs together.</summary>
    private void FinishStrokesSoon()
    {
        if (_finishStrokes is null)
        {
            _finishStrokes = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            _finishStrokes.Tick += (_, _) => FinishStrokes();
        }

        _finishStrokes.Stop();
        _finishStrokes.Start();
    }

    public void FinishStrokes()
    {
        _finishStrokes?.Stop();
        if (_strokes.Count == 0)
            return;
        List<IReadOnlyList<PointD>> strokes = [.. _strokes];
        int page = _strokePage;
        _strokes.Clear();
        var shape = _file.Document.View.GetShape(page);
        var now = SettingsStore.Now;
        _file.Edit("Draw", (edit, pages) => Notes.Draw(edit, pages[page], shape, strokes, Ui.ToInk(now.PenColor), now.PenWidth, author: now.Author), Rights.Annotate, onlyNotes: true);
    }

    /// <summary>What someone draws around. Whoever goes along a line, as with a marker, means its letters.</summary>
    private IReadOnlyList<RectD> AreasToBlackOut()
    {
        var area = RectD.Around(_from, _to);
        var text = _file.Renderer.TextOf(_dragPage);
        if (area.Width > 2 && text.At(_from, 2) is { } letter && area.Height < text.Areas[letter].Height * 0.7
            && text.PlaceAt(_from) is { } one && text.PlaceAt(_to) is { } other && one != other
            && text.LinesOf(Math.Min(one, other), Math.Abs(one - other)) is [var line])
            return text.Cover(line);
        return area.Width > 2 && area.Height > 2 ? text.Cover(area) : [];
    }

    private void PutShape()
    {
        var area = RectD.Around(_from, _to);
        int page = _dragPage;
        if (_tool == Tool.BlackOut)
        {
            if (AreasToBlackOut() is { Count: > 0 } areas)
                _file.AddMarks(page, areas);
            else
                Redraw();
            return;
        }

        if (_tool == Tool.Field)
        {
            // Whoever has one in hand and clicks beside it wants to let go of it.
            if (_letsGo && area.Width < 6 && area.Height < 6)
                Redraw();
            else
                MakeField(page, area);
            return;
        }

        if (_tool is Tool.Link or Tool.Crop or Tool.Snap)
        {
            Redraw();
            if (area.Width < 4 || area.Height < 4)
                return;
            if (_tool == Tool.Link)
                LinkWanted?.Invoke(page, [area], null);
            else if (_tool == Tool.Snap)
                SnapWanted?.Invoke(page, area);
            else if (area is { Width: >= 10, Height: >= 10 })
                CropArea = (page, area);
            return;
        }

        if (Math.Max(area.Width, area.Height) < 3)
            return;
        var kind = _tool switch { Tool.Oval => NoteKind.Oval, Tool.Line => NoteKind.Line, Tool.Arrow => NoteKind.Arrow, _ => NoteKind.Rectangle };
        string name = _tool switch { Tool.Oval => "Oval", Tool.Line => "Line", Tool.Arrow => "Arrow", _ => "Rectangle" };
        var shape = _file.Document.View.GetShape(page);
        var (from, to, now) = (_from, _to, SettingsStore.Now);
        _file.Edit(name, (edit, pages) => Notes.Shape(edit, pages[page], shape, kind, from, to, Ui.ToInk(now.PenColor), now.PenWidth, now.Author, now.FillsShapes), Rights.Annotate, onlyNotes: true);
    }

    /// <summary>Someone drew around what should be copied as a picture.</summary>
    public event Action<int, RectD>? SnapWanted;

    private void PutDown(int page, PointD at, Placeable what)
    {
        var area = AreaForPlacing(page, at, what);
        var shape = _file.Document.View.GetShape(page);
        PdfRef reference = default!;
        if (_file.Edit(what.Name, (edit, pages) => _justPlaced = (page, reference = what.Put(edit, pages[page], shape, area)), Rights.Annotate, onlyNotes: true))
            Tool = Tool.Select;
        SelectNote(_file.NotesOf(page).FirstOrDefault(note => note.Reference == reference));
    }

    // Keys and the wheel

    private void Wheeled(MouseWheelEventArgs e, Point p)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            e.Handled = true;
            SetZoom(Math.Clamp(Percent * Math.Pow(1.15, e.Delta / 120d), SmallestZoom, LargestZoom), p);
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && _scroller.ScrollableWidth > 0)
        {
            e.Handled = true;
            Glide(-e.Delta / 120d * 60, 0);
        }
        else if (_scroller.ScrollableHeight > 0)
        {
            e.Handled = true;
            int lines = SystemParameters.WheelScrollLines;
            double by = -e.Delta / 120d * (lines < 0 ? _scroller.ViewportHeight * 0.9 : lines * 33);
            // The fingers on a touchpad already move it bit by bit.
            if (e.Delta % 120 == 0)
                Glide(0, by);
            else
                ScrollBy(0, by);
        }
    }

    // Gliding: the eye follows the lines, instead of looking for them again after every jump.

    private Vector? _glideTo;
    private TimeSpan _glidedAt;

    private void Glide(double x, double y)
    {
        var from = _glideTo ?? new Vector(_scroller.HorizontalOffset, _scroller.VerticalOffset);
        var to = new Vector(Math.Clamp(from.X + x, 0, Math.Max(0, _scroller.ScrollableWidth)), Math.Clamp(from.Y + y, 0, Math.Max(0, _scroller.ScrollableHeight)));
        if (Motion.Disabled)
        {
            ScrollBy(x, y);
            return;
        }

        if (_glideTo is null)
        {
            _glidedAt = TimeSpan.Zero;
            CompositionTarget.Rendering += GlideOn;
        }

        _glideTo = to;
    }

    private void GlideOn(object? sender, EventArgs e)
    {
        if (_glideTo is not { } to)
        {
            StopGliding();
            return;
        }

        var now = ((RenderingEventArgs)e).RenderingTime;
        double passed = _glidedAt == TimeSpan.Zero ? 16 : (now - _glidedAt).TotalMilliseconds;
        if (passed <= 0)
            return;
        _glidedAt = now;
        double part = 1 - Math.Exp(-Math.Min(passed, 60) / 42);
        var left = to - new Vector(_scroller.HorizontalOffset, _scroller.VerticalOffset);
        bool isThere = Math.Abs(left.X) < 1 && Math.Abs(left.Y) < 1;
        if (isThere)
            StopGliding();
        var step = isThere ? left : left * part;
        if (step.X != 0)
            _scroller.ScrollToHorizontalOffset(_scroller.HorizontalOffset + step.X);
        if (step.Y != 0)
            _scroller.ScrollToVerticalOffset(_scroller.VerticalOffset + step.Y);
    }

    private void StopGliding()
    {
        if (_glideTo is null)
            return;
        _glideTo = null;
        CompositionTarget.Rendering -= GlideOn;
    }

    /// <summary>A key that was pressed while something else in the window had the keyboard.</summary>
    public void Hear(KeyEventArgs e)
    {
        _surface.Focus();
        KeyPressed(e);
    }

    private void KeyPressed(KeyEventArgs e)
    {
        if (e.Handled || _drag != Drag.None && e.Key != Key.Escape)
            return;
        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        double screen = Math.Max(40, _scroller.ViewportHeight - 48);
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Tab when !control && AtField is { } from:
                NextField(from, shift ? -1 : 1);
                break;
            case Key.Tab when !control && EnterForm(shift ? -1 : 1):
                break;
            case Key.Space or Key.Enter when AtFieldNow is { } field:
                Use(field, null);
                break;
            case Key.Down when AtFieldNow is { Kind: FieldKind.Combo or FieldKind.List } list:
                Use(list, null);
                break;
            case Key.Escape when AtField is not null:
                AtField = null;
                _leavesForm = true;
                break;
            case Key.Escape when _note is not null:
                SelectNote(null);
                break;
            case Key.Escape when Chosen is not null:
                Choose(null);
                break;
            case Key.Escape when _crop is not null:
                CropArea = null;
                break;
            case Key.Escape when HasSelection:
                ClearSelection();
                break;
            case Key.Escape when _tool != Tool.Select:
                Tool = Tool.Select;
                break;
            case Key.Delete or Key.Back when _note is not null:
                DeleteNote();
                break;
            case Key.Delete or Key.Back when Chosen is not null:
                DeletePiece();
                break;
            case Key.Enter when _crop is not null:
                CropWanted?.Invoke();
                break;
            case Key.Up or Key.Down or Key.Left or Key.Right when Chosen is { } piece && !control:
                NudgePiece(piece, e.Key, shift ? 10 : 1);
                break;
            case Key.Enter when _note is { Kind: NoteKind.Text } note:
                TypeInto(note);
                break;
            case Key.Enter when _note is { } note:
                NoteWanted?.Invoke(note.Page, new PointD(note.Area.Left, note.Area.Top), note);
                break;
            case Key.Up or Key.Down or Key.Left or Key.Right when _note is { } note && CanMove(note) && !control:
                Nudge(note, e.Key, shift ? 10 : 1);
                break;
            case Key.A when control:
                SelectAll();
                break;
            case Key.C or Key.Insert when control && Chosen is { What: FieldPlace }:
                CopyField();
                break;
            case Key.V when control && HasCopiedField:
                // In another file, the tool for fields may not be on yet. With it, the new one can be seen and moved.
                Tool = Tool.Field;
                PasteField();
                break;
            case Key.C or Key.Insert when control && HasSelection:
                _ = CopyAsync();
                break;
            case Key.Home when control || !shift:
                GoTo(0);
                break;
            case Key.End when control || !shift:
                StopGliding();
                _scroller.ScrollToVerticalOffset(Math.Max(0, _extentHeight - _scroller.ViewportHeight));
                break;
            case Key.PageDown or Key.Space when !shift && !control:
                Turn(1, screen);
                break;
            case Key.PageUp or Key.Space when !control:
                Turn(-1, screen);
                break;
            case Key.Down when !control:
                Glide(0, 60);
                break;
            case Key.Up when !control:
                Glide(0, -60);
                break;
            case Key.Right when !control && _scroller.ScrollableWidth > 0:
                Glide(60, 0);
                break;
            case Key.Left when !control && _scroller.ScrollableWidth > 0:
                Glide(-60, 0);
                break;
            case Key.Right when !control:
                GoToRow(1);
                break;
            case Key.Left when !control:
                GoToRow(-1);
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    /// <summary>A whole page when all of it is in the window, otherwise one screen.</summary>
    private void Turn(int by, double screen)
    {
        if (_zoom == FitPage)
            GoToRow(by);
        else
            ScrollBy(0, by * screen);
    }

    public void GoToRow(int by)
    {
        if (_rows.Length > 0)
            GoTo(_rows[Math.Clamp(_rowOf[_current] + by, 0, _rows.Length - 1)].First);
    }

    private void Nudge(Note note, Key key, double by)
    {
        var (x, y) = key switch { Key.Up => (0d, -by), Key.Down => (0d, by), Key.Left => (-by, 0d), _ => (by, 0d) };
        var area = new RectD(note.Area.Left + x, note.Area.Top + y, note.Area.Right + x, note.Area.Bottom + y);
        var shape = _file.Document.View.GetShape(note.Page);
        _justPlaced = (note.Page, note.Reference);
        _file.Edit("Move", (edit, _) => Notes.Place(edit, note.Reference, shape, area), Rights.Annotate, onlyNotes: true);
    }

    /// <summary>It is in the way while pages are shown to others.</summary>
    public bool IsPointerHidden
    {
        get => _isPointerHidden;
        set
        {
            _isPointerHidden = value;
            ShowCursor();
        }
    }

    private bool _isPointerHidden;

    private void ShowCursor()
    {
        _surface.Cursor = IsPointerHidden ? Cursors.None : Wanted();

        Cursor Wanted()
        {
            if (_tool == Tool.Hand)
                return Cursors.Hand;
            if (_tool is Tool.Pen or Tool.Rectangle or Tool.Oval or Tool.Line or Tool.Arrow or Tool.BlackOut or Tool.Note or Tool.Snap)
                return Cursors.Cross;
            if (_tool is Tool.Text or Tool.Highlight or Tool.Underline or Tool.StrikeOut)
                return Cursors.IBeam;
            if (_tool == Tool.Place)
                return Cursors.SizeAll;
            if (_pointer is not { } p || _sizes.Length == 0)
                return Cursors.Arrow;
            if (_tool is Tool.Edit or Tool.Field or Tool.Link or Tool.Crop)
            {
                var (over, on) = PageAt(p);
                int held = Chosen is { } piece ? CornerOf(piece.Page, _pieceArea, p) : _crop is { } crop ? CornerOf(crop.Page, crop.Area, p) : -1;
                if (held >= 0)
                    return held is 0 or 2 ? Cursors.SizeNWSE : Cursors.SizeNESW;
                if (!IsOnPage(over, on))
                    return Cursors.Arrow;
                if (_tool == Tool.Edit)
                    return OwnAt(over, on) is { } own ? own.Kind == NoteKind.Text ? Cursors.IBeam : Cursors.SizeAll : LineToChange(over, on) is { } line ? line.Problem == TextProblem.None ? Cursors.IBeam : Cursors.Arrow : PieceAt(over, on) is not null ? Cursors.SizeAll : Cursors.Arrow;
                if (_tool == Tool.Link)
                    return LinksOf(over).Any(link => link.Area.Contains(on)) ? Cursors.Hand : Cursors.Cross;
                return PieceAt(over, on) is not null || _crop is { } shown && shown.Page == over && shown.Area.Contains(on) ? Cursors.SizeAll : Cursors.Cross;
            }


            if (CornerAt(p) is >= 0 and var corner)
                return CanAim(_note!) ? Cursors.Cross : corner is 0 or 2 ? Cursors.SizeNWSE : Cursors.SizeNESW;
            var (page, at) = PageAt(p);
            if (!IsOnPage(page, at))
                return Cursors.Arrow;
            if (_file.NotesIfRead(page) is { } notes && notes.LastOrDefault(note => note.Lines.Count == 0 && note.Area.Contains(at)) is { } note)
                return CanMove(note) ? Cursors.SizeAll : Cursors.Hand;
            if (FieldAt(page, at) is { } field)
                return field.Kind == FieldKind.Text ? Cursors.IBeam : Cursors.Hand;
            if (LinksOf(page).Any(link => link.Area.Contains(at)))
                return Cursors.Hand;
            return _file.Renderer.TextIfRead(page)?.At(at, 4) is not null ? Cursors.IBeam : Cursors.Arrow;
        }
    }

    private (int Page, int Version, IReadOnlyList<PageLink> Links) _links = (-1, -1, []);

    private IReadOnlyList<PageLink> LinksOf(int page)
    {
        if (_links.Page != page || _links.Version != _file.Renderer.Version)
            _links = (page, _file.Renderer.Version, _file.Document.View.GetLinks(page));
        return _links.Links;
    }
}
