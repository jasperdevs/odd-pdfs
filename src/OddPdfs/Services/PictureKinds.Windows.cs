using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddPdfs.Engine.Editing;

namespace OddPdfs.Services;

/// <summary>Pictures that only the system can open: TIFF and WebP, and HEIC where Windows has the part for it.</summary>
internal static class PictureKinds
{
    public static void Register() => Pictures.OtherKinds = Read;

    internal static Pictures.Raw? Read(byte[] picture)
    {
        try
        {
            using var stream = new MemoryStream(picture);
            var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
            var image = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(pixels, image.PixelWidth * 4, 0);
            for (int i = 0; i < pixels.Length; i += 4)
                (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            return new Pictures.Raw(image.PixelWidth, image.PixelHeight, pixels, frame.DpiX is > 50 and < 2500 ? frame.DpiX : 0);
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or FormatException or ArgumentException or OverflowException or OutOfMemoryException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }
}
