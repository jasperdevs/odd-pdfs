using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using OddPdfs.Engine.Format;
using StbImageSharp;

namespace OddPdfs.Engine.Editing;

/// <param name="Dpi">How sharp pictures stay at the size they are shown. 0 leaves all of them as they are.</param>
/// <param name="Quality">Of JPEG, up to 100.</param>
public sealed record SmallerOptions(double Dpi, int Quality)
{
    public static readonly SmallerOptions Lossless = new(0, 100), Light = new(220, 85), Medium = new(150, 75), Strong = new(100, 55);
}

/// <summary>Makes a file smaller: pictures that are sharper than anyone can see, things that are there twice, and what nobody uses.</summary>
public static class Smaller
{
    public static void Apply(PdfFile.Edit edit, SmallerOptions options, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        var file = edit.File;
        var pages = Pages.List(file);
        if (options.Dpi > 0)
        {
            var shown = new Dictionary<int, (double Width, double Height)>();
            foreach (var page in pages)
            {
                stop.ThrowIfCancellationRequested();
                PageContent.FindPictures(file, page, shown);
            }

            // A mask is as large as the picture it belongs to.
            foreach (var (number, size) in shown.ToList())
                if (file.Get(number) is PdfStream { Dict: var dict } && dict.Get("SMask") is PdfRef mask)
                    shown.TryAdd(mask.Number, size);
            var made = new ConcurrentDictionary<int, PdfStream>();
            int done = 0;
            // Pictures need much memory while they are open.
            Parallel.ForEach(shown, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount), CancellationToken = stop }, item =>
            {
                if (file.Get(item.Key) is PdfStream picture && Shrink(file, picture, item.Value.Width, item.Value.Height, options) is { } smaller)
                    made[item.Key] = smaller;
                progress?.Report(0.9 * Interlocked.Increment(ref done) / shown.Count);
            });
            foreach (var (number, picture) in made)
                edit.Set(new PdfRef(number), picture);
        }

        foreach (var page in pages)
        {
            if (edit.Dict(page) is not { } dict || !dict.ContainsKey("Thumb") && !dict.ContainsKey("PieceInfo"))
                continue;
            var changed = edit.ChangeDict(page);
            changed.Remove("Thumb");
            changed.Remove("PieceInfo");
        }

        edit.Catalog.Remove("PieceInfo");
        PackAll(edit, stop);
        progress?.Report(1);
    }

    private static PdfStream? Shrink(PdfFile file, PdfStream picture, double shownWidth, double shownHeight, SmallerOptions options)
    {
        var dict = picture.Dict;
        int width = (int)file.Number(dict.Get("Width")), height = (int)file.Number(dict.Get("Height"));
        // Black and white scans are small already, and would become larger.
        if (width < 16 || height < 16 || (long)width * height > 200_000_000 || file.Resolve(dict.Get("ImageMask")) is true || dict.ContainsKey("Decode") || dict.ContainsKey("Mask")
            || (int)file.Number(dict.Get("BitsPerComponent"), 8) != 8 || picture.Length < 8192)
            return null;
        byte[] pixels;
        int parts;
        try
        {
            var result = file.Decode(picture);
            if (result.Left is null)
            {
                (pixels, parts) = Open(file, dict, result.Data, width, height);
                if (parts == 0)
                    return null;
            }
            else if (result.Left == "DCTDecode" && Pictures.ReadJpeg(result.Data) is { Parts: 1 or 3 } about && about.Width == width && about.Height == height)
            {
                parts = about.Parts;
                pixels = ImageResult.FromMemory(result.Data, parts == 1 ? ColorComponents.Grey : ColorComponents.RedGreenBlue).Data;
            }
            else
                return null;
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
        {
            return null; // A picture that can't be opened stays as it is.
        }

        double dpi = Math.Max(width / Math.Max(1, shownWidth), height / Math.Max(1, shownHeight)) * 72;
        int newWidth = width, newHeight = height;
        if (dpi > options.Dpi * 1.2)
        {
            newWidth = Math.Max(8, (int)Math.Round(width * options.Dpi / dpi));
            newHeight = Math.Max(8, (int)Math.Round(height * options.Dpi / dpi));
            pixels = Resize(pixels, width, height, parts, newWidth, newHeight);
        }

        var about2 = new PdfDict(dict) { ["Width"] = (long)newWidth, ["Height"] = (long)newHeight, ["BitsPerComponent"] = 8L };
        about2.Remove("DecodeParms");
        PdfStream made;
        bool isMask = shownWidth > 0 && parts == 1 && !dict.ContainsKey("SMask") && file.Name(dict.Get("ColorSpace")) == "DeviceGray" && !dict.ContainsKey("Intent") && picture.Dict.IsName("Filter", "FlateDecode");
        if (isMask)
            made = Pictures.Pack(pixels, newWidth, newHeight, 1, about2);
        else
        {
            var jpeg = Pictures.ToJpeg(pixels, newWidth, newHeight, parts, options.Quality);
            int now = Pictures.ReadJpeg(jpeg)!.Parts;
            about2["Filter"] = new PdfName("DCTDecode");
            // Its own colors are still right when there are as many of them.
            if (now != parts || file.Array(dict.Get("ColorSpace")) is { } space && file.Name(space[0]) == "Indexed")
                about2["ColorSpace"] = new PdfName(now == 1 ? "DeviceGray" : "DeviceRGB");
            made = new PdfStream(about2, jpeg);
        }

        return made.Length < picture.Length * 0.9 ? made : null;
    }

    /// <summary>Gray or red, green and blue. Zero parts when the colors are of a kind that is left alone.</summary>
    private static (byte[] Pixels, int Parts) Open(PdfFile file, PdfDict dict, byte[] data, int width, int height)
    {
        int count = width * height;
        int Parts(object? space) => file.Resolve(space) switch
        {
            PdfName { Value: "DeviceGray" or "CalGray" } => 1,
            PdfName { Value: "DeviceRGB" or "CalRGB" } => 3,
            PdfArray { Count: >= 1 } array => file.Name(array[0]) switch
            {
                "ICCBased" when array.Count > 1 => file.Number(file.Dict(array[1])?.Get("N")) is 1 or 3 ? (int)file.Number(file.Dict(array[1])?.Get("N")) : 0,
                "CalGray" => 1,
                "CalRGB" => 3,
                _ => 0
            },
            _ => 0
        };
        var space = file.Resolve(dict.Get("ColorSpace"));
        if (space is PdfArray { Count: >= 4 } indexed && file.Name(indexed[0]) == "Indexed")
        {
            var colors = file.Resolve(indexed[3]) switch { PdfString text => text.Bytes, PdfStream stream => file.Unpack(stream), _ => [] };
            if (Parts(indexed[1]) != 3 || data.Length < count)
                return ([], 0);
            var pixels = new byte[count * 3];
            for (int i = 0; i < count; i++)
                for (int k = 0; k < 3; k++)
                    pixels[i * 3 + k] = data[i] * 3 + k < colors.Length ? colors[data[i] * 3 + k] : (byte)0;
            return (pixels, 3);
        }

        int parts = Parts(space);
        return parts > 0 && data.Length >= (long)count * parts ? (data, parts) : ([], 0);
    }

    /// <summary>Every new pixel is the average of all that it covers.</summary>
    internal static byte[] Resize(byte[] from, int width, int height, int parts, int newWidth, int newHeight)
    {
        var to = new byte[newWidth * newHeight * parts];
        double stepX = (double)width / newWidth, stepY = (double)height / newHeight;
        Parallel.For(0, newHeight, new ParallelOptions { MaxDegreeOfParallelism = 4 }, y =>
        {
            Span<double> sum = stackalloc double[4];
            double top = y * stepY, bottom = Math.Min(height, top + stepY);
            for (int x = 0; x < newWidth; x++)
            {
                double left = x * stepX, right = Math.Min(width, left + stepX), weight = 0;
                sum.Clear();
                for (int sy = (int)top; sy < bottom; sy++)
                {
                    double wy = Math.Min(sy + 1, bottom) - Math.Max(sy, top);
                    for (int sx = (int)left; sx < right; sx++)
                    {
                        double w = wy * (Math.Min(sx + 1, right) - Math.Max(sx, left));
                        weight += w;
                        int at = (sy * width + sx) * parts;
                        for (int k = 0; k < parts; k++)
                            sum[k] += from[at + k] * w;
                    }
                }

                for (int k = 0; k < parts; k++)
                    to[(y * newWidth + x) * parts + k] = (byte)Math.Clamp(sum[k] / weight + 0.5, 0, 255);
            }
        });
        return to;
    }

    /// <summary>Packs what is not packed, or packed the old way, and keeps only one of things that are the same.</summary>
    private static void PackAll(PdfFile.Edit edit, CancellationToken stop)
    {
        var first = new Dictionary<string, PdfRef>();
        var same = new Dictionary<int, PdfRef>();
        foreach (int number in edit.File.Numbers.ToList())
        {
            stop.ThrowIfCancellationRequested();
            var reference = new PdfRef(number);
            if (edit.Get(reference) is not PdfStream stream || stream.Dict.IsName("Type", "XRef") || stream.Dict.IsName("Type", "ObjStm") || stream.Length > 200_000_000)
                continue;
            var filter = edit.Get(stream.Dict.Get("Filter"));
            bool isOld = filter is null || filter is PdfArray { Count: 0 } || filter is PdfName { Value: "LZWDecode" or "ASCIIHexDecode" or "ASCII85Decode" or "RunLengthDecode" };
            if (isOld && !stream.Dict.IsName("Type", "Metadata") && stream.Length > 128)
            {
                try
                {
                    var about = new PdfDict(stream.Dict);
                    about.Remove("Filter");
                    about.Remove("DecodeParms");
                    var packed = PdfStream.Packed(Filters.Decode(stream, edit.Get).Data, about);
                    if (packed.Length < stream.Length)
                        edit.Set(reference, stream = packed);
                }
                catch (PdfFormatException)
                {
                    // It stays as it is.
                }
            }

            if (stream.Length < 64)
                continue;
            using var words = new MemoryStream();
            PdfWriter.Write(words, new PdfArray(stream.Dict.OrderBy(entry => entry.Key, StringComparer.Ordinal).SelectMany(entry => (object?[])[new PdfName(entry.Key), entry.Value])));
            string key = Convert.ToHexString(SHA256.HashData([.. words.ToArray(), .. SHA256.HashData(stream.ReadRaw())]));
            if (!first.TryAdd(key, reference))
                same[number] = first[key];
        }

        if (same.Count == 0)
            return;
        foreach (int number in edit.File.Numbers.ToList())
        {
            var value = edit.Get(new PdfRef(number));
            if (!same.ContainsKey(number) && Leads(value))
                edit.Set(new PdfRef(number), Turn(value));
        }

        bool Leads(object? value) => value switch
        {
            PdfRef reference => same.ContainsKey(reference.Number),
            PdfArray array => array.Any(Leads),
            PdfDict dict => dict.Values.Any(Leads),
            PdfStream stream => Leads(stream.Dict),
            _ => false
        };
        object? Turn(object? value)
        {
            switch (value)
            {
                case PdfRef reference:
                    return same.TryGetValue(reference.Number, out var other) ? other : reference;
                case PdfArray array:
                    return new PdfArray(array.Select(Turn));
                case PdfDict dict:
                    var copy = new PdfDict();
                    foreach (var (key, item) in dict)
                        copy[key] = Turn(item);
                    return copy;
                case PdfStream stream:
                    return stream.With((PdfDict)Turn(stream.Dict)!);
                default:
                    return value;
            }
        }
    }
}
