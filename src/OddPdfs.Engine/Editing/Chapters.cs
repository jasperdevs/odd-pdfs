using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Editing;

public enum ChapterMove { Up, Down, In, Out }
public enum ChapterPlace { Before, Behind, Inside }

/// <summary>
/// The chapters of a file, which other programs call bookmarks or outline. A chapter is named by its path: its place in the
/// list, then its place in the list of that chapter, and so on. The order is that of <see cref="Viewing.PdfView.GetOutline"/>.
/// </summary>
public static class Chapters
{
    private sealed class Node(PdfRef reference)
    {
        public PdfRef Reference => reference;
        public List<Node> Children { get; } = [];
        public bool IsOpen { get; set; } = true;
    }

    private static Node Read(PdfFile.Edit edit)
    {
        if (edit.Catalog.Get("Outlines") is not PdfRef root || edit.Dict(root) is null)
            edit.Catalog["Outlines"] = root = edit.Add(new PdfDict { ["Type"] = new PdfName("Outlines") });
        var seen = new HashSet<int> { root.Number };
        Node Load(PdfRef reference, int depth)
        {
            var node = new Node(reference);
            var dict = edit.Dict(reference)!;
            node.IsOpen = depth == 0 || PdfValues.Number(edit.Get(dict.Get("Count")), 1) >= 0;
            for (var item = dict.Get("First"); depth < 32 && item is PdfRef child && edit.Dict(child) is { } about && seen.Add(child.Number); item = about.Get("Next"))
                node.Children.Add(Load(child, depth + 1));
            return node;
        }

        return Load(root, 0);
    }

    /// <summary>Only what holds the list together is written. A color or a style that a chapter has stays.</summary>
    private static void Write(PdfFile.Edit edit, Node root)
    {
        int Finish(Node node, bool isRoot)
        {
            int shown = node.Children.Count;
            for (int i = 0; i < node.Children.Count; i++)
            {
                var child = node.Children[i];
                int inside = Finish(child, false);
                shown += child.IsOpen ? inside : 0;
                var about = edit.ChangeDict(child.Reference);
                about["Parent"] = node.Reference;
                Set(about, "Prev", i > 0 ? node.Children[i - 1].Reference : null);
                Set(about, "Next", i + 1 < node.Children.Count ? node.Children[i + 1].Reference : null);
            }

            var dict = edit.ChangeDict(node.Reference);
            Set(dict, "First", node.Children.Count > 0 ? node.Children[0].Reference : null);
            Set(dict, "Last", node.Children.Count > 0 ? node.Children[^1].Reference : null);
            Set(dict, "Count", shown == 0 ? null : (long)(node.IsOpen || isRoot ? shown : -shown));
            return shown;
        }

        Finish(root, true);
        if (root.Children.Count == 0)
            edit.Catalog.Remove("Outlines");
        static void Set(PdfDict dict, string key, object? value)
        {
            if (value is null)
                dict.Remove(key);
            else
                dict[key] = value;
        }
    }

    private static (Node Parent, int Index) Find(Node root, IReadOnlyList<int> path)
    {
        var parent = root;
        for (int i = 0; i < path.Count - 1; i++)
            parent = parent.Children[path[i]];
        return path.Count > 0 && path[^1] >= 0 && path[^1] < parent.Children.Count ? (parent, path[^1]) : throw new ArgumentOutOfRangeException(nameof(path));
    }

    private static PdfArray Target(PdfRef page, PageShape shape, double y)
    {
        var at = shape.ToFile(new PointD(0, Math.Max(0, y)));
        return PdfArray.Of(page, new PdfName("XYZ"), Math.Round(at.X, 2), Math.Round(at.Y, 2), null);
    }

    /// <summary>Puts a chapter, with all that is in it, next to another one or into it.</summary>
    /// <returns>Its new path, or null when it cannot go there or is there already.</returns>
    public static IReadOnlyList<int>? MoveTo(PdfFile.Edit edit, IReadOnlyList<int> path, IReadOnlyList<int> other, ChapterPlace place)
    {
        // A chapter cannot go into itself.
        if (other.Count >= path.Count && other.Take(path.Count).SequenceEqual(path))
            return null;
        var root = Read(edit);
        var (parent, index) = Find(root, path);
        var node = parent.Children[index];
        var (into, at) = Find(root, other);
        if (place == ChapterPlace.Inside)
            (into, at) = (into.Children[at], 0);
        else if (place == ChapterPlace.Behind)
            at++;
        // Taking it away moves everything behind it one up.
        if (into == parent && at > index)
            at--;
        if (into == parent && at == index)
            return null;
        parent.Children.RemoveAt(index);
        into.Children.Insert(at, node);
        if (place == ChapterPlace.Inside)
            into.IsOpen = true;
        Write(edit, root);
        return PathOf(root, node);

        static IReadOnlyList<int>? PathOf(Node from, Node wanted)
        {
            for (int i = 0; i < from.Children.Count; i++)
            {
                if (from.Children[i] == wanted)
                    return [i];
                if (PathOf(from.Children[i], wanted) is { } rest)
                    return [i, .. rest];
            }

            return null;
        }
    }

    /// <summary>How many chapters there are that are in no other.</summary>
    public static int Count(PdfFile.Edit edit) => edit.Catalog.Get("Outlines") is null ? 0 : Read(edit).Children.Count;

    /// <summary>Makes a chapter around the last ones, for a file whose pages were added with them.</summary>
    /// <param name="from">The first of them, or their number when there are none.</param>
    public static void Surround(PdfFile.Edit edit, int from, string title, PdfRef page)
    {
        var root = Read(edit);
        var made = new Node(edit.Add(new PdfDict { ["Title"] = PdfString.Text(title), ["Dest"] = PdfArray.Of(page, new PdfName("XYZ"), null, null, null) })) { IsOpen = false };
        made.Children.AddRange(root.Children.Skip(from));
        root.Children.RemoveRange(from, root.Children.Count - from);
        root.Children.Add(made);
        Write(edit, root);
    }

    /// <summary>Adds a chapter behind this one, or as the first one in it. Without a path it is the last one.</summary>
    /// <param name="y">Where on the page as it is shown.</param>
    /// <returns>Its path.</returns>
    public static IReadOnlyList<int> Add(PdfFile.Edit edit, string title, PdfRef page, PageShape shape, double y, IReadOnlyList<int>? behind = null, bool isInside = false)
    {
        var root = Read(edit);
        var made = new Node(edit.Add(new PdfDict { ["Title"] = PdfString.Text(title), ["Dest"] = Target(page, shape, y) }));
        IReadOnlyList<int> path;
        if (behind is not { Count: > 0 })
        {
            path = [root.Children.Count];
            root.Children.Add(made);
        }
        else
        {
            var (parent, index) = Find(root, behind);
            if (isInside)
            {
                parent.Children[index].Children.Insert(0, made);
                parent.Children[index].IsOpen = true;
                path = [.. behind, 0];
            }
            else
            {
                parent.Children.Insert(index + 1, made);
                path = [.. behind.Take(behind.Count - 1), index + 1];
            }
        }

        Write(edit, root);
        return path;
    }

    /// <summary>Makes a chapter of every heading, behind those that are there.</summary>
    public static void AddAll(PdfFile.Edit edit, IReadOnlyList<Export.Heading> headings, IReadOnlyList<PdfRef> pages, Func<int, PageShape> shapeOf)
    {
        var root = Read(edit);
        var above = new List<(int Level, Node Node)>();
        foreach (var heading in headings)
        {
            var made = new Node(edit.Add(new PdfDict { ["Title"] = PdfString.Text(heading.Title), ["Dest"] = Target(pages[heading.Page], shapeOf(heading.Page), Math.Max(0, heading.Y - 8)) })) { IsOpen = false };
            above.RemoveAll(other => other.Level >= heading.Level);
            (above.Count > 0 ? above[^1].Node : root).Children.Add(made);
            above.Add((heading.Level, made));
        }

        Write(edit, root);
    }

    /// <summary>Behind the last chapter of the first level that begins before it, so that the list stays in order.</summary>
    /// <param name="outline">The chapters as they are now.</param>
    public static IReadOnlyList<int> AddInOrder(PdfFile.Edit edit, IReadOnlyList<Viewing.OutlineItem> outline, string title, PdfRef page, int number, PageShape shape, double y)
    {
        int before = -1;
        for (int i = 0; i < outline.Count; i++)
            if (outline[i].Page >= 0 && (outline[i].Page < number || outline[i].Page == number && (outline[i].Y ?? 0) <= y))
                before = i;
        var made = Add(edit, title, page, shape, y, before >= 0 ? [before] : null);
        // Before all others there is nothing to put it behind, so it goes up from the end.
        if (before < 0)
            while (Move(edit, made, ChapterMove.Up) is { } higher)
                made = higher;
        return made;
    }

    public static void Rename(PdfFile.Edit edit, IReadOnlyList<int> path, string title)
    {
        var (parent, index) = Find(Read(edit), path);
        edit.ChangeDict(parent.Children[index].Reference)["Title"] = PdfString.Text(title);
    }

    /// <summary>Lets a chapter lead somewhere else.</summary>
    public static void Aim(PdfFile.Edit edit, IReadOnlyList<int> path, PdfRef page, PageShape shape, double y)
    {
        var (parent, index) = Find(Read(edit), path);
        var dict = edit.ChangeDict(parent.Children[index].Reference);
        dict.Remove("A");
        dict["Dest"] = Target(page, shape, y);
    }

    /// <summary>Takes it out, with everything that is in it.</summary>
    public static void Delete(PdfFile.Edit edit, IReadOnlyList<int> path)
    {
        var root = Read(edit);
        var (parent, index) = Find(root, path);
        parent.Children.RemoveAt(index);
        Write(edit, root);
    }

    /// <summary>One place up or down, into the chapter above it, or out of the one it is in.</summary>
    /// <returns>Its new path, or null when it can't go there.</returns>
    public static IReadOnlyList<int>? Move(PdfFile.Edit edit, IReadOnlyList<int> path, ChapterMove where)
    {
        var root = Read(edit);
        var (parent, index) = Find(root, path);
        var node = parent.Children[index];
        int[] above = [.. path.Take(path.Count - 1)];
        IReadOnlyList<int>? to = null;
        switch (where)
        {
            case ChapterMove.Up when index > 0:
                parent.Children.RemoveAt(index);
                parent.Children.Insert(index - 1, node);
                to = [.. above, index - 1];
                break;
            case ChapterMove.Down when index + 1 < parent.Children.Count:
                parent.Children.RemoveAt(index);
                parent.Children.Insert(index + 1, node);
                to = [.. above, index + 1];
                break;
            case ChapterMove.In when index > 0:
                parent.Children.RemoveAt(index);
                parent.Children[index - 1].Children.Add(node);
                parent.Children[index - 1].IsOpen = true;
                to = [.. above, index - 1, parent.Children[index - 1].Children.Count - 1];
                break;
            case ChapterMove.Out when above.Length > 0:
                var (grand, at) = Find(root, above);
                parent.Children.RemoveAt(index);
                grand.Children.Insert(at + 1, node);
                to = [.. above.Take(above.Length - 1), at + 1];
                break;
        }

        if (to is not null)
            Write(edit, root);
        return to;
    }
}
