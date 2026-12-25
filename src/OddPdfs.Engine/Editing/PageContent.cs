using System.Globalization;
using System.Text;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>What is drawn on a page.</summary>
internal static class PageContent
{
    /// <summary>Draws something on top of a page, whatever state its own drawing leaves behind.</summary>
    /// <param name="kind">Where the names in it belong: XObject or Font.</param>
    public static void Append(PdfFile.Edit edit, PdfRef page, string content, string kind, PdfDict names)
    {
        var dict = edit.ChangeDict(page);
        var parts = edit.Get(dict.Get("Contents")) switch { PdfArray many => many, PdfStream => PdfArray.Of(dict.Get("Contents")), _ => [] };
        dict["Contents"] = new PdfArray([edit.Add(new PdfStream([], "q\n"u8.ToArray())), .. parts, edit.Add(PdfStream.Packed(Encoding.Latin1.GetBytes("\nQ\n" + content)))]);
        // The resources may be shared with other pages, so this page gets its own.
        var resources = (PdfDict?)PdfValues.Clone(edit.Dict(Pages.Inherit(edit.Get, dict, "Resources"))) ?? new PdfDict();
        var list = (PdfDict?)PdfValues.Clone(edit.Dict(resources.Get(kind))) ?? new PdfDict();
        foreach (var (name, value) in names)
            list[name] = value;
        resources[kind] = list;
        dict["Resources"] = resources;
    }

    private static string N(double value) => PdfWriter.Format(value);

    /// <summary>
    /// Writes words on a page without showing them, where they are in its picture. So a scan can be searched and copied.
    /// </summary>
    public static void AppendWords(PdfFile.Edit edit, PdfRef page, PageShape shape, IEnumerable<(string Text, RectD Area)> words)
    {
        var list = words.Where(word => word.Text.Length > 0 && !word.Area.IsEmpty).ToList();
        if (list.Count == 0)
            return;
        var letters = new HiddenLetters(list.Select(word => word.Text));
        var content = new StringBuilder("BT 3 Tr\n");
        PointD origin = shape.ToFile(new PointD(0, 0)), right = shape.ToFile(new PointD(1, 0)), up = shape.ToFile(new PointD(0, -1));
        double ux = right.X - origin.X, uy = right.Y - origin.Y, vx = up.X - origin.X, vy = up.Y - origin.Y;
        foreach (var (text, area) in list)
        {
            var runs = letters.Runs(TextRepair.OnPaper(text));
            int count = runs.Sum(run => run.Codes.Length);
            if (count == 0)
                continue;
            double size = Math.Max(1, area.Height), stretch = area.Width / (count * HiddenLetters.Width * size) * 100, x = area.Left;
            content.Append(CultureInfo.InvariantCulture, $"{N(stretch)} Tz");
            for (int i = 0; i < runs.Count; i++)
            {
                var (font, codes) = runs[i];
                // Letters hang a little below the line they stand on.
                var at = shape.ToFile(new PointD(x, area.Bottom - size * 0.2));
                content.Append(CultureInfo.InvariantCulture, $" /OddText{font} {N(size)} Tf {N(ux)} {N(uy)} {N(vx)} {N(vy)} {N(at.X)} {N(at.Y)} Tm <{Convert.ToHexString(codes)}{(i == runs.Count - 1 ? "20" : "")}> Tj");
                x += area.Width * codes.Length / count;
            }

            content.Append('\n');
        }

        Append(edit, page, content.Append("ET").ToString(), "Font", letters.AddFonts(edit));
    }

    /// <summary>
    /// Fonts for text that is there but not shown, in any script. Every letter is one byte, and a table says what it means.
    /// The way OddSnap does it.
    /// </summary>
    private sealed class HiddenLetters
    {
        /// <summary>Every letter of Courier is this wide, for a size of 1.</summary>
        public const double Width = 0.6;
        private const int First = 0x21, PerFont = 0x100 - First;
        private readonly Dictionary<Rune, int> _places = [];
        private readonly List<Rune> _letters = [];

        public HiddenLetters(IEnumerable<string> texts)
        {
            foreach (var rune in texts.SelectMany(text => text.EnumerateRunes()).Where(rune => rune.Value > ' '))
                if (_places.TryAdd(rune, _letters.Count))
                    _letters.Add(rune);
        }

        public List<(int Font, byte[] Codes)> Runs(string text)
        {
            var runs = new List<(int Font, List<byte> Codes)>();
            foreach (var rune in text.EnumerateRunes())
            {
                if (!_places.TryGetValue(rune, out int place))
                    continue;
                if (runs.Count == 0 || runs[^1].Font != place / PerFont)
                    runs.Add((place / PerFont, []));
                runs[^1].Codes.Add((byte)(First + place % PerFont));
            }

            return [.. runs.Select(run => (run.Font, run.Codes.ToArray()))];
        }

        public PdfDict AddFonts(PdfFile.Edit edit)
        {
            var fonts = new PdfDict();
            for (int font = 0; font * PerFont < _letters.Count; font++)
                fonts[$"OddText{font}"] = edit.Add(new PdfDict
                {
                    ["Type"] = new PdfName("Font"),
                    ["Subtype"] = new PdfName("Type1"),
                    ["BaseFont"] = new PdfName("Courier"),
                    ["Encoding"] = new PdfName("WinAnsiEncoding"),
                    ["ToUnicode"] = edit.Add(PdfStream.Packed(Encoding.ASCII.GetBytes(Meaning(font))))
                });
            return fonts;
        }

        private string Meaning(int font)
        {
            var entries = new List<string> { "<20> <0020>" };
            for (int place = font * PerFont; place < Math.Min(_letters.Count, (font + 1) * PerFont); place++)
                entries.Add($"<{First + place % PerFont:X2}> <{Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(_letters[place].ToString()))}>");
            var table = new StringBuilder("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<00> <FF>\nendcodespacerange\n");
            foreach (var part in entries.Chunk(100))
                table.Append(CultureInfo.InvariantCulture, $"{part.Length} beginbfchar\n{string.Join("\n", part)}\nendbfchar\n");
            return table.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend").ToString();
        }
    }

    /// <summary>
    /// How large every picture on a page is shown at most, in points, by the number of the picture.
    /// </summary>
    public static void FindPictures(PdfFile file, PdfRef page, Dictionary<int, (double Width, double Height)> found)
    {
        var dict = file.Dict(page)!;
        var content = new MemoryStream();
        var parts = file.Resolve(dict.Get("Contents")) switch { PdfArray many => many, PdfStream one => PdfArray.Of(one), _ => [] };
        foreach (var part in parts)
            if (file.Resolve(part) is PdfStream stream)
            {
                content.Write(file.Unpack(stream));
                content.WriteByte((byte)'\n');
            }

        Look(content.ToArray(), file.Dict(Pages.Inherit(file.Resolve, dict, "Resources")), [1, 0, 0, 1, 0, 0], 0);
        foreach (var note in file.Array(dict.Get("Annots")) ?? [])
            if (file.Resolve(file.Dict(file.Dict(note)?.Get("AP"))?.Get("N")) is PdfStream form)
                Look(file.Unpack(form), file.Dict(form.Dict.Get("Resources")), [1, 0, 0, 1, 0, 0], 1);

        void Look(byte[] data, PdfDict? resources, double[] now, int depth)
        {
            if (depth > 12)
                return;
            var pictures = file.Dict(resources?.Get("XObject"));
            var lexer = new Lexer(data);
            var values = new List<object?>();
            var before = new Stack<double[]>();
            while (true)
            {
                object? item;
                try
                {
                    item = lexer.Read(false);
                }
                catch (PdfFormatException)
                {
                    return;
                }

                if (ReferenceEquals(item, Lexer.EndOfFile))
                    return;
                if (item is not Lexer.Keyword { Text: var word })
                {
                    values.Add(item);
                    continue;
                }

                if (word == "q")
                    before.Push(now);
                else if (word == "Q" && before.Count > 0)
                    now = before.Pop();
                else if (word == "cm" && values.Count >= 6)
                    now = Multiply([.. values.TakeLast(6).Select(value => PdfValues.Number(value))], now);
                else if (word == "ID")
                    SkipInlinePicture(lexer);
                else if (word == "Do" && values is [.., PdfName name] && pictures?.Get(name.Value) is { } target && file.Resolve(target) is PdfStream stream)
                {
                    if (stream.Dict.IsName("Subtype", "Form"))
                    {
                        var own = file.Array(stream.Dict.Get("Matrix")) is { Count: 6 } matrix ? Multiply([.. matrix.Select(value => file.Number(value))], now) : now;
                        Look(file.Unpack(stream), file.Dict(stream.Dict.Get("Resources")) ?? resources, own, depth + 1);
                    }
                    else if (target is PdfRef { Number: var number })
                    {
                        double width = Math.Sqrt(now[0] * now[0] + now[1] * now[1]), height = Math.Sqrt(now[2] * now[2] + now[3] * now[3]);
                        found.TryGetValue(number, out var known);
                        found[number] = (Math.Max(known.Width, width), Math.Max(known.Height, height));
                    }
                }

                values.Clear();
            }
        }
    }

    internal static double[] Multiply(double[] a, double[] b) =>
        [a[0] * b[0] + a[1] * b[2], a[0] * b[1] + a[1] * b[3], a[2] * b[0] + a[3] * b[2], a[2] * b[1] + a[3] * b[3], a[4] * b[0] + a[5] * b[2] + b[4], a[4] * b[1] + a[5] * b[3] + b[5]];

    internal static void SkipInlinePicture(Lexer lexer)
    {
        int before = ' ';
        while (lexer.Next() is var c && c >= 0)
        {
            if (c == 'E' && Lexer.IsSpace(before) && lexer.Peek() == 'I')
            {
                lexer.Next();
                if (lexer.Peek() is var after && (after < 0 || Lexer.IsSpace(after)))
                    return;
            }

            before = c;
        }
    }
}
