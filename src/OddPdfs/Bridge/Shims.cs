using System.Windows;

// Small stand-ins for parts of OddSnap that its shared files name but that are about screenshots.
// See docs-internal/SHARED-CODE.md.

namespace OddSnap.UI
{
    /// <summary>OddSnap hides its windows from its own screenshots. OddPDFs takes none.</summary>
    internal static class OddSnapUiCaptureVisibility
    {
        public static void Track(Window window) { }
    }
}

namespace OddSnap.Models
{
    public enum ToastPosition { Right, Left, TopLeft, TopRight }

    /// <summary>What OddSnap's shared files read from its settings. The real settings are OddPdfs.Settings.</summary>
    public static class AppSettings
    {
        public const double DefaultUiScale = 1.0, MinUiScale = 0.8, MaxUiScale = 1.5;
        public static double NormalizeUiScale(double scale) => double.IsFinite(scale) ? Math.Clamp(scale, MinUiScale, MaxUiScale) : DefaultUiScale;
    }
}

namespace OddSnap.Helpers
{
    /// <summary>OddSnap's version also draws its capture tools. Windows here only need the font and the scale.</summary>
    public static partial class UiChrome
    {
        public static double UiScale { get; private set; } = 1.0;
        public static void SetUiScale(double scale) => UiScale = scale;
        public static System.Windows.Media.FontFamily UiFontFamily =>
            Application.Current?.TryFindResource("UiFontFamily") as System.Windows.Media.FontFamily ?? new System.Windows.Media.FontFamily("Segoe UI Variable Text, Segoe UI");
    }
}
