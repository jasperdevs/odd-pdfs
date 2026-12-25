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
    public static Border Card(string? icon, string title, string about, FrameworkElement? control)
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
        return box;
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

    internal SettingsWindow()
    {
        Title = Ui.T("Settings");
        Width = 860;
        Height = 620;
        MinWidth = 640;
        MinHeight = 420;
        FontFamily = UiChrome.UiFontFamily;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");
        var logo = new Image { Source = AppLogo.Picture, Width = 36, Height = 36 };
        var head = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 4, 16),
            Children = { logo, new StackPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(AppIdentity.Name, bold: true), Ui.Text(Ui.T("Version {0}", Updates.Version), Sizes.SmallText, quiet: true) } } },
        };
        _menu.Children.Add(head);
        Tab(Icons.Settings, "General", General);
        Tab(Icons.Document, "Reading", Reading);
        Tab(Icons.Refresh, "Updates", UpdatesPage);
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
        OddSnapWindowChrome.BlendTitleBar(this);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase)
                Close();
        };
        Closed += (_, _) =>
        {
            SettingsStore.Save();
            _open = null;
        };
        Show(0);
    }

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
        _page.Children.Clear();
        _title.Text = _tabs[number].Name;
#if WINDOWS
        _page.Children.Add(_title);
#endif
        _fill[number]();
        LocalizationService.ApplyTo(_page);
    }

    private void Add(UIElement element) => _page.Children.Add(element);
    private void Heading(string text)
    {
        var heading = Ui.Text(Ui.T(text), bold: true);
        heading.Margin = new Thickness(0, 16, 0, 8);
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
        Add(SettingRows.NameRow());
        Heading("Files");
        if (SettingRows.OpenWithRow() is { } openWith)
            Add(openWith);
        Add(SettingRows.Card(Icons.Documents, "Open the files from last time", "They are there again when the app starts.", SettingRows.Switch(now.ReopenFiles, on => now.ReopenFiles = on)));
        Add(SettingRows.Card(Icons.Folder, "Remember files", "For the list on the start page, and to go on at the page where you were. The list stays on this computer.", SettingRows.Switch(now.RememberFiles, on =>
        {
            now.RememberFiles = on;
            if (!on)
                now.Recent.Clear();
        })));
        if (InTerminal.IsPossible)
            Add(SettingRows.InTerminalRow());
    }

    private void Reading()
    {
        var now = SettingsStore.Now;
        Add(SettingRows.DarkPagesRow());
        double[] zooms = [Reader.FitWidth, Reader.FitPage, 100, 125, 150];
        Add(SettingRows.Card(Icons.FitWidth, "Size of pages in new files", "", SettingRows.Choice(Math.Max(0, Array.IndexOf(zooms, now.DefaultZoom)), [Ui.T("As wide as the window"), Ui.T("Whole page"), "100%", "125%", "150%"], index => now.DefaultZoom = zooms[index])));
        Add(SettingRows.Card(Icons.Pages, "Two pages side by side", "", SettingRows.Switch(now.TwoPages, on => now.TwoPages = on)));
    }

    // Updates

    private void UpdatesPage()
    {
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
        Add(SettingRows.Card(Icons.Globe, "Website", "", Link("Open", AppIdentity.Website)));
        Add(SettingRows.Card(Icons.Bug, "Report a bug or ask for something", "On GitHub. Don't attach files with anything private in them.", Link("Open", AppIdentity.Issues)));
        Add(SettingRows.Card(Icons.Chat, "Discord", "Ask, or say what you think. One server for all Odd apps.", Link("Open", AppIdentity.Discord)));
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
    private bool _isLoaded;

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
                button.Click += (_, _) => Ui.OpenAddress(AppIdentity.Website + "downloads/");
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

/// <summary>The first start: one page, and everything on it can stay as it is.</summary>
internal sealed class SetupWindow : Window
{
    internal SetupWindow()
    {
        Title = AppIdentity.Name;
        Width = 520;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = UiChrome.UiFontFamily;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");
        var logo = new Image { Source = AppLogo.Picture, Width = 56, Height = 56, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 16) };
        var title = Ui.Text(Ui.T("Welcome to {0}", AppIdentity.Name), Sizes.Title, bold: true);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        var about = Ui.Text(Ui.T("Read, sign, arrange, and black out PDFs. Your files stay on this computer: no account, no uploads."), quiet: true);
        about.Margin = new Thickness(0, 4, 0, 20);
        var body = new StackPanel { Margin = new Thickness(32, 16, 32, 0), Children = { logo, title, about, SettingRows.DarkPagesRow(), SettingRows.NameRow(),
            SettingRows.Card(Icons.Refresh, "Look for updates by itself", "Once a day, from GitHub. Nothing is installed without asking.", SettingRows.Switch(SettingsStore.Now.CheckForUpdates, on => SettingsStore.Now.CheckForUpdates = on)) } };
        if (SettingRows.OpenWithRow() is { } openWith)
            body.Children.Insert(body.Children.Count - 1, openWith);
        // A Mac needs a line in a file of this person for it, so it is only offered. The other systems do it by themselves.
        if (InTerminal.IsPossible && InTerminal.NeedsProfile)
            body.Children.Insert(body.Children.Count - 1, SettingRows.InTerminalRow());
        var done = WindowParts.Answer("Start", Close, does: true, cancels: true);
        done.IsDefault = true;
        var layout = new DockPanel { Children = { WindowParts.Footer(null, done).Docked(Dock.Bottom), body } };
        Content = layout;
        LocalizationService.ApplyTo(this);
        WindowReveal.ShowWhenDrawn(this);
        UiScale.ApplyToWindow(this, layout, scaleWindowBounds: true);
        OddSnapWindowChrome.BlendTitleBar(this);
        Closed += (_, _) =>
        {
            SettingsStore.Now.IsSetUp = true;
            SettingsStore.Save();
        };
    }
}
