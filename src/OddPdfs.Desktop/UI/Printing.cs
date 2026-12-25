using System.Diagnostics;
using System.Text.RegularExpressions;
using OddPdfs.Commands;
using OddPdfs.Engine;
using OddSnap.Services;

namespace OddPdfs.UI;

/// <summary>Prints with CUPS, which macOS and nearly every Linux have. It takes a PDF as it is.</summary>
internal static partial class Printing
{
    /// <summary>Only Windows has a window of its own for the settings of a printer.</summary>
    public const bool HasOwnWindow = false;
    public static void OpenOwn(FileView view) { }

    internal static void Send(PdfDocument document, string title, PrintJob job, IProgress<double>? progress, CancellationToken stop)
    {
        var arguments = new List<string> { "-n", job.Copies.ToString(System.Globalization.CultureInfo.InvariantCulture), "-t", title };
        arguments.AddRange(["-o", IsReal(document, job) ? "print-scaling=none" : "fit-to-page"]);
        if (job.Printer is { } printer)
            arguments.AddRange(["-d", printer]);
        if (!job.Pages.SequenceEqual(Enumerable.Range(0, document.View.PageCount)))
            arguments.AddRange(["-P", PageRanges.Write(job.Pages).Replace(" ", "")]);
        if (job.Sides is { } sides)
            arguments.AddRange(["-o", "sides=" + sides switch { "both" => "two-sided-long-edge", "short" => "two-sided-short-edge", _ => "one-sided" }]);
        string path = Path.Combine(Path.GetTempPath(), $"oddpdfs-{Guid.NewGuid():N}.pdf");
        try
        {
            // Without the password, or the printer could not read it. Only this account can open it, and it is deleted right after.
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var file = new FileStream(path, options))
                document.WriteUnlocked(file);
            stop.ThrowIfCancellationRequested();
            Run("lp", [.. arguments, "--", path]);
        }
        finally
        {
            try { File.Delete(path); }
            catch (IOException) { }
        }
    }

    /// <summary>CUPS makes every page as large as the paper, or none. So a page is only made to fit when it is larger than usual paper.</summary>
    private static bool IsReal(PdfDocument document, PrintJob job)
    {
        if (job.Size is not null)
            return job.Size == "real";
        var (width, height) = PaperOf(job.Printer) ?? (595, 792);
        return job.Pages.All(page => document.View.GetSize(page) is var size && Math.Min(size.Width, size.Height) <= width + 0.8 && Math.Max(size.Width, size.Height) <= height + 0.8);
    }

    [GeneratedRegex(@"^(?:PageSize|media)/[^:]*:.*\*(\S+)", RegexOptions.Multiline)]
    private static partial Regex Media();

    /// <summary>The paper that it usually takes, upright and in points. Null when it doesn't say.</summary>
    internal static (double Width, double Height)? PaperOf(string? printer)
    {
        try
        {
            return PaperNamed(Media().Match(Run("lpoptions", printer is null ? ["-l"] : ["-p", printer, "-l"])).Groups[1].Value);
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("print.paper", ex.Message);
            return null;
        }
    }

    /// <summary>The names that printers have for the usual papers, such as "A4" or "na_letter_8.5x11in".</summary>
    internal static (double Width, double Height)? PaperNamed(string name)
    {
        name = name.ToLowerInvariant();
        return name.Contains("letter") ? (612, 792) : name.Contains("legal") ? (612, 1008) : name.Contains("a4") ? (595.3, 841.9) : name.Contains("a3") ? (841.9, 1190.6) : name.Contains("a5") ? (419.5, 595.3) : name.Contains("tabloid") ? (792, 1224) : null;
    }

    /// <summary>The one that is usually used comes first.</summary>
    internal static string[] Printers()
    {
        try
        {
            var all = Run("lpstat", ["-e"]).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            string usual = Run("lpstat", ["-d"]).Split(':').Last().Trim();
            return [.. all.OrderBy(name => name != usual)];
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("print.list", ex.Message);
            return [];
        }
    }

    private static string Run(string name, string[] arguments)
    {
        var start = new ProcessStartInfo(Programs.Find(name) ?? throw new IOException($"The program {name} is missing.")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        // Otherwise the names of what it says are in the language of the system.
        start.Environment["LC_ALL"] = "C.UTF-8";
        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException($"The program {name} did not start.");
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0 ? output : throw new IOException(errors.Result.Trim());
    }
}
