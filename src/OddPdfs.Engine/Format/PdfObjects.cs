using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace OddPdfs.Engine.Format;

// The things a PDF consists of. Null, bool, long and double are those of .NET.

/// <summary>A file that is not put together as a PDF should be. PDFium can often still read it.</summary>
public sealed class PdfFormatException(string message) : Exception(message);

public sealed record PdfName(string Value)
{
    public override string ToString() => "/" + Value;
}

public readonly record struct PdfRef(int Number, int Generation = 0)
{
    public override string ToString() => $"{Number} {Generation} R";
}

public sealed class PdfString(byte[] bytes, bool hex = false)
{
    public byte[] Bytes { get; } = bytes;
    public bool Hex { get; } = hex;

    /// <summary>As PDF wants text that people read: Latin letters in one byte each if that is enough, otherwise UTF-16.</summary>
    public static PdfString Text(string text)
    {
        if (text.All(c => c is >= ' ' and <= '~' or '\n' or '\r' or '\t'))
            return new PdfString(Encoding.ASCII.GetBytes(text));
        return new PdfString([0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)]);
    }

    public static PdfString Date(DateTimeOffset at) =>
        new(Encoding.ASCII.GetBytes(at.ToString("'D:'yyyyMMddHHmmss", CultureInfo.InvariantCulture) + (at.Offset < TimeSpan.Zero ? "-" : "+") + at.Offset.ToString("hh\\'mm\\'", CultureInfo.InvariantCulture)));

    public override string ToString()
    {
        if (Bytes is [0xFE, 0xFF, ..])
            return Encoding.BigEndianUnicode.GetString(Bytes, 2, Bytes.Length - 2);
        if (Bytes is [0xFF, 0xFE, ..])
            return Encoding.Unicode.GetString(Bytes, 2, Bytes.Length - 2);
        if (Bytes is [0xEF, 0xBB, 0xBF, ..])
            return Encoding.UTF8.GetString(Bytes, 3, Bytes.Length - 3);
        return string.Create(Bytes.Length, Bytes, static (text, bytes) =>
        {
            for (int i = 0; i < text.Length; i++)
                text[i] = DocEncoding(bytes[i]);
        });
    }

    private static char DocEncoding(byte b) => b switch
    {
        >= 0x18 and <= 0x1F => "\u02D8\u02C7\u02C6\u02D9\u02DD\u02DB\u02DA\u02DC"[b - 0x18],
        >= 0x80 and <= 0x9E => "\u2022\u2020\u2021\u2026\u2014\u2013\u0192\u2044\u2039\u203A\u2212\u2030\u201E\u201C\u201D\u2018\u2019\u201A\u2122\uFB01\uFB02\u0141\u0152\u0160\u0178\u017D\u0131\u0142\u0153\u0161\u017E"[b - 0x80],
        0xA0 => '\u20AC',
        _ => (char)b
    };
}

public sealed class PdfArray : List<object?>
{
    public PdfArray() { }
    public PdfArray(IEnumerable<object?> items) : base(items) { }
    public static PdfArray Of(params object?[] items) => new(items);
    public static PdfArray Numbers(params double[] numbers) => new(numbers.Select(number => (object?)Math.Round(number, 5)));
}

public sealed class PdfDict : Dictionary<string, object?>
{
    public PdfDict() : base(StringComparer.Ordinal) { }
    public PdfDict(PdfDict other) : base(other, StringComparer.Ordinal) { }

    public object? Get(string key) => TryGetValue(key, out var value) ? value : null;
    public bool IsName(string key, string name) => Get(key) is PdfName { Value: var value } && value == name;
}

/// <summary>Its bytes stay where they are, in the file or in memory, until somebody asks for them.</summary>
/// <param name="open">Takes a lock off, when the file has one.</param>
public sealed class PdfStream(PdfDict dict, IByteSource source, long offset, long length, Func<byte[], byte[]>? open = null)
{
    public PdfStream(PdfDict dict, byte[] data) : this(dict, new MemorySource(data), 0, data.Length) { }

    public PdfDict Dict { get; } = dict;
    public long Length { get; } = length;

    /// <summary>As it is in the file, still packed.</summary>
    public byte[] ReadRaw()
    {
        var data = new byte[Length];
        source.ReadExactly(offset, data);
        return open is null ? data : open(data);
    }

    /// <summary>Whether the bytes can go somewhere else the way they are.</summary>
    internal bool IsPlain => open is null;

    /// <summary>As <see cref="ReadRaw"/>, a part at a time. For one that <see cref="IsPlain"/>.</summary>
    internal void CopyRawTo(Stream output)
    {
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent((int)Math.Min(Length, 1 << 20));
        try
        {
            for (long at = 0; at < Length;)
            {
                var part = buffer.AsSpan(0, (int)Math.Min(buffer.Length, Length - at));
                source.ReadExactly(offset + at, part);
                output.Write(part);
                at += part.Length;
            }
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>The same bytes with other words about them.</summary>
    public PdfStream With(PdfDict other) => new(other, source, offset, Length, open);

    internal PdfStream Opened(PdfDict about, Func<byte[], byte[]> with) => new(about, source, offset, Length, with);

    /// <summary>A new one with this content, packed.</summary>
    public static PdfStream Packed(byte[] content, PdfDict? about = null)
    {
        var dict = about ?? new PdfDict();
        var packed = Filters.Deflate(content);
        if (packed.Length < content.Length)
        {
            dict["Filter"] = new PdfName("FlateDecode");
            return new PdfStream(dict, packed);
        }

        return new PdfStream(dict, content);
    }
}

/// <summary>Where bytes come from: a file, memory, or a file with something added at its end.</summary>
public interface IByteSource : IDisposable
{
    long Length { get; }
    /// <summary>Reads as many as there are, up to the size of the target.</summary>
    int Read(long offset, Span<byte> target);
}

public static class ByteSources
{
    public static void ReadExactly(this IByteSource source, long offset, Span<byte> target)
    {
        while (target.Length > 0)
        {
            int read = source.Read(offset, target);
            if (read <= 0)
                throw new PdfFormatException("The file ends too early.");
            offset += read;
            target = target[read..];
        }
    }

    public static void CopyTo(this IByteSource source, Stream target)
    {
        var buffer = new byte[1 << 20];
        for (long at = 0; at < source.Length;)
        {
            int read = source.Read(at, buffer);
            if (read <= 0)
                throw new EndOfStreamException();
            target.Write(buffer, 0, read);
            at += read;
        }
    }
}

public sealed class MemorySource(byte[] data) : IByteSource
{
    public byte[] Data => data;
    public long Length => data.Length;

    public int Read(long offset, Span<byte> target)
    {
        if (offset >= data.Length)
            return 0;
        int count = (int)Math.Min(target.Length, data.Length - offset);
        data.AsSpan((int)offset, count).CopyTo(target);
        return count;
    }

    public void Dispose() { }
}

public sealed class FileSource : IByteSource
{
    private readonly ReaderWriterLockSlim _moving = new();
    private Microsoft.Win32.SafeHandles.SafeFileHandle _file;
    private FileStream? _stream;

    /// <summary>Others may still rename, replace or delete the file while it is open here.</summary>
    /// <param name="keepAsItIs">Nobody may write into it meanwhile, which only Windows can promise.</param>
    public FileSource(string path, bool keepAsItIs = false)
    {
        _file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, (keepAsItIs ? FileShare.Read : FileShare.ReadWrite) | FileShare.Delete, FileOptions.RandomAccess);
        Length = RandomAccess.GetLength(_file);
    }

    internal FileSource(FileStream stream)
    {
        (_stream, _file) = (stream, stream.SafeFileHandle);
        Length = RandomAccess.GetLength(_file);
    }

    public long Length { get; }

    /// <summary>It is a temporary file that nobody else knows of.</summary>
    internal bool IsOurs => _stream is not null;

    public int Read(long offset, Span<byte> target)
    {
        _moving.EnterReadLock();
        try
        {
            return RandomAccess.Read(_file, target, offset);
        }
        finally
        {
            _moving.ExitReadLock();
        }
    }

    /// <summary>Lets go of the file and goes on with a copy of it, which belongs to this one from now on.</summary>
    internal void MoveTo(FileSource copy)
    {
        _moving.EnterWriteLock();
        try
        {
            Close();
            (_file, _stream) = (copy._file, copy._stream);
        }
        finally
        {
            _moving.ExitWriteLock();
        }
    }

    private void Close()
    {
        _file.Dispose();
        _stream?.Dispose();
    }

    public void Dispose() => Close();
}

/// <summary>A file with something after its end, without copying either.</summary>
public sealed class JoinedSource(IByteSource first, byte[] second) : IByteSource
{
    public long Length => first.Length + second.Length;

    public int Read(long offset, Span<byte> target)
    {
        if (offset < first.Length)
            return first.Read(offset, target[..(int)Math.Min(target.Length, first.Length - offset)]);
        offset -= first.Length;
        int count = (int)Math.Min(target.Length, second.Length - offset);
        if (count <= 0)
            return 0;
        second.AsSpan((int)offset, count).CopyTo(target);
        return count;
    }

    /// <summary>The first part belongs to whoever opened it.</summary>
    public void Dispose() { }
}

public static class PdfValues
{
    public static bool TryNumber(object? value, [NotNullWhen(true)] out double number)
    {
        number = value switch { long whole => whole, double real => real, int small => small, _ => double.NaN };
        return !double.IsNaN(number);
    }

    public static double Number(object? value, double otherwise = 0) => TryNumber(value, out double number) ? number : otherwise;

    /// <summary>A copy that can be changed. What it refers to stays the same.</summary>
    public static object? Clone(object? value) => value switch
    {
        PdfDict dict => CloneDict(dict),
        PdfArray array => new PdfArray(array.Select(Clone)),
        PdfStream stream => stream.With(CloneDict(stream.Dict)),
        _ => value
    };

    private static PdfDict CloneDict(PdfDict dict)
    {
        var copy = new PdfDict();
        foreach (var (key, value) in dict)
            copy[key] = Clone(value);
        return copy;
    }
}
