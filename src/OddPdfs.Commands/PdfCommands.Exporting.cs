using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Export;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Commands;

/// <summary>Making files for other programs of a PDF.</summary>
public static partial class PdfCommands
{
    private static readonly Option As = new("--as word|markdown|text|tables", "what to make. The ending of -o says it as well");
    private static readonly Option NoPictures = new("--no-pictures", "leave out photos and drawings"), KeepHeaders = new("--keep-headers", "keep what repeats at the top and bottom of pages");

    private static Command[] Exporting(Host host) =>
    [
        new("export FILE...", "Makes a Word file, Markdown, text, or tables of a PDF.", run => ExportFiles(run, host))
        {
            Options = [As, Work.Pages, NoPictures, KeepHeaders, .. Work.Makes],
            Examples = ["export report.pdf -o report.docx", "export prices.pdf --pages 2-4 -o prices.csv", "export *.pdf --as markdown -o texts"],
            Also = ["convert"],
        },
    ];

    private static ExportKind? ExportKindOf(string output) => Path.GetExtension(output).ToLowerInvariant() switch
    {
        ".docx" => ExportKind.Word,
        ".md" or ".markdown" => ExportKind.Markdown,
        ".txt" => ExportKind.Text,
        ".csv" => ExportKind.Tables,
        _ => null
    };

    private static Task ExportFiles(Run run, Host host)
    {
        var work = new Work(run, host);
        string output = work.OutputOption();
        var kind = run.Value("--as") switch { "word" => ExportKind.Word, "markdown" => ExportKind.Markdown, "text" => ExportKind.Text, "tables" => ExportKind.Tables, _ => ExportKindOf(output) }
            ?? throw new Mistake("What should it be? Add --as word, markdown, text, or tables.");
        // Such as report.doc, which would be a file that no program opens.
        if (ExportKindOf(output) is { } other && other != kind)
            throw new Mistake($"The ending of {output} is for something else. Use {ExportJob.EndingOf(kind)}, or leave out --as.");
        var options = new ExportOptions { Pictures = !run.Has(NoPictures), KeepHeaders = run.Has(KeepHeaders) };
        bool isMany = host.Files(run).Count > 1;
        work.Each(file =>
        {
            using var document = work.Open(file);
            Work.Need(document, Rights.Copy);
            var pages = Places.Pages(run, document.View.PageCount);
            string to = work.Target(output, file, isMany, name: (file == "-" ? "pipe" : Path.GetFileNameWithoutExtension(file)) + ExportJob.EndingOf(kind));
            var plan = ExportJob.Prepare(document, kind, pages, to, options, isMany ? null : new Shown(run, file), run.Stop);
            if (plan.Files.Count == 0)
                throw new IOException(kind == ExportKind.Tables ? "No table was found on these pages."
                    : plan.PicturePages.Count > 0 ? $"These pages are pictures and have no text. {Name} searchable makes text of them." : "There is nothing on these pages.");
            if (to == "-" && plan.Files.Count > 1)
                throw new Mistake($"{Work.Count(plan.Files.Count, "file")} can't go into the pipe. Add -o and a name.");
            if (!run.Has(Option.DryRun))
                foreach (var made in plan.Files)
                    Directory.CreateDirectory(to == "-" ? "." : Path.GetDirectoryName(made.Path)!);
            // The one that was asked for is named first, and the ones that belong to it after that.
            foreach (var made in plan.Files)
                if (kind == ExportKind.Markdown && made != plan.Files[0])
                    work.Save(DataOf(made), made.Path);
                else
                    work.Save(made.Write, pages.Count, made.Path);
            if (plan.PicturePages.Count > 0)
                run.Note($"{(plan.PicturePages.Count == 1 ? "Page" : "Pages")} {PageRanges.Write(plan.PicturePages)} of {file} {(plan.PicturePages.Count == 1 ? "is a picture" : "are pictures")}, so {(plan.PicturePages.Count == 1 ? "it has" : "they have")} no text. {Name} searchable makes text of {(plan.PicturePages.Count == 1 ? "it" : "them")}.");
        });
        return Task.CompletedTask;
    }

    /// <summary>A picture has no pages to count.</summary>
    private static byte[] DataOf(ExportJob.Planned file)
    {
        using var data = new MemoryStream();
        file.Write(data);
        return data.ToArray();
    }

    private sealed class Shown(Run run, string file) : IProgress<double>
    {
        public void Report(double value) => run.Progress((long)(value * 1000), 1000, file);
    }
}
