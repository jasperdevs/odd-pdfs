using OddSnap.Toolkit;

namespace OddPdfs.UI;

internal static class Copying
{
    public static Task SetText(string text) => Clipboards.SetText(text);

    public static async Task SetPicture(System.Windows.Media.Imaging.BitmapSource picture)
    {
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(picture));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        using var copy = new Bitmap(stream);
        await Clipboards.Set(copy);
    }
}
