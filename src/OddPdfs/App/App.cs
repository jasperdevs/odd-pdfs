using System.IO;
using System.Windows;
using System.Windows.Threading;
using OddPdfs;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddPdfs.UI;
using OddSnap.Services;
using OddSnap.UI;

namespace OddSnap;

/// <summary>
/// The app. It has OddSnap's name because its resources are OddSnap's App.xaml, compiled as it is, and that file names
/// this class. Everything of OddPDFs itself is in the OddPdfs namespace.
/// </summary>
public partial class App : Application
{
    private static string[] _arguments = [];
    /// <summary>The one that was used last.</summary>
    private static OddPdfs.UI.MainWindow? Front => OddPdfs.UI.MainWindow.All.Count > 0 ? OddPdfs.UI.MainWindow.All[^1] : null;

    private Velopack.UpdateInfo? _installs;

    private void Watch(OddPdfs.UI.MainWindow window) => window.Closed += (_, _) =>
    {
        // It stays until the last one is closed.
        if (OddPdfs.UI.MainWindow.All.Any(other => other != window))
            return;
        if (_installs is { } update)
            Updates.InstallAfterExit(update);
        Shutdown();
    };
    private DispatcherTimer? _daily;

    [STAThread]
    public static void Main(string[] args)
    {
        if (CommandMode.WordsOf(args) is { } words)
        {
            Environment.ExitCode = CommandMode.Run(words);
            return;
        }

        var install = Velopack.VelopackApp.Build();
        PrepareInstall(install);
        install.Run();
        _arguments = TakeOptions(args);
        SelfCheck.Mark("main");
        // Before anything is drawn: when the app runs already, this one only hands over its files.
        if (!OneInstance.Start([.. _arguments.Select(Full)], files => Current?.Dispatcher.BeginInvoke(() => (Current as App)?.OpenFiles(files))))
            return;
        // While the window is made, so that the first page does not wait for it.
        PdfView.PutThisThreadFirst();
        _ = Task.Run(PdfView.Warm);
        PrepareSystem();
        var app = new App();
        app.InitializeComponent();
        app.Run();
        OneInstance.Stop();
    }

    private static string Full(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }

    /// <summary>What is left are the files to open.</summary>
    private static string[] TakeOptions(string[] args)
    {
        var files = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--data" when i + 1 < args.Length:
                    AppStoragePaths.Override = Full(args[++i]);
                    break;
                case "--update-source" when i + 1 < args.Length:
                    Updates.Source = args[++i];
                    break;
                case "--check":
                    ChecksItself = true;
                    break;
                case "--check-update":
                    ChecksItself = SelfCheck.TriesUpdate = true;
                    break;
                case var other when !other.StartsWith("--", StringComparison.Ordinal) || File.Exists(other):
                    files.Add(other);
                    break;
            }
        }

        return [.. files];
    }

    /// <summary>It opens what it is given, says how long that took, and ends. For the tests on real systems.</summary>
    internal static bool ChecksItself { get; private set; }

    static partial void PrepareInstall(Velopack.VelopackApp app);

    /// <summary>Nothing on Windows. Linux and macOS start here what their windows need.</summary>
    static partial void PrepareSystem();

    /// <summary>What all windows of this system need.</summary>
    static partial void PrepareWindows();

    /// <summary>What the system hands over after the start, as a Mac does with files that are opened.</summary>
    static partial void WatchSystem(Action<string[]> opened);

    /// <summary>For tests, which need the styles but not the app.</summary>
    internal bool OnlyHasResources { get; init; }

    protected override void OnStartup(StartupEventArgs e)
    {
        SelfCheck.Mark("system");
        base.OnStartup(e);
        if (OnlyHasResources)
            return;

        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        WatchProblems();
        var settings = SettingsStore.Now;
        LocalizationService.ApplyCurrentCulture(settings.Language);
        OddSnap.UI.UiScale.Set(settings.Scale);
        Letters.Register();
        PictureKinds.Register();
        WheelScrolling.Register();
        Theme.Refresh();
        ApplyFluentControlTheme();
        PrepareWindows();
        MenuSizes.Register();
        Theme.Changed += ApplyFluentControlTheme;

        bool isNewHere = !settings.IsSetUp;
        WatchSystem(OpenFiles);
        // Whoever opens a file gets the file. Then the first start waits until the app is opened by itself.
        if (isNewHere && !ChecksItself && _arguments.Length == 0)
        {
            WaitForFiles();
            if (_arguments.Length == 0)
            {
                _firstStart = new SetupWindow();
                _firstStart.ShowDialog();
                _firstStart = null;
            }
        }

        SelfCheck.Mark("look");
        var window = new OddPdfs.UI.MainWindow(opensFiles: _arguments.Length > 0 || settings.ReopenFiles && !ChecksItself && settings.OpenFiles.Count > 0);
        SelfCheck.Mark("window");
        Watch(window);
        OddPdfs.UI.MainWindow.Made += Watch;
        window.Show();
        SelfCheck.Mark("shown");
        _ = StartAsync(isNewHere);
    }

    /// <summary>A Mac says only after the start that a file was double-clicked.</summary>
    private static void WaitForFiles()
    {
        if (!OperatingSystem.IsMacOS())
            return;
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private SetupWindow? _firstStart;

    private async Task RememberAgainAsync()
    {
        await Task.Delay(3000);
        var settings = SettingsStore.Now;
        if (settings.OpenFiles.Count > 0 || Front is not { IsVisible: true })
            return;
        settings.OpenFiles = [.. OddPdfs.UI.MainWindow.All.SelectMany(window => window.Views).Select(view => view.File.Document.Path).OfType<string>()];
        SettingsStore.Save();
    }

    private async Task StartAsync(bool isNewHere)
    {
        var window = Front!;
        var settings = SettingsStore.Now;
        var before = settings.ReopenFiles && !ChecksItself ? settings.OpenFiles.ToList() : [];
        int current = settings.CurrentFile;
        if (before.Count > 0)
        {
            // If one of them stops the app, it does not come again the next time.
            settings.OpenFiles = [];
            SettingsStore.Save();
            await window.OpenAsync(before, isReopening: true);
            if (_arguments.Length == 0)
                window.Select(Math.Clamp(current, 0, window.Views.Count - 1));
            _ = RememberAgainAsync();
        }

        if (_arguments.Length > 0)
            await window.OpenAsync(_arguments);
        SelfCheck.Mark("opened");
        if (ChecksItself)
        {
            await SelfCheck.RunAsync(window, _arguments);
            return;
        }

        InTerminal.Refresh();
        await WhatsNewWindow.ShowIfDueAsync(isNewHere);
        _daily = new DispatcherTimer { Interval = TimeSpan.FromHours(24) };
        _daily.Tick += (_, _) => _ = LookForUpdateAsync();
        _daily.Start();
        // Not while the first pages are drawn.
        await Task.Delay(TimeSpan.FromSeconds(20));
        await LookForUpdateAsync();
    }

    private async Task LookForUpdateAsync()
    {
        if (!SettingsStore.Now.CheckForUpdates || !Updates.CanUpdate)
            return;
        try
        {
            if (await Updates.FindAsync() is { } found)
                foreach (var window in OddPdfs.UI.MainWindow.All)
                    window.ShowUpdate(found.TargetFullRelease.Version.ToString());
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("update.daily", ex.Message);
        }
    }

    internal static void RestartForUpdate(Velopack.UpdateInfo update)
    {
        if (Current is not App app)
            return;
        // Files that are not saved are asked about first. Only when the window is gone, it is put in place.
        app._installs = update;
        foreach (var window in OddPdfs.UI.MainWindow.All.ToList())
            window.Close();
    }

    private void OpenFiles(string[] files)
    {
        if (Front is not { } window)
        {
            // There is only the first start so far, or not even that.
            if (files is not [RunningWindow.Setting, ..])
            {
                _arguments = [.. _arguments, .. files];
                if (files.Length > 0)
                    _firstStart?.ComeBackLater();
            }

            return;
        }

        if (files is [RunningWindow.Setting, var name, var value])
        {
            TakeSetting(name, value);
            return;
        }

        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        window.Activate();
        if (files.Length > 0)
            _ = window.OpenAsync(files);
    }

    /// <summary>The command changed a setting. This window would write its own over it, so it takes it instead.</summary>
    internal static void TakeSetting(string name, string value)
    {
        var settings = SettingsStore.Now;
        if (SettingNames.Find(name) is not { } setting || !SettingNames.Set(settings, setting, value))
            return;
        LocalizationService.ApplyCurrentCulture(settings.Language);
        OddSnap.UI.UiScale.Set(settings.Scale);
        SettingsStore.SaveAndTell();
    }

    private void WatchProblems()
    {
        DispatcherUnhandledException += (_, e) =>
        {
            AppDiagnostics.LogError("app", e.Exception);
            // Closing would lose what is not saved.
            e.Handled = true;
            if (ChecksItself)
                Environment.Exit(3);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => AppDiagnostics.LogError("app.end", e.ExceptionObject as Exception ?? new InvalidOperationException("unknown"));
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            AppDiagnostics.LogError("app.task", e.Exception);
            e.SetObserved();
        };
    }
}
