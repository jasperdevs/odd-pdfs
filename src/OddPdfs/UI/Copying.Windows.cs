using System.Runtime.InteropServices;
using System.Windows;

namespace OddPdfs.UI;

internal static class Copying
{
    /// <summary>Another program may have the clipboard open for a moment, so this tries again.</summary>
    private static async Task Try(Action set)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                set();
                return;
            }
            catch (COMException) when (attempt < 8)
            {
                await Task.Delay(40);
            }
        }
    }

    public static Task SetText(string text) => Try(() => System.Windows.Clipboard.SetDataObject(new System.Windows.DataObject(System.Windows.DataFormats.UnicodeText, text), true));
    public static Task SetPicture(System.Windows.Media.Imaging.BitmapSource picture) => Try(() => System.Windows.Clipboard.SetImage(picture));
}
