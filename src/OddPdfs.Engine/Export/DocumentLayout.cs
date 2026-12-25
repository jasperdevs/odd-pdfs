using System.Text.RegularExpressions;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Export;

/// <summary>Several pages together. Only there it shows what is a heading, and what is only repeated at the top of each page.</summary>
internal sealed partial class DocumentLayout
{
    public required IReadOnlyList<PageLayout> Pages { get; init; }

    /// <summary>What most of the text looks like.</summary>
    public required double BodySize { get; init; }
    public required string BodyFont { get; init; }
    public IEnumerable<Paragraph> Paragraphs => Pages.SelectMany(page => page.Blocks).OfType<Paragraph>();
    public IEnumerable<Table> Tables => Pages.SelectMany(page => page.Blocks).OfType<Table>();

    /// <param name="fields">What is written in the fields of a page, if anybody knows.</param>
    /// <param name="joins">Whether a paragraph or table that goes on at the next page becomes one.</param>
    public static DocumentLayout Read(PdfView view, IReadOnlyList<int> pages, ExportOptions options, Func<int, IEnumerable<(RectD Area, string Text)>>? fields = null, bool joins = false, Action<double>? progress = null, CancellationToken stop = default)
    {
        var parts = new List<PageParts>();
        foreach (int page in pages)
        {
            stop.ThrowIfCancellationRequested();
            parts.Add(PageReader.Read(view, page, fields?.Invoke(page)));
            progress?.Invoke(parts.Count / (double)pages.Count);
        }

        if (!options.KeepHeaders)
        {
            // One page alone doesn't say what repeats, so its neighbors are asked too.
            const int enough = 8;
            var others = new List<PageParts>();
            for (int step = 1; pages.Distinct().Count() + others.Count < Math.Min(enough, view.PageCount) && step < view.PageCount; step++)
                foreach (int page in (int[])[pages[0] - step, pages[0] + step])
                    if (page >= 0 && page < view.PageCount && !pages.Contains(page) && pages.Distinct().Count() + others.Count < enough)
                    {
                        stop.ThrowIfCancellationRequested();
                        try
                        {
                            others.Add(PageReader.Read(view, page));
                        }
                        catch (Format.PdfFormatException)
                        {
                            // Nobody asked for this page, so it does no harm that it can't be read.
                        }
                    }

            WithoutRepeated(parts, others);
        }

        var layouts = parts.Select(part =>
        {
            stop.ThrowIfCancellationRequested();
            return PageLayout.Of(part, options.Pictures);
        }).ToList();
        var (size, font) = Body(layouts);
        layouts = WithHeadings(layouts, size, TitlesOf(view.GetOutline()));
        if (joins)
            layouts = Joined(layouts);
        return new DocumentLayout { Pages = layouts, BodySize = size, BodyFont = font };
    }

    // What repeats

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"^(?:https?|file)://\S+\s+\d+\s?/\s?\d+$")]
    private static partial Regex PrintedBelow();

    [GeneratedRegex(@"^\d{1,4}[/.-]\d{1,2}[/.-]\d{2,4},? \d{1,2}[:.]\d\d")]
    private static partial Regex PrintedAbove();

    [GeneratedRegex(@"^[ivxlc]+$")]
    private static partial Regex Roman();

    /// <summary>Takes away the headers, footers, and page numbers: the same words at the same place on several pages.</summary>
    private static void WithoutRepeated(List<PageParts> pages, List<PageParts> others)
    {
        var seen = new Dictionary<(string Text, int Place), HashSet<int>>();
        var edges = pages.Concat(others).DistinctBy(page => page.Page).Select(page => (page.Page, Lines: Edges(page))).ToList();
        foreach (var (page, lines) in edges)
            foreach (var line in lines)
                for (int near = -1; near <= 1; near++)
                {
                    var key = (Key(line), (int)Math.Round(line.Baseline / 4) + near);
                    if (!seen.TryGetValue(key, out var on))
                        seen[key] = on = [];
                    on.Add(page);
                }

        // Left and right pages can have two different ones, and each chapter its own.
        int needed = edges.Count <= 2 ? 2 : Math.Min(3, edges.Count);
        foreach (var page in pages)
        {
            // What a browser prints around a page is known by its look, also when there is only one page.
            var around = Edges(page);
            if (around.Find(line => PrintedBelow().IsMatch(line.Text)) is { } below)
            {
                page.Pieces.RemoveAll(below.Pieces.Contains);
                if (around.Find(line => PrintedAbove().IsMatch(line.Text)) is { } above)
                    page.Pieces.RemoveAll(above.Pieces.Contains);
            }

            foreach (var line in around)
                if (seen[(Key(line), (int)Math.Round(line.Baseline / 4))].Count >= needed)
                    page.Pieces.RemoveAll(line.Pieces.Contains);
        }
    }

    private static string Key(Line line)
    {
        string text = Digits().Replace(line.Text.ToLowerInvariant(), "#");
        return Roman().IsMatch(text) ? "#" : text;
    }

    /// <summary>The first and last lines, as long as there is empty paper between them and the text.</summary>
    private static List<Line> Edges(PageParts page)
    {
        var found = new List<Line>();
        var lines = Line.Of(page.Pieces);
        for (int side = 0; side < 2; side++)
        {
            var ordered = side == 0 ? lines : [.. lines.AsEnumerable().Reverse()];
            for (int count = Math.Min(3, ordered.Count - 1); count > 0; count--)
            {
                var (last, next) = (ordered[count - 1], ordered[count]);
                double gap = side == 0 ? next.Area.Top - last.Area.Bottom : last.Area.Top - next.Area.Bottom;
                bool isOutside = side == 0 ? last.Area.Bottom < page.Height * 0.14 : last.Area.Top > page.Height * 0.86;
                if (!isOutside || gap < Math.Max(last.Size, next.Size) * 0.8)
                    continue;
                found.AddRange(ordered.Take(count));
                break;
            }

            // A page with nothing but its number.
            if (ordered.Count == 1 && side == 0 && Key(ordered[0]) is { Length: <= 12 } number && number.Contains('#') && (ordered[0].Area.Bottom < page.Height * 0.14 || ordered[0].Area.Top > page.Height * 0.86))
                found.Add(ordered[0]);
        }

        return [.. found.Distinct()];
    }

    // Headings

    private static (double Size, string Font) Body(List<PageLayout> pages)
    {
        var sizes = new Dictionary<double, int>();
        var fonts = new Dictionary<string, int>();
        void Count(Paragraph paragraph, int weight)
        {
            foreach (var run in paragraph.Runs)
            {
                sizes[run.Size] = sizes.GetValueOrDefault(run.Size) + run.Text.Length * weight;
                fonts[run.Font] = fonts.GetValueOrDefault(run.Font) + run.Text.Length * weight;
            }
        }

        foreach (var block in pages.SelectMany(page => page.Blocks))
            if (block is Paragraph paragraph)
                Count(paragraph, 3);
            else if (block is Table table)
                foreach (var inside in table.Rows.SelectMany(row => row.Cells).SelectMany(cell => cell.Paragraphs))
                    Count(inside, 1);
        return (sizes.Count == 0 ? 11 : sizes.MaxBy(size => size.Value).Key, fonts.Count == 0 ? "" : fonts.MaxBy(font => font.Value).Key);
    }

    private static Dictionary<(int Page, string Title), int> TitlesOf(IReadOnlyList<OutlineItem> outline)
    {
        var titles = new Dictionary<(int, string), int>();
        void Look(IReadOnlyList<OutlineItem> items, int level)
        {
            foreach (var item in items)
            {
                titles.TryAdd((item.Page, Plain(item.Title)), Math.Min(3, level));
                Look(item.Children, level + 1);
            }
        }

        Look(outline, 1);
        return titles;
    }

    private static bool IsBold(Paragraph paragraph) => paragraph.Runs.All(run => run.IsBold || !run.Text.Any(char.IsLetterOrDigit));

    private static string Plain(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static List<PageLayout> WithHeadings(List<PageLayout> pages, double body, Dictionary<(int Page, string Title), int> titles)
    {
        var found = new Dictionary<Paragraph, bool>(ReferenceEqualityComparer.Instance);
        foreach (var page in pages)
            for (int i = 0; i < page.Blocks.Count; i++)
            {
                if (page.Blocks[i] is not Paragraph paragraph || paragraph.Lines > 3 || paragraph.Runs.Count == 0)
                    continue;
                string text = paragraph.Text;
                double size = paragraph.Size;
                if (text.Length > 160 || text.Count(char.IsLetter) < 2 || paragraph.HasDots || text.Contains('\t') || paragraph.Runs.All(run => run.Address is not null))
                    continue;
                bool isLarge = size >= body * 1.15 && size >= body + 1.5;
                bool isStrong = !isLarge && size >= body * 0.95 && paragraph.Lines == 1 && text.Length <= 90 && !".,;:!?".Contains(text[^1]) && IsBold(paragraph)
                    && i + 1 < page.Blocks.Count && !(page.Blocks[i + 1] is Paragraph { Mark: null } next && IsBold(next));
                if (isLarge || isStrong || titles.ContainsKey((page.Page, Plain(text))))
                    found[paragraph] = isLarge;
            }

        // The largest letters are the first level, whatever their size is.
        var steps = new List<double>();
        foreach (double size in found.Keys.Select(heading => Math.Max(heading.Size, body)).Distinct().OrderDescending())
            if (steps.Count == 0 || size < steps[^1] * 0.95)
                steps.Add(size);
        return [.. pages.Select(page => With(page, [.. page.Blocks.Select(block =>
        {
            if (block is not Paragraph paragraph || !found.ContainsKey(paragraph))
                return block;
            int level = titles.TryGetValue((page.Page, Plain(paragraph.Text)), out int said) ? said : Math.Clamp(steps.FindIndex(step => Math.Max(paragraph.Size, body) >= step * 0.95) + 1, 1, 3);
            // The number of a chapter is a part of its name.
            var runs = paragraph.Mark is { Kind: not ListKind.Bullet } mark ? [paragraph.Runs[0] with { Text = ListMarks.Write(mark) + " " + paragraph.Runs[0].Text }, .. paragraph.Runs.Skip(1)] : paragraph.Runs;
            return paragraph with { Level = level, Mark = null, Runs = runs, Indent = 0, FirstLine = 0, Side = paragraph.Side == TextSide.Both ? TextSide.Start : paragraph.Side };
        })]))];
    }

    private static PageLayout With(PageLayout page, IReadOnlyList<Block> blocks, bool goesOn = false) => new() { Page = page.Page, Width = page.Width, Height = page.Height, IsPicture = page.IsPicture, IsEmpty = page.IsEmpty, GoesOn = goesOn || page.GoesOn, Blocks = blocks };

    // What goes on at another place

    /// <summary>Puts blocks behind others. A sentence that goes on in the next column stays one.</summary>
    public static void Add(List<Block> blocks, List<Block> more)
    {
        if (blocks.Count > 0 && more.Count > 0 && Join(blocks[^1], more[0]) is { } joined)
        {
            blocks[^1] = joined;
            blocks.AddRange(more.Skip(1));
        }
        else
            blocks.AddRange(more);
    }

    private static List<PageLayout> Joined(List<PageLayout> pages)
    {
        var made = new List<PageLayout>();
        foreach (var page in pages)
        {
            // A long table can have taken all that was on the pages in between.
            int last = made.FindLastIndex(other => other.Blocks.Count > 0);
            if (last >= 0 && page.Blocks.Count > 0 && made[last].Blocks[^1] is var above && above.Page == page.Page - 1 && Join(above, page.Blocks[0]) is { } joined)
            {
                made[last] = With(made[last], [.. made[last].Blocks.SkipLast(1), joined]);
                made.Add(With(page, [.. page.Blocks.Skip(1)], goesOn: true));
            }
            else
                made.Add(page);
        }

        return made;
    }

    private static Block? Join(Block above, Block below)
    {
        if (above is Paragraph { Level: 0, HasDots: false } first && below is Paragraph { Level: 0, Mark: null, HasDots: false } next && first.Runs.Count > 0 && next.Runs.Count > 0)
        {
            string text = first.Text.TrimEnd();
            char last = text.Length > 0 ? text[^1] : '.', begin = next.Runs[0].Text.TrimStart() is { Length: > 0 } start ? start[0] : '.';
            bool isOpen = !".!?:;\u2026\u3002".Contains(last) && (char.IsLower(begin) || last is ',' or '-' or '\u00AD' || first.Lines > 1 && next.Lines > 1 && char.IsLetterOrDigit(begin) && char.IsLetter(last) && TextRepair.IsFromTheRight(begin));
            if (!isOpen || first.Size != next.Size || first.IsRightToLeft != next.IsRightToLeft || first.Lines < 2 && next.Lines < 2 || first.Side == TextSide.Center || next.Side == TextSide.Center || text.Contains('\t'))
                return null;
            var runs = first.Runs.ToList();
            Export.Paragraphs.Append(runs, next.Runs, null);
            return first with { Page = next.Page, Runs = runs, Lines = first.Lines + next.Lines, Pitch = Math.Max(first.Pitch, next.Pitch), Side = first.Side == TextSide.Both || next.Side == TextSide.Both ? TextSide.Both : first.Side };
        }

        if (above is Table table && below is Table more && table.Page != more.Page && table.Widths.Count == more.Widths.Count && table.HasLines == more.HasLines && Math.Abs(table.Area.Left - more.Area.Left) < 4
            && table.Widths.Zip(more.Widths).All(pair => Math.Abs(pair.First - pair.Second) < (table.HasLines ? 4 : 30)))
        {
            // Its first row is often written again at the top of the next page.
            bool isRepeated = table.Rows[0].Cells.Zip(more.Rows[0].Cells).All(pair => pair.First.Text == pair.Second.Text);
            return table with { Page = more.Page, Rows = [.. isRepeated ? [table.Rows[0] with { IsHeader = true }, .. table.Rows.Skip(1)] : table.Rows, .. more.Rows.Skip(isRepeated ? 1 : 0).Select(row => row with { IsHeader = false })] };
        }

        return null;
    }
}
