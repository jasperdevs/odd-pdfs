using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using OddPdfs.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddSnap.Services;
using OddSnap.UI;
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using PixelFormats = System.Windows.Media.PixelFormats;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace OddPdfs.UI;

/// <summary>What is printed and how, with the pages beside it as they will come out.</summary>
internal sealed class PrintWindow : Dialog
{
    private static readonly string?[] SideWords = [null, "one", "both", "short"], SizeWords = [null, "real", "paper"];

    private readonly FileView _view;
    private readonly PagePreview _preview = new() { Height = 316 };
    private readonly ComboBox _printer = MenuSizes.Follow(new ComboBox { MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text });
    private readonly TextBox _copies = Entry("1"), _pages = Entry("", "All, or 1-3, 5");
    private readonly ComboBox _sides = Choice(0, "As the printer is set", "One side", "Both sides", "Both sides, turned at the short edge"), _size = Choice(0, "Real size, or smaller when it doesn't fit", "Always the real size", "As large as the paper");
    private readonly TextBlock _which = Ui.Text("", Sizes.SmallText, quiet: true);
    private readonly ToolButton _previous, _next;
    private readonly Wpf.Ui.Controls.Button _print;
    private readonly Dictionary<string, (double Width, double Height)?> _papers = [];
    private int _at;
    private bool _isFilled;

    private PrintWindow(FileView view, string[]? printers) : base(view.File.Window, "Print", 720)
    {
        _view = view;
        _copies.Width = 96;
        _copies.HorizontalAlignment = HorizontalAlignment.Left;
        var current = new ToolButton(null, "This page", clicked: () => _pages.Text = (_view.CurrentPage + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)) { HasFrame = true, Margin = new Thickness(8, 0, 0, 0) };
        var pages = new DockPanel { Children = { current.Docked(Dock.Right), _pages } };
        System.Windows.Automation.AutomationProperties.SetName(_pages, T("Pages"));
        var choices = new StackPanel { Margin = new Thickness(0, 0, 24, 0), Children = { Labeled("Printer", _printer, top: 0), Labeled("Pages", pages), Labeled("Copies", _copies), Labeled("Sides", _sides), Labeled("Size", _size) } };
        _previous = new ToolButton(Icons.Left, "Previous page", clicked: () => Turn(-1));
        _next = new ToolButton(Icons.Right, "Next page", clicked: () => Turn(1));
        _which.VerticalAlignment = VerticalAlignment.Center;
        _which.TextWrapping = TextWrapping.NoWrap;
        var below = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0), Children = { _previous, _which, _next } };
        _which.Margin = new Thickness(8, 0, 8, 0);
        var shown = new StackPanel { Children = { _preview, below } };
        var both = new Grid();
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        both.Children.Add(choices);
        both.Children.Add(shown.At(column: 1));
        Body.Children.Add(both);
        _print = WindowParts.Answer("Print", () => _ = PrintAsync(), does: true);
        _print.IsDefault = true;
        _pages.TextChanged += (_, _) => { _at = 0; Update(); };
        _copies.TextChanged += (_, _) => Update();
        _size.SelectionChanged += (_, _) => Update();
        _printer.SelectionChanged += (_, _) => Update();
        var about = WindowParts.Row(4, CopyAsCommand(() => _view.File.Document.Path is { } path && Wanted is not null ? Copied.Print(path, _printer.SelectedIndex > 0 ? (string)_printer.SelectedItem : null, _pages.Text, Copies ?? 1, SideWords[Math.Max(0, _sides.SelectedIndex)], SizeWords[Math.Max(0, _size.SelectedIndex)]) : null));
        if (Printing.HasOwnWindow)
            about.Children.Add(new ToolButton(null, "More settings of the printer...", clicked: () => { Close(); Printing.OpenOwn(_view); }));
        Build(about, WindowParts.Answer("Cancel", Close, cancels: true), _print);
        Update();
        Loaded += async (_, _) => Fill(printers ?? await Task.Run(Printing.Printers));
    }

    private void Fill(string[] printers)
    {
        foreach (string printer in printers)
            _printer.Items.Add(printer);
        _isFilled = true;
        _printer.SelectedIndex = printers.Length > 0 ? 0 : -1;
        Update();
        _pages.Focus();
    }

    private List<int>? Wanted => _pages.Text.Trim().Length == 0 ? [.. Enumerable.Range(0, _view.File.PageCount)] : PageRanges.Read(_pages.Text, _view.File.PageCount);
    private int? Copies => int.TryParse(_copies.Text, out int copies) && copies is > 0 and < 1000 ? copies : null;

    private void Turn(int by)
    {
        _at += by;
        Update();
    }

    private void Update()
    {
        var pages = Wanted;
        _print.IsEnabled = _printer.SelectedIndex >= 0 && pages is not null && Copies is not null;
        Say(_isFilled && _printer.Items.Count == 0 ? T("No printer was found. Add one in the settings of your system.") : pages is null ? T("These page numbers don't fit this file.") : Copies is null ? T("From 1 to 999 copies can be printed.") : "");
        if (pages is null)
            return;
        _at = Math.Clamp(_at, 0, pages.Count - 1);
        _which.Text = Ui.T("{0} of {1}", _at + 1, pages.Count);
        _previous.IsEnabled = _at > 0;
        _next.IsEnabled = _at < pages.Count - 1;
        var (view, page, printer, size) = (_view.File.Document.View, pages[_at], _printer.SelectedItem as string, SizeWords[Math.Max(0, _size.SelectedIndex)]);
        _preview.Show((width, height) => Draw(view, page, PaperFor(printer), size, width, height));
    }

    /// <summary>Asked only once, because some printers are far away.</summary>
    private (double Width, double Height)? PaperFor(string? printer)
    {
        if (printer is null)
            return null;
        lock (_papers)
        {
            if (!_papers.TryGetValue(printer, out var paper))
                _papers[printer] = paper = Printing.PaperOf(printer);
            return paper;
        }
    }

    /// <summary>How much of its size a page keeps on this paper.</summary>
    internal static double ScaleOn((double Width, double Height) page, (double Width, double Height) paper, (double Width, double Height) free, string? size) => size switch
    {
        "real" => 1,
        "paper" => Math.Min(free.Width / page.Width, free.Height / page.Height),
        _ => page.Width <= paper.Width + 0.8 && page.Height <= paper.Height + 0.8 ? 1 : Math.Min(free.Width / page.Width, free.Height / page.Height),
    };

    /// <summary>The sheet of paper with the page on it.</summary>
    /// <param name="paper">Upright. Null when the printer doesn't say, and then it is as large as the page.</param>
    internal static BitmapSource Draw(PdfView view, int page, (double Width, double Height)? paper, string? size, int width, int height)
    {
        var own = view.GetSize(page);
        var sheet = paper ?? (own.Width, own.Height);
        if (own.Width > own.Height != sheet.Width > sheet.Height)
            sheet = (sheet.Height, sheet.Width);
        double zoom = Math.Min(width / sheet.Width, height / sheet.Height), scale = ScaleOn((own.Width, own.Height), sheet, sheet, size) * zoom;
        int wide = Math.Max(1, (int)(sheet.Width * zoom)), tall = Math.Max(1, (int)(sheet.Height * zoom));
        int w = Math.Max(1, (int)(own.Width * scale)), h = Math.Max(1, (int)(own.Height * scale));
        var (all, pixels) = (new byte[wide * tall * 4], new byte[w * h * 4]);
        Array.Fill(all, (byte)255);
        view.Draw(page, scale, 0, 0, w, h, pixels);
        // It lies in the middle. What is larger than the paper is cut off, as it would be there.
        int left = (wide - w) / 2, top = (tall - h) / 2, from = Math.Max(0, -left), length = Math.Min(w - from, wide - Math.Max(0, left));
        for (int y = Math.Max(0, -top); y < h && y + top < tall; y++)
            Array.Copy(pixels, (y * w + from) * 4, all, ((y + top) * wide + Math.Max(0, left)) * 4, length * 4);
        var image = BitmapSource.Create(wide, tall, 96, 96, PixelFormats.Bgr32, null, all, wide * 4);
        image.Freeze();
        return image;
    }

    private async Task PrintAsync()
    {
        if (!_print.IsEnabled || Wanted is not { } pages || Copies is not { } copies)
            return;
        var job = new PrintJob((string)_printer.SelectedItem!, copies, pages, SideWords[Math.Max(0, _sides.SelectedIndex)], null, SizeWords[Math.Max(0, _size.SelectedIndex)]);
        Close();
        await RunAsync(_view, (document, title, progress, stop) => Printing.Send(document, title, job, progress, stop));
    }

    /// <summary>Prints while the window shows how far it is, and says when it is done.</summary>
    internal static async Task RunAsync(FileView view, Action<PdfDocument, string, IProgress<double>, CancellationToken> print)
    {
        var (document, title) = (view.File.Document, view.File.Title);
        try
        {
            if (await view.Busy(T("Printing..."), (progress, stop) => { print(document, title, progress, stop); return (object)true; }, canStop: true) is not null)
                view.Say(T("Sent to the printer"));
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or PdfFormatException or ArgumentException or UnauthorizedAccessException or OutOfMemoryException or System.ComponentModel.Win32Exception or System.Runtime.InteropServices.ExternalException)
        {
            AppDiagnostics.LogError("print", ex);
            Question.Tell(view.File.Window, "Printing did not work", Ui.Explain(ex));
        }
    }

    public static void Open(FileView view)
    {
        if (view.File.May(Rights.Print))
            new PrintWindow(view, null).ShowDialog();
    }

    internal static PrintWindow ForTest(FileView view, string[] printers) => new(view, printers);
    internal bool IsReady => _preview.IsReady;
}
