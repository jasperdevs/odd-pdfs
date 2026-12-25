using System.Text.Json;
using System.Text.Json.Serialization;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Services;

/// <summary>One of someone's signatures: lines they drew, letters, or the ink of a photo.</summary>
public sealed class Signature
{
    [JsonIgnore]
    public string File { get; set; } = "";

    /// <summary>In a space from 0,0 to 1,1.</summary>
    public double[][]? Strokes { get; set; }

    /// <summary>How thick the pen was, for a height of 1.</summary>
    public double Pen { get; set; }

    /// <summary>Letters as shapes, in a space of <see cref="Width"/> and <see cref="Height"/> that starts at the top.</summary>
    public string? Path { get; set; }

    /// <summary>A PNG that can be seen through where no ink is.</summary>
    public byte[]? Picture { get; set; }

    public double Width { get; set; } = 1;
    public double Height { get; set; } = 1;
    public string Color { get; set; } = "#1A1A1A";

    [JsonIgnore]
    public double Ratio => Height / Math.Max(1e-6, Width);

    /// <summary>How wide it is on a page unless somebody says something else. One that is tall is not as wide.</summary>
    [JsonIgnore]
    public double UsualWidth => Ratio > 0.8 ? 150 * 0.8 / Ratio : 150;

    public IReadOnlyList<IReadOnlyList<PointD>> Lines() => [.. (Strokes ?? []).Select(stroke => (IReadOnlyList<PointD>)[.. Enumerable.Range(0, stroke.Length / 2).Select(i => new PointD(stroke[2 * i], stroke[2 * i + 1]))])];

    /// <summary>Of a photo or another picture. The paper is taken away.</summary>
    /// <returns>Null when there is no ink in it, or when it is no picture.</returns>
    public static Signature? OfPhoto(byte[] data) =>
        Pictures.Read(data) is { } read && SignaturePhoto.Clean(Pictures.Shrink(Pictures.Turn(read, Pictures.TurnOf(data)), 1600)) is { } ink
            ? new Signature { Picture = Pictures.ToPng(ink), Width = ink.Width, Height = ink.Height } : null;

    /// <param name="name">What programs call it, such as "Signature".</param>
    public PdfRef Put(PdfFile.Edit edit, PdfRef page, PageShape shape, RectD area, string name, string author)
    {
        var ink = OddPdfs.Commands.Colors.Read(Color) ?? new Ink(26, 26, 26);
        if (Strokes is not null)
            return Notes.StampDrawing(edit, page, shape, area, Lines(), ink, Pen, name, author);
        if (Path is { } path)
            return Notes.StampPath(edit, page, shape, area, LetterPath.ToPdf(path, Height), Width, Height, ink, name, author);
        var picture = Pictures.Add(edit, Picture!) ?? throw new PdfFormatException("The picture can't be read.");
        return Notes.Stamp(edit, page, shape, area, picture.Reference, name, author);
    }
}

[JsonSerializable(typeof(Signature))]
internal sealed partial class SignatureJson : JsonSerializerContext;

/// <summary>The signatures that were kept. They are only on this computer, in the folder of the settings.</summary>
/// <param name="warn">Told what went wrong with one of them, and never what is in it.</param>
internal sealed class SignatureFolder(string folder, Action<string, string>? warn = null)
{
    private const int Most = 12;

    public IReadOnlyList<Signature> List()
    {
        var found = new List<Signature>();
        try
        {
            if (!Directory.Exists(folder))
                return found;
            foreach (string file in Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal).Take(Most))
            {
                try
                {
                    if (JsonSerializer.Deserialize(File.ReadAllBytes(file), SignatureJson.Default.Signature) is { } signature && (signature.Strokes ?? (object?)signature.Path ?? signature.Picture) is not null)
                    {
                        signature.File = file;
                        found.Add(signature);
                    }
                }
                catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
                {
                    warn?.Invoke("signatures.read", ex.GetType().Name);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warn?.Invoke("signatures.list", ex.GetType().Name);
        }

        return found;
    }

    /// <exception cref="IOException" />
    /// <exception cref="UnauthorizedAccessException" />
    public void Add(Signature signature)
    {
        Directory.CreateDirectory(folder);
        signature.File = Path.Combine(folder, $"{DateTime.UtcNow:yyyyMMddHHmmssfff}.json");
        File.WriteAllBytes(signature.File, JsonSerializer.SerializeToUtf8Bytes(signature, SignatureJson.Default.Signature));
    }
}
