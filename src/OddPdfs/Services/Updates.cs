using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using OddSnap.Services;
using Velopack;
using Velopack.Sources;

namespace OddPdfs.Services;

/// <summary>Newer versions, from the releases on GitHub. It asks for a plain file there and tells nothing about this computer.</summary>
internal static class Updates
{
    public const string LatestFilesUrl = AppIdentity.ReleasesUrl + "/latest/download";

    public static string Version { get; } = Assembly.GetExecutingAssembly().GetName().Version is { } version ? $"{version.Major}.{version.Minor}.{version.Build}" : "0.0.0";

    /// <summary>As in .github/workflows/release.yml.</summary>
    public static string Channel => (OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux") + (RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "-arm64" : "-x64");

    private static UpdateManager Manager() => new(new SimpleWebSource(Source), new UpdateOptions { ExplicitChannel = Channel });

    /// <summary>For the test of the installer, which has its own folder of versions.</summary>
    internal static string Source { get; set; } = LatestFilesUrl;

    /// <summary>Only a copy that was installed can put a newer one in its place.</summary>
    public static bool CanUpdate
    {
        get
        {
            try
            {
                return Manager().IsInstalled;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <returns>Null when this is the newest one.</returns>
    public static Task<UpdateInfo?> FindAsync() => Manager().CheckForUpdatesAsync();

    public static async Task LoadAsync(UpdateInfo update, Action<int> progress, CancellationToken stop)
    {
        // It only gives up when nothing comes any more. A slow connection may take its time.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        await Manager().DownloadUpdatesAsync(update, percent =>
        {
            try { limit.CancelAfter(TimeSpan.FromSeconds(60)); }
            catch (ObjectDisposedException) { }
            progress(percent);
        }, limit.Token).ConfigureAwait(false);
        limit.Token.ThrowIfCancellationRequested();
    }

    /// <summary>Puts it in place once this program has ended.</summary>
    /// <param name="opens">The window comes back then. Not after a command, which had none.</param>
    public static void InstallAfterExit(UpdateInfo update, bool opens = true) => Manager().WaitExitThenApplyUpdates(update, silent: !opens, restart: opens);

    /// <summary>The newest version, as the file for updates names it.</summary>
    public static async Task<string> NewestAsync()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"{AppIdentity.Name}/{Version}");
        using var response = await http.GetAsync($"{Source}/releases.{Channel}.json", HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var list = JsonDocument.Parse(await HttpContentReader.ReadLimitedBytesAsync(response.Content, 2L * 1024 * 1024).ConfigureAwait(false));
        return list.RootElement.GetProperty("Assets").EnumerateArray().Select(asset => asset.GetProperty("Version").GetString() ?? "").MaxBy(version => System.Version.TryParse(version, out var number) ? number : new Version(0, 0)) ?? "";
    }

    /// <summary>For a command: only learns where the app is installed, and changes nothing. Then the folder of the settings is the same as in the window.</summary>
    public static void KnowInstall()
    {
        try
        {
            Velopack.VelopackApp.Build().SetArgs([]).SetAutoApplyOnStartup(false).Run();
        }
        catch (Exception)
        {
            // Not installed: a development build.
        }
    }
}

/// <summary>A heading, or one change: its short label in bold, if it has one, and the text.</summary>
internal sealed record ReleaseNote(string Text, string Label = "", bool IsHeading = false);

/// <summary>What changed in a version, as its release on GitHub says it.</summary>
internal static partial class ReleaseNotes
{
    private const long MaxBytes = 2L * 1024 * 1024;

    /// <summary>Empty when this version has no release or no notes.</summary>
    public static async Task<IReadOnlyList<ReleaseNote>> LoadAsync(string version)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"{AppIdentity.Name}/{version}");
        using var response = await http.GetAsync($"https://api.github.com/repos/{AppIdentity.Repository}/releases/tags/v{version}", HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return [];
        response.EnsureSuccessStatusCode();
        using var release = JsonDocument.Parse(await HttpContentReader.ReadLimitedBytesAsync(response.Content, MaxBytes).ConfigureAwait(false));
        return Parse(release.RootElement.GetProperty("body").GetString() ?? "");
    }

    /// <summary>The headings and changes under "What's new".</summary>
    internal static IReadOnlyList<ReleaseNote> Parse(string body)
    {
        var notes = new List<ReleaseNote>();
        bool changes = false;
        foreach (string line in body.Split('\n').Select(line => line.Trim()))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
                changes = line == "## What's new";
            else if (changes && line.StartsWith("### ", StringComparison.Ordinal))
                notes.Add(new(Plain(line[4..]), IsHeading: true));
            else if (changes && line.Length > 2 && line[0] is '-' or '*' && line[1] == ' ')
                notes.Add(Label().Match(line[2..]) is { Success: true } label ? new(Plain(label.Groups[2].Value), Plain(label.Groups[1].Value)) : new(Plain(line[2..])));
        }

        return notes.Exists(note => !note.IsHeading) ? notes : [];
    }

    private static string Plain(string text) => Link().Replace(text, "$1").Replace("`", "").Replace("**", "").Trim();

    [GeneratedRegex(@"\[([^\]]+)\]\([^)]+\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"^\*\*(.+?)\*\*(.*)$")]
    private static partial Regex Label();
}
