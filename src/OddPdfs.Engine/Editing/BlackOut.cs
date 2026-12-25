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
        double scale = PdfView.MostScale(shape, Dpi / 72, MostPixels);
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
        foreach (var key in edit.Trailer.Keys.Where(key => key is not ("Root" or "ID" or "Size")).ToList())
            edit.Trailer.Remove(key);
        var catalog = edit.Catalog;
        foreach (var key in catalog.Keys.Except(CatalogKeys).ToList())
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
            if (edit.Dict(page) is not { } dict || dict.Keys.All(PageKeys.Contains))
                continue;
            var changed = edit.ChangeDict(page);
            foreach (var key in dict.Keys.Except(PageKeys).ToList())
                changed.Remove(key);
        }

        ForgetWhatNobodySees(edit);

        new Cleaner(edit, removed, words).Clean();
    }

    /// <summary>What a file needs to be shown. Anything else can hold everything, so it goes.</summary>
    private static readonly HashSet<string> CatalogKeys = ["Type", "Version", "Pages", "Names", "Dests", "Outlines", "PageLabels", "AcroForm", "ViewerPreferences", "PageLayout", "PageMode", "Lang", "OCProperties"];
    private static readonly HashSet<string> PageKeys = ["Type", "Parent", "Resources", "MediaBox", "CropBox", "BleedBox", "TrimBox", "ArtBox", "Rotate", "Contents", "Group", "Annots", "UserUnit", "Trans", "Dur", "Tabs"];

    /// <summary>Hidden notes, attached files, and fields that are on no page: nobody could check what is in them.</summary>
    private static void ForgetWhatNobodySees(PdfFile.Edit edit)
    {
        const int hidden = 2, notShown = 32;
        var seen = new HashSet<int>();
        foreach (var page in Pages.List(edit.File))
        {
            if (edit.Array(edit.Dict(page)?.Get("Annots")) is not { Count: > 0 } notes)
                continue;
            var left = new PdfArray(notes.Where(note => edit.Dict(note) is { } dict && ((int)PdfValues.Number(edit.Get(dict.Get("F"))) & (hidden | notShown)) == 0
                && !(edit.Get(dict.Get("Subtype")) is PdfName { Value: "FileAttachment" or "RichMedia" or "Movie" or "Sound" or "Screen" or "3D" })));
            foreach (var note in left.OfType<PdfRef>())
                seen.Add(note.Number);
            if (left.Count < notes.Count)
                edit.ChangeDict(page)["Annots"] = left;
        }

        // Only the ends of the tree are places. What is above them goes when none is left below.
        Fields.ForgetPlaces(edit, node => !seen.Contains(node.Number) && edit.Array(edit.Dict(node)?.Get("Kids")) is not { Count: > 0 });
    }

    /// <summary>Goes through everything that is left, and takes out what was blacked out wherever it is written again.</summary>
    private sealed class Cleaner(PdfFile.Edit edit, IReadOnlyList<string> removed, IReadOnlySet<string> words)
    {
        private const string Black = "\u2588\u2588\u2588";
        private readonly List<System.Text.RegularExpressions.Regex> _texts = [.. removed.Select(Plain).Where(text => text.Length >= 2).Distinct().OrderByDescending(text => text.Length)
            // A short one can be a part of many other words.
            .Select(text => string.Join(@"\s+", text.Split(' ').Select(System.Text.RegularExpressions.Regex.Escape)))
            .Select(text => new System.Text.RegularExpressions.Regex(text.Length < 5 ? $@"(?<![\p{{L}}\p{{N}}]){text}(?![\p{{L}}\p{{N}}])" : text, System.Text.RegularExpressions.RegexOptions.IgnoreCase))];
        private readonly Dictionary<string, PdfArray?> _places = [];
        private readonly HashSet<int> _seen = [];
        private readonly Queue<(PdfRef Reference, bool IsDrawn)> _waiting = new();

        private static string Plain(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        private string Clean(string text)
        {
            foreach (var secret in _texts)
                text = secret.Replace(text, Black);
            return LettersAndDigits().Replace(text, word => words.Contains(word.Value) ? Black : word.Value);
        }

        private bool IsSecret(string text) => Clean(text) != text;

        public void Clean()
        {
            CleanPlaces();
            _waiting.Enqueue((edit.File.CatalogRef, false));
            _seen.Add(edit.File.CatalogRef.Number);
            while (_waiting.TryDequeue(out var next))
            {
                var value = edit.Get(next.Reference);
                var clean = Clean(value, next.IsDrawn);
                if (!ReferenceEquals(value, clean))
                    edit.Set(next.Reference, clean);
            }
        }

        /// <summary>Places in the document can have names. A link to one with a secret name says where it leads by itself.</summary>
        private void CleanPlaces()
        {
            var catalog = edit.Catalog;
            if (edit.Dict(catalog.Get("Dests")) is { } old && old.Keys.Where(IsSecret).ToList() is { Count: > 0 } named)
            {
                foreach (var name in named)
                    _places[name] = Pages.FindPlace(edit.File, name) as PdfArray;
                var left = edit.ChangeIn<PdfDict>(catalog, "Dests");
                foreach (var name in named)
                    left.Remove(name);
            }

            if (edit.Dict(catalog.Get("Names"))?.Get("Dests") is not { } tree)
                return;
            var all = new List<(PdfString Name, object? Place)>();
            var seen = new HashSet<int>();
            void Collect(object? node, int depth)
            {
                if (node is PdfRef { Number: var number } && !seen.Add(number) || edit.Dict(node) is not { } dict || depth > 32)
                    return;
                var names = edit.Array(dict.Get("Names")) ?? [];
                for (int i = 0; i + 1 < names.Count; i += 2)
                    if (edit.Get(names[i]) is PdfString name)
                        all.Add((name, names[i + 1]));
                foreach (var kid in edit.Array(dict.Get("Kids")) ?? [])
                    Collect(kid, depth + 1);
            }

            Collect(tree, 0);
            foreach (var (name, _) in all.Where(item => IsSecret(item.Name.ToString())))
                _places[name.ToString()] = Pages.FindPlace(edit.File, name.ToString()) as PdfArray;
            if (all.RemoveAll(item => _places.ContainsKey(item.Name.ToString())) > 0)
                edit.ChangeIn<PdfDict>(catalog, "Names")["Dests"] = new PdfDict { ["Names"] = new PdfArray(all.SelectMany(item => (object?[])[item.Name, item.Place])) };
        }

        /// <param name="isDrawn">It belongs to how something looks, where strings are not text.</param>
        /// <returns>The same one when nothing had to be changed.</returns>
        private object? Clean(object? value, bool isDrawn)
        {
            switch (value)
            {
                case PdfRef reference:
                    if (_seen.Add(reference.Number))
                        _waiting.Enqueue((reference, isDrawn));
                    return value;
                case PdfString text when !isDrawn:
                    string now = text.ToString(), clean = Clean(now);
                    return now == clean ? value : PdfString.Text(clean);
                case PdfArray array:
                    var items = array.Select(item => Clean(item, isDrawn)).ToList();
                    return items.Zip(array).All(pair => ReferenceEquals(pair.First, pair.Second)) ? value : new PdfArray(items);
                case PdfDict dict:
                    return Clean(dict, isDrawn);
                case PdfStream stream:
                    var about = Clean(stream.Dict, true);
                    return ReferenceEquals(about, stream.Dict) ? value : stream.With(about);
                default:
                    return value;
            }
        }

        private PdfDict Clean(PdfDict dict, bool isDrawn)
        {
            // Layers are named in what draws them.
            isDrawn &= !dict.IsName("Type", "OCG");
            var field = edit.Get(dict.Get("FT")) as PdfName;
            bool isField = field is not null || dict.ContainsKey("T") && dict.ContainsKey("Kids"), isWidget = dict.IsName("Subtype", "Widget"), isWritten = dict.IsName("Subtype", "FreeText");
            bool isPassword = ((long)PdfValues.Number(edit.Get(dict.Get("Ff"))) & 1 << 13) != 0;
            PdfDict? changed = null;
            void Set(string key, object? value)
            {
                changed ??= new PdfDict(dict);
                if (value is null)
                    changed.Remove(key);
                else
                    changed[key] = value;
            }

            foreach (var (key, value) in dict)
            {
                switch (key)
                {
                    case "Metadata" or "PieceInfo" or "AA" or "JS" or "EF" or "RF" or "AF" or "RV" or "RC" when !isDrawn || key is "Metadata" or "PieceInfo" or "AF":
                        Set(key, null);
                        continue;
                    // Text that stands on a page is for whoever looks at the pages. It is said where that is still the case.
                    case "V" when (isField || isWidget) && !isPassword && field?.Value != "Sig":
                    case "Contents" when isWritten:
                        continue;
                    // The signature is worthless after such a change, and names who signed.
                    case "V" when field?.Value == "Sig":
                        Set(key, null);
                        continue;
                    case "DA" or "DS" or "M" or "CreationDate" or "ModDate" or "ID" or "MK":
                        continue;
                    case "NM":
                        Set(key, null);
                        continue;
                    case "Dest" or "D" when edit.Get(value) is PdfString or PdfName && _places.TryGetValue(edit.Get(value) is PdfName name ? name.Value : edit.Text(value)!, out var place):
                        Set(key, place);
                        continue;
                    case "A" when edit.Dict(value) is { } action && (action.IsName("S", "JavaScript") || edit.Text(action.Get("URI")) is { } address && (IsSecret(address) || IsSecret(Uri.UnescapeDataString(address)))):
                        Set(key, null);
                        continue;
                    // Two fields with the same name would be one.
                    case "T" when (isField || isWidget) && edit.Text(value) is { } title && IsSecret(title):
                        Set(key, PdfString.Text("Field " + _seen.Count));
                        continue;
                }

                var clean = Clean(value, key != "Properties" && (isDrawn || key is "Resources" or "AP"));
                if (!ReferenceEquals(clean, value))
                    Set(key, clean);
            }

            return changed ?? dict;
        }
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
