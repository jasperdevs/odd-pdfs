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
    private readonly ToolButton _update, _withoutFile;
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
        _withoutFile = new ToolButton(Icons.More, "More", null) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
        _withoutFile.Click += () =>
        {
            var menu = Menu(_withoutFile);
            menu.Items.Add(FileView.Entry("Merge files...", () => MergeDialog.Open(this)));
            menu.Items.Add(FileView.Entry("Pictures to PDF...", ChoosePictures));
            menu.Items.Add(new Separator());
            menu.Items.Add(FileView.Entry("Settings", ShowSettings));
            Open(menu);
        };
        _top = new DockPanel { Height = TitleBar.Height, Children = { _withoutFile.Docked(Dock.Right), _update.Docked(Dock.Right), _tabs } };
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
        _tabs.PulledOut += index => { if (_views.Count > 1 && !_views[index].IsBusy) MoveToNewWindow(_views[index]); };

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
        void Resize(double scale)
        {
            UiScale.ApplyToWindow(this, _layout, scaleWindowBounds: false);
            FitHead();
            FitBar();
        }

        UiScale.Changed += Resize;
        Closed += (_, _) =>
        {
            UiScale.Changed -= Resize;
            Theme.Changed -= LookChanged;
            SettingsStore.Changed -= LookChanged;
        };
        KeepCount();
        FitHead();
        Update();
        // When it is there, all words are looked up once more. A file that came in before would lose its name and its size.
        Loaded += (_, _) => Dispatcher.BeginInvoke(Update);
    }

    // More than one window

    private static readonly List<MainWindow> _all = [];

    /// <summary>All of them. The last one is the one that was used last.</summary>
    public static IReadOnlyList<MainWindow> All => _all;

    /// <summary>Shown when a file gets a window of its own.</summary>
    internal static event Action<MainWindow>? Made;

    private void KeepCount()
    {
        _all.Add(this);
        Activated += (_, _) =>
        {
            _all.Remove(this);
            _all.Add(this);
            // After another window was closed, nothing in this one may have the keys yet.
            Dispatcher.BeginInvoke(GiveKeys);
        };
        _newer.Tick += (_, _) => _ = TakeNewerAsync();
        _newer.Start();
        Closed += (_, _) =>
        {
            _newer.Stop();
            _all.Remove(this);
        };
    }

    /// <summary>What isn't in the file yet, and would be lost with it.</summary>
    private static bool IsInWork(FileView view) => view.Reader.IsInHand || !view.Panel.Marking.IsCompleted;

    private readonly System.Windows.Threading.DispatcherTimer _newer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _isLooking;

    /// <summary>
    /// Another program wrote the open file again, such as one that somebody works on beside this window. The new one is
    /// shown at the same place. Changes that are not saved are never given up for it.
    /// </summary>
    internal async Task TakeNewerAsync()
    {
        if (_isLooking || !IsVisible || WindowState == WindowState.Minimized || OwnedWindows.Count > 0 || MenuSizes.IsMenuOpen || FilePicking.IsOpen || Current is not { IsBusy: false, IsReading: false, Show: null, IsOrganizing: false } view || IsInWork(view) || view.File.Document is not { Path: { } path } document)
            return;
        _isLooking = true;
        try
        {
            var now = await Task.Run(() => document.IsChangedOnDisk() ? File.GetLastWriteTimeUtc(path) : default(DateTime?));
            if (now is not { } time || view.SeenOnDisk == (time, true) || view != Current || view.IsBusy || IsInWork(view) || OwnedWindows.Count > 0)
                return;
            // It may still be written. It is only taken when nothing happened since the last look.
            if (view.SeenOnDisk != (time, false))
            {
                view.SeenOnDisk = (time, false);
                return;
            }

            view.SeenOnDisk = (time, true);
            if (IsWorthSaving(view) && document.IsOvertaken())
            {
                view.Say(T("Another program changed this file just before. Copy what you typed, because it can't be saved here."));
                return;
            }

            if (IsWorthSaving(view) || document.IsUnsaved)
            {
                view.Say(T("Another program changed this file. Your changes are still here, and saving asks first."));
                return;
            }

            if (document.Lock is not null)
            {
                view.Say(T("Another program changed this file. Close it and open it again to see the new one."));
                return;
            }

            PdfDocument newer;
            try
            {
                newer = await Task.Run(() => PdfDocument.Open(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfFormatException or PasswordNeededException or OutOfMemoryException)
            {
                AppDiagnostics.LogWarning("newer", ex.Message);
                view.SeenOnDisk = default;
                return;
            }

            // Somebody may have begun to work on it meanwhile.
            if (view != Current || view.IsBusy || MenuSizes.IsMenuOpen || FilePicking.IsOpen || IsInWork(view) || IsWorthSaving(view) || document.IsUnsaved || OwnedWindows.Count > 0 || view.IsOrganizing)
            {
                newer.Dispose();
                view.SeenOnDisk = default;
                return;
            }

            var ((page, down), zoom, tool) = (view.Reader.Place, view.Reader.Zoom, view.Reader.Tool);
            var made = Add(newer, view.File.Title);
            made.Reader.StartAt(Math.Min(page, made.File.PageCount - 1), down, zoom);
            made.Reader.Tool = tool;
            TakeOut(view);
            view.File.Dispose();
            made.Say(T("Another program changed this file. This is the new one."));
        }
        finally
        {
            _isLooking = false;
        }
    }

    /// <summary>A file gets a window of its own, for example to see two of them side by side.</summary>
    public MainWindow MoveToNewWindow(FileView view)
    {
        view.Reader.EndTyping();
        view.Reader.FinishStrokes();
        var other = new MainWindow(opensFiles: true) { _waitsForFiles = false, WindowStartupLocation = WindowStartupLocation.Manual, WindowState = WindowState.Normal };
        var area = SystemParameters.WorkArea;
        other.Left = Math.Clamp(Left + 48, area.Left, Math.Max(area.Left, area.Right - other.Width));
        other.Top = Math.Clamp(Top + 48, area.Top, Math.Max(area.Top, area.Bottom - other.Height));
        TakeOut(view);
        Made?.Invoke(other);
        other.Show();
        other.Take(view);
        other.Activate();
        return other;
    }

    private static string T(string text) => Ui.T(text);
    public FileView? Current { get; private set; }
    public IReadOnlyList<FileView> Views => _views;

    private static bool _twoPages = SettingsStore.Now.TwoPages;

    private void LookChanged()
    {
        ShowCovers();
        // Only when the setting is another one now. A file can have its own until then.
        if (_twoPages != SettingsStore.Now.TwoPages)
        {
            _twoPages = SettingsStore.Now.TwoPages;
            foreach (var view in All.SelectMany(window => window._views))
                view.Reader.TwoPages = _twoPages;
        }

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
            LocalizationService.ApplyTo(_start);
            _files.Children.Insert(0, _start);
            PlaceBelowHead();
        }

        if (_start is null)
            return;
        // What was opened since then is in its list now.
        if (shows && _start.Visibility != Visibility.Visible)
            _start.Refresh();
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
        var broken = new List<(string Name, int Lost)>();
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
                    if (Directory.Exists(path))
                    {
                        problems.Add(Path.GetFileName(path) + ": " + T("This is a folder. Open the files that are in it."));
                        continue;
                    }

                    if (All.Reverse().Select(window => (Window: window, View: window._views.Find(view => view.File.Document.Path is { } open && SettingsStore.IsSame(open, path)))).FirstOrDefault(found => found.View is not null) is { View: { } there } where)
                    {
                        where.Window.Select(where.Window._views.IndexOf(there));
                        if (where.Window != this)
                        {
                            if (where.Window.WindowState == WindowState.Minimized)
                                where.Window.WindowState = WindowState.Normal;
                            where.Window.Activate();
                        }

                        continue;
                    }

                    if (await ReadAsync(path) is not { } document)
                        continue;
                    var view = Add(document, Path.GetFileName(path));
                    if (document.IsIncomplete)
                        broken.Add((Path.GetFileName(path), document.LostPages));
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
        // Empty pages look as if nothing had ever been on them, so this has to be said, and not only for a moment.
        if (broken.Any(file => file.Lost > 0))
            Question.Tell(this, "A part of this file is missing", string.Join("\n", broken.Where(file => file.Lost > 0).Take(8).Select(file => Ui.Count(file.Lost, "1 page is empty, gone, or not complete", "{0} pages are empty, gone, or not complete") + (broken.Count > 1 ? ": " + file.Name : ".")))
                + "\n\n" + T("This happens when a download breaks off. Get the file again if you can."));
        else if (broken.Count > 0)
            Current?.Say(T("The end of this file was damaged. All of its pages are here."));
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
    /// <param name="open">One of them that is open and not saved as it is now. It is closed at the end.</param>
    /// <param name="named">Whether each file becomes a chapter.</param>
    public async Task JoinAsync(IReadOnlyList<string> paths, (string Name, PdfDocument Document, bool IsLocked)? open = null, bool named = true)
    {
        _opening++;
        Update();
        try
        {
            using var sources = await Task.Run(() => Sources.Open(paths, null, CancellationToken.None, open is { } one ? (one.Name, one.Document) : null));
            if (!sources.AskForPasswords(this) || sources.IsEmpty)
                return;
            var document = await Task.Run(() =>
            {
                var made = PdfDocument.Create((edit, pages) => pages.AddRange(sources.AddTo(edit, staysOpen: true, named)));
                if (!sources.IsOvertaken)
                    return made;
                made.Dispose();
                throw new FileChangedException();
            });
            var view = Add(document, sources.Count == 1 ? sources.FirstName + ".pdf" : T("Merged") + ".pdf");
            view.Reader.StartAt(0, 0, SettingsStore.Now.DefaultZoom);
            if (sources.HasLocked || open?.IsLocked == true)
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
        var view = new FileView(new OpenFile(document, name));
        view.Reader.TwoPages = SettingsStore.Now.TwoPages;
        LocalizationService.ApplyTo(view);
        Take(view);
        // The first change needs all that is in the file. It is read once the pages are there, while nobody waits.
        _ = Task.Delay(1500).ContinueWith(_ => document.GetReady(), TaskScheduler.Default);
        return view;
    }

    /// <summary>What this window hears of a file, until the file goes to another one.</summary>
    private readonly Dictionary<FileView, (Action Changed, Action<PdfDocument, string> Made, Action Moved)> _heard = [];

    /// <summary>Pages are dragged over the tabs, of this window or of another one.</summary>
    private static bool CarryPages(FileView from, IReadOnlyList<int> pages, System.Windows.Point at, bool isDone)
    {
        FileView? into = null;
        foreach (var window in All.Reverse())
        {
            int index = into is null ? window._tabs.At(at) : -1;
            if (index >= 0 && window._views[index] is { IsBusy: false } there && there != from)
                into = there;
            else
                index = -1;
            window._tabs.ShowTarget(isDone ? -1 : index);
        }

        if (isDone && into is not null)
            _ = from.CopyPagesToAsync(pages, into);
        return into is not null;
    }

    private void Take(FileView view)
    {
        view.File.Window = this;
        var heard = _heard[view] = (() => { if (view == Current) Update(); else ShowTabs(); }, (made, title) => Add(made, title), () => { if (view == Current) FitHead(); });
        view.StateChanged += heard.Changed;
        view.DocumentMade += heard.Made;
        view.PanelMoved += heard.Moved;
        view.PagesCarried += (pages, at, isDone) => view.File.Window == this && CarryPages(view, pages, at, isDone);
        view.Head = TitleBar.SideReachesTop ? _head.ActualHeight : 0;
        view.IsActive = false;
        _files.Children.Add(view);
        _views.Insert(Current is null ? _views.Count : _views.IndexOf(Current) + 1, view);
        Select(_views.IndexOf(view));
    }

    private void TakeOut(FileView view)
    {
        int index = _views.IndexOf(view);
        if (_heard.Remove(view, out var heard))
        {
            view.StateChanged -= heard.Changed;
            view.DocumentMade -= heard.Made;
            view.PanelMoved -= heard.Moved;
        }

        _views.Remove(view);
        _files.Children.Remove(view);
        if (view == Current)
        {
            Current = null;
            Select(Math.Min(index, _views.Count - 1));
        }

        view.IsActive = false;
        Update();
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
        // The line with the choices of a tool moves the pages down, and the next time it isn't there.
        view.Reader.Tool = Tool.Select;
        var (page, down) = view.Reader.Place;
        SettingsStore.Remember(path, page, down, view.Reader.Zoom);
    }

    /// <summary>Asks what to do with the changes. Nothing is closed yet.</summary>
    /// <returns>False when it should stay open.</returns>
    private async Task<bool> MayCloseAsync(FileView view)
    {
        if (view.IsBusy)
            return false;
        if (!await IsChangedAsync(view))
            return true;
        Select(_views.IndexOf(view));
        int answer = Question.Ask(this, "Save the changes?", Ui.T("{0} was changed. Without saving, that is lost.", view.File.Title), "Cancel", "Don't save", "Save");
        return answer == 1 || answer == 2 && await view.SaveAsync();
    }

    private static async Task<bool> IsChangedAsync(FileView view)
    {
        view.Reader.EndTyping();
        view.Reader.FinishStrokes();
        await view.Panel.Marking;
        return IsWorthSaving(view);
    }

    /// <summary>One question for all of them, when more than one was changed.</summary>
    /// <returns>False when they stay open.</returns>
    private async Task<bool> MayCloseAsync(IReadOnlyList<FileView> views)
    {
        var changed = new List<FileView>();
        foreach (var view in views)
        {
            if (view.IsBusy)
                return false;
            if (await IsChangedAsync(view))
                changed.Add(view);
        }

        if (changed.Count > 1)
        {
            const int most = 8;
            string names = string.Join("\n", changed.Take(most).Select(view => view.File.Title)) + (changed.Count > most ? "\n" + Ui.T("and {0} more", changed.Count - most) : "");
            switch (Question.Ask(this, Ui.T("Save the changes in {0} files?", changed.Count), T("Without saving, the changes in these files are lost.") + "\n\n" + names, "Cancel", "Save none", "One by one", "Save all"))
            {
                case 1:
                    return true;
                case 3:
                    foreach (var view in changed)
                    {
                        Select(_views.IndexOf(view));
                        if (!await view.SaveAsync())
                            return false;
                    }

                    return true;
                case 2:
                    break;
                default:
                    return false;
            }
        }

        foreach (var view in changed)
            if (!await MayCloseAsync(view))
                return false;
        return true;
    }

    /// <returns>False when it stays open.</returns>
    public Task<bool> CloseAsync(FileView view) => CloseAsync([view]);

    /// <summary>First all questions, then everything is closed. Whoever cancels one of them still has every file.</summary>
    private async Task<bool> CloseAsync(IReadOnlyList<FileView> views)
    {
        if (!await MayCloseAsync(views))
            return false;
        foreach (var view in views.Where(_views.Contains))
            CloseNow(view);
        return true;
    }

    private void CloseNow(FileView view)
    {
        Remember(view);
        SettingsStore.Save();
        if (view.File.Document.Path is { } closed)
            _closed.Add(closed);
        view.StopReading();
        TakeOut(view);
        view.File.Dispose();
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
            // Nothing is closed before the last answer, so whoever cancels still has every file with its changes.
            if (!await MayCloseAsync([.. _views.Where(view => !view.IsBusy || view.File.Document.IsUnsaved || view.File.MarkCount > 0)]))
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

    private void GiveKeys()
    {
        if (!IsKeyboardFocusWithin)
            Current?.KeyTarget.Focus();
    }

    /// <summary>This window has the keys again after another one of the app was closed.</summary>
    internal void TakeKeys() => Dispatcher.BeginInvoke(() =>
    {
        Activate();
        GiveKeys();
    });

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        bool control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control), shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        bool isTyping = Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            // With Alt, Windows gives the key in another place.
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            // On a Mac, the usual keys for this hide the app.
            if (key == Key.F && control && Current is { IsBusy: false } changing)
            {
                e.Handled = true;
                changing.ShowSearch();
                changing.Panel.ShowReplacing();
                return;
            }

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
        // There, Command+Tab goes to another app. What is Control on a Mac counts as the Windows key here.
        if (OperatingSystem.IsMacOS() && e.Key == Key.Tab && Keyboard.Modifiers.HasFlag(ModifierKeys.Windows))
            control = true;
        Action? act = (e.Key, control, shift) switch
        {
            (Key.O, true, false) => ChooseFiles,
            (Key.T, true, true) => ReopenLast,
            (Key.Tab, true, _) when _views.Count > 1 => () => Select((_views.IndexOf(Current!) + (shift ? _views.Count - 1 : 1)) % _views.Count),
            (Key.F1, false, false) => () => ShortcutsDialog.Open(this),
            _ when view is null => null,
            // Typing goes on in a moment, and the letters are kept for that.
            (_, false, _) when view.Reader.IsComingBack => null,
            (Key.W or Key.F4, true, false) => () => _ = CloseAsync(view),
            (Key.S, true, false) => () => _ = view.SaveAsync(),
            (Key.S, true, true) => () => _ = view.SaveAsync(asNew: true),
            (Key.P, true, false) => () => PrintWindow.Open(view),
            (Key.F, true, false) => () => view.ShowSearch(),
            (Key.F3, false, _) => () => view.Panel.Go(shift ? -1 : 1),
            (Key.Z, true, false) when !isTyping => view.File.Undo,
            (Key.Y, true, false) or (Key.Z, true, true) when !isTyping => view.File.Redo,
            (Key.OemOpenBrackets, true, false) => view.Reader.GoBack,
            (Key.OemCloseBrackets, true, false) => view.Reader.GoForward,
            (Key.G, true, false) or (Key.N, true, true) => () => { _page.Focus(); _page.SelectAll(); },
            (Key.OemPlus or Key.Add, true, true) => () => view.TurnView(90),
            (Key.OemMinus or Key.Subtract, true, true) => () => view.TurnView(-90),
            (Key.F11 or Key.F5, false, false) or (Key.L, true, false) => view.ShowFullScreen,
            (Key.Y, true, true) => view.ReadAloud,
            (Key.H, true, _) => () => { view.ShowSearch(); view.Panel.ShowReplacing(); },
            (Key.B, true, false) when !isTyping => view.AddChapter,
            // What is selected already is marked right away.
            (var letter, false, false) when IsReadingPages(view) && view.Reader.HasSelection && MarkOf(letter) is { } mark => () => { view.Reader.OfferSelection(false); view.Reader.MarkSelection(mark); },
            (var letter, false, false) when IsReadingPages(view) && ToolOf(letter) is { } tool => () => view.Reader.Tool = view.Reader.Tool == tool ? Tool.Select : tool,
            (Key.E, true, false) when !isTyping || view.Panel.IsKeyboardFocusWithin => () => view.Use(view.Reader.Tool == Tool.Edit ? Tool.Select : Tool.Edit),
            (Key.Escape, false, false) when view.IsReading && !isTyping => view.StopReading,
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
        {
            if (view is { IsOrganizing: false } && IsForPages(e.Key))
                view.Reader.Hear(e);
            return;
        }

        e.Handled = true;
        act();
    }

    /// <summary>
    /// After a click on a button, a chapter, or a menu, nobody thinks about where the keys go. Those for the pages always
    /// go to the pages, except where someone types or where a list needs them.
    /// </summary>
    private bool IsForPages(Key key) => Keyboard.FocusedElement switch
    {
        null or Window => key is not Key.Tab,
        ToolButton => key is Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Escape,
        _ => false
    };

    /// <summary>A letter alone is a shortcut only while nothing can be typed.</summary>
    private static bool IsReadingPages(FileView view) => (view.Reader.KeyTarget.IsKeyboardFocused || Keyboard.FocusedElement is null or System.Windows.Window) && !view.IsOrganizing;

    private readonly List<string> _closed = [];

    /// <summary>Opens the file again that was closed last.</summary>
    private void ReopenLast()
    {
        if (_closed.Count == 0)
            return;
        string path = _closed[^1];
        _closed.RemoveAt(_closed.Count - 1);
        _ = OpenAsync([path]);
    }
}
