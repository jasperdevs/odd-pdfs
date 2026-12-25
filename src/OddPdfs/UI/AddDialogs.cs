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
using FlowDirection = System.Windows.FlowDirection;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace OddPdfs.UI;

/// <summary>Asks for one line of text, such as the name of a chapter.</summary>
internal sealed class TextDialog : Dialog
{
    private readonly TextBox _text;
    private string? _answer;

    private TextDialog(Window? owner, string title, string label, string text) : base(owner, title)
    {
        _text = Entry(text);
        Body.Children.Add(Labeled(label, _text, top: 0));
        var keep = WindowParts.Answer("Save", () => { _answer = _text.Text.Trim(); Close(); }, does: true);
        keep.IsDefault = true;
        _text.TextChanged += (_, _) => keep.IsEnabled = _text.Text.Trim().Length > 0;
        keep.IsEnabled = text.Trim().Length > 0;
        Build(null, WindowParts.Answer("Cancel", Close, cancels: true), keep);
        Loaded += (_, _) => { _text.Focus(); _text.SelectAll(); };
    }

    /// <summary>For tests, which answer by themselves.</summary>
    internal static Func<string, string, string?>? AnswerInstead { get; set; }

    public static string? Ask(Window? owner, string title, string label, string text)
    {
        if (AnswerInstead is not null)
            return AnswerInstead(title, text);
        var window = new TextDialog(owner, title, label, text);
        window.ShowDialog();
        return window._answer;
    }

    internal static TextDialog ForTest(Window? owner) => new(owner, "New chapter", "Name", "Watering");
}

/// <summary>Where a link leads.</summary>
internal sealed class LinkDialog : Dialog
{
    private readonly int _pages;
    private readonly ComboBox _kind;
    private readonly TextBox _address, _page;
    private readonly FrameworkElement _addressPart, _pagePart;
    private readonly Wpf.Ui.Controls.Button _save;
    private bool _isDone, _isRemoved;

    private LinkDialog(Window? owner, PageLink? link, int pages, int current) : base(owner, link is null ? "New link" : "Link")
    {
        _pages = pages;
        _kind = Choice(link is { Page: >= 0 } ? 1 : 0, "A web or email address", "A page of this file");
        _address = Entry(link?.Address ?? "", "example.com");
        _page = Entry((Math.Max(link?.Page ?? current, 0) + 1).ToString(System.Globalization.CultureInfo.CurrentCulture));
        _page.Width = 96;
        _page.HorizontalAlignment = HorizontalAlignment.Left;
        Body.Children.Add(Labeled("It leads to", _kind, top: 0));
        Body.Children.Add(_addressPart = Labeled("Address", _address));
        Body.Children.Add(_pagePart = Labeled("Page", _page));
        _save = WindowParts.Answer("Save", () => { _isDone = true; Close(); }, does: true);
        _save.IsDefault = true;
        _kind.SelectionChanged += (_, _) =>
        {
            Update();
            // Now it is clear what comes next.
            Dispatcher.BeginInvoke(() =>
            {
                var next = _kind.SelectedIndex == 0 ? _address : _page;
                next.Focus();
                next.SelectAll();
            });
        };
        _address.TextChanged += (_, _) => Update();
        _page.TextChanged += (_, _) => Update();
        var remove = link is null ? null : new ToolButton(Icons.Delete, "Remove link", null, () => { _isRemoved = true; Close(); }, showText: true);
        Build(remove, WindowParts.Answer("Cancel", Close, cancels: true), _save);
        Update();
        Loaded += (_, _) =>
        {
            var first = _kind.SelectedIndex == 0 ? _address : _page;
            first.Focus();
            first.SelectAll();
        };
    }

    private void Update()
    {
        bool isAddress = _kind.SelectedIndex == 0;
        _addressPart.Visibility = isAddress ? Visibility.Visible : Visibility.Collapsed;
        _pagePart.Visibility = isAddress ? Visibility.Collapsed : Visibility.Visible;
        _save.IsEnabled = isAddress ? Links.Address(_address.Text) is not null : Page is not null;
        Say(isAddress ? _address.Text.Trim().Any(char.IsWhiteSpace) ? Ui.T("An address has no spaces.") : "" : Page is null ? Ui.T("This file has the pages 1 to {0}.", _pages) : "");
    }

    private int? Page => int.TryParse(_page.Text, out int page) && page >= 1 && page <= _pages ? page - 1 : null;

    /// <summary>For tests, which answer by themselves.</summary>
    internal static Func<PageLink?, (string? Address, int? Page, bool IsRemoved)?>? AnswerInstead { get; set; }

    /// <returns>Null when nothing should change.</returns>
    public static (string? Address, int? Page, bool IsRemoved)? Ask(Window? owner, PageLink? link, int pages, int current)
    {
        if (AnswerInstead is not null)
            return AnswerInstead(link);
        var window = new LinkDialog(owner, link, pages, current);
        window.ShowDialog();
        if (window._isRemoved)
            return (null, null, true);
        return !window._isDone ? null : window._kind.SelectedIndex == 0 ? (Links.Address(window._address.Text), null, false) : (null, window.Page, false);
    }

    internal static LinkDialog ForTest(Window? owner) => new(owner, null, 8, 2);
}

/// <summary>A word in a frame, such as "Paid".</summary>
internal sealed class StampDialog : Dialog
{
    private const double Size = 26;
    private static readonly (string Words, string Color)[] Usual =
        [("Approved", "#137A3F"), ("Paid", "#137A3F"), ("Received", "#0B57D0"), ("Copy", "#0B57D0"), ("Draft", "#B45309"), ("Confidential", "#C2141B"), ("Not valid", "#C2141B"), ("Final", "#000000")];
    internal static readonly (string Color, string Name)[] Inks = [("#137A3F", "Green"), ("#0B57D0", "Blue"), ("#C2141B", "Red"), ("#B45309", "Orange"), ("#000000", "Black")];

    private readonly TextBox _words;
    private readonly System.Windows.Controls.CheckBox _date = Check("With the date"), _name = Check("With your name");
    private readonly StackPanel _inks = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
    private readonly Preview _preview = new() { Height = 96, Margin = new Thickness(0, 16, 0, 0) };
    private readonly Wpf.Ui.Controls.Button _use;
    private string _color = Usual[0].Color;
    private bool _isDone;

    private StampDialog(Window? owner) : base(owner, "Stamp", 460)
    {
        // The words begin where everything below them begins.
        var usual = new WrapPanel { Margin = new Thickness(-11, 0, 0, 0) };
        _words = Entry(T(Usual[0].Words));
        foreach (var (words, color) in Usual)
            usual.Children.Add(new ToolButton(null, words, clicked: () => { _color = color; _words.Text = T(words); Update(); }) { HasFrame = true, Margin = new Thickness(0, 0, 4, 4) });
        Body.Children.Add(usual);
        Body.Children.Add(Labeled("Words on the stamp", _words, top: 8));
        Body.Children.Add(_inks);
        _date.IsChecked = SettingsStore.Now.StampsDate;
        _name.IsChecked = SettingsStore.Now.StampsName;
        _name.Visibility = SettingsStore.Now.Author.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var box in (System.Windows.Controls.CheckBox[])[_date, _name])
        {
            box.Checked += (_, _) => Update();
            box.Unchecked += (_, _) => Update();
            Body.Children.Add(box);
        }

        Body.Children.Add(_preview);
        _use = WindowParts.Answer("Use it", () => { _isDone = true; Close(); }, does: true);
        _use.IsDefault = true;
        _words.TextChanged += (_, _) => Update();
        Build(null, WindowParts.Answer("Cancel", Close, cancels: true), _use);
        Update();
        Loaded += (_, _) => { _words.Focus(); _words.SelectAll(); };
    }

    private string Below => string.Join(", ", new[] { _date.IsChecked == true ? DateTime.Now.ToString("d", System.Globalization.CultureInfo.CurrentCulture) : "", _name.IsChecked == true ? SettingsStore.Now.Author : "" }.Where(part => part.Length > 0));

    private void Update()
    {
        _inks.Children.Clear();
        foreach (var (color, name) in Inks)
            _inks.Children.Add(new ColorButton(color, T(name), color == _color, () => { _color = color; Update(); }));
        (_preview.Words, _preview.Below, _preview.Color) = (_words.Text.Trim(), Below, _color);
        _preview.InvalidateVisual();
        _use.IsEnabled = _words.Text.Trim().Length > 0;
    }

    public static void Open(FileView view)
    {
        if (!view.File.May(Rights.Annotate))
            return;
        var window = new StampDialog(view.File.Window);
        window.ShowDialog();
        if (!window._isDone)
            return;
        (SettingsStore.Now.StampsDate, SettingsStore.Now.StampsName) = (window._date.IsChecked == true, window._name.IsChecked == true);
        SettingsStore.Save();
        Take(view, window._words.Text.Trim(), window.Below, window._color);
    }

    internal static void Take(FileView view, string words, string below, string color)
    {
        if (view.IsOrganizing)
            view.Organize(false);
        var (width, height) = Notes.StampSize(words, below, Size);
        view.Reader.Take(new Placeable("Stamp", height / width, width, (drawing, area) => Draw(drawing, area, words, below, color, 96), (edit, page, shape, area) =>
            Notes.StampWords(edit, page, shape, area.Middle, words, below, Ui.ToInk(color), Size * area.Width / width, SettingsStore.Now.Author)));
    }

    internal static StampDialog ForTest(Window? owner) => new(owner);

    /// <summary>As it will be on the page. The engine writes it the same way.</summary>
    private static void Draw(DrawingContext drawing, Rect area, string words, string below, string color, double pixels)
    {
        var (width, _) = Notes.StampSize(words, below, Size);
        double unit = area.Width / width, size = Size * unit, line = size / 11;
        var ink = Theme.Brush(Ui.ToColor(color));
        drawing.DrawRoundedRectangle(null, new Pen(ink, line), Rect.Inflate(area, -line, -line), size * 0.22, size * 0.22);
        void Say(string text, double at, double middle)
        {
            var shown = new FormattedText(text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new System.Windows.Media.FontFamily("Helvetica, Arial, Liberation Sans, Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), Math.Max(1, at), ink, pixels / 96);
            drawing.DrawText(shown, new Point(area.X + (area.Width - shown.Width) / 2, area.Y + middle - shown.Height / 2));
        }

        Say(words, size, below.Length > 0 ? size * 0.75 : area.Height / 2);
        if (below.Length > 0)
            Say(below, size * 0.42, area.Height - size * 0.55);
    }

    private sealed class Preview : FrameworkElement
    {
        public string Words = "", Below = "", Color = "";

        protected override void OnRender(DrawingContext drawing)
        {
            drawing.DrawRoundedRectangle(Brushes.White, null, new Rect(RenderSize), 6, 6);
            if (Words.Length == 0)
                return;
            var (width, height) = Notes.StampSize(Words, Below, Size);
            double scale = Math.Min(1.4, Math.Min((RenderSize.Width - 32) / width, (RenderSize.Height - 24) / height));
            Draw(drawing, new Rect((RenderSize.Width - width * scale) / 2, (RenderSize.Height - height * scale) / 2, width * scale, height * scale), Words, Below, Color, 96);
        }
    }
}
