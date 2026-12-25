using System.IO;
using System.Diagnostics;
using System.Globalization;
using OddPdfs.UI;
using OddSnap.Services;

namespace OddPdfs;

/// <summary>Opens the files it is given in the real window, writes down how that went, and ends. For the tests on real systems.</summary>
internal static class SelfCheck
{
    private static readonly List<string> Marks = [];

    /// <summary>How long after the start of the program something was done.</summary>
    public static void Mark(string what)
    {
        if (!OddSnap.App.ChecksItself)
            return;
        using var process = Process.GetCurrentProcess();
        Marks.Add(string.Create(CultureInfo.InvariantCulture, $"{what} {(DateTime.Now - process.StartTime).TotalMilliseconds:0}"));
    }

    /// <summary>Also takes a newer version from --update-source, puts it in place and starts it, as the button in Settings does.</summary>
    internal static bool TriesUpdate { get; set; }

    public static async Task RunAsync(MainWindow window, IReadOnlyList<string> files)
    {
        using var process = Process.GetCurrentProcess();
        double shown = (DateTime.Now - process.StartTime).TotalMilliseconds;
        int code = 0;
        string text;
        try
        {
            // The pages are drawn in the background.
            await Task.Delay(1500);
            GC.Collect();
            // Longer when a picture of the screen is to be taken.
            await Task.Delay(int.TryParse(Environment.GetEnvironmentVariable("ODDPDFS_CHECK_SECONDS"), out int seconds) ? seconds * 1000 : 500);
            process.Refresh();
            text = string.Create(CultureInfo.InvariantCulture, $"version {Services.Updates.Version}\nshown_ms {shown:0}\nfiles {window.Views.Count} of {files.Count}\npages {window.Views.Sum(view => view.File.PageCount)}\nmemory_mb {process.PrivateMemorySize64 / 1048576d:0}\nworking_set_mb {process.WorkingSet64 / 1048576d:0}\ncan_update {Services.Updates.CanUpdate}\ntimes {string.Join(", ", Marks)}\n");
            if (window.Views.Count != files.Count)
                code = 2;
        }
        catch (Exception ex)
        {
            text = "failed " + ex;
            code = 3;
        }

        if (TriesUpdate && code == 0)
        {
            try
            {
                if (await Services.Updates.FindAsync() is { } update)
                {
                    await Services.Updates.LoadAsync(update, _ => { }, CancellationToken.None);
                    text += $"update {update.TargetFullRelease.Version}\n";
                    Services.Updates.InstallAfterExit(update);
                }
                else
                {
                    (text, code) = (text + "update none\n", 4);
                }
            }
            catch (Exception ex)
            {
                (text, code) = (text + "update failed " + ex, 5);
            }
        }

        Directory.CreateDirectory(AppStoragePaths.LogDirectory);
        File.WriteAllText(Path.Combine(AppStoragePaths.LogDirectory, "check.txt"), text);
        Environment.Exit(code);
    }
}
