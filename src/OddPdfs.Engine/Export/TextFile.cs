using System.Text;

namespace OddPdfs.Engine.Export;

/// <summary>Text that every program can open.</summary>
public static class TextFile
{
    internal static void Write(Stream output, DocumentLayout layout)
    {
        using var writer = new StreamWriter(output, new UTF8Encoding(false), leaveOpen: true) { NewLine = "\n" };
        Block? before = null;
        foreach (var block in layout.Pages.SelectMany(page => page.Blocks))
        {
            if (block is Picture)
                continue;
            // The items of a list stay together, and so do the lines of an address.
            bool isClose = block is Paragraph now && before is Paragraph last && last.Page == now.Page && (now.Mark is not null && last.Mark is not null || now.HasDots && last.HasDots || last.Level == 0 && now.Level == 0 && now.Gap <= 0 && last.Lines == 1 && now.Lines == 1);
            if (before is not null && !isClose)
                writer.WriteLine();
            if (block is Paragraph paragraph)
                writer.WriteLine((paragraph.Mark is { } mark ? new string(' ', mark.Level * 4) + ListMarks.Write(mark) + " " : "") + paragraph.Text.Trim(' '));
            else if (block is Table table)
                foreach (var row in table.Texts())
                    writer.WriteLine(string.Join('\t', row).TrimEnd('\t'));
            before = block;
        }
    }
}
