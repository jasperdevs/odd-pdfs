using System.Windows;
using System.Windows.Controls;
using OddSnap.UI;

namespace OddPdfs.UI;

internal sealed class MainWindow : Window
{
    public MainWindow()
    {
        Title = AppIdentity.Name;
        Width = 1100;
        Height = 760;
        OddSnapWindowChrome.BlendTitleBar(this);
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");
        Content = new TextBlock { Text = "OddPDFs", FontSize = Sizes.Title, HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = System.Windows.VerticalAlignment.Center };
    }
}
