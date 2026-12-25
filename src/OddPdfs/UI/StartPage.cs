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

    private readonly StackPanel _recent = new() { Margin = new Thickness(0, 24, 0, 0) };
    private readonly Border _drop = new();

    public event Action? OpenWanted;
    public event Action? MergeWanted;
    public event Action? PicturesWanted;
    public event Action<string>? FileChosen;

    public StartPage()
    {
        var open = WindowParts.Answer("Open a PDF", () => OpenWanted?.Invoke(), does: true);
        open.HorizontalAlignment = HorizontalAlignment.Center;
        open.Margin = new Thickness(0, 16, 0, 8);
        var title = Ui.Text(Ui.T("Drop a PDF here"), Sizes.Title, bold: true);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        var more = Ui.Text(Ui.T("Pictures become a PDF"), quiet: true);
        more.HorizontalAlignment = HorizontalAlignment.Center;
        _drop.CornerRadius = new CornerRadius(8);
        _drop.BorderThickness = new Thickness(1);
        _drop.Padding = new Thickness(24, 40, 24, 36);
        _drop.Child = new StackPanel { Children = { title, open, more } };
        ShowDrop(false);

        var actions = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        actions.ColumnDefinitions.Add(new ColumnDefinition());
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        actions.ColumnDefinitions.Add(new ColumnDefinition());
        actions.Children.Add(Card(Icons.Merge, "Merge files", "PDFs and pictures become one PDF", () => MergeWanted?.Invoke()));
        actions.Children.Add(Card(Icons.PictureAdd, "Pictures to PDF", "Every picture becomes a page", () => PicturesWanted?.Invoke()).At(column: 2));

        var column = new StackPanel { MaxWidth = 600, Margin = new Thickness(32, 40, 32, 40), Children = { _drop, actions, _recent } };
        Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = column });
        Refresh();
    }

    public void ShowDrop(bool isOver)
    {
        _drop.SetResourceReference(Border.BackgroundProperty, isOver ? "SubtleFillColorSecondaryBrush" : "CardBackgroundFillColorDefaultBrush");
        _drop.SetResourceReference(Border.BorderBrushProperty, isOver ? "AccentFillColorDefaultBrush" : "CardStrokeColorDefaultBrush");
    }

    private static CardButton Card(string icon, string title, string about, Action clicked)
    {
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(Ui.T(title)), Ui.Text(Ui.T(about), Sizes.SmallText, quiet: true) } };
        var picture = new IconView(icon, 24) { Margin = new Thickness(0, 0, 14, 0) };
        return new CardButton(new DockPanel { Children = { picture.Docked(Dock.Left), texts } }, Ui.T(title), clicked);
    }

    public void Refresh()
    {
        _recent.Children.Clear();
        var files = SettingsStore.Now.Recent.Take(MostShown).ToList();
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

    /// <summary>A large button with a picture and what it does.</summary>
    private sealed class CardButton : ToolButton
    {
        public CardButton(UIElement content, string name, Action clicked) : base(content, name, clicked)
        {
            Padding = new Thickness(18, 14, 18, 15);
            CornerRadius = new CornerRadius(8);
            BorderThickness = new Thickness(1);
            SetResourceReference(BorderBrushProperty, "CardStrokeColorDefaultBrush");
        }
    }
}
