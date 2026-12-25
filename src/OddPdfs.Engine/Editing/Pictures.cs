using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using StbImageSharp;

namespace OddPdfs.Engine.Editing;

public enum PictureSheet { SameAsPicture, A4, Letter }

/// <summary>Pictures in a PDF, and PDFs as pictures.</summary>
public static class Pictures
{
    /// <summary>A picture that is not packed: red, green, blue and how solid it is, one byte each.</summary>
    public sealed record Raw(int Width, int Height, byte[] Rgba, double Dpi = 0);

    /// <summary>Opens other kinds of pictures than JPEG, PNG, BMP and GIF. Set by the app, which has what the system knows.</summary>
    public static Func<byte[], Raw?>? OtherKinds { get; set; }

    /// <summary>Puts a picture into the file, once, to be shown anywhere. A JPEG stays exactly as it is.</summary>
    /// <returns>Null when it is no picture.</returns>
    public static (PdfRef Reference, int Width, int Height, int Turn, double Dpi)? Add(PdfFile.Edit edit, byte[] picture)
    {
        if (picture is [0xFF, 0xD8, ..] && ReadJpeg(picture) is { } jpeg)
        {
            var dict = About(jpeg.Width, jpeg.Height, jpeg.Parts switch { 1 => "DeviceGray", 4 => "DeviceCMYK", _ => "DeviceRGB" });
            dict["Filter"] = new PdfName("DCTDecode");
            // Photoshop writes these with 0 for full ink.
            if (jpeg.Parts == 4 && jpeg.IsAdobe)
                dict["Decode"] = PdfArray.Of(1L, 0L, 1L, 0L, 1L, 0L, 1L, 0L);
            return (edit.Add(new PdfStream(dict, picture)), jpeg.Width, jpeg.Height, jpeg.Turn, jpeg.Dpi);
        }

        var raw = Read(picture);
        return raw is null ? null : (Add(edit, raw), raw.Width, raw.Height, 0, raw.Dpi);
    }

    /// <summary>Opens a picture of any kind that is known here. Null when it is none.</summary>
    public static Raw? Read(byte[] picture)
    {
        try
        {
            var read = ImageResult.FromMemory(picture, ColorComponents.RedGreenBlueAlpha);
            return new Raw(read.Width, read.Height, read.Data, PngDpi(picture));
        }
        catch (Exception)
        {
            return OtherKinds?.Invoke(picture);
        }
    }

    internal static PdfDict About(int width, int height, string colors) => new()
    {
        ["Type"] = new PdfName("XObject"),
        ["Subtype"] = new PdfName("Image"),
        ["Width"] = (long)width,
        ["Height"] = (long)height,
        ["ColorSpace"] = new PdfName(colors),
        ["BitsPerComponent"] = 8L
    };

    public static PdfRef Add(PdfFile.Edit edit, Raw picture)
    {
        int count = picture.Width * picture.Height;
        bool gray = true, solid = true;
        for (int i = 0; i < count * 4 && (gray || solid); i += 4)
        {
            gray &= picture.Rgba[i] == picture.Rgba[i + 1] && picture.Rgba[i] == picture.Rgba[i + 2];
            solid &= picture.Rgba[i + 3] == 255;
        }

        int parts = gray ? 1 : 3;
        var colors = new byte[(long)count * parts];
        for (int i = 0; i < count; i++)
            for (int k = 0; k < parts; k++)
                colors[i * parts + k] = picture.Rgba[i * 4 + k];
        var dict = About(picture.Width, picture.Height, gray ? "DeviceGray" : "DeviceRGB");
        if (!solid)
        {
            var mask = new byte[count];
            for (int i = 0; i < count; i++)
                mask[i] = picture.Rgba[i * 4 + 3];
            dict["SMask"] = edit.Add(Pack(mask, picture.Width, picture.Height, 1, About(picture.Width, picture.Height, "DeviceGray")));
        }

        return edit.Add(Pack(colors, picture.Width, picture.Height, parts, dict));
    }

    /// <summary>Without losing anything. Each row says how it differs from what is around it, as in a PNG.</summary>
    internal static PdfStream Pack(byte[] pixels, int width, int height, int parts, PdfDict dict)
    {
        int rowLength = width * parts;
        var rows = new byte[(long)(rowLength + 1) * height];
        Parallel.For(0, height, () => new byte[4][], (y, _, tries) =>
        {
            for (int i = 0; i < 4; i++)
                tries[i] ??= new byte[rowLength];
            var row = pixels.AsSpan(y * rowLength, rowLength);
            var above = y > 0 ? pixels.AsSpan((y - 1) * rowLength, rowLength) : default;
            long least = long.MaxValue;
            int best = 0;
            for (int kind = 0; kind < 4; kind++)
            {
                long sum = 0;
                var tried = tries[kind];
                for (int i = 0; i < rowLength && sum < least; i++)
                {
                    int left = i >= parts ? row[i - parts] : 0, up = y > 0 ? above[i] : 0, upLeft = y > 0 && i >= parts ? above[i - parts] : 0;
                    int guess = kind switch { 0 => 0, 1 => left, 2 => up, _ => Closest(left, up, upLeft) };
                    tried[i] = (byte)(row[i] - guess);
                    sum += tried[i] < 128 ? tried[i] : 256 - tried[i];
                }

                if (sum < least)
                    (least, best) = (sum, kind);
            }

            int to = y * (rowLength + 1);
            rows[to] = (byte)(best == 3 ? 4 : best);
            tries[best].CopyTo(rows, to + 1);
            return tries;
        }, _ => { });
        dict["Filter"] = new PdfName("FlateDecode");
        dict["DecodeParms"] = new PdfDict { ["Predictor"] = 15L, ["Colors"] = (long)parts, ["BitsPerComponent"] = 8L, ["Columns"] = (long)width };
        return new PdfStream(dict, Filters.Deflate(rows, System.IO.Compression.CompressionLevel.Optimal));
    }

    private static int Closest(int left, int up, int upLeft)
    {
        int guess = left + up - upLeft, a = Math.Abs(guess - left), b = Math.Abs(guess - up), c = Math.Abs(guess - upLeft);
        return a <= b && a <= c ? left : b <= c ? up : upLeft;
    }

    /// <summary>A new page with this picture on it.</summary>
    public static PdfRef? AddPage(PdfFile.Edit edit, byte[] picture, PictureSheet sheet = PictureSheet.SameAsPicture)
    {
        if (Add(edit, picture) is not var (reference, width, height, turn, dpi))
            return null;
        // Without a word about its size, a picture is as large as on a normal screen, but not larger than a sheet of paper needs.
        double points = 72 / (dpi is >= 30 and <= 2400 ? dpi : 96), w = width * points, h = height * points;
        bool lies = turn is 90 or 270;
        double pageWidth, pageHeight, x = 0, y = 0;
        if (sheet == PictureSheet.SameAsPicture)
        {
            double shrink = Math.Min(1, 1190 / Math.Max(w, h));
            (w, h) = (Math.Max(3, w * shrink), Math.Max(3, h * shrink));
            (pageWidth, pageHeight) = (w, h);
        }
        else
        {
            var (paperWidth, paperHeight) = sheet == PictureSheet.A4 ? (595.28, 841.89) : (612d, 792d);
            // The paper lies when the picture does, as it is seen.
            bool wide = lies ? h > w : w > h;
            (pageWidth, pageHeight) = wide != lies ? (paperHeight, paperWidth) : (paperWidth, paperHeight);
            const double margin = 28;
            double fit = Math.Min((pageWidth - margin * 2) / w, (pageHeight - margin * 2) / h);
            (w, h) = (w * fit, h * fit);
            (x, y) = ((pageWidth - w) / 2, (pageHeight - h) / 2);
        }

        var page = Pages.AddBlank(edit, pageWidth, pageHeight);
        var dict = edit.ChangeDict(page);
        dict["Resources"] = new PdfDict { ["XObject"] = new PdfDict { ["Picture"] = reference } };
        dict["Contents"] = edit.Add(new PdfStream([], System.Text.Encoding.ASCII.GetBytes($"q {PdfWriter.Format(w)} 0 0 {PdfWriter.Format(h)} {PdfWriter.Format(x)} {PdfWriter.Format(y)} cm /Picture Do Q")));
        if (turn != 0)
            dict["Rotate"] = (long)turn;
        return page;
    }

    /// <summary>How far to turn it to the right so that it is upright, as the camera noted it.</summary>
    public static int TurnOf(byte[] picture) => picture is [0xFF, 0xD8, ..] ? ReadJpeg(picture)?.Turn ?? 0 : 0;

    public static Raw Turn(Raw picture, int degrees)
    {
        if (degrees % 360 == 0)
            return picture;
        var (width, height) = degrees % 180 == 0 ? (picture.Width, picture.Height) : (picture.Height, picture.Width);
        var from = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(picture.Rgba);
        var pixels = new byte[picture.Rgba.Length];
        var to = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(pixels.AsSpan());
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var (fromX, fromY) = degrees switch { 90 => (y, picture.Height - 1 - x), 180 => (picture.Width - 1 - x, picture.Height - 1 - y), _ => (picture.Width - 1 - y, x) };
                to[y * width + x] = from[fromY * picture.Width + fromX];
            }

        return new Raw(width, height, pixels, picture.Dpi);
    }

    /// <param name="longest">What the longer side may be.</param>
    public static Raw Shrink(Raw picture, int longest)
    {
        double scale = (double)longest / Math.Max(picture.Width, picture.Height);
        if (scale >= 1)
            return picture;
        int width = Math.Max(1, (int)(picture.Width * scale)), height = Math.Max(1, (int)(picture.Height * scale));
        return new Raw(width, height, Smaller.Resize(picture.Rgba, picture.Width, picture.Height, 4, width, height), picture.Dpi * scale);
    }

    // Reading what a picture says about itself

    internal sealed record Jpeg(int Width, int Height, int Parts, bool IsAdobe, int Turn, double Dpi);

    internal static Jpeg? ReadJpeg(byte[] data)
    {
        bool adobe = false;
        int turn = 0;
        double dpi = 0;
        for (int at = 2; at + 9 < data.Length;)
        {
            if (data[at] != 0xFF)
            {
                at++;
                continue;
            }

            int kind = data[at + 1];
            if (kind is 0xFF or 0 or 1 or (>= 0xD0 and <= 0xD9))
            {
                at += kind == 0xFF ? 1 : 2;
                continue;
            }

            int length = data[at + 2] << 8 | data[at + 3], body = at + 4;
            if (length < 2 || at + 2 + length > data.Length)
                return null;
            var part = data.AsSpan(body, length - 2);
            if (kind is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                // Only the kinds that PDF knows.
                if (kind is not (0xC0 or 0xC1 or 0xC2) || part.Length < 6 || part[0] != 8 || part[5] is not (1 or 3 or 4))
                    return null;
                return new Jpeg(part[3] << 8 | part[4], part[1] << 8 | part[2], part[5], adobe, turn, dpi);
            }

            if (kind == 0xEE && part.StartsWith("Adobe"u8))
                adobe = true;
            else if (kind == 0xE0 && part.StartsWith("JFIF\0"u8) && part.Length >= 12)
                dpi = (part[8] << 8 | part[9]) * part[7] switch { 1 => 1, 2 => 2.54, _ => 0 };
            else if (kind == 0xE1 && part.StartsWith("Exif\0\0"u8))
                turn = ReadTurn(part[6..]);
            at += 2 + length;
        }

        return null;
    }

    private static int ReadTurn(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 14)
            return 0;
        bool little = tiff[0] == 'I';
        int Two(ReadOnlySpan<byte> data, int at) => at + 1 >= data.Length ? 0 : little ? data[at] | data[at + 1] << 8 : data[at] << 8 | data[at + 1];
        int Four(ReadOnlySpan<byte> data, int at) => little ? Two(data, at) | Two(data, at + 2) << 16 : Two(data, at) << 16 | Two(data, at + 2);
        int list = Four(tiff, 4);
        if (list < 8 || list > tiff.Length - 2)
            return 0;
        for (int i = 0, count = Two(tiff, list); i < count && list + 2 + i * 12 + 12 <= tiff.Length; i++)
            if (Two(tiff, list + 2 + i * 12) == 0x112)
                return Two(tiff, list + 2 + i * 12 + 8) switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
        return 0;
    }

    private static double PngDpi(byte[] data)
    {
        if (data is not [0x89, (byte)'P', (byte)'N', (byte)'G', ..])
            return 0;
        for (long at = 8; at + 21 <= data.Length;)
        {
            int length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan((int)at));
            var kind = data.AsSpan((int)at + 4, 4);
            if (kind.SequenceEqual("pHYs"u8))
                return data[at + 16] == 1 ? System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan((int)at + 8)) * 0.0254 : 0;
            if (length < 0 || kind.SequenceEqual("IDAT"u8))
                return 0;
            at += 12L + length;
        }

        return 0;
    }

    // Writing pictures

    public static byte[] ToPng(PageImage image)
    {
        using var output = new MemoryStream();
        new StbImageWriteSharp.ImageWriter().WritePng(Rgb(image), image.Width, image.Height, StbImageWriteSharp.ColorComponents.RedGreenBlue, output);
        return output.ToArray();
    }

    /// <summary>With what can be seen through.</summary>
    public static byte[] ToPng(Raw picture)
    {
        using var output = new MemoryStream();
        new StbImageWriteSharp.ImageWriter().WritePng(picture.Rgba, picture.Width, picture.Height, StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, output);
        return output.ToArray();
    }

    public static byte[] ToJpeg(PageImage image, int quality = 90) => ToJpeg(Rgb(image), image.Width, image.Height, 3, quality);

    internal static byte[] ToJpeg(byte[] pixels, int width, int height, int parts, int quality)
    {
        using var output = new MemoryStream();
        new StbImageWriteSharp.ImageWriter().WriteJpg(pixels, width, height, parts == 1 ? StbImageWriteSharp.ColorComponents.Grey : StbImageWriteSharp.ColorComponents.RedGreenBlue, output, quality);
        return output.ToArray();
    }

    internal static byte[] Rgb(PageImage image)
    {
        var rgb = new byte[image.Width * image.Height * 3];
        for (int from = 0, to = 0; to < rgb.Length; from += 4, to += 3)
            (rgb[to], rgb[to + 1], rgb[to + 2]) = (image.Pixels[from + 2], image.Pixels[from + 1], image.Pixels[from]);
        return rgb;
    }
}
