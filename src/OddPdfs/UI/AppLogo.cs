using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OddPdfs.UI;

internal static class AppLogo
{
    // With the name of the program, because tests have the windows in a program of their own.
    private static readonly string Folder = $"pack://application:,,,/{typeof(AppLogo).Assembly.GetName().Name};component/Assets/";

    /// <summary>For title bars and the taskbar. The system picks the size it needs.</summary>
    public static BitmapFrame Icon { get; } = Load("oddpdfs.ico");

    public static ImageSource Picture { get; } = Load("oddpdfs.png");

    private static BitmapFrame Load(string name) => BitmapFrame.Create(new Uri(Folder + name), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
}
