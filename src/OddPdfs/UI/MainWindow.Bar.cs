using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Export;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using ContextMenu = System.Windows.Controls.ContextMenu;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using MenuItem = System.Windows.Controls.MenuItem;
using Orientation = System.Windows.Controls.Orientation;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = Wpf.Ui.Controls.TextBox;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

internal sealed partial class MainWindow
{
    private static readonly (Tool Tool, string Icon, string Name)[] Shapes =
        [(Tool.Rectangle, Icons.Rectangle, "Rectangle"), (Tool.Oval, Icons.Oval, "Oval"), (Tool.Line, Icons.Line, "Line"), (Tool.Arrow, Icons.Arrow, "Arrow")];

    /// <summary>One letter for each tool, while the pages have the keys.</summary>
    internal static readonly IReadOnlyDictionary<Tool, Key> ToolKeys = new Dictionary<Tool, Key>
    {
        [Tool.Select] = Key.V, [Tool.Hand] = Key.H, [Tool.Highlight] = Key.M, [Tool.Underline] = Key.U, [Tool.StrikeOut] = Key.S, [Tool.Pen] = Key.D, [Tool.Text] = Key.T, [Tool.Note] = Key.N, [Tool.Rectangle] = Key.R, [Tool.Arrow] = Key.A, [Tool.BlackOut] = Key.B
    };

    private static string IconOf(Tool tool) => tool switch
    {
        Tool.Edit => Icons.EditText,
        Tool.Highlight or Tool.Underline or Tool.StrikeOut => Icons.Highlight,
        Tool.Text => Icons.Text,
        Tool.Note => Icons.Note,
        Tool.Select => Icons.Select,
        Tool.Hand => Icons.Hand,
        Tool.BlackOut => Icons.BlackOut,
        Tool.Link or Tool.Field or Tool.Place => Icons.Add,
        _ => Shapes.FirstOrDefault(shape => shape.Tool == tool).Icon ?? Icons.Pen
    };

    private static Tool? ToolOf(Key key) => ToolKeys.Where(pair => pair.Value == key).Select(pair => (Tool?)pair.Key).FirstOrDefault();
    private static NoteKind? MarkOf(Key key) => ToolOf(key) switch { Tool.Highlight => NoteKind.Highlight, Tool.Underline => NoteKind.Underline, Tool.StrikeOut => NoteKind.StrikeOut, _ => null };
    private static string? KeyOf(Tool tool) => tool == Tool.Edit ? "Ctrl+E" : ToolKeys.TryGetValue(tool, out var key) ? key.ToString() : null;

    private readonly TextBox _page = new() { Width = 48, MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text, ClearButtonEnabled = false, TextAlignment = TextAlignment.Center };
    private readonly TextBlock _pageCount = Ui.Text("", quiet: true);
    private readonly Dictionary<Tool, ToolButton> _tools = [];
    private readonly StackPanel _toolRow = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private ToolButton _panel = null!, _save = null!, _print = null!, _undo = null!, _redo = null!, _shapes = null!, _sign = null!, _add = null!, _percent = null!, _smaller = null!, _larger = null!, _organize = null!, _search = null!, _toolMenu = null!, _more = null!;
    private StackPanel _zoomRow = null!, _pageRow = null!;

    private void BuildBar()
    {
        _panel = new ToolButton(Icons.Panel, "Side panel", "F4", TogglePanel, turns: true);
        var open = new ToolButton(Icons.Open, "Open", "Ctrl+O", ChooseFiles);
        _save = new ToolButton(Icons.Save, "Save", "Ctrl+S", () => _ = Current?.SaveAsync());
        _print = new ToolButton(Icons.Print, "Print", "Ctrl+P", () => { if (Current is { } view) PrintWindow.Open(view); });
        _undo = new ToolButton(Icons.Undo, "Undo", "Ctrl+Z", () => { Current?.Reader.EndTyping(); Current?.File.Undo(); }, turns: true);
        _redo = new ToolButton(Icons.Redo, "Redo", "Ctrl+Y", () => Current?.File.Redo(), turns: true);
        var left = WindowParts.Row(2, _panel, open, _save, _print, Gap(), _undo, _redo);

        AddTool(Tool.Select, Icons.Select, "Select");
        AddTool(Tool.Hand, Icons.Hand, "Move the pages with the mouse");
        AddTool(Tool.Edit, Icons.EditText, "Change text and pictures");
        AddTool(Tool.Highlight, Icons.Highlight, "Highlight");
        AddTool(Tool.Pen, Icons.Pen, "Draw");
        AddTool(Tool.Text, Icons.Text, "Write text");
        AddTool(Tool.Note, Icons.Note, "Note");
        _shapes = new ToolButton(Icons.Shapes, "Shapes", KeyOf(Tool.Rectangle), () => { if (Current is { } view) view.Reader.Tool = Tool.Rectangle; }) { IsTool = true, Margin = new Thickness(0, 0, 2, 0) };
        _toolRow.Children.Add(_shapes);
        _sign = new ToolButton(Icons.Sign, "Sign", null, () => { if (Current is { } view) Signing.ShowMenu(view, _sign); }) { Margin = new Thickness(0, 0, 2, 0) };
        _toolRow.Children.Add(_sign);
        AddTool(Tool.BlackOut, Icons.BlackOut, "Black out");
        _add = new ToolButton(Icons.Add, "Add", null, opens: true) { ToolTip = T("Add a picture, a stamp, a link, form fields, and more") };
        _add.Click += () => ShowAdd(_add);
        _toolRow.Children.Add(_add);
        _toolMenu = new ToolButton(Icons.Pen, "Tools", null, opens: true) { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Center };
        _toolMenu.Click += ShowToolMenu;

        _page.Named(T("Page"));
        _pageCount.VerticalAlignment = VerticalAlignment.Center;
        _pageCount.TextWrapping = TextWrapping.NoWrap;
        _page.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                ShowPage();
            else if (e.Key != Key.Enter)
                return;
            else if (Current is { } view && int.TryParse(_page.Text, out int page))
                view.JumpTo(Math.Clamp(page, 1, view.File.PageCount) - 1);
            e.Handled = true;
            Current?.KeyTarget.Focus();
            ShowPage();
        };
        _page.GotKeyboardFocus += (_, _) => _page.SelectAll();
        // The first click chooses the whole number, so that the new one can be typed right away.
        _page.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_page.IsKeyboardFocusWithin)
                return;
            e.Handled = true;
            _page.Focus();
            _page.SelectAll();
        };
        _page.LostKeyboardFocus += (_, _) => ShowPage();
        _pageRow = WindowParts.Row(6, _page, _pageCount);
        _smaller = new ToolButton(Icons.ZoomOut, "Zoom out", "Ctrl+-", () => Current?.Reader.Step(false));
        _larger = new ToolButton(Icons.ZoomIn, "Zoom in", "Ctrl++", () => Current?.Reader.Step(true));
        _percent = new ToolButton(null, "100%") { MinWidth = 60 };
        _percent.ToolTip = T("Zoom");
        _percent.Click += ShowZoomMenu;
        _zoomRow = WindowParts.Row(0, _smaller, _percent, _larger);
        _organize = new ToolButton(Icons.Pages, "Arrange pages", null, () => Current?.Organize(!Current.IsOrganizing)) { IsTool = true };
        _search = new ToolButton(Icons.Search, "Search", "Ctrl+F", () => Current?.ShowSearch());
        _more = new ToolButton(Icons.More, "More", null);
        _more.Click += ShowMore;
        var right = WindowParts.Row(2, _pageRow, Gap(), _zoomRow, Gap(), _organize, _search, _more);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(left);
        row.Children.Add(new Grid { Children = { _toolRow, _toolMenu } }.At(column: 1));
        row.Children.Add(right.At(column: 2));
        _bar.Padding = new Thickness(8, 4, 8, 6);
        _bar.BorderThickness = new Thickness(0, 0, 0, 1);
        _bar.SetResourceReference(Border.BorderBrushProperty, "DividerStrokeColorDefaultBrush");
        _bar.Child = row;
    }

    private static Border Gap() => new() { Width = 8 };

    private void AddTool(Tool tool, string icon, string name)
    {
        var button = new ToolButton(icon, name, KeyOf(tool), () =>
        {
            if (Current is not { } view)
                return;
            if (view.IsOrganizing)
                view.Organize(false);
            // A second click lets go of it.
            view.Reader.Tool = view.Reader.Tool == tool ? Tool.Select : tool;
        })
        { IsTool = true, Margin = new Thickness(0, 0, 2, 0) };
        _tools[tool] = button;
        _toolRow.Children.Add(button);
    }

    /// <summary>In a narrow window the least needed go first. All of it is also in the menu or has a key.</summary>
    private void FitBar()
    {
        double width = ActualWidth / Math.Max(0.5, UiScale.Current) - (TitleBar.SideReachesTop ? Current?.PanelRoom ?? 0 : 0);
        static Visibility If(bool shows) => shows ? Visibility.Visible : Visibility.Collapsed;
        // The tools are what someone looks for, so everything that has a key or a place in a menu makes room for them.
        bool hasTools = width >= 840;
        _toolRow.Visibility = If(hasTools);
        _toolMenu.Visibility = If(!hasTools);
        _undo.Visibility = _redo.Visibility = If(width >= 640);
        _print.Visibility = If(hasTools ? width >= 912 : width >= 700);
        _tools[Tool.Hand].Visibility = If(width >= 912);
        _smaller.Visibility = _larger.Visibility = If(hasTools ? width >= 980 : width >= 760);
    }

    private void ShowPage()
    {
        if (Current is not { } view)
            return;
        if (!_page.IsKeyboardFocusWithin)
            _page.Text = (view.CurrentPage + 1).ToString(System.Globalization.CultureInfo.CurrentCulture);
        // Four digits need more room than two.
        _page.Width = 34 + 9 * Math.Max(2, view.File.PageCount.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
        _pageCount.Text = "/ " + view.File.PageCount.ToString(System.Globalization.CultureInfo.CurrentCulture);
    }

    /// <summary>A comparison can be made again at any time. It only counts when somebody worked on it.</summary>
    private static bool IsWorthSaving(FileView view) => view.File.MarkCount > 0 || view.Reader.HasTyped || view.File.Document.IsUnsaved && (!view.IsOnlyToLookAt || view.File.Document.CanUndo);

    private void ShowTabs() => _tabs.Show([.. _views.Select(view => (view.File.Title, view.File.Document.Path, IsWorthSaving(view)))], Current is null ? -1 : _views.IndexOf(Current));

    /// <summary>Shows what can be done now.</summary>
    private void Update()
    {
        ShowTabs();
        var view = Current;
        Title = view is null ? AppIdentity.Name : view.File.Title + " - " + AppIdentity.Name;
        ShowStart(view is null);
        _bar.Visibility = view is null ? Visibility.Collapsed : Visibility.Visible;
        _withoutFile.Visibility = view is null ? Visibility.Visible : Visibility.Collapsed;
        Cursor = _opening > 0 ? Cursors.Wait : null;
        if (view is null)
            return;
        var document = view.File.Document;
        _bar.IsEnabled = !view.IsBusy;
        _save.IsEnabled = document.IsUnsaved || view.Reader.HasTyped || view.File.MarkCount > 0 || document.Path is null;
        _undo.IsEnabled = document.CanUndo || view.Reader.HasTyped;
        _redo.IsEnabled = document.CanRedo;
        _undo.ToolTip = Tip("Undo", document.UndoName, "Ctrl+Z");
        _redo.ToolTip = Tip("Redo", document.RedoName, "Ctrl+Y");
        _panel.IsOn = SettingsStore.Now.ShowsPanel;
        _organize.IsOn = view.IsOrganizing;
        foreach (var (tool, button) in _tools)
            button.IsOn = !view.IsOrganizing && (tool == view.Reader.Tool || tool == Tool.Highlight && view.Reader.Tool is Tool.Underline or Tool.StrikeOut && tool == Tool.Highlight);
        _shapes.IsOn = !view.IsOrganizing && view.Reader.Tool is Tool.Rectangle or Tool.Oval or Tool.Line or Tool.Arrow;
        _add.IsOn = !view.IsOrganizing && view.Reader.Tool is Tool.Link or Tool.Field or Tool.Place;
        _toolMenu.IsOn = !view.IsOrganizing && view.Reader.Tool is not (Tool.Select or Tool.Hand);
        _toolMenu.IconOutline = IconOf(view.Reader.Tool);
        _percent.Label = Math.Round(view.Reader.Percent).ToString(System.Globalization.CultureInfo.CurrentCulture) + "%";
        ShowPage();

        static string Tip(string what, string? name, string key) => $"{T(what)}{(name is null ? "" : ": " + name)} ({HotkeyFormatter.Shown(key)})";
    }

    private void TogglePanel()
    {
        SettingsStore.Now.ShowsPanel = !SettingsStore.Now.ShowsPanel;
        SettingsStore.Save();
        Current?.ShowPanel();
        Update();
    }

    // Menus

    private static ContextMenu Menu(UIElement from) => new() { PlacementTarget = from, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };

    private static void Open(ContextMenu menu)
    {
        LocalizationService.ApplyTo(menu);
        menu.IsOpen = true;
    }

    private static MenuItem Checked(MenuItem item, bool isOn)
    {
        item.IsCheckable = true;
        item.IsChecked = isOn;
        return item;
    }

    private void ShowZoomMenu()
    {
        if (Current is not { } view)
            return;
        var menu = Menu(_percent);
        double now = view.Reader.Zoom;
        menu.Items.Add(Checked(FileView.Entry("Fit width", () => view.Reader.Zoom = Reader.FitWidth, "Ctrl+2"), now == Reader.FitWidth));
        menu.Items.Add(Checked(FileView.Entry("Whole page", () => view.Reader.Zoom = Reader.FitPage, "Ctrl+0"), now == Reader.FitPage));
        menu.Items.Add(new Separator());
        foreach (int percent in (int[])[50, 75, 100, 125, 150, 200, 400])
            menu.Items.Add(Checked(FileView.Entry(percent + "%", () => view.Reader.Zoom = percent, percent == 100 ? "Ctrl+1" : null), now == percent));
        menu.Items.Add(new Separator());
        menu.Items.Add(Checked(FileView.Entry("Two pages side by side", () => ToggleTwoPages(view)), view.Reader.TwoPages));
        if (view.Reader.TwoPages)
            menu.Items.Add(Checked(FileView.Entry("The first page alone", () => ToggleCover(view)), view.Reader.CoverAlone));
        menu.Items.Add(FileView.Entry("Full screen", view.ShowFullScreen, ShortcutsDialog.FullScreen));
        Open(menu);
    }

    /// <summary>In a low window all of a menu must still fit, so that its last entries can be reached.</summary>
    private bool IsLow => ActualHeight / Math.Max(0.5, UiScale.Current) < 640;

    private void ShowToolMenu()
    {
        if (Current is not { } view)
            return;
        var menu = Menu(_toolMenu);
        IEnumerable<MenuItem?> shapes = Shapes.Select(shape => (MenuItem?)Checked(FileView.Entry(shape.Name, () => view.Reader.Tool = shape.Tool, KeyOf(shape.Tool)), view.Reader.Tool == shape.Tool));
        foreach (var (tool, button) in _tools)
        {
            menu.Items.Add(Checked(FileView.Entry(button.Name, button.Press, KeyOf(tool)), view.Reader.Tool == tool));
            if (tool != Tool.Note)
                continue;
            if (IsLow)
                menu.Items.Add(Submenu("Shapes", shapes));
            else
                foreach (var shape in shapes)
                    menu.Items.Add(shape!);
        }

        menu.Items.Add(FileView.Entry("Sign", () => Signing.ShowMenu(view, _toolMenu)));
        menu.Items.Add(Submenu("Add", AddEntries(view)));
        Open(menu);
    }

    private void ShowTabMenu(int index)
    {
        var view = _views[index];
        var menu = new ContextMenu { PlacementTarget = _tabs };
        menu.Items.Add(FileView.Entry("Close", () => _ = CloseAsync(view), "Ctrl+W"));
        menu.Items.Add(FileView.Entry("Close others", () => _ = CloseAsync([.. _views.Where(other => other != view)]), isEnabled: _views.Count > 1));
        menu.Items.Add(FileView.Entry("Move to a new window", () => MoveToNewWindow(view), isEnabled: _views.Count > 1 && !view.IsBusy));
        if (view.File.Document.Path is { } path)
        {
            menu.Items.Add(new Separator());
            menu.Items.Add(FileView.Entry("Show in folder", () => FileActions.ShowInFolder(path)));
            menu.Items.Add(FileView.Entry("Copy path", () => _ = Copying.SetText(path)));
        }

        _tabs.HasMenu = true;
        menu.Closed += (_, _) => _tabs.HasMenu = false;

        Open(menu);
    }

    /// <summary>The name of a file in a menu, where Windows takes an underline for the sign of a key.</summary>
    internal static MenuItem NamedLike(string file, Action act)
    {
        var item = FileView.Entry("", act);
#if WINDOWS
        file = file.Replace("_", "__");
#endif
        item.Header = file;
        return item;
    }

    /// <summary>Entries of a menu, with a line where there is null.</summary>
    private static MenuItem Submenu(string name, IEnumerable<MenuItem?> entries)
    {
        var item = new MenuItem { Header = T(name) };
        foreach (var entry in entries)
            item.Items.Add(entry is null ? new Separator() : entry);
        return item;
    }

    private static MenuItem?[] AddEntries(FileView view) =>
    [
        FileView.Entry("Picture...", () => Signing.AddPicture(view)),
        FileView.Entry("Stamp...", () => StampDialog.Open(view)),
        FileView.Entry("Link", () => view.Use(Tool.Link)),
        FileView.Entry("Form fields", () => view.Use(Tool.Field)),
        FileView.Entry("Chapter...", view.AddChapter, "Ctrl+B"),
        null,
        FileView.Entry("Page numbers...", () => PageNumberDialog.Open(view)),
        FileView.Entry("Header and footer...", () => HeaderFooterDialog.Open(view)),
        FileView.Entry("Watermark...", () => WatermarkDialog.Open(view)),
    ];

    private void ShowAdd(UIElement from)
    {
        if (Current is not { } view)
            return;
        var menu = Menu(from);
        foreach (var entry in AddEntries(view))
            menu.Items.Add(entry is null ? new Separator() : entry);
        Open(menu);
    }

    private void ShowMore()
    {
        if (Current is not { } view)
            return;
        var menu = Menu(_more);
        void Add(string name, Action act, string? key = null) => menu.Items.Add(FileView.Entry(name, act, key));
        var recent = SettingsStore.Now.Recent.Where(file => !All.Any(window => window.Views.Any(open => open.File.Document.Path is { } path && SettingsStore.IsSame(path, file.Path)))).Take(10).ToList();
        if (recent.Count > 0)
            menu.Items.Add(Submenu("Open recent", recent.Select(file => (MenuItem?)NamedLike(Path.GetFileName(file.Path), () => _ = OpenAsync([file.Path])))));
        Add("Save as...", () => _ = view.SaveAsync(asNew: true), "Ctrl+Shift+S");
        menu.Items.Add(Submenu("Export",
        [
            FileView.Entry("Word document...", () => ExportDialog.Open(view, ExportKind.Word)),
            FileView.Entry("Tables for a spreadsheet...", () => ExportDialog.Open(view, ExportKind.Tables)),
            FileView.Entry("Text...", () => ExportDialog.Open(view, ExportKind.Text)),
            FileView.Entry("Markdown...", () => ExportDialog.Open(view, ExportKind.Markdown)),
            null,
            FileView.Entry("Save pages as pictures...", () => PicturesDialog.Open(view)),
            FileView.Entry("Copy a part as a picture", () => view.Use(Tool.Snap)),
        ]));
        Add("Print...", () => PrintWindow.Open(view), "Ctrl+P");
        bool isLow = IsLow;
        MenuItem?[] whole = [FileView.Entry("Merge with other files...", () => MergeDialog.Open(this, view)), FileView.Entry("Make smaller...", () => SmallerDialog.Open(view)), FileView.Entry("Password...", () => LockDialog.Open(view))];
        MenuItem?[] rest = [FileView.Entry("Make scanned pages searchable...", () => ScanDialog.Open(view)), FileView.Entry("Straighten scanned pages", () => _ = view.StraightenScansAsync()), FileView.Entry("Make notes and forms fixed", view.Flatten), CompareMenu(view)];
        if (isLow)
            menu.Items.Add(Submenu("Whole file", [.. whole, null, .. rest]));
        else
            foreach (var entry in whole)
                menu.Items.Add(entry!);
        menu.Items.Add(new Separator());
        menu.Items.Add(Submenu("Pages",
        [
            FileView.Entry("Arrange pages", () => view.Organize(true)),
            FileView.Entry("Turn this page", () => view.TurnCurrent(90), "Ctrl+R"),
            FileView.Entry("Crop pages", () => view.Use(Tool.Crop)),
            null,
            FileView.Entry("Split...", () => SplitDialog.Open(view)),
            FileView.Entry("Several pages on a sheet...", () => SheetsDialog.Open(view)),
        ]));
        if (!isLow)
            foreach (var entry in rest)
                menu.Items.Add(entry!);
        menu.Items.Add(new Separator());
        menu.Items.Add(Submenu("View",
        [
            FileView.Entry("Full screen", view.ShowFullScreen, ShortcutsDialog.FullScreen),
            FileView.Entry("Read aloud", view.ReadAloud, "Ctrl+Shift+Y"),
            null,
            FileView.Entry("Turn the view right", () => view.TurnView(90), "Ctrl+Shift++"),
            FileView.Entry("Turn the view left", () => view.TurnView(-90), "Ctrl+Shift+-"),
            Checked(FileView.Entry("Two pages side by side", () => ToggleTwoPages(view)), view.Reader.TwoPages),
            .. view.Reader.TwoPages ? [Checked(FileView.Entry("The first page alone", () => ToggleCover(view)), view.Reader.CoverAlone)] : (System.Windows.Controls.MenuItem[])[],
            Checked(FileView.Entry("Move the pages with the mouse", () => view.Use(view.Reader.Tool == Tool.Hand ? Tool.Select : Tool.Hand), "H"), view.Reader.Tool == Tool.Hand),
            Checked(FileView.Entry("Dark pages", () =>
            {
                SettingsStore.Now.DarkPages = SettingsStore.Now.DarkPages == DarkPages.Off ? DarkPages.On : DarkPages.Off;
                SettingsStore.SaveAndTell();
            }), SettingsStore.Now.DarkPages != DarkPages.Off),
        ]));
        Add("About this file", () => AboutFileDialog.Open(view), "Ctrl+D");
        Add("Keyboard shortcuts", () => ShortcutsDialog.Open(this), "F1");
        Add("Settings", ShowSettings);
        Open(menu);
    }

    private static void ToggleTwoPages(FileView view)
    {
        _twoPages = SettingsStore.Now.TwoPages = view.Reader.TwoPages = !view.Reader.TwoPages;
        SettingsStore.Save();
    }

    private static void ToggleCover(FileView view)
    {
        SettingsStore.Now.CoverAlone = !SettingsStore.Now.CoverAlone;
        SettingsStore.Save();
        ShowCovers();
    }

    /// <summary>All files show it the same.</summary>
    private static void ShowCovers()
    {
        foreach (var view in All.SelectMany(window => window._views))
            view.Reader.CoverAlone = SettingsStore.Now.CoverAlone;
    }

    public void ShowSettings() => SettingsWindow.Open(this);

    private void ShowUpdates() => SettingsWindow.Open(this, SettingsWindow.UpdatesTab);

    /// <summary>A button beside the tabs. It interrupts nobody.</summary>
    public void ShowUpdate(string version)
    {
        _update.ToolTip = Ui.T("Version {0} is here", version);
        _update.Visibility = Visibility.Visible;
    }
}
