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
using DragDropEffects = System.Windows.DragDropEffects;
using FontFamily = System.Windows.Media.FontFamily;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

/// <summary>The window: tabs at the top, a toolbar, and the file.</summary>
internal sealed partial class MainWindow : Window
{
    private readonly TabStrip _tabs = new() { VerticalAlignment = VerticalAlignment.Stretch };
    private readonly Border _bar = new();
    private readonly Grid _files = new();
    private readonly Grid _layout = new();
    private readonly Border _head = new();
    private readonly DockPanel _top;
    private readonly double _buttonsLeft;
    private readonly List<FileView> _views = [];
    private readonly ToolButton _update;
    private StartPage? _start;
    private bool _isClosing, _mayClose, _waitsForFiles;
    private int _opening;

    /// <param name="opensFiles">Files are opened next, so there is no need for the page that shows without one.</param>
    public MainWindow(bool opensFiles = false)
    {
        _waitsForFiles = opensFiles;
        var now = SettingsStore.Now;
        Title = AppIdentity.Name;
        MinWidth = 560;
        MinHeight = 420;
        var area = SystemParameters.WorkArea;
        Width = Math.Min(now.WindowWidth, Math.Max(MinWidth, area.Width - 40));
        Height = Math.Min(now.WindowHeight, Math.Max(MinHeight, area.Height - 40));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = UiChrome.UiFontFamily;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");
        if (now.IsMaximized)
            WindowState = WindowState.Maximized;

        var (left, right) = TitleBar.Extend(this);
        _update = new ToolButton(Icons.Refresh, "Update", null, ShowUpdates, showText: true) { Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
        _top = new DockPanel { Height = TitleBar.Height, Children = { _update.Docked(Dock.Right), _tabs } };
        _top.Margin = new Thickness(_buttonsLeft = left, 0, right, 0);
        LocalizationService.SetIsLeftToRight(_top, true);
        BuildBar();
        _head.Child = new StackPanel { Children = { _top, _bar } };
        _head.VerticalAlignment = VerticalAlignment.Top;
        _layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _layout.RowDefinitions.Add(new RowDefinition());
        if (TitleBar.SideReachesTop)
            Grid.SetRowSpan(_files, 2);
        _layout.Children.Add(TitleBar.SideReachesTop ? _files : _files.At(row: 1));
        _layout.Children.Add(_head);
        Content = _layout;
        LocalizationService.ApplyTo(this);
        WindowReveal.ShowWhenDrawn(this);
        UiScale.ApplyToWindow(this, _layout, scaleWindowBounds: false);

        _tabs.Selected += index => Select(index);
        _tabs.CloseWanted += index => _ = CloseAsync(_views[index]);
        _tabs.AddWanted += ChooseFiles;
        _tabs.Moved += (from, to) =>
        {
            var (view, current) = (_views[from], Current);
            _views.RemoveAt(from);
            _views.Insert(to, view);
            Select(current is null ? -1 : _views.IndexOf(current));
        };
        _tabs.MenuWanted += ShowTabMenu;

        AllowDrop = true;
        DragOver += (_, e) =>
        {
            if (e.Handled)
                return;
            e.Handled = true;
            bool fits = Dropping.FilesOf(e.Data).Length > 0;
            e.Effects = fits ? DragDropEffects.Copy : DragDropEffects.None;
            _start?.ShowDrop(fits);
        };
        DragLeave += (_, _) => _start?.ShowDrop(false);
        Drop += (_, e) =>
        {
            _start?.ShowDrop(false);
            if (e.Handled)
                return;
            e.Handled = true;
            var files = Dropping.FilesOf(e.Data);
            // The program that they come from waits until this is done.
            if (files.Length > 0)
                Dispatcher.BeginInvoke(() => _ = OpenAsync(files));
        };
        PreviewKeyDown += KeyPressed;
        SizeChanged += (_, _) => FitBar();
        _head.SizeChanged += (_, _) => PlaceBelowHead();
        Theme.Changed += LookChanged;
        SettingsStore.Changed += LookChanged;
        Closed += (_, _) =>
        {
            Theme.Changed -= LookChanged;
            SettingsStore.Changed -= LookChanged;
        };
        FitHead();
        Update();
    }

    private static string T(string text) => Ui.T(text);
    public FileView? Current { get; private set; }
    public IReadOnlyList<FileView> Views => _views;

    private void LookChanged()
    {
        foreach (var view in _views)
            view.LookChanged();
        Update();
    }

    /// <summary>The page that shows without a file is made when it is needed for the first time.</summary>
    private void ShowStart(bool shows)
    {
        if (shows && _start is null && !_waitsForFiles)
        {
            _start = new StartPage();
            _start.OpenWanted += ChooseFiles;
            _start.FileChosen += path => _ = OpenAsync([path]);
            _start.MergeWanted += () => MergeDialog.Open(this);
            _start.PicturesWanted += ChoosePictures;
            LocalizationService.ApplyTo(_start);
            _files.Children.Insert(0, _start);
            PlaceBelowHead();
        }

        if (_start is not null)
            _start.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
    }

    // Where the panel goes up to the top, the tabs and the toolbar are beside it

    private void PlaceBelowHead()
    {
        if (!TitleBar.SideReachesTop)
            return;
        double height = _head.ActualHeight;
        if (_start is not null)
            _start.Margin = new Thickness(0, height, 0, 0);
        foreach (var view in _views)
            view.Head = height;
    }

    private void FitHead()
    {
        if (TitleBar.SideReachesTop)
        {
            double side = Current?.PanelRoom ?? 0;
            _head.Margin = new Thickness(side, 0, 0, 0);
            _top.Margin = new Thickness(side > 0 ? 8 : _buttonsLeft, 0, _top.Margin.Right, 0);
            // Without the panel, the tabs and the toolbar are on the glass.
            _head.SetResourceReference(Border.BackgroundProperty, side > 0 ? "SolidBackgroundFillColorBaseBrush" : "SidebarBackgroundBrush");
        }

        FitBar();
    }

    // Opening

    private void ChooseFiles()
    {
        var files = FilePicking.Open(this, "Open", many: true);
        if (files.Length > 0)
            _ = OpenAsync(files);
    }

    private void ChoosePictures()
    {
        var files = FilePicking.Open(this, "Pictures to PDF", many: true, documents: false);
        if (files.Length > 0)
            _ = JoinAsync(files);
    }

    /// <summary>Opens PDFs in tabs of their own. Pictures become one new PDF.</summary>
    public async Task OpenAsync(IReadOnlyList<string> paths, bool isReopening = false)
    {
        var problems = new List<string>();
        _opening++;
        Update();
        try
        {
            var pictures = paths.Where(Dropping.IsPicture).ToList();
            foreach (string given in paths.Except(pictures))
            {
                string path = given;
                try
                {
                    path = Path.GetFullPath(given);
                    if (_views.Find(view => view.File.Document.Path is { } open && SettingsStore.IsSame(open, path)) is { } there)
                    {
                        Select(_views.IndexOf(there));
                        continue;
                    }

                    if (await ReadAsync(path) is not { } document)
                        continue;
                    var view = Add(document, Path.GetFileName(path));
                    var before = SettingsStore.Find(path);
                    view.Reader.StartAt(Math.Min(before?.Page ?? 0, view.File.PageCount - 1), before?.Down ?? 0, before?.Zoom ?? SettingsStore.Now.DefaultZoom);
                    if (!isReopening)
                        Remember(view);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfFormatException or ArgumentException or NotSupportedException or OutOfMemoryException)
                {
                    AppDiagnostics.LogWarning("open", ex.GetType().Name + " " + ex.HResult.ToString("X"));
                    // Files that were open the last time may be gone now, and nobody asked for them.
                    if (!isReopening)
                        problems.Add(Path.GetFileName(path) + ": " + Ui.Explain(ex));
                }
            }

            if (pictures.Count > 0)
                await JoinAsync(pictures);
        }
        finally
        {
            _opening--;
            _waitsForFiles = false;
            Update();
        }

        if (!isReopening)
            SettingsStore.Save();
        if (problems.Count > 0)
            Question.Tell(this, problems.Count == 1 ? "This file could not be opened" : "Some files could not be opened", string.Join("\n", problems.Take(8)));
    }

    /// <returns>Null when someone does not know the password.</returns>
    private async Task<PdfDocument?> ReadAsync(string path)
    {
        try
        {
            return await Task.Run(() => PdfDocument.Open(path));
        }
        catch (PasswordNeededException)
        {
            PdfDocument? opened = null;
            PasswordDialog.Ask(this, Ui.T("{0} has a password.", Path.GetFileName(path)), password =>
            {
                try
                {
                    opened = PdfDocument.Open(path, password);
                    return true;
                }
                catch (PasswordNeededException)
                {
                    return false;
                }
            });
            return opened;
        }
    }

    /// <summary>Makes one new PDF of several files.</summary>
    public async Task JoinAsync(IReadOnlyList<string> paths)
    {
        _opening++;
        Update();
        try
        {
            using var sources = await Task.Run(() => Sources.Open(paths, null, CancellationToken.None));
            if (!sources.AskForPasswords(this) || sources.IsEmpty)
                return;
            var document = await Task.Run(() =>
            {
                var made = PdfDocument.Create((edit, pages) => pages.AddRange(sources.AddTo(edit, staysOpen: true)));
                if (!sources.IsOvertaken)
                    return made;
                made.Dispose();
                throw new FileChangedException();
            });
            var view = Add(document, sources.Count == 1 ? sources.FirstName + ".pdf" : T("Merged") + ".pdf");
            view.Reader.StartAt(0, 0, SettingsStore.Now.DefaultZoom);
            if (sources.HasLocked)
                view.Say(T("The new file has no password. You can give it one."));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfFormatException or OutOfMemoryException)
        {
            AppDiagnostics.LogError("join", ex);
            Question.Tell(this, "That did not work", Ui.Explain(ex));
        }
        finally
        {
            _opening--;
            Update();
        }
    }

    public FileView Add(PdfDocument document, string name)
    {
        var file = new OpenFile(document, name) { Window = this };
        var view = new FileView(file);
        view.StateChanged += () => { if (view == Current) Update(); else ShowTabs(); };
        view.DocumentMade += (made, title) => Add(made, title);
        view.PanelMoved += () => { if (view == Current) FitHead(); };
        view.Head = TitleBar.SideReachesTop ? _head.ActualHeight : 0;
        view.Reader.TwoPages = SettingsStore.Now.TwoPages;
        view.IsActive = false;
        LocalizationService.ApplyTo(view);
        _files.Children.Add(view);
        _views.Insert(Current is null ? _views.Count : _views.IndexOf(Current) + 1, view);
        Select(_views.IndexOf(view));
        // The first change needs all that is in the file. It is read once the pages are there, while nobody waits.
        _ = Task.Delay(1500).ContinueWith(_ => document.GetReady(), TaskScheduler.Default);
        return view;
    }

    public void Select(int index)
    {
        var view = index >= 0 && index < _views.Count ? _views[index] : null;
        if (view != Current)
        {
            if (Current is not null)
                Current.IsActive = false;
            Current = view;
            if (view is not null)
            {
                view.IsActive = true;
                view.ShowPanel();
                view.UpdateLayout();
                view.Reader.KeyTarget.Focus();
            }
            else
            {
                _start?.Refresh();
            }

            FitHead();
        }

        Update();
    }

    // Closing

    private static void Remember(FileView view)
    {
        if (view.File.Document.Path is not { } path)
            return;
        var (page, down) = view.Reader.Place;
        SettingsStore.Remember(path, page, down, view.Reader.Zoom);
    }

    /// <returns>False when it stays open.</returns>
    public async Task<bool> CloseAsync(FileView view)
    {
        if (view.IsBusy)
            return false;
        view.Reader.EndTyping();
        view.Reader.FinishStrokes();
        if (view.File.Document.IsUnsaved || view.File.MarkCount > 0)
        {
            Select(_views.IndexOf(view));
            int answer = Question.Ask(this, "Save the changes?", Ui.T("{0} was changed. Without saving, that is lost.", view.File.Title), "Cancel", "Don't save", "Save");
            if (answer == 0 || answer == 2 && !await view.SaveAsync())
                return false;
        }

        Remember(view);
        SettingsStore.Save();
        int index = _views.IndexOf(view);
        _views.Remove(view);
        _files.Children.Remove(view);
        if (view == Current)
        {
            Current = null;
            Select(Math.Min(index, _views.Count - 1));
        }

        view.IsActive = false;
        view.File.Dispose();
        Update();
        return true;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_mayClose || e.Cancel)
            return;
        e.Cancel = true;
        if (!_isClosing)
            _ = CloseAllAsync();
    }

    private async Task CloseAllAsync()
    {
        _isClosing = true;
        try
        {
            var now = SettingsStore.Now;
            now.OpenFiles = now.ReopenFiles ? [.. _views.Select(view => view.File.Document.Path).OfType<string>()] : [];
            now.CurrentFile = Math.Max(0, now.OpenFiles.IndexOf(Current?.File.Document.Path ?? ""));
            now.IsMaximized = WindowState == WindowState.Maximized;
            if (WindowState == WindowState.Normal)
                (now.WindowWidth, now.WindowHeight) = (Math.Max(MinWidth, ActualWidth), Math.Max(MinHeight, ActualHeight));
            // First those that ask something. The others stay, in case someone cancels.
            foreach (var view in _views.Where(view => view.File.Document.IsUnsaved || view.File.MarkCount > 0).ToList())
                if (!await CloseAsync(view))
                    return;
            foreach (var view in _views)
                Remember(view);
            SettingsStore.Save();
            _mayClose = true;
            // Not from inside of the question whether it may close.
            _ = Dispatcher.BeginInvoke(Close);
        }
        finally
        {
            _isClosing = false;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        foreach (var view in _views)
        {
            view.IsActive = false;
            view.File.Dispose();
        }
    }

    // Keys

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        bool isTyping = Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            // With Alt, Windows gives the key in another place.
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key is not (Key.Left or Key.Right) || control || isTyping || Current is not { } reading)
                return;
            e.Handled = true;
            if (key == Key.Left)
                reading.Reader.GoBack();
            else
                reading.Reader.GoForward();
            return;
        }

        var view = Current is { IsBusy: false } ready ? ready : null;
        Action? act = (e.Key, control, shift) switch
        {
            (Key.O, true, false) => ChooseFiles,
            (Key.Tab, true, _) when _views.Count > 1 => () => Select((_views.IndexOf(Current!) + (shift ? _views.Count - 1 : 1)) % _views.Count),
            (Key.F1, false, false) => () => Ui.OpenAddress(AppIdentity.Website),
            _ when view is null => null,
            (Key.W or Key.F4, true, false) => () => _ = CloseAsync(view),
            (Key.S, true, false) => () => _ = view.SaveAsync(),
            (Key.S, true, true) => () => _ = view.SaveAsync(asNew: true),
            (Key.P, true, false) => () => Printing.Open(view),
            (Key.F, true, false) => () => view.ShowSearch(),
            (Key.F3, false, _) => () => view.Panel.Go(shift ? -1 : 1),
            (Key.Z, true, false) when !isTyping => view.File.Undo,
            (Key.Y, true, false) or (Key.Z, true, true) when !isTyping => view.File.Redo,
            (Key.OemOpenBrackets, true, false) => view.Reader.GoBack,
            (Key.OemCloseBrackets, true, false) => view.Reader.GoForward,
            (Key.G, true, false) => () => { _page.Focus(); _page.SelectAll(); },
            (Key.OemPlus or Key.Add, true, _) => () => view.Reader.Step(true),
            (Key.OemMinus or Key.Subtract, true, _) => () => view.Reader.Step(false),
            (Key.D0 or Key.NumPad0, true, false) => () => view.Reader.Zoom = Reader.FitPage,
            (Key.D1 or Key.NumPad1, true, false) => () => view.Reader.Zoom = 100,
            (Key.D2 or Key.NumPad2, true, false) => () => view.Reader.Zoom = Reader.FitWidth,
            (Key.R, true, _) => () => view.TurnCurrent(shift ? -90 : 90),
            (Key.F4, false, false) => TogglePanel,
            (Key.D, true, false) => () => AboutFileDialog.Open(view),
            _ => null,
        };
        if (act is null)
            return;
        e.Handled = true;
        act();
    }
}
