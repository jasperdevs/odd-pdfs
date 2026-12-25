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
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = Wpf.Ui.Controls.TextBox;
using ToolTip = System.Windows.Controls.ToolTip;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

/// <summary>A line under the toolbar with what the tool in use can do. Without a tool it is not there.</summary>
internal sealed class ToolOptions : Border
{
    private static readonly string[] MarkColors = ["#FFD84D", "#A6E36B", "#7FD3FF", "#FF9EC4", "#FFB26B"];
    private static readonly string[] PenColors = ["#000000", "#E03131", "#0B57D0", "#137A3F", "#E4570F", "#7B2FBE"];

    private static readonly string[] MarkNames = ["Yellow", "Green", "Blue", "Pink", "Orange"], PenNames = ["Black", "Red", "Blue", "Green", "Orange", "Purple"];

    /// <summary>The colors that something of this kind is usually made in.</summary>
    public static IEnumerable<(string Name, string Color)> ColorsFor(NoteKind kind) =>
        kind is NoteKind.Highlight or NoteKind.Note ? MarkNames.Zip(MarkColors) : PenNames.Zip(PenColors);

    private readonly FileView _view;

    /// <param name="floats">Only for <see cref="ShowLook"/>, and not for the tools.</param>
    public ToolOptions(FileView view, bool floats = false)
    {
        _view = view;
        Padding = new Thickness(12, 4, 12, 6);
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        Visibility = Visibility.Collapsed;
        if (floats)
            return;
        view.File.MarksChanged += () => { if (view.Reader.Tool == Tool.BlackOut) Show(Tool.BlackOut); };
        LostKeyboardFocus += (_, e) =>
        {
            if (view.Reader.TypesWithLook && !Has(e.NewFocus) && !view.Reader.IsTypedIn(e.NewFocus))
                view.Reader.EndTyping();
        };
        view.Reader.ChoiceChanged += () => { if (view.Reader.Tool is Tool.Edit or Tool.Field or Tool.Crop) view.ShowOptions(); };
    }

    private static string T(string text) => Ui.T(text);

    /// <summary>Whether this is one of the choices here, or in a list that one of them opened.</summary>
    public static bool Has(object? focused)
    {
        for (var at = focused as DependencyObject; at is not null; at = Above(at))
            if (at is ToolOptions)
                return true;
        return false;

        static DependencyObject? Above(DependencyObject at)
        {
#if WINDOWS
            // What an open list shows belongs to a window of its own.
            if (at is ComboBoxItem)
                return ItemsControl.ItemsControlFromItemContainer(at);
#endif
            return (at is Visual ? VisualTreeHelper.GetParent(at) : null) ?? LogicalTreeHelper.GetParent(at);
        }
    }

    public void Show(Tool tool)
    {
        // As high as its buttons, also with only words in it, so that the page does not move when they come.
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, MinHeight = Sizes.ControlHeight };
        var now = SettingsStore.Now;
        switch (tool)
        {
            case Tool.Highlight or Tool.Underline or Tool.StrikeOut:
                row.Children.Add(Switch(Icons.Highlight, "Highlight", Tool.Highlight, tool));
                row.Children.Add(Switch(Icons.Underline, "Underline", Tool.Underline, tool));
                row.Children.Add(Switch(Icons.Strike, "Strike out", Tool.StrikeOut, tool));
                row.Children.Add(Space());
                if (tool == Tool.Highlight)
                    AddColors(row, MarkColors, now.MarkColor, color => now.MarkColor = color);
                else
                    AddColors(row, PenColors, now.PenColor, color => now.PenColor = color);
                break;
            case Tool.Pen:
                AddColors(row, PenColors, now.PenColor, color => now.PenColor = color);
                row.Children.Add(Space());
                AddWidths(row, now.PenWidth, width => now.PenWidth = width);
                break;
            case Tool.Rectangle or Tool.Oval or Tool.Line or Tool.Arrow:
                row.Children.Add(Switch(Icons.Rectangle, "Rectangle", Tool.Rectangle, tool));
                row.Children.Add(Switch(Icons.Oval, "Oval", Tool.Oval, tool));
                row.Children.Add(Switch(Icons.Line, "Line", Tool.Line, tool));
                row.Children.Add(Switch(Icons.Arrow, "Arrow", Tool.Arrow, tool));
                row.Children.Add(Space());
                AddColors(row, PenColors, now.PenColor, color => now.PenColor = color);
                row.Children.Add(Space());
                AddWidths(row, now.PenWidth, width => now.PenWidth = width);
                if (tool is Tool.Rectangle or Tool.Oval)
                {
                    row.Children.Add(Space());
                    AddFill(row, now.FillsShapes, fills => now.FillsShapes = fills);
                }

                break;
            case Tool.Text:
                if (_view.Reader.TypedLook is { } typed)
                {
                    AddTyped(row, typed);
                    break;
                }

                AddWritten(row, new Reader.Written(now.TextLook, now.TextSize, now.TextColor), made => (now.TextLook, now.TextSize, now.TextColor) = (made.Look, made.Size, made.Color));
                row.Children.Add(Hint("Click where the text should go."));
                break;
            case Tool.Note:
                AddColors(row, MarkColors, now.MarkColor, color => now.MarkColor = color);
                row.Children.Add(Hint("Click where the note belongs."));
                break;
            case Tool.Place:
                row.Children.Add(Hint("Click where it should go. Escape lets go of it."));
                break;
            case Tool.BlackOut:
                AddBlackOut(row);
                break;
            case Tool.Edit:
                if (_view.Reader.TypedLook is { } own)
                {
                    AddTyped(row, own);
                    break;
                }

                if (_view.Reader.EditedLine is { } line)
                {
                    AddLine(row, line);
                    break;
                }

                if (_view.Reader.Chosen is null)
                {
                    row.Children.Add(Hint("Click a line to change its text. Click a picture to move, replace, or remove it."));
                    break;
                }

                row.Children.Add(new ToolButton(Icons.Picture, "Replace picture", null, () => _view.ReplacePicture(), showText: true));
                row.Children.Add(new ToolButton(Icons.Save, "Save picture", null, _view.SavePicture, showText: true) { Margin = new Thickness(4, 0, 0, 0) });
                row.Children.Add(new ToolButton(Icons.Delete, "Remove picture", null, _view.Reader.DeletePiece, showText: true) { Margin = new Thickness(4, 0, 0, 0) });
                break;
            case Tool.Field:
                AddFields(row);
                break;
            case Tool.Link:
                row.Children.Add(Hint("Draw where the link should be, or click one to change it."));
                break;
            case Tool.Snap:
                row.Children.Add(Hint("Draw around what you want to copy as a picture."));
                break;
            case Tool.Crop:
                AddCrop(row);
                break;
            default:
                Visibility = Visibility.Collapsed;
                Child = null;
                return;
        }

        Child = row;
        Visibility = Visibility.Visible;
    }

    /// <summary>
    /// Floats over the page while something on it is selected that can look different. A line of its own would move the
    /// page away from under the mouse.
    /// </summary>
    public void ShowLook()
    {
        var typed = _view.Reader.TypedLook;
        var note = _view.Reader.SelectedNote;
        if (_view.Reader is { Tool: Tool.Select, OffersSelection: true, HasSelection: true, EndsOfSelection: not null } && typed is null && note is null)
        {
            ShowForSelection();
            return;
        }

        if (_view.Reader.Tool != Tool.Select || typed is null && (note is null || !Notes.HasColor(note) || note.Kind == NoteKind.Note))
        {
            Visibility = Visibility.Collapsed;
            Child = null;
            return;
        }

        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        if (typed is not null)
            AddTyped(row, typed);
        else
            AddLookOf(row, note!);
        var (page, area) = typed is not null ? _view.Reader.TypedArea : (note!.Page, note.Area);
        Float(row, 8);
        HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        // Never over what is selected.
        const double room = 64;
        bool isUnderIt = _view.Reader.OnScreen(page, area.Left, area.Top).Y < room && _view.Reader.OnScreen(page, area.Left, area.Bottom).Y > 0;
        VerticalAlignment = isUnderIt ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        Margin = new Thickness(16, 12, 16, 24);
        Visibility = Visibility.Visible;
    }

    private void Float(WrapPanel row, double side)
    {
        Child = row;
        (Opacity, IsHitTestVisible) = (1, true);
        Padding = new Thickness(side, 4, side, 4);
        CornerRadius = new CornerRadius(8);
        BorderThickness = new Thickness(1);
        BorderBrush = Theme.Brush(Color.FromArgb(90, 128, 128, 128));
    }

    /// <summary>What is done most with text that was just selected.</summary>
    private void ShowForSelection()
    {
        var reader = _view.Reader;
        var row = new WrapPanel();
        void Add(string icon, string name, string? key, Action act) => row.Children.Add(new ToolButton(icon, name, key, () =>
        {
            reader.OfferSelection(false);
            act();
            reader.KeyTarget.Focus();
        }));
        Add(Icons.Copy, "Copy", "Ctrl+C", () => _ = reader.CopyAsync());
        Add(Icons.Highlight, "Highlight", null, () => reader.MarkSelection(NoteKind.Highlight));
        Add(Icons.Underline, "Underline", null, () => reader.MarkSelection(NoteKind.Underline));
        Add(Icons.Strike, "Strike out", null, () => reader.MarkSelection(NoteKind.StrikeOut));
        // The keys go to the line that is open then.
        row.Children.Add(new ToolButton(Icons.EditText, "Change text", null, () =>
        {
            reader.OfferSelection(false);
            reader.KeyTarget.Focus();
            reader.ChangeSelection();
        }));
        Float(row, 4);
        HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Visibility = Visibility.Visible;
        Margin = default;
        Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        (_size, _ends) = (DesiredSize, reader.EndsOfSelection);
        PlaceBesideSelection();
    }

    private ((int Page, RectD Area) First, (int Page, RectD Area) Last)? _ends;
    private System.Windows.Size _size;

    /// <summary>Above the first line, or under the last one where there is no room above. It goes along when the page is scrolled.</summary>
    public void PlaceBesideSelection()
    {
        var reader = _view.Reader;
        if (!reader.OffersSelection || Child is null || _ends is not { } ends)
            return;
        const double gap = 8;
        double high = reader.ActualHeight, first = reader.OnScreen(ends.First.Page, 0, ends.First.Area.Top).Y, last = reader.OnScreen(ends.Last.Page, 0, ends.Last.Area.Bottom).Y;
        double above = first - gap - _size.Height, under = last + gap;
        bool isAbove = above >= gap, fitsUnder = under + _size.Height <= high;
        var (page, area) = isAbove || !fitsUnder ? ends.First : ends.Last;
        double middle = (reader.OnScreen(page, area.Left, 0).X + reader.OnScreen(page, area.Right, 0).X) / 2;
        Margin = new Thickness(Math.Clamp(middle - _size.Width / 2, gap, Math.Max(gap, reader.ActualWidth - _size.Width - 3 * gap)), isAbove ? above : fitsUnder ? Math.Max(0, under) : gap, 0, 0);
        // Out of sight together with the text.
        bool isSeen = first < high && last > 0;
        (Opacity, IsHitTestVisible) = (isSeen ? 1 : 0, isSeen);
    }

    /// <summary>For the text that is typed right now. New text is what the next one will look like.</summary>
    private void AddTyped(WrapPanel row, Reader.Written typed) => AddWritten(row, typed, made =>
    {
        if (_view.Reader.TypesNewText)
            (SettingsStore.Now.TextLook, SettingsStore.Now.TextSize, SettingsStore.Now.TextColor) = (made.Look, made.Size, made.Color);
        _view.Reader.TypedLook = made;
    });

    private void AddWritten(WrapPanel row, Reader.Written now, Action<Reader.Written> choose)
    {
        AddColors(row, PenColors, now.Color, color => choose(now with { Color = color }));
        row.Children.Add(Space());
        AddSizes(row, now.Size, size => choose(now with { Size = size }));
        AddLetters(row, now.Look, look => choose(now with { Look = look }));
    }

    /// <summary>For a line of the page that is open for changing. What is chosen here is on the page right away.</summary>
    private void AddLine(WrapPanel row, Reader.LineLook now)
    {
        var reader = _view.Reader;
        AddColors(row, PenColors, now.Color, color => reader.StyleLine(new TextStyle { Color = Ui.ToInk(color) }));
        row.Children.Add(Space());
        AddSizes(row, now.Size, size => reader.StyleLine(new TextStyle { Size = size }));
        var fonts = MenuSizes.Follow(new ComboBox { Width = 170, MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text, Margin = new Thickness(8, 0, 8, 0) });
        fonts.Items.Add(now.Family.Length > 0 ? now.Family : T("Font of the file"));
        foreach (var (_, name) in LetterNames)
            fonts.Items.Add(T(name));
        fonts.SelectedIndex = 0;
        fonts.SelectionChanged += (_, _) =>
        {
            if (fonts.SelectedIndex > 0)
                reader.StyleLine(new TextStyle { Kind = LetterNames[fonts.SelectedIndex - 1].Kind });
        };
        AutomationProperties.SetName(fonts, T("Font"));
        row.Children.Add(fonts);
        row.Children.Add(new ToolButton(Icons.Bold, "Bold", "Ctrl+B", reader.SwitchBold) { IsOn = now.IsBold, Margin = new Thickness(0, 0, 8, 0) });
        if (reader.IsInParagraph)
            row.Children.Add(new ToolButton(null, "Whole paragraph", clicked: () =>
            {
                reader.StylesParagraph = !reader.StylesParagraph;
                Again();
            }) { IsOn = reader.StylesParagraph, HasFrame = true });
    }

    public static readonly IReadOnlyList<(LetterKind Kind, string Name)> LetterNames = [(LetterKind.Plain, "Plain letters"), (LetterKind.Serif, "Book letters"), (LetterKind.Typewriter, "Typewriter")];

    private void AddLetters(WrapPanel row, TextLook now, Action<TextLook> choose)
    {
        void Choose(TextLook look)
        {
            choose(look);
            SettingsStore.Save();
            Again();
        }

        var box = MenuSizes.Follow(new ComboBox { Width = 140, MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text, Margin = new Thickness(8, 0, 8, 0) });
        foreach (var (_, name) in LetterNames)
            box.Items.Add(T(name));
        box.SelectedIndex = (int)now.Kind;
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex >= 0)
                Choose(now with { Kind = LetterNames[box.SelectedIndex].Kind });
        };
        AutomationProperties.SetName(box, T("Font"));
        row.Children.Add(box);
        row.Children.Add(new ToolButton(Icons.Bold, "Bold", clicked: () => Choose(now with { IsBold = !now.IsBold })) { IsOn = now.IsBold, Margin = new Thickness(0, 0, 8, 0) });
        foreach (var (side, icon, name) in ((TextSide, string, string)[])[(TextSide.Left, Icons.SideLeft, "Lines at the left"), (TextSide.Middle, Icons.SideMiddle, "Lines in the middle"), (TextSide.Right, Icons.SideRight, "Lines at the right")])
            row.Children.Add(new ToolButton(icon, name, clicked: () => Choose(now with { Side = side })) { IsOn = now.Side == side, Margin = new Thickness(0, 0, 4, 0) });
    }

    private void AddFill(WrapPanel row, bool now, Action<bool> choose) => row.Children.Add(new ToolButton(Icons.Fill, "Fill with the color", clicked: () =>
    {
        choose(!now);
        SettingsStore.Save();
        Again();
    }) { IsOn = now });

    private void AddLookOf(WrapPanel row, Note note)
    {
        AddColors(row, [.. ColorsFor(note.Kind).Select(color => color.Color)], $"#{note.Color.R:X2}{note.Color.G:X2}{note.Color.B:X2}", color => _view.Recolor(note, Ui.ToInk(color)), isMark: note.Kind == NoteKind.Highlight);
        if (note.Kind == NoteKind.Text)
        {
            row.Children.Add(Space());
            AddSizes(row, note.Size, size => _view.SetTextSize(note, size));
            AddLetters(row, note.Look, look => _view.SetLook(note, look));
        }

        if (Notes.HasThickness(note))
        {
            row.Children.Add(Space());
            AddWidths(row, note.Size, width => _view.SetThickness(note, width));
            if (note.Kind is NoteKind.Rectangle or NoteKind.Oval)
            {
                row.Children.Add(Space());
                AddFill(row, note.IsFilled, fills => _view.SetFill(note, fills));
            }
        }
    }

    private void Again()
    {
        if (_view.Reader.Tool == Tool.Select)
            ShowLook();
        else
            Show(_view.Reader.Tool);
    }

    private static FrameworkElement Space() => new Border { Width = 16 };

    private static TextBlock Hint(string text)
    {
        var hint = Ui.Text(T(text), quiet: true);
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.Margin = new Thickness(12, 0, 0, 0);
        return hint;
    }

    private ToolButton Switch(string icon, string name, Tool which, Tool now) =>
        new(icon, name, clicked: () => _view.Reader.Tool = which) { IsOn = which == now, Margin = new Thickness(0, 0, 4, 0) };

    private void AddColors(WrapPanel row, string[] colors, string chosen, Action<string> choose, bool isMark = false)
    {
        string[] names = isMark || colors == MarkColors ? MarkNames : PenNames;
        for (int i = 0; i < colors.Length; i++)
        {
            string color = colors[i];
            var dot = Dot(color);
            if (color != PenColors[0])
                dot.BorderBrush = Theme.Brush(Color.FromArgb(60, 140, 140, 140));
            row.Children.Add(new Swatch(dot, T(names[i]), color.Equals(chosen, StringComparison.OrdinalIgnoreCase), () => Choose(color)));
        }

        // What has another color shows it, so that nothing else has to look like the one that is chosen.
        bool isBlack = Ui.ToColor(chosen) is var c && Math.Max(c.R, Math.Max(c.G, c.B)) < 0x20;
        if (!isBlack && !colors.Contains(chosen, StringComparer.OrdinalIgnoreCase))
            row.Children.Add(new Swatch(Dot(chosen), chosen.ToUpperInvariant(), true, () => { }));
        var all = new Grid { Width = 18, Height = 18 };
        foreach (var (color, across, down) in ((string, HorizontalAlignment, VerticalAlignment)[])[(PenColors[1], HorizontalAlignment.Center, VerticalAlignment.Top), (PenColors[3], HorizontalAlignment.Left, VerticalAlignment.Bottom), (PenColors[2], HorizontalAlignment.Right, VerticalAlignment.Bottom)])
            all.Children.Add(new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Theme.Brush(Ui.ToColor(color)), HorizontalAlignment = across, VerticalAlignment = down });
        row.Children.Add(new Swatch(all, T("More colors"), false, () => ShowMoreColors(colors, chosen, Choose)));

        void Choose(string color)
        {
            choose(color);
            SettingsStore.Save();
            Again();
        }
    }

    private static Border Dot(string color) =>
        new() { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = Theme.Brush(Ui.ToColor(color)), BorderThickness = new Thickness(1), BorderBrush = Theme.Brush(Color.FromArgb(170, 140, 140, 140)) };

    private static readonly (string Color, string Name)[] MorePens =
    [
        ("#FFFFFF", "White"), ("#BDBDBD", "Light gray"), ("#757575", "Gray"), ("#424242", "Dark gray"), ("#8B0000", "Dark red"), ("#E91E63", "Pink"), ("#7A4B2A", "Brown"), ("#F2B600", "Yellow"),
        ("#6B7A1E", "Olive"), ("#2FA84F", "Light green"), ("#0F8B8D", "Teal"), ("#2EA7E0", "Light blue"), ("#12307A", "Dark blue")
    ];

    // Text under a mark has to stay readable, so all of them are light.
    private static readonly (string Color, string Name)[] MoreMarks =
        [("#FFF3A3", "Light yellow"), ("#CDEFA9", "Light green"), ("#A8F0D8", "Mint"), ("#BFE6FF", "Light blue"), ("#D3C4FF", "Purple"), ("#FFC9DD", "Light pink"), ("#FFD0A6", "Light orange"), ("#D9D9D9", "Light gray")];

    /// <summary>All colors in the place of the bar, so that nothing covers the page. Whoever types goes on with it afterwards.</summary>
    private void ShowMoreColors(string[] few, string chosen, Action<string> choose)
    {
        _view.Reader.GoOnTyping();
        bool isMark = few.SequenceEqual(MarkColors);
        var row = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, MinHeight = Sizes.ControlHeight };
        row.Children.Add(new ToolButton(Icons.Left, "Back", clicked: () => { _view.Reader.GoOnTyping(); Again(); }) { Margin = new Thickness(0, 0, 4, 0) });
        foreach (var (color, name) in (isMark ? MarkNames : PenNames).Zip(few, (name, color) => (color, name)).Concat(isMark ? MoreMarks : MorePens))
            row.Children.Add(new Swatch(Dot(color), T(name), color.Equals(chosen, StringComparison.OrdinalIgnoreCase), () => choose(color)));
        if (!isMark)
        {
            var box = new TextBox { Width = 104, MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text, Text = chosen.ToUpperInvariant(), MaxLength = 7, Margin = new Thickness(8, 0, 0, 0), ToolTip = T("Any color, as #RRGGBB") };
            AutomationProperties.SetName(box, T("Any color, as #RRGGBB"));
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    e.Handled = true;
                    _view.Reader.GoOnTyping();
                    Again();
                }
                else if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    string digits = box.Text.Trim().TrimStart('#');
                    if (digits.Length == 3)
                        digits = string.Concat(digits.Select(digit => new string(digit, 2)));
                    if (digits.Length != 6 || !digits.All(char.IsAsciiHexDigit))
                    {
                        _view.Say(T("A color has six digits from 0 to F, such as #0B57D0."));
                        return;
                    }

                    _view.Reader.GoOnTyping();
                    choose("#" + digits.ToUpperInvariant());
                }
            };
            row.Children.Add(box);
        }

        Child = row;
        if (_view.Reader.OffersSelection)
            PlaceBesideSelection();
    }

    public static readonly IReadOnlyList<double> TextSizes = [8, 9, 10, 11, 12, 14, 16, 18, 24, 32, 48];
    public static readonly IReadOnlyList<(double Width, string Name)> Widths = [(1, "Thin"), (2, "Medium"), (4, "Thick"), (8, "Very thick")];

    private void AddWidths(WrapPanel row, double now, Action<double> choose)
    {
        foreach (var (width, name) in Widths)
        {
            var line = new Border { Width = 18, Height = Math.Max(1.5, width), CornerRadius = new CornerRadius(width / 2) };
            line.SetResourceReference(BackgroundProperty, "TextFillColorPrimaryBrush");
            row.Children.Add(new Swatch(line, T(name), Math.Abs(now - width) < 0.01, () =>
            {
                choose(width);
                SettingsStore.Save();
                Again();
            }));
        }
    }

    private static void AddSizes(WrapPanel row, double now, Action<double> choose)
    {
        // One that was pulled larger has a size of its own.
        double[] sizes = [.. TextSizes.Append(now > 0 ? Math.Round(now, 1) : 12).Distinct().Order()];
        var box = MenuSizes.Follow(new ComboBox { Width = 84, MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text, IsEditable = true, IsTextSearchEnabled = false });
        foreach (double size in sizes)
            box.Items.Add(size.ToString(System.Globalization.CultureInfo.CurrentCulture));
        box.SelectedIndex = Math.Max(0, Array.FindIndex(sizes, size => size >= Math.Round(now, 1)));
        double chosen = sizes[box.SelectedIndex];
        // One of the list, or any other that is typed. While it is typed, "1" is not meant yet when it becomes "18".
        void Take()
        {
            bool isSize = double.TryParse(box.Text, System.Globalization.CultureInfo.CurrentCulture, out double size) && size is >= 1 and <= 400;
            if (!isSize || Math.Abs(size - chosen) < 0.01)
            {
                box.Text = chosen.ToString(System.Globalization.CultureInfo.CurrentCulture);
                return;
            }

            chosen = size;
            choose(size);
            SettingsStore.Save();
        }

        box.DropDownClosed += (_, _) => Take();
        box.LostKeyboardFocus += (_, _) => { if (!box.IsKeyboardFocusWithin && !box.IsDropDownOpen) Take(); };
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter || box.IsDropDownOpen)
                return;
            e.Handled = true;
            Take();
        };
        AutomationProperties.SetName(box, T("Text size"));
        // The keys are in the field inside of it, so that one needs the name too.
        box.Loaded += (_, _) => Name(box);
        static void Name(DependencyObject inside)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(inside); i++)
            {
                var child = VisualTreeHelper.GetChild(inside, i);
                if (child is System.Windows.Controls.TextBox field)
                    AutomationProperties.SetName(field, T("Text size"));
                else
                    Name(child);
            }
        }

        row.Children.Add(box);
    }

    private void AddBlackOut(WrapPanel row)
    {
        int count = _view.File.MarkCount;
        if (count == 0)
        {
            row.Children.Add(new IconView(Icons.BlackOut));
            row.Children.Add(Hint("Drag over what should go, or search for a word and mark all of them."));
            var find = new ToolButton(Icons.Search, "Search", "Ctrl+F", () => _view.ShowSearch(), showText: true) { Margin = new Thickness(12, 0, 0, 0) };
            row.Children.Add(find);
            return;
        }

        var apply = WindowParts.Answer(Ui.Count(count, "Black out 1 place", "Black out {0} places"), () => _ = _view.BlackOutAsync(), does: true);
        row.Children.Add(apply);
        row.Children.Add(new ToolButton(null, "Remove all marks", clicked: _view.File.ClearMarks) { HasFrame = true, Margin = new Thickness(8, 0, 0, 0) });
        row.Children.Add(Hint("Click a mark to take it away again."));
    }

    private void AddFields(WrapPanel row)
    {
        var reader = _view.Reader;
        var field = reader.Chosen?.What as FieldPlace;
        // They stay at their place and as they are while a field is chosen, so that nobody hits something else there.
        foreach (var (type, icon, name) in ((FieldType, string, string)[])[(FieldType.Text, Icons.TextBox, "Text field"), (FieldType.LongText, Icons.LongTextBox, "Several lines"), (FieldType.CheckBox, Icons.CheckBox, "Checkbox"), (FieldType.Dropdown, Icons.Dropdown, "Dropdown")])
            row.Children.Add(new ToolButton(icon, name, null, () => reader.NewField = type, showText: true) { IsOn = reader.NewField == type && field is null, Margin = new Thickness(0, 0, 4, 0) });
        if (field is null)
        {
            row.Children.Add(Hint("Draw where it should be, or click one to change it."));
            return;
        }

        TextBox Entry(string label, string text, double width)
        {
            var words = Ui.Text(T(label), quiet: true);
            words.VerticalAlignment = VerticalAlignment.Center;
            words.Margin = new Thickness(12, 0, 8, 0);
            var box = new TextBox { Text = text, Width = width, FontSize = Sizes.Text, ClearButtonEnabled = false };
            AutomationProperties.SetName(box, T(label));
            // They go into the next row together.
            row.Children.Add(new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Children = { words, box } });
            return box;
        }

        var name_ = Entry("Name", field.Name, 180);
        var choices = field.Kind is FieldKind.Combo or FieldKind.List ? Entry("Choices", string.Join(", ", field.Options.Select(option => option.Shown)), 260) : null;
        bool isKept = false;
        void Keep()
        {
            if (isKept)
                return;
            var options = choices?.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
            if (options is { Count: 0 } || options is not null && options.SequenceEqual(field.Options.Select(option => option.Shown)))
                options = null;
            if (name_.Text.Trim() is not { Length: > 0 } name || name == field.Name && options is null)
                return;
            isKept = true;
            reader.DescribeField(name, options);
        }

        foreach (var box in new[] { name_, choices }.OfType<TextBox>())
        {
            box.LostKeyboardFocus += (_, _) => Keep();
            box.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter)
                    return;
                e.Handled = true;
                Keep();
                reader.KeyTarget.Focus();
            };
        }

        row.Children.Add(new ToolButton(Icons.Copy, "Copy field", "Ctrl+C", reader.CopyField, showText: true) { Margin = new Thickness(12, 0, 0, 0) });
        row.Children.Add(new ToolButton(Icons.Delete, "Delete field", null, reader.DeletePiece, showText: true) { Margin = new Thickness(12, 0, 0, 0) });
    }

    private void AddCrop(WrapPanel row)
    {
        if (_view.Reader.CropArea is null)
        {
            row.Children.Add(Hint("Draw around what should stay."));
            row.Children.Add(new ToolButton(Icons.Crop, "Cut off white edges", null, () => _ = _view.CropWhiteAsync(), showText: true) { Margin = new Thickness(12, 0, 0, 0) });
            if (_view.IsCropped)
                row.Children.Add(new ToolButton(Icons.FullScreen, "Show whole pages again", null, _view.Uncrop, showText: true) { Margin = new Thickness(4, 0, 0, 0) });
            return;
        }

        row.Children.Add(WindowParts.Answer("Crop this page", () => _view.Crop(all: false), does: true));
        if (_view.File.PageCount > 1)
            row.Children.Add(new ToolButton(null, "Crop all pages", null, () => _view.Crop(all: true)) { HasFrame = true, Margin = new Thickness(8, 0, 0, 0) });
        row.Children.Add(Hint("The rest is hidden, and stays in the file. To remove it for good, use Black out."));
    }

    /// <summary>A color or a thickness to choose.</summary>
    private sealed class Swatch : ToolButton
    {
        public Swatch(FrameworkElement shown, string name, bool isChosen, Action clicked) : base(shown, name, clicked)
        {
            Width = Height = Sizes.ControlHeight;
            shown.HorizontalAlignment = HorizontalAlignment.Center;
            shown.VerticalAlignment = VerticalAlignment.Center;
            ToolTip = name;
            BorderThickness = new Thickness(2);
            if (isChosen)
                SetResourceReference(BorderBrushProperty, "AccentFillColorDefaultBrush");
            else
                BorderBrush = Brushes.Transparent;
            AutomationProperties.SetHelpText(this, isChosen ? T("On") : "");
        }
    }
}
