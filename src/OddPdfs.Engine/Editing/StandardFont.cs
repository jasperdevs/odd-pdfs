using System.Text;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Editing;

public enum LetterKind { Plain, Serif, Typewriter }

public enum TextSide { Left, Middle, Right }

/// <summary>How text of one's own looks, besides its color and size. A file says it as a font that every reader has.</summary>
public readonly record struct TextLook(LetterKind Kind = LetterKind.Plain, bool IsBold = false, TextSide Side = TextSide.Left);

/// <summary>Helvetica, which every reader has, for text in the languages of western Europe.</summary>
internal static class StandardFont
{
    /// <summary>The widths of the letters from space to ~, in thousandths, as Adobe published them.</summary>
    private static readonly short[] Widths =
    [
        278, 278, 355, 556, 556, 889, 667, 191, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 278, 278, 584, 584, 584, 556,
        1015, 667, 667, 722, 722, 667, 611, 778, 722, 278, 500, 667, 556, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 278, 278, 278, 469, 556,
        333, 556, 556, 500, 556, 556, 278, 556, 556, 222, 222, 500, 222, 833, 556, 556, 556, 556, 333, 500, 278, 556, 500, 722, 500, 500, 500, 334, 260, 334, 584
    ];

    private const string High = "\u20AC\0\u201A\u0192\u201E\u2026\u2020\u2021\u02C6\u2030\u0160\u2039\u0152\0\u017D\0\0\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u02DC\u2122\u0161\u203A\u0153\0\u017E\u0178";

    private static int Code(char c) => c is >= ' ' and <= '~' or >= '\u00A0' and <= '\u00FF' ? c : c != '\0' && High.IndexOf(c) is >= 0 and var at ? 0x80 + at : -1;
    public static bool CanWrite(string text) => text.All(c => c == '\n' || Code(c) >= 0);
    public static byte[] Encode(string text) => [.. text.Select(c => (byte)Math.Max(0, Code(c)))];

    /// <summary>For a letter of size 1.</summary>
    public static double Width(string text)
    {
        double sum = 0;
        foreach (char c in text)
        {
            // A letter with an accent is as wide as without.
            char plain = c > '~' ? c.ToString().Normalize(NormalizationForm.FormD)[0] : c;
            sum += plain is >= ' ' and <= '~' ? Widths[plain - ' '] : c is '\u2014' or '\u2026' or '\u2122' ? 1000 : 556;
        }

        return sum / 1000;
    }

    public static string NameOf(TextLook look) => look.Kind switch
    {
        LetterKind.Serif => look.IsBold ? "Times-Bold" : "Times-Roman",
        LetterKind.Typewriter => look.IsBold ? "Courier-Bold" : "Courier",
        _ => look.IsBold ? "Helvetica-Bold" : "Helvetica"
    };

    public static double Width(string text, TextLook look) => NameOf(look) is var name && name == "Helvetica" ? Width(text) : text.Sum(letter => Viewing.PdfView.StandardWidth(name, letter));

    public static PdfDict Helvetica() => Font(default);

    public static PdfDict Font(TextLook look) => new() { ["Type"] = new PdfName("Font"), ["Subtype"] = new PdfName("Type1"), ["BaseFont"] = new PdfName(NameOf(look)), ["Encoding"] = new PdfName("WinAnsiEncoding") };

    /// <summary>Whether a font of a form is one whose letters and widths are known here.</summary>
    public static bool IsUsable(Func<object?, object?> get, PdfDict font) =>
        get(font.Get("BaseFont")) is PdfName { Value: "Helvetica" or "Arial" or "ArialMT" } && get(font.Get("Encoding")) is PdfName { Value: "WinAnsiEncoding" } && !font.ContainsKey("FontDescriptor");
}
