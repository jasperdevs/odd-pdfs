using System.Text;

namespace OddPdfs.Engine.Export;

/// <summary>A table as CSV, which every program for tables opens.</summary>
public static class TableFile
{
    /// <summary>Begins with the mark of UTF-8, because Excel takes the letters for others without it.</summary>
    public static void Write(Stream output, Table table) => Write(output, table.Texts());

    public static void Write(Stream output, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        using var writer = new StreamWriter(output, new UTF8Encoding(true), leaveOpen: true) { NewLine = "\r\n" };
        foreach (var row in rows)
            writer.WriteLine(string.Join(',', row.Select(Quoted)));
    }

    private static string Quoted(string text) => text.AsSpan().IndexOfAny(",;\"\r\n\t") >= 0 || text.Length > 0 && (text[0] == ' ' || text[^1] == ' ') ? "\"" + text.Replace("\"", "\"\"") + "\"" : text;
}
