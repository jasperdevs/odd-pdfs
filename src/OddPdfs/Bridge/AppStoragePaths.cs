using System.IO;

namespace OddSnap.Services;

/// <summary>
/// Where OddPDFs keeps its files. OddSnap's version of this class names OddSnap's folders, so this is our own.
/// An installed copy uses AppData; any other copy keeps everything next to itself.
/// </summary>
internal static class AppStoragePaths
{
    private const string DataFolderName = OddPdfs.AppIdentity.Name;

    internal static string AppData { get; } = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify);

    private static readonly Lazy<(bool Portable, string Data)> Layout = new(Resolve);

    /// <summary>Tests and --data set this before anything reads a path.</summary>
    internal static string? Override { get; set; }

    public static bool IsPortable => Override is not null || Layout.Value.Portable;
    public static string DataDirectory => Override ?? Layout.Value.Data;
    public static string SettingsPath => Path.Combine(DataDirectory, "settings.json");
    public static string LogDirectory => Path.Combine(DataDirectory, "logs");
    public static string SignaturesDirectory => Path.Combine(DataDirectory, "signatures");

    private static (bool, string) Resolve()
    {
        string running = AppContext.BaseDirectory;
        try
        {
            if (Velopack.Locators.VelopackLocator.IsCurrentSet &&
                Velopack.Locators.VelopackLocator.Current is { CurrentlyInstalledVersion: not null } locator)
            {
                if (!locator.IsPortable)
                    return (false, Path.Combine(AppData, DataFolderName));
                return (true, Path.Combine(locator.RootAppDir ?? running, DataFolderName + " Data"));
            }
        }
        catch (Exception)
        {
            // Not started through Velopack: a development build or a test.
        }

        return (true, Path.Combine(running, DataFolderName + " Data"));
    }
}
