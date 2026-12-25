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
    private sealed record Typing(System.Windows.Controls.TextBox Box, int Page, RectD Area, FieldPlace? Field, Note? Note, TextLine? Line = null);

    private Typing? _typing;
    private bool _isEnding;

    private Rect PlaceOfTyping(Typing typing)
    {
        var page = PlaceOf(typing.Page);
        var area = ToView(typing.Area, page, _scale);
        if (typing.Field is not null)
            return area;
        // Text of one's own grows with what is typed, until the edge of the page.
        double most = Math.Max(40, page.Right - area.X);
        typing.Box.MaxWidth = most;
        return new Rect(area.X, area.Y, Math.Min(most, Math.Max(area.Width, typing.Box.DesiredSize.Width)), Math.Max(area.Height, typing.Box.DesiredSize.Height));
    }

    private void Open(Typing typing, string text, double size, Color color)
    {
        EndTyping();
        // The box comes between the pointer and the page, which hears that the pointer is gone.
        var pointer = _pointer;
        var box = typing.Box;
        box.Text = text;
        box.FontSize = Math.Max(1, size * _scale);
        box.FontFamily = new FontFamily("Helvetica, Arial, Liberation Sans, Segoe UI");
        box.Padding = new Thickness(Math.Max(0, 2 * _scale - 1), 0, Math.Max(0, 2 * _scale - 1), 0);
        box.MinWidth = box.MinHeight = 0;
        box.BorderThickness = new Thickness(1);
        box.Background = Paint(Colors.White);
        box.Foreground = Paint(color);
        box.CaretBrush = Paint(Colors.Black);
        box.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "AccentFillColorDefaultBrush");
        _typing = typing;
        _panel.Children.Add(box);
        _panel.InvalidateMeasure();
        box.TextChanged += (_, _) => _panel.InvalidateMeasure();
        box.PreviewKeyDown += TypingKey;
        box.LostKeyboardFocus += (_, _) => EndTyping();
        _panel.UpdateLayout();
        box.Focus();
        box.CaretIndex = box.Text.Length;
        if (typing.Field is not null)
            box.SelectAll();
        else if (typing.Line is not null && pointer is { } p)
            box.CaretIndex = Math.Clamp((int)Math.Round((p.X - ToView(typing.Area, PlaceInView(typing.Page), _scale).X) / Math.Max(1, typing.Area.Width * _scale) * text.Length), 0, text.Length);
    }

    private void TypingKey(object sender, KeyEventArgs e)
    {
        if (_typing is not { } typing)
            return;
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
                if (text != line.Text && !_file.ChangeText([(typing.Page, line, text)], isTyped: true))
                    Dispatcher.BeginInvoke(() => ChangeLine(typing.Page, line, text));
                return;
            }

            WriteText(typing, text.TrimEnd());
        }
        finally
        {
            _isEnding = false;
        }
    }

    // Text of one's own

    private void TypeAt(int page, PointD at)
    {
        double size = SettingsStore.Now.TextSize;
        var area = new RectD(at.X, at.Y - size * 0.7, Math.Min(_sizes[page].Width, at.X + size * 6), at.Y + size * 0.6);
        Open(new Typing(new System.Windows.Controls.TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap }, page, area, null, null), "", size, Ui.ToColor(SettingsStore.Now.TextColor));
        AutomationProperties.SetName(_typing!.Box, Ui.T("Text on the page"));
    }

    public void TypeInto(Note note)
    {
        SelectNote(null);
        var color = Color.FromRgb(note.Color.R, note.Color.G, note.Color.B);
        Open(new Typing(new System.Windows.Controls.TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap }, note.Page, note.Area, null, note), note.Text, note.Size > 0 ? note.Size : 12, color);
        AutomationProperties.SetName(_typing!.Box, Ui.T("Text on the page"));
    }

    private void WriteText(Typing typing, string text)
    {
        var shape = _file.Document.View.GetShape(typing.Page);
        if (typing.Note is { } old)
        {
            if (text == old.Text)
                return;
            _justPlaced = (typing.Page, old.Reference);
            var place = MakeRoom(typing, text, old.Size > 0 ? old.Size : 12, old.Area.Width);
            _file.Edit(text.Length == 0 ? "Delete note" : "Change text", (edit, pages) =>
            {
                if (text.Length == 0)
                {
                    Notes.Delete(edit, pages[typing.Page], old.Reference);
                    return;
                }

                Notes.Rewrite(edit, pages[typing.Page], shape, old.Reference, place, text, old.Color, old.Size > 0 ? old.Size : 12);
            }, Rights.Annotate, onlyNotes: true);
            return;
        }

        if (text.Length == 0)
            return;
        var now = SettingsStore.Now;
        var area = MakeRoom(typing, text, now.TextSize, 0);
        PdfRef? made = null;
        if (_file.Edit("Text", (edit, pages) => made = Notes.Write(edit, pages[typing.Page], shape, area, text, Ui.ToInk(now.TextColor), now.TextSize, now.Author), Rights.Annotate, onlyNotes: true))
        {
            Tool = Tool.Select;
            SelectNote(_file.NotesOf(typing.Page).FirstOrDefault(note => note.Reference == made));
        }
    }

    /// <summary>As large as the text needs, as the file will show it.</summary>
    private RectD MakeRoom(Typing typing, string text, double size, double least)
    {
        var (pageWidth, pageHeight) = _sizes[typing.Page];
        double most = Math.Max(size * 2, pageWidth - typing.Area.Left - 2);
        var measured = new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Helvetica, Arial, Liberation Sans, Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, Brushes.Black, 1) { MaxTextWidth = most - 6 };
        double width = Math.Clamp(measured.Width + 8, Math.Min(least, most), most);
        double top = typing.Area.Top, height = Math.Max(size * 1.3, measured.Height) + size * 0.4;
        if (top + height > pageHeight)
            top = Math.Max(0, pageHeight - height);
        return new RectD(typing.Area.Left, top, typing.Area.Left + width, top + height);
    }

    // Forms

    private FieldPlace? FieldAt(int page, PointD at) =>
        _file.Fields.LastOrDefault(field => field.Page == page && !field.IsReadOnly && field.Kind is not (FieldKind.Button or FieldKind.Signature) && field.Area.Contains(at));

    private void Fill(FieldPlace field, string value) =>
        _file.Edit("Fill in", (edit, _) => Fields.Fill(edit, field, value), Rights.FillForms, onlyNotes: true);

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
                double size = field.IsMultiline ? 11 : Math.Clamp(field.Area.Height * 0.62, 6, 14);
                var box = new System.Windows.Controls.TextBox
                {
                    AcceptsReturn = field.IsMultiline, TextWrapping = field.IsMultiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    MaxLength = Math.Max(0, field.MaxLength), VerticalContentAlignment = field.IsMultiline ? VerticalAlignment.Top : VerticalAlignment.Center,
                };
                AutomationProperties.SetName(box, field.Hint ?? field.Name);
                Open(new Typing(box, field.Page, field.Area, field, null), field.Value, size, Colors.Black);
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
