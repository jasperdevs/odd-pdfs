using System.Globalization;
using System.Text;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>A font that a page uses: what its letters mean, how wide they are, and which ones it really has.</summary>
internal sealed class PageFont
{
    private readonly Dictionary<int, string> _meaning = [];
    private readonly Dictionary<int, double> _widths = [];
    private readonly HashSet<int> _used = [];
    private readonly Dictionary<string, int> _codes = new(StringComparer.Ordinal);
    private double _otherWidth;
    private bool _hasAll;

    public int Bytes { get; private set; } = 1;
    public string Name { get; private set; } = "";
    public bool IsBold { get; private set; }
    public bool IsItalic { get; private set; }
    public bool IsSerif { get; private set; }
    public bool IsFixed { get; private set; }
    public double Top { get; private set; } = 0.8;
    public double Bottom { get; private set; } = -0.2;

    /// <summary>Whether its text can be read and written at all.</summary>
    public bool IsKnown { get; private set; }

    public static PageFont Read(Func<object?, object?> get, PdfDict dict)
    {
        var font = new PageFont();
        try
        {
            font.Load(get, dict);
        }
        catch (Exception ex) when (ex is PdfFormatException or InvalidDataException or IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            font.IsKnown = false;
        }

        return font;
    }

    /// <summary>One of the fonts that every reader has, for letters that the font of the file is missing.</summary>
    public static PageFont Standard(PageFont like) => Standard(like.IsFixed, like.IsSerif, like.IsBold, like.IsItalic);

    public static PageFont Standard(bool isFixed, bool isSerif, bool isBold, bool isItalic)
    {
        string name = isFixed ? "Courier" + (isBold, isItalic) switch { (true, true) => "-BoldOblique", (true, _) => "-Bold", (_, true) => "-Oblique", _ => "" }
            : isSerif ? "Times" + (isBold, isItalic) switch { (true, true) => "-BoldItalic", (true, _) => "-Bold", (_, true) => "-Italic", _ => "-Roman" }
            : "Helvetica" + (isBold, isItalic) switch { (true, true) => "-BoldOblique", (true, _) => "-Bold", (_, true) => "-Oblique", _ => "" };
        return Read(value => value, new PdfDict { ["Type"] = new PdfName("Font"), ["Subtype"] = new PdfName("Type1"), ["BaseFont"] = new PdfName(name), ["Encoding"] = new PdfName("WinAnsiEncoding") });
    }

    private (string Family, List<(string Path, string Letter)> Letters)? _twin;
    private bool? _hasTwin;
    private bool _isOurs;

    /// <summary>The name for the resources of a page. Two fonts with the same name have the same letters.</summary>
    public string Key => "Odd" + string.Concat(Name.Where(char.IsAsciiLetterOrDigit)) + (_twin is { } twin ? string.Concat(twin.Letters.Select(one => one.Letter)).Aggregate(2166136261u, (sum, one) => (sum ^ one) * 16777619u).ToString("X8", CultureInfo.InvariantCulture) : "");

    /// <summary>Whether its letters come from an installed font, and look just like those of the file.</summary>
    public bool IsTwin => _twin is not null;

    /// <summary>The same font as it is installed here, for letters that the file left out. They become drawings that are still text.</summary>
    /// <returns>Null when it isn't here, or when the one here has other letters under this name.</returns>
    public PageFont? Twin(bool? isBold = null, bool? isItalic = null)
    {
        if (Fields.Shaper is not { } shaper || FontNames.Read(Name, 0, 0).Family is not { Length: > 0 } family)
            return null;
        // Letters that both have are as wide in both.
        _hasTwin ??= _codes.Where(one => one.Key.Length == 1 && char.IsAsciiLetterOrDigit(one.Key[0])).Take(24).ToList() is var known && known.Count >= (_isOurs ? 0 : 3)
            && known.TrueForAll(one => shaper.Letter(family, IsBold, IsItalic, one.Key) is { } there && Math.Abs(there.Width / 1000 - Width(one.Value)) < 0.004);
        if (_hasTwin != true)
            return null;
        var (bold, italic) = (isBold ?? IsBold, isItalic ?? IsItalic);
        string name = bold == IsBold && italic == IsItalic ? Name : family.Replace(" ", "", StringComparison.Ordinal) + (bold, italic) switch { (true, true) => "-BoldItalic", (true, _) => "-Bold", (_, true) => "-Italic", _ => "" };
        return new PageFont { Name = name, IsBold = bold, IsItalic = italic, IsSerif = IsSerif, IsFixed = IsFixed, Top = Top, Bottom = Bottom, IsKnown = true, _twin = (family, []) };
    }

    private int? TwinCode(string letter)
    {
        if (_twin is not { } twin || twin.Letters.Count >= 255 || Fields.Shaper?.Letter(twin.Family, IsBold, IsItalic, letter) is not { } found)
            return null;
        twin.Letters.Add((found.Path, letter));
        int code = twin.Letters.Count;
        (_widths[code], _meaning[code], _codes[letter]) = (found.Width / 1000, letter, code);
        _used.Add(code);
        return code;
    }

    private PdfDict TwinDict(PdfFile.Edit edit)
    {
        var letters = _twin!.Value.Letters;
        static string Hex(string text) => string.Concat(text.Select(c => ((int)c).ToString("X4", CultureInfo.InvariantCulture)));
        var drawings = new PdfDict();
        var names = new List<object?> { 1L };
        for (int i = 0; i < letters.Count; i++)
        {
            double width = Math.Round(_widths[i + 1] * 1000, 2);
            drawings[$"a{i + 1}"] = edit.Add(PdfStream.Packed(Encoding.Latin1.GetBytes($"{PdfWriter.Format(width)} 0 {Room(letters[i].Path, width, Bottom, Top)} d1 {(letters[i].Path.Length > 0 ? letters[i].Path + " f" : "")}")));
            names.Add(new PdfName($"a{i + 1}"));
        }

        string table = string.Join(' ', letters.Chunk(100).Select((part, at) => $"{part.Length} beginbfchar {string.Join(' ', part.Select((one, i) => $"<{at * 100 + i + 1:X2}> <{Hex(one.Letter)}>"))} endbfchar"));
        var meaning = edit.Add(PdfStream.Packed(Encoding.Latin1.GetBytes($"/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CMapName /Odd def /CMapType 2 def 1 begincodespacerange <00> <FF> endcodespacerange {table} endcmap CMapName currentdict /CMap defineresource pop end end")));
        long flags = 4 | (IsFixed ? 1 : 0) | (IsSerif ? 2 : 0) | (IsItalic ? 64 : 0) | (IsBold ? 1 << 18 : 0);
        return new PdfDict
        {
            ["Type"] = new PdfName("Font"), ["Subtype"] = new PdfName("Type3"), ["Name"] = new PdfName(Key), ["FontBBox"] = PdfArray.Numbers(0, 0, 0, 0), ["FontMatrix"] = PdfArray.Numbers(0.001, 0, 0, 0.001, 0, 0),
            ["FirstChar"] = 1L, ["LastChar"] = (long)letters.Count, ["Widths"] = PdfArray.Numbers([.. letters.Select((_, i) => Math.Round(_widths[i + 1] * 1000, 2))]), ["Resources"] = new PdfDict(),
            ["Encoding"] = new PdfDict { ["Type"] = new PdfName("Encoding"), ["Differences"] = PdfArray.Of([.. names]) }, ["CharProcs"] = drawings, ["ToUnicode"] = meaning,
            ["FontDescriptor"] = new PdfDict { ["Type"] = new PdfName("FontDescriptor"), ["FontName"] = new PdfName(Name), ["Flags"] = flags, ["ItalicAngle"] = IsItalic ? -12L : 0L, ["Ascent"] = Math.Round(Top * 1000), ["Descent"] = Math.Round(Bottom * 1000), ["FontBBox"] = PdfArray.Numbers(0, 0, 0, 0) }
        };
    }

    /// <summary>
    /// Where a letter is, which is what other programs select, mark, and black out. So it is as high as the line, and only
    /// larger where the drawing itself is.
    /// </summary>
    private static string Room(string path, double width, double bottom, double top)
    {
        double left = 0, right = width, low = bottom * 1000, high = top * 1000;
        var numbers = new List<double>();
        foreach (var word in path.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            if (double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                numbers.Add(number);
        for (int i = 0; i + 1 < numbers.Count; i += 2)
            (left, right, low, high) = (Math.Min(left, numbers[i]), Math.Max(right, numbers[i]), Math.Min(low, numbers[i + 1]), Math.Max(high, numbers[i + 1]));
        return $"{Math.Floor(left):0} {Math.Floor(low):0} {Math.Ceiling(right):0} {Math.Ceiling(high):0}";
    }

    private string? _drawing;

    /// <summary>One letter that none of those fonts has either, drawn as a font of the system shows it. It is still text, so it can be found and copied.</summary>
    /// <returns>Null when nothing here can draw it.</returns>
    public static PageFont? Drawn(string letter)
    {
        if (Fields.Shaper is not { } shaper || shaper.Outline(letter, 1000) is not { } path || shaper.Measure(letter, 1000) is not (> 0 and < 10_000 and var width))
            return null;
        var font = new PageFont { Name = "Letter" + string.Concat(letter.Select(c => ((int)c).ToString("X4", CultureInfo.InvariantCulture))), IsKnown = true, _drawing = path };
        font._widths[1] = width / 1000;
        font._meaning[1] = letter;
        font._used.Add(1);
        font._codes[letter] = 1;
        return font;
    }

    public PdfDict ToDict(PdfFile.Edit edit)
    {
        if (_twin is not null)
            return TwinDict(edit);
        if (_drawing is null)
            return ToDict();
        string width = PdfWriter.Format(Math.Round(_widths[1] * 1000, 2)), text = string.Concat(_meaning[1].Select(c => ((int)c).ToString("X4", CultureInfo.InvariantCulture)));
        var drawing = edit.Add(PdfStream.Packed(Encoding.Latin1.GetBytes($"{width} 0 {Room(_drawing, _widths[1] * 1000, Bottom, Top)} d1 {_drawing} f")));
        var meaning = edit.Add(PdfStream.Packed(Encoding.Latin1.GetBytes($"/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CMapName /Odd def /CMapType 2 def 1 begincodespacerange <00> <FF> endcodespacerange 1 beginbfchar <01> <{text}> endbfchar endcmap CMapName currentdict /CMap defineresource pop end end")));
        return new PdfDict
        {
            ["Type"] = new PdfName("Font"), ["Subtype"] = new PdfName("Type3"), ["Name"] = new PdfName(Name), ["FontBBox"] = PdfArray.Numbers(0, 0, 0, 0), ["FontMatrix"] = PdfArray.Numbers(0.001, 0, 0, 0.001, 0, 0),
            ["FirstChar"] = 1L, ["LastChar"] = 1L, ["Widths"] = PdfArray.Numbers(Math.Round(_widths[1] * 1000, 2)), ["Resources"] = new PdfDict(),
            ["Encoding"] = new PdfDict { ["Type"] = new PdfName("Encoding"), ["Differences"] = PdfArray.Of(1L, new PdfName("a1")) }, ["CharProcs"] = new PdfDict { ["a1"] = drawing }, ["ToUnicode"] = meaning
        };
    }

    private PdfDict ToDict() => new() { ["Type"] = new PdfName("Font"), ["Subtype"] = new PdfName("Type1"), ["BaseFont"] = new PdfName(Name), ["Encoding"] = new PdfName("WinAnsiEncoding") };

    private void Load(Func<object?, object?> get, PdfDict dict)
    {
        PdfDict? Dict(object? value) => get(value) switch { PdfDict plain => plain, PdfStream stream => stream.Dict, _ => null };
        double Number(object? value, double otherwise = 0) => PdfValues.Number(get(value), otherwise);
        string kind = (get(dict.Get("Subtype")) as PdfName)?.Value ?? "", full = (get(dict.Get("BaseFont")) as PdfName)?.Value ?? "";
        bool isPart = full.Length > 7 && full[6] == '+';
        Name = isPart ? full[7..] : full;
        // Letters that are drawings can only be used when the file says what they mean.
        double unit = 1;
        if (kind == "Type3")
        {
            if (!dict.ContainsKey("ToUnicode") || get(dict.Get("FontMatrix")) is not PdfArray { Count: 6 } matrix || Number(matrix[0]) is not (> 0 and var across) || Number(matrix[1]) != 0 || Number(matrix[2]) != 0 || Number(matrix[3]) <= 0)
                return;
            (unit, isPart) = (across * 1000, true);
            Name = (get(Dict(dict.Get("FontDescriptor"))?.Get("FontName")) as PdfName)?.Value ?? "";
            _isOurs = Name.Length > 0 && get(dict.Get("Name")) is PdfName { Value: var called } && called.StartsWith("Odd", StringComparison.Ordinal);
        }
        else if (kind.Length == 0)
            return;
        var inner = kind == "Type0" ? Dict((get(dict.Get("DescendantFonts")) as PdfArray)?.FirstOrDefault()) : dict;
        if (inner is null)
            return;
        var about = Dict(inner.Get("FontDescriptor"));
        int flags = (int)Number(about?.Get("Flags"));
        bool Says(params string[] words) => words.Any(word => Name.Contains(word, StringComparison.OrdinalIgnoreCase));
        IsFixed = (flags & 1) != 0 || Says("Courier", "Mono", "Consolas");
        IsSerif = (flags & 2) != 0 && !Says("Arial", "Helvetica", "Sans") || Says("Times", "Georgia", "Garamond", "Cambria", "Roman", "Serif") && !Says("Sans");
        IsBold = (flags & 1 << 18) != 0 || Says("Bold", "Black", "Heavy") || Number(about?.Get("StemV")) >= 140;
        IsItalic = (flags & 64) != 0 || Says("Italic", "Oblique");
        double top = Number(about?.Get("Ascent")) / 1000, bottom = Number(about?.Get("Descent")) / 1000;
        (Top, Bottom) = (top is > 0.4 and < 1.5 ? top : 0.8, bottom is < 0 and > -0.8 ? bottom : -0.2);
        bool isEmbedded = about is not null && (about.ContainsKey("FontFile") || about.ContainsKey("FontFile2") || about.ContainsKey("FontFile3"));
        var said = get(dict.Get("ToUnicode")) is PdfStream table ? ReadMeaning(Filters.Decode(table, get).Data) : null;
        if (kind == "Type0")
        {
            // Other ways to number letters are for Chinese, Japanese, and Korean, mostly in old files.
            if (get(dict.Get("Encoding")) is not PdfName { Value: "Identity-H" } || said is null or { Count: 0 })
                return;
            Bytes = 2;
            _otherWidth = Number(inner.Get("DW"), 1000) / 1000;
            ReadWidths(get, get(inner.Get("W")) as PdfArray ?? []);
            foreach (var (code, text) in said)
                _meaning[code] = text;
            // A table can speak of more letters than the font has. Those that have a width of their own are there.
            _hasAll = _widths.Count == 0;
            foreach (int code in said.Keys)
                if (_hasAll || _widths.ContainsKey(code))
                    _used.Add(code);
        }
        else
        {
            var encoding = get(dict.Get("Encoding"));
            string? start = encoding is PdfName { Value: var named } ? named : (get((encoding as PdfDict)?.Get("BaseEncoding")) as PdfName)?.Value;
            bool isStandard = IsStandardName(Name), isSymbol = Name is "Symbol" or "ZapfDingbats";
            // A font that comes with the file can have an order of its own, and nothing says which one.
            bool isGuess = start is null && isEmbedded && said is null || kind == "Type3";
            if (!isSymbol)
                for (int code = 32; code < 256; code++)
                    if (Letters.Of(code, start ?? (kind == "TrueType" ? "WinAnsiEncoding" : "StandardEncoding")) is { } letter && !isGuess)
                        _meaning[code] = letter;
            int at = 0;
            foreach (var item in get((encoding as PdfDict)?.Get("Differences")) as PdfArray ?? [])
                if (get(item) is PdfName glyph)
                {
                    if (Letters.OfName(glyph.Value) is { } letter)
                        _meaning[at] = letter;
                    else
                        _meaning.Remove(at);
                    at++;
                }
                else
                    at = (int)Number(item);
            foreach (var (code, text) in said ?? [])
                _meaning[code] = text;
            if (get(dict.Get("Widths")) is PdfArray widths)
            {
                int first = (int)Number(dict.Get("FirstChar"));
                for (int i = 0; i < widths.Count && i < 256; i++)
                    _widths[first + i] = Number(widths[i]) * unit / 1000;
                _otherWidth = Number(about?.Get("MissingWidth")) / 1000;
            }
            else if (isStandard)
                foreach (var (code, text) in _meaning)
                    _widths[code] = PdfView.StandardWidth(Name, text[0]);
            else
                return;
            _hasAll = kind != "Type3" && (!isPart && !isEmbedded || isStandard && !isEmbedded);
            foreach (int code in _meaning.Keys)
                if (_hasAll || said?.ContainsKey(code) == true || !isPart)
                    if (_widths.GetValueOrDefault(code) > 0)
                        _used.Add(code);
        }

        foreach (int code in _used.Order())
            _codes.TryAdd(_meaning[code], code);
        IsKnown = _meaning.Count > 0;
    }

    private static bool IsStandardName(string name) => name is "Symbol" or "ZapfDingbats" || name.Split('-', ',')[0] is "Helvetica" or "Times" or "Courier" or "Arial" or "TimesNewRoman" or "CourierNew" or "ArialMT" or "TimesNewRomanPSMT" or "CourierNewPSMT";

    private void ReadWidths(Func<object?, object?> get, PdfArray list)
    {
        for (int i = 0; i + 1 < list.Count;)
        {
            int first = (int)PdfValues.Number(get(list[i]));
            if (get(list[i + 1]) is PdfArray each)
            {
                for (int k = 0; k < each.Count; k++)
                    _widths[first + k] = PdfValues.Number(get(each[k])) / 1000;
                i += 2;
            }
            else if (i + 2 < list.Count)
            {
                int last = Math.Min(65535, (int)PdfValues.Number(get(list[i + 1])));
                double width = PdfValues.Number(get(list[i + 2])) / 1000;
                for (int code = first; code <= last; code++)
                    _widths[code] = width;
                i += 3;
            }
            else
                return;
        }
    }

    private static Dictionary<int, string> ReadMeaning(byte[] table)
    {
        var meaning = new Dictionary<int, string>();
        var lexer = new Lexer(table);
        var values = new List<object?>();
        static int Code(object? value) => value is PdfString { Bytes: var bytes } ? bytes.Aggregate(0, (sum, one) => sum << 8 | one) : 0;
        static string Text(object? value) => value is PdfString { Bytes: var bytes } ? bytes.Length == 1 ? ((char)bytes[0]).ToString() : Encoding.BigEndianUnicode.GetString(bytes) : "";
        void Say(int code, string text)
        {
            if (text.Length > 0 && text[0] != '\0' && text[0] != '\uFFFD' && meaning.Count < 70_000)
                meaning[code] = text;
        }

        while (true)
        {
            var item = lexer.Read(false);
            if (ReferenceEquals(item, Lexer.EndOfFile))
                return meaning;
            if (item is not Lexer.Keyword { Text: var word })
            {
                values.Add(item);
                continue;
            }

            if (word == "endbfchar")
                for (int i = 0; i + 1 < values.Count; i += 2)
                    Say(Code(values[i]), Text(values[i + 1]));
            else if (word == "endbfrange")
                for (int i = 0; i + 2 < values.Count; i += 3)
                {
                    int first = Code(values[i]), last = Math.Min(Code(values[i + 1]), first + 65535);
                    if (values[i + 2] is PdfArray each)
                        for (int k = 0; k < each.Count && first + k <= last; k++)
                            Say(first + k, Text(each[k]));
                    else if (Text(values[i + 2]) is { Length: > 0 } start)
                        for (int code = first; code <= last; code++)
                            Say(code, start[..^1] + (char)(start[^1] + (code - first)));
                }

            values.Clear();
        }
    }

    /// <summary>The page shows this one, so the font has it, whatever its tables say.</summary>
    public void Uses(int code)
    {
        if (_used.Add(code) && _meaning.TryGetValue(code, out var text))
            _codes[text] = code;
    }

    public double Width(int code) => _widths.TryGetValue(code, out double width) ? width : _otherWidth;
    public string? Meaning(int code) => _meaning.GetValueOrDefault(code);
    public int? CodeOf(string letter) => _codes.TryGetValue(letter, out int code) ? code : TwinCode(letter);
    public IEnumerable<int> CodesIn(byte[] text)
    {
        for (int i = 0; i + Bytes <= text.Length; i += Bytes)
            yield return Bytes == 1 ? text[i] : text[i] << 8 | text[i + 1];
    }

    public byte[] BytesOf(int code) => Bytes == 1 ? [(byte)code] : [(byte)(code >> 8), (byte)code];
}

/// <summary>What the numbers and names of letters in simple fonts mean.</summary>
internal static class Letters
{
    private const string WinHigh = "\u20AC\0\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0160\u2039\u0152\0\u017D\0\0\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u0161\u203A\u0153\0\u017E\u0178";
    private const string MacHigh = "\u00C4\u00C5\u00C7\u00C9\u00D1\u00D6\u00DC\u00E1\u00E0\u00E2\u00E4\u00E3\u00E5\u00E7\u00E9\u00E8\u00EA\u00EB\u00ED\u00EC\u00EE\u00EF\u00F1\u00F3\u00F2\u00F4\u00F6\u00F5\u00FA\u00F9\u00FB\u00FC\u2020\u00B0\u00A2\u00A3\u00A7\u2022\u00B6\u00DF\u00AE\u00A9\u2122\u00B4\u00A8\u2260\u00C6\u00D8\u221E\u00B1\u2264\u2265\u00A5\u00B5\u2202\u2211\u220F\u03C0\u222B\u00AA\u00BA\u03A9\u00E6\u00F8\u00BF\u00A1\u00AC\u221A\u0192\u2248\u2206\u00AB\u00BB\u2026\u00A0\u00C0\u00C3\u00D5\u0152\u0153\u2013\u2014\u201C\u201D\u2018\u2019\u00F7\u25CA\u00FF\u0178\u2044\u20AC\u2039\u203A\uFB01\uFB02\u2021\u00B7\u201A\u201E\u2030\u00C2\u00CA\u00C1\u00CB\u00C8\u00CD\u00CE\u00CF\u00CC\u00D3\u00D4\uF8FF\u00D2\u00DA\u00DB\u00D9\u0131\u02C6\u02DC\u00AF\u02D8\u02D9\u02DA\u00B8\u02DD\u02DB\u02C7";

    // From 0xA1 on, with a space where nothing is.
    private const string StandardHigh = "\u00A1\u00A2\u00A3\u2044\u00A5\u0192\u00A7\u00A4'\u201C\u00AB\u2039\u203A\uFB01\uFB02 \u2013\u2020\u2021\u00B7 \u00B6\u2022\u201A\u201E\u201D\u00BB\u2026\u2030 \u00BF \u0060\u00B4\u02C6\u02DC\u00AF\u02D8\u02D9\u00A8 \u02DA\u00B8 \u02DD\u02DB\u02C7\u2014                \u00C6 \u00AA    \u0141\u00D8\u0152\u00BA     \u00E6   \u0131  \u0142\u00F8\u0153\u00DF    ";

    private static readonly Dictionary<string, string> Names = Read();

    private static Dictionary<string, string> Read()
    {
        const string names = "space 20 exclam 21 quotedbl 22 numbersign 23 dollar 24 percent 25 ampersand 26 quotesingle 27 parenleft 28 parenright 29 asterisk 2A plus 2B comma 2C hyphen 2D period 2E slash 2F zero 30 one 31 two 32 three 33 four 34 five 35 six 36 seven 37 eight 38 nine 39 colon 3A semicolon 3B less 3C equal 3D greater 3E question 3F at 40 bracketleft 5B backslash 5C bracketright 5D asciicircum 5E underscore 5F grave 60 braceleft 7B bar 7C braceright 7D asciitilde 7E "
            + "nbspace A0 exclamdown A1 cent A2 sterling A3 currency A4 yen A5 brokenbar A6 section A7 dieresis A8 copyright A9 ordfeminine AA guillemotleft AB logicalnot AC sfthyphen AD registered AE macron AF degree B0 plusminus B1 twosuperior B2 threesuperior B3 acute B4 mu B5 paragraph B6 periodcentered B7 middot B7 cedilla B8 onesuperior B9 ordmasculine BA guillemotright BB onequarter BC onehalf BD threequarters BE questiondown BF multiply D7 divide F7 germandbls DF AE C6 ae E6 Oslash D8 oslash F8 Eth D0 eth F0 Thorn DE thorn FE dotlessi 131 Lslash 141 lslash 142 OE 152 oe 153 florin 192 circumflex 2C6 caron 2C7 breve 2D8 dotaccent 2D9 ring 2DA ogonek 2DB tilde 2DC hungarumlaut 2DD "
            + "endash 2013 emdash 2014 quoteleft 2018 quoteright 2019 quotesinglbase 201A quotedblleft 201C quotedblright 201D quotedblbase 201E dagger 2020 daggerdbl 2021 bullet 2022 ellipsis 2026 perthousand 2030 guilsinglleft 2039 guilsinglright 203A fraction 2044 Euro 20AC trademark 2122 minus 2212 infinity 221E notequal 2260 lessequal 2264 greaterequal 2265 approxequal 2248 fi FB01 fl FB02 ff FB00 ffi FB03 ffl FB04 Dcroat 110 dcroat 111 Idotaccent 130 Scedilla 15E scedilla 15F Gbreve 11E gbreve 11F Aogonek 104 aogonek 105 Eogonek 118 eogonek 119 Iogonek 12E iogonek 12F Uogonek 172 uogonek 173";
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        var parts = names.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i += 2)
            found[parts[i]] = Plain((char)int.Parse(parts[i + 1], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        // The names of letters with accents are the letter and the accent.
        foreach (var (accent, mark) in (ReadOnlySpan<(string, char)>)[("acute", '\u0301'), ("grave", '\u0300'), ("circumflex", '\u0302'), ("dieresis", '\u0308'), ("tilde", '\u0303'), ("ring", '\u030A'), ("caron", '\u030C'), ("cedilla", '\u0327'), ("macron", '\u0304'), ("hungarumlaut", '\u030B'), ("dotaccent", '\u0307')])
            for (char letter = 'A'; letter <= 'z'; letter++)
                if (char.IsAsciiLetter(letter) && $"{letter}{mark}".Normalize(NormalizationForm.FormC) is { Length: 1 } one)
                    found.TryAdd(letter + accent, one);
        return found;
    }

    private static string Plain(char letter) => letter switch { '\uFB01' => "fi", '\uFB02' => "fl", '\uFB00' => "ff", '\uFB03' => "ffi", '\uFB04' => "ffl", '\u00A0' => " ", _ => letter.ToString() };

    public static string? Of(int code, string encoding)
    {
        char letter = code switch
        {
            < 32 or 127 or > 255 => '\0',
            < 127 => encoding == "StandardEncoding" ? code switch { 39 => '\u2019', 96 => '\u2018', _ => (char)code } : (char)code,
            _ when encoding == "MacRomanEncoding" => MacHigh[code - 128],
            _ when encoding == "WinAnsiEncoding" => code < 160 ? WinHigh[code - 128] : (char)code,
            < 161 => '\0',
            _ => StandardHigh[code - 161] is ' ' ? '\0' : StandardHigh[code - 161]
        };
        return letter == '\0' ? null : Plain(letter);
    }

    public static string? OfName(string name)
    {
        if (name.Length == 1 && char.IsAsciiLetter(name[0]))
            return name;
        if (Names.TryGetValue(name, out var found))
            return found;
        int dot = name.IndexOf('.', StringComparison.Ordinal);
        if (dot > 0)
            return OfName(name[..dot]);
        if ((name.StartsWith("uni", StringComparison.Ordinal) && name.Length == 7 || name.StartsWith('u') && name.Length is >= 5 and <= 7)
            && int.TryParse(name.AsSpan(name.StartsWith("uni", StringComparison.Ordinal) ? 3 : 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code) && code is >= 32 and < 0x110000 and not (>= 0xD800 and < 0xE000))
            return code < 0x10000 ? Plain((char)code) : char.ConvertFromUtf32(code);
        return null;
    }
}
