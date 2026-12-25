using System.Diagnostics;
using System.Globalization;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Viewing;
using OddSnap.Platform.Mac;
using OddSnap.Services;

namespace OddPdfs.Services;

/// <summary>Reads text in pictures: with Vision on a Mac, and on Linux with Tesseract, which every distribution has.</summary>
internal static class TextReading
{
    private static readonly Dictionary<string, string> Tags = new()
    {
        ["eng"] = "en", ["deu"] = "de", ["fra"] = "fr", ["spa"] = "es", ["ita"] = "it", ["por"] = "pt", ["nld"] = "nl", ["pol"] = "pl", ["rus"] = "ru", ["ukr"] = "uk", ["tur"] = "tr", ["ara"] = "ar", ["heb"] = "he",
        ["fas"] = "fa", ["hin"] = "hi", ["jpn"] = "ja", ["kor"] = "ko", ["chi_sim"] = "zh-Hans", ["chi_tra"] = "zh-Hant", ["ces"] = "cs", ["dan"] = "da", ["fin"] = "fi", ["ell"] = "el", ["hun"] = "hu", ["nor"] = "nb",
        ["ron"] = "ro", ["slk"] = "sk", ["slv"] = "sl", ["swe"] = "sv", ["vie"] = "vi", ["tha"] = "th", ["ind"] = "id", ["bul"] = "bg", ["hrv"] = "hr", ["srp"] = "sr", ["cat"] = "ca", ["est"] = "et", ["lav"] = "lv", ["lit"] = "lt",
    };

    public static string Missing => OperatingSystem.IsMacOS()
        ? "macOS has no language for reading text."
        : "Reading text needs Tesseract. Install the package tesseract-ocr, and the one for your language, with the software manager of your system.";

    public static double LargestSide => 8000;

    public static IReadOnlyList<(string Tag, string Name)> Languages()
    {
        var tags = OperatingSystem.IsMacOS() ? MacTextReader.Languages() : Installed();
        return [.. tags.Select(tag => (tag, CultureInfo.GetCultureInfo(tag).NativeName))];
    }

    private static IReadOnlyList<string> Installed()
    {
        if (Programs.Find("tesseract") is not { } program)
            return [];
        string list = Run(program, ["--list-langs"], CancellationToken.None).GetAwaiter().GetResult();
        return [.. list.Split('\n').Select(line => line.Trim()).Where(Tags.ContainsKey).Select(name => Tags[name]).Distinct()];
    }

    /// <returns>The words with their places in the pixels of the picture.</returns>
    public static async Task<IReadOnlyList<(string Text, RectD Area)>> ReadAsync(PageImage picture, string tag, CancellationToken stop)
    {
        byte[] png = Pictures.ToPng(picture);
        if (OperatingSystem.IsMacOS())
        {
            using var stream = new MemoryStream(png);
            using var bitmap = new System.Drawing.Bitmap(stream);
            byte[] staging = [];
            var read = await new MacTextReader(tag).ReadAsync(bitmap, ref staging).ConfigureAwait(false);
            return [.. read.Lines.SelectMany(line => line.Words).Select(word => (word.Text, new RectD(word.Bounds.X, word.Bounds.Y, word.Bounds.X + word.Bounds.Width, word.Bounds.Y + word.Bounds.Height)))];
        }

        // Only this account may read it: it is a page of somebody's file.
        string path = Path.Combine(Path.GetTempPath(), $"oddpdfs-{Guid.NewGuid():N}.png");
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            await using (var file = new FileStream(path, options))
                await file.WriteAsync(png, stop).ConfigureAwait(false);
            return Parse(await Run(Programs.Find("tesseract")!, [path, "stdout", "-l", Tags.First(pair => pair.Value == tag).Key, "--dpi", "300", "--psm", "3", "tsv"], stop).ConfigureAwait(false));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>level, page, block, paragraph, line, word, left, top, width, height, confidence, text</summary>
    internal static IReadOnlyList<(string Text, RectD Area)> Parse(string table)
    {
        var words = new List<(string, RectD)>();
        foreach (string row in table.Split('\n').Skip(1))
        {
            var cells = row.TrimEnd('\r').Split('\t');
            if (cells.Length < 12 || cells[0] != "5" || string.IsNullOrWhiteSpace(cells[11]))
                continue;
            double Number(int index) => double.Parse(cells[index], CultureInfo.InvariantCulture);
            words.Add((cells[11], new RectD(Number(6), Number(7), Number(6) + Number(8), Number(7) + Number(9))));
        }

        return words;
    }

    private static async Task<string> Run(string program, string[] arguments, CancellationToken stop)
    {
        var start = new ProcessStartInfo(program) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = System.Text.Encoding.UTF8 };
        foreach (string argument in arguments)
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("The program did not start.");
        using var _ = stop.Register(() => { try { process.Kill(true); } catch (InvalidOperationException) { } });
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        stop.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
            throw new IOException((await errors.ConfigureAwait(false)).Trim() is { Length: > 0 } text ? text[..Math.Min(200, text.Length)] : "The text could not be read.");
        return await output.ConfigureAwait(false);
    }
}
