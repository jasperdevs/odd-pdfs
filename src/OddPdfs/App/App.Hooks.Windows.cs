using OddPdfs.Services;

namespace OddSnap;

public partial class App
{
    /// <summary>What the installer lets the app do for itself. Without windows, and only for a moment.</summary>
    static partial void PrepareInstall(Velopack.VelopackApp app) => app
        .OnAfterInstallFastCallback(_ => OpenWith.Register())
        .OnAfterUpdateFastCallback(_ => OpenWith.Register())
        .OnBeforeUninstallFastCallback(_ => OpenWith.Remove());
}
