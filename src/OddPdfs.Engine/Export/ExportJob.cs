using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Export;

public enum ExportKind { Word, Markdown, Text, Tables }

public sealed record ExportOptions
{
    /// <summary>With photos and drawings, for Word and Markdown.</summary>
    public bool Pictures { get; init; } = true;

    /// <summary>With what is written at the top and bottom of every page. Plain text always has it.</summary>
    public bool KeepHeaders { get; init; }

    /// <summary>Asked for every file that is there already, before anything is written. Without it, nothing is replaced.</summary>
    public Func<string, bool>? MayReplace { get; init; }
}

/// <summary>What came of it, so that the app can say honestly what is missing.</summary>
/// <param name="Files">What was written. The one that was asked for comes first. Empty when there was nothing to write.</param>
/// <param name="PicturePages">Pages that are only pictures, counted from 0. Their words can't be changed, and only Word and Markdown have them at all.</param>
/// <param name="EmptyPages">Pages with nothing on them.</param>
/// <param name="Tables">How many tables were found.</param>
/// <param name="Pictures">How many pictures were written.</param>
public sealed record ExportResult(IReadOnlyList<string> Files, IReadOnlyList<int> PicturePages, IReadOnlyList<int> EmptyPages, int Tables, int Pictures);

/// <summary>Makes files for other programs of a PDF.</summary>
public static class ExportJob
{
    /// <summary>A file that can be written. The files are made one after the other, so that a long book doesn't need much memory.</summary>
    internal sealed record Planned(string Path, Action<Stream> Write);

    internal sealed record Plan(IReadOnlyList<Planned> Files, IReadOnlyList<int> PicturePages, IReadOnlyList<int> EmptyPages, int Tables, int Pictures);

    /// <summary>The ending of a file of this kind.</summary>
    public static string EndingOf(ExportKind kind) => kind switch { ExportKind.Word => ".docx", ExportKind.Markdown => ".md", ExportKind.Text => ".txt", _ => ".csv" };

    /// <summary>
    /// Reads the pages and writes them to this place. An old file is only replaced once the new one is whole. Several
    /// tables become several files with a number in their names, and the pictures of Markdown go into a folder beside it.
    /// </summary>
    /// <param name="pages">Counted from 0, in the order they are wanted.</param>
    /// <param name="progress">From 0 to 1.</param>
    /// <exception cref="PdfFormatException">A page can't be read.</exception>
    /// <exception cref="IOException">Also when there is a file already and it may not be replaced. Nothing is written then.</exception>
    /// <exception cref="OperationCanceledException" />
    public static ExportResult Write(PdfDocument document, ExportKind kind, IReadOnlyList<int> pages, string path, ExportOptions options, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        path = System.IO.Path.GetFullPath(path);
        var plan = Prepare(document, kind, pages, path, options, progress, stop);
        foreach (var file in plan.Files)
            if (System.IO.Path.Exists(file.Path) && options.MayReplace?.Invoke(file.Path) != true)
                throw new IOException($"There is a file with this name already: {file.Path}");
        for (int i = plan.Files.Count - 1; i >= 0; i--)
        {
            // The one that was asked for comes last, when everything that it shows is there.
            stop.ThrowIfCancellationRequested();
            var file = plan.Files[i];
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file.Path)!);
            SafeFile.Write(file.Path, file.Write, replace: true);
        }

        progress?.Report(1);

        return new ExportResult([.. plan.Files.Select(file => file.Path)], plan.PicturePages, plan.EmptyPages, plan.Tables, plan.Pictures);
    }

    /// <param name="path">Where the main file goes, or "-" when there can only be one.</param>
    internal static Plan Prepare(PdfDocument document, ExportKind kind, IReadOnlyList<int> pages, string path, ExportOptions options, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        const double reading = 0.7;
        var view = document.View;
        bool isAlone = path == "-";
        bool hasPictures = kind == ExportKind.Word || kind == ExportKind.Markdown && !isAlone;
        // Plain text has all words of the page. For tables, the names at the axes of a chart have to be out of the way.
        var how = options with { Pictures = hasPictures && options.Pictures || kind == ExportKind.Tables, KeepHeaders = options.KeepHeaders || kind == ExportKind.Text };
        var layout = DocumentLayout.Read(view, pages, how, FieldsOf(document), joins: kind != ExportKind.Text, progress is null ? null : done => progress.Report(done * reading), stop);
        var pictures = hasPictures && options.Pictures ? layout.Pages.SelectMany(page => page.Blocks).OfType<Picture>().ToList() : [];
        var tables = layout.Tables.ToList();
        var files = new List<Planned>();
        bool hasText = layout.Pages.Any(page => page.Blocks.Any(block => block is not Picture));
        if (kind == ExportKind.Tables)
        {
            string digits = new('0', tables.Count.ToString(System.Globalization.CultureInfo.InvariantCulture).Length);
            for (int i = 0; i < tables.Count; i++)
            {
                var table = tables[i];
                files.Add(new Planned(tables.Count == 1 || isAlone ? path : Beside(path, $" {(i + 1).ToString(digits, System.Globalization.CultureInfo.InvariantCulture)}{Ending(path, ".csv")}"), output => TableFile.Write(output, table)));
            }
        }
        else if (hasText || pictures.Count > 0)
        {
            if (kind == ExportKind.Word)
                files.Add(new Planned(path, output => WordFile.Write(output, view, layout, options.Pictures, done => progress?.Report(reading + (1 - reading) * done), stop)));
            else if (kind == ExportKind.Text)
                files.Add(new Planned(path, output => TextFile.Write(output, layout)));
            else
            {
                string folder = isAlone ? "" : Beside(path, " pictures");
                var names = new Dictionary<Picture, string>(ReferenceEqualityComparer.Instance);
                foreach (var picture in pictures)
                {
                    // Its kind is only known once it is drawn, and until then its name can't be.
                    stop.ThrowIfCancellationRequested();
                    var (data, isPhoto) = PictureOf(view, picture);
                    string name = $"picture {names.Count + 1}{(isPhoto ? ".jpg" : ".png")}";
                    progress?.Report(reading + (1 - reading) * (names.Count + 1) / pictures.Count);
                    names[picture] = System.IO.Path.GetFileName(folder) + "/" + name;
                    files.Add(new Planned(System.IO.Path.Combine(folder, name), output => output.Write(data)));
                }

                files.Insert(0, new Planned(path, output => MarkdownFile.Write(output, layout, picture => names.GetValueOrDefault(picture))));
            }
        }

        return new Plan(files, [.. layout.Pages.Where(page => page.IsPicture).Select(page => page.Page)], [.. layout.Pages.Where(page => page.IsEmpty).Select(page => page.Page)], tables.Count, pictures.Count);
    }

    private static string Ending(string path, string otherwise) => System.IO.Path.GetExtension(path) is { Length: > 1 } ending ? ending : otherwise;

    private static string Beside(string path, string end) => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path) ?? "", System.IO.Path.GetFileNameWithoutExtension(path) + end);

    /// <summary>About as sharp as paper needs. As a photo where that is much smaller.</summary>
    internal static (byte[] Data, bool IsPhoto) PictureOf(PdfView view, Picture picture)
    {
        const double dpi = 200;
        var image = view.DrawPart(picture.Page, picture.Area, dpi / 72, withText: picture.HasOwnText);
        var (data, _, isPhoto) = PictureWork.Page(image.Pixels, image.Width, image.Height);
        return isPhoto ? (data, true) : (Pictures.ToPng(image), false);
    }

    /// <summary>What somebody filled in belongs to the text, and PDFium does not count it as that.</summary>
    private static Func<int, IEnumerable<(RectD Area, string Text)>>? FieldsOf(PdfDocument document)
    {
        ILookup<int, (RectD Area, string Text)> fields;
        try
        {
            fields = document.GetFields().Where(field => !field.IsPassword).Select(field => (field.Page, field.Area, Text: field.Kind switch
            {
                FieldKind.CheckBox or FieldKind.Radio => field.IsOn ? "\u2612" : "\u2610",
                FieldKind.Text or FieldKind.List or FieldKind.Combo => field.Options.FirstOrDefault(option => option.Value == field.Value).Shown ?? field.Value,
                _ => ""
            })).Where(field => field.Text.Length > 0 && !field.Area.IsEmpty).ToLookup(field => field.Page, field => (field.Area, field.Text));
        }
        catch (PdfFormatException)
        {
            return null; // A damaged file can be read all the same.
        }

        return page => fields[page];
    }
}
