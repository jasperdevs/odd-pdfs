using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Export;

/// <summary>Finds tables by their text alone: words that stand below each other in several lines.</summary>
internal static class Tables
{
    private sealed class Column(RectD area)
    {
        public double Left = area.Left, Right = area.Right;
        public bool Touches(RectD other) => other.Left < Right && Left < other.Right;
    }

    /// <summary>Where tables are in these lines, from the top to the bottom.</summary>
    public static List<(int First, int Count, Table Table)> Find(List<Line> lines, List<PageMark> marks, int page, Func<Line, Line, bool>? isApart = null)
    {
        var found = new List<(int, int, Table)>();
        for (int i = 0; i + 1 < lines.Count; i++)
            if (lines[i].Pieces.Count > 1 && Grow(lines, i, marks, isApart, out var columns) is var end && end > i + 1 && Make(lines.GetRange(i, end - i), columns, marks, page) is { } table)
            {
                found.Add((i, end - i, table));
                i = end - 1;
            }

        return found;
    }

    /// <returns>The line after the last one of the table.</returns>
    private static int Grow(List<Line> lines, int first, List<PageMark> marks, Func<Line, Line, bool>? isApart, out List<Column> columns)
    {
        columns = [.. lines[first].Pieces.Select(piece => new Column(piece.Area))];
        var kept = Copy(columns);
        int end = first + 1;
        for (int i = first + 1; i < lines.Count; i++)
        {
            var (above, line) = (lines[i - 1], lines[i]);
            if (line.Area.Top - above.Area.Bottom > Math.Max(line.Size, above.Size) * 1.9 && !HaveCards(above, line, marks) || isApart?.Invoke(above, line) == true)
                break;
            bool fits = true;
            var now = Copy(columns);
            foreach (var piece in line.Pieces)
            {
                var own = now.Where(column => column.Touches(piece.Area)).ToList();
                if (own.Count > 1)
                    fits = false;
                else if (own.Count == 1)
                    (own[0].Left, own[0].Right) = (Math.Min(own[0].Left, piece.Area.Left), Math.Max(own[0].Right, piece.Area.Right));
                else if (line.Pieces.Count > 1)
                    now.Add(new Column(piece.Area));
                else
                    fits = false;
            }

            // Two columns can have grown into each other.
            fits &= !now.Any(a => now.Any(b => !ReferenceEquals(a, b) && a.Left < b.Right && b.Left < a.Right));
            if (!fits)
                break;
            columns = now;
            // A line with a single word in it may be a part of the table, or the text after it. The next one says which.
            bool isInner = line.Pieces.Count == 1 && !columns.MinBy(column => column.Left)!.Touches(line.Pieces[0].Area) && line.Area.Top - above.Area.Bottom < line.Size * 0.8;
            if (line.Pieces.Count > 1 || isInner)
                (end, kept) = (i + 1, Copy(columns));
        }

        columns = [.. kept.OrderBy(column => column.Left)];
        return end;
    }

    /// <summary>Each row can be on a card of its own, with room between them.</summary>
    private static bool HaveCards(Line above, Line below, List<PageMark> marks) => above.Pieces.Count > 1 && below.Pieces.Count > 1 && below.Baseline - above.Baseline < below.Size * 8
        && Card(above, marks) is { } first && Card(below, marks) is { } second && first != second && Math.Abs(first.Left - second.Left) < 1 && Math.Abs(first.Width - second.Width) < 1 && Math.Abs(first.Height - second.Height) < first.Height * 0.5;

    private static RectD? Card(Line line, List<PageMark> marks) =>
        marks.Where(mark => mark.Kind is DrawnKind.Area or DrawnKind.Drawing && mark.Area.Grow(1).Contains(line.Area.Middle) && mark.Area.Width > line.Area.Width && mark.Area.Height > line.Size).OrderBy(mark => mark.Area.Height).Select(mark => (RectD?)mark.Area).FirstOrDefault();

    private static List<Column> Copy(List<Column> columns) => [.. columns.Select(column => new Column(new RectD(column.Left, 0, column.Right, 0)))];

    private static Table? Make(List<Line> lines, List<Column> columns, List<PageMark> marks, int page)
    {
        var full = lines.Where(line => line.Pieces.Count > 1).ToList();
        if (full.Count < 2 || columns.Count < 2 || columns.Count == 2 && IsList(full))
            return null;
        // Few lines can stand like this by accident, so there the edges have to be exact.
        if (full.Count < 4 && columns.Count(column => IsStraight([.. full.SelectMany(line => line.Pieces).Where(piece => column.Touches(piece.Area)).Select(piece => piece.Area)])) < columns.Count)
            return null;
        // Words with wide gaps in a paragraph.
        if (full.Average(line => (double)line.Pieces.Count) < columns.Count * 0.4)
            return null;

        var area = lines.Select(line => line.Area).Aggregate((a, b) => a.Union(b));
        var rules = marks.Where(mark => mark.Kind == DrawnKind.Line && mark.Area.Width > area.Width * 0.5 && mark.Area.Middle.Y > area.Top - 12 && mark.Area.Middle.Y < area.Bottom + 12 && mark.Area.Left < area.Middle.X && mark.Area.Right > area.Middle.X).Select(mark => mark.Area.Middle.Y).ToList();
        var rows = new List<List<Line>>();
        bool HasRule(Line above, Line below) => rules.Any(at => at > above.Area.Middle.Y && at < below.Area.Middle.Y);
        int ruled = 0;
        var pitches = new List<double>();
        for (int i = 1; i < lines.Count; i++)
        {
            ruled += HasRule(lines[i - 1], lines[i]) ? 1 : 0;
            pitches.Add(lines[i].Baseline - lines[i - 1].Baseline);
        }

        bool hasRules = ruled >= 2 && ruled >= (lines.Count - 1) * 0.4;
        double usual = pitches.Order().ElementAt(pitches.Count * 3 / 4);
        for (int i = 0; i < lines.Count; i++)
        {
            // A row of names above the first line is a row of its own.
            bool isOther = i > 0 && lines[i].IsBold != lines[i - 1].IsBold && lines[i].Pieces.Count > 1 && lines[i - 1].Pieces.Count > 1;
            bool goesOn = i > 0 && !isOther && !HasRule(lines[i - 1], lines[i]) && (hasRules && pitches[i - 1] < lines[i].Size * 1.8 || lines[i].Pieces.Count < columns.Count && pitches[i - 1] < lines[i].Size * 1.4 && !columns[lines[i].IsRightToLeft ? ^1 : 0].Touches(lines[i].Area)
                || pitches[i - 1] < lines[i].Size * 1.35 && pitches[i - 1] < usual * 0.8);
            if (goesOn)
                rows[^1].Add(lines[i]);
            else
                rows.Add([lines[i]]);
        }

        if (rows.Count < 2)
            return null;
        var sides = columns.Select(column => SideOf([.. full.SelectMany(line => line.Pieces).Where(piece => column.Touches(piece.Area)).Select(piece => piece.Area)])).ToList();
        // The edge between two columns is in the middle of the gap.
        var edges = columns.Skip(1).Zip(columns, (right, left) => (left.Right + right.Left) / 2).Prepend(columns[0].Left).Append(columns[^1].Right).ToList();
        var made = rows.Select(row => new TableRow([.. columns.Select((column, at) =>
        {
            var own = row.SelectMany(line => line.Pieces).Where(piece => column.Touches(piece.Area)).ToList();
            var place = new RectD(column.Left, row[0].Area.Top, column.Right, row[^1].Area.Bottom);
            return new TableCell([.. Paragraphs.InCell(own, place, page).Select(paragraph => paragraph with { Side = sides[at] })], Fill: Grids.FillOf(marks, place, area.Grow(12)));
        })])).ToList();
        if (rules.Any(at => at > rows[0][0].Area.Middle.Y && at < rows[1][0].Area.Middle.Y) && !rules.Any(at => rows.Count > 2 && at > rows[1][0].Area.Middle.Y && at < rows[2][0].Area.Middle.Y))
            made[0] = made[0] with { IsHeader = true };
        return new Table { Area = area, Page = page, Rows = Grids.WithHeader(made), Widths = [.. edges.Skip(1).Zip(edges, (right, left) => right - left)], HasLines = rules.Count > 0 };
    }

    /// <summary>Its first column has nothing but bullets or numbers that go on, close to the text.</summary>
    private static bool IsList(List<Line> lines)
    {
        ListMarks.Found? before = null;
        foreach (var line in lines)
        {
            if (line.Pieces.Count != 2 || !ListMarks.IsBox(line.Text) && ListMarks.Read(line) is null || line.Pieces[1].Area.Left - line.Pieces[0].Area.Right > line.Size * 4)
                return false;
            if (ListMarks.IsBox(line.Text))
                continue;
            if (ListMarks.Read(line) is not { } mark || mark.Length <= line.Pieces[0].Text.Length)
                return false;
            // Another list can begin where the one before it ends.
            if (mark.Kind != ListKind.Bullet && mark.Number != 1 && before is not null && !ListMarks.Follows(mark, before))
                return false;
            before = mark;
        }

        return true;
    }

    private static double Spread(IEnumerable<double> places)
    {
        var all = places.Order().ToList();
        return all[^1] - all[0];
    }

    private static bool IsStraight(List<RectD> areas) => areas.Count < 2 || Spread(areas.Select(area => area.Left)) < 3 || Spread(areas.Select(area => area.Right)) < 3 || Spread(areas.Select(area => area.Middle.X)) < 3;

    /// <summary>Numbers mostly end at the same place, and words begin there. The name of the column may do neither.</summary>
    private static TextSide SideOf(List<RectD> areas)
    {
        if (areas.Count < 2)
            return TextSide.Start;
        var body = areas.Count > 2 ? areas[1..] : areas;
        double left = Spread(body.Select(area => area.Left)), right = Spread(body.Select(area => area.Right)), middle = Spread(body.Select(area => area.Middle.X));
        return left < 2 || body.Count < 2 ? TextSide.Start : right < 2 ? TextSide.End : middle < 2 ? TextSide.Center : right < left * 0.3 ? TextSide.End : TextSide.Start;
    }
}
