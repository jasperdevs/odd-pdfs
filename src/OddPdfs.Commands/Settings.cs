using System.Text.Json;
using System.Text.Json.Serialization;
using OddPdfs.Engine.Editing;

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
    /// <summary>The language of the system.</summary>
    public const string AutoLanguage = "auto";

    public string Language { get; set; } = AutoLanguage;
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
    public bool CoverAlone { get; set; }
    public string MarkColor { get; set; } = "#FFD84D";
    public string PenColor { get; set; } = "#E03131";
    public string TextColor { get; set; } = "#000000";
    public double PenWidth { get; set; } = 2;
    public double TextSize { get; set; } = 12;
    public LetterKind TextFont { get; set; }
    public bool TextIsBold { get; set; }
    public TextSide TextSide { get; set; }
    public bool FillsShapes { get; set; }

    [JsonIgnore]
    public TextLook TextLook
    {
        get => new(TextFont, TextIsBold, TextSide);
        set => (TextFont, TextIsBold, TextSide) = (value.Kind, value.IsBold, value.Side);
    }

    /// <summary>What reads out loud, and how fast. Empty is the voice of the system.</summary>
    public string Voice { get; set; } = "";
    public double ReadingSpeed { get; set; } = 1;
    public bool StampsDate { get; set; }
    public bool StampsName { get; set; }

    /// <summary>Whether oddpdfs works in every new terminal. Null until somebody decides: then an installed copy does it, and a portable one doesn't.</summary>
    public bool? UseInTerminal { get; set; }
    public List<RecentFile> Recent { get; set; } = [];
    public List<string> OpenFiles { get; set; } = [];
    public int CurrentFile { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(Settings))]
internal sealed partial class SettingsJson : JsonSerializerContext;

/// <summary>The file with the settings, which the app and the command share.</summary>
internal static class SettingsFile
{
    /// <param name="problem">Told when there is a file that can't be read. Then the usual settings count.</param>
    public static Settings Load(string path, Action<Exception>? problem = null)
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize(File.ReadAllBytes(path), SettingsJson.Default.Settings) is { } read)
                return Repair(read);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or NotSupportedException)
        {
            problem?.Invoke(ex);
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
        read.ReadingSpeed = Within(read.ReadingSpeed, 0.5, 3, 1);
        read.Voice ??= "";
        read.Author ??= "";
        read.Language ??= usual.Language;
        read.LastNewsSeen ??= "";
        (read.MarkColor, read.PenColor, read.TextColor) = (read.MarkColor ?? usual.MarkColor, read.PenColor ?? usual.PenColor, read.TextColor ?? usual.TextColor);
        read.Recent = [.. (read.Recent ?? []).Where(file => file is { Path.Length: > 0 })];
        read.OpenFiles = [.. (read.OpenFiles ?? []).Where(path => path is { Length: > 0 })];
        return read;
    }

    /// <exception cref="IOException" />
    /// <exception cref="UnauthorizedAccessException" />
    public static void Save(string path, Settings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".new";
        File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(settings, SettingsJson.Default.Settings));
        OddPdfs.Engine.SafeFile.Patiently(() => File.Move(temporary, path, true));
    }
}
