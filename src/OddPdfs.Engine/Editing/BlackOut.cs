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

        var text = view.GetText(index);
        var words = text.WordPlaces().Where(word => !IsCovered(text, word, areas)).Select(word => (text.Text.Substring(word.Start, word.Length), word.Area)).ToList();
        var links = view.GetLinks(index).Where(link => (link.Page >= 0 || link.Address is not null) && !areas.Any(area => area.Touches(link.Area))).ToList();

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
                var made = new PdfDict
                {
                    ["Type"] = new PdfName("Annot"),
                    ["Subtype"] = new PdfName("Link"),
                    ["Rect"] = PdfArray.Numbers(area.Left, area.Top, area.Right, area.Bottom),
                    ["Border"] = PdfArray.Of(0L, 0L, 0L)
                };
                // An address that tells too much is taken out later, like everywhere in the file.
                if (link.Page >= 0)
                    made["Dest"] = PdfArray.Of(pages[link.Page], new PdfName("Fit"));
                else
                    made["A"] = new PdfDict { ["S"] = new PdfName("URI"), ["URI"] = PdfString.Text(link.Address!) };
                return (object?)edit.Add(made);
            }));
        edit.Set(page, dict);
        PageContent.AppendWords(edit, page, flat, words);
    }

    /// <summary>A word goes when one of its letters does. The line above, whose letters only just reach into the area, stays.</summary>
    internal static bool IsCovered(PageText text, (int Start, int Length, RectD Area) word, IReadOnlyList<RectD> areas)
    {
        static bool Most(double shared, double one, double other) => shared > one * 0.2 || shared > other * 0.5;
        foreach (var area in areas)
        {
            if (!area.Touches(word.Area))
                continue;
            if (Most(area.Intersect(word.Area).Height, word.Area.Height, area.Height))
                return true;
            // Text can go up the page or across it, where the height of the word says nothing.
            for (int i = word.Start; i < word.Start + word.Length; i++)
                if (area.Touches(text.Areas[i]) && area.Intersect(text.Areas[i]) is var shared && Most(shared.Height, text.Areas[i].Height, area.Height) && Most(shared.Width, text.Areas[i].Width, area.Width))
                    return true;
        }

        return false;
    }

    /// <summary>
    /// What a file says about itself in other places can repeat what was blacked out: its title and keywords, bookmarks,
    /// attachments, the description for screen readers, scripts, and what the program that made it left behind.
    /// </summary>
    internal static void Everywhere(PdfFile.Edit edit, Secrets secrets)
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
        // This one is only for making new text in fields. A picture in it belongs to nothing that is shown.
        if (edit.Dict(edit.Dict(catalog.Get("AcroForm"))?.Get("DR")) is { } fonts && fonts.Keys.Any(key => key is not ("Font" or "Encoding")))
            edit.ChangeIn<PdfDict>(catalog, "AcroForm")["DR"] = new PdfDict { ["Font"] = PdfValues.Clone(fonts.Get("Font")), ["Encoding"] = PdfValues.Clone(fonts.Get("Encoding")) };
        foreach (var page in Pages.List(edit.File))
        {
            if (edit.Dict(page) is not { } dict || dict.Keys.All(PageKeys.Contains))
                continue;
            var changed = edit.ChangeDict(page);
            foreach (var key in dict.Keys.Except(PageKeys).ToList())
                changed.Remove(key);
        }

        ForgetWhatNobodySees(edit);
        // Other pages can still hold the pictures of one that was blacked out.
        Unused.Forget(edit, Pages.List(edit.File), isStrict: true);
        new Cleaner(edit, secrets).Clean();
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
    private sealed class Cleaner(PdfFile.Edit edit, Secrets secrets)
    {
        private readonly Dictionary<string, PdfArray?> _places = [];
        private readonly Dictionary<string, string> _states = [];
        private readonly HashSet<int> _seen = [];
        private readonly Queue<(PdfRef Reference, bool IsDrawn)> _waiting = new();

        private string Clean(string text) => secrets.Clean(text);
        private bool IsSecret(string text) => secrets.IsIn(text);

        public void Clean()
        {
            CleanPlaces();
            foreach (var page in Pages.List(edit.File))
                CleanContent(page);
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

        /// <summary>What a page draws can have words beside it that say what it is, for screen readers.</summary>
        private void CleanContent(PdfRef page)
        {
            if (edit.Dict(page) is not { } dict)
                return;
            // One may begin in one part and end in the next.
            using var all = new MemoryStream();
            foreach (var part in (edit.Get(dict.Get("Contents")) switch { PdfArray many => many, PdfStream one => PdfArray.Of(one), _ => [] }).Select(edit.Get).OfType<PdfStream>())
            {
                all.Write(edit.Unpack(part));
                all.WriteByte((byte)'\n');
            }

            if (CleanMarks(all.ToArray()) is { } clean)
                edit.ChangeDict(page)["Contents"] = edit.Add(PdfStream.Packed(clean));
        }

        /// <returns>Null when nothing had to be changed.</returns>
        private byte[]? CleanMarks(byte[] content)
        {
            if (content.AsSpan().IndexOf("BDC"u8) < 0 && content.AsSpan().IndexOf("DP"u8) < 0)
                return null;
            var lexer = new Lexer(content);
            using var clean = new MemoryStream();
            int done = 0;
            (object? Value, long From, long To) last = default;
            while (true)
            {
                lexer.SkipSpace();
                long from = lexer.Position;
                object? item;
                try
                {
                    item = lexer.Read(false);
                }
                catch (PdfFormatException)
                {
                    break;
                }

                if (ReferenceEquals(item, Lexer.EndOfFile))
                    break;
                if (item is Lexer.Keyword { Text: "ID" })
                    PageContent.SkipInlinePicture(lexer);
                else if (item is Lexer.Keyword { Text: "BDC" or "DP" } && last.Value is PdfDict about && Clean(about, false) is var other && !ReferenceEquals(about, other))
                {
                    clean.Write(content, done, (int)last.From - done);
                    PdfWriter.Write(clean, other);
                    done = (int)last.To;
                }

                last = (item, from, lexer.Position);
            }

            if (done == 0)
                return null;
            clean.Write(content, done, content.Length - done);
            return clean.ToArray();
        }

        /// <summary>What a choice is called when it is chosen, which is also the name of its picture.</summary>
        private string StateOf(string name)
        {
            if (!IsSecret(name))
                return name;
            if (!_states.TryGetValue(name, out var other))
                _states[name] = other = "Choice" + (_states.Count + 1);
            return other;
        }

        /// <summary>The pictures of a choice, by names that say nothing.</summary>
        private object? WithPlainStates(object? looks)
        {
            if (edit.Dict(looks) is not { } dict || !dict.Values.Any(look => edit.Get(look) is PdfDict states && states.Keys.Any(IsSecret)))
                return looks;
            var plain = new PdfDict();
            foreach (var (kind, look) in dict)
            {
                plain[kind] = look;
                if (edit.Get(look) is not PdfDict states)
                    continue;
                var own = new PdfDict();
                foreach (var (name, picture) in states)
                    own[StateOf(name)] = picture;
                plain[kind] = own;
            }

            return plain;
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
                    if ((stream.Dict.IsName("Subtype", "Form") || stream.Dict.ContainsKey("PatternType")) && CleanMarks(edit.Unpack(stream)) is { } content)
                    {
                        about = new PdfDict(about);
                        about.Remove("Filter");
                        about.Remove("DecodeParms");
                        return PdfStream.Packed(content, about);
                    }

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
                    case "V" or "DV" or "AS" when edit.Get(value) is PdfName { Value: var state } && IsSecret(state):
                        Set(key, new PdfName(StateOf(state)));
                        continue;
                    // Text that stands on a page is for whoever looks at the pages. It is said where that is still the case.
                    case "V" when (isField || isWidget) && !isPassword && field?.Value != "Sig":
                    case "Contents" when isWritten:
                        continue;
                    // The signature is worthless after such a change, and names who signed.
                    case "V" when field?.Value == "Sig":
                        Set(key, null);
                        continue;
                    case "DA" or "DS" or "M" or "CreationDate" or "ModDate" or "ID":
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

                var clean = Clean(key == "AP" ? WithPlainStates(value) : value, key != "Properties" && (isDrawn || key is "Resources" or "AP"));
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
