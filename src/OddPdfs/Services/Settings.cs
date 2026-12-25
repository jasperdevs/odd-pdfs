using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using OddSnap.Services;

namespace OddPdfs.Services;

/// <summary>Where someone was in a file.</summary>
public sealed class RecentFile
{
    public string Path { get; set; } = "";
    public DateTime Opened { get; set; }
    public int Page { get; set; }

    /// <summary>How far down that page, from 0 to 1.</summary>
    public double Down { get; set; }

    /// <summary>The size in percent, or 0 for as wide as the window, or -1 for a whole page.</summary>
    public double Zoom { get; set; }
}

public enum DarkPages { Off, WithApp, On }

/// <summary>What is remembered. A value that is missing or wrong in the file is as if it was never set.</summary>
public sealed class Settings
{
    public string Language { get; set; } = LocalizationService.AutoLanguageCode;
    public double Scale { get; set; } = 1;
    public DarkPages DarkPages { get; set; } = DarkPages.Off;
    public string Author { get; set; } = "";
    public bool ReopenFiles { get; set; } = true;
    public bool RememberFiles { get; set; } = true;
    public bool CheckForUpdates { get; set; } = true;
    public bool ShowNewsAfterUpdate { get; set; } = true;
    public string LastNewsSeen { get; set; } = "";
    public bool IsSetUp { get; set; }
    public bool ShowsPanel { get; set; } = true;
    public double PanelWidth { get; set; } = 232;
    public double WindowWidth { get; set; } = 1180;
    public double WindowHeight { get; set; } = 800;
    public bool IsMaximized { get; set; }
    public double DefaultZoom { get; set; }
    public bool TwoPages { get; set; }
    public string MarkColor { get; set; } = "#FFD84D";
    public string PenColor { get; set; } = "#C8202F";
    public string TextColor { get; set; } = "#1A1A1A";
    public double PenWidth { get; set; } = 2;
    public double TextSize { get; set; } = 12;
    public List<RecentFile> Recent { get; set; } = [];
    public List<string> OpenFiles { get; set; } = [];
    public int CurrentFile { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJson : JsonSerializerContext;

internal static class SettingsStore
{
    private const int MostRecent = 40;
    private static Settings? _now;

    public static Settings Now => _now ??= Load(AppStoragePaths.SettingsPath);

    /// <summary>Something was changed that open windows show.</summary>
    public static event Action? Changed;

    internal static void Use(Settings settings) => _now = settings;

    internal static Settings Load(string path)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize(File.ReadAllBytes(path), SettingsJson.Default.Settings) is { } read)
                return Repair(read);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            AppDiagnostics.LogWarning("settings.load", ex.Message, ex);
            // Kept, in case there is something in it that somebody wants back.
            try { File.Copy(path, path + ".broken", true); }
            catch (Exception) { }
        }

        return new Settings();
    }

    private static Settings Repair(Settings read)
    {
        var usual = new Settings();
        double Within(double value, double least, double most, double other) => double.IsFinite(value) && value >= least && value <= most ? value : other;
        read.Scale = Within(read.Scale, 0.8, 1.5, 1);
        read.PanelWidth = Within(read.PanelWidth, 160, 520, usual.PanelWidth);
        read.WindowWidth = Within(read.WindowWidth, 480, 10000, usual.WindowWidth);
        read.WindowHeight = Within(read.WindowHeight, 360, 10000, usual.WindowHeight);
        read.DefaultZoom = Within(read.DefaultZoom, -1, 800, 0);
        read.PenWidth = Within(read.PenWidth, 0.5, 24, usual.PenWidth);
        read.TextSize = Within(read.TextSize, 4, 144, usual.TextSize);
        read.Author ??= "";
        read.Language ??= usual.Language;
        read.LastNewsSeen ??= "";
        (read.MarkColor, read.PenColor, read.TextColor) = (read.MarkColor ?? usual.MarkColor, read.PenColor ?? usual.PenColor, read.TextColor ?? usual.TextColor);
        read.Recent = [.. (read.Recent ?? []).Where(file => file is { Path.Length: > 0 })];
        read.OpenFiles = [.. (read.OpenFiles ?? []).Where(path => path is { Length: > 0 })];
        return read;
    }

    public static void Save()
    {
        try
        {
            string path = AppStoragePaths.SettingsPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = path + ".new";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(Now, SettingsJson.Default.Settings));
            File.Move(temporary, path, true);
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

    private static bool IsSame(string a, string b) => string.Equals(a, b, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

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
