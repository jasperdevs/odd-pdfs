using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Editing;

/// <summary>The pages of a file: their order, and taking them from one file to another.</summary>
public static class Pages
{
    private static readonly string[] Inherited = ["Resources", "MediaBox", "CropBox", "Rotate"];

    /// <summary>The pages in their order.</summary>
    public static List<PdfRef> List(PdfFile file) => List(value => file.Resolve(value), file.Catalog);

    private static List<PdfRef> List(Func<object?, object?> get, PdfDict catalog)
    {
        var pages = new List<PdfRef>();
        var seen = new HashSet<int>();
        void Walk(object? node, int depth)
        {
            if (get(node) is not PdfDict dict || depth > 64)
                return;
            if (dict.ContainsKey("Kids") && !dict.IsName("Type", "Page"))
            {
                if (node is PdfRef { Number: var number } && !seen.Add(number))
                    return;
                foreach (var kid in get(dict.Get("Kids")) as PdfArray ?? [])
                    Walk(kid, depth + 1);
            }
            else if (node is PdfRef page)
                pages.Add(page);
            else
                throw new PdfFormatException("A page has no number of its own.");
        }

        Walk(catalog.Get("Pages"), 0);
        return pages;
    }

    /// <summary>What a page takes from the lists it is in.</summary>
    internal static object? Inherit(Func<object?, object?> get, PdfDict page, string key)
    {
        for (int i = 0; i < 64; i++)
        {
            if (page.Get(key) is { } value)
                return value;
            if (get(page.Get("Parent")) is not PdfDict parent)
                return null;
            page = parent;
        }

        return null;
    }

    /// <summary>
    /// Makes these the pages of the file, in this order. The same page may be in it only once: see <see cref="Duplicate"/>.
    /// What is about pages that are gone goes with them: their form fields and the description for screen readers.
    /// </summary>
    public static void Set(PdfFile.Edit edit, IReadOnlyList<PdfRef> pages)
    {
        var before = List(edit.Get, edit.Catalog);
        var root = edit.Catalog.Get("Pages") as PdfRef? ?? throw new PdfFormatException("The file has no pages.");
        foreach (var page in pages)
        {
            var dict = edit.Dict(page) ?? throw new PdfFormatException("A page is missing.");
            var taken = Inherited.Where(key => !dict.ContainsKey(key)).Select(key => (key, value: Inherit(edit.Get, dict, key))).Where(item => item.value is not null).ToList();
            if (dict.Get("Parent") is PdfRef parent && parent == root && taken.Count == 0)
                continue;
            var changed = edit.ChangeDict(page);
            foreach (var (key, value) in taken)
                changed[key] = PdfValues.Clone(value);
            changed["Parent"] = root;
        }

        edit.Set(root, new PdfDict { ["Type"] = new PdfName("Pages"), ["Kids"] = new PdfArray(pages.Select(page => (object?)page)), ["Count"] = (long)pages.Count });
        var gone = before.Except(pages).Select(page => page.Number).ToHashSet();
        if (gone.Count > 0)
        {
            Fields.Forget(edit, gone);
            ForgetInStructure(edit, gone);
        }

        // Numbers like "iv" or "A-3" belong to places in the old order.
        if (!before.SequenceEqual(pages))
            edit.Catalog.Remove("PageLabels");
    }

    /// <summary>Takes what is about some pages out of the description of the document for screen readers. It can repeat their text.</summary>
    internal static void ForgetInStructure(PdfFile.Edit edit, IReadOnlySet<int> gone)
    {
        if (edit.Catalog.Get("StructTreeRoot") is not PdfRef root || edit.Dict(root) is null)
            return;
        var seen = new HashSet<int>();

        // True when nothing of it is left.
        bool Prune(object? node, bool onGonePage, int depth)
        {
            if (depth > 200)
                return false;
            if (node is long)
                return onGonePage;
            if (node is PdfRef reference && (!seen.Add(reference.Number) || edit.Get(reference) is null))
                return edit.Get(reference) is null;
            if (edit.Get(node) is not PdfDict dict)
                return false;
            if (dict.Get("Pg") is PdfRef page)
                onGonePage = gone.Contains(page.Number);
            if (dict.IsName("Type", "MCR") || dict.IsName("Type", "OBJR"))
                return onGonePage;
            var kids = edit.Get(dict.Get("K"));
            var list = kids as PdfArray ?? (dict.Get("K") is { } only ? PdfArray.Of(only) : []);
            var left = new PdfArray(list.Where(kid => !Prune(kid, onGonePage, depth + 1)));
            if (left.Count == list.Count)
                return list.Count == 0 && onGonePage;
            if (left.Count == 0)
                return true;
            if (node is PdfRef own)
                edit.ChangeDict(own)["K"] = left;
            return false;
        }

        Prune(root, false, 0);
        if (edit.Dict(root) is { } tree && edit.Array(tree.Get("K")) is { Count: 0 } or null)
            edit.Catalog.Remove("StructTreeRoot");
        else
            // From marks on pages back to the tree. Readers build it again when it is missing, and it leads to what was taken out.
            edit.ChangeDict(root).Remove("ParentTree");
    }

    /// <summary>What nothing may lead to when the file is written: pages that are no longer in it.</summary>
    public static HashSet<int> Removed(PdfFile file)
    {
        object? Before(object? value)
        {
            for (int i = 0; value is PdfRef reference && i < 32; i++)
                value = file.GetOriginal(reference.Number);
            return value is PdfRef ? null : value;
        }

        var gone = file.Original.Trailer.Get("Root") is { } root && Before(root) is PdfDict catalog ? List(Before, catalog).Select(page => page.Number).ToHashSet() : [];
        gone.UnionWith(file.Current.Changes.Where(change => change.Value is PdfDict dict && dict.IsName("Type", "Page")).Select(change => change.Key));
        gone.ExceptWith(List(file).Select(page => page.Number));
        return gone;
    }

    public static void Rotate(PdfFile.Edit edit, PdfRef page, int degrees)
    {
        int now = (int)PdfValues.Number(edit.Get(Inherit(edit.Get, edit.Dict(page)!, "Rotate")));
        edit.ChangeDict(page)["Rotate"] = (long)((now + degrees) % 360 + 360) % 360;
    }

    /// <summary>The same page once more, with its own notes and marks.</summary>
    public static PdfRef Duplicate(PdfFile.Edit edit, PdfRef page)
    {
        var copy = (PdfDict)PdfValues.Clone(edit.Dict(page))!;
        foreach (var key in Inherited)
            if (Inherit(edit.Get, edit.Dict(page)!, key) is { } value)
                copy[key] = PdfValues.Clone(value);
        foreach (var key in (string[])["StructParents", "B"])
            copy.Remove(key);
        var made = edit.Add(copy);
        var notes = new PdfArray();
        foreach (var note in edit.Array(copy.Get("Annots")) ?? [])
        {
            // A form field can't be in two places with two values.
            if (edit.Dict(note) is not { } dict || dict.IsName("Subtype", "Widget") || dict.IsName("Subtype", "Popup"))
                continue;
            var own = (PdfDict)PdfValues.Clone(dict)!;
            own["P"] = made;
            own.Remove("Popup");
            own.Remove("StructParent");
            notes.Add(edit.Add(own));
        }

        copy["Annots"] = notes;
        return made;
    }

    public static PdfRef AddBlank(PdfFile.Edit edit, double width, double height) => edit.Add(new PdfDict
    {
        ["Type"] = new PdfName("Page"),
        ["MediaBox"] = PdfArray.Numbers(0, 0, width, height),
        ["Resources"] = new PdfDict()
    });

    /// <summary>Copies pages of another file into this one, with their forms, notes and links among each other.</summary>
    /// <returns>The pages, which still have to get their place with <see cref="Set"/>.</returns>
    public static List<PdfRef> Import(PdfFile.Edit edit, PdfFile from, IEnumerable<int> indexes)
    {
        var all = List(from);
        var wanted = indexes.Select(index => all[index]).ToList();
        var allowed = wanted.Select(page => page.Number).ToHashSet();
        var pages = all.Select(page => page.Number).ToHashSet();
        var made = new Dictionary<int, PdfRef>();
        var waiting = new Queue<(PdfRef From, PdfRef To)>();

        object? Copy(object? value, string? key = null)
        {
            switch (value)
            {
                case PdfRef reference:
                    if (pages.Contains(reference.Number) && !allowed.Contains(reference.Number) || from.Get(reference) is null)
                        return null;
                    if (!made.TryGetValue(reference.Number, out var target))
                    {
                        made[reference.Number] = target = edit.Add(null);
                        waiting.Enqueue((reference, target));
                    }

                    return target;
                case PdfArray array:
                    return new PdfArray(array.Select(item => Copy(item)));
                case PdfDict dict:
                    var copy = new PdfDict();
                    foreach (var (name, item) in dict)
                    {
                        // Names of places are only known in the file they come from.
                        if (name is "Dest" or "D" && from.Resolve(item) is PdfString or PdfName && FindPlace(from, from.Text(item)!) is { } place)
                            copy[name] = Copy(place);
                        else if (name is not ("StructParent" or "StructParents" or "B"))
                            copy[name] = Copy(item, name);
                    }

                    return copy;
                case PdfStream stream:
                    return new PdfStream((PdfDict)Copy(stream.Dict)!, stream.ReadRaw());
                default:
                    return value;
            }
        }

        var result = new List<PdfRef>();
        foreach (var page in wanted)
        {
            // The second time it is wanted, it has to be another page.
            if (made.TryGetValue(page.Number, out var before) && result.Contains(before))
            {
                result.Add(Duplicate(edit, before));
                continue;
            }

            if (!made.TryGetValue(page.Number, out var target))
                made[page.Number] = target = edit.Add(null);
            var dict = new PdfDict(from.Dict(page)!);
            foreach (var key in Inherited)
                if (Inherit(from.Resolve, from.Dict(page)!, key) is { } value)
                    dict[key] = value;
            dict.Remove("Parent");
            edit.Set(target, Copy(dict));
            result.Add(target);
            while (waiting.TryDequeue(out var next))
                if (!allowed.Contains(next.From.Number))
                    edit.Set(next.To, Copy(from.Get(next.From)));
        }

        void Finish()
        {
            while (waiting.TryDequeue(out var next))
                if (!allowed.Contains(next.From.Number))
                    edit.Set(next.To, Copy(from.Get(next.From)));
        }

        Fields.Adopt(edit, from, result, value => Copy(value), Finish);

        // Layers, so that what was hidden stays hidden.
        if (from.Dict(from.Catalog.Get("OCProperties")) is { } layers)
        {
            PdfArray Taken(object? list) => new((from.Array(list) ?? []).OfType<PdfRef>().Where(layer => made.ContainsKey(layer.Number)).Select(layer => (object?)made[layer.Number]));
            var usual = from.Dict(layers.Get("D"));
            var hidden = Taken(usual?.Get("OFF"));
            // It can also say that all are hidden but these.
            if (from.Name(usual?.Get("BaseState")) == "OFF")
                hidden = new PdfArray(Taken(layers.Get("OCGs")).Except(Taken(usual?.Get("ON"))));
            var taken = Taken(layers.Get("OCGs"));
            if (taken.Count > 0)
            {
                var own = edit.ChangeIn<PdfDict>(edit.Catalog, "OCProperties");
                edit.ChangeIn<PdfArray>(own, "OCGs").AddRange(taken);
                var look = edit.ChangeIn<PdfDict>(own, "D");
                edit.ChangeIn<PdfArray>(look, "Order").AddRange(taken);
                edit.ChangeIn<PdfArray>(look, "OFF").AddRange(hidden);
            }

            Finish();
        }

        return result;
    }

    /// <summary>A place in the document that has a name.</summary>
    internal static object? FindPlace(PdfFile file, string name)
    {
        var found = file.Dict(file.Catalog.Get("Dests"))?.Get(name);
        if (found is null && file.Dict(file.Catalog.Get("Names"))?.Get("Dests") is { } tree)
            found = Search(tree, 0);
        return file.Resolve(found) switch { PdfArray place => place, PdfDict about => file.Resolve(about.Get("D")) as PdfArray, _ => null };

        object? Search(object? node, int depth)
        {
            if (file.Dict(node) is not { } dict || depth > 32)
                return null;
            var names = file.Array(dict.Get("Names")) ?? [];
            for (int i = 0; i + 1 < names.Count; i += 2)
                if (file.Text(names[i]) == name)
                    return names[i + 1];
            return (file.Array(dict.Get("Kids")) ?? []).Select(kid => Search(kid, depth + 1)).FirstOrDefault(value => value is not null);
        }
    }

    /// <summary>Gives the document this outline in place of the one it has.</summary>
    public static void SetOutline(PdfFile.Edit edit, IReadOnlyList<Viewing.OutlineItem> items, IReadOnlyList<PdfRef> pages)
    {
        if (items.Count == 0)
        {
            edit.Catalog.Remove("Outlines");
            return;
        }

        var root = edit.Add(null);
        var (first, last, count) = Write(items, root, 0);
        edit.Set(root, new PdfDict { ["Type"] = new PdfName("Outlines"), ["First"] = first, ["Last"] = last, ["Count"] = (long)count });
        edit.Catalog["Outlines"] = root;

        (PdfRef First, PdfRef Last, int Count) Write(IReadOnlyList<Viewing.OutlineItem> list, PdfRef parent, int depth)
        {
            var made = list.Select(_ => edit.Add(null)).ToList();
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                var dict = new PdfDict { ["Title"] = PdfString.Text(item.Title), ["Parent"] = parent };
                if (item.Page >= 0 && item.Page < pages.Count)
                    dict["Dest"] = PdfArray.Of(pages[item.Page], new PdfName("Fit"));
                else if (item.Address is { } address)
                    dict["A"] = new PdfDict { ["S"] = new PdfName("URI"), ["URI"] = PdfString.Text(address) };
                if (i > 0)
                    dict["Prev"] = made[i - 1];
                if (i < list.Count - 1)
                    dict["Next"] = made[i + 1];
                if (item.Children.Count > 0)
                {
                    var (first, last, count) = Write(item.Children, made[i], depth + 1);
                    // Negative: closed until somebody opens it.
                    (dict["First"], dict["Last"], dict["Count"]) = (first, last, -(long)count);
                }

                edit.Set(made[i], dict);
            }

            return (made[0], made[^1], list.Count);
        }
    }
}
