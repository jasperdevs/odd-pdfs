using System.Windows;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddPdfs.UI;
using OddSnap.UI;
using static OddPdfs.Desktop.Tests.AppThread;

namespace OddPdfs.Desktop.Tests;

/// <summary>Every window in every look. They must open, fit and close; with ODDPDFS_TEST_PICTURES set, pictures of them are saved.</summary>
public sealed class LookTests
{
#if WPF
    public static TheoryData<bool, bool> Looks => new() { { false, false }, { false, true } };
    private const string System = "windows";
#else
    public static TheoryData<bool, bool> Looks => new() { { false, false }, { false, true }, { true, false }, { true, true } };
    private const string System = "linux";
#endif

    private static string Name(string what, bool mac, bool dark) => $"{(mac ? "mac" : System)}-{(dark ? "dark" : "light")}-{what}";

    internal static string Guide
    {
        get
        {
            string path = Path.Combine(Folder, "Garden guide.pdf");
            if (!File.Exists(path))
                File.Copy(Path.Combine(AppContext.BaseDirectory, "samples", "Garden guide.pdf"), path);
            return path;
        }
    }

    internal static UI.MainWindow OpenWindow(params string[] files)
    {
        var window = new UI.MainWindow { Width = 1180, Height = 780 };
        window.Show();
        Settle();
        Finish(window.OpenAsync(files));
        Wait(300);
        return window;
    }

    private sealed class Talking : Dialog
    {
        public Talking() : base(null, "Talking")
        {
            Body.Children.Add(Ui.Text("Something"));
            Build(null, WindowParts.Answer("Cancel", Close, cancels: true));
        }

        public void Talk(string text) => Say(text);
    }

    /// <summary>On a small screen the answers of a dialog can still be seen, and the rest is scrolled.</summary>
    [Fact]
    public void A_dialog_fits_on_a_small_screen() => Run(() =>
    {
        UseLook(false, false);
        var main = OpenWindow(Guide);
        var dialog = AboutFileDialog.ForTest(main.Current!);
        dialog.MaxHeight = 320;
        dialog.Show();
        Wait(200);
        Save(dialog, "dialog-small-screen");
        Assert.InRange(dialog.ActualHeight, 300, 321);
        var all = All(dialog).ToList();
        var close = all.OfType<global::System.Windows.Controls.Button>().Last(button => button.IsVisible && button.ActualWidth > 40);
        Assert.InRange(close.TranslatePoint(new global::System.Windows.Point(0, close.ActualHeight), (UIElement)dialog.Content).Y, 200, 320);
        Assert.Contains(all.OfType<global::System.Windows.Controls.ScrollViewer>(), viewer => viewer.ScrollableHeight > 50);
        dialog.Close();
        CloseWithoutSaving(main);

        static IEnumerable<DependencyObject> All(DependencyObject from) => Enumerable.Range(0, global::System.Windows.Media.VisualTreeHelper.GetChildrenCount(from))
            .Select(index => global::System.Windows.Media.VisualTreeHelper.GetChild(from, index)!).SelectMany(child => All(child).Prepend(child));
    });

    [Fact]
    public void A_dialog_grows_when_it_says_something() => Run(() =>
    {
        UseLook(mac: false, dark: false);
        var window = new Talking();
        window.Show();
        Wait(200);
        double before = window.ActualHeight;
        window.Talk("The two are not the same.");
        Wait(200);
        Assert.True(window.ActualHeight > before + 20, $"{before} {window.ActualHeight}");
        window.Talk("");
        Wait(200);
        Assert.Equal(before, window.ActualHeight, 1.0);
        window.Close();
    });

    internal static void CloseWithoutSaving(UI.MainWindow window)
    {
        Question.AnswerInstead = (_, _, _) => 1;
        window.Close();
        Until(() => !window.IsVisible, "the window to close");
        Question.AnswerInstead = null;
    }

    [Theory, MemberData(nameof(Looks))]
    public void Main_window(bool mac, bool dark) => Run(() =>
    {
        UseLook(mac, dark);
        SettingsStore.Now.Recent.AddRange([new RecentFile { Path = Guide, Opened = DateTime.Now, Page = 2 }, new RecentFile { Path = Path.Combine(Folder, "Rent 2026.pdf"), Opened = DateTime.Now.AddDays(-1) }]);
        var window = OpenWindow();
        Save(window, Name("start", mac, dark));
        Finish(window.OpenAsync([Guide]));
        var view = window.Current!;
        view.Reader.GoTo(2);
        Wait(400);
        Until(() => view.Reader.IsSharp, "the pages to be sharp");
        Save(window, Name("reader", mac, dark));

        view.ShowSearch("water");
        Wait(400);
        Until(() => view.Reader.IsSharp, "the pages to be sharp");
        Save(window, Name("search", mac, dark));
        view.Panel.Show(PanelPart.Outline);
        Wait(100);
        Save(window, Name("outline", mac, dark));
        view.Organize(true);
        Wait(500);
        Save(window, Name("pages", mac, dark));
        view.Organize(false);
        view.Reader.Tool = Tool.BlackOut;
        view.File.AddMarks(2, [new RectD(64, 110, 300, 128)]);
        Wait(200);
        Until(() => view.Reader.IsSharp, "the pages to be sharp");
        Save(window, Name("black-out", mac, dark));
        window.Width = 620;
        Wait(300);
        Until(() => view.Reader.IsSharp, "the pages to be sharp");
        Save(window, Name("narrow", mac, dark));
        CloseWithoutSaving(window);
    });

    [Theory, MemberData(nameof(Looks))]
    public void Dialogs(bool mac, bool dark) => Run(() =>
    {
        UseLook(mac, dark);
        var window = OpenWindow(Guide);
        var view = window.Current!;
        view.Reader.GoTo(3);
        Wait(200);
        void Look(string name, Func<Window> make, int wait = 100)
        {
            var dialog = make();
            dialog.Show();
            Wait(wait);
            Save(dialog, Name(name, mac, dark), 1.5);
            Assert.True(dialog.ActualWidth > 200 && dialog.ActualHeight > 100, name);
            dialog.Close();
            Settle();
        }

        Look("smaller", () => SmallerDialog.ForTest(view), 2500);
        Look("password", () => LockDialog.ForTest(view));
        Look("merge", () => MergeDialog.ForTest(window, [Guide, "Holiday.jpg", "Letter to the town with a very long name that does not fit into one line.pdf"]));
        Look("pictures", () => PicturesDialog.ForTest(view));
        Look("scan", () => ScanDialog.ForTest(view), 600);
        Look("about", () => AboutFileDialog.ForTest(view));
        Look("sign-draw", () => SignatureDialog.ForTest(0, ""));
        Look("sign-type", () => SignatureDialog.ForTest(1, "Ada Example"));
        Look("sign-photo", () => SignatureDialog.ForTest(2, ""));
#if !WPF
        Look("print", () => Printing.ForTest(view, ["Office", "Living room"]));
#endif
        Look("question", () => Question.ForTest(window, "Save the changes?", "Garden guide.pdf was changed. Without saving, that is lost.", "Cancel", "Don't save", "Save"));
        Look("news", () => new OddSnap.UI.WhatsNewWindow([new("New", IsHeading: true), new("Pages can be arranged by dragging them.", "Pages:"), new("Signing with a photo of your signature.", "Sign:"), new("Fixed", IsHeading: true), new("Files with odd names open again.")]));
        Look("shortcuts", ShortcutsDialog.ForTest);
        Look("setup", () => new SetupWindow());
        InTerminal.Instead = _ => null;
        for (int i = 0; i < 3; i++)
        {
            int tab = i;
            Look("settings-" + (i + 1), () => { var settings = new SettingsWindow(); settings.Show(tab); return settings; });
        }

        InTerminal.Instead = null;
        CloseWithoutSaving(window);
    });
}
