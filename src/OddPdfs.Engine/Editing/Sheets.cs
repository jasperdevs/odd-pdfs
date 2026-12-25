using System.Text;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Editing;

public enum SheetPaper { LikeTheFile, A4, Letter }

/// <summary>How pages are put on sheets.</summary>
/// <param name="Per">How many pages go on each sheet: 2, 4, 6, 9, or 16. A booklet always has two.</param>
/// <param name="Booklet">Printed on both sides, turned at the short edge, and folded in the middle, the pages are in order.</param>
/// <param name="Frames">A thin line around each page.</param>
/// <param name="Pages">Only these, counted from 0, in this order. Null is all of them.</param>
public sealed record SheetOptions(int Per = 2, bool Booklet = false, SheetPaper Paper = SheetPaper.LikeTheFile, bool Frames = false, IReadOnlyList<int>? Pages = null);

/// <summary>Several pages on a sheet of paper, as a new document.</summary>
public static class Sheets
{
    public static readonly IReadOnlyList<int> Counts = [2, 4, 6, 9, 16];

    /// <summary>Between the pages and the edge, where many printers can't print, and between two pages.</summary>
    private const double Margin = 14, Gap = 10;

    private static string N(double value) => PdfWriter.Format(value);

    /// <summary>Makes the sheets. The document stays as it is. The new one has the same password when it is saved.</summary>
    public static PdfDocument Make(PdfDocument document, SheetOptions options, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        if (!options.Booklet && !Counts.Contains(options.Per))
            throw new ArgumentOutOfRangeException(nameof(options));
        // Before asking the view, because reading a broken file gives it another one.
        var from = document.Copy();
        var view = document.View;
        var wanted = options.Pages ?? [.. Enumerable.Range(0, view.PageCount)];
        if (wanted.Count == 0)
            throw new ArgumentException("Which pages?", nameof(options));
        var shapes = wanted.Distinct().ToDictionary(page => page, view.GetShape);
        var usual = shapes.Values.GroupBy(shape => (Math.Round(shape.Width), Math.Round(shape.Height))).MaxBy(group => group.Count())!.First();
        var (paperWidth, paperHeight) = options.Paper switch { SheetPaper.A4 => (595.28, 841.89), SheetPaper.Letter => (612d, 792d), _ => (usual.Width, usual.Height) };
        bool fromTheRight = from.Dict(from.Catalog.Get("ViewerPreferences"))?.IsName("Direction", "R2L") == true;
        var (width, height, places) = options.Booklet ? Halves(paperWidth, paperHeight, fromTheRight) : Grid(options.Per, paperWidth, paperHeight, usual, fromTheRight);
        var order = options.Booklet ? BookletOrder(wanted.Count) : [.. Enumerable.Range(0, wanted.Count).Select(place => (int?)place)];

        return PdfDocument.Create((edit, sheets) =>
        {
            var pictures = AsPictures(edit, from, shapes, done => progress?.Report(done * 0.9), stop);
            foreach (var sheet in order.Chunk(places.Count))
            {
                stop.ThrowIfCancellationRequested();
                var content = new StringBuilder();
                var names = new PdfDict();
                PdfDict? group = null;
                for (int i = 0; i < sheet.Length; i++)
                {
                    if (sheet[i] is not { } which)
                        continue;
                    int page = wanted[which];
                    var (shape, cell, picture) = (shapes[page], places[i], pictures[page]);
                    double scale = Math.Min(cell.Width / shape.Width, cell.Height / shape.Height), w = shape.Width * scale, h = shape.Height * scale;
                    double x = cell.Left + (cell.Width - w) / 2, y = height - cell.Bottom + (cell.Height - h) / 2;
                    names[$"Page{i}"] = picture.Reference;
                    group ??= picture.Group;
                    content.Append($"q {N(scale)} 0 0 {N(scale)} {N(x)} {N(y)} cm /Page{i} Do Q\n");
                    if (options.Frames)
                        content.Append($"q 0.6 G 0.5 w {N(x)} {N(y)} {N(w)} {N(h)} re S Q\n");
                }

                sheets.Add(AddSheet(edit, width, height, content.ToString(), new PdfDict { ["XObject"] = names }, group));
            }

            ForgetTheRest(edit);
            progress?.Report(1);
        }, lockedLike: document);
    }

    /// <summary>
    /// Which page is where in a booklet: left and right on the front of a sheet, left and right on its back, and so on.
    /// Null is an empty page. They are added at the end until every sheet has four.
    /// </summary>
    public static IReadOnlyList<int?> BookletOrder(int count)
    {
        int all = (count + 3) / 4 * 4;
        int? Page(int number) => number < count ? number : null;
        return [.. Enumerable.Range(0, all / 4).SelectMany(sheet => (int?[])[Page(all - 1 - sheet * 2), Page(sheet * 2), Page(sheet * 2 + 1), Page(all - 2 - sheet * 2)])];
    }

    /// <summary>The two halves of a sheet that lies. Their pages reach the fold, as the pages of a book do.</summary>
    private static (double Width, double Height, IReadOnlyList<RectD> Places) Halves(double paperWidth, double paperHeight, bool fromTheRight)
    {
        double width = Math.Max(paperWidth, paperHeight), height = Math.Min(paperWidth, paperHeight);
        RectD left = new(0, 0, width / 2, height), right = new(width / 2, 0, width, height);
        return (width, height, fromTheRight ? [right, left] : [left, right]);
    }

    /// <summary>Rows and columns in the order they are read. The paper stands or lies, whichever shows the pages larger.</summary>
    private static (double Width, double Height, IReadOnlyList<RectD> Places) Grid(int per, double paperWidth, double paperHeight, PageShape page, bool fromTheRight)
    {
        var best = (Scale: 0d, Width: paperWidth, Height: paperHeight, Columns: 1, Rows: per);
        foreach (var (width, height) in ((double, double)[])[(paperWidth, paperHeight), (paperHeight, paperWidth)])
        {
            for (int columns = 1; columns <= per; columns++)
            {
                // Sixteen pages in a row would only fit pages that nobody has.
                if (per % columns != 0 || Math.Max(columns, per / columns) > Math.Min(columns, per / columns) * 2)
                    continue;
                var cell = Cell(width, height, columns, per / columns);
                double scale = Math.Min(cell.Width / page.Width, cell.Height / page.Height);
                if (scale > best.Scale * 1.001)
                    best = (scale, width, height, columns, per / columns);
            }
        }

        var size = Cell(best.Width, best.Height, best.Columns, best.Rows);
        double margin = MarginOf(best.Width, best.Height), gap = margin * Gap / Margin;
        return (best.Width, best.Height, [.. Enumerable.Range(0, per).Select(i =>
        {
            int column = fromTheRight ? best.Columns - 1 - i % best.Columns : i % best.Columns, row = i / best.Columns;
            double x = margin + column * (size.Width + gap), y = margin + row * (size.Height + gap);
            return new RectD(x, y, x + size.Width, y + size.Height);
        })]);
    }

    /// <summary>Less on small paper, or nothing would be left for the pages.</summary>
    private static double MarginOf(double width, double height) => Math.Min(Margin, Math.Min(width, height) * 0.03);

    private static (double Width, double Height) Cell(double width, double height, int columns, int rows)
    {
        double margin = MarginOf(width, height), gap = margin * Gap / Margin;
        return ((width - margin * 2 - gap * (columns - 1)) / columns, (height - margin * 2 - gap * (rows - 1)) / rows);
    }

    // For everything that shows pages on other pages

    internal static PdfRef AddSheet(PdfFile.Edit edit, double width, double height, string content, PdfDict resources, PdfDict? group)
    {
        var sheet = Pages.AddBlank(edit, width, height);
        var dict = edit.ChangeDict(sheet);
        dict["Resources"] = resources;
        dict["Contents"] = edit.Add(PdfStream.Packed(Encoding.Latin1.GetBytes(content)));
        if (group is not null)
            dict["Group"] = group;
        return sheet;
    }

    /// <summary>
    /// Brings pages of another file along as pictures made of letters and lines, each upright and as large as it is shown,
    /// with its lower left corner at 0, 0. What is seen on them is in it: notes, and what is filled in.
    /// </summary>
    /// <param name="from">Has to stay open until the new file is written.</param>
    internal static Dictionary<int, (PdfRef Reference, PdfDict? Group)> AsPictures(PdfFile.Edit edit, PdfFile from, IReadOnlyDictionary<int, PageShape> shapes, Action<double>? progress, CancellationToken stop)
    {
        var made = new Dictionary<int, (PdfRef, PdfDict?)>();
        var wanted = shapes.Keys.Order().ToList();
        var pages = Pages.Import(edit, from, wanted, staysOpen: true);
        // The pictures of its fields may be older than what is written in them.
        if (from.Resolve(from.Dict(from.Catalog.Get("AcroForm"))?.Get("NeedAppearances")) is true && edit.Dict(edit.Catalog.Get("AcroForm")) is not null)
            edit.ChangeIn<PdfDict>(edit.Catalog, "AcroForm")["NeedAppearances"] = true;
        for (int i = 0; i < wanted.Count; i++)
        {
            stop.ThrowIfCancellationRequested();
            if (edit.Array(edit.Dict(pages[i])!.Get("Annots")) is { Count: > 0 })
                Notes.Flatten(edit, pages[i], isAll: true);
            made[wanted[i]] = AsPicture(edit, pages[i], shapes[wanted[i]]);
            progress?.Invoke((i + 1d) / wanted.Count);
        }

        // Notes and links still lead to them.
        foreach (var page in pages)
            edit.Set(page, null);
        return made;
    }

    private static (PdfRef Reference, PdfDict? Group) AsPicture(PdfFile.Edit edit, PdfRef page, PageShape shape)
    {
        var dict = edit.Dict(page)!;
        var parts = (edit.Get(dict.Get("Contents")) switch { PdfArray many => many, PdfStream one => PdfArray.Of(one), _ => [] }).Select(edit.Get).OfType<PdfStream>().ToList();
        var (w, h) = shape.Rotation % 180 == 0 ? (shape.Width, shape.Height) : (shape.Height, shape.Width);
        double left = shape.BoxLeft, bottom = shape.BoxBottom;
        var about = new PdfDict();
        PdfStream content;
        if (parts.Count == 1)
        {
            // As it is, still packed.
            foreach (var key in (string[])["Filter", "DecodeParms"])
                if (parts[0].Dict.Get(key) is { } value)
                    about[key] = PdfValues.Clone(value);
            content = parts[0].With(about);
        }
        else
        {
            using var all = new MemoryStream();
            foreach (var part in parts)
            {
                all.Write(edit.Unpack(part));
                all.WriteByte((byte)'\n');
            }

            content = PdfStream.Packed(all.ToArray(), about);
        }

        about["Type"] = new PdfName("XObject");
        about["Subtype"] = new PdfName("Form");
        // What is cut off stays cut off.
        about["BBox"] = PdfArray.Numbers(left, bottom, left + w, bottom + h);
        about["Matrix"] = shape.Rotation switch
        {
            90 => PdfArray.Numbers(0, -1, 1, 0, -bottom, shape.Height + left),
            180 => PdfArray.Numbers(-1, 0, 0, -1, shape.Width + left, shape.Height + bottom),
            270 => PdfArray.Numbers(0, 1, -1, 0, shape.Width + bottom, -left),
            _ => PdfArray.Numbers(1, 0, 0, 1, -left, -bottom)
        };
        about["Resources"] = dict.Get("Resources") ?? new PdfDict();
        // How colors mix with what is under them is said for a whole page, so the sheet gets that.
        return (edit.Add(content), (PdfDict?)PdfValues.Clone(edit.Dict(dict.Get("Group"))));
    }

    /// <summary>Forms, bookmarks, and attachments came along with the pages, but there is no place for them any more.</summary>
    internal static void ForgetTheRest(PdfFile.Edit edit)
    {
        foreach (var key in (string[])["AcroForm", "Outlines", "Names"])
            edit.Catalog.Remove(key);
    }
}
