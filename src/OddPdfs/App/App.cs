using System.Windows;
using OddPdfs;
using OddSnap.Services;

namespace OddSnap;

/// <summary>
/// The app. It has OddSnap's name because its resources are OddSnap's App.xaml, compiled as it is, and that file names
/// this class. Everything of OddPDFs itself is in the OddPdfs namespace.
/// </summary>
public partial class App : Application
{
    [STAThread]
    public static void Main(string[] args)
    {
        Velopack.VelopackApp.Build().Run();
        PrepareSystem();
        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    /// <summary>Nothing on Windows. Linux and macOS start here what their windows need.</summary>
    static partial void PrepareSystem();

    /// <summary>For tests, which need the styles but not the app.</summary>
    internal bool OnlyHasResources { get; init; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (OnlyHasResources)
            return;

        ShutdownMode = ShutdownMode.OnLastWindowClose;
        LocalizationService.ApplyCurrentCulture(null);
        Theme.Refresh();
        ApplyFluentControlTheme();
        Theme.Changed += ApplyFluentControlTheme;
        new OddPdfs.UI.MainWindow().Show();
    }
}
