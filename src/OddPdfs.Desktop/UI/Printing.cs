using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using OddPdfs.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Viewing;
using OddSnap.Services;
using OddSnap.UI;

namespace OddPdfs.UI;

/// <summary>Prints with CUPS, which macOS and nearly every Linux have. It takes a PDF as it is.</summary>
internal static class Printing
{
    public static void Open(FileView view)
    {
        if (view.File.May(Rights.Print))
            new PrintWindow(view).ShowDialog();
    }

    internal static Window ForTest(FileView view, string[] printers) => new PrintWindow(view, printers);

    private sealed class PrintWindow : Dialog
    {
        private readonly FileView _view;
        private readonly ComboBox _printer = new() { MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text };
        private readonly Wpf.Ui.Controls.TextBox _copies = Entry("1"), _pages = Entry("", "All, or 1-3, 5");
        private readonly ComboBox _sides = Choice(0, "As the printer is set", "One side", "Both sides", "Both sides, turned at the short edge");
        private readonly Wpf.Ui.Controls.Button _print;
        private bool _isWorking;

        public PrintWindow(FileView view, string[]? printers = null) : base(view.File.Window, "Print")
        {
            _view = view;
            Body.Children.Add(Labeled("Printer", _printer, top: 0));
            Body.Children.Add(Labeled("Pages", _pages));
            _copies.Width = 96;
            _copies.HorizontalAlignment = HorizontalAlignment.Left;
            Body.Children.Add(Labeled("Copies", _copies));
            Body.Children.Add(Labeled("Paper", _sides));
            _print = WindowParts.Answer("Print", () => _ = PrintAsync(), does: true);
            _print.IsDefault = true;
            _print.IsEnabled = false;
            _pages.TextChanged += (_, _) => Update();
            _copies.TextChanged += (_, _) => Update();
            Build(null, WindowParts.Answer("Cancel", Close, cancels: true), _print);
            Loaded += async (_, _) => Fill(printers ?? await Task.Run(Printers));
        }

        protected override bool CanClose => !_isWorking;

        private void Fill(string[] printers)
        {
            foreach (string printer in printers)
                _printer.Items.Add(printer);
            _printer.SelectedIndex = printers.Length > 0 ? 0 : -1;
            Update();
        }

        private bool IsRight => _printer.SelectedIndex >= 0 && int.TryParse(_copies.Text, out int copies) && copies is > 0 and < 1000 && (_pages.Text.Trim().Length == 0 || PageRanges.Read(_pages.Text, _view.File.PageCount) is { Count: > 0 });

        private void Update()
        {
            _print.IsEnabled = IsRight && !_isWorking;
            Say(_printer.Items.Count == 0 ? T("No printer was found. Add one in the settings of your system.") : "");
        }

        private async Task PrintAsync()
        {
            int count = _view.File.PageCount;
            var job = new PrintJob((string)_printer.SelectedItem!, int.Parse(_copies.Text), _pages.Text.Trim().Length > 0 ? PageRanges.Read(_pages.Text, count)! : [.. Enumerable.Range(0, count)],
                _sides.SelectedIndex > 0 ? ((string[])["one", "both", "short"])[_sides.SelectedIndex - 1] : null, null);
            _isWorking = true;
            _print.IsEnabled = false;
            Say(T("Printing..."), working: true);
            var document = _view.File.Document;
            string title = _view.File.Title;
            try
            {
                await Task.Run(() => Send(document, title, job, null, CancellationToken.None));
                _isWorking = false;
                Close();
                _view.Say(T("Sent to the printer"));
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogError("print", ex);
                _isWorking = false;
                _print.IsEnabled = true;
                Say(Ui.Explain(ex));
            }
        }
    }

    internal static void Send(PdfDocument document, string title, PrintJob job, IProgress<double>? progress, CancellationToken stop)
    {
        var arguments = new List<string> { "-n", job.Copies.ToString(System.Globalization.CultureInfo.InvariantCulture), "-t", title, "-o", "fit-to-page" };
        if (job.Printer is { } printer)
            arguments.AddRange(["-d", printer]);
        if (!job.Pages.SequenceEqual(Enumerable.Range(0, document.View.PageCount)))
            arguments.AddRange(["-P", PageRanges.Write(job.Pages).Replace(" ", "")]);
        if (job.Sides is { } sides)
            arguments.AddRange(["-o", "sides=" + sides switch { "both" => "two-sided-long-edge", "short" => "two-sided-short-edge", _ => "one-sided" }]);
        string path = Path.Combine(Path.GetTempPath(), $"oddpdfs-{Guid.NewGuid():N}.pdf");
        try
        {
            // Without the password, or the printer could not read it. Only this account can open it, and it is deleted right after.
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var file = new FileStream(path, options))
                document.WriteUnlocked(file);
            stop.ThrowIfCancellationRequested();
            Run("lp", [.. arguments, "--", path]);
        }
        finally
        {
            try { File.Delete(path); }
            catch (IOException) { }
        }
    }

    /// <summary>The one that is usually used comes first.</summary>
    internal static string[] Printers()
    {
        try
        {
            var all = Run("lpstat", ["-e"]).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string usual = Run("lpstat", ["-d"]).Split(':').Last().Trim();
            return [.. all.OrderBy(name => name != usual)];
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("print.list", ex.Message);
            return [];
        }
    }

    private static string Run(string name, string[] arguments)
    {
        var start = new ProcessStartInfo(Programs.Find(name) ?? throw new IOException($"The program {name} is missing.")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        // Otherwise the names of what it says are in the language of the system.
        start.Environment["LC_ALL"] = "C.UTF-8";
        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException($"The program {name} did not start.");
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? output : throw new IOException(errors.Result.Trim());
    }
}
