using System.IO.Compression;

namespace OddPdfs.Engine.Format;

/// <summary>Unpacks what is in a PDF. Pictures packed as JPEG, JPEG 2000, fax or JBIG2 stay as they are.</summary>
public static class Filters
{
    /// <summary>Nothing in a real document is larger unpacked. A small file can claim to be, to fill the memory.</summary>
    private const long MaxUnpacked = 1L << 30;

    /// <param name="Left">What it is still packed as, when that is a kind of picture.</param>
    public readonly record struct Result(byte[] Data, string? Left, PdfDict? LeftParameters);

    public static Result Decode(PdfStream stream, Func<object?, object?> resolve)
    {
        var data = stream.ReadRaw();
        var filters = AsList(resolve(stream.Dict.Get("Filter") ?? stream.Dict.Get("F")), resolve);
        var parameters = AsList(resolve(stream.Dict.Get("DecodeParms") ?? stream.Dict.Get("DP")), resolve);
        for (int i = 0; i < filters.Count; i++)
        {
            var about = i < parameters.Count ? parameters[i] as PdfDict : null;
            string name = (filters[i] as PdfName)?.Value ?? "";
            switch (name)
            {
                case "FlateDecode" or "Fl":
                    data = Unpredict(Inflate(data), about, resolve);
                    break;
                case "LZWDecode" or "LZW":
                    data = Unpredict(Lzw(data, PdfValues.Number(resolve(about?.Get("EarlyChange")), 1) != 0), about, resolve);
                    break;
                case "ASCIIHexDecode" or "AHx":
                    data = Hex(data);
                    break;
                case "ASCII85Decode" or "A85":
                    data = Ascii85(data);
                    break;
                case "RunLengthDecode" or "RL":
                    data = RunLength(data);
                    break;
                case "Crypt" or "":
                    break;
                default:
                    return new Result(data, name, about);
            }
        }

        return new Result(data, null, null);
    }

    private static List<object?> AsList(object? value, Func<object?, object?> resolve) => value switch
    {
        null => [],
        PdfArray array => [.. array.Select(resolve)],
        _ => [value]
    };

    public static byte[] Deflate(byte[] data, CompressionLevel level = CompressionLevel.SmallestSize)
    {
        using var result = new MemoryStream();
        using (var zlib = new ZLibStream(result, level, leaveOpen: true))
            zlib.Write(data);
        return result.ToArray();
    }

    public static byte[] Inflate(byte[] data)
    {
        // Broken ends are common, and everything before them is still good.
        var result = InflateAsFarAsPossible(new ZLibStream(new MemoryStream(data), CompressionMode.Decompress));
        if (result.Length == 0 && data.Length > 2)
            result = InflateAsFarAsPossible(new DeflateStream(new MemoryStream(data, 2, data.Length - 2), CompressionMode.Decompress));
        return result;
    }

    private static byte[] InflateAsFarAsPossible(Stream packed)
    {
        using (packed)
        {
            using var result = new MemoryStream();
            var buffer = new byte[81920];
            try
            {
                while (packed.Read(buffer) is > 0 and var read)
                {
                    result.Write(buffer, 0, read);
                    if (result.Length > MaxUnpacked)
                        throw new PdfFormatException("A part of the file is too large.");
                }
            }
            catch (InvalidDataException)
            {
            }

            return result.ToArray();
        }
    }

    private static byte[] Unpredict(byte[] data, PdfDict? about, Func<object?, object?> resolve)
    {
        int Setting(string key, int otherwise) => (int)PdfValues.Number(resolve(about?.Get(key)), otherwise);
        int predictor = Setting("Predictor", 1);
        if (about is null || predictor <= 1)
            return data;
        int colors = Math.Clamp(Setting("Colors", 1), 1, 32), bits = Math.Clamp(Setting("BitsPerComponent", 8), 1, 16), columns = Math.Clamp(Setting("Columns", 1), 1, 1 << 26);
        int step = Math.Max(1, colors * bits / 8), rowLength = (int)(((long)colors * bits * columns + 7) / 8);
        if (predictor == 2)
        {
            if (bits == 8)
                for (int row = 0; row < data.Length; row += rowLength)
                    for (int i = row + step; i < Math.Min(row + rowLength, data.Length); i++)
                        data[i] += data[i - step];
            return data;
        }

        int rows = (data.Length + rowLength) / (rowLength + 1);
        var result = new byte[(long)rows * rowLength];
        for (int row = 0; row < rows; row++)
        {
            int from = row * (rowLength + 1), to = row * rowLength;
            int kind = data[from++];
            int count = Math.Min(rowLength, data.Length - from);
            for (int i = 0; i < count; i++)
            {
                int left = i >= step ? result[to + i - step] : 0, up = row > 0 ? result[to + i - rowLength] : 0, upLeft = i >= step && row > 0 ? result[to + i - step - rowLength] : 0;
                result[to + i] = (byte)(data[from + i] + kind switch { 1 => left, 2 => up, 3 => (left + up) / 2, 4 => Paeth(left, up, upLeft), _ => 0 });
            }
        }

        return result;
    }

    private static int Paeth(int left, int up, int upLeft)
    {
        int guess = left + up - upLeft, a = Math.Abs(guess - left), b = Math.Abs(guess - up), c = Math.Abs(guess - upLeft);
        return a <= b && a <= c ? left : b <= c ? up : upLeft;
    }

    private static byte[] Hex(byte[] data)
    {
        var digits = new List<int>();
        foreach (byte b in data)
        {
            if (b == '>')
                break;
            if (char.IsAsciiHexDigit((char)b))
                digits.Add(Convert.ToInt32(((char)b).ToString(), 16));
        }

        if (digits.Count % 2 == 1)
            digits.Add(0);
        var result = new byte[digits.Count / 2];
        for (int i = 0; i < result.Length; i++)
            result[i] = (byte)(digits[i * 2] * 16 + digits[i * 2 + 1]);
        return result;
    }

    private static byte[] Ascii85(byte[] data)
    {
        var result = new List<byte>(data.Length);
        uint value = 0;
        int count = 0;
        foreach (byte b in data)
        {
            if (b == '~')
                break;
            if (b == 'z' && count == 0)
            {
                result.AddRange((ReadOnlySpan<byte>)[0, 0, 0, 0]);
                continue;
            }

            if (b is < (byte)'!' or > (byte)'u')
                continue;
            value = unchecked(value * 85 + (uint)(b - '!'));
            if (++count < 5)
                continue;
            result.AddRange((ReadOnlySpan<byte>)[(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
            (value, count) = (0, 0);
        }

        if (count > 1)
        {
            for (int i = count; i < 5; i++)
                value = unchecked(value * 85 + 84);
            for (int i = 0; i < count - 1; i++)
                result.Add((byte)(value >> (24 - i * 8)));
        }

        return [.. result];
    }

    private static byte[] RunLength(byte[] data)
    {
        var result = new List<byte>(data.Length * 2);
        for (int i = 0; i < data.Length;)
        {
            int length = data[i++];
            if (length == 128)
                break;
            if (length < 128)
            {
                int count = Math.Min(length + 1, data.Length - i);
                result.AddRange(data.AsSpan(i, count));
                i += count;
            }
            else if (i < data.Length)
            {
                for (int k = 0; k < 257 - length; k++)
                    result.Add(data[i]);
                i++;
            }
        }

        return [.. result];
    }

    private static byte[] Lzw(byte[] data, bool early)
    {
        using var result = new MemoryStream();
        var table = new byte[4097][];
        for (int i = 0; i < 256; i++)
            table[i] = [(byte)i];
        int next = 258, width = 9, bits = 0, held = 0;
        byte[]? before = null;
        foreach (byte b in data)
        {
            bits = bits << 8 | b;
            held += 8;
            if (held < width)
                continue;
            held -= width;
            int code = bits >> held & (1 << width) - 1;
            bits &= (1 << held) - 1;
            if (code == 257)
                break;
            if (code == 256)
            {
                (next, width, before) = (258, 9, null);
                continue;
            }

            byte[] entry;
            if (code < 256 || code < next)
                entry = table[code] ?? [];
            else if (before is not null)
                entry = [.. before, before[0]];
            else
                break;
            result.Write(entry);
            if (result.Length > MaxUnpacked)
                throw new PdfFormatException("A part of the file is too large.");
            if (before is not null && entry.Length > 0 && next < 4096)
                table[next++] = [.. before, entry[0]];
            before = entry;
            int full = next + (early ? 1 : 0);
            width = full >= 2048 ? 12 : full >= 1024 ? 11 : full >= 512 ? 10 : 9;
        }

        return result.ToArray();
    }
}
