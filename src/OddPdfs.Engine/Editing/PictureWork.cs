using Odd.Core;

namespace OddPdfs.Engine.Editing;

/// <summary>What is much work for pictures. The Rust engine does it: core/engine/src.</summary>
internal static class PictureWork
{
    private static Ask Picture(Ask ask, byte[] pixels, int width, int height, int parts) => ask.Number(width).Number(height).Number(parts).Bytes(pixels);

    private static byte[] Bytes(ref Answer answer) => answer.Bytes().ToArray();

    /// <summary>zlib, with a byte in front of each row that says how the row is written, as in a PNG.</summary>
    public static byte[] Pack(byte[] pixels, int width, int height, int parts) => Odd.Core.Engine.Run("pack", Picture(new Ask(), pixels, width, height, parts), Bytes);

    /// <summary>A page in blue, green, red and nothing. Exact, or as a photo where that is much smaller.</summary>
    public static (byte[] Data, int Parts, bool IsPhoto) Page(byte[] pixels, int width, int height) =>
        Odd.Core.Engine.Run("page", Picture(new Ask(), pixels, width, height, 4), (ref Answer answer) =>
        {
            int parts = (int)answer.Number();
            bool isPhoto = answer.Yes();
            return (Bytes(ref answer), parts, isPhoto);
        });

    public static byte[] Png(byte[] pixels, int width, int height, int parts) => Odd.Core.Engine.Run("png", Picture(new Ask(), pixels, width, height, parts), Bytes);

    public static byte[] Jpeg(byte[] pixels, int width, int height, int parts, int quality) => Odd.Core.Engine.Run("jpeg", Picture(new Ask().Number(quality), pixels, width, height, parts), Bytes);

    /// <summary>Every new pixel is the average of all that it covers. Never larger than before.</summary>
    public static byte[] Resize(byte[] pixels, int width, int height, int parts, int newWidth, int newHeight) =>
        Odd.Core.Engine.Run("resize", Picture(new Ask().Number(newWidth).Number(newHeight), pixels, width, height, parts), Bytes);

    /// <summary>Opens a JPEG, makes it smaller, and writes it again. Null when it can't be opened this way.</summary>
    public static byte[]? Photo(byte[] jpeg, int width, int height, int parts, int newWidth, int newHeight, int quality) =>
        Odd.Core.Engine.Run("photo", new Ask().Number(width).Number(height).Number(parts).Number(newWidth).Number(newHeight).Number(quality).Bytes(jpeg), (ref Answer answer) => answer.Yes() ? Bytes(ref answer) : null);
}
