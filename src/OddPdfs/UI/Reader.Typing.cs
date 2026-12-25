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
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using ContextMenu = System.Windows.Controls.ContextMenu;
using FlowDirection = System.Windows.FlowDirection;
using FontFamily = System.Windows.Media.FontFamily;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MenuItem = System.Windows.Controls.MenuItem;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

internal sealed partial class Reader
{
    /// <summary>A box over the page that is typed in: a field of a form, or text of one's own.</summary>
    private sealed record Typing(System.Windows.Controls.TextBox Box, int Page, RectD Area, FieldPlace? Field, Note? Note, TextLine? Line = null)
    {
        /// <summary>How text of one's own will look.</summary>
        public Written? Look { get; set; }

        /// <summary>What is in the file now.</summary>
        public string Before { get; init; } = "";
    }

    /// <summary>How text of one's own looks.</summary>
    public sealed record Written(TextLook Look, double Size, string Color);

    private Typing? _typing;
    private bool _isEnding, _hasTyped;

    /// <summary>How much more room the words need in the box than on the page. What fits on the page should not go to the next line here, and lie over it.</summary>
    private double _wider = 1.05;

    /// <summary>Whether something was typed that is not in the file yet. It gets there when the box is left, and before the file is saved.</summary>
    public bool HasTyped => _typing is { } typing && (typing is { Look: null, Line: null } ? typing.Box.Text != typing.Before : typing.Box.Text.TrimEnd() != typing.Before.TrimEnd());

    public event Action? TypedChanged;

    private void TellTyped()
    {
        if (_hasTyped == HasTyped)
            return;
        _hasTyped = !_hasTyped;
        TypedChanged?.Invoke();
    }

    private Rect PlaceOfTyping(Typing typing)
    {
        var page = PlaceOf(typing.Page);
        var area = ToView(typing.Area, page, _scale);
        if (typing.Field is not null)
            return area;
        // Turned text is typed upright, in a box over it that has room for the whole line.
        if (typing.Line is { } turned && IsTurned(turned))
        {
            double wide = Math.Min(page.Width, LengthOf(turned) * _scale * 1.2 + 40), high = typing.Box.DesiredSize.Height;
            typing.Box.MaxWidth = wide;
            return new Rect(Math.Max(page.Left, Math.Min(area.X, page.Right - wide)) + _shift.X, area.Y + (area.Height - high) / 2 + _shift.Y, wide, high);
        }

        // Text of one's own grows with what is typed, until the edge of the page.
        double most = Math.Max(40, (typing.Line is { } line ? Math.Min(page.Right, area.X + (Math.Max(line.Room, line.Area.Width) * _wider + 9) * _scale) : page.Right) - area.X);
        typing.Box.MaxWidth = most;
        return new Rect(area.X + _shift.X, area.Y + _shift.Y, Math.Min(most, Math.Max(area.Width, typing.Box.DesiredSize.Width)), Math.Max(area.Height, typing.Box.DesiredSize.Height));
    }

    private static bool IsTurned(TextLine line) => Math.Abs(Math.Sin(line.Angle * Math.PI / 180)) > 0.3;
    private static double LengthOf(TextLine line) => IsTurned(line) ? Math.Sqrt(line.Area.Width * line.Area.Width + line.Area.Height * line.Area.Height) : line.Area.Width;

    private void Open(Typing typing, string text, double size, Color color, string? family = null, bool isItalic = false, bool isBold = false)
    {
        EndTyping();
        _file.KeepAsItIs();
        typing = typing with { Before = typing.Field?.Value ?? typing.Line?.Text ?? text, Look = typing.Look };
        // The box comes between the pointer and the page, which hears that the pointer is gone.
        var pointer = _pointer;
        var box = typing.Box;
        box.Text = text;
        box.FontSize = Math.Max(1, size * _scale);
        box.FontFamily = new FontFamily(typing.Look is null ? family ?? "Helvetica, Arial, Liberation Sans, Segoe UI" : Letters.FamilyOf(typing.Look.Look.Kind));
#if WINDOWS
        box.FontStyle = isItalic ? FontStyles.Italic : FontStyles.Normal;
#endif
        box.FontWeight = isBold ? FontWeights.Bold : FontWeights.Normal;
        box.Padding = new Thickness(Math.Max(0, 2 * _scale - 1), typing.Look is null ? 0 : Math.Max(0, 2 * _scale - 1), Math.Max(0, 2 * _scale - 1), 0);
        box.MinWidth = box.MinHeight = 0;
        box.BorderThickness = new Thickness(1);
        box.Background = Paint(Colors.White);
        box.Foreground = Paint(color);
        box.CaretBrush = Paint(Colors.Black);
        box.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "AccentFillColorDefaultBrush");
        _typing = typing;
        ShowWritten(typing);
        _panel.Children.Add(box);
        _panel.InvalidateMeasure();
        box.TextChanged += (_, _) =>
        {
            _panel.InvalidateMeasure();
            TellTyped();
        };
        TellTyped();
        box.PreviewKeyDown += TypingKey;
        box.LostKeyboardFocus += (_, e) =>
        {
            // Whoever chooses another color or font for the text goes on with it afterwards.
            if (typing is { Look: null, Line: null } || !ToolOptions.Has(e.NewFocus))
                EndTyping();
        };
        _panel.UpdateLayout();
        if (typing.Line is { } wide)
        {
            // As wide as on the page, so that no word goes to the next line only because another font shows it.
            box.TextWrapping = TextWrapping.NoWrap;
            box.MaxWidth = double.PositiveInfinity;
            box.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            double around = box.Padding.Left + box.Padding.Right + 2, now = box.DesiredSize.Width - around;
            double fits = now > 1 ? LengthOf(wide) * _scale / now : 1, taken = Math.Clamp(fits, 0.75, 1.15);
            box.FontSize *= taken;
            _wider = 1.05 * Math.Clamp(taken / fits, 1, 1.5);
            box.TextWrapping = TextWrapping.Wrap;
            _panel.InvalidateMeasure();
            _panel.UpdateLayout();
        }

        box.Focus();
        box.CaretIndex = box.Text.Length;
        if (typing.Field is { } field)
        {
            // Whoever comes with the Tab key writes something new, and whoever clicks into the words wants to change them.
            if (pointer is { } click && !field.IsMultiline && text.Length > 0 && On(typing.Page, click) is var on && field.Area.Contains(on) && Letters.Measure(text, null, size) is var width && width < field.Area.Width)
                box.CaretIndex = Enumerable.Range(0, text.Length + 1).MinBy(i => Math.Abs(Letters.Measure(text[..i], null, size) + 2 - (on.X - field.Area.Left)));
            else
                box.SelectAll();
        }
        else if (typing.Line is { } line && pointer is { } p)
        {
            // The letter that is under the mouse on the page. The box has other places for them when its font is another one.
            var (letter, isAfter) = line.LetterAt(On(typing.Page, p), _file.Document.View.GetShape(typing.Page));
            box.CaretIndex = Math.Min(text.Length, letter + (isAfter ? 1 : 0));
            box.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (e.ClickCount != 2 || box.Text != text || letter >= text.Length || char.IsWhiteSpace(text[letter]) || (e.GetPosition(_surface) - p).Length > 6)
                    return;
                bool isWord = char.IsLetterOrDigit(text[letter]);
                int start = letter, end = letter;
                while (start > 0 && !char.IsWhiteSpace(text[start - 1]) && char.IsLetterOrDigit(text[start - 1]) == isWord)
                    start--;
                while (end < text.Length && !char.IsWhiteSpace(text[end]) && char.IsLetterOrDigit(text[end]) == isWord)
                    end++;
                box.Select(start, end - start);
                e.Handled = true;
            };
        }
    }

    /// <summary>The look of the text that is typed right now, or null when there is none. Changing it goes on with typing.</summary>
    public Written? TypedLook
    {
        get => _typing?.Look;
        set
        {
            if (_typing is not { Look: not null } typing || value is null)
                return;
            typing.Look = value;
            ShowWritten(typing);
            _panel.InvalidateMeasure();
            typing.Box.Focus();
            TypedLookChanged?.Invoke();
        }
    }

    /// <summary>The keys go back to the text that is typed, or to the page when there is none.</summary>
    public void GoOnTyping() => (_typing is { } typing ? typing.Box : KeyTarget).Focus();

    /// <summary>Whether it is new text, which the next one will look like.</summary>
    public bool TypesNewText => _typing is { Look: not null, Note: null };

    /// <summary>Whether what is typed has a look that can be chosen while it is typed.</summary>
    public bool TypesWithLook => _typing is { Look: not null } or { Line: not null };

    public event Action? TypedLookChanged;
    public bool IsTypedIn(object? element) => _typing is { } typing && typing.Box == element;
    public (int Page, RectD Area) TypedArea => _typing is { } typing ? (typing.Page, typing.Area) : default;

    private void ShowWritten(Typing typing)
    {
        if (typing.Look is not { } written)
            return;
        var (box, look) = (typing.Box, written.Look);
        box.FontSize = Math.Max(1, written.Size * _scale);
        box.FontFamily = new FontFamily(Letters.FamilyOf(look.Kind));
        box.FontWeight = look.IsBold ? FontWeights.Bold : FontWeights.Normal;
        box.TextAlignment = look.Side switch { TextSide.Middle => TextAlignment.Center, TextSide.Right => TextAlignment.Right, _ => TextAlignment.Left };
        var color = Ui.ToColor(written.Color);
        box.Foreground = Paint(color);
        // White words are for a dark place, and could not be seen in a white box.
        bool isLight = 0.3 * color.R + 0.59 * color.G + 0.11 * color.B > 200;
        box.Background = Paint(isLight ? Color.FromRgb(0x55, 0x55, 0x55) : Colors.White);
        box.CaretBrush = Paint(isLight ? Colors.White : Colors.Black);
    }

    private void TypingKey(object sender, KeyEventArgs e)
    {
        if (_typing is not { } typing)
            return;
        if (e.Key == Key.B && Keyboard.Modifiers == ModifierKeys.Control && EditedLine is not null)
        {
            e.Handled = true;
            SwitchBold();
            return;
        }

        if (e.Key == Key.B && Keyboard.Modifiers == ModifierKeys.Control && TypedLook is { } typed)
        {
            e.Handled = true;
            TypedLook = typed with { Look = typed.Look with { IsBold = !typed.Look.IsBold } };
            return;
        }

        if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control && !HasTyped && _file.Document.CanUndo)
        {
            // Nothing was typed here, so the last change of the file is meant, such as another size for this line.
            e.Handled = true;
            EndTyping(keep: false);
            _surface.Focus();
            _file.Undo();
            return;
        }

        if (e.Key == Key.Escape)
        {
            // Text of one's own is never thrown away. Undo is there for that. What was there before stays as it was.
            e.Handled = true;
            EndTyping(keep: typing.Field is null && typing.Line is null);
            _surface.Focus();
        }
        else if (e.Key == Key.Tab && typing.Field is { } field)
        {
            e.Handled = true;
            bool back = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            EndTyping();
            NextField(field, back ? -1 : 1);
        }
        else if (e.Key == Key.Enter && (!typing.Box.AcceptsReturn || Keyboard.Modifiers.HasFlag(ModifierKeys.Control)))
        {
            e.Handled = true;
            EndTyping();
            _surface.Focus();
        }
    }

    /// <summary>Puts what was typed into the file.</summary>
    public void EndTyping(bool keep = true)
    {
        if (_typing is not { } typing || _isEnding)
            return;
        _isEnding = true;
        try
        {
            _typing = null;
            string text = typing.Box.Text;
            _panel.Children.Remove(typing.Box);
            LetGoOfLine();
            if (typing.Look is not null)
                TypedLookChanged?.Invoke();
            if (!keep)
                return;
            if (typing.Field is { } field)
            {
                if (text != field.Value)
                    Fill(field, text);
                return;
            }

            if (typing.Line is { } line)
            {
                // What was typed is not lost when it can't be there. The box comes back with it.
                if (text.TrimEnd() != line.Text.TrimEnd() && !_file.ChangeText([(typing.Page, line, text)], isTyped: true))
                    Dispatcher.BeginInvoke(() => ChangeLine(typing.Page, line, text));
                return;
            }

            WriteText(typing, text.TrimEnd());
        }
        finally
        {
            _isEnding = false;
            TellTyped();
        }
    }

    // Saving in the middle of a sentence

    private Action? _comesBack;
    private (int Page, Action GoOn)? _wantsToGoOn;

    /// <summary>The box is closed for a moment, because the file is saved. Letters that are typed meanwhile are kept for it.</summary>
    public bool IsComingBack => _comesBack is not null;

    /// <summary>Saving puts what is typed into the file, and closes the box. Somebody who saves in the middle of a sentence wants to go on.</summary>
    /// <returns>What opens the box again at the same letter.</returns>
    public Action LeaveTypingOpen()
    {
        if (_typing is not { } typing || Window.GetWindow(this) is not { } window || !typing.Box.IsKeyboardFocused || typing.Box.Text.Trim().Length == 0)
            return () => { };
        var (text, caret, tool, step) = (typing.Box.Text, typing.Box.CaretIndex, _tool, new System.Text.StringBuilder());
        void Take(object sender, TextCompositionEventArgs e)
        {
            if (_typing is not null || e.Text.Length == 0 || char.IsControl(e.Text[0]))
                return;
            step.Append(e.Text);
            e.Handled = true;
        }

        void Finish()
        {
            if (_comesBack != (Action)Finish)
                return;
            (_comesBack, _wantsToGoOn) = (null, null);
            window.PreviewTextInput -= Take;
            if (_typing is { } again && step.Length > 0)
                again.Box.SelectedText = step.ToString();
            if (_typing is { } open && step.Length > 0)
                open.Box.CaretIndex = open.Box.SelectionStart + open.Box.SelectionLength;
        }

        _comesBack = Finish;
        window.PreviewTextInput += Take;
        return () =>
        {
            // Somebody went elsewhere meanwhile, or it could not be put into the file and the box is there again.
            if (_typing is not null || !_isActive)
            {
                Finish();
                return;
            }

            if (typing.Field is { } field)
            {
                if (FieldsToUse().Find(one => one.Reference == field.Reference) is { } now)
                    Use(now, null);
                _typing?.Box.Select(Math.Min(caret, _typing.Box.Text.Length), 0);
                Finish();
            }
            else if (typing.Line is { } line)
            {
                Tool = tool;
                _wantsToGoOn = (typing.Page, () =>
                {
                    GoOnIn(typing.Page, line.Area, text, caret);
                    Finish();
                });
                GoOnWhenKnown(typing.Page);
                // The lines of the page are read again. When that never ends, the keys have to work anyway.
                var most = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                most.Tick += (_, _) => { most.Stop(); Finish(); };
                most.Start();
            }
            else
            {
                // What was new a moment ago is found by its words.
                if (_file.NotesOf(typing.Page).LastOrDefault(note => note.Kind == NoteKind.Text && (typing.Note is { } old ? note.Reference == old.Reference : note.Text == text.TrimEnd())) is { } own)
                {
                    TypeInto(own);
                    var box = _typing!.Box;
                    // A space at the end is not put into the file, and the next word needs it.
                    if (text.Length > box.Text.Length && text.StartsWith(box.Text, StringComparison.Ordinal))
                        box.Text = text;
                    box.Select(Math.Min(caret, box.Text.Length), 0);
                }

                Finish();
            }
        };
    }

    /// <summary>The lines of a page are known again.</summary>
    private void GoOnWhenKnown(int page)
    {
        if (_wantsToGoOn is { } wanted && wanted.Page == page && EditableOf(page) is not null)
            wanted.GoOn();
    }

    /// <summary>Opens the line where the caret was. What was typed may have become several lines meanwhile.</summary>
    private void GoOnIn(int page, RectD area, string text, int caret)
    {
        static string FirstWord(string words) => words.TrimStart().Split(' ', 2)[0];
        var lines = EditableOf(page)!.Lines.Where(line => line.Problem == TextProblem.None).ToList();
        bool IsUnder(TextLine line, RectD other) => line.Area.Left < other.Right && line.Area.Right > other.Left;
        if (lines.Where(line => IsUnder(line, area) && line.Area.Top < area.Bottom && line.Area.Bottom > area.Top && FirstWord(line.Text) == FirstWord(text)).MinBy(line => Math.Abs(line.Area.Left - area.Left) + Math.Abs(line.Area.Top - area.Top)) is not { } at)
            return;
        int begin = 0;
        while (true)
        {
            int next = begin + at.Text.TrimEnd().Length;
            if (caret <= next || next >= text.Length)
                break;
            while (next < text.Length && char.IsWhiteSpace(text[next]))
                next++;
            if (caret < next || next >= text.Length || lines.Where(line => line.Area.Middle.Y > at.Area.Middle.Y + 0.3 * at.Area.Height && IsUnder(line, at.Area)).MinBy(line => line.Area.Middle.Y) is not { } below || FirstWord(below.Text) != FirstWord(text[next..]))
                break;
            (at, begin) = (below, next);
        }

        string shown = at.Text;
        int place = Math.Max(0, caret - begin), whole = shown.TrimEnd().Length;
        // A space at the end is not a part of the line, and the next word needs it.
        if (place > shown.Length && begin + place <= text.Length && text[(begin + whole)..(begin + place)] is var spaces && string.IsNullOrWhiteSpace(spaces))
            shown = shown.TrimEnd() + spaces;
        ChangeLine(page, at, shown == at.Text ? null : shown, (Math.Min(place, shown.Length), 0));
    }

    // Text of one's own

    private void TypeAt(int page, PointD at)
    {
        var now = SettingsStore.Now;
        double size = now.TextSize;
        var area = new RectD(at.X, at.Y - size * 0.7, Math.Min(_sizes[page].Width, at.X + size * 6), at.Y + size * 0.6);
        Open(new Typing(new System.Windows.Controls.TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap }, page, area, null, null) { Look = new Written(now.TextLook, size, now.TextColor) }, "", size, Ui.ToColor(now.TextColor));
        AutomationProperties.SetName(_typing!.Box, Ui.T("Text on the page"));
        TypedLookChanged?.Invoke();
    }

    public void TypeInto(Note note)
    {
        SelectNote(null);
        var color = Color.FromRgb(note.Color.R, note.Color.G, note.Color.B);
        double size = note.Size > 0 ? note.Size : 12;
        Open(new Typing(new System.Windows.Controls.TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap }, note.Page, note.Area, null, note) { Look = new Written(note.Look, size, $"#{note.Color.R:X2}{note.Color.G:X2}{note.Color.B:X2}") }, note.Text, size, color);
        AutomationProperties.SetName(_typing!.Box, Ui.T("Text on the page"));
        TypedLookChanged?.Invoke();
    }

    private void WriteText(Typing typing, string text)
    {
        var shape = _file.Document.View.GetShape(typing.Page);
        var (look, size, color) = typing.Look!;
        if (typing.Note is { } old)
        {
            var ink = Ui.ToInk(color);
            if (text == old.Text && look == old.Look && ink == old.Color && Math.Abs(size - (old.Size > 0 ? old.Size : 12)) < 0.01)
                return;
            _justPlaced = (typing.Page, old.Reference);
            var place = MakeRoom(typing, text, look, size, size == old.Size ? old.Area.Width : 0);
            _file.Edit(text.Length == 0 ? "Delete note" : "Change text", (edit, pages) =>
            {
                if (text.Length == 0)
                {
                    Notes.Delete(edit, pages[typing.Page], old.Reference);
                    return;
                }

                Notes.Rewrite(edit, pages[typing.Page], shape, old.Reference, place, text, ink, size, look);
            }, Rights.Annotate, onlyNotes: true);
            return;
        }

        if (text.Length == 0)
            return;
        var area = MakeRoom(typing, text, look, size, look.Side == TextSide.Left ? 0 : typing.Area.Width);
        PdfRef? made = null;
        if (_file.Edit("Text", (edit, pages) => made = Notes.Write(edit, pages[typing.Page], shape, area, text, Ui.ToInk(color), size, SettingsStore.Now.Author, look), Rights.Annotate, onlyNotes: true))
        {
            Tool = Tool.Select;
            SelectNote(_file.NotesOf(typing.Page).FirstOrDefault(note => note.Reference == made));
        }
    }

    /// <summary>As large as the text needs, as the file will show it.</summary>
    private RectD MakeRoom(Typing typing, string text, TextLook look, double size, double least)
    {
        var (pageWidth, pageHeight) = _sizes[typing.Page];
        double most = Math.Max(size * 2, pageWidth - typing.Area.Left - 2);
        double width = Math.Clamp(text.Split('\n').Max(line => Letters.Measure(line, null, size, look)) + 4.5, Math.Min(least, most), most);
        int lines = Fields.Wrap(text.Replace("\r", ""), width - 4, size, (line, at) => Letters.Measure(line, null, at, look)).Count;
        double top = typing.Area.Top, height = lines * size * Letters.LineOf(look).Line + 4;
        if (top + height > pageHeight)
            top = Math.Max(0, pageHeight - height);
        return new RectD(typing.Area.Left, top, typing.Area.Left + width, top + height);
    }

    // Forms

    private FieldPlace? FieldAt(int page, PointD at) =>
        _file.Fields.LastOrDefault(field => field.Page == page && !field.IsReadOnly && field.Kind is not (FieldKind.Button or FieldKind.Signature) && field.Area.Contains(at));

    private void Fill(FieldPlace field, string value)
    {
        if (_file.Edit("Fill in", (edit, _) => Fields.Fill(edit, field, value), Rights.FillForms, onlyNotes: true) && field.Kind == FieldKind.Text && !Fields.LookOf(field, value).IsWhole)
            _file.Say(Ui.T("This field has no room for all of the text. The end of it can't be seen on the page."));
    }

    private FieldPlace? _atField;
    private bool _leavesForm;

    /// <summary>The checkbox or list that the keys go to, or null. Text is typed into a box of its own.</summary>
    private FieldPlace? AtField
    {
        get => _atField;
        set
        {
            if (_atField == value)
                return;
            _atField = value;
            Redraw();
        }
    }

    /// <summary>A tick changes a field, and then it has to be read again.</summary>
    private FieldPlace? AtFieldNow => AtField is { } at ? FieldsToUse().Find(field => field.Reference == at.Reference) : null;

    private List<FieldPlace> FieldsToUse() => [.. _file.Document.GetFields().Where(field => !field.IsReadOnly && field.Kind is not (FieldKind.Button or FieldKind.Signature))];

    private void Use(FieldPlace field, PointD? at)
    {
        AtField = field.Kind == FieldKind.Text || field.IsEditable ? null : field;
        _leavesForm = false;
        switch (field.Kind)
        {
            case FieldKind.CheckBox:
                Fill(field, field.IsOn ? "Off" : field.On);
                break;
            case FieldKind.Radio:
                if (!field.IsOn)
                    Fill(field, field.On);
                break;
            case FieldKind.List or FieldKind.Combo when !field.IsEditable:
                ChooseValue(field);
                break;
            default:
                if (!_file.MayStart(Rights.FillForms, onlyNotes: true))
                    return;
                // A little smaller than it will be, or the box would begin to scroll when it is just full.
                double SizeOf(string text) => Fields.LookOf(field, text).Size * (field.IsMultiline || field.TextSize > 0 ? 1 : 0.96);
                double size = SizeOf(field.Value);
                var box = new System.Windows.Controls.TextBox
                {
                    AcceptsReturn = field.IsMultiline, TextWrapping = field.IsMultiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    MaxLength = Math.Max(0, field.MaxLength), VerticalContentAlignment = field.IsMultiline ? VerticalAlignment.Top : VerticalAlignment.Center,
                };
                AutomationProperties.SetName(box, field.Hint ?? field.Name);
                Open(new Typing(box, field.Page, field.Area, field, null), field.Value, size, Colors.Black);
                // As large as it will be, also when it has to get smaller to fit.
                box.TextChanged += (_, _) => box.FontSize = Math.Max(1, SizeOf(box.Text) * _scale);
                break;
        }
    }

    private void ChooseValue(FieldPlace field)
    {
        var menu = new ContextMenu();
        foreach (var (value, shown) in field.Options)
        {
            var item = new MenuItem { Header = shown, IsCheckable = true, IsChecked = value == field.Value };
            item.Click += (_, _) => Fill(field, value);
            menu.Items.Add(item);
        }

        LocalizationService.SetIsLeftToRight(menu, true);
        menu.PlacementTarget = _surface;
        menu.IsOpen = true;
    }

    private void NextField(FieldPlace from, int by)
    {
        // The fields are read again after every change, so the next one is found by its place.
        var fields = FieldsToUse();
        int index = fields.FindIndex(field => field.Reference == from.Reference);
        if (index < 0 || fields.Count < 2)
        {
            _surface.Focus();
            return;
        }

        GoToField(fields[(index + by + fields.Count) % fields.Count]);
    }

    private void GoToField(FieldPlace field)
    {
        Reveal(field.Page, field.Area);
        if (field.Kind == FieldKind.Text || field.IsEditable)
        {
            Use(field, null);
            return;
        }

        _surface.Focus();
        AtField = field;
    }

    /// <summary>Tab goes into a form, at the page that is read. After Escape it goes on to the buttons of the window.</summary>
    private bool EnterForm(int by)
    {
        if (_leavesForm || _tool != Tool.Select || _file.Fields.Count == 0)
            return false;
        var fields = FieldsToUse();
        if (fields.Count == 0)
            return false;
        GoToField(by > 0 ? fields.Find(field => field.Page >= _current) ?? fields[0] : fields.FindLast(field => field.Page <= _current) ?? fields[^1]);
        return true;
    }
}
