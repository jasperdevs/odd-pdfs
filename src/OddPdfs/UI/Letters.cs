using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using OddPdfs.Engine.Editing;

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
        public double Measure(string line, double size) => Letters.Measure(line, null, size);

        public string? Outline(string line, double size)
        {
            string path = OutlineOf(line, null, size);
            return path.Length == 0 ? null : ToPdf(path, 0);
        }
    }

    /// <summary>Lets the engine write what the fonts of PDF don't have.</summary>
    public static void Register() => Fields.Shaper = new Shaper();

    [GeneratedRegex(@"[MLHVCQZmlhvcqz]|-?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?")]
    private static partial Regex Word();

    /// <summary>The same path in the words of PDF, where up is larger.</summary>
    /// <param name="height">Where the top is, for a path that starts at the top.</param>
    public static string ToPdf(string path, double height)
    {
        var to = new StringBuilder();
        var words = Word().Matches(path);
        double x = 0, y = 0;
        char command = 'M';
        int at = 0;
        double Next() => double.Parse(words[at++].ValueSpan, CultureInfo.InvariantCulture);
        void Write(params double[] numbers)
        {
            for (int i = 0; i < numbers.Length; i++)
                to.Append((i % 2 == 0 ? numbers[i] : height - numbers[i]).ToString("0.###", CultureInfo.InvariantCulture)).Append(' ');
        }

        while (at < words.Count)
        {
            if (char.IsLetter(words[at].ValueSpan[0]))
                command = words[at++].ValueSpan[0];
            switch (command)
            {
                case 'M' or 'L':
                    (x, y) = (Next(), Next());
                    Write(x, y);
                    to.Append(command == 'M' ? "m\n" : "l\n");
                    command = 'L';
                    break;
                case 'H' or 'V':
                    if (command == 'H')
                        x = Next();
                    else
                        y = Next();
                    Write(x, y);
                    to.Append("l\n");
                    break;
                case 'C':
                    double ax = Next(), ay = Next(), bx = Next(), by = Next();
                    (x, y) = (Next(), Next());
                    Write(ax, ay, bx, by, x, y);
                    to.Append("c\n");
                    break;
                case 'Q':
                    // PDF only knows curves with two handles.
                    double qx = Next(), qy = Next(), ex = Next(), ey = Next();
                    Write(x + (qx - x) * 2 / 3, y + (qy - y) * 2 / 3, ex + (qx - ex) * 2 / 3, ey + (qy - ey) * 2 / 3, ex, ey);
                    (x, y) = (ex, ey);
                    to.Append("c\n");
                    break;
                case 'Z' or 'z':
                    to.Append("h\n");
                    break;
                default:
                    throw new FormatException("Only paths with fixed places are known.");
            }
        }

        return to.ToString();
    }

    /// <summary>The same path somewhere else. All its places are fixed, see <see cref="ToPdf"/>.</summary>
    public static string Move(string path, double right, double down)
    {
        var to = new StringBuilder();
        char command = 'M';
        int place = 0;
        foreach (Match word in Word().Matches(path))
        {
            if (char.IsLetter(word.ValueSpan[0]))
            {
                (command, place) = (word.ValueSpan[0], 0);
                to.Append(command);
                continue;
            }

            double by = command switch { 'H' => right, 'V' => down, _ => place++ % 2 == 0 ? right : down };
            to.Append((double.Parse(word.ValueSpan, CultureInfo.InvariantCulture) + by).ToString("0.###", CultureInfo.InvariantCulture)).Append(' ');
        }

        return to.ToString();
    }
}
