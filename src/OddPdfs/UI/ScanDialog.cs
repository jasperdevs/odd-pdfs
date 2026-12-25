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
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;

namespace OddPdfs.UI;

/// <summary>Reads the text in scanned pages, so that they can be searched and copied from.</summary>
internal sealed class ScanDialog : Dialog
{
    private readonly FileView _view;
    private readonly ComboBox _language = new() { MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text };
    private readonly CheckBox _all;
    private readonly Wpf.Ui.Controls.Button _read;
    private readonly CancellationTokenSource _stop = new();
    private List<string> _tags = [];
    private List<int>? _scans;
    private bool _isWorking;

    private ScanDialog(FileView view) : base(view.File.Window, "Make searchable", 500)
    {
        _view = view;
        Body.Children.Add(Ui.Text(T("The text in the pictures is read on this computer and put behind them. The pages look the same as before.")));
        Body.Children.Add(Labeled("Language of the text", _language));
        _all = Check("Also pages that have text already");
        _all.Click += (_, _) => Update();
        Body.Children.Add(_all);
        _read = WindowParts.Answer("Read the text", () => _ = ReadAsync(), does: true);
        _read.IsDefault = true;
        _read.IsEnabled = false;
        Build(CopyAsCommand(() => _view.File.Document.Path is { } path && _language.SelectedIndex >= 0 ? Copied.Searchable(path, _tags[_language.SelectedIndex], _all.IsChecked == true) : null), WindowParts.Answer("Cancel", () => { _stop.Cancel(); if (!_isWorking) Close(); }, cancels: true), _read);
        Say(T("Looking at the pages..."), working: true);
        Loaded += (_, _) => _ = PrepareAsync();
    }

    internal static ScanDialog ForTest(FileView view) => new(view);
    protected override bool CanClose => !_isWorking;

    public static void Open(FileView view)
    {
        if (view.File.MayStart(Rights.Change))
            new ScanDialog(view).ShowDialog();
    }

    private async Task PrepareAsync()
    {
        var view = _view.File.Document.View;
        IReadOnlyList<(string Tag, string Name)> languages = [];
        try
        {
            languages = await Task.Run(TextReading.Languages);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("scan.languages", ex);
        }

        if (languages.Count == 0)
        {
            Say(T(TextReading.Missing));
            return;
        }

        languages = [.. languages.OrderBy(language => language.Name, StringComparer.CurrentCultureIgnoreCase)];
        _tags = [.. languages.Select(language => language.Tag)];
        foreach (var language in languages)
            _language.Items.Add(language.Name);
        string own = System.Globalization.CultureInfo.CurrentUICulture.Name;
        int best = _tags.FindIndex(tag => tag.Equals(own, StringComparison.OrdinalIgnoreCase));
        if (best < 0)
            best = _tags.FindIndex(tag => tag.Split('-')[0].Equals(own.Split('-')[0], StringComparison.OrdinalIgnoreCase));
        _language.SelectedIndex = Math.Max(0, best);
        try
        {
            _scans = await Task.Run(() => Enumerable.Range(0, view.PageCount).TakeWhile(_ => !_stop.IsCancellationRequested).Where(page => Scans.IsScan(view, page)).ToList());
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        if (!_stop.IsCancellationRequested)
            Update();
    }

    private void Update()
    {
        if (_scans is null || _isWorking)
            return;
        int count = _all.IsChecked == true ? _view.File.PageCount : _scans.Count;
        _read.IsEnabled = count > 0;
        Say(count == 0 ? T("All pages have text already.") : Ui.Count(count, "1 page will be read.", "{0} pages will be read."));
    }

    private async Task ReadAsync()
    {
        if (_scans is null || _language.SelectedIndex < 0)
            return;
        var pages = _all.IsChecked == true ? [.. Enumerable.Range(0, _view.File.PageCount)] : _scans;
        string tag = _tags[_language.SelectedIndex];
        var view = _view.File.Document.View;
        _isWorking = true;
        _read.IsEnabled = _language.IsEnabled = _all.IsEnabled = false;
        IProgress<int> progress = new Progress<int>(done => Say(Ui.T("Page {0} of {1}", done, pages.Count), working: true));
        try
        {
            var found = await Task.Run(() => ReadPagesAsync(view, pages, tag, progress, _stop.Token));
            _isWorking = false;
            Close();
            int words = found.Sum(page => page.Value.Count);
            if (words == 0)
            {
                _view.Say(T("No text was found on these pages."));
                return;
            }

            var shapes = found.Keys.ToDictionary(page => page, view.GetShape);
            if (_view.File.Edit("Make searchable", (edit, all) =>
            {
                foreach (var (page, list) in found)
                    Scans.AddWords(edit, all[page], shapes[page], list);
            }))
                _view.Say(T("The text can be searched now. Save to keep it."));
        }
        catch (OperationCanceledException)
        {
            _isWorking = false;
            Close();
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("scan", ex);
            _isWorking = false;
            _read.IsEnabled = _language.IsEnabled = _all.IsEnabled = true;
            Say(Ui.Explain(ex));
        }
    }

    internal static Task<Dictionary<int, List<(string Text, RectD Area)>>> ReadPagesAsync(PdfView view, IReadOnlyList<int> pages, string tag, IProgress<int>? progress, CancellationToken stop) =>
        PageReading.ReadAsync(view, pages, tag, AppParts.Now, progress is null ? null : new PageProgress(progress), stop);

    private sealed class PageProgress(IProgress<int> pages) : IProgress<double>
    {
        public void Report(double value) => pages.Report((int)value);
    }
}
