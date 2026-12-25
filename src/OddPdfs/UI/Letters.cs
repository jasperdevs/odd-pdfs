using System.Collections.Concurrent;
using OddPdfs.Engine.Editing;
using OddPdfs.Services;

namespace OddPdfs.UI;

/// <summary>
/// The outlines of text in any script, with the fonts of the system. They go into a PDF as shapes, so that what is
/// written with them looks the same everywhere, without putting a font into the file.
/// </summary>
internal static partial class Letters
{
    /// <summary>The handwriting that comes with the app, for typed signatures.</summary>
    public static readonly (string File, string Family)[] Handwriting = [("DancingScript.ttf", "Dancing Script"), ("Caveat.ttf", "Caveat")];

    private sealed class Shaper : ITextShaper
    {
        private readonly ConcurrentDictionary<(string, bool, bool, string), (string, double)?> _letters = new();

        public (string Path, double Width)? Letter(string family, bool isBold, bool isItalic, string letter) =>
            _letters.GetOrAdd((family, isBold, isItalic, letter), _ => InstalledLetter(family, isBold, isItalic, letter) is var (path, width) ? (path.Length == 0 ? "" : LetterPath.ToPdf(path, 0), width) : null);

        public double Measure(string line, double size, TextLook look = default) => Letters.Measure(line, null, size, look);
        public (double Above, double Line) LineOf(TextLook look) => Letters.LineOf(look);

        public string? Outline(string line, double size, TextLook look = default)
        {
            string path = OutlineOf(line, null, size, look);
            return path.Length == 0 ? null : LetterPath.ToPdf(path, 0);
        }
    }

    /// <summary>Lets the engine write what the fonts of PDF don't have.</summary>
    public static void Register() => Fields.Shaper = new Shaper();
}
