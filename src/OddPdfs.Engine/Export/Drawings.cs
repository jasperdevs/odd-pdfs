using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Export;

/// <summary>Finds photos, and the charts and logos that are made of many lines and areas.</summary>
internal static class Drawings
{
    /// <summary>Takes the words of a chart out of the pieces, because they are a part of its picture.</summary>
    public static List<Picture> Find(PageParts parts, List<Piece> pieces, List<Table> tables)
    {
        var page = new RectD(0, 0, parts.Width, parts.Height);
        var found = Photos(parts, page, pieces);
        found.AddRange(Charts(parts, pieces, [.. tables.Select(table => table.Area)], [.. found.Select(picture => picture.Area)]));
        return found;
    }

    private static List<Picture> Photos(PageParts parts, RectD page, List<Piece> pieces)
    {
        var areas = new List<RectD>();
        foreach (var mark in parts.Marks.Where(mark => mark.Kind == DrawnKind.Picture && mark.Area is { Width: >= 9, Height: >= 9 }))
        {
            var area = mark.Area;
            // Some programs cut a picture into strips, and others draw a photo over its shadow.
            for (int i = areas.Count - 1; i >= 0; i--)
                if (area.Grow(0.6).Touches(areas[i]) && (IsStrip(area, areas[i]) || Share(area, areas[i]) > 0.7))
                {
                    area = area.Union(areas[i]);
                    areas.RemoveAt(i);
                }

            areas.Add(area);
        }

        // Paper that was scanned lies behind its text, and a text that somebody can change is worth more.
        int letters = pieces.Sum(piece => piece.Text.Length);
        areas.RemoveAll(area => Share(area, page) > 0.85 && area.Width * area.Height > page.Width * page.Height * 0.8 && letters > 200);
        return [.. areas.Select(area => new Picture { Area = area, Page = parts.Page })];
    }

    private static bool IsStrip(RectD a, RectD b) => Math.Abs(a.Left - b.Left) < 1 && Math.Abs(a.Right - b.Right) < 1 || Math.Abs(a.Top - b.Top) < 1 && Math.Abs(a.Bottom - b.Bottom) < 1;

    /// <summary>How much of the smaller one is on the other.</summary>
    private static double Share(RectD a, RectD b)
    {
        var both = a.Intersect(b);
        return both.IsEmpty ? 0 : both.Width * both.Height / Math.Min(a.Width * a.Height, b.Width * b.Height);
    }

    private static List<Picture> Charts(PageParts parts, List<Piece> pieces, List<RectD> tables, List<RectD> photos)
    {
        // What is drawn near each other belongs together. The page is laid out in small squares, so that ten thousand strokes take no longer than ten.
        const double square = 5;
        int columns = (int)(parts.Width / square) + 1, rows = (int)(parts.Height / square) + 1;
        if (columns * rows > 1_000_000 || !parts.Marks.Any(mark => mark.Kind is DrawnKind.Drawing or DrawnKind.Area))
            return [];
        var isUsed = new bool[columns * rows];
        var marks = new List<PageMark>();
        double paper = parts.Width * parts.Height;
        foreach (var mark in parts.Marks)
        {
            var area = mark.Area;
            if (mark.Kind == DrawnKind.Picture || mark.Kind == DrawnKind.Area && (Grids.IsWhite(mark.Color) || area.Width * area.Height > paper * 0.6) || area.Width > parts.Width * 0.95 || area.Height > parts.Height * 0.95
                || area.Middle.X < 0 || area.Middle.Y < 0 || area.Middle.X > parts.Width || area.Middle.Y > parts.Height || tables.Any(table => table.Grow(3).Contains(area.Middle)) || photos.Any(photo => photo.Contains(area.Middle)))
                continue;
            if (mark.Kind != DrawnKind.Line && IsBehindText(area, pieces))
                continue;
            marks.Add(mark);
            for (int y = Row(area.Top); y <= Row(area.Bottom); y++)
                for (int x = Column(area.Left); x <= Column(area.Right); x++)
                    isUsed[y * columns + x] = true;
        }

        var group = new int[isUsed.Length];
        int groups = 0;
        var next = new Stack<int>();
        for (int i = 0; i < isUsed.Length; i++)
        {
            if (!isUsed[i] || group[i] != 0)
                continue;
            group[i] = ++groups;
            next.Push(i);
            while (next.TryPop(out int at))
                for (int y = Math.Max(0, at / columns - 1); y <= Math.Min(rows - 1, at / columns + 1); y++)
                    for (int x = Math.Max(0, at % columns - 1); x <= Math.Min(columns - 1, at % columns + 1); x++)
                        if (isUsed[y * columns + x] && group[y * columns + x] == 0)
                        {
                            group[y * columns + x] = groups;
                            next.Push(y * columns + x);
                        }
        }

        var sizes = pieces.Select(piece => piece.Size).Order().ToList();
        double usual = sizes.Count == 0 ? 10 : sizes[sizes.Count / 2];
        var found = new List<Picture>();
        foreach (var some in marks.GroupBy(mark => group[Row(mark.Area.Middle.Y) * columns + Column(mark.Area.Middle.X)]))
        {
            var area = some.Select(mark => mark.Area).Aggregate((a, b) => a.Union(b));
            bool isDrawn = some.Any(mark => mark.Kind == DrawnKind.Drawing && mark.Area is { Width: > 5, Height: > 5 }) || some.Count(mark => mark.Kind == DrawnKind.Area) >= 3;
            if (!isDrawn || area.Width < 20 || area.Height < 20 || area.Width * area.Height < 900)
                continue;
            // The names at the axes are around it, and a second look finds what is beside those.
            var words = new List<Piece>();
            for (int round = 0; round < 2; round++)
            {
                var around = area.Grow(round == 0 ? 9 : 2);
                foreach (var piece in pieces)
                    if (!words.Contains(piece) && (area.Contains(piece.Area.Middle) || piece.Text.Length <= 24 && piece.Size <= usual * 1.1 && piece.Area.Touches(around)))
                        words.Add(piece);
                area = words.Select(word => word.Area).Aggregate(area, (a, b) => a.Union(b));
            }

            // A text with something drawn around it stays a text.
            if (words.Sum(word => word.Text.Length) > 500 || words.Any(word => word.Text.Length > 60))
                continue;
            pieces.RemoveAll(words.Contains);
            found.Add(new Picture { Area = area.Grow(1.5).Intersect(new RectD(0, 0, parts.Width, parts.Height)), Page = parts.Page, HasOwnText = words.Count > 0 });
        }

        return found;

        int Row(double y) => Math.Clamp((int)(y / square), 0, rows - 1);
        int Column(double x) => Math.Clamp((int)(x / square), 0, columns - 1);
    }

    /// <summary>A card, a button, or a marker under words.</summary>
    private static bool IsBehindText(RectD area, List<Piece> pieces)
    {
        double text = 0;
        foreach (var piece in pieces)
            if (area.Contains(piece.Area.Middle))
            {
                // A long sentence, or a few words on something as wide as a line.
                if (piece.Text.Length > 30 || area.Width > area.Height * 3 && piece.Size > area.Height * 0.15 && piece.Text.Any(char.IsLetter))
                    return true;
                text += piece.Area.Width * piece.Area.Height;
            }

        return text > area.Width * area.Height * 0.15;
    }

    /// <summary>Browsers draw the dots of a list instead of writing them.</summary>
    public static List<RectD> Dots(List<PageMark> marks) =>
        [.. marks.Where(mark => mark.Kind is DrawnKind.Drawing or DrawnKind.Area && mark.Area is { Width: >= 1.5 and <= 9 } area && Math.Abs(area.Width - area.Height) < 1.5).Select(mark => mark.Area)];
}
