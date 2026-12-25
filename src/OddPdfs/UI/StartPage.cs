using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;
using ContextMenu = System.Windows.Controls.ContextMenu;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using ToolTip = System.Windows.Controls.ToolTip;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

/// <summary>What is there when no file is open: how to open one, and the ones from before.</summary>
internal sealed class StartPage : Grid
{
    private const int MostShown = 12;

    private readonly StackPanel _recent = new() { Margin = new Thickness(0, 40, 0, 0) };
    private readonly StackPanel _column;

    public event Action? OpenWanted;
    public event Action<string>? FileChosen;

    public StartPage()
    {
        var title = Ui.Text(Ui.T("Drop a PDF here"), Sizes.Subtitle, bold: true);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        var more = Ui.Text(Ui.T("Or pictures, which become one."), quiet: true);
        more.HorizontalAlignment = HorizontalAlignment.Center;
        more.Margin = new Thickness(0, 4, 0, 16);
        var open = WindowParts.Answer("Open a PDF", () => OpenWanted?.Invoke(), does: true);
        open.HorizontalAlignment = HorizontalAlignment.Center;
        _column = new StackPanel { MaxWidth = 600, Children = { title, more, open, _recent } };
        Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = _column });
        ShowDrop(false);
        Refresh();
    }

    /// <summary>The whole page takes the files, and gets a shade lighter while they are over it.</summary>
    public void ShowDrop(bool isOver)
    {
        if (isOver)
            SetResourceReference(BackgroundProperty, "SubtleFillColorSecondaryBrush");
        else
            Background = System.Windows.Media.Brushes.Transparent;
    }

    public void Refresh()
    {
        _recent.Children.Clear();
        var files = SettingsStore.Now.Recent.Take(MostShown).ToList();
        // Alone it is a bit above the middle. With a list below it, it starts at the top, so that nothing jumps.
        _column.VerticalAlignment = files.Count == 0 ? VerticalAlignment.Center : VerticalAlignment.Top;
        _column.Margin = files.Count == 0 ? new Thickness(32, 32, 32, 112) : new Thickness(32, 72, 32, 40);
        _recent.Visibility = files.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (files.Count == 0)
            return;
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var forget = new ToolButton(null, "Clear list", clicked: () =>
        {
            SettingsStore.Now.Recent.Clear();
            SettingsStore.Save();
            Refresh();
        });
        var name = Ui.Text(Ui.T("Recent files"), bold: true);
        name.VerticalAlignment = VerticalAlignment.Center;
        heading.Children.Add(forget.Docked(Dock.Right));
        heading.Children.Add(name);
        _recent.Children.Add(heading);
        foreach (var file in files)
            _recent.Children.Add(Row(file));
    }

    private FrameworkElement Row(RecentFile file)
    {
        var title = Ui.Text(Path.GetFileName(file.Path));
        title.TextWrapping = TextWrapping.NoWrap;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        var folder = Ui.Text(Path.GetDirectoryName(file.Path) ?? "", Sizes.SmallText, quiet: true);
        folder.TextWrapping = TextWrapping.NoWrap;
        folder.TextTrimming = TextTrimming.CharacterEllipsis;
        LocalizationService.SetIsLeftToRight(folder, true);
        var day = Ui.Text(DayOf(file.Opened), Sizes.SmallText, quiet: true);
        day.VerticalAlignment = VerticalAlignment.Center;
        day.Margin = new Thickness(12, 0, 0, 0);
        var picture = new IconView(Icons.Document) { Margin = new Thickness(0, 0, 12, 0) };
        var row = new RowButton(new DockPanel { Children = { picture.Docked(Dock.Left), day.Docked(Dock.Right), new StackPanel { Children = { title, folder } } } }, Path.GetFileName(file.Path), () => FileChosen?.Invoke(file.Path))
        {
            ToolTip = file.Path,
        };
        row.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            var menu = new ContextMenu { PlacementTarget = row };
            menu.Items.Add(FileView.Entry("Open", () => FileChosen?.Invoke(file.Path)));
            menu.Items.Add(FileView.Entry("Show in folder", () => FileActions.ShowInFolder(file.Path)));
            menu.Items.Add(FileView.Entry("Remove from list", () =>
            {
                SettingsStore.Forget(file.Path);
                SettingsStore.Save();
                Refresh();
            }));
            LocalizationService.ApplyTo(menu);
            menu.IsOpen = true;
        };
        return row;
    }

    internal static string DayOf(DateTime when) => (DateTime.Today - when.Date).Days switch
    {
        <= 0 => Ui.T("Today"),
        1 => Ui.T("Yesterday"),
        < 7 => System.Globalization.CultureInfo.CurrentUICulture.TextInfo.ToTitleCase(when.ToString("dddd", System.Globalization.CultureInfo.CurrentUICulture)),
        _ => when.ToString("d", System.Globalization.CultureInfo.CurrentCulture),
    };
}
