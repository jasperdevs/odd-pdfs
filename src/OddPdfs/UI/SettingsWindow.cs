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
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;
using Size = System.Windows.Size;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = Wpf.Ui.Controls.TextBox;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

/// <summary>Rows with a title, what it does, and something to change it with. Settings and the first start are made of them.</summary>
internal static class SettingRows
{
    /// <summary>What a row says, for the search.</summary>
    public sealed record Words(string Title, string About);

    public static Border Card(string? icon, string title, string about, FrameworkElement? control)
    {
        var card = Row(icon, title, about, control);
        card.Tag = new Words(Ui.T(title), Ui.T(about));
        return card;
    }

    private static Border Row(string? icon, string title, string about, FrameworkElement? control)
    {
        var name = Ui.Text(Ui.T(title));
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), Children = { name } };
        if (about.Length > 0)
        {
            var line = Ui.Text(Ui.T(about), Sizes.SmallText, quiet: true);
            line.Margin = new Thickness(0, 2, 0, 0);
            texts.Children.Add(line);
        }

#if WINDOWS
        var row = new DockPanel { MinHeight = 44 };
#else
        // As in OddSnap: the rows of one group are in one box, and neither system has icons in them.
        var row = new DockPanel { MinHeight = System.Windows.SystemLook.IsMac ? 28 : 38 };
        icon = null;
#endif
        if (icon is not null)
            row.Children.Add(new IconView(icon) { Margin = new Thickness(0, 0, 16, 0) }.Docked(Dock.Left));
        if (control is not null)
        {
            control.VerticalAlignment = VerticalAlignment.Center;
            if (AutomationProperties.GetName(control) is null or "")
                AutomationProperties.SetName(control, Ui.T(title));
            row.Children.Add(control.Docked(Dock.Right));
        }

        row.Children.Add(texts);
#if WINDOWS
        var card = new Border { CornerRadius = new CornerRadius(ToolButton.ControlRadius), BorderThickness = new Thickness(1), Padding = new Thickness(16, 8, 16, 8), Margin = new Thickness(0, 0, 0, 4), Child = row };
        card.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
        return card;
#else
        return new Border { Style = (Style)System.Windows.Application.Current.FindResource("SettingCard"), Child = row };
#endif
    }

    public static Wpf.Ui.Controls.ToggleSwitch Switch(bool isOn, Action<bool> set)
    {
        var button = new Wpf.Ui.Controls.ToggleSwitch { IsChecked = isOn };
        button.Click += (_, _) =>
        {
            set(button.IsChecked == true);
            SettingsStore.SaveAndTell();
        };
        return button;
    }

    public static ComboBox Choice(int selected, string[] names, Action<int> set, double width = 190)
    {
        var box = new ComboBox { Width = width, MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text };
        foreach (string name in names)
            box.Items.Add(name);
        box.SelectedIndex = selected;
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedIndex < 0)
                return;
            set(box.SelectedIndex);
            SettingsStore.SaveAndTell();
        };
        return MenuSizes.Follow(box);
    }

    /// <summary>Opening PDFs here by a double-click. What the system answers takes the place of the explanation.</summary>
    public static Border? OpenWithRow()
    {
        if (!OpenWith.IsPossible)
            return null;
        var button = WindowParts.Answer("Choose", () => { });
        var card = Card(Icons.Document, "Open PDFs with OddPDFs", OpenWith.About, button);
        button.Click += async (_, _) =>
        {
            button.IsEnabled = false;
            string? answer = await Task.Run(OpenWith.Choose);
            button.IsEnabled = true;
            if (answer is not null && ((DockPanel)card.Child!).Children.OfType<StackPanel>().Last().Children is [.., TextBlock about])
            {
                AutomationProperties.SetLiveSetting(about, AutomationLiveSetting.Polite);
                about.Text = Ui.T(answer);
            }
        };
        return card;
    }

    /// <summary>The command oddpdfs in every new terminal.</summary>
    public static Border InTerminalRow()
    {
        string about = InTerminal.NeedsProfile ? "Type oddpdfs in any new terminal. This adds a line to ~/.zprofile." : "Type oddpdfs in any new terminal.";
        var button = Switch(InTerminal.IsOn, on => SettingsStore.Now.UseInTerminal = on);
        var card = Card(Icons.Terminal, "Use in the terminal", about, button);
        button.Click += (_, _) =>
        {
            string? answer;
            try
            {
                answer = InTerminal.Set(button.IsChecked == true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                AppDiagnostics.LogError("in-terminal", ex);
                answer = Ui.Explain(ex);
            }

            if (answer is not null && ((DockPanel)card.Child!).Children.OfType<StackPanel>().Last().Children is [.., TextBlock line])
            {
                AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
                line.Text = answer;
            }
        };
        return card;
    }

    public static Border DarkPagesRow() => Card(Icons.Moon, "Dark pages", "Easier on the eyes at night. Pictures keep their colors, and the file stays as it is.",
        Choice((int)SettingsStore.Now.DarkPages, [Ui.T("Off"), Ui.T("When the app is dark"), Ui.T("Always")], index => SettingsStore.Now.DarkPages = (DarkPages)index));

    public static Border NameRow()
    {
        var box = new TextBox { Text = SettingsStore.Now.Author, Width = 190, FontSize = Sizes.Text, ClearButtonEnabled = false, PlaceholderText = Ui.T("Nobody") };
        box.LostKeyboardFocus += (_, _) => { SettingsStore.Now.Author = box.Text.Trim(); SettingsStore.Save(); };
        box.TextChanged += (_, _) => SettingsStore.Now.Author = box.Text.Trim();
        return Card(Icons.Note, "Your name", "Written on your notes, so that others see who they are from.", box);
    }
}

internal sealed class SettingsWindow : Window
{
    private static SettingsWindow? _open;

    private readonly StackPanel _page = new() { Margin = new Thickness(28, 8, 28, 28) };
    private readonly List<MenuRow> _tabs = [];
    private readonly StackPanel _menu = new();
    private readonly TextBlock _title = Ui.Text("", Sizes.Title, bold: true);
    private readonly TextBox _search = new() { FontSize = Sizes.Text, ClearButtonEnabled = true, Margin = new Thickness(0, 0, 0, 12) };
    private int _shown;

    internal SettingsWindow()
    {
        Title = Ui.T("Settings");
        Width = 800;
        Height = 634;
        MinWidth = 640;
        MinHeight = 440;
        FontFamily = UiChrome.UiFontFamily;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");
        var logo = new Image { Source = AppLogo.Picture, Width = 36, Height = 36 };
        var head = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 4, 16),
            Children = { logo, new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(AppIdentity.Name, bold: true), Ui.Text("v" + Updates.Version, Sizes.SmallText, quiet: true) } } },
        };
        _search.PlaceholderText = Ui.T("Find a setting");
        AutomationProperties.SetName(_search, Ui.T("Find a setting"));
        _search.TextChanged += (_, _) => Search();
        // A Mac has the search first, under the buttons of the window.
#if WINDOWS
        UIElement[] first = [head, _search];
#else
        UIElement[] first = System.Windows.SystemLook.IsMac ? [_search, head] : [head, _search];
#endif
        foreach (var part in first)
            _menu.Children.Add(part);
        Tab(Icons.Settings, "General", General);
        Tab(Icons.Document, "Reading", Reading);
        var line = new Border { Height = 1, Margin = new Thickness(4, 8, 4, 8) };
        line.SetResourceReference(BackgroundProperty, "DividerStrokeColorDefaultBrush");
        _menu.Children.Add(line);
        Tab(Icons.Info, "About", About);
        AutomationProperties.SetHeadingLevel(_title, AutomationHeadingLevel.Level1);
        var side = new Border { Width = 220, Padding = new Thickness(12, 8, 8, 0), Child = _menu };
        var scrolling = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = _page };
#if WINDOWS
        _title.Margin = new Thickness(0, 0, 0, 16);
        var layout = new DockPanel { Children = { side.Docked(Dock.Left), scrolling } };
#else
        // The menu goes up to the top of the window, and the name of the page is in the title bar beside it.
        bool isMac = System.Windows.SystemLook.IsMac;
        var (left, _) = TitleBar.Extend(this);
        TitleBar.DressSide(side, isMenu: true);
        side.Width = isMac ? 232 : 220;
        side.Padding = new Thickness(10, isMac ? side.Padding.Top : left > 40 ? TitleBar.Height : 10, 10, 0);
        _title.FontSize = isMac ? 15 : Sizes.Text;
        _title.FontWeight = isMac ? FontWeights.SemiBold : FontWeights.Bold;
        _title.VerticalAlignment = VerticalAlignment.Center;
        _title.HorizontalAlignment = isMac ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        _title.Margin = new Thickness(34, 0, 34, 0);
        _title.IsHitTestVisible = false;
        _page.Margin = new Thickness(24, 4, 24, 24);
        var layout = new DockPanel { Children = { side.Docked(Dock.Left), new DockPanel { Children = { new Grid { Height = TitleBar.Height, Children = { _title } }.Docked(Dock.Top), scrolling } } } };
#endif
        Content = layout;
        LocalizationService.ApplyTo(this);
        WindowReveal.ShowWhenDrawn(this);
        UiScale.ApplyToWindow(this, layout, scaleWindowBounds: true);
        // The list with the sizes closes first.
        void Resize(double scale) => Dispatcher.BeginInvoke(() => UiScale.ApplyToWindow(this, layout, scaleWindowBounds: true));
        UiScale.Changed += Resize;
        Closed += (_, _) => UiScale.Changed -= Resize;
        OddSnapWindowChrome.BlendTitleBar(this);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape)
                return;
            e.Handled = true;
            // What is typed in a row is kept already.
            if (MenuSizes.CloseList(this))
                return;
            if (_search.IsKeyboardFocusWithin && _search.Text.Length > 0)
                _search.Text = "";
            else
                Close();
        };
        Closed += (_, _) =>
        {
            SettingsStore.Save();
            _open = null;
            // Some systems give the keys to nobody when a window goes.
            if (Owner is MainWindow { IsLoaded: true } owner)
                owner.TakeKeys();
        };
        Show(0);
    }

    /// <summary>The page about the app begins with its updates.</summary>
    public const int UpdatesTab = 2;

    public static void Open(Window owner, int tab = 0)
    {
        if (_open is not null)
        {
            if (tab > 0)
                _open.Show(tab);
            _open.Activate();
            return;
        }

        _open = new SettingsWindow { Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        _open.Show(tab);
        _open.Show();
    }

    private readonly List<Action> _fill = [];

    private void Tab(string icon, string name, Action fill)
    {
        int number = _tabs.Count;
        var tab = new MenuRow(new IconView(icon), Ui.Text(Ui.T(name)), Ui.T(name), () => Show(number));
        _tabs.Add(tab);
        _fill.Add(fill);
        _menu.Children.Add(tab);
    }

    internal void Show(int number)
    {
        for (int i = 0; i < _tabs.Count; i++)
            _tabs[i].IsOn = i == number;
        _shown = number;
        if (_search.Text.Length > 0)
            _search.Text = "";
        _isSearching = false;
        _page.Children.Clear();
        _title.Text = _tabs[number].Name;
#if WINDOWS
        _page.Children.Add(_title);
#endif
        _fill[number]();
        LocalizationService.ApplyTo(_page);
    }

    /// <summary>Every row of every page. Null while nobody has searched.</summary>
    private List<(int Tab, string Path, SettingRows.Words Words)>? _all;

    private void Search()
    {
        string wanted = _search.Text.Trim();
        if (wanted.Length < 2)
        {
            if (_search.Text.Length == 0 && _isSearching)
                Show(_shown);
            return;
        }

        if (_all is null)
        {
            _all = [];
            for (int tab = 0; tab < _tabs.Count; tab++)
            {
                _page.Children.Clear();
                _fill[tab]();
                string path = _tabs[tab].Name;
                foreach (var part in _page.Children.OfType<FrameworkElement>())
                    if (part.Tag is string heading)
                        path = _tabs[tab].Name + " > " + heading;
                    else if (part.Tag is SettingRows.Words words && words.Title.Length > 0)
                        _all.Add((tab, path, words));
            }
        }

        _isSearching = true;
        _page.Children.Clear();
        foreach (var tab in _tabs)
            tab.IsOn = false;
        _title.Text = Ui.T("Search");
#if WINDOWS
        _page.Children.Add(_title);
#endif
        bool Has(string text) => text.Contains(wanted, StringComparison.CurrentCultureIgnoreCase);
        var found = _all.Where(row => Has(row.Words.Title) || Has(row.Words.About)).OrderByDescending(row => Has(row.Words.Title)).Take(8).ToList();
        foreach (var (tab, path, words) in found)
        {
            var row = new RowButton(new StackPanel { Children = { Ui.Text(words.Title), Ui.Text(path, Sizes.SmallText, quiet: true) } }, words.Title, () => GoTo(tab, words));
            Add(row);
        }

        if (found.Count == 0)
            Add(Ui.Text(Ui.T("No matching settings"), quiet: true));
    }

    private bool _isSearching;
    internal void Find(string text) => _search.Text = text;
    internal IReadOnlyList<RowButton> Found => [.. _page.Children.OfType<RowButton>()];
    internal IReadOnlyList<SettingRows.Words> Rows => [.. _page.Children.OfType<FrameworkElement>().Select(row => row.Tag).OfType<SettingRows.Words>()];

    /// <summary>Opens the page of a row, and marks the row for a moment.</summary>
    private void GoTo(int tab, SettingRows.Words words)
    {
        Show(tab);
        if (_page.Children.OfType<Border>().FirstOrDefault(card => words.Equals(card.Tag)) is not { } row)
            return;
        _ = Dispatcher.BeginInvoke(async () =>
        {
            row.BringIntoView();
            row.SetResourceReference(Border.BackgroundProperty, "SubtleFillColorTertiaryBrush");
            row.SetResourceReference(Border.BorderBrushProperty, "AccentFillColorDefaultBrush");
            await Task.Delay(1200);
#if WINDOWS
            row.SetResourceReference(Border.BackgroundProperty, "CardBackgroundFillColorDefaultBrush");
            row.SetResourceReference(Border.BorderBrushProperty, "CardStrokeColorDefaultBrush");
#else
            row.ClearValue(Border.BackgroundProperty);
            row.ClearValue(Border.BorderBrushProperty);
#endif
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void Add(UIElement element) => _page.Children.Add(element);
    private void Heading(string text)
    {
        var heading = Ui.Text(Ui.T(text), bold: true);
        heading.Tag = Ui.T(text);
        heading.Margin = new Thickness(0, _page.Children.Count > 1 ? 16 : 0, 0, 8);
#if !WINDOWS
        heading.Margin = new Thickness(0, 20, 0, 8);
        heading.Padding = new Thickness(System.Windows.SystemLook.IsMac ? 10 : 0, 0, 0, 0);
#endif
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        Add(heading);
    }

    private void General()
    {
        var now = SettingsStore.Now;
        Heading("Startup");
        Add(SettingRows.Card(Icons.Documents, "Open the files from last time", "They are there again when the app starts.", SettingRows.Switch(now.ReopenFiles, on => now.ReopenFiles = on)));
        Heading("Appearance");
        var languages = LocalizationService.Languages.Where(language => language.Code == LocalizationService.DefaultLanguageCode || LocalizationService.HasInterfaceTranslations(language.Code)).ToList();
        if (languages.Count > 1)
            Add(SettingRows.Card(Icons.Globe, "Language", "", SettingRows.Choice(1 + languages.FindIndex(language => language.Code == now.Language), [Ui.T("As the system"), .. languages.Select(language => language.NativeName)], index =>
            {
                now.Language = index == 0 ? LocalizationService.AutoLanguageCode : languages[index - 1].Code;
                LocalizationService.ApplyCurrentCulture(now.Language);
            })));
        double[] scales = [0.8, 0.9, 1, 1.1, 1.25, 1.5];
        Add(SettingRows.Card(Icons.ZoomIn, "Size of the app", "Buttons and texts, not the pages.", SettingRows.Choice(Array.FindIndex(scales, scale => scale >= now.Scale - 0.01), [.. scales.Select(scale => Math.Round(scale * 100) + "%")], index =>
        {
            now.Scale = scales[index];
            UiScale.Set(now.Scale);
        }, 120)));
        Heading("Files");
        if (SettingRows.OpenWithRow() is { } openWith)
            Add(openWith);
        Add(SettingRows.NameRow());
        Add(SettingRows.Card(Icons.Folder, "Remember files", "For the list on the start page, and to go on at the page where you were. The list stays on this computer.", SettingRows.Switch(now.RememberFiles, on =>
        {
            now.RememberFiles = on;
            if (!on)
                now.Recent.Clear();
        })));
        if (InTerminal.IsPossible)
            Add(SettingRows.InTerminalRow());
        Heading("Reset");
        Add(SettingRows.Card(Icons.Undo, "Reset all settings", "Everything here is as on the first day again. Your files stay as they are.", WindowParts.Answer("Reset", () =>
        {
            if (Question.Ask(this, "Reset all settings?", Ui.T("Your name and everything that you chose here are gone then. Your files stay as they are."), "Cancel", "Reset") != 1)
                return;
            SettingNames.Reset(now);
            LocalizationService.ApplyCurrentCulture(now.Language);
            UiScale.Set(now.Scale);
            SettingsStore.SaveAndTell();
            Show(_shown);
        })));
    }

    private void Reading()
    {
        var now = SettingsStore.Now;
        Add(SettingRows.DarkPagesRow());
        double[] zooms = [Reader.FitWidth, Reader.FitPage, 100, 125, 150];
        Add(SettingRows.Card(Icons.FitWidth, "Size of pages in new files", "The zoom that a file opens with.", SettingRows.Choice(Math.Max(0, Array.IndexOf(zooms, now.DefaultZoom)), [Ui.T("As wide as the window"), Ui.T("Whole page"), "100%", "125%", "150%"], index => now.DefaultZoom = zooms[index])));
        Add(SettingRows.Card(Icons.Pages, "Two pages side by side", "", SettingRows.Switch(now.TwoPages, on => now.TwoPages = on)));
        Add(SettingRows.Card(Icons.Pages, "The first page alone", "For two pages side by side. The ones that face each other in the book do so here.", SettingRows.Switch(now.CoverAlone, on => now.CoverAlone = on)));
    }

    // Updates

    private void AddUpdates()
    {
        Heading("Updates");
        var now = SettingsStore.Now;
        var status = Ui.Text(Ui.T("Version {0}", Updates.Version));
        var detail = Ui.Text("", Sizes.SmallText, quiet: true);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        var button = WindowParts.Answer("Check now", () => { });
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { status, detail } };
        button.VerticalAlignment = VerticalAlignment.Center;
        var card = SettingRows.Card(null, "", "", null);
        card.Child = new DockPanel { MinHeight = 44, Children = { button.Docked(Dock.Right), texts } };
        Add(card);
        var updating = new UpdateRunner(status, detail, button);
        button.Click += (_, _) => _ = updating.NextAsync();
        Add(SettingRows.Card(Icons.Refresh, "Look for updates by itself", "Once a day, from GitHub. Nothing is installed without asking.", SettingRows.Switch(now.CheckForUpdates, on => now.CheckForUpdates = on)));
        Add(SettingRows.Card(Icons.New, "Show what's new after an update", "", SettingRows.Switch(now.ShowNewsAfterUpdate, on => now.ShowNewsAfterUpdate = on)));
    }

    private void About()
    {
        AddUpdates();
        Heading("Links");
        Add(SettingRows.Card(Icons.Bug, "GitHub", "The source code. Report a bug here.", Link("Open", AppIdentity.RepositoryUrl)));
        Add(SettingRows.Card(Icons.Chat, "Discord", "Ask a question or talk to others.", Link("Open", AppIdentity.Discord)));
        Add(SettingRows.Card(Icons.Globe, "Website", "", Link("Open", AppIdentity.Website)));
        Heading("Support");
        Add(SettingRows.Card(Icons.Heart, "Support it", "OddPDFs is free and stays free.", Link("Open", AppIdentity.Website + "donate/")));
        Add(SettingRows.Card(Icons.Folder, "Log of problems", "What went wrong, without names or contents of your files.", Do("Show", () =>
        {
            Directory.CreateDirectory(AppStoragePaths.LogDirectory);
            FileActions.ShowInFolder(AppStoragePaths.LogDirectory);
        })));
        var license = Ui.Text(Ui.T("OddPDFs is open source under the GPL 3.0. It draws pages with PDFium and uses other open source parts, which are listed on GitHub."), Sizes.SmallText, quiet: true);
        license.Margin = new Thickness(0, 12, 0, 0);
        Add(license);

        static Wpf.Ui.Controls.Button Do(string name, Action act) => WindowParts.Answer(name, act);
        static Wpf.Ui.Controls.Button Link(string name, string address) => Do(name, () => Ui.OpenAddress(address));
    }
}

/// <summary>A page in the menu of the settings, as each system has it.</summary>
internal sealed class MenuRow : ToolButton
{
    private readonly IconView _icon;
    private readonly TextBlock _text;
#if WINDOWS
    private readonly Border _mark = new() { Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-8, 0, 0, 0), IsHitTestVisible = false };
#endif

    public MenuRow(IconView icon, TextBlock text, string name, Action clicked) : base(new Grid(), name, clicked)
    {
        (_icon, _text) = (icon, text);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.TextWrapping = TextWrapping.NoWrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        var row = (Grid)Child!;
#if WINDOWS
        const bool isMac = false;
        Margin = new Thickness(0, 0, 0, 4);
        _mark.SetResourceReference(BackgroundProperty, "AccentFillColorDefaultBrush");
        row.Children.Add(_mark);
#else
        bool isMac = System.Windows.SystemLook.IsMac;
        Margin = new Thickness(0, 0, 0, isMac ? 0 : 2);
#endif
        Height = isMac ? 32 : 36;
        Padding = new Thickness(8, 0, 8, 0);
        icon.Margin = new Thickness(isMac ? 0 : 4, 0, isMac ? 10 : 14, 0);
        row.Children.Add(new DockPanel { Children = { icon.Docked(Dock.Left), text } });
        Show();
    }

    protected override void Show()
    {
        if (_icon is null)
            return; // still being made
#if WINDOWS
        base.Show();
        _mark.Visibility = IsOn ? Visibility.Visible : Visibility.Hidden;
#else
        // A Mac has its own accent color on the page that is open, GNOME a shade.
        bool isAccent = IsOn && System.Windows.SystemLook.IsMac;
        if (IsOn || IsMouseOver || IsPressed)
            SetResourceReference(BackgroundProperty, isAccent ? "AccentFillColorDefaultBrush" : IsOn ? "NavSelectedBrush" : "NavHoverBrush");
        else
            Background = System.Windows.Media.Brushes.Transparent;
        string ink = isAccent ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush";
        _icon.SetResourceReference(IconView.FillProperty, ink);
        _text.SetResourceReference(TextBlock.ForegroundProperty, ink);
#endif
    }
}

/// <summary>Looks for a newer version, loads it and starts it, one click after the other.</summary>
internal sealed class UpdateRunner(TextBlock status, TextBlock detail, Wpf.Ui.Controls.Button button)
{
    private Velopack.UpdateInfo? _found;
    private CancellationTokenSource? _loading;
    private bool _isLoaded, _sendsToWebsite;

    public async Task NextAsync()
    {
        if (_loading is { } running)
        {
            running.Cancel();
            return;
        }

        try
        {
            if (_isLoaded && _found is not null)
            {
                OddSnap.App.RestartForUpdate(_found);
                return;
            }

            if (_found is not null)
            {
                using var loading = _loading = new CancellationTokenSource();
                button.Content = Ui.T("Cancel");
                await Updates.LoadAsync(_found, percent => status.Dispatcher.BeginInvoke(() => status.Text = Ui.T("Loading... {0}%", percent)), loading.Token);
                _loading = null;
                _isLoaded = true;
                status.Text = Ui.T("Version {0} is ready", _found.TargetFullRelease.Version);
                detail.Text = Ui.T("The app closes, updates, and starts again.");
                button.Content = Ui.T("Restart now");
                return;
            }

            if (!Updates.CanUpdate)
            {
                status.Text = Ui.T("This copy can't update itself");
                detail.Text = Ui.T("Get the newest version from the website.");
                button.Content = Ui.T("Website");
                if (_sendsToWebsite)
                    Ui.OpenAddress(AppIdentity.Website + "downloads/");
                _sendsToWebsite = true;
                return;
            }

            button.IsEnabled = false;
            status.Text = Ui.T("Checking...");
            _found = await Updates.FindAsync();
            status.Text = _found is null ? Ui.T("You have the newest version, {0}", Updates.Version) : Ui.T("Version {0} is here", _found.TargetFullRelease.Version);
            detail.Text = "";
            button.Content = Ui.T(_found is null ? "Check now" : "Update");
        }
        catch (OperationCanceledException)
        {
            _loading = null;
            status.Text = Ui.T("Not updated");
            button.Content = Ui.T("Update");
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("update", ex.Message);
            _loading = null;
            status.Text = Ui.T("That did not work");
            detail.Text = Ui.T("Check your internet connection and try again.");
            button.Content = Ui.T(_found is null ? "Check now" : "Update");
        }
        finally
        {
            button.IsEnabled = true;
        }
    }
}

/// <summary>The first start, the same window in every Odd app: one page with one question. "Start" is enough.</summary>
internal sealed class SetupWindow : Window
{
    private const double Edge = 32;
    private bool _comesBack;

    internal SetupWindow()
    {
        Title = AppIdentity.Name;
        Width = 520;
        Height = 560;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = UiChrome.UiFontFamily;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");
        double top = TitleBar.HideName(this);
        var logo = new Image { Source = AppLogo.Picture, Width = 56, Height = 56, HorizontalAlignment = HorizontalAlignment.Left };
        var title = Ui.Text(Ui.T("Welcome to {0}", AppIdentity.Name), Sizes.Title, bold: true);
        title.Margin = new Thickness(0, 12, 0, 0);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        var about = Ui.Text(Ui.T("Read, sign, and change PDFs. Your files stay on this computer."), quiet: true);
        about.Margin = new Thickness(0, 4, 0, 20);
        var body = new StackPanel { Margin = new Thickness(Edge, top, Edge, 0), Children = { logo, title, about } };
        if (SettingRows.OpenWithRow() is { } openWith)
            body.Children.Add(openWith);
        var start = WindowParts.Answer("Start", Close, does: true, cancels: true);
        start.IsDefault = true;
        start.HorizontalAlignment = HorizontalAlignment.Right;
        start.Margin = new Thickness(Edge, 16, Edge, 24);
        var layout = new DockPanel { Children = { start.Docked(Dock.Bottom), new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = body } } };
        Content = layout;
        LocalizationService.ApplyTo(this);
        WindowReveal.ShowWhenDrawn(this);
        UiScale.ApplyToWindow(this, layout, scaleWindowBounds: true);
        OddSnapWindowChrome.BlendTitleBar(this);
        Loaded += (_, _) => start.Focus();
        Closed += (_, _) =>
        {
            if (_comesBack)
                return;
            SettingsStore.Now.IsSetUp = true;
            SettingsStore.Save();
        };
    }

    /// <summary>A file was opened meanwhile, and that comes first.</summary>
    public void ComeBackLater()
    {
        _comesBack = true;
        Close();
    }
}
