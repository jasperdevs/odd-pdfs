using OddPdfs;
using OddPdfs.Services;

namespace OddSnap;

public partial class App
{
    /// <summary>What the installer lets the app do for itself. Without windows, and only for a moment.</summary>
    static partial void PrepareInstall(Velopack.VelopackApp app) => app
        .OnAfterInstallFastCallback(_ => Register())
        .OnAfterUpdateFastCallback(_ => Register())
        .OnBeforeUninstallFastCallback(_ =>
        {
            OpenWith.Remove();
            Try(() => InTerminal.Set(false));
        });

    static partial void PrepareWindows()
    {
        OddPdfs.UI.WholeScrollBar.Register();
        OddPdfs.UI.TallMenus.Register();
    }

    private static void Register()
    {
        OpenWith.Register();
        if (InTerminal.IsOn)
            Try(() => InTerminal.Set(true));
    }

    private static void Try(Action act)
    {
        try
        {
            act();
        }
        catch (Exception ex)
        {
            // Without it the app works all the same, so setup goes on.
            OddSnap.Services.AppDiagnostics.LogWarning("in-terminal", ex.Message);
        }
    }
}
