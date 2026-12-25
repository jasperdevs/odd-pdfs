using System.Text;
using System.Text.RegularExpressions;

namespace OddPdfs.Engine.Export;

/// <summary>Text with signs that say what is a heading, a list, or a table.</summary>
public static partial class MarkdownFile
{
    /// <param name="nameOf">Where a picture is, seen from the file, or null to leave it out.</param>
    internal static void Write(Stream output, DocumentLayout layout, Func<Picture, string?> nameOf)
    {
        using var writer = new StreamWriter(output, new UTF8Encoding(false), leaveOpen: true) { NewLine = "\n" };
        var blocks = layout.Pages.SelectMany(page => page.Blocks).ToList();
        int number = 0;
        bool isCode = false;
        double left = 0;
        for (int i = 0; i < blocks.Count; i++)
        {
            var before = i > 0 ? blocks[i - 1] : null;
            bool isList = blocks[i] is Paragraph { Mark: { } own } && before is Paragraph { Mark: { } other } && (own.Level != other.Level || own.Kind == ListKind.Bullet == (other.Kind == ListKind.Bullet));
            switch (blocks[i])
            {
                case Paragraph paragraph when IsCode(paragraph):
                    if (!isCode)
                    {
                        writer.Write(before is null ? "```\n" : "\n```\n");
                        left = blocks.Skip(i).TakeWhile(block => block is Paragraph code && IsCode(code)).Min(block => ((Paragraph)block).Indent);
                    }

                    writer.WriteLine(new string(' ', (int)Math.Round((paragraph.Indent - left) / Math.Max(1, paragraph.Size * 0.6))) + paragraph.Text.Replace('\t', ' '));
                    isCode = i + 1 < blocks.Count && blocks[i + 1] is Paragraph next && IsCode(next);
                    if (!isCode)
                        writer.WriteLine("```");
                    continue;
                case Paragraph paragraph:
                    if (before is not null && !isList)
                        writer.WriteLine();
                    string text = TextOf(paragraph.Runs, withStyle: paragraph.Level == 0);
                    if (paragraph.Mark is { } mark)
                        writer.WriteLine(new string(' ', mark.Level * 4) + (mark.Kind == ListKind.Bullet ? "- " : mark.Kind == ListKind.Number ? $"{mark.Number}. " : "- " + ListMarks.Write(mark) + " ") + text);
                    else
                        writer.WriteLine(paragraph.Level > 0 ? new string('#', paragraph.Level) + " " + text : Beginning().Replace(text, match => match.Groups[1].Value + "\\" + match.Groups[2].Value, 1));
                    break;
                case Table table:
                    if (before is not null)
                        writer.WriteLine();
                    WriteTable(writer, table);
                    break;
                case Picture picture when nameOf(picture) is { } name:
                    if (before is not null)
                        writer.WriteLine();
                    writer.WriteLine($"![Picture {++number}]({string.Join('/', name.Split('/').Select(Uri.EscapeDataString))})");
                    break;
            }
        }
    }

    /// <summary>Letters that are all equally wide are mostly there because the lines have to stay as they are.</summary>
    private static bool IsCode(Paragraph paragraph) => paragraph is { Level: 0, Mark: null, Runs.Count: > 0 } && paragraph.Runs.All(run => run.Address is null && (run.Font is "Courier New" or "Consolas" or "Menlo" || run.Font.Contains("Mono", StringComparison.Ordinal)));

    private static void WriteTable(StreamWriter writer, Table table)
    {
        for (int i = 0; i < table.Rows.Count; i++)
        {
            var cells = new List<string>();
            foreach (var cell in table.Rows[i].Cells)
            {
                cells.Add(cell.IsBelow ? "" : string.Join("<br>", cell.Paragraphs.Select(paragraph => (paragraph.Mark is { } mark ? ListMarks.Write(mark) + " " : "") + TextOf(paragraph.Runs, withStyle: !table.Rows[i].IsHeader)).Where(text => text.Length > 0)).Replace("|", "\\|"));
                cells.AddRange(Enumerable.Repeat("", cell.Columns - 1));
            }

            writer.WriteLine("| " + string.Join(" | ", cells) + " |");
            // The first row is the header, because there is no table without one.
            if (i == 0)
                writer.WriteLine("| " + string.Join(" | ", Enumerable.Range(0, cells.Count).Select(column => IsNumbers(table, column) ? "---:" : "---")) + " |");
        }
    }

    private static bool IsNumbers(Table table, int column) => table.Rows.Skip(1).Select(row => row.Cells.Count > column ? row.Cells[column] : null).ToList() is { Count: > 0 } cells
        && cells.All(cell => cell is { Paragraphs: [{ Side: TextSide.End }, ..] } or { Paragraphs.Count: 0 }) && cells.Any(cell => cell!.Paragraphs.Count > 0);

    private static string TextOf(IReadOnlyList<TextRun> runs, bool withStyle)
    {
        var text = new StringBuilder();
        for (int i = 0; i < runs.Count;)
        {
            var (bold, italic, address, raised) = (runs[i].IsBold && withStyle, runs[i].IsItalic && withStyle, runs[i].Address, runs[i].Raised);
            var part = new StringBuilder();
            for (; i < runs.Count && (runs[i].IsBold && withStyle, runs[i].IsItalic && withStyle, runs[i].Address, runs[i].Raised) == (bold, italic, address, raised); i++)
                part.Append(runs[i].Text);
            string all = part.ToString().Replace('\t', ' '), inside = all.Trim();
            if (inside.Length == 0)
            {
                text.Append(all);
                continue;
            }

            // The signs have to touch the words, or they are only signs.
            string sign = (bold ? "**" : "") + (italic ? "*" : "");
            string made = Escaped(inside);
            if (raised != 0)
                made = raised > 0 ? $"<sup>{made}</sup>" : $"<sub>{made}</sub>";
            made = sign + made + (italic ? "*" : "") + (bold ? "**" : "");
            if (address is not null && Uri.TryCreate(address, UriKind.Absolute, out var to))
                made = $"[{made}]({to.AbsoluteUri.Replace("(", "%28").Replace(")", "%29")})";
            text.Append(all[..(all.Length - all.TrimStart().Length)]).Append(made).Append(all[all.TrimEnd().Length..]);
        }

        return text.ToString().Trim();
    }

    private static string Escaped(string text)
    {
        var made = new StringBuilder(text.Length + 8);
        for (int i = 0; i < text.Length; i++)
        {
            bool isInWord = i > 0 && i + 1 < text.Length && char.IsLetterOrDigit(text[i - 1]) && char.IsLetterOrDigit(text[i + 1]);
            if (text[i] is '\\' or '`' or '*' or '[' or ']' or '<' || text[i] == '_' && !isInWord || text[i] == '&' && i + 1 < text.Length && (char.IsAsciiLetter(text[i + 1]) || text[i + 1] == '#'))
                made.Append('\\');
            made.Append(text[i]);
        }

        return made.ToString();
    }

    /// <summary>What would make a heading, a list, or a quote of a normal line.</summary>
    [GeneratedRegex(@"^(\d{0,9})([#>+\-=~]|(?<=\d)[.)])(?=\s|#|$|[-=~]{2})")]
    private static partial Regex Beginning();
}
