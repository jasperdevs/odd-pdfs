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
    private readonly Dictionary<(int, int), double> _known = [];
    private readonly Dictionary<(int, int), double[]> _letters = [];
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
            double work = parts.Sum(part => Work(part, resources, _pages[index].Number, 0));
            foreach (var note in file.Array(page.Get("Annots")) ?? [])
                if (file.Dict(file.Dict(note)?.Get("AP"))?.Get("N") is { } look)
                    work += Work(look, resources, _pages[index].Number, 0);
            return work < Most;
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or InvalidDataException)
        {
            return true;
        }
    }

    /// <param name="around">What it draws with when it has no list of its own.</param>
    /// <param name="from">The number of the object that this list belongs to.</param>
    private double Work(object? value, PdfDict? around, int from, int depth)
    {
        if (file!.Resolve(value) is not PdfStream stream)
            return 0;
        var own = file.Dict(stream.Dict.Get("Resources"));
        if (value is not PdfRef { Number: var number })
            return Work(stream, own ?? around, from, depth);
        if (own is not null)
            from = number;
        if (_known.TryGetValue((number, from), out double known))
            return known;
        // One that uses itself is stopped by PDFium.
        _known[(number, from)] = 0;
        return _known[(number, from)] = Work(stream, own ?? around, from, depth);
    }

    private double Work(PdfStream content, PdfDict? resources, int from, int depth)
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
                    parts[name] = parts.GetValueOrDefault(name) + Work(part, resources, from, depth + 1);
        }

        Add("XObject", item => file!.Dict(item)?.IsName("Subtype", "Form") == true ? item : null);
        Add("Pattern", item => file!.Resolve(item) is PdfStream ? item : null);
        Add("ExtGState", item => file!.Dict(file.Dict(item)?.Get("SMask"))?.Get("G"));
        var fonts = new Dictionary<string, double[]>();
        foreach (var (name, item) in file!.Dict(resources.Get("Font")) ?? [])
            if (file.Dict(item) is { } font && font.IsName("Subtype", "Type3"))
                fonts[name] = Letters(font, item is PdfRef reference ? reference.Number : from, resources, from, depth + 1);
        if (parts.Count == 0 && fonts.Count == 0)
            return work;
        ReadOnlySpan<byte> data = file.Unpack(content);
        work = each + data.Length;
        double[]? now = null;
        while (data.IndexOfAny("/(<"u8) is >= 0 and var at)
        {
            byte sign = data[at];
            data = data[(at + 1)..];
            int length = 0;
            if (sign == '/')
            {
                while (length < data.Length && !Lexer.IsSpace(data[length]) && !Lexer.IsDelimiter(data[length]))
                    length++;
                var name = Unused.NameOf(data[..length]);
                if (parts.TryGetValue(name, out double more))
                    work += more;
                if (fonts.TryGetValue(name, out var letters))
                    now = letters;
            }
            else if (now is not null)
                work += sign == '(' ? Text(data, now, out length) : Hex(data, now, out length);
            data = data[length..];
        }

        return work;
    }

    /// <summary>In some fonts every letter is a drawing like a page. How much work each of them is.</summary>
    private double[] Letters(PdfDict font, int number, PdfDict around, int from, int depth)
    {
        var own = file!.Dict(font.Get("Resources"));
        if (own is not null)
            from = number;
        if (_letters.TryGetValue((number, from), out var known))
            return known;
        var work = _letters[(number, from)] = new double[256];
        var drawings = file.Dict(font.Get("CharProcs"));
        if (drawings is null || depth > 60)
            return work;
        var found = drawings.ToDictionary(item => item.Key, item => Work(item.Value, own ?? around, from, depth));
        // Without its own table nobody here knows which letter is meant.
        double[] all = new double[256];
        Array.Fill(all, found.Values.DefaultIfEmpty().Max());
        if (file.Array(file.Dict(font.Get("Encoding"))?.Get("Differences")) is { } table)
        {
            long code = 0;
            foreach (var item in table.Select(file.Resolve))
            {
                if (item is PdfName letter)
                {
                    if (code is >= 0 and < 256)
                        all[code] = found.GetValueOrDefault(letter.Value);
                    code++;
                }
                else
                    code = (long)PdfValues.Number(item);
            }
        }

        all.CopyTo(work, 0);
        return work;
    }

    private static double Text(ReadOnlySpan<byte> data, double[] letters, out int length)
    {
        double work = 0;
        int open = 1;
        for (length = 0; length < data.Length; length++)
        {
            int c = data[length];
            if (c == '(')
                open++;
            else if (c == ')' && --open == 0)
                break;
            else if (c == '\\' && length + 1 < data.Length)
            {
                c = data[++length];
                if (c is >= '0' and <= '7')
                {
                    c -= '0';
                    for (int i = 0; i < 2 && length + 1 < data.Length && data[length + 1] is >= (byte)'0' and <= (byte)'7'; i++)
                        c = c * 8 + data[++length] - '0';
                }
            }

            work += letters[c & 255];
        }

        return work;
    }

    private static double Hex(ReadOnlySpan<byte> data, double[] letters, out int length)
    {
        double work = 0;
        length = 0;
        // Two of them are the beginning of a list.
        if (data is [(byte)'<', ..])
        {
            length = 1;
            return 0;
        }

        for (int high = -1; length < data.Length && data[length] != '>'; length++)
        {
            if (!char.IsAsciiHexDigit((char)data[length]))
                continue;
            int digit = Convert.ToInt32(((char)data[length]).ToString(), 16);
            if (high < 0)
                high = digit;
            else
            {
                work += letters[high * 16 + digit];
                high = -1;
            }
        }

        return work;
    }
}
