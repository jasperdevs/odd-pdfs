using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>
/// Takes parts of a page out for good. The page becomes a picture in which they are black, with the text that is left
/// behind it, for searching. Nothing of the old page is kept, so there is nothing that could be forgotten in it.
/// </summary>
public static partial class BlackOut
{
    /// <summary>How sharp such a page is. Good printers and scanners work with this.</summary>
    public const double Dpi = 300;
    private const double MostPixels = 40e6;

    /// <param name="view">Shows the file as it is before this edit.</param>
    /// <param name="areas">On the page as it is shown.</param>
    public static void Page(PdfFile.Edit edit, PdfView view, int index, PdfRef page, IReadOnlyList<RectD> areas)
    {
        var shape = view.GetShape(index);
        double scale = Math.Min(Dpi / 72, Math.Sqrt(MostPixels / Math.Max(1, shape.Width * shape.Height)));
        var image = view.DrawPage(index, scale);
        foreach (var area in areas)
        {
            int left = Math.Clamp((int)Math.Floor(area.Left * scale) - 1, 0, image.Width), right = Math.Clamp((int)Math.Ceiling(area.Right * scale) + 1, 0, image.Width);
            for (int y = Math.Clamp((int)Math.Floor(area.Top * scale) - 1, 0, image.Height); y < Math.Clamp((int)Math.Ceiling(area.Bottom * scale) + 1, 0, image.Height); y++)
                for (int x = left; x < right; x++)
                    image.Pixels.AsSpan((y * image.Width + x) * 4, 3).Clear();
        }

        var words = view.GetText(index).Words().Where(word => !IsCovered(word.Area, areas)).ToList();
        var links = view.GetLinks(index).Where(link => link.Page >= 0 && !areas.Any(area => area.Touches(link.Area))).ToList();

        Fields.Forget(edit, new HashSet<int> { page.Number });
        var flat = new PageShape(shape.Width, shape.Height, 0, 0, 0);
        string N(double value) => PdfWriter.Format(value);
        var dict = new PdfDict
        {
            ["Type"] = new PdfName("Page"),
            ["Parent"] = edit.Dict(page)!.Get("Parent"),
            ["MediaBox"] = PdfArray.Numbers(0, 0, shape.Width, shape.Height),
            ["Rotate"] = 0L,
            ["Resources"] = new PdfDict { ["XObject"] = new PdfDict { ["Page"] = edit.Add(Pack(image)) } },
            ["Contents"] = edit.Add(new PdfStream([], System.Text.Encoding.ASCII.GetBytes($"q {N(shape.Width)} 0 0 {N(shape.Height)} 0 0 cm /Page Do Q")))
        };
        var pages = Pages.List(edit.File);
        if (links.Count > 0)
            dict["Annots"] = new PdfArray(links.Where(link => link.Page < pages.Count).Select(link =>
            {
                var area = flat.ToFile(link.Area);
                return (object?)edit.Add(new PdfDict
                {
                    ["Type"] = new PdfName("Annot"),
                    ["Subtype"] = new PdfName("Link"),
                    ["Rect"] = PdfArray.Numbers(area.Left, area.Top, area.Right, area.Bottom),
                    ["Border"] = PdfArray.Of(0L, 0L, 0L),
                    ["Dest"] = PdfArray.Of(pages[link.Page], new PdfName("Fit"))
                });
            }));
        edit.Set(page, dict);
        PageContent.AppendWords(edit, page, flat, words);
    }

    /// <summary>A word goes when one of its letters does. The line above, whose letters only just reach into the area, stays.</summary>
    internal static bool IsCovered(RectD word, IReadOnlyList<RectD> areas) =>
        areas.Any(area => area.Touches(word) && area.Intersect(word) is var shared && (shared.Height > word.Height * 0.2 || shared.Height > area.Height * 0.5));

    [System.Text.RegularExpressions.GeneratedRegex(@"[\p{L}\p{M}\p{N}]+")]
    private static partial System.Text.RegularExpressions.Regex LettersAndDigits();

    /// <summary>The words in a text, without what is between them.</summary>
    internal static IEnumerable<string> Split(string text) => LettersAndDigits().Matches(text).Select(word => word.Value);

    /// <summary>
    /// What a file says about itself in other places can repeat what was blacked out: its title and keywords, bookmarks,
    /// attachments, the description for screen readers, scripts, and what the program that made it left behind.
    /// </summary>
    /// <param name="removed">The texts that were blacked out.</param>
    /// <param name="words">The words that can't be read anywhere any more.</param>
    public static void Everywhere(PdfFile.Edit edit, IReadOnlyList<string> removed, IReadOnlySet<string> words)
    {
        edit.Trailer.Remove("Info");
        var catalog = edit.Catalog;
        foreach (var key in (string[])["Metadata", "StructTreeRoot", "MarkInfo", "PieceInfo", "OpenAction", "AA", "Threads", "SpiderInfo", "Collection", "AF", "Perms", "Legal", "DSS"])
            catalog.Remove(key);
        if (catalog.ContainsKey("Names"))
        {
            var names = edit.ChangeIn<PdfDict>(catalog, "Names");
            foreach (var key in names.Keys.Where(key => key != "Dests").ToList())
                names.Remove(key);
        }

        if (edit.Dict(catalog.Get("AcroForm"))?.ContainsKey("XFA") == true)
            edit.ChangeIn<PdfDict>(catalog, "AcroForm").Remove("XFA");
        foreach (var page in Pages.List(edit.File))
        {
            string[] about = ["Metadata", "PieceInfo", "Thumb", "AA", "B", "StructParents", "AF", "SeparationInfo"];
            if (edit.Dict(page) is not { } dict || !about.Any(dict.ContainsKey))
                continue;
            var changed = edit.ChangeDict(page);
            foreach (var key in about)
                changed.Remove(key);
        }

        // Bookmarks are often the headings of the pages.
        var texts = removed.Select(text => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).Where(text => text.Length >= 2).Distinct().ToList();
        var seen = new HashSet<int>();
        void Look(object? item, int depth)
        {
            for (; item is PdfRef reference && depth < 32 && seen.Add(reference.Number); item = edit.Dict(reference)?.Get("Next"))
            {
                if (edit.Dict(reference) is not { } dict)
                    return;
                string title = edit.Get(dict.Get("Title"))?.ToString() ?? "", plain = string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
                string left = texts.Aggregate(plain, (now, text) => now.Replace(text, "\u2588\u2588\u2588", StringComparison.CurrentCultureIgnoreCase));
                left = LettersAndDigits().Replace(left, word => words.Contains(word.Value) ? "\u2588\u2588\u2588" : word.Value);
                if (left != plain)
                    edit.ChangeDict(reference)["Title"] = PdfString.Text(left);
                Look(dict.Get("First"), depth + 1);
            }
        }

        Look(edit.Dict(catalog.Get("Outlines"))?.Get("First"), 0);
    }

    /// <summary>Text and drawings without losing anything, photos as a JPEG, whichever is right for this page.</summary>
    internal static PdfStream Pack(PageImage image)
    {
        var rgb = Pictures.Rgb(image);
        bool gray = true;
        for (int i = 0; i < rgb.Length && gray; i += 3)
            gray = rgb[i] == rgb[i + 1] && rgb[i] == rgb[i + 2];
        byte[] pixels = rgb;
        if (gray)
        {
            pixels = new byte[rgb.Length / 3];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = rgb[i * 3];
        }

        var exact = Pictures.Pack(pixels, image.Width, image.Height, gray ? 1 : 3, Pictures.About(image.Width, image.Height, gray ? "DeviceGray" : "DeviceRGB"));
        if (exact.Length < 400_000)
            return exact;
        var jpeg = Pictures.ToJpeg(rgb, image.Width, image.Height, 3, 88);
        if (jpeg.Length > exact.Length * 0.7)
            return exact;
        var dict = Pictures.About(image.Width, image.Height, "DeviceRGB");
        dict["Filter"] = new PdfName("DCTDecode");
        return new PdfStream(dict, jpeg);
    }
}
