using System.Drawing.Printing;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Tests;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddPdfs.UI;

namespace OddPdfs.Desktop.Tests;

/// <summary>What only Windows does, or does its own way.</summary>
public sealed class WindowsTests
{
    [Fact]
    public void Pages_are_drawn_for_the_printer_as_large_as_they_are()
    {
        using var document = Samples.Open(Samples.Pages("One", "Two", "Three"));
        PrintDocument print;
        try
        {
            print = Printing.Prepare(document.View, "Test", new PrinterSettings(), [0, 2], null, CancellationToken.None);
            if (!print.PrinterSettings.IsValid)
                return; // a computer without any printer
        }
        catch (InvalidPrinterException)
        {
            return;
        }

        var preview = new PreviewPrintController();
        print.PrintController = preview;
        print.Print();
        var pages = preview.GetPreviewPageInfo();
        Assert.Equal(2, pages.Length);
        Assert.All(pages, page => Assert.True(page.PhysicalSize.Width > page.PhysicalSize.Height, "a wide page is printed on wide paper"));
    }

    [Fact]
    public async Task Text_in_a_picture_is_read_and_becomes_searchable()
    {
        var languages = TextReading.Languages();
        if (languages.FirstOrDefault(language => language.Tag.StartsWith("en", StringComparison.OrdinalIgnoreCase)) is not { Tag: { } tag })
            return; // not every Windows has it
        using var written = Samples.Open(Samples.Pages("Garden invoice 2026"));
        byte[] picture = Pictures.ToPng(written.View.DrawPage(0, 300 / 72d));
        using var scan = PdfDocument.Create((edit, pages) => pages.Add(Pictures.AddPage(edit, picture, PictureSheet.SameAsPicture)!.Value));
        Assert.True(Scans.IsScan(scan.View, 0));
        var words = await ScanDialog.ReadPagesAsync(scan.View, [0], tag, null, CancellationToken.None);
        var shape = scan.View.GetShape(0);
        scan.Change("Text", edit => Scans.AddWords(edit, scan.PageList[0], shape, words[0]));
        Assert.Contains("Garden", scan.TextOf(0));
        Assert.False(Scans.IsScan(scan.View, 0));
        var found = scan.View.GetText(0);
        var hit = found.Find("invoice", false, false).Single();
        var area = found.LinesOf(hit.Start, hit.Length)[0];
        // The same place as in the page that it was a picture of, in parts of the page.
        var (width, height) = scan.View.GetSize(0);
        var before = written.View.GetText(0);
        var there = before.LinesOf(before.Text.IndexOf("invoice", StringComparison.Ordinal), 7)[0];
        Assert.InRange(area.Middle.X / width, there.Left / 400, there.Right / 400);
        Assert.InRange(area.Middle.Y / height, there.Top / 300, there.Bottom / 300);
    }

    [Fact]
    public void Pictures_that_only_Windows_opens_become_pages()
    {
        var pixels = new byte[40 * 20 * 4];
        Array.Fill(pixels, (byte)200);
        var image = BitmapSource.Create(40, 20, 96, 96, PixelFormats.Bgra32, null, pixels, 160);
        using var stream = new MemoryStream();
        new TiffBitmapEncoder { Frames = { BitmapFrame.Create(image) } }.Save(stream);
        var read = PictureKinds.Read(stream.ToArray());
        Assert.NotNull(read);
        Assert.Equal((40, 20), (read.Width, read.Height));
        Assert.Null(PictureKinds.Read([1, 2, 3, 4]));
    }

    [Fact]
    public void Windows_gets_to_know_it_and_forgets_it_again()
    {
        // Under a key of its own, where Windows doesn't look.
        string place = @"Software\OddPDFs tests\" + Guid.NewGuid().ToString("N");
        using var root = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(place);
        try
        {
            using (var other = root.CreateSubKey(@"Software\Classes\.pdf\OpenWithProgids"))
                other.SetValue("Another.app", "");
            OpenWith.Register(root, @"C:\Some where\OddPDFs.exe");
            using (var open = root.OpenSubKey(@"Software\Classes\OddPDFs.pdf\shell\open\command"))
                Assert.Equal("\"C:\\Some where\\OddPDFs.exe\" \"%1\"", open!.GetValue(""));
            OpenWith.Remove(root);
            using (var with = root.OpenSubKey(@"Software\Classes\.pdf\OpenWithProgids"))
                Assert.Equal(["Another.app"], with!.GetValueNames());
            using (var gone = root.OpenSubKey(@"Software\Classes\OddPDFs.pdf"))
                Assert.Null(gone);
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(place, false);
        }
    }

    [Fact]
    public void Letters_of_every_alphabet_have_an_outline() => AppThread.Run(() =>
    {
        foreach (string text in new[] { "Garden", "Привет", "שלום", "مرحبا", "日本語", "ไทย" })
        {
            string path = UI.Letters.OutlineOf(text, UI.Letters.Handwriting[0].Family, 40);
            Assert.True(path.Length > 50, text);
            Assert.False(string.IsNullOrEmpty(LetterPath.ToPdf(path, 50)), text);
        }
    });

    [Fact]
    public void Letters_of_an_installed_font_are_as_wide_as_there() => AppThread.Run(() =>
    {
        var shaper = OddPdfs.Engine.Editing.Fields.Shaper!;
        Assert.Equal(666.99, shaper.Letter("Arial", false, false, "K")!.Value.Width, 0.5);
        Assert.Equal(722.17, shaper.Letter("Arial", true, false, "K")!.Value.Width, 0.5);
        Assert.Contains(" l", shaper.Letter("Arial", false, false, "K")!.Value.Path);
        Assert.Equal("", shaper.Letter("Arial", false, false, " ")!.Value.Path);
        Assert.Null(shaper.Letter("No Such Font", false, false, "K"));
    });

    /// <summary>What a screen reader says about each thing that the Tab key gets to.</summary>
    /// <summary>Whoever clicks into the scroll bar gets on, and whoever takes its handle gets anywhere.</summary>
    [Fact]
    public void The_scroll_bar_can_be_taken_with_the_mouse() => AppThread.Run(() =>
    {
        AppThread.UseLook(false, false);
        var main = LookTests.OpenWindow(LookTests.Guide);
        var reader = main.Current!.Reader;
        WholeScrollBar.Register();
        reader.Zoom = 100;
        AppThread.Wait(200);
        System.Windows.DependencyObject? Hit(double y, double fromEdge) => reader.InputHitTest(new System.Windows.Point(reader.ActualWidth - fromEdge, y)) as System.Windows.DependencyObject;
        System.Windows.Controls.Primitives.ScrollBar bar;
        {
            var at = Hit(reader.ActualHeight / 2, 1);
            while (at is not null and not System.Windows.Controls.Primitives.ScrollBar)
                at = VisualTreeHelper.GetParent(at);
            bar = Assert.IsType<System.Windows.Controls.Primitives.ScrollBar>(at);
        }

        // The very edge of the window, below the handle: a page further.
        var edge = new System.Windows.Point(bar.ActualWidth - 1, bar.ActualHeight * 0.8);
        Assert.True(WholeScrollBar.Take(bar, Hit(bar.ActualHeight * 0.8, 1), edge));
        AppThread.Wait(100);
        double after = bar.Value;
        Assert.InRange(after, 100, bar.Maximum - 100);
        // The handle, taken at the edge and moved to the end.
        var handle = bar.Track.Thumb;
        double middle = handle.TranslatePoint(new System.Windows.Point(0, handle.ActualHeight / 2), bar).Y;
        Assert.True(WholeScrollBar.Take(bar, Hit(middle, 1), new System.Windows.Point(bar.ActualWidth - 1, middle)));
        WholeScrollBar.Pull(bar, new System.Windows.Point(bar.ActualWidth - 1, middle + 60));
        AppThread.Wait(100);
        Assert.InRange(bar.Value, after + 100, bar.Maximum);
        WholeScrollBar.Pull(bar, new System.Windows.Point(-40, bar.ActualHeight * 2));
        AppThread.Wait(100);
        Assert.Equal(bar.Maximum, bar.Value, 1d);
        Assert.Equal(main.Current!.File.PageCount - 1, reader.CurrentPage);
        // Beside the arrow it goes on by a line.
        Assert.True(WholeScrollBar.Take(bar, Hit(2, 1), new System.Windows.Point(bar.ActualWidth - 1, 2)));
        AppThread.Wait(100);
        Assert.InRange(bar.Value, bar.Maximum - 100, bar.Maximum - 1);
        // What is drawn does what it always did.
        Assert.False(WholeScrollBar.Take(bar, handle, new System.Windows.Point(6, middle)));
        LookTests.CloseWithoutSaving(main);
    });

    [Fact]
    public void A_menu_that_is_too_tall_can_be_scrolled() => AppThread.Run(() =>
    {
        AppThread.UseLook(false, false);
        var main = LookTests.OpenWindow(LookTests.Guide);
        TallMenus.Register();
        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = main, MaxHeight = 200 };
        for (int i = 0; i < 30; i++)
            menu.Items.Add(new System.Windows.Controls.MenuItem { Header = "Entry " + i });
        foreach (int time in (int[])[1, 2])
        {
            menu.IsOpen = true;
            AppThread.Wait(200);
            var last = (System.Windows.Controls.MenuItem)menu.Items[29]!;
            bool CanBeSeen() => last.TranslatePoint(new System.Windows.Point(0, last.ActualHeight), menu).Y <= menu.ActualHeight;
            Assert.False(CanBeSeen(), $"it begins at the top, time {time}");
            last.BringIntoView();
            AppThread.Wait(100);
            Assert.True(CanBeSeen(), $"the last entry comes into view, time {time}");
            menu.IsOpen = false;
            AppThread.Wait(100);
        }

        // A small one stays as it is.
        var small = new System.Windows.Controls.ContextMenu { PlacementTarget = main, Items = { new System.Windows.Controls.MenuItem { Header = "One" } } };
        small.IsOpen = true;
        AppThread.Wait(100);
        Assert.InRange(small.ActualHeight, 20, 80);
        small.IsOpen = false;
        LookTests.CloseWithoutSaving(main);
    });

    [Fact]
    public void Menus_and_lists_grow_with_the_app() => AppThread.Run(() =>
    {
        AppThread.UseLook(false, false);
        MenuSizes.Register();
        double High(System.Windows.FrameworkElement element) => Math.Abs(element.PointToScreen(new System.Windows.Point(0, element.ActualHeight)).Y - element.PointToScreen(default).Y);
        (double Menu, double Inner, double List, double Tip, double Box) Look()
        {
            var main = LookTests.OpenWindow(LookTests.Guide);
            // Below something that is larger itself, as all of them are.
            var from = main.Current!.Reader.KeyTarget;
            var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = from, Items = { new System.Windows.Controls.MenuItem { Header = "One", Items = { new System.Windows.Controls.MenuItem { Header = "Two" } } } } };
            menu.IsOpen = true;
            AppThread.Wait(200);
            var outer = (System.Windows.Controls.MenuItem)menu.Items[0]!;
            outer.IsSubmenuOpen = true;
            AppThread.Wait(300);
            double inner = High((System.Windows.FrameworkElement)outer.Items[0]!);
            double entry = High((System.Windows.FrameworkElement)menu.Items[0]!);
            menu.IsOpen = false;
            var words = new System.Windows.Controls.TextBlock { Text = "Words" };
            var tip = new System.Windows.Controls.ToolTip { PlacementTarget = from, Content = words, IsOpen = true };
            AppThread.Wait(200);
            double told = High(words);
            tip.IsOpen = false;
            var dialog = PageNumberDialog.ForTest(main.Current!);
            dialog.Show();
            AppThread.Wait(200);
            System.Windows.Controls.ComboBox? Box(System.Windows.DependencyObject from) => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(from)).Select(i => VisualTreeHelper.GetChild(from, i)).Select(child => child as System.Windows.Controls.ComboBox ?? Box(child)).FirstOrDefault(box => box is not null);
            var box = Box(dialog)!;
            double high = High(box);
            box.IsDropDownOpen = true;
            AppThread.Wait(300);
            double item = High((System.Windows.FrameworkElement)box.ItemContainerGenerator.ContainerFromIndex(1));
            Assert.True(MenuSizes.CloseList(dialog));
            Assert.False(box.IsDropDownOpen);
            dialog.Close();
            LookTests.CloseWithoutSaving(main);
            return (entry, inner, item, told, high);
        }

        try
        {
            var usual = Look();
            OddSnap.UI.UiScale.Set(1.5);
            var large = Look();
            Assert.Equal(1.5, large.Menu / usual.Menu, 0.08);
            Assert.Equal(1.5, large.Inner / usual.Inner, 0.08);
            // On a small screen a dialog grows less, and its list with it.
            Assert.Equal(large.Box / usual.Box, large.List / usual.List, 0.08);
            Assert.InRange(large.Box / usual.Box, 1.1, 1.55);
            Assert.Equal(1.5, large.Tip / usual.Tip, 0.08);
        }
        finally
        {
            OddSnap.UI.UiScale.Set(1);
        }
    });

    [Fact]
    public void Everything_that_can_be_used_has_a_name() => AppThread.Run(() =>
    {
        AppThread.UseLook(false, false);
        var nameless = new List<string>();
        int count = 0;
        void Look(string where, System.Windows.Window window)
        {
            AppThread.Settle();
            void Walk(System.Windows.DependencyObject from)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
                {
                    var child = VisualTreeHelper.GetChild(from, i);
                    if (child is System.Windows.UIElement { IsVisible: false })
                        continue;
                    if (child is System.Windows.UIElement { Focusable: true })
                        count++;
                    if (child is System.Windows.UIElement { Focusable: true, IsEnabled: true } item && System.Windows.Input.KeyboardNavigation.GetIsTabStop(item)
                        && item is not System.Windows.Controls.ScrollViewer && child is not System.Windows.Window
                        && System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(item)?.GetName() is null or "")
                        nameless.Add($"{where}: {child.GetType().Name} {(child as System.Windows.FrameworkElement)?.ToolTip}");
                    Walk(child);
                }
            }

            Walk(window);
        }

        var main = LookTests.OpenWindow(LookTests.Guide);
        var view = main.Current!;
        Look("window", main);
        view.ShowSearch("water");
        AppThread.Wait(200);
        Look("search", main);
        view.Organize(true);
        AppThread.Wait(200);
        Look("pages", main);
        view.Organize(false);
        foreach (var tool in Enum.GetValues<Tool>())
        {
            view.Reader.Tool = tool;
            Look(tool.ToString(), main);
        }

        view.Reader.Tool = Tool.Select;
        var dialogs = new (string Name, Func<System.Windows.Window> Make)[]
        {
            ("smaller", () => SmallerDialog.ForTest(view)), ("password", () => LockDialog.ForTest(view)), ("merge", () => MergeDialog.ForTest(main, [LookTests.Guide, "Holiday.jpg"])),
            ("print", () => PrintWindow.ForTest(view, [])), ("pictures", () => PicturesDialog.ForTest(view)), ("scan", () => ScanDialog.ForTest(view)), ("about", () => AboutFileDialog.ForTest(view)),
            ("sign-draw", () => SignatureDialog.ForTest(0, "")), ("sign-type", () => SignatureDialog.ForTest(1, "Ada")), ("sign-photo", () => SignatureDialog.ForTest(2, "")), ("setup", () => new SetupWindow()),
            ("settings-1", () => Settings(0)), ("settings-2", () => Settings(1)), ("settings-3", () => Settings(2))
        };
        static System.Windows.Window Settings(int tab)
        {
            var window = new SettingsWindow();
            window.Show(tab);
            return window;
        }

        foreach (var (name, make) in dialogs)
        {
            var dialog = make();
            dialog.Show();
            AppThread.Wait(100);
            Look(name, dialog);
            dialog.Close();
        }

        LookTests.CloseWithoutSaving(main);
        Assert.True(count > 200, "there was something to look at: " + count);
        Assert.True(nameless.Count == 0, string.Join("\n", nameless.Distinct()));
    });
}
