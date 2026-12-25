using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Format;

/// <summary>
/// For files whose end is missing, as after a download that broke off: finds every object that is there and adds a new
/// table of them. The file on disk stays as it is.
/// </summary>
internal static class Rescue
{
    private const long Most = 1L << 30;

    /// <param name="lost">How many pages are gone, or point to something that is.</param>
    /// <returns>Null when there is nothing to rescue.</returns>
    public static IByteSource? Repair(IByteSource source, out int lost)
    {
        lost = 0;
        if (source.Length is < 32 or > Most)
            return null;
        try
        {
            var places = new SortedDictionary<int, long>();
            Find(source, places);
            var objects = new Dictionary<int, object?>();
            foreach (var (number, place) in places)
                objects[number] = Read(source, place, places);
            // Things that are packed into others.
            foreach (var pack in objects.Values.OfType<PdfStream>().Where(stream => stream.Dict.IsName("Type", "ObjStm")).ToList())
                Unpack(pack, objects, value => value is PdfRef reference ? objects.GetValueOrDefault(reference.Number) : value);

            var isPage = objects.Where(item => item.Value is PdfDict dict && dict.IsName("Type", "Page")).Select(item => item.Key).Order().ToList();
            if (isPage.Count == 0)
                return null;
            int root = objects.Where(item => item.Value is PdfDict dict && dict.IsName("Type", "Catalog") && dict.Get("Pages") is PdfRef pages && objects.GetValueOrDefault(pages.Number) is PdfDict).Select(item => item.Key).DefaultIfEmpty(0).Max();
            if (root == 0)
            {
                // Neither the beginning nor the list of pages is left. Then the pages come in the order of their numbers.
                int next = objects.Keys.Max() + 1;
                root = next + 1;
                objects[next] = new PdfDict { ["Type"] = new PdfName("Pages"), ["Count"] = (long)isPage.Count, ["Kids"] = new PdfArray(isPage.Select(page => (object?)new PdfRef(page))) };
                objects[root] = new PdfDict { ["Type"] = new PdfName("Catalog"), ["Pages"] = new PdfRef(next) };
                foreach (int page in isPage)
                    objects[page] = new PdfDict((PdfDict)objects[page]!) { ["Parent"] = new PdfRef(next) };
            }

            // What is on a page may be in one piece or in several.
            object? Get(object? value) => value is PdfRef reference ? objects.GetValueOrDefault(reference.Number) : value;
            lost = isPage.Count(page => ((PdfDict)objects[page]!).Get("Contents") is { } there && (Get(there) is PdfArray parts ? parts.Any(part => Get(part) is not PdfStream) : Get(there) is not PdfStream))
                + (int)Math.Clamp(PdfValues.Number(Get((Get(((PdfDict)objects[root]!).Get("Pages")) as PdfDict)?.Get("Count"))) - isPage.Count, 0, 100_000);

            using var output = new MemoryStream();
            PdfWriter.WriteAll(PdfFile.Of(objects, new PdfRef(root)), output);
            return new MemorySource(output.ToArray());
        }
        catch (Exception ex) when (ex is PdfFormatException or ArgumentException or OverflowException or InvalidCastException or IndexOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>Where "12 0 obj" is written. The last one counts, because newer ones are added at the end.</summary>
    private static void Find(IByteSource source, SortedDictionary<int, long> places)
    {
        const int overlap = 64;
        var buffer = new byte[1 << 20];
        for (long at = 0; at < source.Length; at += buffer.Length - overlap)
        {
            int read = 0;
            while (read < buffer.Length && source.Read(at + read, buffer.AsSpan(read)) is > 0 and var more)
                read += more;
            for (int from = 0; from < read; )
            {
                int found = buffer.AsSpan(from, read - from).IndexOf(" obj"u8);
                if (found < 0)
                    break;
                int here = from + found, i = here - 1;
                from = here + 4;
                int end = i;
                while (i >= 0 && buffer[i] is >= (byte)'0' and <= (byte)'9')
                    i--;
                if (i == end || i < 0 || buffer[i] != ' ')
                    continue;
                int number = 0, digits = 0, unit = 1;
                for (i--; i >= 0 && digits < 9 && buffer[i] is >= (byte)'0' and <= (byte)'9'; i--, digits++, unit *= 10)
                    number += (buffer[i] - '0') * unit;
                if (digits > 0 && number is > 0 and < 10_000_000 && (at > 0 && i < 0 ? false : i < 0 || Lexer.IsSpace(buffer[i]) || Lexer.IsDelimiter(buffer[i]) || buffer[i] == 'j'))
                    places[number] = at + i + 1;
            }

            if (read < buffer.Length)
                break;
        }
    }

    private static object? Read(IByteSource source, long place, SortedDictionary<int, long> places)
    {
        try
        {
            return PdfFile.ReadObject(source, place, reference => places.TryGetValue(reference.Number, out long where) && new Lexer(source, where) is var lexer && lexer.Read(false) is long && lexer.Read(false) is long && lexer.Read(false) is Lexer.Keyword ? lexer.Read(false) : null);
        }
        catch (PdfFormatException)
        {
            return null; // The one where the file breaks off.
        }
    }

    private static void Unpack(PdfStream stream, Dictionary<int, object?> objects, Func<object?, object?> get)
    {
        try
        {
            var data = new MemorySource(Filters.Decode(stream, get).Data);
            var heads = new Lexer(data);
            long first = (long)PdfValues.Number(get(stream.Dict.Get("First")));
            for (int i = (int)PdfValues.Number(get(stream.Dict.Get("N"))); i > 0; i--)
                if (heads.Read(false) is long id && heads.Read(false) is long offset)
                    objects.TryAdd((int)id, new Lexer(data, first + offset).Read());
        }
        catch (PdfFormatException)
        {
            // Then these are lost.
        }
    }
}
