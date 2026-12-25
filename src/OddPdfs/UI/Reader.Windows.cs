using System.Windows.Controls;

namespace OddPdfs.UI;

internal sealed partial class Reader
{
    /// <summary>The corner between two scroll bars has the gray of old windows, also in the dark.</summary>
    static partial void HideCorner(ScrollViewer scroller) => scroller.Resources[System.Windows.SystemColors.ControlBrushKey] = System.Windows.Media.Brushes.Transparent;
}
