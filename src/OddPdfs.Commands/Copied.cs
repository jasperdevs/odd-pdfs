using System.Globalization;
using Odd.Commands;

namespace OddPdfs.Commands;

/// <summary>What somebody just chose in a dialog, as a command to repeat it.</summary>
internal static class Copied
{
    private static string Line(params IEnumerable<string> words) => Quoting.Line(PdfCommands.Name, words);
    private static string NameOf(string file) => Path.GetFileNameWithoutExtension(file);

    public static string Merge(IEnumerable<string> files, bool named = true) => Line(["merge", .. files, .. named ? (string[])[] : ["--no-chapters"], "-o", "merged.pdf"]);

    /// <param name="way">As in the dialog: every page, every few pages, ranges, or chapters.</param>
    public static string Split(string file, int way, string number, string ranges) => Line(["split", file, .. way switch
    {
        1 => ["--every", number.Trim()],
        2 => ["--pages", string.Concat(ranges.Where(letter => letter != ' '))],
        3 => ["--chapters"],
        _ => (string[])[],
    }, "-o", NameOf(file)]);

    public static string Smaller(string file, string how) => Line("smaller", file, "--how", how, "-o", NameOf(file) + " small.pdf");

    public static string Pictures(string file, bool jpeg, double dpi, string pages) => Line(["pictures", file, .. jpeg ? ["--kind", "jpeg"] : (string[])[], "--dpi", dpi.ToString("0", CultureInfo.InvariantCulture),
        .. pages.Trim().Length > 0 ? ["--pages", string.Concat(pages.Where(letter => letter != ' '))] : (string[])[], "-o", NameOf(file)]);

    public static string SavedPictures(string file, string pages) => Line(["save-pictures", file, .. pages.Trim().Length > 0 ? ["--pages", string.Concat(pages.Where(letter => letter != ' '))] : (string[])[], "-o", NameOf(file) + " pictures"]);

    public static string Print(string file, string? printer, string pages, int copies, string? sides, string? size) => Line(["print", file, .. printer is not null ? ["--printer", printer] : (string[])[], .. pages.Trim().Length > 0 ? ["--pages", string.Concat(pages.Where(letter => letter != ' '))] : (string[])[],
        .. copies > 1 ? ["--copies", copies.ToString(CultureInfo.InvariantCulture)] : (string[])[], .. sides is not null ? ["--sides", sides] : (string[])[], .. size is not null ? ["--size", size] : (string[])[]]);

    /// <summary>For commands whose dialog knows the options itself.</summary>
    public static string Marks(string command, string file, params IEnumerable<string> options) => Line([command, file, .. options, "-o", NameOf(file) + (command == "sheets" ? " sheets.pdf" : " new.pdf")]);

    public static string Export(string file, string ending, string pages, bool noPictures, bool keepHeaders) => Line(["export", file, .. pages.Trim().Length > 0 ? ["--pages", string.Concat(pages.Where(letter => letter != ' '))] : (string[])[],
        .. noPictures ? ["--no-pictures"] : (string[])[], .. keepHeaders ? ["--keep-headers"] : (string[])[], "-o", NameOf(file) + ending]);

    public static string Searchable(string file, string language, bool all) => Line(["searchable", file, "--language", language, .. all ? ["--all"] : (string[])[], "-o", NameOf(file) + " text.pdf"]);
}
