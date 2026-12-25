using System.Globalization;
using System.Text;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Tests;

/// <summary>Files made for the tests, written by hand so that they don't depend on the code that is tested.</summary>
internal static class Samples
{
    /// <summary>Puts objects together: the first is the catalog. A trailer is written, or left out to have a broken file.</summary>
    public static byte[] Pdf(IReadOnlyList<string> objects, bool withTable = true, string trailer = "")
    {
        var text = new StringBuilder("%PDF-1.6\n%\u00E2\u00E3\u00CF\u00D3\n");
        var places = new List<int>();
        for (int i = 0; i < objects.Count; i++)
        {
            places.Add(text.Length);
            text.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        if (withTable)
        {
            int table = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
            foreach (int place in places)
                text.Append(CultureInfo.InvariantCulture, $"{place:D10} 00000 n \n");
            text.Append(CultureInfo.InvariantCulture, $"trailer\n<</Size {objects.Count + 1}/Root 1 0 R{trailer}>>\nstartxref\n{table}\n%%EOF\n");
        }

        return Encoding.Latin1.GetBytes(text.ToString());
    }

    public static string Stream(string content, string about = "") => $"<</Length {content.Length}{about}>>\nstream\n{content}\nendstream";

    /// <summary>Pages with one line of text each. The size and the font come from the list of pages, as in many real files.</summary>
    public static byte[] Pages(params string[] lines) => Pages(lines, "");

    public static byte[] Pages(string[] lines, string catalog, params string[] more)
    {
        var objects = new List<string>
        {
            $"<</Type/Catalog/Pages 2 0 R{catalog}>>",
            $"<</Type/Pages/Count {lines.Length}/Kids[{string.Join(' ', lines.Select((_, i) => $"{4 + i * 2} 0 R"))}]/MediaBox[0 0 400 300]/Resources<</Font<</F1 3 0 R>>>>>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>"
        };
        for (int i = 0; i < lines.Length; i++)
        {
            objects.Add($"<</Type/Page/Parent 2 0 R/Contents {5 + i * 2} 0 R>>");
            objects.Add(Stream($"BT /F1 24 Tf 40 200 Td ({lines[i]}) Tj ET"));
        }

        objects.AddRange(more);
        return Pdf(objects);
    }

    /// <summary>One page that is turned and cut off, which is where places go wrong first.</summary>
    public static byte[] Turned(int degrees) => Pdf(
    [
        "<</Type/Catalog/Pages 2 0 R>>",
        "<</Type/Pages/Count 1/Kids[4 0 R]>>",
        "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
        $"<</Type/Page/Parent 2 0 R/MediaBox[0 0 500 400]/CropBox[50 30 450 330]/Rotate {degrees}/Resources<</Font<</F1 3 0 R>>>>/Contents 5 0 R>>",
        Stream("BT /F1 24 Tf 100 200 Td (Turned) Tj ET")
    ]);

    public static byte[] Form() => Pdf(
    [
        "<</Type/Catalog/Pages 2 0 R/AcroForm<</Fields[6 0 R 7 0 R 8 0 R 11 0 R]/DA(/Helv 0 Tf 0 g)/DR<</Font<</Helv 3 0 R>>>>>>>>",
        "<</Type/Pages/Count 1/Kids[4 0 R]>>",
        "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
        "<</Type/Page/Parent 2 0 R/MediaBox[0 0 400 300]/Resources<</Font<</F1 3 0 R>>>>/Contents 5 0 R/Annots[6 0 R 7 0 R 9 0 R 10 0 R 11 0 R]>>",
        Stream("BT /F1 12 Tf 40 260 Td (Name) Tj ET"),
        "<</Type/Annot/Subtype/Widget/FT/Tx/T(name)/TU(Your name)/Rect[100 250 300 275]/F 4/MK<</BC[0 0 0]>>>>",
        "<</Type/Annot/Subtype/Widget/FT/Btn/T(agree)/Rect[100 200 120 220]/F 4/V/Off/AS/Off>>",
        "<</FT/Btn/Ff 49152/T(color)/V/Off/Kids[9 0 R 10 0 R]>>",
        "<</Type/Annot/Subtype/Widget/Parent 8 0 R/Rect[100 150 120 170]/F 4/AS/Off/AP<</N<</red 12 0 R/Off 13 0 R>>>>>>",
        "<</Type/Annot/Subtype/Widget/Parent 8 0 R/Rect[140 150 160 170]/F 4/AS/Off/AP<</N<</blue 12 0 R/Off 13 0 R>>>>>>",
        "<</Type/Annot/Subtype/Widget/FT/Ch/Ff 131072/T(size)/Opt[[(s)(Small)][(l)(Large)]]/V(s)/Rect[100 100 200 120]/F 4>>",
        Stream("1 0 0 rg 0 0 20 20 re f", "/Type/XObject/Subtype/Form/BBox[0 0 20 20]"),
        Stream("", "/Type/XObject/Subtype/Form/BBox[0 0 20 20]")
    ]);

    /// <summary>With a secret in all the places where one can be left behind.</summary>
    public const string Secret = "Zebrafish9";

    public static byte[] Secrets()
    {
        string hex = Convert.ToHexString(Encoding.ASCII.GetBytes(Secret));
        return Pdf(
        [
            $"<</Type/Catalog/Pages 2 0 R/Metadata 6 0 R/Outlines 7 0 R/Names<</EmbeddedFiles<</Names[({Secret}.txt) 9 0 R]>>/JavaScript<</Names[(a)<</S/JavaScript/JS(app.alert\\('{Secret}'\\))>>]>>>>/StructTreeRoot 11 0 R/MarkInfo<</Marked true>>/AcroForm<</Fields[13 0 R]>>>>",
            "<</Type/Pages/Count 2/Kids[4 0 R 14 0 R]/MediaBox[0 0 400 300]/Resources<</Font<</F1 3 0 R>>>>>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            "<</Type/Page/Parent 2 0 R/Contents 5 0 R/StructParents 0/Annots[13 0 R 16 0 R]>>",
            Stream($"BT /F1 24 Tf 40 200 Td (Code {Secret} stays) Tj ET BT /F1 24 Tf 40 100 Td (Public line) Tj ET BT 3 Tr /F1 24 Tf 45 200 Td <{hex}> Tj ET"),
            Stream($"<x:xmpmeta><rdf:li>{Secret}</rdf:li></x:xmpmeta>", "/Type/Metadata/Subtype/XML"),
            "<</Type/Outlines/First 8 0 R/Last 8 0 R/Count 1>>",
            $"<</Title(About {Secret})/Parent 7 0 R/Dest[4 0 R/Fit]>>",
            $"<</Type/Filespec/F({Secret}.txt)/EF<</F 10 0 R>>>>",
            Stream($"{Secret} attached", "/Type/EmbeddedFile"),
            "<</Type/StructTreeRoot/K 12 0 R>>",
            $"<</Type/StructElem/S/P/P 11 0 R/Pg 4 0 R/K 0/ActualText({Secret})>>",
            $"<</Type/Annot/Subtype/Widget/FT/Tx/T(field)/V({Secret})/Rect[40 195 300 225]/F 2>>",
            "<</Type/Page/Parent 2 0 R/Contents 15 0 R>>",
            Stream("BT /F1 24 Tf 40 200 Td (Second page) Tj ET"),
            $"<</Type/Annot/Subtype/Text/Contents(Note {Secret})/Rect[60 195 80 215]>>"
        ]) is var made ? Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(made).Replace("/Root 1 0 R", $"/Root 1 0 R/Info<</Title({Secret})/Author(Somebody)>>")) : [];
    }

    /// <summary>With the marks of a digital signature. It is not a real one, but looks like one to everybody who only counts them.</summary>
    public static byte[] Signed() => Pdf(
    [
        "<</Type/Catalog/Pages 2 0 R/AcroForm<</SigFlags 3/Fields[6 0 R 8 0 R]>>>>",
        "<</Type/Pages/Count 1/Kids[4 0 R]>>",
        "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
        "<</Type/Page/Parent 2 0 R/MediaBox[0 0 400 300]/Resources<</Font<</F1 3 0 R>>>>/Contents 5 0 R/Annots[6 0 R 8 0 R]>>",
        Stream("BT /F1 24 Tf 40 200 Td (Signed text) Tj ET"),
        "<</Type/Annot/Subtype/Widget/FT/Sig/T(Signature1)/V 7 0 R/Rect[0 0 0 0]/P 4 0 R/F 132>>",
        "<</Type/Sig/Filter/Adobe.PPKLite/SubFilter/adbe.pkcs7.detached/ByteRange[0 10 20 30]/Contents<00112233>>>",
        "<</Type/Annot/Subtype/Widget/FT/Tx/T(after)/Rect[40 40 200 60]/P 4 0 R/F 4>>"
    ]);

    /// <summary>A photo-like picture: soft colors with noise, which can't be packed well without losing something.</summary>
    public static byte[] Photo(int width, int height, int seed = 1)
    {
        var random = new Random(seed);
        var pixels = new byte[width * height * 3];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int at = (y * width + x) * 3, noise = random.Next(24);
                pixels[at] = (byte)(x * 200 / width + noise);
                pixels[at + 1] = (byte)(y * 200 / height + noise);
                pixels[at + 2] = (byte)((x + y) * 200 / (width + height) + noise);
            }

        return PictureWork.Jpeg(pixels, width, height, 3, 95);
    }

    public static PdfDocument Open(byte[] data, string? password = null) => PdfDocument.Open(new MemorySource(data), null, password);

    public static byte[] Bytes(this PdfDocument document)
    {
        using var output = new MemoryStream();
        document.Write(output);
        return output.ToArray();
    }

    public static string TextOf(this PdfDocument document, int page) => document.View.GetText(page).Text;
    public static string[] Texts(this PdfDocument document) => [.. Enumerable.Range(0, document.View.PageCount).Select(page => document.TextOf(page).Trim())];

    /// <summary>Everything in a file that can be read in any way: as it is, and with every part unpacked.</summary>
    public static byte[] Everything(byte[] data)
    {
        using var all = new MemoryStream();
        all.Write(data);
        var file = PdfFile.Load(new MemorySource(data));
        foreach (int number in file.Numbers)
            if (file.Get(number) is PdfStream stream && file.Decode(stream) is { Left: null } result)
                all.Write(result.Data);
        return all.ToArray();
    }

    public static bool Has(byte[] data, string text) =>
        data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(text)) >= 0
        || data.AsSpan().IndexOf(Encoding.BigEndianUnicode.GetBytes(text)) >= 0
        || data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(Convert.ToHexString(Encoding.ASCII.GetBytes(text)))) >= 0;

    /// <summary>The color in the middle of an area of a page, as red, green and blue.</summary>
    public static (int R, int G, int B) ColorAt(this PdfDocument document, int page, double x, double y)
    {
        var image = document.View.DrawPage(page, 2);
        int at = ((int)(y * 2) * image.Width + (int)(x * 2)) * 4;
        return (image.Pixels[at + 2], image.Pixels[at + 1], image.Pixels[at]);
    }

    /// <summary>How many pixels in an area are clearly not white.</summary>
    public static int InkIn(this PdfDocument document, int page, RectD area)
    {
        var image = document.View.DrawPage(page, 2);
        int count = 0;
        for (int y = Math.Max(0, (int)(area.Top * 2)); y < Math.Min(image.Height, area.Bottom * 2); y++)
            for (int x = Math.Max(0, (int)(area.Left * 2)); x < Math.Min(image.Width, area.Right * 2); x++)
            {
                int at = (y * image.Width + x) * 4;
                if (image.Pixels[at] + image.Pixels[at + 1] + image.Pixels[at + 2] < 600)
                    count++;
            }

        return count;
    }
}

/// <summary>Pages for the tests of what is on them. Places are counted from the top.</summary>
internal sealed class Sheet
{
    public const int Width = 595, Height = 842;
    private readonly StringBuilder _content = new();
    private readonly List<string> _links = [];

    /// <param name="font">F1 is normal, F2 bold, F3 slanted, F4 Hebrew, and F5 has letters that are none.</param>
    public Sheet Text(double size, double x, double y, string text, string font = "F1") => Draw(FormattableString.Invariant($"0 g BT /{font} {size} Tf 1 0 0 1 {x} {Height - y} Tm ({text.Replace("(", "\\(").Replace(")", "\\)")}) Tj ET"));

    public Sheet Draw(string content)
    {
        _content.Append(content).Append('\n');
        return this;
    }

    public Sheet Grid(int x, int y, int[] columns, int[] rows)
    {
        for (int i = 0, at = y; i <= rows.Length; at += i < rows.Length ? rows[i] : 0, i++)
            Draw(FormattableString.Invariant($"0 G 0.7 w {x} {Height - at} m {x + columns.Sum()} {Height - at} l S"));
        for (int i = 0, at = x; i <= columns.Length; at += i < columns.Length ? columns[i] : 0, i++)
            Draw(FormattableString.Invariant($"{at} {Height - y} m {at} {Height - y - rows.Sum()} l S"));
        return this;
    }

    public Sheet Photo(int x, int y, int width, int height) => Draw($"q {width} 0 0 {height} {x} {Height - y - height} cm /Photo Do Q");

    public Sheet Link(int left, int top, int right, int bottom, string address)
    {
        _links.Add($"<</Type/Annot/Subtype/Link/Rect[{left} {Height - bottom} {right} {Height - top}]/Border[0 0 0]/A<</S/URI/URI({address})>>>>");
        return this;
    }

    public byte[] Pdf() => Pdf(this);

    public static byte[] Pdf(params Sheet[] sheets)
    {
        string Letters(IEnumerable<(int Code, string Hex)> letters) => Samples.Stream($"/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CMapName /X def /CMapType 2 def 1 begincodespacerange <00> <FF> endcodespacerange {letters.Count()} beginbfchar {string.Join(' ', letters.Select(letter => $"<{letter.Code:X2}> <{letter.Hex}>"))} endbfchar endcmap end end");
        byte[] photo = Samples.Photo(200, 280);
        var objects = new List<string>
        {
            "<</Type/Catalog/Pages 2 0 R>>",
            $"<</Type/Pages/Count {sheets.Length}/Kids[{string.Join(' ', sheets.Select((_, i) => $"{11 + i * 2} 0 R"))}]/MediaBox[0 0 {Width} {Height}]/Resources<</Font<</F1 3 0 R/F2 4 0 R/F3 5 0 R/F4 6 0 R/F5 7 0 R>>/XObject<</Photo 10 0 R>>>>>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica-Bold/Encoding/WinAnsiEncoding>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica-Oblique/Encoding/WinAnsiEncoding>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding/ToUnicode 8 0 R>>",
            "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding/ToUnicode 9 0 R>>",
            Letters(Enumerable.Range(0, 27).Select(i => ('A' + i, (0x05D0 + i).ToString("X4", CultureInfo.InvariantCulture))).Append((' ', "0020"))),
            Letters([('A', "0007"), ('B', "FFFE"), ('C', "D83D"), ('D', "0044")]),
            Samples.Stream(Encoding.Latin1.GetString(photo), "/Type/XObject/Subtype/Image/Width 200/Height 280/ColorSpace/DeviceRGB/BitsPerComponent 8/Filter/DCTDecode")
        };
        for (int i = 0; i < sheets.Length; i++)
        {
            objects.Add($"<</Type/Page/Parent 2 0 R/Contents {12 + i * 2} 0 R{(sheets[i]._links.Count > 0 ? $"/Annots[{string.Join(' ', sheets[i]._links)}]" : "")}>>");
            objects.Add(Samples.Stream(sheets[i]._content.ToString()));
        }

        return Samples.Pdf(objects);
    }
}
