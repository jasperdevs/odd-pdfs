using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using OddPdfs;
using OddPdfs.Services;
using OddPdfs.UI;
using OddSnap.Helpers;
using OddSnap.Services;
using Image = System.Windows.Controls.Image;

// In OddSnap's namespace, because its window style on Linux and macOS knows this window by its name.
namespace OddSnap.UI;

/// <summary>A small message in the corner, once after an update, with the notes of the release on GitHub.</summary>
internal sealed class WhatsNewWindow : Window
{
    internal WhatsNewWindow(IReadOnlyList<ReleaseNote> notes)
    {
        Title = Ui.T("What's new in {0}", AppIdentity.Name);
        Width = Sizes.DialogWidth;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false; // it must not take the keyboard from what someone is doing
        WindowStartupLocation = WindowStartupLocation.Manual;
        FontFamily = UiChrome.UiFontFamily;
        OddSnapWindowChrome.Apply(this);
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");

        var logo = new Image { Source = AppLogo.Picture, Width = 32, Height = 32, Margin = new Thickness(0, 0, 12, 0) };
        var title = Ui.Text(Title, Sizes.Subtitle, bold: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level1);
        var layout = new StackPanel { Children = { new DockPanel { Margin = new Thickness(0, 0, 0, 16), Children = { logo.Docked(Dock.Left), title } } } };
        var list = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        foreach (var note in notes)
        {
            var text = Ui.Text(note.IsHeading ? note.Text : "", bold: note.IsHeading);
            if (note.IsHeading)
            {
                text.Margin = new Thickness(0, list.Children.Count == 0 ? 0 : 8, 0, 8);
                AutomationProperties.SetHeadingLevel(text, AutomationHeadingLevel.Level2);
                list.Children.Add(text);
                continue;
            }

            if (note.Label.Length > 0)
                text.Inlines.Add(new System.Windows.Documents.Run(note.Label + " ") { FontWeight = FontWeights.SemiBold });
            text.Inlines.Add(new System.Windows.Documents.Run(note.Text));
            var dot = Ui.Text("•");
            dot.Width = 16;
            list.Children.Add(new DockPanel { Margin = new Thickness(0, 0, 0, 8), Children = { dot.Docked(Dock.Left), text } });
        }

        layout.Children.Add(new ScrollViewer { MaxHeight = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });
        var hide = WindowParts.Answer("Don't show again", () =>
        {
            SettingsStore.Now.ShowNewsAfterUpdate = false;
            SettingsStore.Save();
            Close();
        });
        var website = WindowParts.Answer("Website", () => { Ui.OpenAddress(AppIdentity.Website); Close(); });
        var close = WindowParts.Answer("Close", Close, does: true, cancels: true);
        hide.Margin = website.Margin = close.Margin = new Thickness(8, 8, 0, 0);
        var answers = new WrapPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        foreach (var answer in WindowParts.InOrder(hide, website, close))
            answers.Children.Add(answer);
        layout.Children.Add(answers);
        var content = new Border { Padding = new Thickness(24, 20, 24, 20), Child = layout };
        Content = content;
        LocalizationService.SetIsLeftToRight(list, true); // the notes are in English
        LocalizationService.ApplyTo(this);
        UiScale.ApplyToWindow(this, content, scaleWindowBounds: true);
        SizeChanged += (_, _) => PutInCorner();
        Loaded += (_, _) => PutInCorner();
    }

    private void PutInCorner()
    {
        var area = WindowPlacement.WorkAreaOf(this);
        WindowPlacement.Put(this, area.Right - ActualWidth - 16, area.Bottom - ActualHeight - 16);
    }

    /// <summary>Shows it if this is a version that someone has not read about. Whoever is new has missed nothing.</summary>
    public static async Task ShowIfDueAsync(bool isNewHere)
    {
        var now = SettingsStore.Now;
        string version = Updates.Version;
        if (now.LastNewsSeen == version)
            return;
        if (isNewHere || !now.ShowNewsAfterUpdate)
        {
            now.LastNewsSeen = version;
            SettingsStore.Save();
            return;
        }

        try
        {
            var notes = await ReleaseNotes.LoadAsync(version);
            now.LastNewsSeen = version;
            SettingsStore.Save();
            if (notes.Count > 0)
                new WhatsNewWindow(notes).Show();
        }
        catch (Exception ex)
        {
            // Without a network it comes at the next start.
            AppDiagnostics.LogWarning("news", ex.Message);
        }
    }
}
