using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Export;

/// <param name="Y">Where it is on its page, from the top.</param>
/// <param name="Level">1 for the first level.</param>
public sealed record Heading(string Title, int Page, double Y, int Level);

/// <summary>The headings of a file, by how they look. They become its chapters.</summary>
public static class Headings
{
    public static IReadOnlyList<Heading> Find(PdfView view, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        var layout = DocumentLayout.Read(view, [.. Enumerable.Range(0, view.PageCount)], new ExportOptions { Pictures = false }, progress: progress is null ? null : progress.Report, stop: stop);
        var found = layout.Paragraphs.Where(paragraph => paragraph.Level > 0)
            .Select(paragraph => new Heading(string.Join(' ', paragraph.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), paragraph.Page, paragraph.Area.Top, paragraph.Level))
            .Where(heading => heading.Title.Length > 0).ToList();
        // The title of the whole file has the largest letters. If all others were inside of it, nobody would see them at first.
        if (found.Count > 1 && found[0].Level == 1 && found.Skip(1).All(heading => heading.Level > 1))
            for (int i = 1; i < found.Count; i++)
                found[i] = found[i] with { Level = found[i].Level - 1 };
        return found;
    }
}
