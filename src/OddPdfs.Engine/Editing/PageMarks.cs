using System.Globalization;
using System.Text;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Editing;

/// <summary>What is put on many pages at once. Each kind is added, replaced, and taken away by itself.</summary>
[Flags]
public enum MarkKind { None = 0, PageNumbers = 1, HeaderFooter = 2, Watermark = 4, All = 7 }

/// <summary>One edge of the page. Each text can have several lines, and {page}, {pages}, {date}, and {file} in it.</summary>
public sealed record MarkText(string Left = "", string Middle = "", string Right = "")
{
    public bool IsEmpty => Left.Length + Middle.Length + Right.Length == 0;
}

/// <summary>What to put on the pages, and how it looks. Lengths are in points.</summary>
public sealed record MarkOptions(MarkKind Kind)
{
    // Page numbers, headers, and footers

    public MarkText Header { get; init; } = new();
    public MarkText Footer { get; init; } = new();

    /// <summary>What {page} is on the first of these pages. Null gives each page the number it has in the file.</summary>
    public int? FirstNumber { get; init; }

    /// <summary>The first of these pages stays empty, such as a cover. It still counts.</summary>
    public bool SkipFirst { get; init; }

    /// <summary>From the upper and lower edge to the text. Null is half an inch, and less on small pages.</summary>
    public double? Distance { get; init; }

    /// <summary>From the left and right edge to the text. Null is the same as <see cref="Distance"/>.</summary>
    public double? SideDistance { get; init; }

    // Both

    /// <summary>How large the letters are. Null is 10 at the edges, and what fits the page for a watermark.</summary>
    public double? Size { get; init; }
    public Ink Color { get; init; }

    /// <summary>What {date} stands for, as it is written where the person lives.</summary>
    public string Date { get; init; } = "";

    /// <summary>What {file} stands for.</summary>
    public string File { get; init; } = "";

    /// <summary>Kept in the file for whoever wants to change it later. See <see cref="PageMarks.ChoicesOf"/>.</summary>
    public string Choices { get; init; } = "";

    // Watermark

    public string Text { get; init; } = "";

    /// <summary>A picture file instead of the text.</summary>
    public byte[]? Picture { get; init; }

    /// <summary>In degrees. 45 goes up from the lower left to the upper right, and 0 is level.</summary>
    public double Angle { get; init; } = 45;

    /// <summary>From 0, which nobody sees, to 1, which hides what is under it.</summary>
    public double Strength { get; init; } = 0.2;

    /// <summary>How much of the page a watermark takes when it finds its size by itself, from 0 to 1.</summary>
    public double Fill { get; init; } = 0.8;

    /// <summary>Under what is on the page. A page that is one large picture, such as a scan, hides it then.</summary>
    public bool Behind { get; init; }
}

/// <summary>
/// Page numbers, headers, footers, and watermarks. Each is drawn in a part of the page of its own that has our sign, so it
/// can be found again and taken away without a trace, also years later.
/// </summary>
public static class PageMarks
{
    /// <summary>The sign in our streams. Its value is the kind.</summary>
    private const string Sign = "OddMark", Kept = "OddMarkChoices";
    private const double LineHeight = 1.2;

    /// <summary>How tall a capital letter is, and how far others hang below the line.</summary>
    private const double Tall = 0.72, Deep = 0.21;

    private static readonly MarkKind[] Kinds = [MarkKind.PageNumbers, MarkKind.HeaderFooter, MarkKind.Watermark];

    private static string N(double value) => PdfWriter.Format(value);

    /// <summary>Puts the same on many pages. What was there of this kind on them is replaced.</summary>
    /// <param name="pages">All pages of the file.</param>
    /// <param name="on">The ones that get it, counted from 0.</param>
    public static void Add(PdfFile.Edit edit, IReadOnlyList<PdfRef> pages, Func<int, PageShape> shape, IEnumerable<int> on, MarkOptions options)
    {
        if (!Kinds.Contains(options.Kind))
            throw new ArgumentException("One kind at a time.", nameof(options));
        var chosen = on.Distinct().Order().ToList();
        if (chosen.Count == 0)
            return;
        Remove(edit, [.. chosen.Select(page => pages[page])], options.Kind);

        var names = new Names(options.Kind);
        var picture = options is { Kind: MarkKind.Watermark, Picture: { } data } ? AddPicture(edit, data) : null;
        PdfRef? font = null, look = null;
        var drawn = new Dictionary<string, PdfRef>();
        var resources = new Resources(edit);
        PdfRef? start = null;
        int first = options.FirstNumber ?? chosen[0] + 1, last = first + pages.Count - 1 - chosen[0];
        foreach (int page in options.SkipFirst ? chosen.Skip(1) : chosen)
        {
            var place = shape(page);
            if (!(place.Width > 1 && place.Height > 1))
                continue;
            string Filled(string text) => Fill(text, options, first + page - chosen[0], last);
            var content = new Drawing(names);
            if (options.Kind == MarkKind.Watermark)
                Watermark(content, place, options, Filled(options.Text), picture is { } known ? (known.Width, known.Height) : null);
            else
            {
                Edge(content, place, options, options.Header, Filled, isTop: true);
                Edge(content, place, options, options.Footer, Filled, isTop: false);
            }

            if (content.IsEmpty)
                continue;
            // Upright as the page is shown, counted from its lower left corner.
            PointD origin = place.ToFile(new PointD(0, place.Height)), right = place.ToFile(new PointD(1, place.Height)), up = place.ToFile(new PointD(0, place.Height - 1));
            string all = $"q {N(right.X - origin.X)} {N(right.Y - origin.Y)} {N(up.X - origin.X)} {N(up.Y - origin.Y)} {N(origin.X)} {N(origin.Y)} cm\n{content}Q\n";
            var dict = edit.ChangeDict(pages[page]);
            var parts = edit.Get(dict.Get("Contents")) switch { PdfArray many => many, PdfStream => PdfArray.Of(dict.Get("Contents")), _ => [] };
            // Pages that get the same share it.
            PdfRef Part(string text)
            {
                if (!drawn.TryGetValue(text, out var made))
                    drawn[text] = made = edit.Add(PdfStream.Packed(Encoding.Latin1.GetBytes(text), options.Choices.Length > 0 && text.EndsWith(all, StringComparison.Ordinal) ? new PdfDict { [Sign] = new PdfName(options.Kind.ToString()), [Kept] = PdfString.Text(options.Choices) } : new PdfDict { [Sign] = new PdfName(options.Kind.ToString()) }));
                return made;
            }

            dict["Contents"] = options is { Behind: true, Kind: MarkKind.Watermark } ? new PdfArray([Part(all), .. parts])
                // Whatever state the page's own drawing leaves behind.
                : new PdfArray([start ??= Part("q\n"), .. parts, Part("\nQ\n" + all)]);
            resources.Change(pages[page], list =>
            {
                if (content.HasText)
                    Put(edit, list, "Font", names.Font, font ??= edit.Add(StandardFont.Helvetica()));
                if (content.HasLook)
                {
                    double strength = Math.Clamp(options.Strength, 0, 1);
                    Put(edit, list, "ExtGState", names.Look, look ??= edit.Add(new PdfDict { ["Type"] = new PdfName("ExtGState"), ["ca"] = strength, ["CA"] = strength, ["BM"] = new PdfName("Normal"), ["SMask"] = new PdfName("None") }));
                }

                if (content.HasPicture)
                    Put(edit, list, "XObject", names.Picture, picture!.Value.Reference);
            });
        }
    }

    private static string Fill(string text, MarkOptions options, int number, int last) => text.Replace("\r", "").Replace("{pages}", last.ToString(CultureInfo.InvariantCulture)).Replace("{page}", number.ToString(CultureInfo.InvariantCulture))
        .Replace("{date}", options.Date).Replace("{file}", options.File);

    /// <summary>Where the words of a header, a footer, or a page number stand on a page like this one.</summary>
    public static IReadOnlyList<RectD> PlacesOf(PageShape shape, MarkOptions options, int number)
    {
        var drawing = new Drawing(new Names(options.Kind));
        foreach (bool isTop in (bool[])[true, false])
            Edge(drawing, shape, options, isTop ? options.Header : options.Footer, text => Fill(text, options, number, number), isTop);
        return drawing.Places;
    }

    /// <summary>What <see cref="MarkOptions.Choices"/> was when they were put there. Null when there are none, or somebody else made them.</summary>
    public static string? ChoicesOf(PdfFile file, IEnumerable<PdfRef> pages, MarkKind kind)
    {
        foreach (var page in pages)
            foreach (var part in file.Resolve(file.Dict(page)?.Get("Contents")) as PdfArray ?? [])
                if (file.Resolve(part) is PdfStream stream && KindOf(stream) == kind && file.Text(stream.Dict.Get(Kept)) is { Length: > 0 } choices)
                    return choices;
        return null;
    }

    /// <summary>The picture that <see cref="Add"/> made a watermark of. Null when there is none.</summary>
    public static byte[]? PictureOf(PdfFile file, Viewing.PdfView view, IReadOnlyList<PdfRef> pages)
    {
        for (int i = 0; i < pages.Count; i++)
            if (file.Resolve(file.Dict(pages[i])?.Get("Contents")) is PdfArray parts && parts.Any(part => KindOf(file.Resolve(part)) == MarkKind.Watermark)
                && file.Dict(file.Dict(Pages.Inherit(file.Resolve, file.Dict(pages[i])!, "Resources"))?.Get("XObject"))?.Get(new Names(MarkKind.Watermark).Picture) is PdfRef picture)
                return PagePictures.Save(file, view, i, new PagePicture(new RectD(0, 0, 1, 1), 1, 1) { Reference = picture, IsUpright = true }).Data;
        return null;
    }

    /// <summary>Takes away what <see cref="Add"/> put on these pages, and nothing else.</summary>
    /// <returns>On how many pages there was something.</returns>
    public static int Remove(PdfFile.Edit edit, IReadOnlyList<PdfRef> pages, MarkKind kind)
    {
        int count = 0;
        var resources = new Resources(edit);
        foreach (var page in pages)
        {
            if (edit.Dict(page)?.Get("Contents") is not { } contents || edit.Get(contents) is not PdfArray parts)
                continue;
            var left = new PdfArray(parts.Where(part => (KindOf(edit.Get(part)) & kind) == 0));
            if (left.Count == parts.Count)
                continue;
            count++;
            var dict = edit.ChangeDict(page);
            if (left.Count == 0)
                dict.Remove("Contents");
            else
                dict["Contents"] = left is [PdfRef only] ? only : left;
            resources.Change(page, list =>
            {
                foreach (var each in Kinds.Where(each => kind.HasFlag(each)))
                    new Names(each).RemoveFrom(edit, list);
            });
        }

        return count;
    }

    /// <summary>Which kinds of ours are on at least one of these pages.</summary>
    public static MarkKind Has(PdfFile file, IEnumerable<PdfRef> pages)
    {
        var found = MarkKind.None;
        foreach (var page in pages)
        {
            foreach (var part in file.Resolve(file.Dict(page)?.Get("Contents")) as PdfArray ?? [])
                found |= KindOf(file.Resolve(part));
            if (found == MarkKind.All)
                break;
        }

        return found;
    }

    private static MarkKind KindOf(object? part) => part is PdfStream stream && stream.Dict.Get(Sign) is PdfName name && Enum.TryParse<MarkKind>(name.Value, out var kind) ? kind & MarkKind.All : MarkKind.None;

    // Drawing

    /// <summary>The header or the footer. When it is too wide for a page, it gets smaller there, so that nothing runs into something else.</summary>
    private static void Edge(Drawing to, PageShape page, MarkOptions options, MarkText text, Func<string, string> fill, bool isTop)
    {
        if (text.IsEmpty)
            return;
        double size = Math.Max(1, options.Size ?? 10);
        // On a very small page, less than what was asked for.
        double distance = Math.Clamp(options.Distance ?? Math.Min(36, page.Height * 0.043), 0, page.Height / 4), side = Math.Clamp(options.SideDistance ?? options.Distance ?? Math.Min(36, page.Width * 0.06), 0, page.Width / 6), room = page.Width - side * 2;
        string[][] all = [.. new[] { text.Left, text.Middle, text.Right }.Select(one => one.Length == 0 ? [] : fill(one).Split('\n'))];
        double[] widths = [.. all.Select(lines => lines.Length == 0 ? 0 : lines.Max(line => Drawing.Measure(line) * size))];
        double gap = size * 1.5, sides = Math.Max(widths[0], widths[2]);
        double needed = widths[1] == 0 ? widths[0] + widths[2] + (widths[0] > 0 && widths[2] > 0 ? gap : 0) : sides > 0 ? widths[1] + (sides + gap) * 2 : widths[1];
        if (needed > room)
            size *= room / needed;

        to.Begin(isTop ? "Header" : "Footer", isTop ? "Top" : "Bottom");
        to.Color(options.Color);
        for (int place = 0; place < 3; place++)
        {
            for (int i = 0; i < all[place].Length; i++)
            {
                double wide = Drawing.Measure(all[place][i]) * size;
                double x = place switch { 0 => side, 1 => (page.Width - wide) / 2, _ => page.Width - side - wide };
                double y = isTop ? page.Height - distance - size * (Tall + i * LineHeight) : distance + size * (Deep + (all[place].Length - 1 - i) * LineHeight);
                to.Write(all[place][i], x, y, size);
                if (!string.IsNullOrWhiteSpace(all[place][i]))
                    to.Places.Add(new RectD(x, page.Height - y - size * Tall, x + wide, page.Height - y + size * Deep));
            }
        }

        to.End();
    }

    private static void Watermark(Drawing to, PageShape page, MarkOptions options, string text, (double Width, double Height)? picture)
    {
        double angle = options.Angle * Math.PI / 180, cos = Math.Cos(angle), sin = Math.Sin(angle), fill = Math.Clamp(options.Fill, 0.01, 1);
        // How much larger something can be until its corners reach the edge of its part of the page.
        double Fits(double width, double height) => Math.Min(page.Width * fill / (width * Math.Abs(cos) + height * Math.Abs(sin)), page.Height * fill / (width * Math.Abs(sin) + height * Math.Abs(cos)));
        string turn = $"{N(cos)} {N(sin)} {N(-sin)} {N(cos)} {N(page.Width / 2)} {N(page.Height / 2)} cm\n";
        if (picture is { Width: > 0, Height: > 0 } known)
        {
            double scale = Fits(known.Width, known.Height), width = known.Width * scale, height = known.Height * scale;
            to.Begin("Watermark");
            to.UseLook();
            to.Add(turn);
            to.Place(-width / 2, -height / 2, width, height);
            to.End();
            return;
        }

        var lines = text.Split('\n');
        double wide = lines.Max(Drawing.Measure), tall = (lines.Length - 1) * LineHeight + Tall;
        if (string.IsNullOrWhiteSpace(text) || wide <= 0)
            return;
        // One short word would be a few huge letters.
        double size = options.Size ?? Math.Min(Fits(wide, tall), Math.Min(page.Width, page.Height) * 0.35 * fill / 0.8);
        to.Begin("Watermark");
        to.UseLook();
        to.Color(options.Color);
        to.Add(turn);
        for (int i = 0; i < lines.Length; i++)
            to.Write(lines[i], -Drawing.Measure(lines[i]) * size / 2, (tall / 2 - Tall - i * LineHeight) * size, size);
        to.End();
    }

    private static (PdfRef Reference, double Width, double Height)? AddPicture(PdfFile.Edit edit, byte[] data)
    {
        // A camera notes how it was held. The picture itself lies on its side then.
        if (Pictures.TurnOf(data) is not 0 and var turn && Pictures.Read(data) is { } lying)
        {
            var upright = Pictures.Turn(lying, turn);
            return (Pictures.Add(edit, upright), upright.Width, upright.Height);
        }

        return Pictures.Add(edit, data) is var (reference, width, height, _, _) ? (reference, width, height) : throw new IOException("This picture can't be read.");
    }

    /// <summary>What our things are called on a page. Each kind has names of its own, so taking one away leaves the others.</summary>
    private readonly struct Names(MarkKind kind)
    {
        public string Font { get; } = $"Odd{kind}Font";
        public string Look { get; } = $"Odd{kind}Look";
        public string Picture { get; } = $"Odd{kind}Picture";

        public void RemoveFrom(PdfFile.Edit edit, PdfDict resources)
        {
            foreach (var (list, name) in ((string, string)[])[("Font", Font), ("ExtGState", Look), ("XObject", Picture)])
            {
                if (edit.Dict(resources.Get(list)) is not { } there || !there.ContainsKey(name))
                    continue;
                var changed = (PdfDict)PdfValues.Clone(there)!;
                changed.Remove(name);
                if (changed.Count > 0)
                    resources[list] = changed;
                else
                    resources.Remove(list);
            }
        }
    }

    private static void Put(PdfFile.Edit edit, PdfDict resources, string list, string name, PdfRef value) =>
        resources[list] = new PdfDict((PdfDict?)PdfValues.Clone(edit.Dict(resources.Get(list))) ?? []) { [name] = value };

    /// <summary>
    /// What pages draw with. Many share one list, also with pages that stay as they are. So the changed one is a new one, and
    /// those that shared the old one share it as well. Otherwise a long file would get much larger.
    /// </summary>
    private sealed class Resources(PdfFile.Edit edit)
    {
        private readonly Dictionary<PdfDict, PdfRef> _changed = new(ReferenceEqualityComparer.Instance);

        public void Change(PdfRef page, Action<PdfDict> change)
        {
            var before = edit.Dict(Pages.Inherit(edit.Get, edit.Dict(page)!, "Resources"));
            if (before is null || !_changed.TryGetValue(before, out var made))
            {
                var list = before is null ? [] : (PdfDict)PdfValues.Clone(before)!;
                change(list);
                made = edit.Add(list);
                if (before is not null)
                    _changed[before] = made;
            }

            edit.ChangeDict(page)["Resources"] = made;
        }
    }

    /// <summary>The words of PDF for one page.</summary>
    private sealed class Drawing(Names names)
    {
        private readonly StringBuilder _content = new();
        public List<RectD> Places { get; } = [];
        public bool HasText { get; private set; }
        public bool HasLook { get; private set; }
        public bool HasPicture { get; private set; }
        public bool IsEmpty => _content.Length == 0;

        /// <summary>Whether it is written as real letters. Others are drawn as shapes, when there is somebody who knows them.</summary>
        private static bool IsSimple(string text) => Fields.Shaper is null || StandardFont.CanWrite(text);

        /// <summary>For a size of 1.</summary>
        public static double Measure(string text) => IsSimple(text) ? StandardFont.Width(text) : Fields.Shaper!.Measure(text, 100) / 100;

        /// <param name="kind">What it is for programs that read a page aloud. They leave it out then.</param>
        public void Begin(string kind, string? edge = null) => _content.Append($"/Artifact <</Type /Pagination /Subtype /{kind}{(edge is null ? "" : $" /Attached [/{edge}]")}>> BDC\nq\n");
        public void End() => _content.Append("Q\nEMC\n");
        public void Color(Ink color) => _content.Append(color.Fill).Append('\n');
        public void Add(string words) => _content.Append(words);

        public void UseLook()
        {
            HasLook = true;
            _content.Append($"/{names.Look} gs\n");
        }

        public void Write(string text, double x, double y, double size)
        {
            if (string.IsNullOrWhiteSpace(text))
                return;
            if (IsSimple(text))
            {
                HasText = true;
                string known = string.Concat(text.Select(letter => StandardFont.CanWrite(letter.ToString()) ? letter : '?'));
                _content.Append($"BT /{names.Font} {N(size)} Tf {N(x)} {N(y)} Td {Fields.Literal(StandardFont.Encode(known))} Tj ET\n");
            }
            else if (Fields.Shaper!.Outline(text, size) is { } path)
                _content.Append($"q 1 0 0 1 {N(x)} {N(y)} cm {path} f Q\n");
        }

        public void Place(double x, double y, double width, double height)
        {
            HasPicture = true;
            _content.Append($"q {N(width)} 0 0 {N(height)} {N(x)} {N(y)} cm /{names.Picture} Do Q\n");
        }

        public override string ToString() => _content.ToString();
    }
}
