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
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace OddPdfs.UI;

/// <summary>What a new field of a form is for.</summary>
internal enum FieldType { Text, LongText, CheckBox, Dropdown }

/// <summary>Changes what is on the pages already: their text and pictures, the fields of a form, links, and what is shown of a page.</summary>
internal sealed partial class Reader
{
    // The lines and pictures of a page take a moment to find, so they are found once, and not while the mouse moves.

    private sealed record Editable(IReadOnlyList<TextLine> Lines, IReadOnlyList<PagePicture> Pictures);

    private readonly Dictionary<int, Editable> _editable = [];
    private readonly HashSet<int> _isFinding = [];
    private int _editableVersion = -1;

    private Editable? EditableOf(int page)
    {
        int version = _file.Renderer.Version;
        if (_editableVersion != version)
        {
            _editable.Clear();
            _isFinding.Clear();
            _editableVersion = version;
        }

        if (_editable.TryGetValue(page, out var known))
            return known;
        if (!_isFinding.Add(page))
            return null;
        var document = _file.Document;
        _ = Task.Run(() =>
        {
            var found = new Editable([], []);
            try
            {
                found = new Editable(document.GetTextLines(page), PagePictures.List(document.File, document.PageList[page], document.View.GetShape(page)));
            }
            catch (Exception ex) when (ex is PdfFormatException or ObjectDisposedException or IOException or ArgumentException)
            {
                AppDiagnostics.LogWarning("lines", ex.Message);
            }

            Dispatcher.BeginInvoke(() =>
            {
                if (_editableVersion != version)
                    return;
                _editable[page] = found;
                if (_wantsLine is { } wanted && wanted.Page == page)
                    OpenWanted(wanted.At);
                GoOnWhenKnown(page);
                ShowCursor();
                Redraw();
            });
        });
        return null;
    }

    /// <summary>A line that somebody wants to change as soon as the lines of its page are known.</summary>
    private (int Page, PointD At, string Words)? _wantsLine;

    /// <summary>Opens the first line of what is selected for changing. The Edit tool is chosen then.</summary>
    public void ChangeSelection()
    {
        if (EndsOfSelection is not { First: var (page, area) })
            return;
        string words = SelectedText;
        ClearSelection();
        Tool = Tool.Edit;
        _wantsLine = (page, area.Middle, words);
        if (EditableOf(page) is not null)
            OpenWanted(area.Middle);
    }

    private void OpenWanted(PointD at)
    {
        var (page, _, words) = _wantsLine!.Value;
        _wantsLine = null;
        // The caret goes to the words that were selected, wherever the mouse is now.
        if (_tool == Tool.Edit && _typing is null && LineToChange(page, at) is { } line)
        {
            (int, int)? chosen = null;
            if (line.Problem == TextProblem.None)
            {
                var (letter, isAfter) = line.LetterAt(at, _file.Document.View.GetShape(page));
                int place = letter + (isAfter ? 1 : 0);
                // What was selected in this line stays selected, so that typing replaces it.
                words = words.Split('\n')[0].Trim();
                int start = words.Length == 0 ? -1 : Enumerable.Range(0, line.Text.Length).Where(i => string.CompareOrdinal(line.Text, i, words, 0, words.Length) == 0).DefaultIfEmpty(-1).MinBy(i => Math.Abs(i - letter));
                chosen = start >= 0 ? (start, words.Length) : (place, 0);
            }

            ChangeLine(page, line, chosen: chosen);
        }
    }

    /// <summary>Whether what can be changed on a page is known. For tests.</summary>
    internal bool KnowsLinesOf(int page) => EditableOf(page) is not null;

    private TextLine? LineToChange(int page, PointD at)
    {
        var lines = EditableOf(page)?.Lines.Where(line => line.Problem != TextProblem.Hidden).ToList() ?? [];
        // Whoever wants to go on writing clicks behind the last letter, and rarely right on it.
        return lines.LastOrDefault(line => line.Area.Grow(1).Contains(at))
            ?? (PieceAt(page, at) is null ? lines.Where(line => new RectD(line.Area.Left - Beside(line) / 2, line.Area.Top, line.Area.Right + Beside(line), line.Area.Bottom).Contains(at)).MinBy(line => Math.Min(Math.Abs(at.X - line.Area.Right), Math.Abs(at.X - line.Area.Left))) : null);

        static double Beside(TextLine line) => Math.Clamp(line.UsualSize, 6, 24);
    }

    /// <param name="typed">What was typed before, when it could not be put there.</param>
    /// <param name="chosen">Which of its letters are chosen then, and otherwise it is the place under the mouse.</param>
    private void ChangeLine(int page, TextLine line, string? typed = null, (int Start, int Length)? chosen = null)
    {
        if (line.Problem != TextProblem.None)
        {
            _file.Say(OpenFile.Explain(line.Problem, ""));
            return;
        }

        if (typed is not null && (_typing is not null || !_file.IsHere(page, line)) || !_file.MayStart(Rights.Change))
            return;
        double size = Math.Max(4, line.UsualSize);
        var look = _file.Document.View.LookOf(page, line.Area);
        Open(new Typing(new System.Windows.Controls.TextBox { TextWrapping = TextWrapping.Wrap }, page, new RectD(line.Area.Left - 2, line.Area.Top - 1, line.Area.Right + 6, line.Area.Bottom + 1), null, null, line), typed ?? line.Text, size, Of(look.Color), FamilyOf(line, look), look.IsItalic, look.IsBold);
        // It looks as it will be on the page.
        var box = _typing!.Box;
        box.Background = Paint(Of(look.Paper));
        box.CaretBrush = Paint(Of(look.Color));
        static Color Of(uint color) => Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color);
        AutomationProperties.SetName(box, Ui.T("Text of this line"));
        if (chosen is { } only)
            box.Select(Math.Min(only.Start, box.Text.Length), Math.Min(only.Length, box.Text.Length - Math.Min(only.Start, box.Text.Length)));
        _paragraph = _file.Document.GetParagraph(page, line);
        EditedLine = LookOfChosen(_typing, line);
        if (line.IsMixed && !IsTurned(line))
            ShowThrough(_typing, line);

        ShowGrip();
        ChoiceChanged?.Invoke();
        Redraw();
    }

    /// <summary>Whether the words of the page are seen through the box of the open line, and not its own ones.</summary>
    private bool IsSeenThrough(Typing typing) => typing.Line is { IsMixed: true } line && !IsTurned(line) && typing.Box.Text == line.Text;

    /// <summary>
    /// A box has only one look for all its words. So until something else is typed, the words of the page are seen through
    /// it. Its own ones would stand elsewhere, and so the mouse, the caret, and what is chosen go by the page too.
    /// </summary>
    private void ShowThrough(Typing typing, TextLine line)
    {
        var box = typing.Box;
        var (paper, ink, caret, chosen, least) = (box.Background, box.Foreground, box.CaretBrush, box.SelectionBrush, box.MinWidth);
        void Show()
        {
            bool isThrough = IsSeenThrough(typing);
            var clear = Paint(Colors.Transparent);
            (box.Background, box.Foreground, box.CaretBrush, box.SelectionBrush) = isThrough ? (clear, clear, clear, clear) : (paper, ink, caret, chosen);
            // In one line, so that the End key goes to its end.
            box.TextWrapping = isThrough ? TextWrapping.NoWrap : TextWrapping.Wrap;
            box.MinWidth = isThrough ? line.Area.Width * _scale + 8 : least;
            Redraw();
        }

        int PlaceAt(System.Windows.Input.MouseEventArgs e)
        {
            var (letter, isAfter) = line.LetterAt(On(typing.Page, e.GetPosition(_surface)), _file.Document.View.GetShape(typing.Page));
            return Math.Min(box.Text.Length, letter + (isAfter ? 1 : 0));
        }

        int? from = null;
        Show();
        box.TextChanged += (_, _) => Show();
        box.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (e.Handled || !IsSeenThrough(typing))
                return;
            e.Handled = true;
            box.Focus();
            int place = PlaceAt(e);
            if (e.ClickCount == 1)
            {
                bool isMore = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
                from = isMore ? box.SelectionStart + (place < box.SelectionStart ? box.SelectionLength : 0) : place;
                box.Select(Math.Min(from.Value, place), Math.Abs(from.Value - place));
                box.CaptureMouse();
            }
            else if (e.ClickCount == 2)
            {
                var (start, length) = new PageText(box.Text, []).WordAt(line.LetterAt(On(typing.Page, e.GetPosition(_surface)), _file.Document.View.GetShape(typing.Page)).Index);
                box.Select(start, length);
            }
            else
                box.SelectAll();
            Redraw();
        };
        box.PreviewMouseMove += (_, e) =>
        {
            if (from is not { } start || !IsSeenThrough(typing))
                return;
            e.Handled = true;
            int place = PlaceAt(e);
            box.Select(Math.Min(start, place), Math.Abs(start - place));
            Redraw();
        };
        box.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (from is not null)
            {
                from = null;
                e.Handled = true;
                box.ReleaseMouseCapture();
            }

            Dispatcher.BeginInvoke(LookAgain);
        };
        box.PreviewKeyDown += (_, _) => Dispatcher.BeginInvoke(Redraw);
        box.PreviewKeyUp += (_, _) => LookAgain();
    }

    /// <summary>What the words look like that are chosen in the open line, or the whole line when none are.</summary>
    private LineLook LookOfChosen(Typing typing, TextLine line)
    {
        var (area, size) = (line.Area, line.UsualSize);
        var (text, start, length) = (typing.Box.Text, typing.Box.SelectionStart, typing.Box.SelectionLength);
        if (line.IsMixed && length > 0)
        {
            // What was typed since then moved the words that come after it.
            int same = 0;
            while (same < Math.Min(text.Length, line.Text.Length) && text[same] == line.Text[same])
                same++;
            if (start + length > same)
                start = Math.Max(0, start + line.Text.Length - text.Length);
            (area, size) = line.PartOf(start, length, _file.Document.View.GetShape(typing.Page)) ?? (area, size);
        }

        var look = _file.Document.View.LookOf(typing.Page, area);
        var (r, g, b) = ((byte)(look.Color >> 16), (byte)(look.Color >> 8), (byte)look.Color);
        // Almost black is the black that can be chosen.
        return new LineLook(Math.Max(r, Math.Max(g, b)) < 0x20 ? "#000000" : $"#{r:X2}{g:X2}{b:X2}", Math.Round(size, 1), look.IsBold, line.Family);
    }

    /// <summary>Other words were chosen in the open line, and the choices above the page show what these look like.</summary>
    private void LookAgain()
    {
        if (_typing is not { Line: { } line } typing || LookOfChosen(typing, line) is var now && now == EditedLine)
            return;
        EditedLine = now;
        ChoiceChanged?.Invoke();
    }

    /// <summary>Makes the open line or the words that are chosen in it bold, or takes that away again.</summary>
    public void SwitchBold()
    {
        if (_typing is { Line: { } line } typing)
            StyleLine(new TextStyle { IsBold = !LookOfChosen(typing, line).IsBold });
    }

    /// <summary>How the line looks that is open for changing.</summary>
    public sealed record LineLook(string Color, double Size, bool IsBold, string Family);

    public LineLook? EditedLine { get; private set; }

    private IReadOnlyList<TextLine> _paragraph = [];
    private bool _stylesParagraph, _isStyling;
    private Border? _grip;
    private Vector _shift;

    /// <summary>Whether there are other lines that belong to the one that is open.</summary>
    public bool IsInParagraph => _paragraph.Count > 1;

    /// <summary>Whether another look or another place is for the whole paragraph, and not only for the line.</summary>
    public bool StylesParagraph
    {
        get => _stylesParagraph && IsInParagraph;
        set
        {
            _stylesParagraph = value;
            Redraw();
        }
    }

    /// <summary>Gives the open line, what is chosen in it, or its paragraph another look or another place. Then the line is open again.</summary>
    public void StyleLine(TextStyle style)
    {
        if (_typing is not { Line: { } line } typing || string.IsNullOrWhiteSpace(typing.Box.Text))
            return;
        string text = typing.Box.Text;
        var (start, length) = (typing.Box.SelectionStart, typing.Box.SelectionLength);
        // Words that are chosen are meant, also when the button for the whole paragraph is still on.
        bool isAll = length == 0 || length == text.Length || style.Right != 0 || style.Down != 0, isParagraph = StylesParagraph && isAll;
        _isStyling = true;
        try
        {
            EndTyping(keep: false);
            var place = _file.StyleText(typing.Page, line, style, text == line.Text ? null : text, isParagraph, isAll ? null : (start, length));
            // After that the line is another one for the file.
            var now = place is not { } area ? line : _file.Document.GetTextLines(typing.Page).Where(other => other.Problem == TextProblem.None && (isParagraph || other.Area.Touches(area)))
                .MinBy(other => isParagraph ? Math.Abs(other.Area.Top - line.Area.Top - style.Down) + Math.Abs(other.Area.Left - line.Area.Left - style.Right) : Math.Abs(other.Area.Left - area.Left) + Math.Abs(other.Area.Top - area.Top));
            if (now is not null)
                ChangeLine(typing.Page, now, place is null ? text : null, (start, length));
        }
        finally
        {
            _isStyling = false;
        }

        if (_typing is null)
            ChoiceChanged?.Invoke();
    }

    /// <summary>The line is not open any more.</summary>
    private void LetGoOfLine()
    {
        if (EditedLine is null)
            return;
        if (_grip is not null)
            _panel.Children.Remove(_grip);
        (EditedLine, _grip, _shift) = (null, null, default);
        if (!_isStyling)
        {
            _paragraph = [];
            ChoiceChanged?.Invoke();
        }

        Redraw();
    }

    /// <summary>Something to hold beside the box, which moves the text.</summary>
    private void ShowGrip()
    {
        var icon = new IconView(Icons.Move, 14);
        var grip = _grip = new Border { Width = GripSize, Height = GripSize, CornerRadius = new CornerRadius(4), Cursor = System.Windows.Input.Cursors.SizeAll, ToolTip = Ui.T("Drag to move this text"), Child = icon };
        grip.SetResourceReference(Border.BackgroundProperty, "AccentFillColorDefaultBrush");
        icon.SetResourceReference(IconView.FillProperty, "TextOnAccentFillColorPrimaryBrush");
        AutomationProperties.SetName(grip, Ui.T("Drag to move this text"));
        Point? from = null;
        grip.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            from = e.GetPosition(_panel);
            grip.CaptureMouse();
        };
        grip.MouseMove += (_, e) =>
        {
            if (from is not { } start)
                return;
            _shift = e.GetPosition(_panel) - start;
            _panel.InvalidateArrange();
            Redraw();
        };
        grip.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            grip.ReleaseMouseCapture();
            if (from is null)
                return;
            (from, var by) = (null, _shift);
            _shift = default;
            _panel.InvalidateArrange();
            if (by.Length > 1.5)
                StyleLine(new TextStyle { Right = by.X / _scale, Down = by.Y / _scale });
        };
        _panel.Children.Add(grip);
        _panel.InvalidateMeasure();
    }

    private const double GripSize = 22;

    private Rect PlaceOfGrip(Typing typing)
    {
        var box = PlaceOfTyping(typing);
        double left = box.X - GripSize - 6;
        return new Rect(left < Scrolled.X + 2 ? box.Right + 6 : left, box.Y + (Math.Min(box.Height, typing.Area.Height * _scale) - GripSize) / 2, GripSize, GripSize);
    }

    /// <summary>The font of the file when this computer has it, and otherwise one that looks like it.</summary>
    private static string FamilyOf(TextLine line, OddPdfs.Engine.Viewing.LetterLook look)
    {
        string alike = look.IsFixed ? "Courier New, Liberation Mono, Courier" : look.HasSerifs ? "Times New Roman, Liberation Serif, Times" : "Helvetica, Arial, Liberation Sans, Segoe UI", own = line.Family;
        return own.Length > 0 && own.All(c => char.IsAsciiLetterOrDigit(c) || c == ' ') ? own + ", " + alike : alike;
    }

    // What is chosen to be moved: a picture of a page, or a field of a form

    /// <param name="What">A <see cref="PagePicture"/> or a <see cref="FieldPlace"/>.</param>
    internal sealed record Piece(int Page, RectD Area, object What);

    private RectD _pieceArea;
    private FieldType _newField;
    private PdfRef? _madeField;

    public Piece? Chosen { get; private set; }

    /// <summary>A field that was copied, and where the last one of it was put. It also goes into other files.</summary>
    private static (FieldPlace Field, int Page, RectD Last)? _copiedField;
    public static bool HasCopiedField => _copiedField is not null;

    public void CopyField()
    {
        if (Chosen is not { What: FieldPlace field } piece)
            return;
        _copiedField = (field, piece.Page, piece.Area);
        _file.Say(Ui.T("Copied. Every time you paste, another one is put below the last."));
    }

    /// <summary>Chooses the field or picture that is there.</summary>
    public bool ChooseAt(int page, PointD at)
    {
        Choose(PieceAt(page, at));
        return Chosen is not null;
    }

    /// <summary>Makes another field like the copied one, below the last one, or where somebody asked for it.</summary>
    public void PasteField((int Page, PointD At)? where = null)
    {
        if (_copiedField is not { } copied)
            return;
        var (field, page, last) = copied;
        int to = where?.Page ?? (page == _current || page >= _sizes.Length ? Math.Min(page, _sizes.Length - 1) : _current);
        var (width, height) = _sizes[to];
        double wide = Math.Min(field.Area.Width, width), high = Math.Min(field.Area.Height, height);
        // On another page the first one is at the same place.
        double left = where?.At.X ?? last.Left, top = where?.At.Y ?? (to == page ? last.Bottom + Math.Max(4, 0.4 * high) : last.Top);
        if (top + high > height)
            (left, top) = where is null && left + 2 * wide + 8 <= width ? (left + wide + 8, field.Area.Top) : (left, height - high);
        left = Math.Clamp(left, 0, width - wide);
        var area = new RectD(left, top, left + wide, top + high);
        var shape = _file.Document.View.GetShape(to);
        PdfRef? made = null;
        if (!_file.Edit("Paste field", (edit, pages) => made = Fields.Create(edit, pages[to], shape, field.Kind, area, field.Name, field.IsMultiline, field.Options.Count > 0 ? [.. field.Options.Select(option => option.Shown)] : null).Field) || made is null)
            return;
        _copiedField = (field, to, area);
        Reveal(to, area);
        ChooseField(made.Value);
    }

    /// <summary>Something else is chosen, so the line with the choices has to show others.</summary>
    public event Action? ChoiceChanged;

    /// <summary>The next field that is drawn is one of these.</summary>
    public FieldType NewField
    {
        get => _newField;
        set
        {
            _newField = value;
            Choose(null);
            ChoiceChanged?.Invoke();
        }
    }

    public void Choose(Piece? piece)
    {
        if (Chosen == piece)
            return;
        Chosen = piece;
        _pieceArea = piece?.Area ?? default;
        Redraw();
        ChoiceChanged?.Invoke();
    }

    /// <summary>A scan, or what lies behind everything else. Nobody means that when they click somewhere.</summary>
    private bool IsWholePage(int page, RectD area) => area.Width * area.Height > 0.85 * _sizes[page].Width * _sizes[page].Height;

    private Piece? PieceAt(int page, PointD at)
    {
        if (_tool == Tool.Edit)
            return EditableOf(page)?.Pictures.LastOrDefault(picture => picture.Area.Contains(at) && !IsWholePage(page, picture.Area)) is { } picture ? new Piece(page, picture.Area, picture) : null;
        return _tool == Tool.Field && _file.Fields.LastOrDefault(field => field.Page == page && field.Area.Contains(at)) is { } field ? new Piece(page, field.Area, field) : null;
    }

    private bool _letsGo;

    private void PressedToEdit(int page, PointD at, Point p)
    {
        if (Chosen is { } chosen && CornerOf(chosen.Page, _pieceArea, p) is >= 0 and var corner)
        {
            _corner = corner;
            Begin(Drag.ResizePiece);
            return;
        }

        // What somebody added stands above the page. Words are typed right here, and the arrow moves everything else.
        if (_tool == Tool.Edit && IsOnPage(page, at) && OwnAt(page, at) is { } own)
        {
            if (own.Kind == NoteKind.Text)
            {
                Choose(null);
                TypeInto(own);
                return;
            }

            Tool = Tool.Select;
            PressedToSelect(page, at, p, 1);
            return;
        }

        if (_tool == Tool.Edit && LineToChange(page, at) is { } line)
        {
            Choose(null);
            ChangeLine(page, line);
            return;
        }

        var piece = PieceAt(page, at);
        _letsGo = Chosen is not null;
        Choose(piece);
        if (piece is not null)
            Begin(Drag.MovePiece);
        else if (_tool == Tool.Field && IsOnPage(page, at))
            Begin(Drag.Box);
        else if (_tool == Tool.Edit && EditableOf(page) is { } editable && editable.Pictures.Any(picture => picture.Area.Contains(at) && IsWholePage(page, picture.Area)) && editable.Lines.All(line => line.Problem == TextProblem.Hidden))
            _file.Say(OpenFile.Explain(TextProblem.Hidden, ""));
        else if (_tool == Tool.Edit && IsOnPage(page, at) && EditableOf(page) is not null)
            _ = SayWhatIsDrawn(page, at);
    }

    /// <summary>A drawing looks like a picture. Whoever clicks it hears why nothing happens.</summary>
    private async Task SayWhatIsDrawn(int page, PointD at)
    {
        var document = _file.Document;
        try
        {
            if (await Task.Run(() => PagePictures.IsDrawn(document.View, page, at)) && _tool == Tool.Edit && Chosen is null && _typing is null)
                _file.Say(Ui.T("This is drawn with lines and shapes, and isn't a picture. It can't be moved."));
        }
        catch (Exception ex) when (ex is PdfFormatException or ObjectDisposedException)
        {
            // The file changed or was closed meanwhile.
        }
    }

    private Note? OwnAt(int page, PointD at) => NoteAt(page, at) is { Kind: NoteKind.Text or NoteKind.Picture or NoteKind.Ink or NoteKind.Rectangle or NoteKind.Oval or NoteKind.Line or NoteKind.Arrow } note ? note : null;

    private int CornerOf(int page, RectD area, Point p) => Array.FindIndex(Corners(ToView(area, PlaceInView(page), _scale)), corner => (corner - p).Length <= HandleSize);

    private void MovePiece(Piece piece, Point p)
    {
        var now = On(piece.Page, p);
        var (width, height) = _sizes[piece.Page];
        if (_drag == Drag.ResizePiece)
            _pieceArea = Resized(piece.Area, piece.What is PagePicture && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), Inside(piece.Page, now));
        else if (_hasMoved)
            _pieceArea = Moved(piece.Area, now.X - _from.X, now.Y - _from.Y, width, height);
        Redraw();

        static RectD Moved(RectD area, double x, double y, double width, double height)
        {
            // What was partly outside of the page may stay so, but nothing gets lost there.
            x = Math.Clamp(x, Math.Min(0, -area.Left), Math.Max(0, width - area.Right));
            y = Math.Clamp(y, Math.Min(0, -area.Top), Math.Max(0, height - area.Bottom));
            return new RectD(area.Left + x, area.Top + y, area.Right + x, area.Bottom + y);
        }
    }

    private void PutPiece(Piece piece, RectD area)
    {
        if (area == piece.Area)
            return;
        var shape = _file.Document.View.GetShape(piece.Page);
        bool isDone = piece.What switch
        {
            PagePicture picture => _file.Edit("Move", (edit, pages) => PagePictures.Place(edit, pages[piece.Page], shape, picture, area)),
            FieldPlace field => _file.Edit("Move", (edit, _) => Fields.Place(edit, field, shape, area)),
            _ => false
        };
        if (!isDone)
        {
            _pieceArea = piece.Area;
            Redraw();
            return;
        }

        if (piece.What is FieldPlace moved)
            ChooseField(moved.Reference);
        else
            ChoosePicture(piece.Page, area);
    }

    /// <summary>Everything is found anew after a change, so it is chosen again once it is.</summary>
    private void ChooseField(PdfRef reference)
    {
        _madeField = reference;
        ChooseMade();
    }

    private void ChooseMade()
    {
        // Asked first, because that also begins to read them.
        var fields = _file.Fields;
        if (_madeField is not { } reference || !_file.KnowsFields || fields.FirstOrDefault(field => field.Reference == reference) is not { } field)
            return;
        _madeField = null;
        if (_tool == Tool.Field)
            Choose(new Piece(field.Page, field.Area, field));
    }

    private void ChoosePicture(int page, RectD area)
    {
        var there = PagePictures.List(_file.Document.File, _file.Document.PageList[page], _file.Document.View.GetShape(page))
            .FirstOrDefault(picture => Math.Abs(picture.Area.Left - area.Left) + Math.Abs(picture.Area.Top - area.Top) + Math.Abs(picture.Area.Right - area.Right) + Math.Abs(picture.Area.Bottom - area.Bottom) < 2);
        Choose(there is null ? null : new Piece(page, there.Area, there));
    }

    public void DeletePiece()
    {
        if (Chosen is not { } piece)
            return;
        Choose(null);
        var shape = _file.Document.View.GetShape(piece.Page);
        if (piece.What is PagePicture picture)
            _file.Edit("Take out picture", (edit, pages) => PagePictures.TakeOut(edit, pages[piece.Page], shape, picture));
        else if (piece.What is FieldPlace field)
            _file.Edit("Delete field", (edit, pages) => Fields.Delete(edit, pages[piece.Page], field));
    }

    /// <summary>The picture of the page that is under the pointer, whichever tool is in use.</summary>
    public Piece? PictureAt(int page, PointD at)
    {
        var shape = _file.Document.View.GetShape(page);
        return PagePictures.List(_file.Document.File, _file.Document.PageList[page], shape).LastOrDefault(picture => picture.Area.Contains(at) && !IsWholePage(page, picture.Area)) is { } picture ? new Piece(page, picture.Area, picture) : null;
    }

    /// <summary>Puts another picture where the chosen one is, or that of a note.</summary>
    public void ReplacePicture(byte[] data, Note? note = null)
    {
        if (note is not null)
        {
            var place = _file.Document.View.GetShape(note.Page);
            _file.Edit("Replace picture", (edit, pages) =>
            {
                var (made, width, height, _, _) = Pictures.Add(edit, data)!.Value;
                Notes.ReplacePicture(edit, pages[note.Page], place, note, made, height / (double)width);
            }, Rights.Annotate, onlyNotes: true);
            return;
        }

        if (Chosen is not { What: PagePicture picture } piece)
            return;
        var shape = _file.Document.View.GetShape(piece.Page);
        if (_file.Edit("Replace picture", (edit, pages) => PagePictures.Replace(edit, pages[piece.Page], shape, picture, Pictures.Add(edit, data)!.Value.Reference)))
            Choose(null);
    }

    private void NudgePiece(Piece piece, Key key, double by)
    {
        var (x, y) = key switch { Key.Up => (0d, -by), Key.Down => (0d, by), Key.Left => (-by, 0d), _ => (by, 0d) };
        var a = piece.Area;
        PutPiece(piece, new RectD(a.Left + x, a.Top + y, a.Right + x, a.Bottom + y));
    }

    private void MakeField(int page, RectD area)
    {
        var (width, height) = _sizes[page];
        // A click is enough. Then it has a usual size.
        if (area.Width < 6 || area.Height < 6)
        {
            var (wide, high) = _newField switch { FieldType.CheckBox => (14d, 14d), FieldType.LongText => (240, 72), _ => (180, 20) };
            double left = Math.Clamp(area.Left, 0, Math.Max(0, width - wide)), top = Math.Clamp(area.Top - (_newField == FieldType.LongText ? 0 : high / 2), 0, Math.Max(0, height - high));
            area = new RectD(left, top, Math.Min(width, left + wide), Math.Min(height, top + high));
        }

        var kind = _newField switch { FieldType.CheckBox => FieldKind.CheckBox, FieldType.Dropdown => FieldKind.Combo, _ => FieldKind.Text };
        string name = Ui.T(kind switch { FieldKind.CheckBox => "Checkbox", FieldKind.Combo => "Dropdown", _ => "Text field" });
        var shape = _file.Document.View.GetShape(page);
        PdfRef? made = null;
        if (_file.Edit("Add a field", (edit, pages) => made = Fields.Create(edit, pages[page], shape, kind, area, name, _newField == FieldType.LongText, kind == FieldKind.Combo ? [Ui.T("Choice {0}", 1), Ui.T("Choice {0}", 2)] : null).Field) && made is not null)
            ChooseField(made.Value);
    }

    public void DescribeField(string name, IReadOnlyList<string>? options)
    {
        if (Chosen is not { What: FieldPlace field })
            return;
        if (_file.Edit("Change field", (edit, _) => Fields.Describe(edit, field, name, options)))
            ChooseField(field.Reference);
    }

    // Links

    /// <summary>Someone drew where a link should be, or clicked one that is there.</summary>
    public event Action<int, IReadOnlyList<RectD>, PageLink?>? LinkWanted;

    private void PressedToLink(int page, PointD at)
    {
        if (LinksOf(page).LastOrDefault(link => link.Area.Contains(at)) is { } link)
            LinkWanted?.Invoke(page, [link.Area], link);
        else if (IsOnPage(page, at))
            Begin(Drag.Box);
    }

    // What is shown of a page

    private (int Page, RectD Area)? _crop;

    /// <summary>What would stay of the page, or null as long as nobody drew that.</summary>
    public (int Page, RectD Area)? CropArea
    {
        get => _crop;
        set
        {
            _crop = value;
            Redraw();
            ChoiceChanged?.Invoke();
        }
    }

    private void PressedToCrop(int page, PointD at, Point p)
    {
        if (_crop is { } crop)
        {
            if (CornerOf(crop.Page, crop.Area, p) is >= 0 and var corner)
            {
                _corner = corner;
                (_dragPage, _cropFrom) = (crop.Page, crop.Area);
                Begin(Drag.ResizeCrop);
                return;
            }

            if (crop.Page == page && crop.Area.Contains(at))
            {
                _cropFrom = crop.Area;
                Begin(Drag.MoveCrop);
                return;
            }
        }

        if (IsOnPage(page, at))
            Begin(Drag.Box);
    }

    private RectD _cropFrom;

    private void MoveCrop(Point p)
    {
        if (_crop is not { } crop)
            return;
        var now = On(crop.Page, p);
        var (width, height) = _sizes[crop.Page];
        if (_drag == Drag.ResizeCrop)
        {
            _crop = (crop.Page, Resized(_cropFrom, false, Inside(crop.Page, now)));
        }
        else if (_hasMoved)
        {
            double x = Math.Clamp(now.X - _from.X, -_cropFrom.Left, width - _cropFrom.Right), y = Math.Clamp(now.Y - _from.Y, -_cropFrom.Top, height - _cropFrom.Bottom);
            _crop = (crop.Page, new RectD(_cropFrom.Left + x, _cropFrom.Top + y, _cropFrom.Right + x, _cropFrom.Bottom + y));
        }

        Redraw();
    }

    // Drawing

    private void DrawEditing(DrawingContext drawing, int page, Rect place)
    {
        var accent = AccentColor;
        if (_tool == Tool.Edit && EditableOf(page) is { } editable)
        {
            var quiet = new Pen(Paint(Color.FromArgb(70, accent.R, accent.G, accent.B)), 1);
            foreach (var picture in editable.Pictures)
                if (!IsWholePage(page, picture.Area))
                    drawing.DrawRectangle(null, quiet, ToView(picture.Area, place, _scale));
            if (_typing is { Line: not null } open && open.Page == page && StylesParagraph && (open.Box.SelectionLength == 0 || open.Box.SelectionLength == open.Box.Text.Length))
                foreach (var line in _paragraph)
                {
                    var area = ToView(line.Area, place, _scale);
                    area.Offset(_shift);
                    drawing.DrawRectangle(null, new Pen(Paint(accent), 1), Rect.Inflate(area, 2, 1));
                }

            if (_typing is { Line: { } own } through && through.Page == page && IsSeenThrough(through))
            {
                var (box, shape) = (through.Box, _file.Document.View.GetShape(page));
                if (box.SelectionLength > 0)
                    drawing.DrawRectangle(Paint(Color.FromArgb(90, accent.R, accent.G, accent.B)), null, ToView(own.Between(box.SelectionStart, box.SelectionStart + box.SelectionLength, shape), place, _scale));
                else if (ToView(own.Between(box.CaretIndex, box.CaretIndex, shape), place, _scale) is var bar)
                    drawing.DrawRectangle(Paint(Colors.Black), null, new Rect(bar.X - 0.75, bar.Y, 1.5, bar.Height));
            }

            if (_drag == Drag.None && _pointer is { } p && PageAt(p) is var (over, at) && over == page && _typing is null)
            {
                if (LineToChange(page, at) is { } line)
                {
                    bool can = line.Problem == TextProblem.None;
                    drawing.DrawRectangle(can ? Paint(Color.FromArgb(26, accent.R, accent.G, accent.B)) : null, new Pen(Paint(can ? accent : Color.FromArgb(120, 128, 128, 128)), 1), Rect.Inflate(ToView(line.Area, place, _scale), 2, 2));
                }
                else if (PieceAt(page, at) is { } piece)
                    drawing.DrawRectangle(null, new Pen(Paint(accent), 1), ToView(piece.Area, place, _scale));
            }
        }

        if (_tool == Tool.Link)
        {
            var (inside, edge) = (Paint(Color.FromArgb(30, accent.R, accent.G, accent.B)), new Pen(Paint(accent), 1));
            foreach (var link in LinksOf(page))
                drawing.DrawRectangle(inside, edge, ToView(link.Area, place, _scale));
        }

        if (Chosen is { } chosen && chosen.Page == page)
        {
            if (_drag is Drag.MovePiece or Drag.ResizePiece)
                DrawCarried(drawing, page, place, chosen.Area, _pieceArea);
            DrawFrame(drawing, ToView(_pieceArea, place, _scale), true);
        }

        if (_tool == Tool.Crop && _crop is { } crop && crop.Page == page)
        {
            var stays = ToView(crop.Area, place, _scale);
            var dark = Paint(Color.FromArgb(130, 0, 0, 0));
            foreach (var part in (Rect[])[new(place.Left, place.Top, place.Width, Math.Max(0, stays.Top - place.Top)), new(place.Left, stays.Bottom, place.Width, Math.Max(0, place.Bottom - stays.Bottom)),
                new(place.Left, stays.Top, Math.Max(0, stays.Left - place.Left), stays.Height), new(stays.Right, stays.Top, Math.Max(0, place.Right - stays.Right), stays.Height)])
                drawing.DrawRectangle(dark, null, part);
            DrawFrame(drawing, stays, true);
        }
    }
}
