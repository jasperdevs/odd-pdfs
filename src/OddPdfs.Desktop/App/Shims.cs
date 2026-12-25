using System.Windows;

// Windows of OddSnap that its Linux and macOS files name. See docs-internal/SHARED-CODE.md.
namespace OddSnap.UI
{
    internal sealed class CaptureToolbarWindow : Window { }
}

namespace OddSnap.UI.Controls
{
    /// <summary>Only windows that draw their own title bar on Windows have one, and ours don't.</summary>
    public sealed class OddSnapTitleBar : System.Windows.Controls.UserControl { }
}

namespace OddSnap.Helpers
{
    internal static class WindowsDockRenderer { public static int SurfaceRadius => Look.SurfaceRadius; }
}

namespace OddSnap.Services
{
    /// <summary>OddSnap registers shortcuts and screenshot rights with the desktop. OddPDFs has neither.</summary>
    internal static class UninstallService
    {
        public static string Program => Environment.ProcessPath ?? "";
        public static bool IsDevelopmentCopy => true;
        public static void LetKdeGivePictures(string type) { }
    }

    internal static class Programs
    {
        private static readonly string[] MoreFolders = ["/opt/homebrew/bin", "/usr/local/bin", "/usr/bin", "/bin", "/snap/bin", "/opt/local/bin"];

        public static string? Find(string name) => (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Concat(MoreFolders).Distinct()
            .Select(folder => Path.Combine(folder, name)).FirstOrDefault(File.Exists);
    }
}

namespace OddSnap.Services
{
    // What OddSnap's reader of text on a Mac hands over. Its other half is about screenshots.
    internal interface ITextReader
    {
        string LanguageTag { get; }
        bool IsRightToLeft { get; }
        int MaxImageDimension { get; }
        Task<ReadText> ReadAsync(System.Drawing.Bitmap picture, ref byte[] staging);
    }

    internal sealed record ReadText(string Text, IReadOnlyList<ReadLine> Lines);
    internal sealed record ReadLine(string Text, IReadOnlyList<ReadWord> Words);
    internal readonly record struct ReadWord(string Text, RectangleD Bounds);
    internal readonly record struct RectangleD(double X, double Y, double Width, double Height);
}
