using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using StbImageSharp;

namespace OddPdfs.Engine.Tests;

/// <summary>The Rust engine gives the same pictures as the C# code that it took over from.</summary>
public class PictureWorkTests
{
    private static byte[] Photo(int width, int height, int parts)
    {
        var random = new Random(7);
        var pixels = new byte[width * height * parts];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                for (int k = 0; k < parts; k++)
                    pixels[(y * width + x) * parts + k] = (byte)Math.Clamp(120 + 90 * Math.Sin(x / 40.0 + k) + 40 * Math.Cos(y / 25.0) + random.Next(-6, 7), 0, 255);
        return pixels;
    }

    private static byte[] OldJpeg(byte[] pixels, int width, int height, int parts, int quality)
    {
        using var output = new MemoryStream();
        new StbImageWriteSharp.ImageWriter().WriteJpg(pixels, width, height, parts == 1 ? StbImageWriteSharp.ColorComponents.Grey : StbImageWriteSharp.ColorComponents.RedGreenBlue, output, quality);
        return output.ToArray();
    }

    private static byte[] OldResize(byte[] from, int width, int height, int parts, int newWidth, int newHeight)
    {
        var to = new byte[newWidth * newHeight * parts];
        double stepX = (double)width / newWidth, stepY = (double)height / newHeight;
        for (int y = 0; y < newHeight; y++)
            for (int x = 0; x < newWidth; x++)
                for (int k = 0; k < parts; k++)
                {
                    double sum = 0, weight = 0, top = y * stepY, bottom = Math.Min(height, top + stepY), left = x * stepX, right = Math.Min(width, left + stepX);
                    for (int sy = (int)top; sy < bottom; sy++)
                        for (int sx = (int)left; sx < right; sx++)
                        {
                            double w = (Math.Min(sy + 1, bottom) - Math.Max(sy, top)) * (Math.Min(sx + 1, right) - Math.Max(sx, left));
                            weight += w;
                            sum += from[(sy * width + sx) * parts + k] * w;
                        }

                    to[(y * newWidth + x) * parts + k] = (byte)Math.Clamp(sum / weight + 0.5, 0, 255);
                }

        return to;
    }

    private static byte[] Open(byte[] picture, int parts) => ImageResult.FromMemory(picture, parts switch { 1 => ColorComponents.Grey, 3 => ColorComponents.RedGreenBlue, _ => ColorComponents.RedGreenBlueAlpha }).Data;

    private static double Apart(byte[] a, byte[] b)
    {
        Assert.Equal(a.Length, b.Length);
        return a.Zip(b, (x, y) => Math.Abs(x - y)).Average();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void PacksWithoutLosingAnything(int parts)
    {
        var pixels = Photo(701, 903, parts);
        var packed = Pictures.Pack(pixels, 701, 903, parts, new PdfDict());
        Assert.Equal(pixels, Filters.Decode(packed, value => value).Data);
        Assert.True(packed.Length < pixels.Length);
        Assert.Equal(pixels, Open(PictureWork.Png(pixels, 701, 903, parts), parts));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void MakesPicturesSmallerAsBefore(int parts)
    {
        var pixels = Photo(640, 480, parts);
        foreach (var (width, height) in new[] { (320, 240), (333, 251), (61, 479), (8, 8) })
        {
            var old = OldResize(pixels, 640, 480, parts, width, height);
            var made = PictureWork.Resize(pixels, 640, 480, parts, width, height);
            Assert.Equal(old.Length, made.Length);
            Assert.All(old.Zip(made), pair => Assert.InRange(pair.First - pair.Second, -1, 1));
        }
    }

    [Theory]
    [InlineData(1, 55)]
    [InlineData(1, 90)]
    [InlineData(3, 55)]
    [InlineData(3, 75)]
    [InlineData(3, 92)]
    public void WritesPhotosAsGoodAndAsSmallAsBefore(int parts, int quality)
    {
        var pixels = Photo(640, 480, parts);
        byte[] old = OldJpeg(pixels, 640, 480, parts, quality), made = PictureWork.Jpeg(pixels, 640, 480, parts, quality);
        Assert.True(made.Length <= old.Length * 1.02, $"{old.Length} -> {made.Length}");
        double oldLoss = Apart(pixels, Open(old, parts)), loss = Apart(pixels, Open(made, parts));
        Assert.True(loss <= oldLoss + 0.5, $"{oldLoss} -> {loss}");

        var source = OldJpeg(pixels, 640, 480, parts, 95);
        var photo = PictureWork.Photo(source, 640, 480, parts, 400, 300, quality)!;
        var oldPhoto = OldJpeg(OldResize(Open(source, parts), 640, 480, parts, 400, 300), 400, 300, parts, quality);
        Assert.True(Apart(Open(oldPhoto, parts), Open(photo, parts)) < 3);
        Assert.Equal(parts, Pictures.ReadJpeg(photo)!.Parts);
    }

    [Fact]
    public void PhotosThatAreNotWhatWasSaidGiveNothing()
    {
        var source = OldJpeg(Photo(64, 48, 3), 64, 48, 3, 90);
        Assert.NotNull(PictureWork.Photo(source, 64, 48, 3, 32, 24, 75));
        Assert.Null(PictureWork.Photo(source, 65, 48, 3, 32, 24, 75));
        Assert.Null(PictureWork.Photo([1, 2, 3], 64, 48, 3, 32, 24, 75));
        Assert.Throws<Odd.Core.EngineException>(() => PictureWork.Pack(new byte[10], 64, 48, 3));
    }

    [Fact]
    public void APageIsExactUnlessAPhotoIsMuchSmaller()
    {
        var text = new byte[1000 * 1400 * 4];
        Array.Fill(text, (byte)255);
        text.AsSpan(400_000, 9000).Clear();
        var (data, parts, isPhoto) = PictureWork.Page(text, 1000, 1400);
        Assert.Equal((1, false), (parts, isPhoto));
        var gray = Filters.Decode(new PdfStream(new PdfDict { ["Filter"] = new PdfName("FlateDecode"), ["DecodeParms"] = Pictures.Rows(1000, 1) }, data), value => value).Data;
        Assert.Equal(Enumerable.Range(0, gray.Length).Select(i => text[i * 4]), gray);

        var photo = Photo(1000, 1400, 4);
        (data, parts, isPhoto) = PictureWork.Page(photo, 1000, 1400);
        Assert.Equal((3, true), (parts, isPhoto));
        var seen = Open(data, 3);
        Assert.True(Enumerable.Range(0, 1000 * 1400).Average(i => Math.Abs(seen[i * 3] - photo[i * 4 + 2])) < 4);
    }
}
