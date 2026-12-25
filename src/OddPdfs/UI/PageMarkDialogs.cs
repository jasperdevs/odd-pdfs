using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddPdfs.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddSnap.Services;
using OddSnap.UI;
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using Pen = System.Windows.Media.Pen;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace OddPdfs.UI;

/// <summary>A page as it will be, drawn by the same code that will change the file.</summary>
internal sealed class PagePreview : FrameworkElement
{
    private BitmapSource? _image;
    private Func<int, int, BitmapSource?>? _next;
    private bool _isDrawing;

    public PagePreview()
    {
        Width = 268;
        Height = 348;
        VerticalAlignment = VerticalAlignment.Top;
        LocalizationService.SetIsLeftToRight(this, true);
        AutomationProperties.SetName(this, Ui.T("How the page will look"));
    }

    /// <summary>Whether what is shown is the newest.</summary>
    public bool IsReady => !_isDrawing && _image is not null;

    /// <summary>Draws it in the background. Only the newest one counts, so typing never waits.</summary>
    /// <param name="draw">Gets the width and the height it has to fit in, in pixels.</param>
    public async void Show(Func<int, int, BitmapSource?> draw)
    {
        _next = draw;
        if (_isDrawing)
            return;
        _isDrawing = true;
        try
        {
            while (_next is { } now)
            {
                _next = null;
                double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX * UiScale.Current;
                int width = (int)(Width * dpi), height = (int)(Height * dpi);
                try
                {
                    _image = await Task.Run(() => now(width, height)) ?? _image;
                }
                catch (Exception ex) when (ex is ObjectDisposedException or PdfFormatException or IOException or InvalidOperationException or ArgumentException or OutOfMemoryException)
                {
                    AppDiagnostics.LogWarning("preview", ex.Message);
                }

                InvalidateVisual();
            }
        }
        finally
        {
            _isDrawing = false;
        }
    }

    public static BitmapSource Draw(PdfView view, int page, int width, int height)
    {
        var size = view.GetSize(page);
        double scale = Math.Min(width / size.Width, height / size.Height);
        int wide = Math.Max(1, (int)(size.Width * scale)), tall = Math.Max(1, (int)(size.Height * scale));
        var pixels = new byte[wide * tall * 4];
        view.Draw(page, scale, 0, 0, wide, tall, pixels);
        var image = BitmapSource.Create(wide, tall, 96, 96, PixelFormats.Bgr32, null, pixels, wide * 4);
        image.Freeze();
        return image;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (_image is null)
            return;
        double scale = Math.Min(RenderSize.Width / _image.PixelWidth, RenderSize.Height / _image.PixelHeight), width = _image.PixelWidth * scale, height = _image.PixelHeight * scale;
        var area = new Rect((RenderSize.Width - width) / 2, 0, width, height);
        drawing.DrawImage(_image, area);
        drawing.DrawRectangle(null, new Pen(Theme.Brush(System.Windows.Media.Color.FromArgb(70, 128, 128, 128)), 1), area);
    }
}

/// <summary>What page numbers, headers, and watermarks have in common: settings on one side, and the page on the other.</summary>
internal abstract class PageMarkDialog : Dialog
{
    private readonly MarkKind _kind;
    private readonly string _name;
    private readonly PagePreview _preview = new();
    private readonly TextBox _pages = Entry("", "All, or 1-3, 5");
    private readonly System.Windows.Controls.CheckBox _skips = Check("Not on the first of these pages");
    private readonly ToolButton _remove;
    private Wpf.Ui.Controls.Button _use = null!;
    private int _overWords = -1;

    /// <summary>A file with only the page that is shown, so that a preview is as quick in a book as in a letter.</summary>
    private PdfDocument? _one;
    private int _onePage = -1;

    /// <summary>The lines of that page, for seeing whether something would be written over them.</summary>
    private List<(PageShape Shape, IReadOnlyList<RectD> Lines)> _words = [];
    private List<int> _lookedAt = [];
    private readonly object _gate = new();
    private bool _isClosed;

    protected FileView View { get; }
    protected StackPanel Choices { get; } = new() { Margin = new Thickness(0, 0, 24, 0) };

    protected PageMarkDialog(FileView view, string title, MarkKind kind) : base(view.File.Window, title, 700)
    {
        (View, _kind, _name) = (view, kind, T(title));
        _remove = new ToolButton(Icons.Delete, "Take it off again", null, Remove, showText: true);
        Closed += (_, _) => Task.Run(() =>
        {
            lock (_gate)
            {
                _isClosed = true;
                _one?.Dispose();
                _one = null;
            }
        });
    }

    /// <summary>What can be chosen in this window, and under which name the file keeps it.</summary>
    protected virtual IEnumerable<(string Name, System.Windows.Controls.Control Box)> Kept => [("pages", _pages), ("skips", _skips)];

    /// <summary>What is chosen without a box.</summary>
    protected virtual IEnumerable<(string Name, string Value)> KeptToo => [];
    protected virtual void TakeToo(IReadOnlyDictionary<string, string> known) { }

    private string KeptChoices() => string.Join('&', Kept.Select(one => one.Name + "=" + Uri.EscapeDataString(one.Box switch
    {
        System.Windows.Controls.TextBox box => box.Text,
        ComboBox box => box.SelectedIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
        System.Windows.Controls.CheckBox box => box.IsChecked == true ? "1" : "",
        _ => ""
    })).Concat(KeptToo.Select(one => one.Name + "=" + Uri.EscapeDataString(one.Value))));

    /// <summary>Whoever corrects something finds it as it was, and doesn't begin again.</summary>
    private void TakeKept()
    {
        var document = View.File.Document;
        if (PageMarks.ChoicesOf(document.File, document.PageList, _kind) is not { } kept)
            return;
        var known = kept.Split('&').Select(one => one.Split('=', 2)).Where(one => one.Length == 2).GroupBy(one => one[0]).ToDictionary(one => one.Key, one => Uri.UnescapeDataString(one.First()[1]));
        foreach (var (name, box) in Kept)
        {
            if (!known.TryGetValue(name, out string? value))
                continue;
            if (box is System.Windows.Controls.TextBox text)
                text.Text = value;
            else if (box is ComboBox choice && int.TryParse(value, out int index) && index >= 0 && index < choice.Items.Count)
                choice.SelectedIndex = index;
            else if (box is System.Windows.Controls.CheckBox check)
                check.IsChecked = value == "1";
        }

        TakeToo(known);
    }

    /// <summary>The last thing that the constructor of a dialog does.</summary>
    protected void Finish()
    {
        TakeKept();
        Choices.Children.Add(Labeled("Pages", _pages));
        Choices.Children.Add(_skips);
        var both = new Grid();
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_preview, 1);
        both.Children.Add(Choices);
        both.Children.Add(_preview);
        Body.Children.Add(both);
        _pages.TextChanged += (_, _) => Update();
        _skips.Checked += (_, _) => Update();
        _skips.Unchecked += (_, _) => Update();
        _use = WindowParts.Answer("Put on the pages", Use, does: true);
        _use.IsDefault = true;
        var document = View.File.Document;
        _remove.Visibility = PageMarks.Has(document.File, document.PageList).HasFlag(_kind) ? Visibility.Visible : Visibility.Collapsed;
        Build(WindowParts.Row(4, CopyAsCommand(Command), _remove), WindowParts.Answer("Cancel", Close, cancels: true), _use);
        Update();
    }

    /// <summary>What was chosen, or null while something is missing.</summary>
    protected abstract MarkOptions? Options();

    /// <summary>The same for the command, without the file.</summary>
    protected abstract IEnumerable<string> Words();

    protected abstract string CommandName { get; }

    /// <summary>For tests.</summary>
    internal bool IsReady => _preview.IsReady;
    internal void RemoveForTest() => Remove();

    private string? Command() => View.File.Document.Path is { } path && Options() is not null
        ? Copied.Marks(CommandName, path, [.. Words(), .. _pages.Text.Trim().Length > 0 ? ["--pages", string.Concat(_pages.Text.Where(letter => letter != ' '))] : (string[])[], .. Skips ? ["--not-first"] : (string[])[]])
        : null;

    private bool Skips => _skips.IsChecked == true && _kind != MarkKind.Watermark;
    private List<int>? Wanted => _pages.Text.Trim().Length == 0 ? [.. Enumerable.Range(0, View.File.PageCount)] : PageRanges.Read(_pages.Text, View.File.PageCount)?.Distinct().Order().ToList();

    private MarkOptions Filled(MarkOptions options) => options with
    {
        SkipFirst = Skips,
        Choices = KeptChoices(),
        Date = DateTime.Now.ToString("d", System.Globalization.CultureInfo.CurrentCulture),
        File = Path.GetFileNameWithoutExtension(View.File.Title),
    };

    protected void Update()
    {
        if (_use is null)
            return;
        _skips.Visibility = _kind == MarkKind.Watermark ? Visibility.Collapsed : Visibility.Visible;
        var on = Wanted;
        var options = Options();
        var shown = on is null ? [] : Skips ? on.Skip(1).ToList() : on;
        _use.IsEnabled = options is not null && shown.Count > 0;
        void Tell() => Say(on is null ? T("These page numbers don't fit this file.") : _overWords >= 0 && _use.IsEnabled ? Ui.T("There are words in this place on page {0} already. Choose another place or distance.", _overWords + 1) : "");
        Tell();
        int page = shown.Count == 0 || shown.Contains(View.Reader.CurrentPage) ? View.Reader.CurrentPage : shown[0];
        MarkOptions? preview = null;
        if (options is not null && shown.Count > 0)
        {
            // The preview has one page, so it is told what the numbers are.
            int first = options.FirstNumber ?? on![0] + 1, last = first + View.File.PageCount - 1 - on![0];
            string Put(string text) => text.Replace("{pages}", last.ToString(System.Globalization.CultureInfo.InvariantCulture));
            MarkText All(MarkText texts) => new(Put(texts.Left), Put(texts.Middle), Put(texts.Right));
            preview = Filled(options) with { SkipFirst = false, FirstNumber = first + page - on[0], Header = All(options.Header), Footer = All(options.Footer), Text = Put(options.Text) };
        }

        var document = View.File.Document;
        List<int> looked = [.. shown.OrderBy(one => one != page).Take(12)];
        _preview.Show((width, height) =>
        {
            lock (_gate)
            {
                if (_isClosed)
                    return null;
                if (_onePage != page || _one is null)
                {
                    _one?.Dispose();
                    var from = document.Copy();
                    _one = PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, from, [page])));
                    _onePage = page;
                    // What is there of this kind makes room for the new one.
                    _one.Change("", edit => PageMarks.Remove(edit, _one.PageList, _kind));
                }

                int over = preview is null || _kind == MarkKind.Watermark ? -1 : FirstOver(document, preview, looked);
                if (over != _overWords)
                {
                    _overWords = over;
                    Dispatcher.BeginInvoke(Update);
                }

                if (preview is null)
                    return PagePreview.Draw(_one.View, 0, width, height);
                _one.Change("", edit => PageMarks.Add(edit, _one.PageList, _one.View.GetShape, [0], preview));
                try
                {
                    return PagePreview.Draw(_one.View, 0, width, height);
                }
                finally
                {
                    _one.Undo();
                }
            }
        });
    }

    /// <summary>The first page where the words would lie on others. A cover is often empty there, so more pages than the one in the preview are looked at.</summary>
    private int FirstOver(PdfDocument document, MarkOptions options, List<int> pages)
    {
        if (!pages.SequenceEqual(_lookedAt))
        {
            var from = document.Copy();
            using var some = PdfDocument.Create((edit, all) => all.AddRange(Pages.Import(edit, from, pages)));
            some.Change("", edit => PageMarks.Remove(edit, some.PageList, _kind));
            _words = [.. pages.Select((_, i) =>
            {
                var text = some.View.GetText(i);
                return (some.View.GetShape(i), text.LinesOf(0, text.Text.Length));
            })];
            _lookedAt = pages;
        }

        for (int i = 0; i < pages.Count; i++)
            if (PageMarks.PlacesOf(_words[i].Shape, options, pages[i] + 1).Any(place => _words[i].Lines.Any(words => words.Grow(-0.1 * words.Height).Touches(place))))
                return pages[i];
        return -1;
    }

    private void Use()
    {
        if (Options() is not { } options || Wanted is not { Count: > 0 } on)
            return;
        Close();
        var file = View.File;
        file.StraightenView();
        options = Filled(options);
        var view = file.Document.View;
        if (file.Edit(_name, (edit, pages) => PageMarks.Add(edit, pages, view.GetShape, on, options)))
        {
            // Somebody who corrects only some pages may think that it is gone from the others.
            string changed = Ui.Count(on.Count - (Skips ? 1 : 0), "1 page changed", "{0} pages changed");
            var others = Enumerable.Range(0, file.PageCount).Except(on).Select(page => file.Document.PageList[page]);
            View.Say(PageMarks.Has(file.Document.File, others).HasFlag(_kind) ? Ui.T("{0}. The other pages keep what they had.", changed) : changed);
        }
    }

    private void Remove()
    {
        Close();
        int count = 0;
        if (View.File.Edit("Take it off again", (edit, pages) => count = PageMarks.Remove(edit, pages, _kind)))
            View.Say(Ui.Count(count, "Taken off 1 page", "Taken off {0} pages"));
    }

    protected static bool MayOpen(FileView view) => view.File.MayStart(Rights.Change);
    protected static ComboBox SizeChoice() => Choice(1, "Small", "Normal", "Large", "Very large");
    protected static ComboBox DistanceChoice() => Choice(1, "Near the edge", "Usual", "Further in", "Far in");
    /// <summary>In points. Null leaves it to what is usual on a page of this size.</summary>
    protected static double? DistanceOf(ComboBox box) => ((double?[])[18, null, 54, 80])[Math.Max(0, box.SelectedIndex)];
    protected static string[] DistanceWords(ComboBox box) => DistanceOf(box) is { } distance ? ["--distance", Number(distance)] : [];
    protected static double SizeOf(ComboBox box) => ((double[])[8, 10, 12, 16])[Math.Max(0, box.SelectedIndex)];
    protected static string Number(double value) => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Page numbers.</summary>
internal sealed class PageNumberDialog : PageMarkDialog
{
    private static readonly string[] Places = ["bottom", "bottom-left", "bottom-right", "top", "top-left", "top-right"];
    private readonly ComboBox _place = Choice(0, "At the bottom, in the middle", "At the bottom left", "At the bottom right", "At the top, in the middle", "At the top left", "At the top right"), _kind = Choice(0), _size = SizeChoice(), _distance = DistanceChoice();
    private readonly TextBox _first = Entry("", "As in the file");
    private readonly string[] _texts = ["{page}", Ui.T("Page {0}", "{page}"), "{page} / {pages}", Ui.T("Page {0} of {1}", "{page}", "{pages}")];

    private PageNumberDialog(FileView view) : base(view, "Page numbers", MarkKind.PageNumbers)
    {
        string count = view.File.PageCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (string text in _texts)
            _kind.Items.Add(text.Replace("{pages}", count).Replace("{page}", "1"));
        _kind.SelectedIndex = 0;
        Choices.Children.Add(Labeled("Place", _place, top: 0));
        Choices.Children.Add(Labeled("Look", _kind));
        Choices.Children.Add(Labeled("Size", _size));
        Choices.Children.Add(Labeled("Distance from the edge", _distance));
        Choices.Children.Add(Labeled("The first of these pages has the number", _first));
        foreach (var box in (ComboBox[])[_place, _kind, _size, _distance])
            box.SelectionChanged += (_, _) => Update();
        _first.TextChanged += (_, _) => Update();
        Finish();
        Loaded += (_, _) => _place.Focus();
    }

    protected override string CommandName => "page-numbers";
    protected override IEnumerable<(string, System.Windows.Controls.Control)> Kept => [.. base.Kept, ("place", _place), ("look", _kind), ("size", _size), ("distance", _distance), ("first", _first)];
    private int? First => int.TryParse(_first.Text.Trim(), out int number) && number is >= 0 and <= 1_000_000 ? number : null;

    protected override MarkOptions? Options()
    {
        if (_first.Text.Trim().Length > 0 && First is null)
            return null;
        string text = _texts[Math.Max(0, _kind.SelectedIndex)], place = Places[Math.Max(0, _place.SelectedIndex)];
        var mark = place.EndsWith("-left", StringComparison.Ordinal) ? new MarkText(Left: text) : place.EndsWith("-right", StringComparison.Ordinal) ? new MarkText(Right: text) : new MarkText(Middle: text);
        var options = new MarkOptions(MarkKind.PageNumbers) { Size = SizeOf(_size), Distance = DistanceOf(_distance), FirstNumber = First };
        return place.StartsWith("top", StringComparison.Ordinal) ? options with { Header = mark } : options with { Footer = mark };
    }

    protected override IEnumerable<string> Words() => ["--place", Places[Math.Max(0, _place.SelectedIndex)], "--text", _texts[Math.Max(0, _kind.SelectedIndex)], "--size", Number(SizeOf(_size)), .. DistanceWords(_distance), .. First is { } first ? ["--first", first.ToString(System.Globalization.CultureInfo.InvariantCulture)] : (string[])[]];

    public static void Open(FileView view)
    {
        if (MayOpen(view))
            new PageNumberDialog(view).ShowDialog();
    }

    internal static PageNumberDialog ForTest(FileView view) => new(view);
    internal void UseForTest(int place, int kind, string first) => (_place.SelectedIndex, _kind.SelectedIndex, _first.Text) = (place, kind, first);
}

/// <summary>The same words at the top or the bottom of every page.</summary>
internal sealed class HeaderFooterDialog : PageMarkDialog
{
    private static readonly string[] Names = ["--header-left", "--header", "--header-right", "--footer-left", "--footer", "--footer-right"];
    private readonly TextBox[] _texts = [.. Enumerable.Range(0, 6).Select(place => Entry("", ((string[])["Left", "In the middle", "Right"])[place % 3]))];
    private readonly ComboBox _size = SizeChoice(), _distance = DistanceChoice();
    private TextBox _last;

    private HeaderFooterDialog(FileView view) : base(view, "Header and footer", MarkKind.HeaderFooter)
    {
        _last = _texts[0];
        for (int edge = 0; edge < 2; edge++)
        {
            var three = new StackPanel();
            for (int i = 0; i < 3; i++)
            {
                var box = _texts[edge * 3 + i];
                box.Margin = new Thickness(0, 0, 0, 4);
                AutomationProperties.SetName(box, $"{T(edge == 0 ? "At the top" : "At the bottom")}, {T(((string[])["Left", "In the middle", "Right"])[i])}");
                box.GotKeyboardFocus += (_, _) => _last = box;
                box.TextChanged += (_, _) => Update();
                three.Children.Add(box);
            }

            Choices.Children.Add(Labeled(edge == 0 ? "At the top" : "At the bottom", three, edge == 0 ? 0 : 8));
        }

        var fills = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var (name, sign) in ((string, string)[])[("Page number", "{page}"), ("Number of pages", "{pages}"), ("Date", "{date}"), ("Name of the file", "{file}")])
            fills.Children.Add(new ToolButton(null, name, clicked: () => Insert(sign)) { HasFrame = true, ToolTip = T("Puts it where you type"), Margin = new Thickness(0, 0, 4, 4) });
        Choices.Children.Add(fills);
        Choices.Children.Add(Labeled("Size", _size, top: 8));
        Choices.Children.Add(Labeled("Distance from the edge", _distance));
        _size.SelectionChanged += (_, _) => Update();
        _distance.SelectionChanged += (_, _) => Update();
        Finish();
        Loaded += (_, _) => _texts[0].Focus();
    }

    private void Insert(string sign)
    {
        var box = _last;
        int place = Math.Clamp(box.CaretIndex, 0, box.Text.Length);
        box.Text = box.Text.Insert(place, sign);
        box.Focus();
        box.CaretIndex = place + sign.Length;
    }

    protected override string CommandName => "header-footer";
    protected override IEnumerable<(string, System.Windows.Controls.Control)> Kept => [.. base.Kept, .. _texts.Select((box, i) => (Names[i][2..], (System.Windows.Controls.Control)box)), ("size", _size), ("distance", _distance)];

    protected override MarkOptions? Options()
    {
        string Of(int place) => _texts[place].Text.Trim();
        MarkText top = new(Of(0), Of(1), Of(2)), bottom = new(Of(3), Of(4), Of(5));
        if (top.IsEmpty && bottom.IsEmpty)
            return null;
        return new MarkOptions(MarkKind.HeaderFooter) { Header = top, Footer = bottom, Size = SizeOf(_size), Distance = DistanceOf(_distance) };
    }

    protected override IEnumerable<string> Words() => [.. Enumerable.Range(0, 6).Where(place => _texts[place].Text.Trim().Length > 0).SelectMany(place => (string[])[Names[place], _texts[place].Text.Trim()]), "--size", Number(SizeOf(_size)), .. DistanceWords(_distance)];

    public static void Open(FileView view)
    {
        if (MayOpen(view))
            new HeaderFooterDialog(view).ShowDialog();
    }

    internal static HeaderFooterDialog ForTest(FileView view, params string[] texts)
    {
        var made = new HeaderFooterDialog(view);
        foreach (var (text, box) in texts.Zip(made._texts))
            box.Text = text;
        return made;
    }
}

/// <summary>Large, pale words or a picture across every page.</summary>
internal sealed class WatermarkDialog : PageMarkDialog
{
    private static readonly double[] Strengths = [0.1, 0.2, 0.4, 0.7];
    private readonly TextBox _words = Entry(Ui.T("Draft"));
    private readonly ComboBox _turn = Choice(0, "Slanted", "Level"), _strength = Choice(1, "Very pale", "Pale", "Clear", "Strong");
    private readonly System.Windows.Controls.CheckBox _behind = Check("Behind what is on the page");
    private readonly StackPanel _inks = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
    private readonly ToolButton _takePicture;
    private string _color = "#000000";
    private (byte[] Data, string Path)? _picture;

    private WatermarkDialog(FileView view) : base(view, "Watermark", MarkKind.Watermark)
    {
        var usual = new WrapPanel();
        foreach (string words in (string[])["Draft", "Copy", "Confidential", "Sample"])
            usual.Children.Add(new ToolButton(null, words, clicked: () => { _picture = null; _words.Text = T(words); Look(); }) { HasFrame = true, Margin = new Thickness(0, 0, 4, 4) });
        _takePicture = new ToolButton(Icons.Picture, "A picture...", null, ChoosePicture, showText: true);
        usual.Children.Add(_takePicture);
        Choices.Children.Add(usual);
        Choices.Children.Add(Labeled("Words", _words, top: 4));
        Choices.Children.Add(_inks);
        Choices.Children.Add(Labeled("Direction", _turn, top: 8));
        Choices.Children.Add(Labeled("Strength", _strength));
        Choices.Children.Add(_behind);
        _words.TextChanged += (_, _) => { if (_words.Text.Length > 0) _picture = null; Look(); };
        _turn.SelectionChanged += (_, _) => Update();
        _strength.SelectionChanged += (_, _) => Update();
        _behind.Checked += (_, _) => Update();
        _behind.Unchecked += (_, _) => Update();
        Finish();
        Look();
        Loaded += (_, _) => { _words.Focus(); _words.SelectAll(); };
    }

    private void Look()
    {
        _inks.Children.Clear();
        foreach (var (color, name) in StampDialog.Inks)
            _inks.Children.Add(new ColorButton(color, T(name), color == _color, () => { _color = color; Look(); }));
        _inks.Visibility = _picture is null ? Visibility.Visible : Visibility.Collapsed;
        _takePicture.IsOn = _picture is not null;
        Update();
    }

    private void ChoosePicture()
    {
        if (FilePicking.Open(this, "Add a picture", many: false, documents: false).FirstOrDefault() is not { } path || Signing.ReadPicture(this, path) is not { } picture)
            return;
        _words.Text = "";
        _picture = (picture.Data, path);
        _turn.SelectedIndex = 1;
        Look();
    }

    protected override string CommandName => "watermark";
    protected override IEnumerable<(string, System.Windows.Controls.Control)> Kept => [.. base.Kept, .. _picture is null ? [("words", _words)] : (IEnumerable<(string, System.Windows.Controls.Control)>)[], ("turn", _turn), ("strength", _strength), ("behind", _behind)];
    protected override IEnumerable<(string, string)> KeptToo => _picture is null ? [("color", _color)] : [("picture", "1")];

    protected override void TakeToo(IReadOnlyDictionary<string, string> known)
    {
        if (known.TryGetValue("color", out string? color) && StampDialog.Inks.Any(ink => ink.Item1 == color))
            _color = color;
        var document = View.File.Document;
        if (known.ContainsKey("words") || PageMarks.PictureOf(document.File, document.View, document.PageList) is not { } data)
            return;
        _words.Text = "";
        // Where it came from is not in the file, so a command gets a name to fill in.
        _picture = (data, "picture.png");
    }

    private string Text => _words.Text.Trim();

    protected override MarkOptions? Options() => _picture is null && Text.Length == 0 ? null : new MarkOptions(MarkKind.Watermark)
    {
        Text = Text,
        Picture = _picture?.Data,
        Angle = _turn.SelectedIndex == 1 ? 0 : 45,
        Strength = Strengths[Math.Max(0, _strength.SelectedIndex)],
        Fill = _picture is null ? 0.8 : 0.5,
        Behind = _behind.IsChecked == true,
        Color = Ui.ToInk(_color),
    };

    protected override IEnumerable<string> Words() => [.. _picture is { } picture ? ["--picture", picture.Path] : (string[])["--text", Text, "--color", _color], "--turn", _turn.SelectedIndex == 1 ? "0" : "45",
        "--strength", Number(Strengths[Math.Max(0, _strength.SelectedIndex)] * 100), .. _behind.IsChecked == true ? ["--behind"] : (string[])[]];

    public static void Open(FileView view)
    {
        if (MayOpen(view))
            new WatermarkDialog(view).ShowDialog();
    }

    internal static WatermarkDialog ForTest(FileView view) => new(view);

    internal (string Words, string Color, byte[]? Picture) ForTest(string? color = null, byte[]? picture = null)
    {
        if (color is not null)
            _color = color;
        if (picture is not null)
            (_words.Text, _picture) = ("", (picture, "Logo.jpg"));
        Look();
        return (Text, _color, _picture?.Data);
    }
}

/// <summary>Several pages on a sheet, or a booklet, as a new file.</summary>
internal sealed class SheetsDialog : Dialog
{
    private readonly FileView _view;
    private readonly PagePreview _preview = new();
    private readonly ComboBox _per = Choice(0, "2 pages on each sheet", "4 pages on each sheet", "6 pages on each sheet", "9 pages on each sheet", "16 pages on each sheet", "A booklet to fold"), _paper = Choice(0, "Like the file", "A4", "Letter");
    private readonly System.Windows.Controls.CheckBox _frames = Check("A line around each page");
    private readonly TextBox _pages = Entry("", "All, or 1-3, 5");
    private readonly Wpf.Ui.Controls.Button _make;
    private bool _isClosed;

    private SheetsDialog(FileView view) : base(view.File.Window, "Several pages on a sheet", 700)
    {
        _view = view;
        var choices = new StackPanel { Margin = new Thickness(0, 0, 24, 0), Children = { Labeled("Sheets", _per, top: 0), Labeled("Paper", _paper), Labeled("Pages", _pages), _frames } };
        var both = new Grid();
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_preview, 1);
        both.Children.Add(choices);
        both.Children.Add(_preview);
        Body.Children.Add(both);
        _per.SelectionChanged += (_, _) => Update();
        _paper.SelectionChanged += (_, _) => Update();
        _pages.TextChanged += (_, _) => Update();
        _frames.Checked += (_, _) => Update();
        _frames.Unchecked += (_, _) => Update();
        _make = WindowParts.Answer("Make a new file", () => _ = MakeAsync(), does: true);
        _make.IsDefault = true;
        Build(CopyAsCommand(() => _view.File.Document.Path is { } path ? Copied.Marks("sheets", path, Words()) : null), WindowParts.Answer("Cancel", Close, cancels: true), _make);
        Closed += (_, _) => _isClosed = true;
        Update();
        Loaded += (_, _) => _per.Focus();
    }

    private bool IsBooklet => _per.SelectedIndex == Sheets.Counts.Count;
    private List<int>? Wanted => _pages.Text.Trim().Length == 0 ? [.. Enumerable.Range(0, _view.File.PageCount)] : PageRanges.Read(_pages.Text, _view.File.PageCount);

    private SheetOptions Options(IReadOnlyList<int> pages) => new(IsBooklet ? 2 : Sheets.Counts[Math.Max(0, _per.SelectedIndex)], IsBooklet, (SheetPaper)Math.Max(0, _paper.SelectedIndex), _frames.IsChecked == true, pages);

    private IEnumerable<string> Words() =>
    [
        .. IsBooklet ? ["--booklet"] : (string[])["--per", Sheets.Counts[Math.Max(0, _per.SelectedIndex)].ToString(System.Globalization.CultureInfo.InvariantCulture)],
        .. _paper.SelectedIndex switch { 1 => ["--paper", "a4"], 2 => ["--paper", "letter"], _ => (string[])[] },
        .. _frames.IsChecked == true ? ["--frames"] : (string[])[],
        .. _pages.Text.Trim().Length > 0 ? ["--pages", string.Concat(_pages.Text.Where(letter => letter != ' '))] : (string[])[],
    ];

    private void Update()
    {
        var pages = Wanted;
        _make.IsEnabled = pages is { Count: > 0 };
        if (pages is not { Count: > 0 })
        {
            Say(T("These page numbers don't fit this file."));
            return;
        }

        var options = Options(pages);
        int sheets = IsBooklet ? (pages.Count + 3) / 4 : (pages.Count + options.Per - 1) / options.Per;
        Say(Ui.Count(sheets, "It becomes 1 sheet of paper.", "It becomes {0} sheets of paper.") + (IsBooklet ? " " + T("Print it on both sides, turned at the short edge.") : ""));
        // Only what is on the first sheet, so that a book is as quick as a letter.
        var first = IsBooklet ? Sheets.BookletOrder(pages.Count).Take(4).OfType<int>().Order().Select(place => pages[place]).ToList() : pages.Take(options.Per).ToList();
        var document = _view.File.Document;
        _preview.Show((width, height) =>
        {
            if (_isClosed)
                return null;
            using var made = Sheets.Make(document, options with { Pages = first });
            return PagePreview.Draw(made.View, 0, width, height);
        });
    }

    private async Task MakeAsync()
    {
        if (Wanted is not { Count: > 0 } pages)
            return;
        var options = Options(pages);
        string name = Path.GetFileNameWithoutExtension(_view.File.Title) + " " + T(IsBooklet ? "booklet" : "sheets") + ".pdf";
        Close();
        await _view.MakeSheetsAsync(options, name);
    }

    public static void Open(FileView view)
    {
        if (view.File.May(Rights.Arrange))
            new SheetsDialog(view).ShowDialog();
    }

    internal static SheetsDialog ForTest(FileView view, int per)
    {
        var made = new SheetsDialog(view);
        made._per.SelectedIndex = per;
        return made;
    }

    internal bool IsReady => _preview.IsReady;
}
