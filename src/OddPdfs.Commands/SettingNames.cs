using System.Globalization;

namespace OddPdfs.Services;

/// <summary>One line of Settings, with the name that it has in the terminal.</summary>
/// <param name="Title">As the window calls it.</param>
/// <param name="Choices">What it can be, or null when that is free.</param>
/// <param name="Set">Gives false when the value makes no sense.</param>
internal sealed record SettingName(string Name, string Title, IReadOnlyList<string>? Choices, Func<Settings, string> Get, Func<Settings, string, bool> Set);

/// <summary>The settings for the terminal. The window uses the same list when the command changed one while it is open.</summary>
internal static class SettingNames
{
    private static readonly string[] OnOff = ["on", "off"];
    private static readonly string[] Dark = ["off", "with-app", "always"];

    private static SettingName Switch(string name, string title, Func<Settings, bool> get, Action<Settings, bool> set) => new(name, title, OnOff, settings => get(settings) ? "on" : "off", (settings, value) =>
    {
        set(settings, value == "on");
        return true;
    });

    /// <summary>Works like a switch, but the path of this person has to change with it. See PdfCommands.</summary>
    public const string InTerminal = "use-in-terminal";

    public static readonly IReadOnlyList<SettingName> All =
    [
        new("language", "Language", null, settings => settings.Language, (settings, value) =>
        {
            if (!value.Equals(Settings.AutoLanguage, StringComparison.OrdinalIgnoreCase) && !value.Equals("en", StringComparison.OrdinalIgnoreCase))
                return false;
            settings.Language = value.ToLowerInvariant();
            return true;
        }),
        new("size-of-app", "Size of the app", ["80", "90", "100", "110", "125", "150"], settings => Math.Round(settings.Scale * 100).ToString(CultureInfo.InvariantCulture), (settings, value) =>
        {
            settings.Scale = int.Parse(value, CultureInfo.InvariantCulture) / 100d;
            return true;
        }),
        new("name", "Your name", null, settings => settings.Author, (settings, value) =>
        {
            settings.Author = value.Trim();
            return true;
        }),
        Switch(InTerminal, "Use in the terminal", settings => settings.UseInTerminal == true, (settings, on) => settings.UseInTerminal = on),
        Switch("reopen-files", "Open the files from last time", settings => settings.ReopenFiles, (settings, on) => settings.ReopenFiles = on),
        Switch("remember-files", "Remember files", settings => settings.RememberFiles, (settings, on) =>
        {
            settings.RememberFiles = on;
            if (!on)
                settings.Recent.Clear();
        }),
        new("dark-pages", "Dark pages", Dark, settings => Dark[(int)settings.DarkPages], (settings, value) =>
        {
            settings.DarkPages = (DarkPages)Array.IndexOf(Dark, value);
            return true;
        }),
        new("size-of-pages", "Size of pages in new files", ["width", "page", "100", "125", "150"], settings => settings.DefaultZoom switch { 0 => "width", -1 => "page", var zoom => zoom.ToString("0", CultureInfo.InvariantCulture) }, (settings, value) =>
        {
            settings.DefaultZoom = value switch { "width" => 0, "page" => -1, _ => int.Parse(value, CultureInfo.InvariantCulture) };
            return true;
        }),
        Switch("two-pages", "Two pages side by side", settings => settings.TwoPages, (settings, on) => settings.TwoPages = on),
        Switch("cover-alone", "The first page alone", settings => settings.CoverAlone, (settings, on) => settings.CoverAlone = on),
        Switch("look-for-updates", "Look for updates by itself", settings => settings.CheckForUpdates, (settings, on) => settings.CheckForUpdates = on),
        Switch("show-whats-new", "Show what's new after an update", settings => settings.ShowNewsAfterUpdate, (settings, on) => settings.ShowNewsAfterUpdate = on),
    ];

    public static SettingName? Find(string name) => All.FirstOrDefault(setting => setting.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>What the command and "Reset" set back. The terminal is something in the system, and stays.</summary>
    public static IEnumerable<SettingName> ToReset => All.Where(setting => setting.Name != InTerminal);

    public static void Reset(Settings settings)
    {
        var first = new Settings();
        foreach (var setting in ToReset)
            setting.Set(settings, setting.Get(first));
    }

    /// <returns>False when it can't have this value.</returns>
    public static bool Set(Settings settings, SettingName setting, string value)
    {
        if (setting.Choices is not { } choices)
            return setting.Set(settings, value);
        value = value.TrimEnd('%');
        return choices.FirstOrDefault(choice => choice.Equals(value, StringComparison.OrdinalIgnoreCase)) is { } known && setting.Set(settings, known);
    }
}
