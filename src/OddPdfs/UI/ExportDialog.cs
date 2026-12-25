using System.IO;
using System.Windows;
using System.Windows.Controls;
using OddPdfs.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Export;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddSnap.Services;
using OddSnap.UI;
using ComboBox = System.Windows.Controls.ComboBox;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace OddPdfs.UI;

/// <summary>Makes a file for another program: Word, a spreadsheet, or plain text.</summary>
internal sealed class ExportDialog : Dialog
{
    private readonly FileView _view;
    private readonly ComboBox _kind;
    private readonly TextBox _pages = Entry("", "All, or 1-3, 5");
    private readonly System.Windows.Controls.CheckBox _pictures = Check("With the pictures"), _headers = Check("With headers, footers, and page numbers");
    private readonly System.Windows.Controls.TextBlock _about = Ui.Text("", Sizes.SmallText, quiet: true);
    private readonly Wpf.Ui.Controls.Button _save;

    private ExportDialog(FileView view, ExportKind kind) : base(view.File.Window, "Export")
    {
        _view = view;
        _kind = Choice((int)kind, "Word", "Markdown", "Text", "Tables for a spreadsheet");
        _about.Margin = new Thickness(0, 8, 0, 0);
        _pictures.IsChecked = true;
        Body.Children.Add(Labeled("Kind", _kind, top: 0));
        Body.Children.Add(_about);
        Body.Children.Add(Labeled("Pages", _pages));
        Body.Children.Add(_pictures);
        Body.Children.Add(_headers);
        _save = WindowParts.Answer("Save as...", () => _ = SaveAsync(), does: true);
        _save.IsDefault = true;
        _kind.SelectionChanged += (_, _) => Update();
        _pages.TextChanged += (_, _) => Update();
        Build(CopyAsCommand(() => _view.File.Document.Path is { } path ? Copied.Export(path, ExportJob.EndingOf(Kind), _pages.Text, !HasPictures && Kind is ExportKind.Word or ExportKind.Markdown, KeepsHeaders) : null),
            WindowParts.Answer("Cancel", Close, cancels: true), _save);
        Update();
        Loaded += (_, _) => _kind.Focus();
    }

    private ExportKind Kind => (ExportKind)Math.Max(0, _kind.SelectedIndex);
    private bool HasPictures => _pictures.IsChecked == true;
    private bool KeepsHeaders => _headers.IsChecked == true && Kind != ExportKind.Text;
    private List<int>? Wanted => _pages.Text.Trim().Length == 0 ? [.. Enumerable.Range(0, _view.File.PageCount)] : PageRanges.Read(_pages.Text, _view.File.PageCount);

    private void Update()
    {
        _about.Text = T(Kind switch
        {
            ExportKind.Word => "Text, lists, tables, and pictures, to go on writing. It will not look exactly like the page.",
            ExportKind.Markdown => "Text with simple marks for headings, lists, and tables.",
            ExportKind.Text => "Only the words, without any looks.",
            _ => "Every table becomes a CSV file, which spreadsheets open.",
        });
        _pictures.Visibility = Kind is ExportKind.Word or ExportKind.Markdown ? Visibility.Visible : Visibility.Collapsed;
        _headers.Visibility = Kind == ExportKind.Text ? Visibility.Collapsed : Visibility.Visible;
        _save.IsEnabled = Wanted is { Count: > 0 };
        Say(Wanted is { Count: > 0 } ? "" : T("These page numbers don't fit this file."));
    }

    private async Task SaveAsync()
    {
        if (Wanted is not { Count: > 0 } pages)
            return;
        string ending = ExportJob.EndingOf(Kind), folder = _view.File.Document.Path is { } from ? Path.GetDirectoryName(from) ?? "" : "";
        if (FilePicking.Save(this, Path.Combine(folder, Path.GetFileNameWithoutExtension(_view.File.Title) + ending), ending) is not { } path)
            return;
        var (kind, options) = (Kind, new ExportOptions { Pictures = HasPictures, KeepHeaders = KeepsHeaders });
        Close();
        await _view.ExportAsync(kind, pages, path, options);
    }

    public static void Open(FileView view, ExportKind kind)
    {
        if (view.File.May(Rights.Copy))
            new ExportDialog(view, kind).ShowDialog();
    }

    internal static ExportDialog ForTest(FileView view, ExportKind kind) => new(view, kind);
}
