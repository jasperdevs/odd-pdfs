using System.Globalization;
using System.Text;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

public enum NoteKind { Highlight, Underline, StrikeOut, Ink, Text, Note, Rectangle, Oval, Line, Arrow, Picture, Other }

public readonly record struct Ink(byte R, byte G, byte B)
{
    internal string Fill => $"{N(R)} {N(G)} {N(B)} rg";
    internal string Stroke => $"{N(R)} {N(G)} {N(B)} RG";
    internal PdfArray Array => PdfArray.Numbers(R / 255d, G / 255d, B / 255d);
    private static string N(byte value) => PdfWriter.Format(value / 255d);
}

/// <summary>Something that was put on a page: a highlight, a drawing, text, a signature.</summary>
/// <param name="Area">On the page as it is shown.</param>
/// <param name="IsOurs">Whether OddPDFs knows how to draw it again in another color or size.</param>
public sealed record Note(PdfRef Reference, int Page, NoteKind Kind, RectD Area, string Text, string Author, Ink Color, double Size, bool IsOurs, DateTimeOffset? Changed, IReadOnlyList<RectD> Lines)
{
    /// <summary>The font of text, and where its lines are held.</summary>
    public TextLook Look { get; init; }
    /// <summary>From where to where a line or an arrow goes.</summary>
    public (PointD From, PointD To)? Ends { get; init; }
    /// <summary>Whether the inside of a rectangle or an oval has a color.</summary>
    public bool IsFilled { get; init; }
}

/// <summary>
/// Notes as the PDF standard has them, each with the picture of how it looks. So every other reader shows them, and shows
/// them the same.
/// </summary>
public static class Notes
{
    private const string Ours = "OddPDFs";
    private static string N(double value) => PdfWriter.Format(value);

    // Reading

    public static IReadOnlyList<Note> List(PdfFile file, IReadOnlyList<PdfRef> pages, int page, PageShape shape)
    {
        var notes = new List<Note>();
        foreach (var item in file.Array(file.Dict(pages[page])?.Get("Annots")) ?? [])
        {
            if (item is not PdfRef reference || file.Dict(item) is not { } dict)
                continue;
            var kind = file.Name(dict.Get("Subtype")) switch
            {
                "Highlight" => NoteKind.Highlight,
                "Underline" or "Squiggly" => NoteKind.Underline,
                "StrikeOut" => NoteKind.StrikeOut,
                "Ink" => NoteKind.Ink,
                "FreeText" => NoteKind.Text,
                "Text" => NoteKind.Note,
                "Square" => NoteKind.Rectangle,
                "Circle" => NoteKind.Oval,
                "Line" => file.Array(dict.Get("LE")) is { } ends && ends.Any(end => file.Name(end) is { } name && name != "None") ? NoteKind.Arrow : NoteKind.Line,
                "Stamp" => NoteKind.Picture,
                "Link" or "Widget" or "Popup" or "Movie" or "Screen" or "Sound" or "3D" or "RichMedia" or null => (NoteKind?)null,
                _ => NoteKind.Other
            };
            if (kind is not { } found || ((long)file.Number(dict.Get("F")) & 2) != 0)
                continue;
            var color = file.Array(dict.Get("C"));
            byte Part(int i) => (byte)Math.Clamp(Math.Round(255 * PdfValues.Number(file.Resolve(color![color.Count == 3 ? i : 0]))), 0, 255);
            var (ink, size) = found == NoteKind.Text ? LookOfText(file, dict)
                : (color is { Count: 1 or 3 } ? new Ink(Part(0), Part(1), Part(2)) : default, file.Number(dict.Get("OddSize"), file.Number(file.Dict(dict.Get("BS"))?.Get("W"), 1)));
            notes.Add(new Note(reference, page, found, shape.ToView(Fields.Rect(file.Array(dict.Get("Rect")))), file.Text(dict.Get("Contents")) ?? "", file.Text(dict.Get("T")) ?? "",
                ink, size, dict.ContainsKey("OddSize"), ReadDate(file.Text(dict.Get("M"))),
                found is NoteKind.Highlight or NoteKind.Underline or NoteKind.StrikeOut ? Quads(file.Array(dict.Get("QuadPoints")), shape) : [])
            {
                Look = found == NoteKind.Text ? LookOf(key => file.Resolve(dict.Get(key))) : default,
                Ends = found is NoteKind.Line or NoteKind.Arrow && file.Array(dict.Get("L")) is { Count: 4 } line ? (shape.ToView(new PointD(file.Number(line[0]), file.Number(line[1]))), shape.ToView(new PointD(file.Number(line[2]), file.Number(line[3])))) : null,
                IsFilled = found is NoteKind.Rectangle or NoteKind.Oval && file.Array(dict.Get("IC")) is { Count: > 0 }
            });
        }

        return notes;
    }

    private static TextLook LookOf(Func<string, object?> get) => new(
        Enum.TryParse((get("OddFont") as PdfName)?.Value, out LetterKind kind) ? kind : LetterKind.Plain, get("OddBold") is true, (TextSide)Math.Clamp((int)PdfValues.Number(get("Q")), 0, 2));

    /// <summary>For text the color of the note is what is behind it. How the letters look is written somewhere else.</summary>
    private static (Ink Color, double Size) LookOfText(PdfFile file, PdfDict note)
    {
        var (_, said, fill) = Fields.LookOf(file.Text(note.Get("DA")) ?? "");
        double size = file.Number(note.Get("OddSize"), said > 0 ? said : 12);
        // Someone may have made it larger with the mouse.
        if (note.ContainsKey("OddSize") && file.Resolve(file.Dict(note.Get("AP"))?.Get("N")) is PdfStream look)
        {
            RectD now = Fields.Rect(file.Array(note.Get("Rect"))), drawn = Fields.Rect(file.Array(look.Dict.Get("BBox")));
            double scale = drawn.Width * drawn.Height > 0 ? Math.Sqrt(now.Width * now.Height / (drawn.Width * drawn.Height)) : 1;
            if (Math.Abs(scale - 1) > 0.02)
                size = Math.Round(size * scale, 1);
        }

        return (InkOf(fill), Math.Clamp(size, 1, 1000));
    }

    /// <summary>A color as it is written in a file: "1 0 0 rg", "0.5 g", or "0 0 0 1 k".</summary>
    private static Ink InkOf(string fill)
    {
        var parts = fill.Split(' ');
        double At(int i) => double.TryParse(parts[i], CultureInfo.InvariantCulture, out double value) ? Math.Clamp(value, 0, 1) : 0;
        static byte Byte(double value) => (byte)Math.Round(value * 255);
        return parts.Length switch
        {
            2 => new Ink(Byte(At(0)), Byte(At(0)), Byte(At(0))),
            4 => new Ink(Byte(At(0)), Byte(At(1)), Byte(At(2))),
            5 => new Ink(Byte((1 - At(0)) * (1 - At(3))), Byte((1 - At(1)) * (1 - At(3))), Byte((1 - At(2)) * (1 - At(3)))),
            _ => default
        };
    }

    private static List<RectD> Quads(PdfArray? points, PageShape shape)
    {
        var lines = new List<RectD>();
        for (int i = 0; points is not null && i + 7 < points.Count; i += 8)
        {
            var corners = Enumerable.Range(0, 4).Select(k => shape.ToView(new PointD(PdfValues.Number(points[i + k * 2]), PdfValues.Number(points[i + k * 2 + 1])))).ToList();
            lines.Add(new RectD(corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X), corners.Max(c => c.Y)));
        }

        return lines;
    }

    internal static DateTimeOffset? ReadDate(string? text)
    {
        var digits = new string((text ?? "").Where(char.IsAsciiDigit).Take(14).ToArray());
        if (digits.Length < 8 || !DateTime.TryParseExact(digits.PadRight(14, '0'), "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return null;
        var zone = System.Text.RegularExpressions.Regex.Match(text!, @"([+-])(\d\d)'?(\d\d)?'?$");
        var offset = zone.Success ? new TimeSpan(int.Parse(zone.Groups[2].Value, CultureInfo.InvariantCulture), zone.Groups[3].Success ? int.Parse(zone.Groups[3].Value, CultureInfo.InvariantCulture) : 0, 0) * (zone.Groups[1].Value == "-" ? -1 : 1) : TimeSpan.Zero;
        return Math.Abs(offset.TotalHours) <= 14 ? new DateTimeOffset(time, offset) : null;
    }

    // Making

    private static PdfRef Add(PdfFile.Edit edit, PdfRef page, string subtype, RectD fileArea, Ink color, double size, string text, string author, PdfDict more, string look, PdfDict? resources = null, PdfArray? box = null, PdfArray? matrix = null)
    {
        var form = new PdfDict
        {
            ["Type"] = new PdfName("XObject"),
            ["Subtype"] = new PdfName("Form"),
            ["BBox"] = box ?? PdfArray.Numbers(fileArea.Left, fileArea.Top, fileArea.Right, fileArea.Bottom),
            ["Resources"] = resources ?? new PdfDict()
        };
        if (matrix is not null)
            form["Matrix"] = matrix;
        var now = DateTimeOffset.Now;
        var dict = new PdfDict
        {
            ["Type"] = new PdfName("Annot"),
            ["Subtype"] = new PdfName(subtype),
            ["Rect"] = PdfArray.Numbers(fileArea.Left, fileArea.Top, fileArea.Right, fileArea.Bottom),
            ["P"] = page,
            ["F"] = 4L, // also on paper
            ["C"] = color.Array,
            ["M"] = PdfString.Date(now),
            ["CreationDate"] = PdfString.Date(now),
            ["NM"] = PdfString.Text(Ours + "-" + Guid.NewGuid().ToString("N")),
            ["AP"] = new PdfDict { ["N"] = edit.Add(PdfStream.Packed(Encoding.Latin1.GetBytes(look), form)) },
            ["OddSize"] = size
        };
        if (text.Length > 0)
            dict["Contents"] = PdfString.Text(text);
        if (author.Length > 0)
            dict["T"] = PdfString.Text(author);
        foreach (var (key, value) in more)
            dict[key] = value;
        var made = edit.Add(dict);
        AddTo(edit, page, made);
        return made;
    }

    internal static void AddTo(PdfFile.Edit edit, PdfRef page, PdfRef note)
    {
        var owner = edit.ChangeDict(page);
        // A copy, because pages may share their list.
        owner["Annots"] = new PdfArray((edit.Array(owner.Get("Annots")) ?? []).Append(note));
    }

    /// <summary>Marks text.</summary>
    /// <param name="lines">One area for each line, on the page as it is shown.</param>
    public static PdfRef Mark(PdfFile.Edit edit, PdfRef page, PageShape shape, NoteKind kind, IReadOnlyList<RectD> lines, Ink color, string text = "", string author = "")
    {
        var points = new PdfArray();
        var look = new StringBuilder();
        look.Append(kind == NoteKind.Highlight ? $"/Multiply gs {color.Fill}\n" : $"{color.Stroke}\n");
        foreach (var line in lines)
        {
            // Upper left, upper right, lower left, lower right: not what the standard says, but what every reader expects.
            PointD a = shape.ToFile(new PointD(line.Left, line.Top)), b = shape.ToFile(new PointD(line.Right, line.Top)), c = shape.ToFile(new PointD(line.Left, line.Bottom)), d = shape.ToFile(new PointD(line.Right, line.Bottom));
            foreach (var corner in (PointD[])[a, b, c, d])
                points.AddRange([corner.X, corner.Y]);
            if (kind == NoteKind.Highlight)
                look.Append($"{N(a.X)} {N(a.Y)} m {N(b.X)} {N(b.Y)} l {N(d.X)} {N(d.Y)} l {N(c.X)} {N(c.Y)} l h f\n");
            else
            {
                double y = kind == NoteKind.Underline ? line.Bottom - line.Height * 0.12 : line.Top + line.Height * 0.55;
                PointD from = shape.ToFile(new PointD(line.Left, y)), to = shape.ToFile(new PointD(line.Right, y));
                look.Append($"{N(Math.Max(0.7, line.Height / 14))} w {N(from.X)} {N(from.Y)} m {N(to.X)} {N(to.Y)} l S\n");
            }
        }

        var area = shape.ToFile(lines.Aggregate((one, other) => one.Union(other)));
        var resources = new PdfDict { ["ExtGState"] = new PdfDict { ["Multiply"] = new PdfDict { ["BM"] = new PdfName("Multiply") } } };
        return Add(edit, page, kind switch { NoteKind.Highlight => "Highlight", NoteKind.Underline => "Underline", _ => "StrikeOut" }, area, color, 1, text, author, new PdfDict { ["QuadPoints"] = points }, look.ToString(), resources);
    }

    /// <summary>Lines drawn by hand.</summary>
    public static PdfRef Draw(PdfFile.Edit edit, PdfRef page, PageShape shape, IReadOnlyList<IReadOnlyList<PointD>> strokes, Ink color, double width, double strength = 1, string author = "")
    {
        var inFile = strokes.Where(stroke => stroke.Count > 0).Select(stroke => stroke.Select(shape.ToFile).ToList()).ToList();
        var look = $"/Look gs {color.Stroke} {N(width)} w 1 J 1 j\n" + string.Join('\n', inFile.Select(stroke => Shapes.Curve(stroke) + " S"));
        var all = inFile.SelectMany(stroke => stroke).ToList();
        var area = new RectD(all.Min(p => p.X), all.Min(p => p.Y), all.Max(p => p.X), all.Max(p => p.Y)).Grow(width);
        var list = new PdfArray(inFile.Select(stroke => (object?)new PdfArray(stroke.SelectMany(point => (object?[])[point.X, point.Y]))));
        return Add(edit, page, "Ink", area, color, width, "", author, new PdfDict { ["InkList"] = list, ["BS"] = new PdfDict { ["W"] = width }, ["CA"] = strength }, look, Strength(strength));
    }

    private static PdfDict Strength(double strength) => new()
    {
        ["ExtGState"] = new PdfDict { ["Look"] = new PdfDict { ["CA"] = strength, ["ca"] = strength, ["BM"] = new PdfName(strength < 1 ? "Multiply" : "Normal") } }
    };

    /// <summary>A rectangle, an oval, a line or an arrow, from one corner or end to the other.</summary>
    public static PdfRef Shape(PdfFile.Edit edit, PdfRef page, PageShape shape, NoteKind kind, PointD from, PointD to, Ink color, double width, string author = "", bool isFilled = false)
    {
        PointD a = shape.ToFile(from), b = shape.ToFile(to);
        var area = RectD.Around(a, b);
        string start = $"{color.Stroke} {color.Fill} {N(width)} w 1 J 1 j\n";
        var more = new PdfDict { ["BS"] = new PdfDict { ["W"] = width } };
        if (kind is NoteKind.Rectangle or NoteKind.Oval)
        {
            var outside = area.Grow(width / 2);
            string path = kind == NoteKind.Rectangle ? $"{N(area.Left)} {N(area.Top)} {N(area.Width)} {N(area.Height)} re" : Shapes.Oval(area.Left, area.Top, area.Width, area.Height);
            string name = kind == NoteKind.Rectangle ? "Square" : "Circle";
            if (!isFilled)
                return Add(edit, page, name, outside, color, width, "", author, more, start + path + " S");
            // Pale, so that what is below can still be read. Nobody should take it for a black-out.
            more["IC"] = color.Array;
            return Add(edit, page, name, outside, color, width, "", author, more, $"{start}/Look gs {path} f\n{path} S", new PdfDict { ["ExtGState"] = new PdfDict { ["Look"] = new PdfDict { ["ca"] = 0.25, ["CA"] = 1L } } });
        }

        more["L"] = PdfArray.Numbers(a.X, a.Y, b.X, b.Y);
        var look = new StringBuilder(start);
        double length = Math.Max(0.01, Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y))), head = 0;
        if (kind == NoteKind.Arrow)
        {
            more["LE"] = PdfArray.Of(new PdfName("None"), new PdfName("ClosedArrow"));
            more["IC"] = color.Array;
            head = Math.Min(length, width * 4 + 4);
            double ux = (b.X - a.X) / length, uy = (b.Y - a.Y) / length, half = head * 0.45;
            var foot = new PointD(b.X - ux * head, b.Y - uy * head);
            look.Append($"{N(b.X)} {N(b.Y)} m {N(foot.X - uy * half)} {N(foot.Y + ux * half)} l {N(foot.X + uy * half)} {N(foot.Y - ux * half)} l h B\n");
            look.Append($"{N(a.X)} {N(a.Y)} m {N(foot.X)} {N(foot.Y)} l S");
        }
        else
            look.Append($"{N(a.X)} {N(a.Y)} m {N(b.X)} {N(b.Y)} l S");
        return Add(edit, page, "Line", area.Grow(width + head / 2), color, width, "", author, more, look.ToString());
    }

    /// <summary>Where each letter of a text is that was put on a page, for text that is drawn as shapes.</summary>
    internal static PageText LettersOf(Note note)
    {
        if (!note.IsOurs || Fields.Shaper is not { } shaper)
            return PdfView.Whole(note.Text, note.Area);
        var lines = Fields.Wrap(note.Text.Replace("\r", ""), Math.Max(note.Size, note.Area.Width - 4), note.Size, (piece, at) => shaper.Measure(piece, at, note.Look));
        double line = shaper.LineOf(note.Look).Line * note.Size;
        // On a page that was turned since then, it goes the other way.
        if (Math.Abs(lines.Count * line + 4 - note.Area.Height) > 0.3 * line)
            return PdfView.Whole(note.Text, note.Area);
        var text = new StringBuilder();
        var areas = new List<RectD>();
        foreach (var (i, piece) in lines.Index())
        {
            if (i > 0)
            {
                text.Append("\r\n");
                areas.AddRange([default, default]);
            }

            double free = note.Area.Width - 4 - shaper.Measure(piece, note.Size, note.Look), top = note.Area.Top + 2 + i * line;
            bool isBack = IsRightToLeft(piece);
            double left = note.Area.Left + 2 + (note.Look.Side == TextSide.Middle ? free / 2 : note.Look.Side == TextSide.Right || isBack ? free : 0);
            text.Append(piece);
            for (int at = 0; at < piece.Length; at++)
            {
                double from = isBack ? 0 : shaper.Measure(piece[..at], note.Size, note.Look), to = shaper.Measure(isBack ? piece : piece[..(at + 1)], note.Size, note.Look);
                areas.Add(new RectD(left + from, top, left + to, top + line));
            }
        }

        return new PageText(text.ToString(), [.. areas]);
    }

    /// <summary>Text on the page, upright as the page is shown.</summary>
    /// <param name="place">Its upper left corner and how wide it may be. The height follows from the text.</param>
    public static PdfRef Write(PdfFile.Edit edit, PdfRef page, PageShape shape, RectD place, string text, Ink color, double size, string author = "", TextLook look = default)
    {
        bool simple = Fields.Shaper is null;
        double Measure(string piece, double at) => Fields.Shaper?.Measure(piece, at, look) ?? StandardFont.Width(piece, look) * at;
        const double margin = 2;
        var (above, lineHeight) = Fields.Shaper?.LineOf(look) ?? (1.0, 1.3);
        var lines = Fields.Wrap(text.Replace("\r", ""), Math.Max(size, place.Width - margin * 2), size, Measure);
        double width = place.Width, height = lines.Count * size * lineHeight + margin * 2;
        var drawing = new StringBuilder(color.Fill + "\n");
        var resources = new PdfDict();
        if (simple)
            resources["Font"] = new PdfDict { ["Helv"] = StandardFont.Font(look) };
        for (int i = 0; i < lines.Count; i++)
        {
            double y = height - margin - size * (i * lineHeight + above);
            double free = width - margin * 2 - Measure(lines[i], size);
            double x = margin + (look.Side == TextSide.Middle ? free / 2 : look.Side == TextSide.Right || IsRightToLeft(lines[i]) ? free : 0);
            if (lines[i].Length == 0)
                continue;
            if (simple)
                drawing.Append(CultureInfo.InvariantCulture, $"BT /Helv {N(size)} Tf {N(x)} {N(y)} Td {Fields.Literal(StandardFont.Encode(lines[i]))} Tj ET\n");
            else if (Fields.Shaper!.Outline(lines[i], size, look) is { } path)
                drawing.Append(CultureInfo.InvariantCulture, $"q 1 0 0 1 {N(x)} {N(y)} cm {path} f Q\n");
        }

        var area = shape.ToFile(new RectD(place.Left, place.Top, place.Left + width, place.Top + height));
        var more = new PdfDict
        {
            ["DA"] = PdfString.Text($"/Helv {N(size)} Tf {color.Fill}"),
            ["IT"] = new PdfName("FreeTextTypeWriter"),
            ["Border"] = PdfArray.Of(0L, 0L, 0L)
        };
        if (look.Kind != LetterKind.Plain)
            more["OddFont"] = new PdfName(look.Kind.ToString());
        if (look.IsBold)
            more["OddBold"] = true;
        if (look.Side != TextSide.Left)
            more["Q"] = (long)look.Side;
        var made = Add(edit, page, "FreeText", area, color, size, text, author, more, drawing.ToString(), resources, PdfArray.Numbers(0, 0, width, height), Upright(shape, width, height));
        // For this kind the color is what is behind the text.
        var dict = edit.ChangeDict(made);
        dict["OddColor"] = color.Array;
        dict.Remove("C");
        return made;
    }

    internal static bool IsRightToLeft(string text)
    {
        foreach (char c in text)
        {
            if (c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFDFF' or >= '\uFE70' and <= '\uFEFE')
                return true;
            if (char.IsLetter(c))
                return false;
        }

        return false;
    }

    private static PdfArray? Upright(PageShape shape, double width, double height) => shape.Rotation == 0 ? null : Fields.Turned(shape.Rotation, width, height);

    /// <summary>A note that opens: a small sign on the page, and the text beside it.</summary>
    public static PdfRef Comment(PdfFile.Edit edit, PdfRef page, PageShape shape, PointD at, string text, Ink color, string author = "")
    {
        const double size = 20;
        var area = shape.ToFile(new RectD(at.X, at.Y, at.X + size, at.Y + size));
        string look = $"{color.Fill} 0 0 0 RG 0.8 w 1 j\n2 6 m 2 18 l 18 18 l 18 6 l 10 6 l 6 2 l 6 6 l h B\n5 14.5 m 15 14.5 l S 5 11.8 m 15 11.8 l S 5 9.1 m 11 9.1 l S";
        return Add(edit, page, "Text", area, color, 1, text, author, new PdfDict { ["Name"] = new PdfName("Comment"), ["Open"] = false }, look, null, PdfArray.Numbers(0, 0, size, size), Upright(shape, size, size));
    }

    /// <summary>A signature or another picture.</summary>
    /// <param name="picture">What <see cref="Pictures"/> made of it, or a drawing.</param>
    public static PdfRef Stamp(PdfFile.Edit edit, PdfRef page, PageShape shape, RectD place, PdfRef picture, string name, string author = "")
    {
        var area = shape.ToFile(place);
        double width = place.Width, height = place.Height;
        return Add(edit, page, "Stamp", area, default, 1, "", author, new PdfDict { ["Subj"] = PdfString.Text(name) }, $"q {N(width)} 0 0 {N(height)} 0 0 cm /Picture Do Q",
            new PdfDict { ["XObject"] = new PdfDict { ["Picture"] = picture } }, PdfArray.Numbers(0, 0, width, height), Upright(shape, width, height));
    }

    /// <summary>Another picture in the place of this one, as large as fits, and not stretched.</summary>
    /// <param name="ratio">How high it is for a width of 1.</param>
    public static PdfRef ReplacePicture(PdfFile.Edit edit, PdfRef page, PageShape shape, Note note, PdfRef picture, double ratio)
    {
        double width = Math.Min(note.Area.Width, note.Area.Height / ratio), height = width * ratio;
        var (x, y) = (note.Area.Middle.X, note.Area.Middle.Y);
        string name = edit.Text(edit.Dict(note.Reference)?.Get("Subj")) ?? "";
        Delete(edit, page, note.Reference);
        return Stamp(edit, page, shape, new RectD(x - width / 2, y - height / 2, x + width / 2, y + height / 2), picture, name, note.Author);
    }

    /// <summary>A signature drawn by hand, as lines and not as a picture, so it is sharp at every size.</summary>
    /// <param name="strokes">In a space from 0,0 to 1,1 where down is larger.</param>
    /// <param name="width">Of the pen, for a height of 1.</param>
    public static PdfRef StampDrawing(PdfFile.Edit edit, PdfRef page, PageShape shape, RectD place, IReadOnlyList<IReadOnlyList<PointD>> strokes, Ink color, double width, string name, string author = "")
    {
        double w = place.Width, h = place.Height;
        var look = $"{color.Stroke} {N(width * h)} w 1 J 1 j\n" + string.Join('\n', strokes.Where(stroke => stroke.Count > 0).Select(stroke => Shapes.Curve([.. stroke.Select(point => new PointD(point.X * w, (1 - point.Y) * h))]) + " S"));
        return Add(edit, page, "Stamp", shape.ToFile(place), color, 1, "", author, new PdfDict { ["Subj"] = PdfString.Text(name) }, look, null, PdfArray.Numbers(0, 0, w, h), Upright(shape, w, h));
    }

    /// <summary>The same for letters, as in a typed signature.</summary>
    /// <param name="path">In the words of PDF, in a space that is <paramref name="pathWidth"/> wide and <paramref name="pathHeight"/> tall.</param>
    public static PdfRef StampPath(PdfFile.Edit edit, PdfRef page, PageShape shape, RectD place, string path, double pathWidth, double pathHeight, Ink color, string name, string author = "")
    {
        var look = $"{color.Fill}\n{path} f";
        return Add(edit, page, "Stamp", shape.ToFile(place), color, 1, "", author, new PdfDict { ["Subj"] = PdfString.Text(name) }, look, null, PdfArray.Numbers(0, 0, pathWidth, pathHeight), Upright(shape, pathWidth, pathHeight));
    }

    private const string StampFont = "Helvetica-Bold";

    private static double StampWidth(string line, double size) => StandardFont.CanWrite(line) ? line.Sum(letter => Viewing.PdfView.StandardWidth(StampFont, letter)) * size : Fields.Shaper?.Measure(line, size) ?? 0;

    /// <summary>How large <see cref="StampWords"/> makes it.</summary>
    public static (double Width, double Height) StampSize(string text, string below, double size) =>
        (Math.Max(StampWidth(text, size), StampWidth(below, size * 0.42)) + size * 1.1, size * (below.Length > 0 ? 2.15 : 1.5));

    /// <summary>A word in a frame, as a rubber stamp leaves it, such as "Paid".</summary>
    /// <param name="below">A second line in small letters, such as a date and a name.</param>
    /// <param name="size">Of the letters of the first line, in points.</param>
    public static PdfRef StampWords(PdfFile.Edit edit, PdfRef page, PageShape shape, PointD middle, string text, string below, Ink color, double size = 26, string author = "")
    {
        double small = size * 0.42, line = size / 11;
        var (width, height) = StampSize(text, below, size);
        var look = new StringBuilder($"{color.Stroke} {color.Fill} {N(line)} w\n{Shapes.Rounded(line, line, width - line * 2, height - line * 2, size * 0.22)} S\n");
        void Say(string what, double at, double y)
        {
            double x = (width - StampWidth(what, at)) / 2;
            if (StandardFont.CanWrite(what))
                look.Append(CultureInfo.InvariantCulture, $"BT /Bold {N(at)} Tf {N(x)} {N(y)} Td {Fields.Literal(StandardFont.Encode(what))} Tj ET\n");
            else if (Fields.Shaper?.Outline(what, at) is { } path)
                look.Append(CultureInfo.InvariantCulture, $"q 1 0 0 1 {N(x)} {N(y)} cm {path} f Q\n");
        }

        Say(text, size, below.Length > 0 ? height - size * 1.1 : (height - size * 0.72) / 2);
        if (below.Length > 0)
            Say(below, small, size * 0.4);
        var place = new RectD(middle.X - width / 2, middle.Y - height / 2, middle.X + width / 2, middle.Y + height / 2);
        double x = Math.Clamp(place.Left, 0, Math.Max(0, shape.Width - width)) - place.Left, y = Math.Clamp(place.Top, 0, Math.Max(0, shape.Height - height)) - place.Top;
        place = new RectD(place.Left + x, place.Top + y, place.Right + x, place.Bottom + y);
        var fonts = new PdfDict { ["Font"] = new PdfDict { ["Bold"] = new PdfDict { ["Type"] = new PdfName("Font"), ["Subtype"] = new PdfName("Type1"), ["BaseFont"] = new PdfName(StampFont), ["Encoding"] = new PdfName("WinAnsiEncoding") } } };
        return Add(edit, page, "Stamp", shape.ToFile(place), color, 1, below.Length > 0 ? text + "\n" + below : text, author, new PdfDict { ["Subj"] = PdfString.Text(text) }, look.ToString(), fonts, PdfArray.Numbers(0, 0, width, height), Upright(shape, width, height));
    }

    // Changing

    public static void Delete(PdfFile.Edit edit, PdfRef page, PdfRef note)
    {
        var owner = edit.ChangeDict(page);
        var popup = edit.Dict(note)?.Get("Popup") as PdfRef?;
        // With what belongs to it: its window, and the answers to it.
        owner["Annots"] = new PdfArray((edit.Array(owner.Get("Annots")) ?? []).Where(item =>
            item is not PdfRef reference || reference != note && reference != popup && !(edit.Dict(reference)?.Get("IRT") is PdfRef about && about == note) && !(edit.Dict(reference)?.Get("Parent") is PdfRef parent && parent == note)));
        edit.Set(note, null);
    }

    public static void SetText(PdfFile.Edit edit, PdfRef note, string text)
    {
        var dict = edit.ChangeDict(note);
        dict["Contents"] = PdfString.Text(text);
        dict.Remove("RC");
        dict["M"] = PdfString.Date(DateTimeOffset.Now);
    }

    /// <summary>
    /// Text on a page with other words, another color or size. It stays the same note, with its answers and its author, and
    /// gets a new picture: every reader shows that and not the words that are written beside it.
    /// </summary>
    /// <param name="area">Its upper left corner and how wide it may be.</param>
    public static void Rewrite(PdfFile.Edit edit, PdfRef page, PageShape shape, PdfRef note, RectD area, string text, Ink color, double size, TextLook? look = null)
    {
        var before = edit.Dict(note)!;
        double width = PdfValues.Number(edit.Get(edit.Dict(before.Get("BS"))?.Get("W")), 1);
        string? behind = before.ContainsKey("OddSize") ? null : Fields.ColorOf(edit.Array(before.Get("C")), false);
        bool hasLine = !before.ContainsKey("OddSize") && before.ContainsKey("BS") && width > 0;
        // Some programs draw a line from the text to what it is about. It becomes a note of its own.
        var line = (edit.Array(before.Get("CL")) ?? []).Select(value => PdfValues.Number(edit.Get(value))).Chunk(2).Where(pair => pair.Length == 2).Select(pair => shape.ToView(new PointD(pair[0], pair[1]))).ToList();
        if (line.Count > 1 && shape.Rotation == 0 && edit.Array(before.Get("RD")) is { Count: 4 } inside)
        {
            double Side(int i) => PdfValues.Number(edit.Get(inside[i]));
            area = new RectD(area.Left + Side(0), area.Top + Side(3), Math.Max(area.Left + Side(0) + size * 2, area.Right - Side(2)), area.Bottom);
        }

        var made = Write(edit, page, shape, area, text, color, size, look: look ?? LookOf(key => edit.Get(before.Get(key))));
        var drawn = edit.Dict(made)!;
        if ((behind is not null || hasLine) && edit.Get(edit.Dict(drawn.Get("AP"))!.Get("N")) is PdfStream words)
        {
            var box = Fields.Rect(edit.Array(words.Dict.Get("BBox")));
            if (!hasLine)
                width = 0;
            var about = new PdfDict(words.Dict);
            about.Remove("Filter");
            string paint = (behind is not null, hasLine) switch { (true, true) => "B", (true, false) => "f", _ => "S" };
            var all = Encoding.Latin1.GetBytes($"q {behind} {color.Stroke} {N(width)} w {N(width / 2)} {N(width / 2)} {N(box.Width - width)} {N(box.Height - width)} re {paint} Q\n");
            edit.ChangeDict(made)["AP"] = new PdfDict { ["N"] = edit.Add(PdfStream.Packed([.. all, .. edit.Unpack(words)], about)) };
            drawn = edit.Dict(made)!;
        }

        for (int i = 1; i < line.Count; i++)
            Shape(edit, page, shape, i == 1 ? NoteKind.Arrow : NoteKind.Line, line[i], line[i - 1], color, Math.Max(width, 1));
        var dict = edit.ChangeDict(note);
        foreach (string key in (string[])["AP", "Rect", "DA"])
            dict[key] = drawn.Get(key);
        if (behind is null && !hasLine)
            foreach (string key in (string[])["OddSize", "OddColor", "IT", "Border"])
                dict[key] = drawn.Get(key);
        foreach (string key in (string[])["OddFont", "OddBold", "Q"])
            if (drawn.ContainsKey(key))
                dict[key] = drawn.Get(key);
            else
                dict.Remove(key);
        foreach (string key in (string[])["RC", "DS", "CL", "RD", "LE"])
            dict.Remove(key);
        dict["Contents"] = PdfString.Text(text);
        dict["M"] = PdfString.Date(DateTimeOffset.Now);
        Delete(edit, page, made);
    }

    /// <summary>Gives a note another color. Pictures and signatures keep theirs.</summary>
    /// <returns>False when nobody knows how to draw this one again.</returns>
    public static bool Recolor(PdfFile.Edit edit, PdfRef page, PageShape shape, Note note, Ink color)
    {
        if (!HasColor(note))
            return false;
        if (note.Kind == NoteKind.Text && !note.IsOurs)
        {
            Rewrite(edit, page, shape, note.Reference, note.Area, note.Text, color, note.Size);
            return true;
        }

        var dict = edit.ChangeDict(note.Reference);
        var before = (Color: dict.Get("C"), Look: dict.Get("AP"));
        if (note.Kind == NoteKind.Text)
        {
            var (_, size, _) = Fields.LookOf(edit.Text(dict.Get("DA")) ?? "");
            dict["DA"] = PdfString.Text($"/Helv {N(size)} Tf {color.Fill}");
            dict["OddColor"] = color.Array;
        }
        else
        {
            dict["C"] = color.Array;
            if (note.IsOurs && dict.ContainsKey("IC"))
                dict["IC"] = color.Array;
        }

        dict["M"] = PdfString.Date(DateTimeOffset.Now);
        // One of ours names its color in the drawing, and everything else about it stays as it is.
        if (note.IsOurs && edit.Get(edit.Dict(before.Look)?.Get("N")) is PdfStream look)
        {
            string old = Encoding.Latin1.GetString(edit.Unpack(look)), now = old.Replace(note.Color.Fill, color.Fill).Replace(note.Color.Stroke, color.Stroke);
            if (now != old || note.Color == color || note.Kind == NoteKind.Text)
            {
                var about = new PdfDict(look.Dict);
                about.Remove("Filter");
                dict["AP"] = new PdfDict { ["N"] = edit.Add(PdfStream.Packed(Encoding.Latin1.GetBytes(now), about)) };
                return true;
            }
        }

        var owner = edit.ChangeDict(page);
        var there = owner.Get("Annots");
        bool isDrawn = Draw(edit, page, note.Reference);
        // What was drawn for its picture only does not stay on the page.
        foreach (var extra in (edit.Array(edit.Dict(page)!.Get("Annots")) ?? []).OfType<PdfRef>().Except((edit.Array(there) ?? []).OfType<PdfRef>()).ToList())
            edit.Set(extra, null);
        edit.ChangeDict(page)["Annots"] = there;
        if (!isDrawn)
            edit.ChangeDict(note.Reference)["C"] = before.Color;
        return isDrawn;
    }

    /// <summary>Whether the lines of this one can be thicker or thinner.</summary>
    public static bool HasThickness(Note note) => note.IsOurs && note.Kind is NoteKind.Ink or NoteKind.Rectangle or NoteKind.Oval or NoteKind.Line or NoteKind.Arrow;

    /// <summary>Draws a shape again, larger or with other lines. Its lines never get thicker only because it gets larger.</summary>
    /// <param name="area">Its new place, with the lines that it has now.</param>
    /// <returns>False when nobody knows how to draw this one again.</returns>
    public static bool Reshape(PdfFile.Edit edit, PdfRef page, PageShape shape, Note note, RectD area, double thickness, bool? isFilled = null)
    {
        if (!HasThickness(note))
            return false;
        if (area != note.Area)
            Place(edit, note.Reference, shape, area);
        var dict = edit.ChangeDict(note.Reference);
        PointD At(PdfArray points, int i) => shape.ToView(new PointD(PdfValues.Number(edit.Get(points[i])), PdfValues.Number(edit.Get(points[i + 1]))));
        PdfRef made;
        if (note.Kind is NoteKind.Rectangle or NoteKind.Oval)
        {
            double half = Math.Min(note.Size / 2, Math.Min(area.Width, area.Height) / 2);
            made = Shape(edit, page, shape, note.Kind, new PointD(area.Left + half, area.Top + half), new PointD(area.Right - half, area.Bottom - half), note.Color, thickness, isFilled: isFilled ?? note.IsFilled);
            if (isFilled ?? note.IsFilled)
                dict["IC"] = note.Color.Array;
            else
                dict.Remove("IC");
        }
        else if (note.Kind == NoteKind.Ink)
        {
            var strokes = (edit.Array(dict.Get("InkList")) ?? []).Select(stroke => edit.Array(stroke) ?? []).Select(points => (IReadOnlyList<PointD>)[.. Enumerable.Range(0, points.Count / 2).Select(i => At(points, i * 2))]).Where(points => points.Count > 0).ToList();
            if (strokes.Count == 0)
                return false;
            made = Draw(edit, page, shape, strokes, note.Color, thickness, PdfValues.Number(edit.Get(dict.Get("CA")), 1));
        }
        else if (edit.Array(dict.Get("L")) is { Count: 4 } ends)
            made = Shape(edit, page, shape, note.Kind, At(ends, 0), At(ends, 2), note.Color, thickness);
        else
            return false;
        Adopt(edit, page, note.Reference, made, "AP", "Rect", "BS", "OddSize");
        return true;
    }

    /// <summary>Lets a line or an arrow go from another place to another one.</summary>
    public static void Aim(PdfFile.Edit edit, PdfRef page, PageShape shape, Note note, PointD from, PointD to) =>
        Adopt(edit, page, note.Reference, Shape(edit, page, shape, note.Kind, from, to, note.Color, note.Size), "AP", "Rect", "L", "BS", "OddSize");

    /// <summary>The note stays the one that it is, and only looks like the other one, which goes.</summary>
    private static void Adopt(PdfFile.Edit edit, PdfRef page, PdfRef note, PdfRef made, params string[] keys)
    {
        var drawn = edit.Dict(made)!;
        var dict = edit.ChangeDict(note);
        foreach (string key in keys)
            dict[key] = drawn.Get(key);
        dict["M"] = PdfString.Date(DateTimeOffset.Now);
        Delete(edit, page, made);
    }

    /// <summary>Writes a text again with larger or smaller letters, and with the same lines.</summary>
    /// <param name="at">Its upper left corner.</param>
    public static void SetSize(PdfFile.Edit edit, PdfRef page, PageShape shape, Note note, PointD at, double size)
    {
        double before = note.Size > 0 ? note.Size : 12, width = Math.Max(1, note.Area.Width - 4) * size / before + 4.5;
        // When it would go over the edge of the page, its lines break sooner.
        width = Math.Min(width, Math.Max(size * 3, shape.Width - at.X - 4));
        Rewrite(edit, page, shape, note.Reference, new RectD(at.X, at.Y, at.X + width, at.Y), note.Text, note.Color, size);
    }

    /// <summary>Writes a text again in another font, or with its lines at another side.</summary>
    public static void SetLook(PdfFile.Edit edit, PdfRef page, PageShape shape, Note note, TextLook look)
    {
        double size = note.Size > 0 ? note.Size : 12;
        double Widest(TextLook of) => note.Text.Split('\n').Max(line => Fields.Shaper?.Measure(line, size, of) ?? StandardFont.Width(line, of) * size) + 4.5;
        // Lines that break because of its width still do. Otherwise it is as wide as its words.
        double width = Widest(note.Look) > note.Area.Width + 1 ? note.Area.Width : Math.Min(Widest(look), Math.Max(size * 3, shape.Width - note.Area.Left - 4));
        Rewrite(edit, page, shape, note.Reference, note.Area with { Right = note.Area.Left + width }, note.Text, note.Color, size, look);
    }

    /// <summary>Whether its color can be changed.</summary>
    public static bool HasColor(Note note) => note.Kind is NoteKind.Highlight or NoteKind.Underline or NoteKind.StrikeOut or NoteKind.Ink or NoteKind.Text or NoteKind.Rectangle or NoteKind.Oval or NoteKind.Line or NoteKind.Arrow
        || note.Kind == NoteKind.Note && note.IsOurs;

    /// <summary>Moves it, and makes it as large as this area. Its picture goes along, which is what the standard says.</summary>
    public static void Place(PdfFile.Edit edit, PdfRef note, PageShape shape, RectD area)
    {
        var dict = edit.ChangeDict(note);
        RectD before = Fields.Rect(edit.Array(dict.Get("Rect"))), after = shape.ToFile(area);
        double scaleX = before.Width > 0 ? after.Width / before.Width : 1, scaleY = before.Height > 0 ? after.Height / before.Height : 1;
        object? Move(object? value, bool isX) => PdfValues.TryNumber(edit.Get(value), out double number)
            ? isX ? after.Left + (number - before.Left) * scaleX : after.Top + (number - before.Top) * scaleY
            : value;
        PdfArray MoveAll(PdfArray points) => new(points.Select((value, i) => edit.Get(value) is PdfArray inner ? MoveAll(inner) : Move(value, i % 2 == 0)));
        dict["Rect"] = PdfArray.Numbers(after.Left, after.Top, after.Right, after.Bottom);
        foreach (var key in (string[])["QuadPoints", "InkList", "L", "Vertices", "CL"])
            if (edit.Array(dict.Get(key)) is { } points)
                dict[key] = MoveAll(points);
        dict["M"] = PdfString.Date(DateTimeOffset.Now);
    }

    /// <summary>
    /// Makes everything that was put on a page a part of it, so that nobody can take it off again by accident.
    /// </summary>
    /// <param name="which">Only these, or everything but links when it is null. What would lose something stays as it is:
    /// notes whose text only shows when they are opened, attached files, and what nobody knows how to draw.</param>
    /// <param name="isAll">Also what would lose something. For looking at the page only.</param>
    public static void Flatten(PdfFile.Edit edit, PdfRef page, IReadOnlySet<PdfRef>? which = null, bool isAll = false)
    {
        var owner = edit.ChangeDict(page);
        var left = new PdfArray();
        var kept = new HashSet<int>();
        var look = new StringBuilder();
        var pictures = new PdfDict();
        var all = edit.Array(owner.Get("Annots")) ?? [];
        bool needsPictures = Fields.NeedsPictures(edit);
        bool HasWords(PdfDict note) => edit.Text(note.Get("Contents")) is { Length: > 0 } || edit.Text(note.Get("RC")) is { Length: > 0 };
        // An answer needs what it is about.
        var answered = all.Select(edit.Dict).Where(note => note is not null && HasWords(note)).Select(note => note!.Get("IRT")).OfType<PdfRef>().Select(note => note.Number).ToHashSet();
        foreach (var item in all)
        {
            if (item is not PdfRef reference || edit.Dict(item) is not { } dict || dict.IsName("Subtype", "Link") || dict.IsName("Subtype", "Popup") || which?.Contains(reference) == false)
            {
                left.Add(item);
                continue;
            }

            long flags = (long)PdfValues.Number(edit.Get(dict.Get("F")));
            var normal = edit.Dict(dict.Get("AP"))?.Get("N");
            if (edit.Get(normal) is PdfDict states)
                normal = states.Get((edit.Get(dict.Get("AS")) as PdfName)?.Value ?? "Off");
            // Nobody sees these, so nothing of them can become a part of the page.
            if ((flags & 2) != 0 || (flags & 32) != 0)
            {
                bool isField = dict.IsName("Subtype", "Widget");
                if (!isAll && (!isField || Fields.HasValue(edit, dict)))
                    left.Add(item);
                if (!isAll && isField && Fields.HasValue(edit, dict))
                    kept.Add(reference.Number);
                continue;
            }

            // Words that only show when somebody opens the note would be lost.
            bool hasMore = !isAll && !dict.IsName("Subtype", "Widget") && !dict.IsName("Subtype", "FreeText") && (HasWords(dict) || answered.Contains(reference.Number));
            if (hasMore || !(edit.Get(dict.Get("Subtype")) is PdfName { Value: "Widget" or "Stamp" or "FreeText" or "Highlight" or "Underline" or "Squiggly" or "StrikeOut" or "Ink" or "Square" or "Circle" or "Line" or "Polygon" or "PolyLine" or "Caret" or "Text" or "Watermark" or "Redact" }))
            {
                left.Add(item);
                if (dict.IsName("Subtype", "Widget"))
                    kept.Add(reference.Number);
                continue;
            }

            // Many programs leave the drawing to whoever opens the file.
            if ((edit.Get(normal) is not PdfStream || needsPictures && dict.IsName("Subtype", "Widget")) && (dict.IsName("Subtype", "Widget") ? Fields.Draw(edit, reference) : Draw(edit, page, reference)))
            {
                dict = edit.Dict(item)!;
                normal = edit.Dict(dict.Get("AP"))?.Get("N");
                if (edit.Get(normal) is PdfDict drawn)
                    normal = drawn.Get((edit.Get(dict.Get("AS")) as PdfName)?.Value ?? "Off");
            }

            if (edit.Get(normal) is not PdfStream form)
            {
                // A field without a picture has nothing to show. Everything else stays.
                if (!dict.IsName("Subtype", "Widget"))
                    left.Add(item);
                continue;
            }

            var picture = normal is PdfRef known ? known : edit.Add(form);
            if (!form.Dict.IsName("Subtype", "Form"))
                edit.ChangeDict(picture)["Subtype"] = new PdfName("Form");
            string name = "Odd" + picture.Number.ToString(CultureInfo.InvariantCulture);
            pictures[name] = picture;
            look.Append(CultureInfo.InvariantCulture, $"q {Placement(edit.Get, dict, form.Dict)} cm /{name} Do Q\n");
        }

        // The window of a note that is a part of the page now.
        left.RemoveAll(item => edit.Dict(item) is { } window && window.IsName("Subtype", "Popup") && window.Get("Parent") is PdfRef parent && all.Contains(parent) && !left.Contains(parent));
        // First the form, which finds its places by what is still on the page.
        if (which is null)
            Fields.Forget(edit, new HashSet<int> { page.Number }, kept);
        if (left.Count == 0)
            owner.Remove("Annots");
        else
            owner["Annots"] = left;
        if (pictures.Count > 0)
            PageContent.Append(edit, page, look.ToString(), "XObject", pictures);
    }

    /// <summary>Draws a note that came without a picture of itself, as this app would have made it.</summary>
    private static bool Draw(PdfFile.Edit edit, PdfRef page, PdfRef reference)
    {
        var dict = edit.Dict(reference)!;
        // A page whose view is the file itself, only upside down.
        var shape = new PageShape(0, 0, 0, 0, 0);
        double[] Values(object? list) => [.. (edit.Array(list) ?? []).Select(value => PdfValues.Number(edit.Get(value)))];
        List<PointD> Points(object? list)
        {
            var values = Values(list);
            return [.. Enumerable.Range(0, values.Length / 2).Select(i => new PointD(values[i * 2], -values[i * 2 + 1]))];
        }

        Ink ColorOf(string key, Ink otherwise)
        {
            var c = Values(dict.Get(key));
            byte Part(double value) => (byte)Math.Clamp(Math.Round(value * 255), 0, 255);
            return c.Length switch
            {
                1 => new Ink(Part(c[0]), Part(c[0]), Part(c[0])),
                3 => new Ink(Part(c[0]), Part(c[1]), Part(c[2])),
                4 => new Ink(Part((1 - c[0]) * (1 - c[3])), Part((1 - c[1]) * (1 - c[3])), Part((1 - c[2]) * (1 - c[3]))),
                _ => otherwise
            };
        }

        void Redraw(PdfRef note, string look)
        {
            var before = (PdfStream)edit.Get(edit.Dict(edit.Dict(note)!.Get("AP"))!.Get("N"))!;
            var about = new PdfDict(before.Dict);
            about.Remove("Filter");
            edit.ChangeDict(note)["AP"] = new PdfDict { ["N"] = edit.Add(PdfStream.Packed(Encoding.Latin1.GetBytes(look), about)) };
        }

        var color = ColorOf("C", default);
        double width = PdfValues.Number(edit.Get(edit.Dict(dict.Get("BS"))?.Get("W")), Values(dict.Get("Border")) is [_, _, var line, ..] ? line : 1);
        string? fill = Fields.ColorOf(edit.Array(dict.Get("IC")), false);
        var dashes = edit.Dict(dict.Get("BS")) is { } style && style.IsName("S", "D") ? Values(style.Get("D")) is { Length: > 0 } said ? said : [3] : [];
        // How a line around something is drawn, and whether there is something in it.
        string start = $"{color.Stroke} {fill} {N(width)} w [{string.Join(' ', dashes.Select(N))}] 0 d\n", end = (fill is null, width > 0) switch { (true, _) => "S", (false, true) => "B", _ => "f" };
        double strength = Math.Clamp(PdfValues.Number(edit.Get(dict.Get("CA")), 1), 0, 1);
        var rect = Fields.Rect(edit.Array(dict.Get("Rect")));
        var area = new RectD(rect.Left, -rect.Bottom, rect.Right, -rect.Top);
        string kind = (edit.Get(dict.Get("Subtype")) as PdfName)?.Value ?? "";
        PdfRef? made = null;
        switch (kind)
        {
            case "Highlight" or "Underline" or "Squiggly" or "StrikeOut":
                var corners = Points(dict.Get("QuadPoints"));
                var lines = corners.Chunk(4).Where(four => four.Length == 4).Select(four => new RectD(four.Min(p => p.X), four.Min(p => p.Y), four.Max(p => p.X), four.Max(p => p.Y))).ToList();
                made = Mark(edit, page, shape, kind switch { "Highlight" => NoteKind.Highlight, "StrikeOut" => NoteKind.StrikeOut, _ => NoteKind.Underline }, lines.Count > 0 ? lines : [area], ColorOf("C", kind == "Highlight" ? new Ink(255, 255, 0) : default));
                break;
            case "Ink":
                var strokes = (edit.Array(dict.Get("InkList")) ?? []).Select(Points).Where(stroke => stroke.Count > 0).ToList();
                if (strokes.Count > 0)
                {
                    // With straight lines, as everybody shows it.
                    made = Draw(edit, page, shape, strokes, color, width, strength);
                    var ways = strokes.Select(stroke => $"{N(stroke[0].X)} {N(-stroke[0].Y)} m {string.Join(' ', stroke.Skip(1).DefaultIfEmpty(stroke[0]).Select(p => $"{N(p.X)} {N(-p.Y)} l"))} S");
                    Redraw(made.Value, $"/Look gs {start} 1 J 1 j\n" + string.Join('\n', ways));
                }

                break;
            case "Polygon" or "PolyLine":
                var way = Points(dict.Get("Vertices"));
                if (way.Count > 1)
                {
                    var straight = way.Select(p => $"{N(p.X)} {N(-p.Y)}").ToList();
                    made = Add(edit, page, kind, rect, color, width, "", "", [], $"{start}{straight[0]} m {string.Join(' ', straight.Skip(1).Select(p => p + " l"))} {(kind == "Polygon" ? "h " + end : "S")}");
                }

                break;
            case "Square" or "Circle":
                var inside = area.Grow(-Math.Min(width / 2, Math.Min(area.Width, area.Height) / 2));
                string around = kind == "Square" ? $"{N(inside.Left)} {N(-inside.Bottom)} {N(inside.Width)} {N(inside.Height)} re" : Shapes.Oval(inside.Left, -inside.Bottom, inside.Width, inside.Height);
                made = Add(edit, page, kind, rect, color, width, "", "", [], start + around + " " + end);
                break;
            case "Line":
                if (Points(dict.Get("L")) is [var from, var to, ..])
                    made = Shape(edit, page, shape, edit.Array(dict.Get("LE")) is { Count: > 1 } ends && edit.Get(ends[1]) is PdfName { Value: not "None" } ? NoteKind.Arrow : NoteKind.Line, from, to, color, width);
                break;
            case "FreeText":
                if (edit.Text(dict.Get("Contents")) is { Length: > 0 } text)
                {
                    var (_, size, look) = Fields.LookOf(edit.Text(dict.Get("DA")) ?? "");
                    var ink = look.Split(' ') is [var r, var g, var b, "rg"] && double.TryParse(r, CultureInfo.InvariantCulture, out double red) && double.TryParse(g, CultureInfo.InvariantCulture, out double green) && double.TryParse(b, CultureInfo.InvariantCulture, out double blue)
                        ? new Ink((byte)(red * 255), (byte)(green * 255), (byte)(blue * 255)) : default;
                    made = Write(edit, page, shape, area, text, ink, size > 0 ? size : 12);
                    // Here the color is what is behind the text.
                    string? behind = Fields.ColorOf(edit.Array(dict.Get("C")), false);
                    if (edit.Dict(made.Value)?.Get("AP") is { } written && (behind is not null || dict.ContainsKey("BS")) && width > 0 && edit.Get(edit.Dict(written)?.Get("N")) is PdfStream words)
                    {
                        // The box stays as large as it was.
                        double boxHeight = Math.Max(area.Height, Fields.Rect(edit.Array(words.Dict.Get("BBox"))).Height), textHeight = Fields.Rect(edit.Array(words.Dict.Get("BBox"))).Height;
                        var about = new PdfDict(words.Dict) { ["BBox"] = PdfArray.Numbers(0, 0, area.Width, boxHeight) };
                        about.Remove("Filter");
                        string box = $"{N(width / 2)} {N(width / 2)} {N(area.Width - width)} {N(boxHeight - width)} re";
                        var all = Encoding.Latin1.GetBytes($"q {behind} {ink.Stroke} {N(width)} w {box} {(behind is null ? "S" : "B")} Q\n1 0 0 1 0 {N(boxHeight - textHeight)} cm\n");
                        var changed = edit.ChangeDict(made.Value);
                        changed["AP"] = new PdfDict { ["N"] = edit.Add(PdfStream.Packed([.. all, .. edit.Unpack(words)], about)) };
                        changed["Rect"] = PdfArray.Numbers(rect.Left, rect.Bottom - boxHeight, rect.Right, rect.Bottom);
                    }
                }

                break;
        }

        if (made is not { } other)
            return false;
        // Only its picture is needed, which stays where the new one is.
        var drawn = edit.Dict(other)!;
        var own = edit.ChangeDict(reference);
        own["AP"] = drawn.Get("AP");
        own["Rect"] = drawn.Get("Rect");
        return true;
    }

    /// <summary>How the picture of a note gets to its place: section 12.5.5 of the standard.</summary>
    private static string Placement(Func<object?, object?> get, PdfDict note, PdfDict form)
    {
        RectD rect = Fields.Rect(get(note.Get("Rect")) as PdfArray), box = Fields.Rect(get(form.Get("BBox")) as PdfArray);
        var m = (get(form.Get("Matrix")) as PdfArray)?.Select(value => PdfValues.Number(get(value))).ToArray() is { Length: 6 } own ? own : [1, 0, 0, 1, 0, 0];
        PointD Turn(double x, double y) => new(m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5]);
        PointD[] corners = [Turn(box.Left, box.Top), Turn(box.Right, box.Top), Turn(box.Left, box.Bottom), Turn(box.Right, box.Bottom)];
        double left = corners.Min(c => c.X), bottom = corners.Min(c => c.Y), width = corners.Max(c => c.X) - left, height = corners.Max(c => c.Y) - bottom;
        double sx = width > 0 ? rect.Width / width : 1, sy = height > 0 ? rect.Height / height : 1;
        return $"{N(sx)} 0 0 {N(sy)} {N(rect.Left - left * sx)} {N(rect.Top - bottom * sy)}";
    }
}
