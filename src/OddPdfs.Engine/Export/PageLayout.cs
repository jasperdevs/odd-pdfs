using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Export;

/// <summary>A page as somebody reads it: headings, paragraphs, lists, tables, and pictures, one after the other.</summary>
public sealed class PageLayout
{
    /// <summary>Counted from 0.</summary>
    public required int Page { get; init; }

    /// <summary>In points, as the page is shown.</summary>
    public required double Width { get; init; }
    public required double Height { get; init; }
    public required IReadOnlyList<Block> Blocks { get; init; }

    /// <summary>There is no text on it, only a picture, as on a scanned page.</summary>
    public bool IsPicture { get; init; }

    /// <summary>What it begins with was put behind the text of the page before it, because it goes on there.</summary>
    internal bool GoesOn { get; init; }

    /// <summary>There was nothing on it to begin with.</summary>
    internal bool IsEmpty { get; init; }

    /// <summary>A single page. What repeats on other pages, and how large a heading is there, is not known then.</summary>
    /// <exception cref="PdfFormatException" />
    public static PageLayout Read(PdfView view, int page) => DocumentLayout.Read(view, [page], new ExportOptions { KeepHeaders = true }).Pages[0];

    /// <summary>The rows of a selection with their cells, for copying it as a table. A text that is no table has one cell in each row.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> TableOf(PageText text, int start, int length)
    {
        var lines = Line.Of(PageReader.Pieces(text, start, length));
        var rows = new List<IReadOnlyList<string>>();
        int at = 0;
        foreach (var (first, count, table) in Tables.Find(lines, [], 0))
        {
            Rest(first);
            rows.AddRange(table.Texts());
            at = first + count;
        }

        Rest(lines.Count);
        int most = rows.Count == 0 ? 0 : rows.Max(row => row.Count);
        return [.. rows.Select(row => row.Count == most || row.Count == 1 ? row : [.. row, .. Enumerable.Repeat("", most - row.Count)])];

        void Rest(int end)
        {
            for (; at < end; at++)
                rows.Add([.. lines[at].Pieces.Select(piece => piece.Text.Trim())]);
        }
    }

    /// <param name="withPictures">Without them, the words of a chart are kept as text.</param>
    internal static PageLayout Of(PageParts parts, bool withPictures)
    {
        PageLayout Made(IReadOnlyList<Block> blocks) => new() { Page = parts.Page, Width = parts.Width, Height = parts.Height, Blocks = blocks, IsPicture = parts.IsPicture, IsEmpty = blocks.Count == 0 };
        var page = new RectD(0, 0, parts.Width, parts.Height);
        if (parts.IsPicture)
            return Made([new Picture { Area = page, Page = parts.Page, HasOwnText = true, IsWholePage = true }]);
        var pieces = parts.Pieces.ToList();
        var tables = Grids.Find(parts, pieces);
        var pictures = withPictures ? Drawings.Find(parts, pieces, tables) : [];
        var items = pieces.Select(piece => new Item(piece.Area, piece, null)).Concat(tables.Select(table => new Item(table.Area, null, table))).Concat(pictures.Select(picture => new Item(picture.Area, null, picture))).ToList();
        var blocks = new List<Block>();
        if (items.Count > 0)
        {
            var bounds = items.Where(item => item.Block is not Picture || pieces.Count == 0).Select(item => item.Area).DefaultIfEmpty(page).Aggregate((a, b) => a.Union(b)).Intersect(page);
            bool isFromTheRight = pieces.Sum(piece => piece.IsRightToLeft ? 1 : -1) > 0;
            foreach (var (some, around) in Columns.Order(items, bounds, isFromTheRight))
                DocumentLayout.Add(blocks, InOrder(some, around, parts));
        }

        // Words that are turned have no place between the others.
        foreach (var turned in parts.Turned)
            blocks.Add(new Paragraph { Area = turned.Area, Page = parts.Page, Runs = turned.Runs, IsRightToLeft = turned.IsRightToLeft });
        return Made(blocks);
    }

    /// <summary>One column, from the top to the bottom.</summary>
    private static List<Block> InOrder(List<Item> items, RectD bounds, PageParts parts)
    {
        var lines = Line.Of(items.Where(item => item.Piece is not null).Select(item => item.Piece!));
        var others = items.Where(item => item.Block is not null).Select(item => item.Block!).OrderBy(block => block.Area.Top).ToList();
        var dots = Drawings.Dots(parts.Marks);
        bool IsApart(Line above, Line below) => others.Any(block => block.Area.Middle.Y > above.Area.Middle.Y && block.Area.Middle.Y < below.Area.Middle.Y);
        foreach (var (first, count, table) in Tables.Find(lines, parts.Marks, parts.Page, IsApart).AsEnumerable().Reverse())
        {
            others.Add(table);
            lines.RemoveRange(first, count);
        }

        var blocks = new List<Block>();
        int at = 0;
        foreach (var block in others.OrderBy(block => block.Area.Top))
        {
            // Text beside a picture comes first when it begins further up.
            int end = at;
            while (end < lines.Count && (lines[end].Area.Middle.Y < block.Area.Top || lines[end].Area.Top < block.Area.Top && lines[end].Area.Touches(block.Area)))
                end++;
            blocks.AddRange(Paragraphs.Build(lines.GetRange(at, end - at), bounds, parts.Page, dots));
            blocks.Add(block);
            at = end;
        }

        blocks.AddRange(Paragraphs.Build(lines.GetRange(at, lines.Count - at), bounds, parts.Page, dots));
        return blocks;
    }
}

/// <summary>Something that has a place on the page: a piece of text, or a block that is already whole.</summary>
internal sealed record Item(RectD Area, Piece? Piece, Block? Block);

/// <summary>Finds columns, so that one is read after the other and not line by line across both.</summary>
internal static class Columns
{
    private sealed record Band(List<Item> Left, List<Item> Right, double Top, double Bottom, double Score);

    /// <returns>Groups of items in the order they are read, with the place that each group could fill.</returns>
    public static List<(List<Item> Items, RectD Bounds)> Order(List<Item> items, RectD bounds, bool isFromTheRight)
    {
        var all = new List<(List<Item>, RectD)>();
        Split(items, bounds, 0);
        return all;

        void Split(List<Item> some, RectD around, int depth)
        {
            if (some.Count == 0)
                return;
            if (depth > 12 || Best(some) is not { } band)
            {
                all.Add((some, around));
                return;
            }

            var inside = band.Left.Concat(band.Right).ToHashSet();
            double middle = (band.Top + band.Bottom) / 2;
            var (above, below) = (some.Where(item => !inside.Contains(item) && item.Area.Middle.Y < middle).ToList(), some.Where(item => !inside.Contains(item) && item.Area.Middle.Y >= middle).ToList());
            var (left, right) = (AreaOf(band.Left), AreaOf(band.Right));
            Split(above, around, depth + 1);
            Action[] sides = [() => Split(band.Left, around with { Top = left.Top, Bottom = left.Bottom, Left = Math.Min(around.Left, left.Left), Right = left.Right }, depth + 1), () => Split(band.Right, around with { Top = right.Top, Bottom = right.Bottom, Left = right.Left, Right = Math.Max(right.Right, around.Right) }, depth + 1)];
            sides[isFromTheRight ? 1 : 0]();
            sides[isFromTheRight ? 0 : 1]();
            Split(below, around, depth + 1);
        }
    }

    private static RectD AreaOf(List<Item> items) => items.Select(item => item.Area).Aggregate((a, b) => a.Union(b));

    private static Band? Best(List<Item> items)
    {
        if (items.Count < 4)
            return null;
        // Every gap between two neighbors can be the one between two columns.
        var places = new SortedSet<int>();
        foreach (var item in items)
        {
            double nearest = double.MaxValue;
            foreach (var other in items)
                if (other.Area.Left >= item.Area.Right && other.Area.Left < nearest && other.Area.Top < item.Area.Bottom && item.Area.Top < other.Area.Bottom)
                    nearest = other.Area.Left;
            if (nearest < double.MaxValue && nearest - item.Area.Right >= 5)
                places.Add((int)Math.Round((nearest + item.Area.Right) / 2 / 3));
        }

        Band? best = null;
        var ordered = items.OrderBy(item => item.Area.Top).ToList();
        foreach (int place in places.Count > 60 ? places.Where((_, index) => index % (places.Count / 60 + 1) == 0) : places)
        {
            double x = place * 3;
            var (left, right) = (new List<Item>(), new List<Item>());
            double full = double.MinValue;
            foreach (var item in ordered)
            {
                if (item.Area.Left < x && item.Area.Right > x)
                {
                    End(item.Area.Top);
                    full = item.Area.Bottom;
                    continue;
                }

                // The bullet of a line that goes over both columns, for one, belongs to that line.
                if (item.Area.Middle.Y < full)
                    continue;
                (item.Area.Middle.X < x ? left : right).Add(item);
            }

            End(null);

            void End(double? barrier)
            {
                if (Check(left, right, barrier is not null) is { } band && (best is null || band.Score > best.Score))
                    best = band;
                (left, right) = ([], []);
            }
        }

        return best;
    }

    private static Band? Check(List<Item> left, List<Item> right, bool hasMoreBelow)
    {
        if (left.Count == 0 || right.Count == 0)
            return null;
        // Only the part where both are. What is alone above or below that belongs to neither.
        double top = Math.Max(left.Min(item => item.Area.Top), right.Min(item => item.Area.Top)), bottom = Math.Min(left.Max(item => item.Area.Bottom), right.Max(item => item.Area.Bottom));
        if (bottom <= top)
            return null;
        if (hasMoreBelow)
            (left, right) = (Trim(left, bottom), Trim(right, bottom));
        var (rowsLeft, rowsRight) = (Rows(left), Rows(right));
        double gap = right.Min(item => item.Area.Left) - left.Max(item => item.Area.Right);
        if (gap < 5)
            return null;
        double Height(List<Item> some) => some.Max(item => item.Area.Bottom) - some.Min(item => item.Area.Top);
        var band = new Band(left, right, Math.Min(left.Min(item => item.Area.Top), right.Min(item => item.Area.Top)), Math.Max(left.Max(item => item.Area.Bottom), right.Max(item => item.Area.Bottom)), Math.Min(Height(left), Height(right)) + Math.Min(gap, 30) / 10);

        // Text beside a picture or a table.
        bool IsBlock(List<Item> side) => side.All(item => item.Block is not null);
        if (IsBlock(left) || IsBlock(right))
            return !(IsBlock(left) && IsBlock(right)) && (IsBlock(left) ? rowsRight : rowsLeft).Count >= 2 ? band : null;
        if (rowsLeft.Count < 3 || rowsRight.Count < 3)
            return null;
        // The lines of a table stand beside each other. Those of two columns do too, but they are long.
        var (few, many) = rowsLeft.Count <= rowsRight.Count ? (rowsLeft, rowsRight) : (rowsRight, rowsLeft);
        double beside = few.Count(row => many.Any(other => Math.Abs(other - row) < 1.5)) / (double)few.Count;
        double Letters(List<Item> side) => side.Where(item => item.Piece is not null).Select(item => (double)item.Piece!.Text.Length).DefaultIfEmpty().Average();
        double least = Math.Min(Letters(left), Letters(right));
        return beside < 0.6 ? least >= 4 && (least >= 10 || beside < 0.3) ? band : null : least >= 22 ? band : null;
    }

    /// <summary>A heading of what comes next can stand below one of the columns, with some paper between them.</summary>
    private static List<Item> Trim(List<Item> side, double bottom)
    {
        var ordered = side.OrderBy(item => item.Area.Top).ToList();
        for (int i = ordered.Count - 1; i > 0 && i >= ordered.Count - 3; i--)
            if (ordered[i].Area.Top > bottom && ordered[i].Area.Top - ordered[i - 1].Area.Bottom > ordered[i].Area.Height * 0.9)
                return ordered[..i];
        return side;
    }

    private static List<double> Rows(List<Item> side)
    {
        var rows = new List<double>();
        foreach (double at in side.Select(item => item.Piece?.Baseline ?? item.Area.Bottom).Order())
            if (rows.Count == 0 || at - rows[^1] > 3)
                rows.Add(at);
        return rows;
    }
}
