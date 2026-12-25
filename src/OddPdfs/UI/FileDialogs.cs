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
using ComboBox = System.Windows.Controls.ComboBox;
using DragDropEffects = System.Windows.DragDropEffects;
using Size = System.Windows.Size;
using TextBox = Wpf.Ui.Controls.TextBox;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

/// <summary>Puts a password on a file, changes it or takes it away.</summary>
internal sealed class LockDialog : Dialog
{
    private readonly PasswordBox _first = new() { FontSize = Sizes.Text }, _second = new() { FontSize = Sizes.Text };
    private readonly FileView _view;

    private LockDialog(FileView view) : base(view.File.Window, "Password")
    {
        _view = view;
        bool isLocked = view.File.Document.Lock is not null;
        Body.Children.Add(Ui.Text(T(isLocked ? "This file has a password. You can change it or take it away." : "Whoever opens this file has to know the password.")));
        Body.Children.Add(Labeled("New password", _first));
        Body.Children.Add(Labeled("The same again", _second));
        var hint = Ui.Text(T("Write it down somewhere safe. Nobody can open the file without it, and there is no way to get it back."), Sizes.SmallText, quiet: true);
        hint.Margin = new Thickness(0, 12, 0, 0);
        Body.Children.Add(hint);
        var set = WindowParts.Answer(isLocked ? "Change password" : "Set password", Set, does: true);
        set.IsDefault = true;
        var remove = new ToolButton(Icons.Unlock, "Take it away", null, Remove, showText: true);
        Build(isLocked ? remove : null, WindowParts.Answer("Cancel", Close, cancels: true), set);
        // What was said is about what was typed before.
        _first.PasswordChanged += (_, _) => Say("");
        _second.PasswordChanged += (_, _) => Say("");
        Loaded += (_, _) => _first.Focus();
    }

    public static void Open(FileView view)
    {
        // Whoever only may read it can't take the lock off.
        if (view.File.May(Rights.All) && view.File.MayStart(Rights.All))
            new LockDialog(view).ShowDialog();
    }

    internal static LockDialog ForTest(FileView view) => new(view);

    private void Set()
    {
        if (_first.Password.Length == 0)
        {
            Say(T("Type a password first."));
            _first.Focus();
        }
        else if (_first.Password != _second.Password)
        {
            _second.Clear();
            Say(T("The two are not the same."));
            _second.Focus();
        }
        else
        {
            Change("Password", new PasswordLock(_first.Password, null), "Save the file to lock it.");
        }
    }

    private void Remove() => Change("Take the password away", null, "Save the file to unlock it.");

    private void Change(string name, PasswordLock? wanted, string done)
    {
        _view.File.Prepare();
        try
        {
            _view.File.Document.SetLock(T(name), wanted);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfFormatException)
        {
            OddSnap.Services.AppDiagnostics.LogError("lock", ex);
            Say(Ui.Explain(ex));
            return;
        }

        Close();
        _view.Say(T(done));
    }
}

/// <summary>Several files that become one.</summary>
internal sealed class MergeDialog : Dialog
{
    private readonly MainWindow _window;
    private readonly List<string> _files = [];
    /// <summary>A file that is open and not saved as it is now, and what stands for it in the list.</summary>
    private readonly (FileView View, string Name)? _unsaved;
    private readonly StackPanel _list = new() { Background = System.Windows.Media.Brushes.Transparent };
    private readonly Wpf.Ui.Controls.Button _merge;
    private readonly System.Windows.Controls.CheckBox _named = Check("A chapter for each file");
    private const double RowHeight = 36;
    private int _carried = -1;

    private MergeDialog(MainWindow window, IEnumerable<string> files, FileView? unsaved = null) : base(window, "Merge files", 520)
    {
        _window = window;
        if (unsaved is not null)
        {
            _unsaved = (unsaved, unsaved.File.Document.Path ?? unsaved.File.Title);
            files = files.Prepend(_unsaved.Value.Name);
        }

        Body.Children.Add(Ui.Text(T("PDFs and pictures become one new PDF, in this order. The files themselves stay as they are.")));
        Body.Children.Add(new ScrollViewer { MaxHeight = 320, Margin = new Thickness(0, 12, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = _list });
        var add = new ToolButton(Icons.Add, "Add files", null, () => Add(FilePicking.Open(this, "Add files", many: true)), showText: true) { HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        Body.Children.Add(add);
        _named.IsChecked = true;
        Body.Children.Add(_named);
        _merge = WindowParts.Answer("Merge", Merge, does: true);
        _merge.IsDefault = true;
        Build(CopyAsCommand(() => Copied.Merge(_files, _named.IsChecked == true)), WindowParts.Answer("Cancel", Close, cancels: true), _merge);
        _list.MouseLeftButtonDown += (_, e) =>
        {
            // A button of the row took it. The rows are made anew while one is carried, and the button would be gone.
            if (e.Handled)
                return;
            int row = (int)(e.GetPosition(_list).Y / RowHeight);
            if (row >= _files.Count || _files.Count < 2)
                return;
            _carried = row;
            _list.CaptureMouse();
            ShowFiles();
        };
        _list.MouseMove += (_, e) =>
        {
            if (_carried < 0)
                return;
            int row = Math.Clamp((int)(e.GetPosition(_list).Y / RowHeight), 0, _files.Count - 1);
            if (row == _carried)
                return;
            string file = _files[_carried];
            _files.RemoveAt(_carried);
            _files.Insert(row, file);
            _carried = row;
            ShowFiles();
        };
        _list.MouseLeftButtonUp += (_, _) => _list.ReleaseMouseCapture();
        _list.LostMouseCapture += (_, _) =>
        {
            // It is also told when a button of a row lets go of the mouse. With new rows, its click would never come.
            if (_carried < 0)
                return;
            _carried = -1;
            ShowFiles();
        };
        AllowDrop = true;
        DragOver += (_, e) => { e.Handled = true; e.Effects = Dropping.FilesOf(e.Data).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None; };
        Drop += (_, e) => { e.Handled = true; Add(Dropping.FilesOf(e.Data)); };
        Add(files);
    }

    /// <param name="with">A file that is open and comes first.</param>
    public static void Open(MainWindow window, FileView? with = null)
    {
        if (with?.File.Document is { } document && (document.Path is null || document.IsUnsaved))
        {
            // It is not on the disk as it is here, so its pages are taken from the window.
            if (with.File.May(Rights.Arrange))
                new MergeDialog(window, [], with).ShowDialog();
            return;
        }

        string[] first = with?.File.Document.Path is { } path ? [path] : FilePicking.Open(window, "Merge files", many: true);
        if (first.Length > 0)
            new MergeDialog(window, first).ShowDialog();
    }

    internal IReadOnlyList<string> Files => _files;
    internal StackPanel List => _list;

    internal static MergeDialog ForTest(MainWindow window, IEnumerable<string> files, FileView? unsaved = null) => new(window, files, unsaved);

    private void Add(IEnumerable<string> files)
    {
        _files.AddRange(files);
        ShowFiles();
    }

    private void ShowFiles()
    {
        _list.Children.Clear();
        for (int i = 0; i < _files.Count; i++)
        {
            int number = i;
            var name = Ui.Text(_files[i] == _unsaved?.Name ? Ui.T("{0}, as it is now", Path.GetFileName(_files[i])) : Path.GetFileName(_files[i]));
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.VerticalAlignment = VerticalAlignment.Center;
            name.ToolTip = _files[i];
            var up = new ToolButton(Icons.Up, "Up", null, () => Move(number, -1)) { IsEnabled = i > 0 };
            var down = new ToolButton(Icons.Down, "Down", null, () => Move(number, 1)) { IsEnabled = i < _files.Count - 1 };
            var remove = new ToolButton(Icons.Close, "Remove", null, () => { _files.RemoveAt(number); ShowFiles(); });
            var picture = new IconView(Dropping.IsPicture(_files[i]) ? Icons.Picture : Icons.Document) { Margin = new Thickness(4, 0, 10, 0) };
            var line = new DockPanel { Height = RowHeight, Cursor = System.Windows.Input.Cursors.Hand, Children = { picture.Docked(Dock.Left), WindowParts.Row(0, up, down, remove).Docked(Dock.Right), name } };
            if (i == _carried)
                line.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "SubtleFillColorSecondaryBrush");
            _list.Children.Add(line);
        }

        LocalizationService.ApplyTo(_list);
        _merge.IsEnabled = _files.Count > 1;
    }

    private void Move(int from, int by)
    {
        (_files[from], _files[from + by]) = (_files[from + by], _files[from]);
        ShowFiles();
    }

    private void Merge()
    {
        Close();
        _ = MergeAsync();
    }

    private async Task MergeAsync()
    {
        if (_unsaved is not { } unsaved || !_files.Contains(unsaved.Name))
            await _window.JoinAsync([.. _files], named: _named.IsChecked == true);
        else if (await unsaved.View.TakePagesAsync([.. Enumerable.Range(0, unsaved.View.File.PageCount)]) is { } pages)
            await _window.JoinAsync([.. _files], (unsaved.Name, pages, unsaved.View.File.Document.Lock is not null), _named.IsChecked == true);
    }
}

/// <summary>Saves pages as pictures.</summary>
internal sealed class PicturesDialog : Dialog
{
    private static readonly double[] Dpis = [96, 150, 300, 600];

    private readonly FileView _view;
    private readonly ComboBox _what = Choice(0, "The pages", "Only the pictures on them");
    private readonly ComboBox _kind = Choice(0, "PNG, every detail", "JPEG, smaller files"), _dpi = Choice(1, "For screens (96 dpi)", "Sharp (150 dpi)", "For printing (300 dpi)", "Very large (600 dpi)");
    private readonly TextBox _pages = Entry("", "All, or 1-3, 5");
    private readonly Wpf.Ui.Controls.Button _save;
    private readonly CancellationTokenSource _stop = new();
    private bool _isWorking;

    private PicturesDialog(FileView view) : base(view.File.Window, "Save pages as pictures")
    {
        _view = view;
        Body.Children.Add(Labeled("What becomes a picture", _what, top: 0));
        Body.Children.Add(Labeled("Pages", _pages));
        Body.Children.Add(_looks);
        _looks.Children.Add(Labeled("Kind", _kind));
        _looks.Children.Add(Labeled("Sharpness", _dpi));
        _what.SelectionChanged += (_, _) => Update();
        _save = WindowParts.Answer("Choose a folder", () => _ = SaveAsync(), does: true);
        _save.IsDefault = true;
        _pages.TextChanged += (_, _) => Update();
        Build(CopyAsCommand(() => _view.File.Document.Path is { } path ? OnlyInside ? Copied.SavedPictures(path, _pages.Text) : Copied.Pictures(path, _kind.SelectedIndex == 1, Dpis[Math.Max(0, _dpi.SelectedIndex)], _pages.Text) : null),
            WindowParts.Answer("Cancel", () => { _stop.Cancel(); if (!_isWorking) Close(); }, cancels: true), _save);
        Update();
    }

    protected override bool CanClose => !_isWorking;

    public static void Open(FileView view)
    {
        if (view.File.May(Rights.Copy))
            new PicturesDialog(view).ShowDialog();
    }

    internal static PicturesDialog ForTest(FileView view) => new(view);
    internal void OnlyInsideForTest() => _what.SelectedIndex = 1;

    private readonly StackPanel _looks = new();
    private bool OnlyInside => _what.SelectedIndex == 1;

    private List<int>? Wanted => _pages.Text.Trim().Length == 0 ? [.. Enumerable.Range(0, _view.File.PageCount)] : PageRanges.Read(_pages.Text, _view.File.PageCount);

    private void Update()
    {
        var pages = Wanted;
        _save.IsEnabled = pages is { Count: > 0 };
        _looks.Visibility = OnlyInside ? Visibility.Collapsed : Visibility.Visible;
        Say(pages is null ? T("These page numbers don't fit this file.") : OnlyInside ? T("Each one is saved once, as it is in the file.") : Ui.Count(pages.Count, "It becomes 1 picture.", "It becomes {0} pictures."));
    }

    private async Task SaveAsync()
    {
        if (Wanted is not { Count: > 0 } pages || FilePicking.Folder(this, "Where the pictures go", _view.File.Document.Path is { } path ? Path.GetDirectoryName(path) : null) is not { } folder)
            return;
        bool jpeg = _kind.SelectedIndex == 1, inside = OnlyInside;
        double dpi = Dpis[Math.Max(0, _dpi.SelectedIndex)];
        string name = Path.GetFileNameWithoutExtension(_view.File.Title), digits = new('0', _view.File.PageCount.ToString().Length);
        var document = _view.File.Document;
        var known = new HashSet<object>();
        _isWorking = true;
        _save.IsEnabled = _what.IsEnabled = _pages.IsEnabled = _kind.IsEnabled = _dpi.IsEnabled = false;
        IProgress<int> progress = new Progress<int>(done => Say(Ui.T("{0} of {1}", done, pages.Count), working: true));
        try
        {
            int count = await Task.Run(() => document.AsItIs(view =>
            {
                int done = 0, saved = 0;
                foreach (int page in inside ? pages.Distinct() : [])
                {
                    if (_stop.IsCancellationRequested)
                        break;
                    foreach (var (made, data) in PdfCommands.PicturesOn(document, [page], name, known))
                    {
                        string to = SafeFile.FreeName(Path.Combine(folder, made));
                        SafeFile.Write(to, stream => stream.Write(data), replace: false);
                        saved++;
                    }

                    progress.Report(++done);
                }

                if (inside)
                    return saved;
                foreach (int page in pages)
                {
                    if (_stop.IsCancellationRequested)
                        break;
                    string to = SafeFile.FreeName(Path.Combine(folder, $"{name} {(page + 1).ToString(digits)}{(jpeg ? ".jpg" : ".png")}"));
                    byte[] data = PdfCommands.PageAsPicture(view, page, dpi, jpeg);
                    SafeFile.Write(to, stream => stream.Write(data), replace: false);
                    progress.Report(++done);
                }

                return done;
            }));
            _isWorking = false;
            Close();
            _view.Say(count == 0 && inside ? T("There are no pictures on these pages.") : Ui.Count(count, "1 picture saved", "{0} pictures saved"));
            if (count > 0)
                FileActions.ShowInFolder(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfFormatException or OutOfMemoryException)
        {
            AppDiagnostics.LogError("pictures", ex);
            _isWorking = false;
            _save.IsEnabled = _what.IsEnabled = _pages.IsEnabled = _kind.IsEnabled = _dpi.IsEnabled = true;
            Say(Ui.Explain(ex));
        }
    }
}

/// <summary>What a file says about itself.</summary>
internal sealed class AboutFileDialog : Dialog
{
    private AboutFileDialog(FileView view) : base(view.File.Window, "About this file", 480)
    {
        var document = view.File.Document;
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(132) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        void Add(string name, string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;
            int row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = Ui.Text(T(name), quiet: true);
            var text = Ui.Text(value);
            label.Margin = text.Margin = new Thickness(0, 0, 0, 8);
            grid.Children.Add(label.At(row: row));
            grid.Children.Add(text.At(column: 1, row: row));
        }

        string About(string tag)
        {
            string text = document.View.GetAbout(tag);
            return text.Length > 300 ? text[..300] + "…" : text;
        }

        var (width, height) = document.View.GetSize(view.Reader.CurrentPage);
        Add("Name", view.File.Title);
        Add("Folder", document.Path is { } path ? Path.GetDirectoryName(path) : null);
        Add("Size", document.Path is { } file && File.Exists(file) ? Ui.SizeOf(new FileInfo(file).Length) : null);
        Add("Pages", document.View.PageCount.ToString("N0", System.Globalization.CultureInfo.CurrentCulture));
        Add("Page size", PaperOf(width, height));
        var entries = new Dictionary<string, TextBox>();
        foreach (string tag in (string[])["Title", "Author", "Subject", "Keywords"])
        {
            int row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = Ui.Text(T(tag), quiet: true);
            label.VerticalAlignment = VerticalAlignment.Center;
            var box = entries[tag] = Entry(document.View.GetAbout(tag));
            box.Named(T(tag));
            box.Margin = new Thickness(0, 0, 0, 6);
            grid.Children.Add(label.At(row: row));
            grid.Children.Add(box.At(column: 1, row: row));
        }

        Add("Made with", About("Creator"));
        Add("Created", DateOf(About("CreationDate")));
        Add("Changed", DateOf(About("ModDate")));
        Add("Password", T(document.Lock is not null ? "Yes" : "No"));
        if (document.Rights != Rights.All)
            Add("Not allowed", string.Join(", ", new[] { (Rights.Print, "Print"), (Rights.Copy, "Copy"), (Rights.Change, "Change"), (Rights.Annotate, "Add notes"), (Rights.FillForms, "Fill in forms"), (Rights.Arrange, "Arrange pages") }.Where(right => !document.Rights.HasFlag(right.Item1)).Select(right => T(right.Item2))));
        if (document.SignatureCount > 0)
            Add("Digital signature", T(document.KeepsSignatures ? "Yes. OddPDFs can't check who it is from." : "Yes, but the file was changed since."));
        Body.Children.Add(grid);
        var before = entries.ToDictionary(entry => entry.Key, entry => entry.Value.Text);
        var save = WindowParts.Answer("Save", () =>
        {
            var changed = entries.Where(entry => entry.Value.Text != before[entry.Key]).ToDictionary(entry => entry.Key, entry => entry.Value.Text.Trim());
            Close();
            if (view.File.Edit("About this file", (edit, _) => AboutFile.Set(edit, changed)))
                view.Say(T("Changed. Save the file to keep it."));
        }, does: true);
        save.IsDefault = true;
        save.IsEnabled = false;
        foreach (var entry in entries)
            entry.Value.TextChanged += (_, _) => save.IsEnabled = entries.Any(one => one.Value.Text != before[one.Key]);
        Build(null, WindowParts.Answer("Close", Close, cancels: true), save);
    }

    public static void Open(FileView view) => new AboutFileDialog(view).ShowDialog();

    internal static AboutFileDialog ForTest(FileView view) => new(view);

    internal static string PaperOf(double width, double height)
    {
        double mmWidth = width / 72 * 25.4, mmHeight = height / 72 * 25.4;
        bool isInch = !System.Globalization.RegionInfo.CurrentRegion.IsMetric;
        string size = isInch ? Ui.T("{0} × {1} in", (width / 72).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture), (height / 72).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture))
            : Ui.T("{0} × {1} mm", Math.Round(mmWidth), Math.Round(mmHeight));
        var (small, large) = (Math.Min(mmWidth, mmHeight), Math.Max(mmWidth, mmHeight));
        foreach (var (name, a, b) in ((string, double, double)[])[("A3", 297, 420), ("A4", 210, 297), ("A5", 148, 210), ("Letter", 215.9, 279.4), ("Legal", 215.9, 355.6)])
            if (Math.Abs(small - a) < 2 && Math.Abs(large - b) < 2)
                return $"{name}, {size}";
        return size;
    }

    /// <summary>D:20240131120000+01'00' as people write it.</summary>
    internal static string? DateOf(string text)
    {
        string digits = new([.. text.SkipWhile(letter => !char.IsAsciiDigit(letter)).TakeWhile(char.IsAsciiDigit)]);
        return digits.Length >= 8 && DateTime.TryParseExact(digits.PadRight(12, '0')[..12], "yyyyMMddHHmm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date)
            ? date.ToString("f", System.Globalization.CultureInfo.CurrentCulture) : null;
    }
}
