using System.Text;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Editing;

/// <summary>
/// Many programs give all pages one list of what they draw with, so that every page holds the pictures of all others.
/// This leaves each with what it uses.
/// </summary>
internal sealed class Unused
{
    private static readonly string[] Kinds = ["XObject", "Pattern", "Shading", "Font", "ExtGState", "Properties", "ColorSpace"];
    private const int Deepest = 100;
    private readonly PdfFile.Edit _edit;
    /// <summary>What parts draw that their own list does not have. They get it from the list of the page.</summary>
    private readonly Dictionary<int, HashSet<string>> _missing = [];

    private Unused(PdfFile.Edit edit) => _edit = edit;

    /// <param name="isStrict">Stops when a page can't be read, because something could stay in its list. Otherwise that page stays as it is.</param>
    public static void Forget(PdfFile.Edit edit, IEnumerable<PdfRef> pages, bool isStrict)
    {
        var all = new Unused(edit);
        foreach (var page in pages)
        {
            if (edit.Dict(page) is not { } dict)
                continue;
            var parts = (edit.Get(dict.Get("Contents")) switch { PdfArray many => many, PdfStream one => PdfArray.Of(one), _ => [] }).Select(edit.Get).OfType<PdfStream>();
            var looks = new List<object?>();
            foreach (var note in edit.Array(dict.Get("Annots")) ?? [])
                foreach (var (_, look) in edit.Dict(edit.Dict(note)?.Get("AP")) ?? [])
                {
                    if (edit.Get(look) is PdfDict states)
                        looks.AddRange(states.Values);
                    else
                        looks.Add(look);
                }

            try
            {
                all.Look(page, parts, looks, edit.Dict(Pages.Inherit(edit.Get, dict, "Resources")), 0);
            }
            catch (Exception ex) when (!isStrict && (ex is PdfFormatException or IOException or InvalidDataException))
            {
            }
        }
    }

    /// <param name="owner">Gets a shorter list, when it is an object of its own.</param>
    /// <param name="content">What draws with this list.</param>
    /// <param name="more">Parts that are drawn too, and may have a list of their own.</param>
    /// <returns>The names that are not in the list.</returns>
    private HashSet<string> Look(PdfRef? owner, IEnumerable<PdfStream> content, IEnumerable<object?> more, PdfDict? resources, int depth)
    {
        var (names, missing) = (new HashSet<string>(), new HashSet<string>());
        var drawn = new Queue<PdfStream>(content);
        var seen = new HashSet<object>(drawn, ReferenceEqualityComparer.Instance);
        var lists = Kinds.Select(kind => (Kind: kind, List: _edit.Dict(resources?.Get(kind)))).Where(item => item.List is not null).ToList();

        void Draw(object? item)
        {
            if (_edit.Get(item) is not PdfStream stream)
                return;
            if (_edit.Dict(stream.Dict.Get("Resources")) is { } own)
                AddAll(MissingIn(item as PdfRef?, [stream], own, depth + 1));
            else if (seen.Add(stream))
                drawn.Enqueue(stream);
        }

        void AddAll(IEnumerable<string> found)
        {
            foreach (var name in found)
            {
                if (!names.Add(name))
                    continue;
                bool isHere = false;
                foreach (var (kind, list) in lists)
                {
                    if (!list!.TryGetValue(name, out var item))
                        continue;
                    isHere = true;
                    Use(kind, item);
                }

                if (!isHere)
                    missing.Add(name);
            }
        }

        void Use(string kind, object? item)
        {
            if (kind is "XObject" && _edit.Dict(item)?.IsName("Subtype", "Form") == true || kind is "Pattern")
                Draw(item);
            else if (kind is "ExtGState")
                Draw(_edit.Dict(_edit.Dict(item)?.Get("SMask"))?.Get("G"));
            else if (kind is "Font" && _edit.Dict(item) is { } font && font.IsName("Subtype", "Type3") && _edit.Dict(font.Get("CharProcs")) is { } letters)
            {
                if (_edit.Dict(font.Get("Resources")) is { } own)
                    AddAll(MissingIn(item as PdfRef?, letters.Values.Select(_edit.Get).OfType<PdfStream>(), own, depth + 1));
                else
                    foreach (var letter in letters.Values)
                        Draw(letter);
            }
        }

        foreach (var item in more)
            Draw(item);
        while (drawn.TryDequeue(out var stream))
            AddAll(Names(_edit.Unpack(stream)));

        if (owner is not { } target || depth > Deepest)
            return missing;
        PdfDict? left = null;
        foreach (var (kind, list) in lists)
        {
            // Some are meant by their name alone.
            var used = list!.Where(item => names.Contains(item.Key) || kind == "ColorSpace" && item.Key.StartsWith("Default", StringComparison.Ordinal)).ToList();
            if (used.Count == list!.Count)
                continue;
            left ??= new PdfDict(resources!);
            var kept = new PdfDict();
            foreach (var (name, value) in used)
                kept[name] = PdfValues.Clone(value);
            left[kind] = kept;
        }

        if (left is not null)
            _edit.ChangeDict(target)["Resources"] = left;
        return missing;
    }

    private HashSet<string> MissingIn(PdfRef? owner, IEnumerable<PdfStream> content, PdfDict own, int depth)
    {
        if (owner is { } known && _missing.TryGetValue(known.Number, out var before))
            return before;
        if (depth > Deepest)
            throw new PdfFormatException("The file is nested too deeply.");
        // Some use themselves.
        if (owner is { } first)
            _missing[first.Number] = [];
        var found = Look(owner, content, [], own, depth);
        if (owner is { } done)
            _missing[done.Number] = found;
        return found;
    }

    /// <summary>Every name in the content, and a few that are none: what only looks like one does no harm here.</summary>
    private static HashSet<string> Names(ReadOnlySpan<byte> data)
    {
        var names = new HashSet<string>();
        while (data.IndexOf((byte)'/') is >= 0 and var at)
        {
            data = data[(at + 1)..];
            int length = 0;
            while (length < data.Length && !Lexer.IsSpace(data[length]) && !Lexer.IsDelimiter(data[length]))
                length++;
            names.Add(NameOf(data[..length]));
            data = data[length..];
        }

        return names;
    }

    /// <summary>A name as the reader of the file knows it, where some letters may be written as their number.</summary>
    internal static string NameOf(ReadOnlySpan<byte> written) =>
        written.IndexOf((byte)'#') < 0 ? Encoding.Latin1.GetString(written)
            : new Lexer((byte[])[(byte)'/', .. written]).Read(false) is PdfName name ? name.Value : Encoding.Latin1.GetString(written);
}
