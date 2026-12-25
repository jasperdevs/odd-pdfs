namespace OddPdfs.Engine.Export;

/// <summary>Letters that look the same.</summary>
/// <param name="Size">In points.</param>
/// <param name="Font">The family, such as Arial. Empty when the file does not say.</param>
/// <param name="Color">Red, green, and blue in one number.</param>
/// <param name="Address">Where a link on it goes.</param>
/// <param name="Raised">1 for a small letter above the line, such as the number of a footnote, and -1 for one below it.</param>
public sealed record TextRun(string Text, bool IsBold, bool IsItalic, double Size, string Font, int Color, string? Address, int Raised)
{
    internal bool LooksLike(TextRun other) => IsBold == other.IsBold && IsItalic == other.IsItalic && Size == other.Size && Font == other.Font && Color == other.Color && Address == other.Address && Raised == other.Raised;
}

/// <summary>A part of a page that is read as a whole.</summary>
public abstract record Block
{
    /// <summary>On the page as it is shown.</summary>
    public required RectD Area { get; init; }

    /// <summary>Counted from 0.</summary>
    public required int Page { get; init; }
}

/// <summary>Start is the left side, and the right side for text from right to left.</summary>
public enum TextSide { Start, Center, End, Both }

public enum ListKind { Bullet, Number, SmallLetter, LargeLetter, SmallRoman }

/// <param name="Level">0 for a list, 1 for one inside of it.</param>
/// <param name="Around">How the number is written, such as "%." or "(%)".</param>
public sealed record ListMark(ListKind Kind, int Level, int Number, string Around);

public sealed record Paragraph : Block
{
    public required IReadOnlyList<TextRun> Runs { get; init; }

    /// <summary>1 to 3 for a heading, and 0 for everything else.</summary>
    public int Level { get; init; }

    /// <summary>Its bullet or number, which is not a part of the text.</summary>
    public ListMark? Mark { get; init; }
    public TextSide Side { get; init; }
    public bool IsRightToLeft { get; init; }

    /// <summary>How far it is moved in, in points. The first line has its own distance on top of that.</summary>
    public double Indent { get; init; }
    public double FirstLine { get; init; }

    /// <summary>Empty paper above it, more than there is between two lines.</summary>
    internal double Gap { get; init; }

    /// <summary>From one line to the next, or 0 when there is only one.</summary>
    internal double Pitch { get; init; }
    internal int Lines { get; init; } = 1;

    /// <summary>Dots lead to what comes after the tab, as in a table of contents.</summary>
    internal bool HasDots { get; init; }

    public string Text => string.Concat(Runs.Select(run => run.Text));

    /// <summary>The size of most of its letters.</summary>
    public double Size => Runs.Count == 0 ? 0 : Runs.GroupBy(run => run.Size).MaxBy(same => same.Sum(run => run.Text.Length))!.Key;
}

/// <param name="Columns">How many columns it covers.</param>
/// <param name="IsBelow">It belongs to the cell above it, which goes on.</param>
/// <param name="Fill">The color behind it, or null for paper.</param>
public sealed record TableCell(IReadOnlyList<Paragraph> Paragraphs, int Columns = 1, bool IsBelow = false, int? Fill = null)
{
    /// <summary>In one line.</summary>
    public string Text => string.Join(' ', Paragraphs.Select(paragraph => paragraph.Text.Replace('\t', ' ').Trim()).Where(text => text.Length > 0));
}

/// <param name="IsHeader">It says what is in the columns.</param>
public sealed record TableRow(IReadOnlyList<TableCell> Cells, bool IsHeader = false);

public sealed record Table : Block
{
    public required IReadOnlyList<TableRow> Rows { get; init; }

    /// <summary>In points.</summary>
    public required IReadOnlyList<double> Widths { get; init; }
    public bool HasLines { get; init; }

    /// <summary>With an empty text for each further column that a cell covers, so that all rows are equally long.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Texts() =>
        [.. Rows.Select(row => (IReadOnlyList<string>)[.. row.Cells.SelectMany(cell => Enumerable.Repeat("", cell.Columns - 1).Prepend(cell.IsBelow ? "" : cell.Text))])];
}

/// <summary>A photo, a drawing, or a whole page that is one.</summary>
public sealed record Picture : Block
{
    /// <summary>The words on it are only here: those of a chart, or of a scanned page.</summary>
    public bool HasOwnText { get; init; }
    public bool IsWholePage { get; init; }
}
