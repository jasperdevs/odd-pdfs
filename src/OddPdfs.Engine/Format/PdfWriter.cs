using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace OddPdfs.Engine.Format;

/// <summary>Writes PDFs: all of one again, or only what changed, after the end of the original.</summary>
public static class PdfWriter
{
    /// <summary>How a value looks in a file.</summary>
    internal static void Write(Stream output, object? value, Func<PdfRef, PdfRef?>? rename = null, Encryption.ForObject? cipher = null)
    {
        void Ascii(string text) => output.Write(Encoding.Latin1.GetBytes(text));
        switch (value)
        {
            case null:
                Ascii("null");
                break;
            case bool yes:
                Ascii(yes ? "true" : "false");
                break;
            case long or int:
                Ascii(((IFormattable)value).ToString(null, CultureInfo.InvariantCulture));
                break;
            case double number:
                Ascii(Format(number, "0.##########"));
                break;
            case PdfName name:
                WriteName(output, name.Value);
                break;
            case PdfRef reference:
                if (rename is not null)
                {
                    if (rename(reference) is not { } other)
                    {
                        Ascii("null");
                        break;
                    }

                    reference = other;
                }

                Ascii($"{reference.Number} {reference.Generation} R");
                break;
            case PdfString text:
                WriteString(output, cipher is null ? text : new PdfString(cipher.Encrypt(text.Bytes), hex: true));
                break;
            case PdfArray array:
                output.WriteByte((byte)'[');
                for (int i = 0; i < array.Count; i++)
                {
                    if (i > 0)
                        output.WriteByte((byte)' ');
                    Write(output, array[i], rename, cipher);
                }

                output.WriteByte((byte)']');
                break;
            case PdfDict dict:
                Ascii("<<");
                foreach (var (key, item) in dict)
                {
                    if (item is null)
                        continue;
                    WriteName(output, key);
                    output.WriteByte((byte)' ');
                    Write(output, item, rename, Encryption.IsSignature(dict, key) ? null : cipher);
                }

                Ascii(">>");
                break;
            case PdfStream stream:
                var data = stream.ReadRaw();
                if (cipher is not null)
                    data = cipher.Encrypt(data, stream.Dict);
                Write(output, new PdfDict(stream.Dict) { ["Length"] = (long)data.Length }, rename, cipher);
                Ascii("\nstream\n");
                output.Write(data);
                Ascii("\nendstream");
                break;
            default:
                throw new InvalidOperationException($"A PDF can't hold a {value.GetType().Name}.");
        }
    }

    public static string Format(double number) => Format(Math.Round(number, 5), "0.#####");

    /// <summary>What was read from a file is written as exactly as it was, because some sizes there are tiny.</summary>
    private static string Format(double number, string how)
    {
        if (!double.IsFinite(number))
            return "0";
        // Without an exponent, which PDF does not know.
        string text = number.ToString(how, CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }

    private static void WriteName(Stream output, string name)
    {
        output.WriteByte((byte)'/');
        foreach (char c in name)
        {
            if (c is > ' ' and <= '~' && c != '#' && !Lexer.IsDelimiter(c))
                output.WriteByte((byte)c);
            else
                output.Write(Encoding.ASCII.GetBytes("#" + ((byte)c).ToString("X2", CultureInfo.InvariantCulture)));
        }
    }

    private static void WriteString(Stream output, PdfString text)
    {
        if (text.Hex)
        {
            output.WriteByte((byte)'<');
            output.Write(Encoding.ASCII.GetBytes(Convert.ToHexString(text.Bytes)));
            output.WriteByte((byte)'>');
            return;
        }

        output.WriteByte((byte)'(');
        foreach (byte b in text.Bytes)
        {
            if (b is (byte)'(' or (byte)')' or (byte)'\\')
                output.WriteByte((byte)'\\');
            if (b == 13)
                output.Write("\\r"u8);
            else
                output.WriteByte(b);
        }

        output.WriteByte((byte)')');
    }

    /// <summary>
    /// What to put after the original so that it has the changes. The original stays as it is, to the last byte, which is
    /// what keeps a digital signature in it readable.
    /// </summary>
    public static byte[] WriteChanges(PdfFile file)
    {
        long start = file.Source.Length;
        using var output = new MemoryStream();
        void Ascii(string text) => output.Write(Encoding.Latin1.GetBytes(text));
        Ascii("\n");
        var places = new SortedDictionary<int, long>();
        foreach (var (number, value) in file.Current.Changes.OrderBy(change => change.Key))
        {
            int generation = file.GenerationOf(number);
            places[number] = start + output.Position;
            Ascii($"{number} {generation} obj\n");
            Write(output, value, null, file.Lock?.For(number, generation));
            Ascii("\nendobj\n");
        }

        long table = start + output.Position;
        int size = file.Current.NextNumber;
        var trailer = new PdfDict(file.Trailer) { ["Prev"] = file.LastTable, ["Encrypt"] = file.LockEntry };
        if (file.HasTableStream)
        {
            places[size] = table;
            trailer["Size"] = (long)size + 1;
            var index = new PdfArray();
            foreach (var (first, count) in Runs(places.Keys))
                index.AddRange([(long)first, (long)count]);
            trailer["Index"] = index;
            Ascii($"{size} 0 obj\n");
            Write(output, TableStream(trailer, [.. places.Select(place => ((byte)1, place.Value, file.GenerationOf(place.Key)))]));
            Ascii("\nendobj\n");
        }
        else
        {
            trailer["Size"] = (long)size;
            Ascii("xref\n");
            foreach (var (first, count) in Runs(places.Keys))
            {
                Ascii($"{first} {count}\n");
                for (int i = 0; i < count; i++)
                    Ascii(string.Create(CultureInfo.InvariantCulture, $"{places[first + i]:D10} {file.GenerationOf(first + i):D5} n \n"));
            }

            Ascii("trailer\n");
            Write(output, trailer);
            Ascii("\n");
        }

        Ascii($"startxref\n{table}\n%%EOF\n");
        return output.ToArray();
    }

    private static IEnumerable<(int First, int Count)> Runs(IEnumerable<int> numbers)
    {
        int first = -1, count = 0;
        foreach (int number in numbers)
        {
            if (count > 0 && number == first + count)
            {
                count++;
                continue;
            }

            if (count > 0)
                yield return (first, count);
            (first, count) = (number, 1);
        }

        if (count > 0)
            yield return (first, count);
    }

    private static PdfStream TableStream(PdfDict trailer, IReadOnlyList<(byte Kind, long Where, int More)> rows)
    {
        const int width = 1 + 5 + 2;
        // Every row as the difference to the one above packs far smaller.
        var data = new byte[rows.Count * (width + 1)];
        Span<byte> row = stackalloc byte[width], above = stackalloc byte[width];
        above.Clear();
        for (int i = 0; i < rows.Count; i++)
        {
            row[0] = rows[i].Kind;
            row[1] = (byte)(rows[i].Where >> 32);
            BinaryPrimitives.WriteUInt32BigEndian(row[2..], (uint)rows[i].Where);
            BinaryPrimitives.WriteUInt16BigEndian(row[6..], (ushort)rows[i].More);
            int at = i * (width + 1);
            data[at++] = 2;
            for (int k = 0; k < width; k++)
                data[at + k] = (byte)(row[k] - above[k]);
            row.CopyTo(above);
        }

        var dict = new PdfDict(trailer)
        {
            ["Type"] = new PdfName("XRef"),
            ["W"] = PdfArray.Of(1L, 5L, 2L),
            ["Filter"] = new PdfName("FlateDecode"),
            ["DecodeParms"] = new PdfDict { ["Predictor"] = 12L, ["Columns"] = (long)width }
        };
        return new PdfStream(dict, Filters.Deflate(data));
    }

    /// <summary>
    /// Writes the whole file again with only what is still part of it. What was deleted, replaced or blacked out is not in
    /// the result in any form.
    /// </summary>
    /// <param name="drop">Objects that nothing may lead to any more, like pages that were removed.</param>
    public static void WriteAll(PdfFile file, Stream output, Encryption? encryption = null, IReadOnlySet<int>? drop = null)
    {
        // What can be reached from the beginning, in that order.
        var numbers = new Dictionary<int, int>();
        var order = new List<int>();
        var waiting = new Queue<object?>();
        void Look(object? value)
        {
            switch (value)
            {
                case PdfRef { Number: var number }:
                    if (drop?.Contains(number) == true || numbers.ContainsKey(number) || file.Get(number) is null)
                        return;
                    order.Add(number);
                    numbers[number] = order.Count;
                    waiting.Enqueue(file.Get(number));
                    break;
                case PdfArray array:
                    foreach (var item in array)
                        Look(item);
                    break;
                case PdfDict dict:
                    foreach (var item in dict.Values)
                        Look(item);
                    break;
                case PdfStream stream:
                    Look(stream.Dict);
                    break;
            }
        }

        var trailer = new PdfDict { ["Root"] = file.Trailer.Get("Root") };
        if (file.Trailer.Get("Info") is { } info)
            trailer["Info"] = info;
        Look(trailer);
        while (waiting.TryDequeue(out var next))
            Look(next);

        PdfRef? Rename(PdfRef reference) => numbers.TryGetValue(reference.Number, out int number) ? new PdfRef(number) : null;
        long written = 0;
        void Bytes(ReadOnlySpan<byte> bytes)
        {
            output.Write(bytes);
            written += bytes.Length;
        }

        void Ascii(string text) => Bytes(Encoding.Latin1.GetBytes(text));
        Ascii("%PDF-1.7\n%\u00E2\u00E3\u00CF\u00D3\n");
        var rows = new List<(byte Kind, long Where, int More)> { (0, 0, 65535) };
        rows.AddRange(Enumerable.Repeat(((byte)0, 0L, 0), order.Count));
        using var part = new MemoryStream();
        void Plain(int number, object? value, bool encrypt = true)
        {
            part.SetLength(0);
            part.Write(Encoding.ASCII.GetBytes($"{number} 0 obj\n"));
            // A large one goes straight to where it belongs.
            var large = value is PdfStream { IsPlain: true, Length: > 1 << 15 } stream && encryption is null ? stream : null;
            if (large is null)
            {
                Write(part, value, Rename, encrypt ? encryption?.For(number) : null);
                part.Write("\nendobj\n"u8);
            }
            else
            {
                Write(part, new PdfDict(large.Dict) { ["Length"] = large.Length }, Rename);
                part.Write("\nstream\n"u8);
            }

            while (rows.Count <= number)
                rows.Add(default);
            rows[number] = (1, written, 0);
            Bytes(part.GetBuffer().AsSpan(0, (int)part.Length));
            if (large is null)
                return;
            large.CopyRawTo(output);
            written += large.Length;
            Bytes("\nendstream\nendobj\n"u8);
        }

        // What is not a stream goes into packs of a hundred, which makes it much smaller. A signature has to be readable as it is.
        int last = order.Count;
        var pack = new List<(int Number, byte[] Text)>();
        void ClosePack()
        {
            if (pack.Count == 0)
                return;
            int number = ++last;
            var heads = new StringBuilder();
            int offset = 0;
            foreach (var (id, text) in pack)
            {
                heads.Append(CultureInfo.InvariantCulture, $"{id} {offset} ");
                offset += text.Length + 1;
            }

            using var content = new MemoryStream();
            content.Write(Encoding.ASCII.GetBytes(heads.ToString()));
            for (int i = 0; i < pack.Count; i++)
            {
                content.Write(pack[i].Text);
                content.WriteByte((byte)'\n');
                rows[pack[i].Number] = (2, number, i);
            }

            Plain(number, PdfStream.Packed(content.ToArray(), new PdfDict { ["Type"] = new PdfName("ObjStm"), ["N"] = (long)pack.Count, ["First"] = (long)heads.Length }));
            pack.Clear();
        }

        for (int i = 0; i < order.Count; i++)
        {
            var value = file.Get(order[i]);
            if (value is PdfStream || value is PdfDict signature && signature.ContainsKey("ByteRange"))
            {
                Plain(i + 1, value);
                continue;
            }

            using var text = new MemoryStream();
            Write(text, value, Rename);
            pack.Add((i + 1, text.ToArray()));
            if (pack.Count == 100)
                ClosePack();
        }

        ClosePack();
        if (encryption is not null)
        {
            int number = ++last;
            Plain(number, encryption.Dict, encrypt: false);
            trailer["Encrypt"] = new PdfRef(number);
        }

        var id = encryption?.Id is { } needed ? needed : file.Array(file.Trailer.Get("ID")) is [PdfString first, ..] ? first.Bytes : RandomNumberGenerator.GetBytes(16);
        int table = ++last;
        while (rows.Count <= table)
            rows.Add(default);
        rows[table] = (1, written, 0);
        long start = written;
        // References in the trailer still have their old numbers.
        var renamed = new PdfDict();
        foreach (var (key, value) in trailer)
            renamed[key] = key != "Encrypt" && value is PdfRef old ? Rename(old) : value;
        renamed["ID"] = PdfArray.Of(new PdfString(id, true), new PdfString(RandomNumberGenerator.GetBytes(16), true));
        renamed["Size"] = (long)last + 1;
        part.SetLength(0);
        part.Write(Encoding.ASCII.GetBytes($"{table} 0 obj\n"));
        Write(part, TableStream(renamed, rows));
        part.Write(Encoding.ASCII.GetBytes($"\nendobj\nstartxref\n{start}\n%%EOF\n"));
        Bytes(part.GetBuffer().AsSpan(0, (int)part.Length));
    }

    public static byte[] ToBytes(PdfFile file, Encryption? encryption = null, IReadOnlySet<int>? drop = null)
    {
        // Large enough from the beginning, so that it is not copied while it grows.
        long size = file.Source.Length + file.Current.Changes.Sum(change => change.Value is PdfStream stream ? stream.Length : 0);
        using var output = new MemoryStream((int)Math.Min(size + (1 << 16), Array.MaxLength));
        WriteAll(file, output, encryption, drop);
        return output.ToArray();
    }
}
