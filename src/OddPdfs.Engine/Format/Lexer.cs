using System.Globalization;
using System.Text;

namespace OddPdfs.Engine.Format;

/// <summary>Reads the parts of a PDF one after the other, from a file or from the content of a page.</summary>
public sealed class Lexer
{
    private readonly IByteSource _source;
    private readonly byte[] _buffer;
    private long _start;
    private int _count, _at;
    private const int MaxDepth = 200;

    public Lexer(IByteSource source, long position = 0)
    {
        _source = source;
        _buffer = new byte[(int)Math.Clamp(source.Length, 16, 8192)];
        _start = position;
    }

    public Lexer(byte[] data) : this(new MemorySource(data)) { }

    public long Position
    {
        get => _start + _at;
        set
        {
            if (value >= _start && value <= _start + _count)
            {
                _at = (int)(value - _start);
                return;
            }

            (_start, _count, _at) = (value, 0, 0);
        }
    }

    public int Peek()
    {
        if (_at < _count)
            return _buffer[_at];
        _start += _count;
        _at = 0;
        _count = Math.Max(0, _source.Read(_start, _buffer));
        return _count == 0 ? -1 : _buffer[0];
    }

    public int Next()
    {
        int c = Peek();
        if (c >= 0)
            _at++;
        return c;
    }

    public static bool IsSpace(int c) => c is 0 or 9 or 10 or 12 or 13 or 32;
    public static bool IsDelimiter(int c) => c is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';

    public void SkipSpace()
    {
        while (true)
        {
            int c = Peek();
            if (c == '%')
                while (c is not (10 or 13 or -1))
                    c = Next();
            else if (IsSpace(c))
                Next();
            else
                return;
        }
    }

    /// <summary>A word that is not a value: obj, endobj, stream, or what to draw in the content of a page.</summary>
    public sealed record Keyword(string Text);

    public static readonly object EndOfFile = new(), EndOfArray = new(), EndOfDict = new();

    /// <summary>The next value, or a <see cref="Keyword"/>. In a file, two numbers and an R are a reference.</summary>
    public object? Read(bool references = true, int depth = 0)
    {
        if (depth > MaxDepth)
            throw new PdfFormatException("The file is nested too deeply.");
        SkipSpace();
        int c = Peek();
        switch (c)
        {
            case -1:
                return EndOfFile;
            case '/':
                Next();
                return ReadName();
            case '(':
                Next();
                return ReadString();
            case '[':
                Next();
                return ReadArray(references, depth);
            case ']':
                Next();
                return EndOfArray;
            case '<':
                Next();
                if (Peek() != '<')
                    return ReadHex();
                Next();
                return ReadDict(references, depth);
            case '>':
                Next();
                if (Peek() == '>')
                    Next();
                return EndOfDict;
            case '{' or '}' or ')':
                Next();
                return new Keyword(((char)c).ToString());
            case '+' or '-' or '.' or (>= '0' and <= '9'):
                return ReadNumber(references);
            default:
                var word = new StringBuilder();
                while (Peek() is var next && next >= 0 && !IsSpace(next) && !IsDelimiter(next) && word.Length < 128)
                    word.Append((char)Next());
                return word.ToString() switch
                {
                    "true" => true,
                    "false" => false,
                    "null" => null,
                    var other => new Keyword(other)
                };
        }
    }

    private PdfName ReadName()
    {
        var name = new List<byte>(16);
        while (Peek() is var c && c >= 0 && !IsSpace(c) && !IsDelimiter(c))
        {
            Next();
            if (c == '#' && Hex(Peek()) is >= 0 and var high)
            {
                Next();
                if (Hex(Peek()) is >= 0 and var low)
                {
                    Next();
                    c = high * 16 + low;
                }
                else
                {
                    name.Add((byte)'#');
                    c = "0123456789ABCDEF"[high];
                }
            }

            name.Add((byte)c);
        }

        // One letter per byte, so that writing it again gives the same bytes.
        return new PdfName(Encoding.Latin1.GetString(name.ToArray()));
    }

    private static int Hex(int c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => c - 'a' + 10,
        >= 'A' and <= 'F' => c - 'A' + 10,
        _ => -1
    };

    private PdfString ReadHex()
    {
        var bytes = new List<byte>();
        int high = -1;
        while (Next() is var c && c is not ('>' or -1))
        {
            if (Hex(c) is not (>= 0 and var digit))
                continue;
            if (high < 0)
                high = digit;
            else
            {
                bytes.Add((byte)(high * 16 + digit));
                high = -1;
            }
        }

        if (high >= 0)
            bytes.Add((byte)(high * 16));
        return new PdfString([.. bytes], hex: true);
    }

    private PdfString ReadString()
    {
        var bytes = new List<byte>();
        for (int open = 1; ;)
        {
            int c = Next();
            switch (c)
            {
                case -1:
                    return new PdfString([.. bytes]);
                case '(':
                    open++;
                    break;
                case ')' when --open == 0:
                    return new PdfString([.. bytes]);
                case 13:
                    if (Peek() == 10)
                        Next();
                    c = 10;
                    break;
                case '\\':
                    c = Next();
                    if (c is >= '0' and <= '7')
                    {
                        c -= '0';
                        for (int i = 0; i < 2 && Peek() is >= '0' and <= '7'; i++)
                            c = c * 8 + Next() - '0';
                        break;
                    }

                    if (c == 13)
                    {
                        if (Peek() == 10)
                            Next();
                        continue;
                    }

                    if (c is 10 or -1)
                        continue;
                    c = c switch { 'n' => 10, 'r' => 13, 't' => 9, 'b' => 8, 'f' => 12, _ => c };
                    break;
            }

            bytes.Add((byte)c);
        }
    }

    private object? ReadNumber(bool references)
    {
        object number = ReadPlainNumber();
        if (!references || number is not long first || first is < 0 or > int.MaxValue)
            return number;
        // Perhaps "12 0 R".
        long after = Position;
        SkipSpace();
        if (Peek() is >= '0' and <= '9' && ReadPlainNumber() is long second and >= 0 and <= 65535)
        {
            SkipSpace();
            if (Peek() == 'R')
            {
                Next();
                if (Peek() is var c && (c < 0 || IsSpace(c) || IsDelimiter(c)))
                    return new PdfRef((int)first, (int)second);
            }
        }

        Position = after;
        return number;
    }

    private object ReadPlainNumber()
    {
        Span<char> text = stackalloc char[64];
        int length = 0;
        bool real = false;
        while (Peek() is var c && c is '+' or '-' or '.' or (>= '0' and <= '9'))
        {
            Next();
            // "--5" and "5-3" are in real files. Readers take the first minus and stop at the second.
            if (c is '+' || (c is '-' && length > 0) || (c is '.' && real))
                continue;
            real |= c is '.';
            if (length < text.Length)
                text[length++] = (char)c;
        }

        if (!real && long.TryParse(text[..length], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole))
            return whole;
        return double.TryParse(text[..length], NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ? number : 0L;
    }

    private PdfArray ReadArray(bool references, int depth)
    {
        var array = new PdfArray();
        while (true)
        {
            var item = Read(references, depth + 1);
            if (ReferenceEquals(item, EndOfArray))
                return array;
            if (ReferenceEquals(item, EndOfFile) || ReferenceEquals(item, EndOfDict) || item is Keyword { Text: "endobj" })
                throw new PdfFormatException("A list has no end.");
            if (item is not Keyword)
                array.Add(item);
        }
    }

    private PdfDict ReadDict(bool references, int depth)
    {
        var dict = new PdfDict();
        while (true)
        {
            var key = Read(references, depth + 1);
            if (ReferenceEquals(key, EndOfDict))
                return dict;
            if (ReferenceEquals(key, EndOfFile) || key is Keyword { Text: "endobj" or "stream" })
                throw new PdfFormatException("A dictionary has no end.");
            if (key is not PdfName name)
                continue;
            var value = Read(references, depth + 1);
            if (ReferenceEquals(value, EndOfDict))
                return dict;
            if (value is Keyword || ReferenceEquals(value, EndOfFile))
                throw new PdfFormatException("A dictionary has a value that is none.");
            if (value is not null)
                dict[name.Value] = value;
        }
    }
}
