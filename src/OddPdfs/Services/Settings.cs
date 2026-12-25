using System.IO;
using OddSnap.Services;

namespace OddPdfs.Services;

/// <summary>The settings of this window. The command has the same file, see SettingsFile.</summary>
internal static class SettingsStore
{
    private const int MostRecent = 40;
    private static Settings? _now;

    public static Settings Now => _now ??= Load(AppStoragePaths.SettingsPath);

    /// <summary>Something was changed that open windows show.</summary>
    public static event Action? Changed;

    internal static void Use(Settings settings) => _now = settings;

    internal static Settings Load(string path) => SettingsFile.Load(path, problem => AppDiagnostics.LogWarning("settings.load", problem.Message, problem));

    public static void Save()
    {
        try
        {
            SettingsFile.Save(AppStoragePaths.SettingsPath, Now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppDiagnostics.LogWarning("settings.save", ex.Message, ex);
        }
    }

    public static void SaveAndTell()
    {
        Save();
        Changed?.Invoke();
    }

    public static bool IsSame(string a, string b) => string.Equals(a, b, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    public static RecentFile? Find(string path) => Now.Recent.Find(file => IsSame(file.Path, path));

    public static void Remember(string path, int page, double down, double zoom)
    {
        if (!Now.RememberFiles)
            return;
        Now.Recent.RemoveAll(file => IsSame(file.Path, path));
        Now.Recent.Insert(0, new RecentFile { Path = path, Opened = DateTime.Now, Page = page, Down = down, Zoom = zoom });
        if (Now.Recent.Count > MostRecent)
            Now.Recent.RemoveRange(MostRecent, Now.Recent.Count - MostRecent);
    }

    public static void Forget(string path) => Now.Recent.RemoveAll(file => IsSame(file.Path, path));
}
