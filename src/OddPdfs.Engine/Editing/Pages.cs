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
            ForgetInOutline(edit, gone);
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

    /// <summary>Where a bookmark or a link leads, as the list that begins with the page.</summary>
    private static PdfArray? PlaceOf(Func<object?, object?> get, PdfFile file, PdfDict item)
    {
        var place = item.Get("Dest") ?? (get(item.Get("A")) is PdfDict action && get(action.Get("S")) is PdfName { Value: "GoTo" } ? action.Get("D") : null);
        return get(place) switch
        {
            PdfArray list => list,
            PdfString or PdfName => FindPlace(file, file.Text(get(place))!) as PdfArray,
            PdfDict about => get(about.Get("D")) as PdfArray,
            _ => null
        };
    }

    /// <summary>Takes out the bookmarks of pages that are gone. One with others below that are still good stays as their heading.</summary>
    private static void ForgetInOutline(PdfFile.Edit edit, IReadOnlySet<int> gone)
    {
        if (edit.Catalog.Get("Outlines") is not PdfRef root || edit.Dict(root) is null)
            return;
        var seen = new HashSet<int> { root.Number };
        bool isSame = true;

        List<PdfRef> Left(PdfRef parent, int depth)
        {
            var left = new List<PdfRef>();
            int all = 0;
            for (var item = edit.Dict(parent)?.Get("First"); item is PdfRef reference && depth < 32 && seen.Add(reference.Number) && edit.Dict(reference) is { } dict; item = dict.Get("Next"))
            {
                all++;
                var below = Left(reference, depth + 1);
                bool isGone = PlaceOf(edit.Get, edit.File, dict)?.FirstOrDefault() is PdfRef page && gone.Contains(page.Number);
                if (isGone && below.Count == 0)
                    continue;
                if (isGone)
                {
                    isSame = false;
                    var changed = edit.ChangeDict(reference);
                    changed.Remove("Dest");
                    changed.Remove("A");
                    // A click on it still has to lead somewhere: to the first one below.
                    if (PlaceOf(edit.Get, edit.File, edit.Dict(below[0])!) is { } first)
                        changed["Dest"] = PdfValues.Clone(first);
                }

                left.Add(reference);
            }

            if (left.Count == all)
                return left;
            isSame = false;
            Link(edit, parent, left);
            return left;
        }

        if (Left(root, 0).Count == 0 && !isSame)
            edit.Catalog.Remove("Outlines");
    }

    /// <summary>Makes these the bookmarks right below another one, or below the beginning.</summary>
    private static void Link(PdfFile.Edit edit, PdfRef parent, IReadOnlyList<PdfRef> items)
    {
        var owner = edit.ChangeDict(parent);
        foreach (var key in (string[])["First", "Last", "Count"])
            if (items.Count == 0)
                owner.Remove(key);
        if (items.Count == 0)
            return;
        // Below zero means that it is closed.
        bool isClosed = PdfValues.Number(edit.Get(owner.Get("Count"))) < 0;
        (owner["First"], owner["Last"], owner["Count"]) = (items[0], items[^1], isClosed ? -(long)items.Count : items.Count);
        for (int i = 0; i < items.Count; i++)
        {
            var item = edit.ChangeDict(items[i]);
            item["Parent"] = parent;
            item.Remove("Prev");
            item.Remove("Next");
            if (i > 0)
                item["Prev"] = items[i - 1];
            if (i < items.Count - 1)
                item["Next"] = items[i + 1];
        }
    }

    /// <summary>Brings the bookmarks of pages along that came from another file, after those that are there.</summary>
    /// <param name="isWhole">All of its pages came, so that bookmarks which lead to no page still fit too.</param>
    private static void AdoptOutline(PdfFile.Edit edit, PdfFile from, IReadOnlySet<int> pages, bool isWhole, Func<object?, object?> copy)
    {
        if (from.Dict(from.Catalog.Get("Outlines")) is not { } theirs)
            return;
        var seen = new HashSet<int>();
        List<PdfRef> Take(PdfDict parent, int depth)
        {
            var taken = new List<PdfRef>();
            for (var item = parent.Get("First"); item is PdfRef reference && depth < 32 && seen.Count < 50_000 && seen.Add(reference.Number) && from.Dict(reference) is { } dict; item = dict.Get("Next"))
            {
                var below = Take(dict, depth + 1);
                var place = PlaceOf(from.Resolve, from, dict);
                bool leadsHere = place?.FirstOrDefault() is PdfRef page && pages.Contains(page.Number);
                if (!leadsHere && below.Count == 0 && !(isWhole && place is null))
                    continue;
                var made = new PdfDict();
                foreach (var key in (string[])["Title", "C", "F"])
                    if (from.Resolve(dict.Get(key)) is { } value)
                        made[key] = copy(value);
                if (leadsHere)
                    made["Dest"] = copy(place);
                else if (place is null && from.Dict(dict.Get("A")) is { } action && action.IsName("S", "URI"))
                    made["A"] = copy(new PdfDict { ["S"] = new PdfName("URI"), ["URI"] = from.Resolve(action.Get("URI")) });
                else if (below.Count > 0 && edit.Dict(below[0])?.Get("Dest") is { } first)
                    made["Dest"] = PdfValues.Clone(first);
                if (from.Number(dict.Get("Count")) < 0)
                    made["Count"] = -1L;
                var own = edit.Add(made);
                if (below.Count > 0)
                    Link(edit, own, below);
                else
                    made.Remove("Count");
                taken.Add(own);
            }

            return taken;
        }

        var all = Take(theirs, 0);
        if (all.Count == 0)
            return;
        var root = edit.Catalog.Get("Outlines") is PdfRef there && edit.Dict(there) is not null ? there : edit.Add(new PdfDict { ["Type"] = new PdfName("Outlines") });
        edit.Catalog["Outlines"] = root;
        var before = new List<PdfRef>();
        var known = new HashSet<int>();
        for (var item = edit.Dict(root)!.Get("First"); item is PdfRef reference && known.Add(reference.Number) && edit.Dict(reference) is { } dict; item = dict.Get("Next"))
            before.Add(reference);
        Link(edit, root, [.. before, .. all]);
    }

    /// <summary>Brings along what is attached to a file, when all of it comes. A second one with the same name gets another one.</summary>
    private static void AdoptAttachments(PdfFile.Edit edit, PdfFile from, Func<object?, object?> copy)
    {
        List<(PdfString Name, object? File)> ListOf(Func<object?, object?> get, PdfDict catalog)
        {
            var found = new List<(PdfString, object?)>();
            var seen = new HashSet<int>();
            void Walk(object? node, int depth)
            {
                if (node is PdfRef { Number: var number } && !seen.Add(number) || get(node) is not PdfDict dict || depth > 32)
                    return;
                var names = get(dict.Get("Names")) as PdfArray ?? [];
                for (int i = 0; i + 1 < names.Count; i += 2)
                    if (get(names[i]) is PdfString name && get(names[i + 1]) is PdfDict)
                        found.Add((name, names[i + 1]));
                foreach (var kid in get(dict.Get("Kids")) as PdfArray ?? [])
                    Walk(kid, depth + 1);
            }

            Walk((get(catalog.Get("Names")) as PdfDict)?.Get("EmbeddedFiles"), 0);
            return found;
        }

        var theirs = ListOf(from.Resolve, from.Catalog);
        if (theirs.Count == 0)
            return;
        var all = ListOf(edit.Get, edit.Catalog);
        var known = all.Select(item => item.Name.ToString()).ToHashSet();
        foreach (var (name, file) in theirs)
        {
            string free = name.ToString();
            for (int i = 2; !known.Add(free); i++)
                free = $"{Path.GetFileNameWithoutExtension(name.ToString())} {i}{Path.GetExtension(name.ToString())}";
            all.Add((free == name.ToString() ? name : PdfString.Text(free), copy(file)));
        }

        // Readers look for a name in this order.
        all.Sort((one, other) => one.Name.Bytes.AsSpan().SequenceCompareTo(other.Name.Bytes));
        edit.ChangeIn<PdfDict>(edit.Catalog, "Names")["EmbeddedFiles"] = new PdfDict { ["Names"] = new PdfArray(all.SelectMany(item => (object?[])[item.Name, item.File])) };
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
    /// <param name="leaves">What of a page stays behind.</param>
    /// <returns>The pages, which still have to get their place with <see cref="Set"/>.</returns>
    public static List<PdfRef> Import(PdfFile.Edit edit, PdfFile from, IEnumerable<int> indexes, bool staysOpen = false, IReadOnlyList<string>? leaves = null)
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
                    var about = (PdfDict)Copy(stream.Dict)!;
                    return staysOpen ? stream.With(about) : new PdfStream(about, stream.ReadRaw());
                default:
                    return value;
            }
        }

        bool IsLost(PdfDict? note)
        {
            if (note?.IsName("Subtype", "Link") != true)
                return false;
            var action = from.Dict(note.Get("A"));
            object? place = from.Resolve(note.Get("Dest") ?? (action?.IsName("S", "GoTo") == true ? action.Get("D") : null));
            if (place is PdfString or PdfName)
                place = FindPlace(from, from.Text(place)!);
            return place is PdfArray { Count: > 0 } to && to[0] is PdfRef page && !allowed.Contains(page.Number);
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
            foreach (string key in leaves ?? [])
                dict.Remove(key);
            // A link to a page that does not come along would look like one, and do nothing.
            if (from.Array(dict.Get("Annots")) is { } notes)
                dict["Annots"] = new PdfArray(notes.Where(note => !IsLost(from.Dict(note))));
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
        AdoptOutline(edit, from, allowed, allowed.Count == all.Count, value => Copy(value));
        if (allowed.Count == all.Count && leaves is null)
            AdoptAttachments(edit, from, value => Copy(value));
        else
            Unused.Forget(edit, result, isStrict: false);
        Finish();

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

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PdfFile.State, Dictionary<string, object?>> Places = [];

    /// <summary>A place in the document that has a name.</summary>
    internal static object? FindPlace(PdfFile file, string name)
    {
        var all = Places.GetValue(file.Current, _ => Collect());
        return file.Resolve(all.GetValueOrDefault(name)) switch { PdfArray place => place, PdfDict about => file.Resolve(about.Get("D")) as PdfArray, _ => null };

        Dictionary<string, object?> Collect()
        {
            var found = new Dictionary<string, object?>();
            var seen = new HashSet<int>();
            foreach (var (key, place) in file.Dict(file.Catalog.Get("Dests")) ?? [])
                found.TryAdd(key, place);
            Walk(file.Dict(file.Catalog.Get("Names"))?.Get("Dests"), 0);
            return found;

            void Walk(object? node, int depth)
            {
                if (node is PdfRef { Number: var number } && !seen.Add(number) || file.Dict(node) is not { } dict || depth > 32)
                    return;
                var names = file.Array(dict.Get("Names")) ?? [];
                for (int i = 0; i + 1 < names.Count; i += 2)
                    if (file.Text(names[i]) is { } known)
                        found.TryAdd(known, names[i + 1]);
                foreach (var kid in file.Array(dict.Get("Kids")) ?? [])
                    Walk(kid, depth + 1);
            }
        }
    }
}
