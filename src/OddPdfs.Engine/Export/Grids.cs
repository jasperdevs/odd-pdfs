using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Export;

/// <summary>Tables that have lines around their cells. The lines say more about them than the text does.</summary>
internal static class Grids
{
    private const double Near = 3;

    /// <summary>A line across or down: where it is, and from where to where it goes.</summary>
    private sealed record Rule(double At, double From, double To);

    private sealed class Net
    {
        public readonly List<Rule> Across = [], Down = [];
    }

    /// <summary>Takes the text that is in tables out of the pieces.</summary>
    public static List<Table> Find(PageParts parts, List<Piece> pieces)
    {
        var tables = new List<Table>();
        foreach (var net in Nets(parts.Marks))
        {
            var xs = Places(net.Down.Select(rule => rule.At), net.Across);
            var ys = Places(net.Across.Select(rule => rule.At), net.Down);
            if (xs.Count < 3 || ys.Count < 3 || (xs.Count - 1) * (ys.Count - 1) > 20_000)
                continue;
            var area = new RectD(xs[0], ys[0], xs[^1], ys[^1]);
            var inside = pieces.Where(piece => area.Grow(1).Contains(piece.Area.Middle)).ToList();
            if (Make(net, xs, ys, area, inside, parts) is not { } table)
                continue;
            tables.Add(table);
            pieces.RemoveAll(inside.Contains);
        }

        return tables;
    }

    private static List<Net> Nets(List<PageMark> marks)
    {
        var lines = marks.Where(mark => mark.Kind == DrawnKind.Line).Select(mark => mark.Area).ToList();
        var across = Join(lines.Where(line => line.Width > line.Height).Select(line => new Rule(line.Middle.Y, line.Left, line.Right)));
        var down = Join(lines.Where(line => line.Height > line.Width).Select(line => new Rule(line.Middle.X, line.Top, line.Bottom)));
        var nets = new List<Net>();
        var of = new Net?[across.Count];
        foreach (var rule in down)
        {
            Net? mine = null;
            for (int i = 0; i < across.Count; i++)
            {
                var other = across[i];
                if (rule.At < other.From - Near || rule.At > other.To + Near || other.At < rule.From - Near || other.At > rule.To + Near)
                    continue;
                if (of[i] is not { } its)
                {
                    if (mine is null)
                        nets.Add(mine = new Net());
                    mine.Across.Add(other);
                    of[i] = mine;
                }
                else if (mine is null)
                    mine = its;
                else if (!ReferenceEquals(mine, its))
                {
                    mine.Across.AddRange(its.Across);
                    mine.Down.AddRange(its.Down);
                    nets.Remove(its);
                    for (int k = 0; k < of.Length; k++)
                        if (ReferenceEquals(of[k], its))
                            of[k] = mine;
                }
            }

            mine?.Down.Add(rule);
        }

        return nets;
    }

    /// <summary>Many programs draw a line for each cell. Together they are one.</summary>
    private static List<Rule> Join(IEnumerable<Rule> rules)
    {
        var joined = new List<Rule>();
        var level = new List<Rule>();
        double at = double.NaN;
        foreach (var rule in rules.OrderBy(rule => rule.At))
        {
            if (level.Count > 0 && rule.At - at > 1)
                End();
            if (level.Count == 0)
                at = rule.At;
            level.Add(rule);
        }

        End();
        return joined;

        void End()
        {
            Rule? now = null;
            foreach (var rule in level.OrderBy(rule => rule.From))
            {
                if (now is not null && rule.From <= now.To + Near)
                {
                    now = now with { To = Math.Max(now.To, rule.To) };
                    continue;
                }

                if (now is not null)
                    joined.Add(now);
                now = rule;
            }

            if (now is not null)
                joined.Add(now);
            level.Clear();
        }
    }

    /// <summary>Where the columns or rows begin and end. A table may have no line at its sides, but the other lines end there.</summary>
    private static List<double> Places(IEnumerable<double> at, List<Rule> others)
    {
        var places = new List<double>();
        foreach (double place in at.Append(others.Min(rule => rule.From)).Append(others.Max(rule => rule.To)).Order())
            if (places.Count == 0 || place - places[^1] > Near)
                places.Add(place);
        return places;
    }

    private static Table? Make(Net net, List<double> xs, List<double> ys, RectD area, List<Piece> inside, PageParts parts)
    {
        ys = WithRowsOf(inside, xs, ys);
        int columns = xs.Count - 1, rows = ys.Count - 1;
        var cells = new List<Piece>[rows, columns];
        int Index(List<double> places, double at) => Math.Clamp(places.FindLastIndex(place => place <= at), 0, places.Count - 2);
        foreach (var piece in inside)
            (cells[Index(ys, piece.Area.Middle.Y), Index(xs, piece.Area.Middle.X)] ??= []).Add(piece);
        int filled = cells.Cast<List<Piece>?>().Count(cell => cell is not null);
        if (filled < 2 || filled < rows * columns * 0.15 || Enumerable.Range(0, columns).Count(column => Enumerable.Range(0, rows).Any(row => cells[row, column] is not null)) < 2)
            return null;

        // Cells without a line between them are one, unless their text says that they are not.
        bool HasDown(int row, int column) => net.Down.Any(rule => Math.Abs(rule.At - xs[column]) <= Near && rule.From - 1 <= (ys[row] + ys[row + 1]) / 2 && rule.To + 1 >= (ys[row] + ys[row + 1]) / 2);
        bool HasAcross(int row, int column) => net.Across.Any(rule => Math.Abs(rule.At - ys[row]) <= Near && rule.From - 1 <= (xs[column] + xs[column + 1]) / 2 && rule.To + 1 >= (xs[column] + xs[column + 1]) / 2);
        var owner = new (int Row, int Column, int Rows, int Columns)?[rows, columns];
        for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                if (owner[row, column] is not null)
                    continue;
                int wide = 1, high = 1;
                while (column + wide < columns && owner[row, column + wide] is null && !HasDown(row, column + wide) && !(cells[row, column + wide] is not null && Enumerable.Range(column, wide).Any(at => cells[row, at] is not null) && !Crosses(row, column + wide)))
                    wide++;
                while (row + high < rows && Enumerable.Range(column, wide).All(at => !HasAcross(row + high, at) && owner[row + high, at] is null)
                    && Enumerable.Range(column + 1, wide - 1).All(at => !HasDown(row + high, at))
                    && !(Enumerable.Range(column, wide).Any(at => cells[row + high, at] is not null) && Enumerable.Range(row, high).Any(up => Enumerable.Range(column, wide).Any(at => cells[up, at] is not null)) && !IsOneRow(ys, row, high)))
                    high++;
                for (int r = 0; r < high; r++)
                    for (int c = 0; c < wide; c++)
                        owner[row + r, column + c] = (row, column, high, wide);
            }

        bool Crosses(int row, int column) => inside.Any(piece => piece.Area.Middle.Y > ys[row] && piece.Area.Middle.Y < ys[row + 1] && piece.Area.Left < xs[column] - Near && piece.Area.Right > xs[column] + Near);

        var made = new List<TableRow>();
        for (int row = 0; row < rows; row++)
        {
            var line = new List<TableCell>();
            for (int column = 0; column < columns;)
            {
                var (top, left, high, wide) = owner[row, column]!.Value;
                var place = new RectD(xs[left], ys[top], xs[left + wide], ys[top + high]);
                if (top != row)
                    line.Add(new TableCell([], wide, IsBelow: true));
                else
                {
                    var own = new List<Piece>();
                    for (int r = 0; r < high; r++)
                        for (int c = 0; c < wide; c++)
                            if (cells[row + r, column + c] is { } some)
                                own.AddRange(some);
                    line.Add(new TableCell(Paragraphs.InCell(own, place, parts.Page), wide, Fill: FillOf(parts.Marks, place, area)));
                }

                column += wide;
            }

            made.Add(new TableRow(line));
        }

        // Everything in one cell is a frame and no table.
        if (made.Sum(row => row.Cells.Count(cell => !cell.IsBelow)) < 3)
            return null;
        return new Table { Area = area, Page = parts.Page, Rows = WithHeader(made), Widths = [.. xs.Skip(1).Zip(xs, (right, left) => right - left)], HasLines = true };
    }

    private static bool IsOneRow(List<double> ys, int row, int high) => ys[row + high] - ys[row] < 4;

    /// <summary>Some tables have lines around everything and between the columns, but none between the rows.</summary>
    private static List<double> WithRowsOf(List<Piece> inside, List<double> xs, List<double> ys)
    {
        var all = new List<double> { ys[0] };
        for (int row = 0; row + 1 < ys.Count; row++)
        {
            var columns = inside.Where(piece => piece.Area.Middle.Y > ys[row] && piece.Area.Middle.Y < ys[row + 1]).GroupBy(piece => xs.FindLastIndex(place => place <= piece.Area.Middle.X))
                .Select(column => column.OrderBy(piece => piece.Baseline).Aggregate(new List<Piece>(), (lines, piece) =>
                {
                    if (lines.Count == 0 || piece.Baseline - lines[^1].Baseline > 2)
                        lines.Add(piece);
                    return lines;
                })).ToList();
            var most = columns.MaxBy(column => column.Count);
            // Two or three lines can be a long text in a cell. More of them, side by side in nearly every column, are rows.
            if (most is { Count: >= 4 } && columns.Count >= 2 && columns.Count(column => column.Count >= most.Count * 0.7 && column.All(piece => most.Any(other => Math.Abs(other.Baseline - piece.Baseline) < 2))) >= Math.Max(2, (xs.Count - 1) * 0.6))
                for (int i = 1; i < most.Count; i++)
                    all.Add((most[i - 1].Area.Bottom + most[i].Area.Top) / 2);
            all.Add(ys[row + 1]);
        }

        return all;
    }

    /// <summary>What was painted last over the place of the cell.</summary>
    internal static int? FillOf(List<PageMark> marks, RectD cell, RectD table)
    {
        double most = table.Width * table.Height * 1.2;
        for (int i = marks.Count - 1; i >= 0; i--)
        {
            var (kind, area, color) = marks[i];
            if (kind == DrawnKind.Area && area.Contains(cell.Middle) && area.Width * area.Height <= most && area.Width >= cell.Width * 0.8 && area.Height >= cell.Height * 0.7)
                return IsWhite(color) ? null : color;
        }

        return null;
    }

    internal static bool IsWhite(int color) => (color >> 16 & 255) > 250 && (color >> 8 & 255) > 250 && (color & 255) > 250;

    /// <summary>The first row says what is in the columns when it looks different from the next one.</summary>
    internal static List<TableRow> WithHeader(List<TableRow> rows)
    {
        if (rows.Count < 2)
            return rows;
        bool IsBold(TableRow row) => row.Cells.SelectMany(cell => cell.Paragraphs).SelectMany(paragraph => paragraph.Runs).ToList() is { Count: > 0 } runs && runs.All(run => run.IsBold);
        int? FillIn(TableRow row) => row.Cells.All(cell => cell.Fill == row.Cells[0].Fill) ? row.Cells[0].Fill : null;
        if (IsBold(rows[0]) && !IsBold(rows[1]) || FillIn(rows[0]) is { } fill && FillIn(rows[1]) != fill && (rows.Count < 3 || FillIn(rows[2]) != fill))
            rows[0] = rows[0] with { IsHeader = true };
        return rows;
    }
}
