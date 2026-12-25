using System.Collections.Concurrent;
using System.Collections.Immutable;

namespace OddPdfs.Engine.Format;

/// <summary>
/// The objects of a PDF. What is read from the file is never changed: changes are kept beside it, so that going back to an
/// earlier state costs nothing, and the original stays intact until something is saved.
/// Only takes files that are put together correctly. PDFium makes such a file of all others.
/// </summary>
public sealed class PdfFile
{
    private enum Kind : byte { Free, Plain, Packed }

    /// <param name="Where">The place in the file, or the number of the object that this one is packed in.</param>
    private readonly record struct Entry(Kind Kind, long Where, int Index);

    /// <summary>Everything that was changed up to some moment.</summary>
    public sealed record State(ImmutableDictionary<int, object?> Changes, int NextNumber, PdfDict Trailer);

    private readonly IByteSource _source;
    private readonly Dictionary<int, Entry> _entries = [];
    private readonly ConcurrentDictionary<int, object?> _read = new();
    private readonly ConcurrentDictionary<int, Dictionary<int, object?>> _packs = new();

    public State Current { get; private set; }
    public State Original { get; }
    public IByteSource Source => _source;
    internal long LastTable { get; private set; }
    internal bool HasTableStream { get; private set; }
    public PdfDict Trailer => Current.Trailer;

    /// <summary>The lock it has, opened, or null.</summary>
    public Encryption? Lock { get; }
    internal object? LockEntry { get; }

    private PdfFile(IByteSource source, string? password)
    {
        _source = source;
        var trailer = ReadTables();
        int next = Math.Max((int)PdfValues.Number(trailer.Get("Size"), 1), _entries.Count == 0 ? 1 : _entries.Keys.Max() + 1);
        Original = Current = new State(ImmutableDictionary<int, object?>.Empty, next, trailer);
        if (trailer.Remove("Encrypt", out var entry))
        {
            // Nothing in this one is locked itself, so it is read before there is a key.
            object? Whole(object? value, int depth) => Resolve(value) switch
            {
                _ when depth > 8 => null,
                PdfDict dict => dict.Aggregate(new PdfDict(), (all, item) => { all[item.Key] = Whole(item.Value, depth + 1); return all; }),
                var other => other
            };
            var id = (Resolve(trailer.Get("ID")) as PdfArray)?.FirstOrDefault() is PdfString first ? first.Bytes : [];
            Lock = Whole(entry, 0) is PdfDict about && Encryption.Open(about, id, password) is { } opened ? opened : throw new PdfFormatException("The file is locked.");
            LockEntry = entry;
        }
    }

    /// <param name="isQuick">Does not look whether everything is where it should be.</param>
    /// <exception cref="PdfFormatException">It is locked with another password, or something in it is not where it should be.</exception>
    public static PdfFile Load(IByteSource source, string? password = null, bool isQuick = false)
    {
        PdfFile file;
        try
        {
            file = new PdfFile(source, password);
            if (!isQuick)
                file.Check();
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or OverflowException or InvalidCastException or KeyNotFoundException)
        {
            throw new PdfFormatException("The file is broken: " + ex.Message);
        }

        return file;
    }

    /// <summary>A new file with nothing in it but an empty list of pages.</summary>
    public static PdfFile Create()
    {
        var bytes = "%PDF-1.7\n%\u00E2\u00E3\u00CF\u00D3\n1 0 obj\n<</Type/Catalog/Pages 2 0 R>>\nendobj\n2 0 obj\n<</Type/Pages/Kids[]/Count 0>>\nendobj\n";
        int first = bytes.IndexOf("1 0 obj", StringComparison.Ordinal), second = bytes.IndexOf("2 0 obj", StringComparison.Ordinal), table = bytes.Length;
        bytes += $"xref\n0 3\n0000000000 65535 f \n{first:D10} 00000 n \n{second:D10} 00000 n \ntrailer\n<</Size 3/Root 1 0 R>>\nstartxref\n{table}\n%%EOF\n";
        return Load(new MemorySource(System.Text.Encoding.Latin1.GetBytes(bytes)));
    }

    /// <summary>A file made of these objects, whatever they were read from.</summary>
    internal static PdfFile Of(IReadOnlyDictionary<int, object?> objects, PdfRef root)
    {
        var file = Create();
        var changes = objects.ToImmutableDictionary();
        file.Current = new State(changes.SetItems(new[] { 1, 2 }.Where(number => !objects.ContainsKey(number)).Select(number => KeyValuePair.Create(number, (object?)null))), Math.Max(3, objects.Keys.Max() + 1), new PdfDict { ["Root"] = root });
        return file;
    }

    // Reading

    private PdfDict ReadTables()
    {
        Span<byte> head = stackalloc byte[5];
        if (_source.Read(0, head) < 5 || !head.SequenceEqual("%PDF-"u8))
            throw new PdfFormatException("The file does not begin as a PDF.");
        int tailLength = (int)Math.Min(_source.Length, 2048);
        var tail = new byte[tailLength];
        _source.ReadExactly(_source.Length - tailLength, tail);
        int mark = tail.AsSpan().LastIndexOf("startxref"u8);
        if (mark < 0)
            throw new PdfFormatException("The file has no end.");
        if (new Lexer(new MemorySource(tail), mark + 9).Read(false) is not long position)
            throw new PdfFormatException("The end of the file does not say where its table is.");

        LastTable = position;
        PdfDict? newest = null;
        var seen = new HashSet<long>();
        for (long? at = position; at is { } here && seen.Add(here);)
        {
            var trailer = ReadTable(here, out bool isStream);
            if (newest is null)
                HasTableStream = isStream;
            newest ??= trailer;
            if (!isStream && trailer.Get("XRefStm") is long hidden && seen.Add(hidden))
                ReadTable(hidden, out _);
            at = trailer.Get("Prev") is { } before && PdfValues.TryNumber(before, out double number) ? (long)number : null;
        }

        var result = new PdfDict(newest!);
        foreach (var key in (string[])["Prev", "XRefStm", "W", "Index", "Filter", "DecodeParms", "Length", "Type"])
            result.Remove(key);
        return result;
    }

    private PdfDict ReadTable(long position, out bool isStream)
    {
        if (position < 0 || position >= _source.Length)
            throw new PdfFormatException("A table of the file is not where it should be.");
        var lexer = new Lexer(_source, position);
        lexer.SkipSpace();
        isStream = lexer.Peek() != 'x';
        if (!isStream)
        {
            if (lexer.Read(false) is not Lexer.Keyword { Text: "xref" })
                throw new PdfFormatException("A table of the file is not where it should be.");
            while (true)
            {
                var first = lexer.Read(false);
                if (first is Lexer.Keyword { Text: "trailer" })
                    return lexer.Read() as PdfDict ?? throw new PdfFormatException("A table of the file has no end.");
                if (first is not long start || lexer.Read(false) is not long count || !IsPossible(start, count))
                    throw new PdfFormatException("A table of the file can't be read.");
                for (long i = 0; i < count; i++)
                {
                    if (lexer.Read(false) is not long where || lexer.Read(false) is not long generation || lexer.Read(false) is not Lexer.Keyword kind)
                        throw new PdfFormatException("A table of the file can't be read.");
                    _entries.TryAdd((int)(start + i), kind.Text == "n" && where > 0 ? new Entry(Kind.Plain, where, (int)generation) : default);
                }
            }
        }

        if (ReadObjectAt(position, null) is not PdfStream stream || !stream.Dict.IsName("Type", "XRef"))
            throw new PdfFormatException("A table of the file is not where it should be.");
        var data = Filters.Decode(stream, value => value).Data;
        var widths = ((PdfArray)stream.Dict["W"]!).Select(width => (int)PdfValues.Number(width)).ToArray();
        var index = stream.Dict.Get("Index") as PdfArray ?? PdfArray.Of(0L, stream.Dict.Get("Size"));
        // A table whose rows take no place would never end.
        if (widths.Length < 3 || widths.Any(width => width is < 0 or > 8) || widths.Sum() is not (> 0 and var row))
            throw new PdfFormatException("A table of the file can't be read.");
        int at = 0;
        long Field(int which, long otherwise)
        {
            if (widths[which] == 0)
                return otherwise;
            long value = 0;
            for (int i = 0; i < widths[which]; i++)
                value = value << 8 | data[at++];
            return value;
        }

        for (int part = 0; part + 1 < index.Count; part += 2)
        {
            int start = (int)PdfValues.Number(index[part]), count = (int)PdfValues.Number(index[part + 1]);
            if (!IsPossible(start, count))
                throw new PdfFormatException("A table of the file can't be read.");
            for (int i = 0; i < count && at + row <= data.Length; i++)
            {
                long kind = Field(0, 1), where = Field(1, 0), more = Field(2, 0);
                _entries.TryAdd(start + i, kind switch { 1 => new Entry(Kind.Plain, where, (int)more), 2 => new Entry(Kind.Packed, where, (int)more), _ => default });
            }
        }

        return stream.Dict;
    }

    /// <summary>No real file has as many objects as these numbers would mean.</summary>
    private static bool IsPossible(long start, long count) => start >= 0 && count >= 0 && start + count <= 50_000_000;

    /// <param name="number">What it should be, or null when that is not known.</param>
    private object? ReadObjectAt(long position, int? number) => ReadObject(_source, position, _entries.Count > 0 ? reference => Resolve(reference) : _ => null, number);

    internal static object? ReadObject(IByteSource source, long position, Func<PdfRef, object?> resolve, int? number = null)
    {
        var lexer = new Lexer(source, position);
        if (lexer.Read(false) is not long found || lexer.Read(false) is not long || lexer.Read(false) is not Lexer.Keyword { Text: "obj" } || number is { } wanted && wanted != found)
            throw new PdfFormatException($"Object {number} is not where it should be.");
        var value = lexer.Read();
        if (value is Lexer.Keyword)
            return null;
        if (value is not PdfDict dict)
            return value;
        lexer.SkipSpace();
        long before = lexer.Position;
        if (lexer.Peek() != 's' || lexer.Read(false) is not Lexer.Keyword { Text: "stream" })
        {
            lexer.Position = before;
            return dict;
        }

        if (lexer.Peek() == 13)
            lexer.Next();
        if (lexer.Peek() == 10)
            lexer.Next();
        long start = lexer.Position;
        var length = dict.Get("Length");
        if (length is PdfRef where)
            length = resolve(where);
        if (length is not (long and >= 0 and var size) || start + size > source.Length || !EndsAt(source, start + size))
            size = FindEnd(source, start);
        dict.Remove("Length");
        return new PdfStream(dict, source, start, size);
    }

    private static bool EndsAt(IByteSource source, long position)
    {
        Span<byte> after = stackalloc byte[16];
        after = after[..source.Read(position, after)];
        return after.TrimStart(" \r\n\0\t"u8).StartsWith("endstream"u8);
    }

    private static long FindEnd(IByteSource source, long start)
    {
        var buffer = new byte[65536];
        for (long at = start; at < source.Length; at += buffer.Length - 16)
        {
            int read = source.Read(at, buffer);
            int found = buffer.AsSpan(0, Math.Max(0, read)).IndexOf("endstream"u8);
            if (found >= 0)
            {
                long end = at + found - start;
                Span<byte> last = stackalloc byte[2];
                if (end >= 2 && source.Read(start + end - 2, last) == 2)
                    end -= last[1] == 10 ? last[0] == 13 ? 2 : 1 : last[1] == 13 ? 1 : 0;
                return end;
            }

            if (read < buffer.Length)
                break;
        }

        throw new PdfFormatException("A part of the file has no end.");
    }

    private object? ReadOriginal(int number)
    {
        if (!_entries.TryGetValue(number, out var entry) || entry.Kind == Kind.Free)
            return null;
        if (entry.Kind == Kind.Plain)
            return ReadPlain(number, entry);
        var pack = _packs.GetOrAdd((int)entry.Where, ReadPack);
        return pack.TryGetValue(number, out var value) ? value : throw new PdfFormatException($"Object {number} is not where it should be.");
    }

    private object? ReadPlain(int number, Entry entry)
    {
        var value = ReadObjectAt(entry.Where, number);
        return Lock is null || LockEntry is PdfRef { Number: var own } && own == number ? value : Lock.For(number, entry.Index).Decrypt(value);
    }

    /// <summary>The second number that an object has in the file. Almost always 0.</summary>
    internal int GenerationOf(int number) => _entries.TryGetValue(number, out var entry) && entry.Kind == Kind.Plain ? entry.Index : 0;

    private Dictionary<int, object?> ReadPack(int number)
    {
        if (!_entries.TryGetValue(number, out var entry) || entry.Kind != Kind.Plain || ReadPlain(number, entry) is not PdfStream stream)
            throw new PdfFormatException($"Object {number} is not where it should be.");
        var source = new MemorySource(Filters.Decode(stream, Resolve).Data);
        int count = (int)PdfValues.Number(Resolve(stream.Dict.Get("N"))), first = (int)PdfValues.Number(Resolve(stream.Dict.Get("First")));
        var heads = new Lexer(source);
        var objects = new Dictionary<int, object?>();
        for (int i = 0; i < count; i++)
        {
            if (heads.Read(false) is not long id || heads.Read(false) is not long offset)
                throw new PdfFormatException($"Object {number} can't be read.");
            var value = new Lexer(source, first + offset).Read();
            // The first one counts when there are two.
            objects.TryAdd((int)id, value is Lexer.Keyword || ReferenceEquals(value, Lexer.EndOfFile) ? null : value);
        }

        return objects;
    }

    public object? Get(int number) => Current.Changes.TryGetValue(number, out var changed) ? changed : _read.GetOrAdd(number, ReadOriginal);
    public object? Get(PdfRef reference) => Get(reference.Number);
    /// <summary>As it is in the file, before any change.</summary>
    internal object? GetOriginal(int number) => _read.GetOrAdd(number, ReadOriginal);

    /// <summary>What a value stands for: itself, or what it refers to.</summary>
    public object? Resolve(object? value)
    {
        for (int i = 0; value is PdfRef reference && i < 32; i++)
            value = Get(reference.Number);
        return value is PdfRef ? null : value;
    }

    public PdfDict? Dict(object? value) => Resolve(value) switch { PdfDict dict => dict, PdfStream stream => stream.Dict, _ => null };
    public PdfArray? Array(object? value) => Resolve(value) as PdfArray;
    public string? Name(object? value) => (Resolve(value) as PdfName)?.Value;
    public double Number(object? value, double otherwise = 0) => PdfValues.Number(Resolve(value), otherwise);
    public string? Text(object? value) => Resolve(value) switch { PdfString text => text.ToString(), PdfName name => name.Value, PdfStream stream => new PdfString(Unpack(stream)).ToString(), _ => null };
    public byte[] Unpack(PdfStream stream) => Filters.Decode(stream, Resolve).Data;
    public Filters.Result Decode(PdfStream stream) => Filters.Decode(stream, Resolve);

    public PdfRef CatalogRef => Trailer.Get("Root") is PdfRef root ? root : throw new PdfFormatException("The file has no beginning.");
    public PdfDict Catalog => Dict(CatalogRef) ?? throw new PdfFormatException("The file has no beginning.");

    /// <summary>The numbers of everything there is now.</summary>
    public IEnumerable<int> Numbers => _entries.Where(entry => entry.Value.Kind != Kind.Free).Select(entry => entry.Key).Union(Current.Changes.Keys).Order();

    private void Check()
    {
        if (Dict(Catalog.Get("Pages")) is null)
            throw new PdfFormatException("The file has no pages.");
        // Reads the head of every object, so that a wrong table is found now and not after something was changed.
        Span<byte> head = stackalloc byte[24];
        foreach (var (number, entry) in _entries.OrderBy(entry => entry.Value.Where))
        {
            if (entry.Kind == Kind.Packed && !_entries.ContainsKey((int)entry.Where))
                throw new PdfFormatException($"Object {number} is not where it should be.");
            if (entry.Kind != Kind.Plain)
                continue;
            int read = _source.Read(entry.Where, head);
            var start = head[..Math.Max(0, read)].TrimStart(" \r\n\t\0"u8);
            if (!System.Buffers.Text.Utf8Parser.TryParse(start, out int found, out int used) || found != number || used >= start.Length || !Lexer.IsSpace(start[used]))
                throw new PdfFormatException($"Object {number} is not where it should be.");
        }
    }

    // Changing

    /// <summary>
    /// Changes that belong together. Nothing is different for anyone else until <see cref="Commit"/>, and without it nothing happened.
    /// </summary>
    public sealed class Edit(PdfFile file)
    {
        private readonly State _before = file.Current;
        private readonly Dictionary<int, object?> _changes = [];
        private int _next = file.Current.NextNumber;
        private PdfDict? _trailer;

        public PdfFile File => file;

        /// <summary>As it is with these changes.</summary>
        public object? Get(object? value)
        {
            for (int i = 0; value is PdfRef reference && i < 32; i++)
                value = _changes.TryGetValue(reference.Number, out var changed) ? changed : file.Get(reference.Number);
            return value is PdfRef ? null : value;
        }

        public PdfDict? Dict(object? value) => Get(value) switch { PdfDict dict => dict, PdfStream stream => stream.Dict, _ => null };
        public PdfArray? Array(object? value) => Get(value) as PdfArray;
        public string? Text(object? value) => file.Text(Get(value));
        public byte[] Unpack(PdfStream stream) => Filters.Decode(stream, Get).Data;

        /// <summary>A copy of this object that may be changed and takes its place.</summary>
        public object? Change(PdfRef reference)
        {
            if (!_changes.TryGetValue(reference.Number, out var value))
                _changes[reference.Number] = value = PdfValues.Clone(file.Get(reference.Number));
            return value;
        }

        public PdfDict ChangeDict(PdfRef reference) => Change(reference) switch
        {
            PdfDict dict => dict,
            PdfStream stream => stream.Dict,
            _ => throw new PdfFormatException($"Object {reference.Number} is not what it should be.")
        };

        /// <summary>A dictionary or list in another object, to be changed, wherever it really is.</summary>
        public T ChangeIn<T>(PdfDict owner, string key) where T : class, new()
        {
            if (owner.Get(key) is PdfRef reference)
            {
                if (Change(reference) is T there)
                    return there;
            }
            else if (owner.Get(key) is T own)
                return own;
            var made = new T();
            owner[key] = made;
            return made;
        }

        public PdfRef Add(object? value)
        {
            var reference = new PdfRef(_next++);
            _changes[reference.Number] = value;
            return reference;
        }

        public void Set(PdfRef reference, object? value) => _changes[reference.Number] = value;
        public PdfDict Trailer => _trailer ??= new PdfDict(file.Current.Trailer);
        public PdfDict Catalog => ChangeDict(file.CatalogRef);

        public void Commit()
        {
            if (!ReferenceEquals(file.Current, _before))
                throw new InvalidOperationException("Something else was changed at the same time.");
            file.Current = new State(_before.Changes.SetItems(_changes), _next, _trailer ?? _before.Trailer);
        }
    }

    public Edit Begin() => new(this);
    public bool IsChanged => !ReferenceEquals(Current, Original);
    public void GoTo(State state) => Current = state;
}
