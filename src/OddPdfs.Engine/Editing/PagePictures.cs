using System.Text;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>A picture that is a part of the page.</summary>
/// <param name="Area">On the page as it is shown.</param>
public sealed record PagePicture(RectD Area, int Width, int Height)
{
    internal long Start { get; init; }
    internal long End { get; init; }
    internal double[] Matrix { get; init; } = [];
    internal string Name { get; init; } = "";

    /// <summary>Where it is in the file. Pages can share one.</summary>
    internal PdfRef? Reference { get; init; }

    /// <summary>The same for all places that show the same picture.</summary>
    public object Key => Reference is { } reference ? reference : this;

    /// <summary>Not turned and not mirrored.</summary>
    internal bool IsUpright { get; init; }
}

/// <summary>Takes out, replaces, and moves pictures that are a part of the page. Everything else on it stays as it is in the file.</summary>
public static class PagePictures
{
    public static IReadOnlyList<PagePicture> List(PdfFile file, PdfRef page, PageShape shape) => List(value => file.Resolve(value), file.Dict(page)!, shape, out _);

    /// <summary>With those in a group of its own, such as a logo with its words. They can be saved, and not changed.</summary>
    public static IReadOnlyList<PagePicture> All(PdfFile file, PdfRef page, PageShape shape) => List(value => file.Resolve(value), file.Dict(page)!, shape, out _, withGroups: true);

    /// <summary>The picture of a note, such as one that somebody put on the page. Null when it is no picture, or a drawn signature.</summary>
    public static PagePicture? Of(PdfFile file, Note note) => note.Kind == NoteKind.Picture
        && file.Dict(file.Dict(file.Dict(file.Dict(file.Dict(note.Reference)?.Get("AP"))?.Get("N"))?.Get("Resources"))?.Get("XObject")) is { Count: 1 } only
        && only.First().Value is PdfRef reference && file.Resolve(reference) is PdfStream { Dict: var dict } && dict.IsName("Subtype", "Image")
        ? new PagePicture(note.Area, (int)PdfValues.Number(file.Resolve(dict.Get("Width"))), (int)PdfValues.Number(file.Resolve(dict.Get("Height")))) { Reference = reference, IsUpright = true } : null;

    /// <summary>The picture as it is in the file, with all its dots. A photo stays the same file. What can't be taken out like that is drawn as the page shows it.</summary>
    public static (byte[] Data, bool IsPhoto) Save(PdfFile file, PdfView view, int page, PagePicture picture)
    {
        if (picture.IsUpright && file.Resolve(picture.Reference) is PdfStream stream)
        {
            if (IsPhoto(file, stream.Dict))
                return (stream.ReadRaw(), true);
            if (Dots(file, stream) is { } dots)
                return (Pictures.ToPng(dots), false);
        }

        double scale = Math.Max(picture.Width, picture.Height) / Math.Max(1, Math.Max(picture.Area.Width, picture.Area.Height));
        return (Pictures.ToPng(view.DrawPart(page, picture.Area, Math.Clamp(scale, 1, 20))), false);
    }

    /// <summary>Whether something is seen there that is not the paper.</summary>
    public static bool IsDrawn(PdfView view, int page, PointD at)
    {
        double scale = PdfView.MostScale(view.GetShape(page), 1, 1e6);
        var drawn = view.DrawPage(page, scale);
        int here = (Math.Clamp((int)(at.Y * scale), 0, drawn.Height - 1) * drawn.Width + Math.Clamp((int)(at.X * scale), 0, drawn.Width - 1)) * 4, paper = (2 * drawn.Width + 2) * 4;
        return drawn.Height > 4 && drawn.Width > 4 && Enumerable.Range(0, 3).Any(i => Math.Abs(drawn.Pixels[here + i] - drawn.Pixels[paper + i]) > 24);
    }

    /// <summary>The usual kinds: gray or colors, with or without how solid each dot is.</summary>
    private static Pictures.Raw? Dots(PdfFile file, PdfStream stream)
    {
        var dict = stream.Dict;
        double Number(string name) => PdfValues.Number(file.Resolve(dict.Get(name)));
        int width = (int)Number("Width"), height = (int)Number("Height"), parts = PartsOf(file, dict);
        if (parts == 0 || width <= 0 || height <= 0 || (long)width * height > 100_000_000 || Number("BitsPerComponent") != 8 || dict.Get("Mask") is not null || dict.Get("Decode") is not null || Unpacked(stream) is not { } colors || colors.Length < (long)width * height * parts)
            return null;
        byte[]? solid = null;
        if (file.Resolve(dict.Get("SMask")) is PdfStream mask)
        {
            double Of(string name) => PdfValues.Number(file.Resolve(mask.Dict.Get(name)));
            if (Of("Width") != width || Of("Height") != height || Of("BitsPerComponent") != 8 || mask.Dict.Get("Decode") is not null || mask.Dict.Get("Matte") is not null || (solid = Unpacked(mask)) is null || solid.Length < width * height)
                return null;
        }

        var all = new byte[checked(width * height * 4)];
        for (int i = 0; i < width * height; i++)
        {
            for (int k = 0; k < 3; k++)
                all[i * 4 + k] = colors[i * parts + (parts == 3 ? k : 0)];
            all[i * 4 + 3] = solid is null ? (byte)255 : solid[i];
        }

        return new Pictures.Raw(width, height, all);

        // A photo inside is another matter.
        byte[]? Unpacked(PdfStream from) => (file.Resolve(from.Dict.Get("Filter")) is PdfArray many ? many.Select(file.Resolve) : [file.Resolve(from.Dict.Get("Filter"))])
            .All(filter => filter is null or PdfName { Value: "FlateDecode" or "Fl" or "LZWDecode" or "LZW" or "ASCII85Decode" or "A85" or "ASCIIHexDecode" or "AHx" or "RunLengthDecode" or "RL" }) ? file.Unpack(from) : null;
    }

    /// <summary>1 for gray, 3 for red, green, and blue, and 0 for everything else.</summary>
    private static int PartsOf(PdfFile file, PdfDict dict) => file.Resolve(dict.Get("ColorSpace")) switch
    {
        PdfName { Value: "DeviceGray" or "G" } => 1,
        PdfName { Value: "DeviceRGB" or "RGB" } => 3,
        PdfArray { Count: >= 2 } many when file.Resolve(many[0]) is PdfName { Value: "ICCBased" } && file.Resolve(many[1]) is PdfStream { Dict: var about } && PdfValues.Number(file.Resolve(about.Get("N"))) is var parts && parts is 1 or 3 => (int)parts,
        PdfArray { Count: >= 2 } many when file.Resolve(many[0]) is PdfName { Value: "CalRGB" } => 3,
        PdfArray { Count: >= 2 } many when file.Resolve(many[0]) is PdfName { Value: "CalGray" } => 1,
        _ => 0
    };

    /// <summary>A JPEG that other programs show in the same colors.</summary>
    private static bool IsPhoto(PdfFile file, PdfDict dict)
    {
        var filter = file.Resolve(dict.Get("Filter"));
        return (filter is PdfArray { Count: 1 } one ? file.Resolve(one[0]) : filter) is PdfName { Value: "DCTDecode" or "DCT" }
            && dict.Get("SMask") is null && dict.Get("Mask") is null && dict.Get("Decode") is null && PartsOf(file, dict) > 0;
    }

    private static List<PagePicture> List(Func<object?, object?> get, PdfDict page, PageShape shape, out byte[] content, bool withGroups = false)
    {
        content = TextLines.Content(get, page);
        var found = new List<PagePicture>();
        Read(content, get(Pages.Inherit(get, page, "Resources")) as PdfDict, [1, 0, 0, 1, 0, 0], 0);
        return found;

        void Read(byte[] content, PdfDict? resources, double[] now, int depth)
        {
            var pictures = get(resources?.Get("XObject")) as PdfDict;
            var lexer = new Lexer(content);
            var values = new List<object?>();
            var before = new Stack<double[]>();
            long start = 0;
            try
            {
                while (true)
                {
                    lexer.SkipSpace();
                    if (values.Count == 0)
                        start = lexer.Position;
                    var item = lexer.Read(false);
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
                        now = PageContent.Multiply([.. values.TakeLast(6).Select(value => PdfValues.Number(value))], now);
                    else if (word == "ID")
                        PageContent.SkipInlinePicture(lexer);
                    else if (word == "Do" && values is [PdfName name] && pictures?.Get(name.Value) is var reference && get(reference) is PdfStream { Dict: var dict } stream)
                    {
                        if (dict.IsName("Subtype", "Image"))
                        {
                            PointD At(double x, double y) => shape.ToView(new PointD(x * now[0] + y * now[2] + now[4], x * now[1] + y * now[3] + now[5]));
                            PointD[] corners = [At(0, 0), At(1, 0), At(0, 1), At(1, 1)];
                            var area = new RectD(corners.Min(p => p.X), corners.Min(p => p.Y), corners.Max(p => p.X), corners.Max(p => p.Y));
                            if (!area.IsEmpty)
                                found.Add(new PagePicture(area, (int)PdfValues.Number(get(dict.Get("Width"))), (int)PdfValues.Number(get(dict.Get("Height")))) { Start = start, End = lexer.Position, Matrix = now, Name = name.Value, Reference = reference as PdfRef?, IsUpright = corners[1].X - corners[0].X > 100 * Math.Abs(corners[1].Y - corners[0].Y) && corners[0].Y - corners[2].Y > 100 * Math.Abs(corners[2].X - corners[0].X) });
                        }
                        else if (withGroups && depth < 8 && dict.IsName("Subtype", "Form"))
                        {
                            double[] turn = get(dict.Get("Matrix")) is PdfArray { Count: 6 } matrix ? [.. matrix.Select(value => PdfValues.Number(get(value)))] : [1, 0, 0, 1, 0, 0];
                            Read(Filters.Decode(stream, get).Data, get(dict.Get("Resources")) as PdfDict ?? resources, PageContent.Multiply(turn, now), depth + 1);
                        }
                    }

                    values.Clear();
                }
            }
            catch (PdfFormatException)
            {
                // What comes after a damaged place is not seen by other readers either.
            }
        }
    }

    public static void TakeOut(PdfFile.Edit edit, PdfRef page, PageShape shape, PagePicture picture) => Write(edit, page, shape, picture, "", null);

    /// <summary>Puts another picture there, as large as fits, and not stretched.</summary>
    /// <param name="made">What <see cref="Pictures"/> made of it.</param>
    public static void Replace(PdfFile.Edit edit, PdfRef page, PageShape shape, PagePicture picture, PdfRef made)
    {
        var dict = edit.Dict(made)!;
        double width = PdfValues.Number(edit.Get(dict.Get("Width")), 1), height = PdfValues.Number(edit.Get(dict.Get("Height")), 1);
        var m = picture.Matrix;
        double placeWidth = Math.Sqrt(m[0] * m[0] + m[1] * m[1]), placeHeight = Math.Sqrt(m[2] * m[2] + m[3] * m[3]);
        double fit = Math.Min(placeWidth / width, placeHeight / height), w = width * fit / placeWidth, h = height * fit / placeHeight;
        Write(edit, page, shape, picture, $"q {N(w)} 0 0 {N(h)} {N((1 - w) / 2)} {N((1 - h) / 2)} cm /{{0}} Do Q", made);
    }

    /// <summary>Moves it there, and makes it that large.</summary>
    public static void Place(PdfFile.Edit edit, PdfRef page, PageShape shape, PagePicture picture, RectD area)
    {
        RectD from = shape.ToFile(picture.Area), to = shape.ToFile(area);
        double sx = to.Width / from.Width, sy = to.Height / from.Height;
        // On the page first the picture is drawn as before, and then all of it is moved.
        double[] move = [sx, 0, 0, sy, to.Left - from.Left * sx, to.Top - from.Top * sy], m = picture.Matrix;
        double whole = m[0] * m[3] - m[1] * m[2];
        if (Math.Abs(whole) < 1e-12)
            return;
        double[] back = [m[3] / whole, -m[1] / whole, -m[2] / whole, m[0] / whole, (m[2] * m[5] - m[3] * m[4]) / whole, (m[1] * m[4] - m[0] * m[5]) / whole];
        var here = PageContent.Multiply(PageContent.Multiply(m, move), back);
        Write(edit, page, shape, picture, $"q {string.Join(' ', here.Select(value => value.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture)))} cm /{picture.Name} Do Q", null);
    }

    private static string N(double value) => PdfWriter.Format(value);

    private static void Write(PdfFile.Edit edit, PdfRef page, PageShape shape, PagePicture picture, string instead, PdfRef? made)
    {
        var dict = edit.ChangeDict(page);
        if (!List(edit.Get, dict, shape, out var content).Exists(other => other.Start == picture.Start && other.End == picture.End && other.Name == picture.Name))
            throw new PdfFormatException("The page is not as it was.");
        if (made is { } reference)
        {
            // The resources may be shared with other pages, so this page gets its own.
            var resources = (PdfDict?)PdfValues.Clone(edit.Dict(Pages.Inherit(edit.Get, dict, "Resources"))) ?? new PdfDict();
            var list = (PdfDict?)PdfValues.Clone(edit.Dict(resources.Get("XObject"))) ?? new PdfDict();
            int number = 1;
            while (list.ContainsKey($"OddPicture{number}"))
                number++;
            list[$"OddPicture{number}"] = reference;
            resources["XObject"] = list;
            dict["Resources"] = resources;
            instead = instead.Replace("{0}", $"OddPicture{number}", StringComparison.Ordinal);
        }

        dict["Contents"] = edit.Add(PdfStream.Packed([.. content.AsSpan(0, (int)picture.Start), .. Encoding.ASCII.GetBytes(instead), .. content.AsSpan((int)picture.End)]));
    }
}
