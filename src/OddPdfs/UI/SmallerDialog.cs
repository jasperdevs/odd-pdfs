using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddPdfs.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using Brushes = System.Windows.Media.Brushes;
using Button = Wpf.Ui.Controls.Button;
using Color = System.Windows.Media.Color;
using FlowDirection = System.Windows.FlowDirection;
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using TextBlock = System.Windows.Controls.TextBlock;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

/// <summary>Makes a file smaller. It shows the size and how a page will look before anything is done.</summary>
internal sealed class SmallerDialog : Dialog
{
    private sealed class Way(string name, string about, SmallerOptions options)
    {
        public string Name { get; } = name;
        public string About { get; } = about;
        public SmallerOptions Options { get; } = options;
        public long? Size { get; set; }
        public PdfView? View { get; set; }
        public IByteSource? Source { get; set; }
        public ToolButton? Button { get; set; }
        public TextBlock? Shown { get; set; }
    }

    private readonly FileView _view;
    private readonly CancellationTokenSource _stop = new();
    private readonly Way[] _ways =
    [
        new("Light", "For printing. Pictures stay sharp.", SmallerOptions.Light),
        new("Medium", "For screens and mail. The usual choice.", SmallerOptions.Medium),
        new("Strong", "As small as it gets. Pictures get softer.", SmallerOptions.Strong),
        new("Only tidy up", "Nothing looks different.", SmallerOptions.Lossless),
    ];

    private readonly Compare _compare = new() { Height = 236, Margin = new Thickness(0, 0, 0, 16) };
    private readonly Wpf.Ui.Controls.Button _apply;
    private long _before;
    private int _page;
    private Way _chosen;

    private SmallerDialog(FileView view) : base(view.File.Window, "Make smaller", 560)
    {
        _view = view;
        _chosen = _ways[1];
        Body.Children.Add(_compare);
        foreach (var way in _ways)
        {
            way.Shown = Ui.Text("...", quiet: true);
            way.Shown.VerticalAlignment = VerticalAlignment.Center;
            way.Shown.Margin = new Thickness(12, 0, 0, 0);
            var texts = new StackPanel { Children = { Ui.Text(T(way.Name)), Ui.Text(T(way.About), Sizes.SmallText, quiet: true) } };
            way.Button = new RowButton(new DockPanel { Children = { way.Shown.Docked(Dock.Right), texts } }, T(way.Name), () => Choose(way)) { Margin = new Thickness(0, 0, 0, 2) };
            Body.Children.Add(way.Button);
        }

        _apply = WindowParts.Answer("Make smaller", () => _ = ApplyAsync(), does: true);
        _apply.IsDefault = true;
        Build(CopyAsCommand(() => _view.File.Document.Path is { } path ? Copied.Smaller(path, ((string[])["light", "medium", "strong", "tidy"])[Array.IndexOf(_ways, _chosen)]) : null), WindowParts.Answer("Cancel", Close, cancels: true), _apply);
        Choose(_chosen);
        Loaded += (_, _) => _ = MeasureAsync();
        Closed += (_, _) =>
        {
            _stop.Cancel();
            foreach (var way in _ways)
                Dispose(way);
        };
    }

    internal static SmallerDialog ForTest(FileView view) => new(view);

    private static void Dispose(Way way)
    {
        way.View?.Dispose();
        way.Source?.Dispose();
        (way.View, way.Source) = (null, null);
    }

    public static void Open(FileView view)
    {
        if (view.File.MayStart(Rights.Change))
            new SmallerDialog(view).ShowDialog();
    }

    private void Choose(Way way)
    {
        _chosen = way;
        foreach (var other in _ways)
            other.Button!.IsOn = other == way;
        Update();
    }

    private void Update()
    {
        _apply.IsEnabled = _chosen.Size is { } size && size < _before;
        if (_chosen.Size is { } now && now >= _before)
            Say(T("This file is as small as it gets this way."));
        else
            Say(_before > 0 ? Ui.T("Now it has {0}.", Ui.SizeOf(_before)) : "");
        _compare.Show(_view.File.Document.View, _chosen.View, _page);
    }

    private async Task MeasureAsync()
    {
        var document = _view.File.Document;
        try
        {
            (_before, _page) = await Task.Run(() => (document.Measure(), PageWithPicture(document.View, _view.Reader.CurrentPage)));
            Update();
            // One after the other: each of them needs all of the computer for a moment.
            foreach (var way in new[] { _ways[1], _ways[0], _ways[2], _ways[3] })
            {
                var (source, view) = await Task.Run(() =>
                {
                    var made = document.TrySmaller(way.Options, null, _stop.Token);
                    try
                    {
                        return (made, document.LookAt(made));
                    }
                    catch
                    {
                        made.Dispose();
                        throw;
                    }
                });
                (way.Source, way.View, way.Size) = (source, view, source.Length);
                if (_stop.IsCancellationRequested)
                {
                    Dispose(way);
                    return;
                }

                double less = _before == 0 ? 0 : 100d * (_before - source.Length) / _before;
                way.Shown!.Text = less < 0.5 ? T("Not smaller") : Ui.T("{0}, {1}% less", Ui.SizeOf(source.Length), Math.Round(less));
                AutomationProperties.SetHelpText(way.Button!, way.Shown.Text);
                if (way == _chosen)
                    Update();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or OutOfMemoryException or ObjectDisposedException)
        {
            AppDiagnostics.LogError("smaller.measure", ex);
            Say(Ui.Explain(ex));
        }
    }

    /// <summary>The page to compare: the one that is read, or else the next with a picture.</summary>
    private static int PageWithPicture(PdfView view, int from)
    {
        for (int i = 0; i < Math.Min(40, view.PageCount); i++)
            if (view.GetPictures((from + i) % view.PageCount).Count > 0)
                return (from + i) % view.PageCount;
        return from;
    }

    private async Task ApplyAsync()
    {
        var (options, size, before) = (_chosen.Options, _chosen.Size ?? 0, _before);
        Close();
        var file = _view.File;
        file.Prepare();
        try
        {
            string name = T("Make smaller");
            if (await _view.Busy(T("Making it smaller..."), (progress, stop) => { file.Document.Change(name, edit => Smaller.Apply(edit, options, progress, stop)); return (object)true; }, canStop: true) is not null)
                _view.Say(Ui.T("{0} instead of {1}. Save to keep it.", Ui.SizeOf(size), Ui.SizeOf(before)));
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or OutOfMemoryException or AggregateException)
        {
            AppDiagnostics.LogError("smaller", ex);
            Question.Tell(file.Window, "That did not work", Ui.Explain(ex));
        }
    }

    /// <summary>The same place of a page, before and after, side by side.</summary>
    private sealed class Compare : FrameworkElement
    {
        private BitmapSource? _old, _new;
        private int _drawing;

        public Compare()
        {
            ClipToBounds = true;
            LocalizationService.SetIsLeftToRight(this, true);
            AutomationProperties.SetName(this, Ui.T("A part of the page before and after"));
        }

        public async void Show(PdfView before, PdfView? after, int page)
        {
            int turn = ++_drawing;
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX * UiScale.Current, width = Math.Max(100, (ActualWidth > 0 ? ActualWidth : 512) / 2 - 4);
            var size = (Width: (int)(width * dpi), Height: (int)(Height * dpi));
            try
            {
                var (first, second) = await Task.Run(() =>
                {
                    // As large as at 150 %, around the first picture: that is where a difference can be seen.
                    double scale = 1.5 * 96 / 72 * dpi;
                    var middle = Liveliest(before, page, new(size.Width / scale, size.Height / scale));
                    int left = (int)(middle.X * scale - size.Width / 2d), top = (int)(middle.Y * scale - size.Height / 2d);
                    return (Cut(before, page, scale, left, top, size), after is null ? null : Cut(after, page, scale, left, top, size));
                });
                if (turn != _drawing)
                    return;
                (_old, _new) = (first, second);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or PdfFormatException)
            {
                return;
            }

            InvalidateVisual();
        }

        /// <summary>Where the most is to be seen. The middle of a scan can be empty paper, and there nobody sees a difference.</summary>
        /// <param name="part">How much of the page is shown, in points.</param>
        private static PointD Liveliest(PdfView view, int page, System.Windows.Size part)
        {
            var image = view.DrawPage(page, 0.35);
            int width = image.Width, height = image.Height;
            var pictures = view.GetPictures(page);
            // How much changes from one dot to the next, as sums from the top left corner.
            var sums = new double[(width + 1) * (height + 1)];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int at = (y * width + x) * 4;
                    double here = 0;
                    if (x > 0 && y > 0)
                        for (int channel = 0; channel < 3; channel++)
                            here += Math.Abs(image.Pixels[at + channel] - image.Pixels[at + channel - 4]) + Math.Abs(image.Pixels[at + channel] - image.Pixels[at + channel - width * 4]);
                    // Only pictures become different.
                    if (pictures.Count > 0 && !pictures.Any(area => area.Contains(new PointD(x / 0.35, y / 0.35))))
                        here *= 0.1;
                    sums[(y + 1) * (width + 1) + x + 1] = here + sums[y * (width + 1) + x + 1] + sums[(y + 1) * (width + 1) + x] - sums[y * (width + 1) + x];
                }

            int wide = Math.Clamp((int)(part.Width * 0.35), 1, width), high = Math.Clamp((int)(part.Height * 0.35), 1, height);
            double most = -1;
            var best = new PointD(width / 0.7, height / 0.7);
            for (int y = 0; y + high <= height; y += 4)
                for (int x = 0; x + wide <= width; x += 4)
                {
                    double all = sums[(y + high) * (width + 1) + x + wide] - sums[y * (width + 1) + x + wide] - sums[(y + high) * (width + 1) + x] + sums[y * (width + 1) + x];
                    if (all > most)
                        (most, best) = (all, new PointD((x + wide / 2d) / 0.35, (y + high / 2d) / 0.35));
                }

            return best;
        }

        private static BitmapSource Cut(PdfView view, int page, double scale, int left, int top, (int Width, int Height) size)
        {
            var pixels = new byte[size.Width * size.Height * 4];
            view.Draw(page, scale, left, top, size.Width, size.Height, pixels);
            var image = BitmapSource.Create(size.Width, size.Height, 96, 96, PixelFormats.Bgr32, null, pixels, size.Width * 4);
            image.Freeze();
            return image;
        }

        protected override void OnRender(DrawingContext drawing)
        {
            double width = (RenderSize.Width - 8) / 2;
            Part(new Rect(0, 0, width, RenderSize.Height), _old, "Before");
            Part(new Rect(width + 8, 0, width, RenderSize.Height), _new, "After");

            void Part(Rect area, BitmapSource? image, string name)
            {
                drawing.PushClip(new RectangleGeometry(area, 6, 6));
                drawing.DrawRectangle(Theme.Brush(Color.FromRgb(236, 236, 236)), null, area);
                if (image is not null)
                    drawing.DrawImage(image, area);
                var text = new FormattedText(Ui.T(name), System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface(UiChrome.UiFontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), Sizes.SmallText, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                drawing.DrawRoundedRectangle(Theme.Brush(Color.FromArgb(190, 0, 0, 0)), null, new Rect(area.X + 8, area.Bottom - text.Height - 16, text.Width + 16, text.Height + 8), 4, 4);
                drawing.DrawText(text, new Point(area.X + 16, area.Bottom - text.Height - 12));
                drawing.Pop();
            }
        }
    }
}
