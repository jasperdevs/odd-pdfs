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
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace OddPdfs.UI;

/// <summary>Makes several files of one: each page, every few pages, at chapters, or by hand.</summary>
internal sealed class SplitDialog : Dialog
{
    private readonly FileView _view;
    private readonly ComboBox _way;
    private readonly TextBox _number = Entry("10"), _ranges = Entry("", "1-3, 4-10, 11");
    private readonly FrameworkElement _numberPart, _rangesPart;
    private readonly Wpf.Ui.Controls.Button _split;
    private readonly List<OutlineItem> _chapters;
    private bool _isWorking;

    private SplitDialog(FileView view) : base(view.File.Window, "Split")
    {
        _view = view;
        _chapters = [.. view.File.Document.View.GetOutline().Where(item => item.Page >= 0).DistinctBy(item => item.Page).OrderBy(item => item.Page)];
        _way = _chapters.Count > 1 ? Choice(0, "Every page on its own", "After every few pages", "By page numbers", "At every chapter") : Choice(0, "Every page on its own", "After every few pages", "By page numbers");
        Body.Children.Add(Labeled("How", _way, top: 0));
        _number.Width = 96;
        _number.HorizontalAlignment = HorizontalAlignment.Left;
        Body.Children.Add(_numberPart = Labeled("Pages in each file", _number));
        Body.Children.Add(_rangesPart = Labeled("Each part becomes a file", _ranges));
        _split = WindowParts.Answer("Choose a folder", () => _ = SplitAsync(), does: true);
        _split.IsDefault = true;
        _way.SelectionChanged += (_, _) => Update();
        _number.TextChanged += (_, _) => Update();
        _ranges.TextChanged += (_, _) => Update();
        Build(null, WindowParts.Answer("Cancel", Close, cancels: true), _split);
        Update();
    }

    protected override bool CanClose => !_isWorking;

    public static void Open(FileView view)
    {
        if (view.File.May(Rights.Arrange))
            new SplitDialog(view).ShowDialog();
    }

    private void Update()
    {
        _numberPart.Visibility = _way.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        _rangesPart.Visibility = _way.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        var parts = Parts(_way.SelectedIndex, _view.File.PageCount, _number.Text, _ranges.Text, _chapters);
        _split.IsEnabled = parts is { Count: > 0 };
        Say(parts is null ? T("These page numbers don't fit this file.") : Ui.Count(parts.Count, "It becomes 1 file.", "It becomes {0} files."));
    }

    /// <summary>The pages of every file, and what its name ends with. Null when what was typed makes no sense.</summary>
    internal static List<(string Name, IReadOnlyList<int> Pages)>? Parts(int way, int count, string number, string ranges, IReadOnlyList<OutlineItem> chapters)
    {
        string digits = new('0', count.ToString().Length);
        switch (way)
        {
            case 1:
                if (!int.TryParse(number, out int each) || each < 1)
                    return null;
                return [.. Enumerable.Range(0, (count + each - 1) / each).Select(part =>
                {
                    int first = part * each, last = Math.Min(count, first + each) - 1;
                    return ((first + 1).ToString(digits) + (last > first ? "-" + (last + 1).ToString(digits) : ""), (IReadOnlyList<int>)[.. Enumerable.Range(first, last - first + 1)]);
                })];
            case 2:
                var parts = new List<(string, IReadOnlyList<int>)>();
                foreach (string part in ranges.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (PageRanges.Read(part, count) is not { Count: > 0 } pages)
                        return null;
                    parts.Add((PageRanges.Write(pages), pages));
                }

                return parts.Count == 0 ? null : parts;
            case 3:
                var starts = chapters.Select(chapter => chapter.Page).ToList();
                var all = new List<(string, IReadOnlyList<int>)>();
                if (starts[0] > 0)
                    all.Add((0.ToString(digits), [.. Enumerable.Range(0, starts[0])]));
                for (int i = 0; i < starts.Count; i++)
                {
                    int end = i + 1 < starts.Count ? starts[i + 1] : count;
                    all.Add(((i + 1).ToString(digits) + " " + SafeName(chapters[i].Title), [.. Enumerable.Range(starts[i], end - starts[i])]));
                }

                return all;
            default:
                return [.. Enumerable.Range(0, count).Select(page => ((page + 1).ToString(digits), (IReadOnlyList<int>)[page]))];
        }
    }

    internal static string SafeName(string title)
    {
        // What no system lets into a file name, whichever this one is: files travel.
        var kept = string.Concat(title.Select(letter => letter < ' ' || "<>:\"/\\|?*".Contains(letter) ? ' ' : letter)).Trim(' ', '.');
        return kept.Length > 60 ? kept[..60].TrimEnd(' ', '.') : kept;
    }

    private async Task SplitAsync()
    {
        if (Parts(_way.SelectedIndex, _view.File.PageCount, _number.Text, _ranges.Text, _chapters) is not { Count: > 0 } parts)
            return;
        var document = _view.File.Document;
        if (FilePicking.Folder(this, "Where the files go", document.Path is { } path ? Path.GetDirectoryName(path) : null) is not { } folder)
            return;
        string name = Path.GetFileNameWithoutExtension(_view.File.Title);
        _isWorking = true;
        _split.IsEnabled = _way.IsEnabled = _number.IsEnabled = _ranges.IsEnabled = false;
        var progress = new Progress<int>(done => Say(Ui.T("{0} of {1}", done, parts.Count), working: true));
        try
        {
            await Task.Run(() =>
            {
                var from = document.Copy();
                for (int i = 0; i < parts.Count; i++)
                {
                    using var made = PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, from, parts[i].Pages)), lockedLike: document);
                    made.Save(SafeFile.FreeName(Path.Combine(folder, $"{name} {parts[i].Name}.pdf")));
                    ((IProgress<int>)progress).Report(i + 1);
                }
            });
            _isWorking = false;
            Close();
            _view.Say(Ui.Count(parts.Count, "1 file made", "{0} files made"));
            FileActions.ShowInFolder(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfFormatException)
        {
            AppDiagnostics.LogError("split", ex);
            _isWorking = false;
            _split.IsEnabled = _way.IsEnabled = _number.IsEnabled = _ranges.IsEnabled = true;
            Say(Ui.Explain(ex));
        }
    }
}
