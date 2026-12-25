using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using OddPdfs.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Viewing;
using OddSnap.Services;

namespace OddPdfs.UI;

/// <summary>Prints with the window that Windows has for it.</summary>
internal static class Printing
{
    private sealed class Owner(nint handle) : System.Windows.Forms.IWin32Window
    {
        public nint Handle => handle;
    }

    public const bool HasOwnWindow = true;

    /// <summary>The window of Windows, for what only the printer knows, such as its trays.</summary>
    public static void OpenOwn(FileView view)
    {
        if (!view.File.May(Rights.Print) || view.File.Window is not { } window)
            return;
        int count = view.File.PageCount, current = view.Reader.CurrentPage;
        using var dialog = new System.Windows.Forms.PrintDialog { UseEXDialog = true, AllowSomePages = true, AllowCurrentPage = true, AllowPrintToFile = false };
        dialog.PrinterSettings.MinimumPage = dialog.PrinterSettings.FromPage = 1;
        dialog.PrinterSettings.MaximumPage = dialog.PrinterSettings.ToPage = count;
        try
        {
            if (FilePicking.While(() => dialog.ShowDialog(new Owner(new WindowInteropHelper(window).Handle))) != System.Windows.Forms.DialogResult.OK)
                return;
        }
        catch (Exception ex) when (ex is InvalidPrinterException or System.ComponentModel.Win32Exception)
        {
            AppDiagnostics.LogError("print.dialog", ex);
            Question.Tell(window, "Nothing can be printed", ex.Message);
            return;
        }

        var settings = dialog.PrinterSettings;
        int[] pages = settings.PrintRange switch
        {
            PrintRange.SomePages => [.. Enumerable.Range(Math.Clamp(settings.FromPage, 1, count) - 1, Math.Max(1, Math.Clamp(settings.ToPage, 1, count) - Math.Clamp(settings.FromPage, 1, count) + 1))],
            PrintRange.CurrentPage => [current],
            _ => [.. Enumerable.Range(0, count)],
        };
        _ = PrintWindow.RunAsync(view, (document, name, progress, stop) => document.AsItIs(pdf =>
        {
            using var paper = Prepare(pdf, name, settings, pages, progress, stop);
            paper.Print();
            stop.ThrowIfCancellationRequested();
            return (object)true;
        }));
    }

    /// <summary>The one that is usually used comes first.</summary>
    internal static string[] Printers()
    {
        string usual = new PrinterSettings().PrinterName;
        return [.. PrinterSettings.InstalledPrinters.Cast<string>().OrderBy(name => name != usual)];
    }

    /// <summary>The paper that it usually takes, upright and in points. Null when it doesn't say.</summary>
    internal static (double Width, double Height)? PaperOf(string? printer)
    {
        try
        {
            var settings = new PrinterSettings();
            if (printer is not null)
                settings.PrinterName = printer;
            var paper = settings.DefaultPageSettings.PaperSize;
            return paper is { Width: > 0, Height: > 0 } ? (paper.Width * 0.72, paper.Height * 0.72) : null;
        }
        catch (Exception ex) when (ex is InvalidPrinterException or System.ComponentModel.Win32Exception or ArgumentException)
        {
            AppDiagnostics.LogWarning("print.paper", ex.Message);
            return null;
        }
    }

    /// <summary>For a command: without any window, also not that of the printer.</summary>
    internal static void Send(PdfDocument document, string title, PrintJob job, IProgress<double>? progress, CancellationToken stop)
    {
        var settings = new PrinterSettings { Copies = (short)job.Copies };
        if (job.Printer is { } name)
            settings.PrinterName = name;
        if (!settings.IsValid)
            throw new System.IO.IOException("This printer is not there any more.");
        if (job.Sides is { } sides)
            settings.Duplex = sides switch { "both" => Duplex.Vertical, "short" => Duplex.Horizontal, _ => Duplex.Simplex };
        if (job.File is { } file)
            (settings.PrintToFile, settings.PrintFileName) = (true, file);
        try
        {
            using var paper = Prepare(document.View, title, settings, job.Pages, progress, stop, job.Size);
            paper.Print();
        }
        catch (Exception ex) when (ex is InvalidPrinterException or System.ComponentModel.Win32Exception)
        {
            throw new System.IO.IOException(ex.Message, ex);
        }

        stop.ThrowIfCancellationRequested();
    }

    /// <summary>Every page as large as the paper allows, but never larger than it is.</summary>
    internal static PrintDocument Prepare(PdfView view, string name, PrinterSettings settings, IReadOnlyList<int> pages, IProgress<double>? progress, CancellationToken stop, string? size = null)
    {
        var document = new PrintDocument { DocumentName = name, PrinterSettings = settings, PrintController = new StandardPrintController() };
        int at = 0;
        document.QueryPageSettings += (_, e) =>
        {
            var (width, height) = view.GetSize(pages[at]);
            e.PageSettings.Landscape = width > height;
            // The paper with the size of the page, if the printer has it.
            var (small, large) = (Math.Min(width, height) / 72 * 100, Math.Max(width, height) / 72 * 100);
            if (settings.PaperSizes.Cast<PaperSize>().FirstOrDefault(paper => paper.Kind != PaperKind.Custom && Math.Abs(paper.Width - small) < 8 && Math.Abs(paper.Height - large) < 8) is { } fitting)
                e.PageSettings.PaperSize = fitting;
        };
        document.PrintPage += (_, e) =>
        {
            if (stop.IsCancellationRequested)
            {
                e.Cancel = true;
                return;
            }

            var graphics = e.Graphics!;
            var (width, height) = view.GetSize(pages[at]);
            var paper = e.PageBounds;
            // What the printer can't reach.
            var free = RectangleF.FromLTRB(e.PageSettings.HardMarginX, e.PageSettings.HardMarginY, paper.Width - e.PageSettings.HardMarginX, paper.Height - e.PageSettings.HardMarginY);
            double w = width / 72 * 100, h = height / 72 * 100;
            double shrink = PrintWindow.ScaleOn((w, h), (paper.Width, paper.Height), (free.Width, free.Height), size);
            double dpi = Math.Clamp(Math.Max(graphics.DpiX, graphics.DpiY), 150, 300);
            var picture = view.DrawPage(pages[at], Math.Min(dpi / 72 * shrink, Math.Sqrt(80e6 / Math.Max(1, width * height))), forPrinting: true);
            using var bitmap = new Bitmap(picture.Width, picture.Height, PixelFormat.Format32bppRgb);
            var data = bitmap.LockBits(new Rectangle(0, 0, picture.Width, picture.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            for (int y = 0; y < picture.Height; y++)
                Marshal.Copy(picture.Pixels, y * picture.Width * 4, data.Scan0 + y * data.Stride, picture.Width * 4);
            bitmap.UnlockBits(data);
            graphics.PageUnit = GraphicsUnit.Display;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // Drawing starts where the printer can reach, and not at the edge of the paper.
            float left = (float)((paper.Width - w * shrink) / 2) - e.PageSettings.HardMarginX, top = (float)((paper.Height - h * shrink) / 2) - e.PageSettings.HardMarginY;
            graphics.DrawImage(bitmap, new RectangleF(left, top, (float)(w * shrink), (float)(h * shrink)));
            progress?.Report((at + 1d) / pages.Count);
            e.HasMorePages = ++at < pages.Count;
        };
        return document;
    }
}
