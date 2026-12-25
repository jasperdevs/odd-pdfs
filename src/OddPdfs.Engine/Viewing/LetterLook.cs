using System.Runtime.InteropServices;

namespace OddPdfs.Engine.Viewing;

/// <summary>How the letters at a place look, as near as another font can come to it.</summary>
/// <param name="Color">Red, green, and blue, with red in front.</param>
/// <param name="Paper">What is behind them.</param>
public sealed record LetterLook(uint Color, uint Paper, bool IsBold, bool IsItalic, bool HasSerifs, bool IsFixed)
{
    public static readonly LetterLook Usual = new(0, 0xFFFFFF, false, false, false, false);
}

public sealed unsafe partial class PdfView
{
    /// <summary>How the text in this area looks.</summary>
    public LetterLook LookOf(int page, RectD area)
    {
        using (Pdfium.Enter())
        {
            var shape = GetShape(page);
            var look = LetterLook.Usual with { Paper = PaperOf(page, area) };
            nint text = Pdfium.FPDFText_LoadPage(Page(page));
            if (text == 0)
                return look;
            try
            {
                int count = Pdfium.FPDFText_CountChars(text);
                for (int i = 0; i < count; i++)
                {
                    Pdfium.RectF box;
                    if (Pdfium.FPDFText_GetUnicode(text, i) <= ' ' || Pdfium.FPDFText_GetLooseCharBox(text, i, &box) == 0 || !area.Contains(shape.ToView(new RectD(box.Left, Math.Min(box.Bottom, box.Top), box.Right, Math.Max(box.Bottom, box.Top))).Middle))
                        continue;
                    uint red, green, blue, alpha;
                    if (Pdfium.FPDFText_GetFillColor(text, i, &red, &green, &blue, &alpha) == 0)
                        red = green = blue = 0;
                    int flags = 0;
                    var name = stackalloc byte[256];
                    int length = (int)Pdfium.FPDFText_GetFontInfo(text, i, name, new CULong(256), &flags).Value;
                    string font = length is > 1 and <= 256 ? System.Text.Encoding.UTF8.GetString(name, length - 1) : "";
                    bool Has(params ReadOnlySpan<string> words)
                    {
                        foreach (string word in words)
                            if (font.Contains(word, StringComparison.OrdinalIgnoreCase))
                                return true;
                        return false;
                    }

                    // The flags of a font: 1 is one width for all, 2 is serifs, 64 is leaning, and 18 is always bold.
                    return look with
                    {
                        Color = red << 16 | green << 8 | blue,
                        IsBold = Has("bold", "black", "heavy") || (flags & 1 << 18) != 0 || Pdfium.FPDFText_GetFontWeight(text, i) >= 600,
                        IsItalic = Has("italic", "oblique") || (flags & 64) != 0,
                        HasSerifs = (flags & 2) != 0 || Has("times", "georgia", "garamond", "serif", "roman") && !Has("sans"),
                        IsFixed = (flags & 1) != 0 || Has("courier", "mono", "consolas")
                    };
                }

                return look;
            }
            finally
            {
                Pdfium.FPDFText_ClosePage(text);
            }
        }
    }

    /// <summary>A part of a page as a picture.</summary>
    /// <param name="scale">Pixels for each point.</param>
    public PageImage DrawPart(int page, RectD area, double scale)
    {
        scale = MostScale(GetShape(page), scale);
        int left = (int)Math.Floor(area.Left * scale), top = (int)Math.Floor(area.Top * scale), width = Math.Max(1, (int)Math.Ceiling(area.Right * scale) - left), height = Math.Max(1, (int)Math.Ceiling(area.Bottom * scale) - top);
        var pixels = new byte[checked(width * height * 4)];
        Draw(page, scale, left, top, width, height, pixels);
        return new PageImage(width, height, pixels);
    }

    /// <summary>The color that most of this area has. Behind text that is nearly always the paper.</summary>
    private uint PaperOf(int page, RectD area)
    {
        int width = Math.Clamp((int)area.Width, 1, 600), height = Math.Clamp((int)area.Height, 1, 200);
        var pixels = new byte[width * height * 4];
        if (!Draw(page, 1, (int)area.Left, (int)area.Top, width, height, pixels))
            return LetterLook.Usual.Paper;
        var often = new Dictionary<uint, int>();
        foreach (uint pixel in MemoryMarshal.Cast<byte, uint>(pixels))
            CollectionsMarshal.GetValueRefOrAddDefault(often, pixel & 0xFFFFFF, out _)++;
        return often.MaxBy(color => color.Value).Key;
    }
}
