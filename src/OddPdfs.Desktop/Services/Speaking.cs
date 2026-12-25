using System.Diagnostics;
using System.Globalization;
using System.Text;
using OddSnap.Services;

namespace OddPdfs.Services;

/// <summary>Reads out loud with what the system has: say on a Mac, and on Linux espeak-ng or the speech dispatcher.</summary>
internal static class Speaking
{
    private const int UsualRate = 175;

    public static string Missing => "Reading aloud needs a voice. Install the package espeak-ng with the software manager of your system.";

    /// <summary>What reads, and its arguments before those for the voice.</summary>
    private static (string Program, string Kind)? Speaker()
    {
        foreach (string name in OperatingSystem.IsMacOS() ? (string[])["say"] : ["espeak-ng", "espeak", "spd-say"])
            if (Programs.Find(name) is { } program)
                return (program, name);
        return null;
    }

    public static IReadOnlyList<string> Voices()
    {
        if (Speaker() is not { } speaker)
            return [];
        if (speaker.Kind == "spd-say")
            return [""];
        try
        {
            // "Anna    de_DE    # Hello" on a Mac, and " 5  de   --/M   German   gmw/de" on Linux.
            var lines = Read(speaker.Program, speaker.Kind == "say" ? ["-v", "?"] : ["--voices"]);
            string language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            if (speaker.Kind == "say")
                return [.. lines.Select(line => System.Text.RegularExpressions.Regex.Match(line, @"^(.+?)\s+([a-z]{2,3})[_-]\S+\s+#")).Where(match => match.Success).OrderBy(match => match.Groups[2].Value != language).Select(match => match.Groups[1].Value)];
            return [.. lines.Skip(1).Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(parts => parts.Length > 3).Select(parts => parts[1]).Distinct().OrderBy(tag => tag != language).ThenBy(tag => !tag.StartsWith(language, StringComparison.Ordinal))];
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return [""];
        }
    }

    private static List<string> Read(string program, string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        var lines = process.StandardOutput.ReadToEnd().Split('\n').ToList();
        process.WaitForExit(5000);
        return lines;
    }

    /// <summary>Done once it was said, or stopped.</summary>
    /// <param name="speed">1 is the usual one.</param>
    public static async Task SayAsync(string text, string voice, double speed, CancellationToken stop)
    {
        var (program, kind) = Speaker() ?? throw new FileNotFoundException(Missing);
        string rate = ((int)Math.Round(kind == "spd-say" ? Math.Clamp((speed - 1) * 60, -100, 100) : UsualRate * speed)).ToString(CultureInfo.InvariantCulture);
        List<string> arguments = kind switch { "say" => ["-r", rate], "spd-say" => ["-w", "-e", "-r", rate], _ => ["-s", rate, "--stdin"] };
        if (voice.Length > 0 && kind != "spd-say")
            arguments.AddRange(["-v", voice]);
        // The text goes in from behind, so that a line that begins with - is no option.
        using var process = Process.Start(new ProcessStartInfo(program, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, StandardInputEncoding = new UTF8Encoding(false) })!;
        await process.StandardInput.WriteAsync(text.AsMemory(), CancellationToken.None).ConfigureAwait(false);
        process.StandardInput.Close();
        try
        {
            await process.WaitForExitAsync(stop).ConfigureAwait(false);
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }
}
