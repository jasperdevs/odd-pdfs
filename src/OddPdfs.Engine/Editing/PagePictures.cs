using System.Text;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Editing;

/// <summary>A picture that is a part of the page.</summary>
/// <param name="Area">On the page as it is shown.</param>
public sealed record PagePicture(RectD Area, int Width, int Height)
{
    internal long Start { get; init; }
    internal long End { get; init; }
    internal double[] Matrix { get; init; } = [];
    internal string Name { get; init; } = "";
}

/// <summary>Takes out, replaces, and moves pictures that are a part of the page. Everything else on it stays as it is in the file.</summary>
public static class PagePictures
{
    public static IReadOnlyList<PagePicture> List(PdfFile file, PdfRef page, PageShape shape) => List(value => file.Resolve(value), file.Dict(page)!, shape, out _);

    private static List<PagePicture> List(Func<object?, object?> get, PdfDict page, PageShape shape, out byte[] content)
    {
        content = TextLines.Content(get, page);
        var found = new List<PagePicture>();
        var pictures = get((get(Pages.Inherit(get, page, "Resources")) as PdfDict)?.Get("XObject")) as PdfDict;
        var lexer = new Lexer(content);
        var values = new List<object?>();
        var before = new Stack<double[]>();
        double[] now = [1, 0, 0, 1, 0, 0];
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
                    return found;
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
                else if (word == "Do" && values is [PdfName name] && get(pictures?.Get(name.Value)) is PdfStream { Dict: var dict } && dict.IsName("Subtype", "Image"))
                {
                    PointD At(double x, double y) => shape.ToView(new PointD(x * now[0] + y * now[2] + now[4], x * now[1] + y * now[3] + now[5]));
                    PointD[] corners = [At(0, 0), At(1, 0), At(0, 1), At(1, 1)];
                    var area = new RectD(corners.Min(p => p.X), corners.Min(p => p.Y), corners.Max(p => p.X), corners.Max(p => p.Y));
                    if (!area.IsEmpty)
                        found.Add(new PagePicture(area, (int)PdfValues.Number(get(dict.Get("Width"))), (int)PdfValues.Number(get(dict.Get("Height")))) { Start = start, End = lexer.Position, Matrix = now, Name = name.Value });
                }

                values.Clear();
            }
        }
        catch (PdfFormatException)
        {
            return found;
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
