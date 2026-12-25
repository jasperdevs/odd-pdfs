using System.Text;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Viewing;

/// <summary>
/// Parts of a page can be used again and again in other parts. Thirty of them, each using the one before ten times, are a
/// small file and more work than any computer can do. This finds such pages before anybody tries to show them.
/// </summary>
internal sealed class Nesting(IByteSource source, string? password, PdfFile? file)
{
    /// <summary>In bytes that have to be read. Large plans have some ten million.</summary>
    private const double Most = 2e9;
    private readonly Dictionary<int, double> _known = [];
    private List<PdfRef>? _pages;

    /// <param name="count">How many pages there are. When it is not the same here, the file is broken, and nothing is said about it.</param>
    public bool IsReasonable(int index, int count)
    {
        try
        {
            if (_pages is null)
            {
                _pages = [];
                file ??= PdfFile.Load(source, password, isQuick: true);
                _pages = Pages.List(file);
            }

            if (_pages.Count != count || file!.Dict(_pages[index]) is not { } page)
                return true;
            var parts = file.Resolve(page.Get("Contents")) is PdfArray many ? many.Select(file.Resolve).OfType<PdfStream>() : file.Resolve(page.Get("Contents")) is PdfStream one ? [one] : [];
            var resources = file.Dict(Pages.Inherit(file.Resolve, page, "Resources"));
            double work = parts.Sum(part => Work(part, resources, 0));
            foreach (var note in file.Array(page.Get("Annots")) ?? [])
                if (file.Dict(file.Dict(note)?.Get("AP"))?.Get("N") is { } look)
                    work += Work(look, 0);
            return work < Most;
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or InvalidDataException)
        {
            return true;
        }
    }

    private double Work(object? value, int depth)
    {
        if (value is not PdfRef { Number: var number })
            return file!.Resolve(value) is PdfStream own ? Work(own, file.Dict(own.Dict.Get("Resources")), depth) : 0;
        if (_known.TryGetValue(number, out double known))
            return known;
        // One that uses itself is stopped by PDFium.
        _known[number] = 0;
        if (file!.Resolve(value) is PdfStream stream)
            _known[number] = Work(stream, file.Dict(stream.Dict.Get("Resources")), depth);
        return _known[number];
    }

    private double Work(PdfStream content, PdfDict? resources, int depth)
    {
        const double each = 500;
        double work = each + content.Length;
        if (depth > 60 || resources is null)
            return work;
        var parts = new Dictionary<string, double>();
        void Add(string kind, Func<object?, object?> find)
        {
            foreach (var (name, item) in file!.Dict(resources.Get(kind)) ?? [])
                if (find(item) is { } part)
                    parts[name] = parts.GetValueOrDefault(name) + Work(part, depth + 1);
        }

        Add("XObject", item => file!.Dict(item)?.IsName("Subtype", "Form") == true ? item : null);
        Add("Pattern", item => file!.Resolve(item) is PdfStream ? item : null);
        Add("ExtGState", item => file!.Dict(file.Dict(item)?.Get("SMask"))?.Get("G"));
        if (parts.Count == 0)
            return work;
        ReadOnlySpan<byte> data = file!.Unpack(content);
        work = each + data.Length;
        while (data.IndexOf((byte)'/') is >= 0 and var at)
        {
            data = data[(at + 1)..];
            int length = 0;
            while (length < data.Length && !Lexer.IsSpace(data[length]) && !Lexer.IsDelimiter(data[length]))
                length++;
            if (parts.TryGetValue(Encoding.Latin1.GetString(data[..length]), out double more))
                work += more;
            data = data[length..];
        }

        return work;
    }
}
