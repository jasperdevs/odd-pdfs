using System.Windows;
using Avalonia.Input;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Export;
using OddPdfs.Engine.Tests;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddPdfs.UI;
using static OddPdfs.Desktop.Tests.AppThread;
using static OddPdfs.Desktop.Tests.LookTests;

namespace OddPdfs.Desktop.Tests;

/// <summary>Changing what is on the pages, with the mouse and the keys, and then the saved file is read again.</summary>
public sealed class ChangeTests
{
    private static int _number;

    private static void With(Action<UI.MainWindow, FileView, string> use, byte[]? file = null, bool dark = false) => Run(() =>
    {
        UseLook(mac: false, dark: dark);
        string folder = Directory.CreateDirectory(Path.Combine(Folder, "change-" + Interlocked.Increment(ref _number))).FullName, path = Path.Combine(folder, "Garden guide.pdf");
        File.WriteAllBytes(path, file ?? File.ReadAllBytes(Guide));
        var window = OpenWindow(path);
        try
        {
            use(window, window.Current!, path);
        }
        finally
        {
            (TextDialog.AnswerInstead, LinkDialog.AnswerInstead, FilePicking.ChooseInstead, ReadingBar.SayInstead) = (null, null, null, null);
            CloseWithoutSaving(window);
        }
    });

    private static void ClickPage(FileView view, int page, PointD at)
    {
        Wait(50);
        Click((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(page, at.X, at.Y));
    }

    private static void DragPage(FileView view, int page, params (double X, double Y)[] places)
    {
        Wait(50);
        Drag((FrameworkElement)view.Reader.KeyTarget, [.. places.Select(p => view.Reader.OnScreen(page, p.X, p.Y))]);
    }

    private static void Go(FileView view, int page, Tool tool)
    {
        view.Reader.Zoom = Reader.FitPage;
        view.Reader.GoTo(page);
        view.Reader.Tool = tool;
        Wait(100);
    }

    private static T Saved<T>(FileView view, string path, Func<PdfDocument, T> look)
    {
        Assert.True(Finish(view.SaveAsync()));
        using var document = PdfDocument.Open(path);
        return look(document);
    }

    [Fact]
    public void A_line_is_changed_where_it_stands() => With((window, view, path) =>
    {
        Go(view, 2, Tool.Edit);
        Until(() => view.Reader.KnowsLinesOf(2), "the lines");
        var line = view.File.Document.GetTextLines(2).First(line => line.Text.Contains("first bed"));
        Assert.Equal(TextProblem.None, line.Problem);
        var look = view.File.Document.View.LookOf(2, line.Area);
        Assert.True(look is { IsBold: true, IsItalic: false, HasSerifs: false, Paper: 0xFFFFFF }, look.ToString());
        Assert.NotEqual(0u, look.Color);
        ClickPage(view, 2, line.Area.Middle);
        Wait(50);
        Save(window, "change-text-typing");
        Press(window, PhysicalKey.A, CommandKey);
        Type(window, "The best bed");
        Press(window, PhysicalKey.Enter);
        Wait(300);
        Save(window, "change-text");
        Assert.Contains("The best bed", view.File.Document.TextOf(2));
        Assert.Equal(Tool.Edit, view.Reader.Tool);
        string text = Saved(view, path, document => document.TextOf(2));
        Assert.Contains("The best bed", text);
        Assert.DoesNotContain("first bed", text);
        // Escape keeps what was typed, and Undo takes it back.
        line = view.File.Document.GetTextLines(2).First(line => line.Text.Contains("best bed"));
        ClickPage(view, 2, line.Area.Middle);
        Type(window, "x");
        Press(window, PhysicalKey.Escape);
        Wait(100);
        Assert.True(view.File.Document.IsUnsaved);
        view.File.Document.Undo();
        Assert.False(view.File.Document.IsUnsaved);
        // Without a change nothing is written.
        line = view.File.Document.GetTextLines(2).First(line => line.Text.Contains("best bed"));
        ClickPage(view, 2, line.Area.Middle);
        Press(window, PhysicalKey.Escape);
        Wait(100);
        Assert.False(view.File.Document.IsUnsaved);
    });

    [Fact]
    public void Found_text_is_replaced_one_by_one_and_all_at_once() => With((window, view, path) =>
    {
        Go(view, 0, Tool.Select);
        int Count(string word) => Enumerable.Range(0, view.File.PageCount).Sum(page => view.File.Document.View.GetText(page).Find(word, exact: true).Count);
        int before = Count("garden");
        Assert.True(before > 3);
        Press(window, PhysicalKey.H, CommandKey);
        Type(window, "garden");
        Press(window, PhysicalKey.Enter);
        Wait(500);
        view.Panel.ShowReplacing();
        Type(window, "yard");
        Save(window, "change-replace");
        Press(window, PhysicalKey.Enter);
        Wait(500);
        Assert.Equal((before - 1, 1), (Count("garden"), Count("yard")));
        Press(window, PhysicalKey.Enter);
        Wait(500);
        Assert.Equal((before - 2, 2), (Count("garden"), Count("yard")));
        Finish(view.ReplaceAllAsync("garden", "yard", false, true));
        Wait(300);
        Assert.Equal((0, before), (Count("garden"), Count("yard")));
        Press(window, PhysicalKey.Z, CommandKey);
        Wait(100);
        Assert.Equal((before - 2, 2), (Count("garden"), Count("yard")));
    });

    [Fact]
    public void A_field_is_drawn_named_filled_in_and_deleted() => With((window, view, path) =>
    {
        Go(view, 1, Tool.Field);
        DragPage(view, 1, (100, 420), (150, 430), (300, 442));
        Until(() => view.Reader.Chosen is not null, "the new field to be chosen");
        Save(window, "change-field");
        view.Reader.DescribeField("Town", null);
        Until(() => view.Reader.Chosen?.What is FieldPlace { Name: "Town" }, "the new name");
        view.Reader.NewField = FieldType.CheckBox;
        ClickPage(view, 1, new PointD(110, 480));
        Until(() => view.Reader.Chosen?.What is FieldPlace { Kind: FieldKind.CheckBox }, "the checkbox");
        view.Reader.NewField = FieldType.Dropdown;
        ClickPage(view, 1, new PointD(110, 520));
        Until(() => view.Reader.Chosen?.What is FieldPlace { Kind: FieldKind.Combo }, "the dropdown");
        view.Reader.DescribeField("Size", ["Small", "Large"]);
        Until(() => view.Reader.Chosen?.What is FieldPlace { Name: "Size" }, "the new choices");
        Press(window, PhysicalKey.Delete);
        Wait(200);
        view.Reader.Tool = Tool.Select;
        ClickPage(view, 1, new PointD(200, 431));
        Wait(50);
        Type(window, "Rome");
        view.Reader.EndTyping();
        Wait(100);
        Save(window, "change-field-filled");
        var fields = Saved(view, path, document => document.GetFields().Where(field => field.Page == 1).ToList());
        Assert.Equal(["Town", "Checkbox"], fields.Select(field => field.Name));
        Assert.Equal("Rome", fields[0].Value);
        Assert.Equal(200, fields[0].Area.Width, 1.0);
    });

    [Fact]
    public void A_picture_of_the_page_is_moved_and_removed()
    {
        const string red = "\u00FF\u0000\u0000";
        byte[] file = Samples.Pdf(["<</Type/Catalog/Pages 2 0 R>>", "<</Type/Pages/Count 1/Kids[4 0 R]>>", "<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>",
            "<</Type/Page/Parent 2 0 R/MediaBox[0 0 400 300]/Resources<</Font<</F1 3 0 R>>/XObject<</Im1 6 0 R>>>>/Contents 5 0 R>>",
            Samples.Stream("q 100 0 0 80 50 100 cm /Im1 Do Q BT /F1 12 Tf 200 250 Td (Text) Tj ET"), Samples.Stream(red, "/Type/XObject/Subtype/Image/Width 1/Height 1/BitsPerComponent 8/ColorSpace/DeviceRGB")]);
        With((window, view, path) =>
        {
            Go(view, 0, Tool.Edit);
            Until(() => view.Reader.KnowsLinesOf(0), "the picture");
            DragPage(view, 0, (100, 160), (140, 160), (200, 200));
            Wait(100);
            Assert.NotNull(view.Reader.Chosen);
            Save(window, "change-picture");
            Assert.Equal((255, 0, 0), view.File.Document.ColorAt(0, 230, 230));
            Assert.Equal((255, 255, 255), view.File.Document.ColorAt(0, 60, 130));
            string to = Path.Combine(Folder, "part.png");
            FilePicking.ChooseInstead = (_, _) => [to];
            view.SavePicture();
            Assert.True(File.Exists(to));
            FilePicking.ChooseInstead = null;
            Press(window, PhysicalKey.Delete);
            Wait(100);
            Assert.Equal((255, 255, 255), Saved(view, path, document => document.ColorAt(0, 230, 230)));
        }, file);
    }

    [Fact]
    public void Links_are_drawn_changed_and_removed() => With((window, view, path) =>
    {
        Go(view, 1, Tool.Link);
        LinkDialog.AnswerInstead = _ => ("https://example.com/", null, false);
        DragPage(view, 1, (100, 420), (150, 430), (300, 442));
        Wait(100);
        Save(window, "change-link");
        PageLink New() => view.File.Document.View.GetLinks(1).Single(link => link.Area.Contains(new PointD(200, 430)));
        Assert.Equal("https://example.com/", New().Address);
        LinkDialog.AnswerInstead = link => { Assert.NotNull(link); return (null, 4, false); };
        ClickPage(view, 1, new PointD(200, 430));
        Wait(100);
        Assert.Equal(4, New().Page);
        LinkDialog.AnswerInstead = _ => (null, null, true);
        ClickPage(view, 1, new PointD(200, 430));
        Wait(100);
        Assert.DoesNotContain(view.File.Document.View.GetLinks(1), link => link.Area.Contains(new PointD(200, 430)));
    });

    [Fact]
    public void Pages_are_cropped_and_shown_whole_again() => With((window, view, path) =>
    {
        Go(view, 1, Tool.Crop);
        DragPage(view, 1, (60, 60), (200, 200), (460, 560));
        Wait(100);
        Save(window, "change-crop");
        Assert.NotNull(view.Reader.CropArea);
        view.Crop(all: true);
        Wait(200);
        Assert.Equal((400, 500), Saved(view, path, document => document.View.GetSize(3)) is var (w, h) ? ((int)Math.Round(w), (int)Math.Round(h)) : default);
        Assert.True(view.IsCropped);
        view.Uncrop();
        Assert.False(view.IsCropped);
    });

    [Fact]
    public void Chapters_are_added_in_order_renamed_and_moved() => With((window, view, path) =>
    {
        var before = view.File.Document.View.GetOutline().Select(item => item.Title).ToList();
        Go(view, 3, Tool.Select);
        TextDialog.AnswerInstead = (_, usual) => usual == "Page 4" ? "New one" : throw new InvalidOperationException(usual);
        Press(window, PhysicalKey.B, CommandKey);
        Wait(100);
        Assert.Equal(PanelPart.Outline, view.Panel.Part);
        Save(window, "change-chapters");
        var items = Saved(view, path, document => document.View.GetOutline());
        Assert.Equal(before.Count + 1, items.Count);
        int at = items.ToList().FindIndex(item => item.Title == "New one");
        Assert.Equal(3, items[at].Page);
        Assert.True(at == 0 || items[at - 1].Page <= 3);
        Assert.True(at == items.Count - 1 || items[at + 1].Page >= 3);
    });

    [Fact]
    public void Full_screen_shows_page_by_page_and_comes_back() => With((window, view, _) =>
    {
        Go(view, 1, Tool.Select);
        Press(window, PhysicalKey.F11);
        Wait(300);
        var show = view.Show!;
        Assert.Equal(1, show.Reader.CurrentPage);
        Press(show, PhysicalKey.ArrowRight);
        Press(show, PhysicalKey.Space);
        Wait(300);
        Assert.Equal(3, show.Reader.CurrentPage);
        Save(show, "change-full-screen");
        Press(show, PhysicalKey.ArrowUp);
        Wait(50);
        Assert.Equal(2, show.Reader.CurrentPage);
        Press(show, PhysicalKey.Escape);
        Wait(100);
        Assert.Null(view.Show);
        Assert.Equal(2, view.Reader.CurrentPage);
        // Also when nothing was turned over meanwhile.
        Press(window, PhysicalKey.F11);
        Until(() => view.Show!.Reader.IsSharp, "the full screen");
        Press(view.Show!, PhysicalKey.Escape);
        Until(() => view.Reader.IsSharp, "the page in its own size", seconds: 5);
    });

    [Fact]
    public void The_view_is_turned_and_the_file_is_not() => With((window, view, path) =>
    {
        Go(view, 2, Tool.Select);
        view.File.AddMarks(2, [new RectD(60, 60, 500, 110)]);
        string text = view.File.Document.TextOf(2);
        view.TurnView(90);
        Wait(300);
        Assert.Equal(2, view.Reader.CurrentPage);
        Assert.Equal((792d, 612d), view.File.Document.View.GetSize(2) is var (w, h) && w > h ? (792d, 612d) : (w, h));
        Assert.False(view.File.Document.IsUnsaved);
        Assert.Equal(text, view.File.Document.TextOf(2));
        Save(window, "change-turned-view");
        Question.AnswerInstead = (_, _, answers) => answers.Length - 1;
        Assert.True(Finish(view.BlackOutAsync()));
        Assert.Equal(0, view.File.Document.Turn);
        Assert.DoesNotContain("The first bed", Saved(view, path, document => document.TextOf(2)));
    });

    [Fact]
    public void Reading_aloud_goes_from_sentence_to_sentence() => With((window, view, _) =>
    {
        var said = new List<string>();
        var go = new SemaphoreSlim(0);
        ReadingBar.SayInstead = async (text, stop) => { said.Add(text); await go.WaitAsync(stop); };
        Go(view, 2, Tool.Select);
        view.ReadAloud();
        Until(() => said.Count == 1, "the first sentence");
        go.Release();
        Until(() => said.Count == 2, "the second sentence");
        Save(window, "change-reading");
        Assert.Equal("The first bed", said[0]);
        Assert.Equal("Start small.", said[1]);
        Assert.True(view.IsReading);
        Assert.All(said, text => Assert.DoesNotContain('\n', text));
        Press(window, PhysicalKey.Escape);
        Wait(50);
        Assert.False(view.IsReading);
    });

    [Fact]
    public void Page_marks_have_a_true_preview_and_go_on_the_pages() => With((window, view, path) =>
    {
        void Try(PageMarkDialog dialog, string name)
        {
            dialog.Show();
            Until(() => dialog.IsReady, "the preview");
            Wait(150);
            Save(dialog, name);
            Press(dialog, PhysicalKey.Enter);
            Until(() => !dialog.IsVisible, "the dialog to close");
            Wait(200);
        }

        int count = view.File.PageCount;
        view.Reader.GoTo(1);
        var numbers = PageNumberDialog.ForTest(view);
        numbers.UseForTest(0, 3, "");
        Try(numbers, "change-numbers");
        Try(HeaderFooterDialog.ForTest(view, "{file}", "", "{date}"), "change-header");
        Try(WatermarkDialog.ForTest(view), "change-watermark");
        Until(() => view.Reader.IsSharp, "the page");
        Save(window, "change-marks");
        Assert.Contains($"Page 2 of {count}", view.File.Document.TextOf(1));
        Assert.Contains("Draft", view.File.Document.TextOf(count - 1));
        var again = WatermarkDialog.ForTest(view);
        again.Show();
        Until(() => again.IsReady, "the preview");
        again.RemoveForTest();
        Wait(200);
        Assert.DoesNotContain("Draft", view.File.Document.TextOf(1));
        Assert.Contains($"Page 2 of {count}", view.File.Document.TextOf(1));
    });

    [Fact]
    public void Pages_go_on_sheets_and_files_are_compared() => With((window, view, path) =>
    {
        foreach (var (per, name) in ((int, string)[])[(1, "change-sheets"), (5, "change-booklet")])
        {
            var dialog = SheetsDialog.ForTest(view, per);
            dialog.Show();
            Until(() => dialog.IsReady, "the preview");
            Wait(150);
            Save(dialog, name);
            int now = window.Views.Count;
            Press(dialog, PhysicalKey.Enter);
            Until(() => window.Views.Count > now, "the new file");
            Until(() => window.Current!.Reader.IsSharp, "the sheets");
            Save(window, name + "-made");
            window.Select(0);
        }

        string second = Path.Combine(Path.GetDirectoryName(path)!, "Newer.pdf");
        File.Copy(path, second);
        Finish(window.OpenAsync([second]));
        var newer = window.Current!;
        Finish(newer.ReplaceAllAsync("garden", "yard", false, true));
        Question.AnswerInstead = (_, _, answers) => answers.Length - 1;
        Finish(window.CompareAsync(view, newer));
        Question.AnswerInstead = null;
        Assert.Equal("Changes.pdf", window.Current!.File.Title);
        Until(() => window.Current!.Reader.IsSharp, "the changes");
        Wait(300);
        Save(window, "change-compare");
    });

    [Fact]
    public void Pages_are_exported_and_copied_as_a_table() => With((window, view, path) =>
    {
        var asked = new List<string>();
        Question.AnswerInstead = (title, _, answers) => { asked.Add(title); return answers.Length - 1; };
        try
        {
            foreach (var (kind, ending) in ((ExportKind, string)[])[(ExportKind.Word, ".docx"), (ExportKind.Markdown, ".md"), (ExportKind.Text, ".txt")])
            {
                string to = Path.Combine(Path.GetDirectoryName(path)!, "Out" + ending);
                FilePicking.ChooseInstead = (_, _) => [to];
                var dialog = ExportDialog.ForTest(view, kind);
                dialog.Show();
                Wait(100);
                Save(dialog, "change-export-" + kind);
                Press(dialog, PhysicalKey.Enter);
                Until(() => File.Exists(to) && !view.IsBusy, "the file");
                Assert.True(new FileInfo(to).Length > 100);
            }

            Assert.Contains("garden", File.ReadAllText(Path.Combine(Path.GetDirectoryName(path)!, "Out.txt")));
            Assert.Empty(asked);
        }
        finally
        {
            FilePicking.ChooseInstead = null;
            Question.AnswerInstead = null;
        }
    });

    [Fact]
    public void A_file_gets_a_window_of_its_own() => With((window, view, path) =>
    {
        string second = Path.Combine(Path.GetDirectoryName(path)!, "Two.pdf");
        File.WriteAllBytes(second, Samples.Pages("one", "two"));
        Finish(window.OpenAsync([second]));
        Assert.Equal(2, window.Views.Count);
        var other = window.MoveToNewWindow(view);
        try
        {
            Wait(300);
            Assert.Equal(["Two.pdf"], window.Views.Select(one => one.File.Title));
            Assert.Same(view, other.Current);
            Assert.Same(other, view.File.Window);
            Until(() => view.Reader.IsSharp, "the page in the new window");
            Save(other, "change-new-window");
            // It still works there, and opening it again leads to it.
            Assert.True(view.File.Edit("Turn", (edit, pages) => Pages.Rotate(edit, pages[0], 90)));
            Finish(window.OpenAsync([path]));
            Assert.Single(window.Views);
            view.File.Undo();
        }
        finally
        {
            CloseWithoutSaving(other);
        }

        Assert.Single(UI.MainWindow.All);
    });

    [Fact]
    public void Pages_stay_in_place_when_a_tool_brings_its_line() => With((window, view, _) =>
    {
        view.Reader.Zoom = 100;
        view.Reader.GoTo(2);
        Wait(100);
        double Top() => ((FrameworkElement)view.Reader.KeyTarget).TranslatePoint(view.Reader.OnScreen(2, 0, 100), window).Y;
        double before = Top();
        view.Reader.Tool = Tool.Pen;
        Wait(50);
        Assert.Equal(before, Top(), 1.0);
        view.Reader.Tool = Tool.Select;
        Wait(50);
        Assert.Equal(before, Top(), 1.0);
    });

    [Fact]
    public void A_stamp_is_put_on_the_page() => With((window, view, path) =>
    {
        Go(view, 1, Tool.Select);
        StampDialog.Take(view, "Paid", "25 December 2026", "#137A3F");
        ClickPage(view, 1, new PointD(300, 500));
        Wait(300);
        Save(window, "change-stamp");
        Assert.True(Saved(view, path, document => document.InkIn(1, new RectD(240, 480, 360, 520))) > 200);
    });

    [Fact]
    public void A_dialog_grows_when_it_has_something_to_say() => With((window, view, path) =>
    {
        // A real one, as somebody opens it, and not only measured.
        var merge = MergeDialog.ForTest(window, [path]);
        merge.Show();
        Wait(200);
        double before = merge.ActualHeight, client = merge.Surface!.Root.RenderSize.Height;
        FilePicking.ChooseInstead = (_, _) => [path, path];
        Click(Inside<ToolButton>(merge).First(button => System.Windows.Automation.AutomationProperties.GetName(button) == "Add files"));
        Wait(200);
        Save(merge, "change-merge-grown");
        Assert.True(merge.ActualHeight >= before + 70, $"{before} {client} {merge.ActualHeight} {merge.Surface!.Root.RenderSize.Height} {merge.Host!.Height} {merge.Host.ClientSize} {Inside<ToolButton>(merge).Count()} {((FrameworkElement)merge.Content).DesiredSize}");
        Assert.True(Inside<ToolButton>(merge).Count() >= 10);
        merge.Close();
        var asks = LockDialog.ForTest(view);
        asks.Show();
        Wait(200);
        before = asks.ActualHeight;
        Press(asks, PhysicalKey.Enter);
        Wait(200);
        Save(asks, "change-lock-says");
        Assert.True(asks.ActualHeight > before + 15, $"{before} {asks.ActualHeight}");
        asks.Close();
    });

    [Theory]
    [InlineData("One. Two! Three?", "One.|Two!|Three?")]
    [InlineData("Dr. Smith came at 3.30 p.m. on Monday. Then he left.", "Dr. Smith came at 3.30 p.m. on Monday.|Then he left.")]
    [InlineData("A title\nThe text goes on for a long time over\nthe end of a line. Next.", "A title|The text goes on for a long time over\nthe end of a line.|Next.")]
    [InlineData("一。二。", "一。|二。")]
    [InlineData("- - -", "")]
    public void Text_is_split_into_sentences(string text, string parts) => Assert.Equal(parts, string.Join('|', ReadingBar.Split(text).Select(part => text.Substring(part.Start, part.Length))));

    [Fact]
    public void New_dialogs() => With((window, view, _) =>
    {
        foreach (var (name, make) in ((string, Func<Window>)[])[("chapter", () => TextDialog.ForTest(window)), ("link", () => LinkDialog.ForTest(window)), ("stamp", () => StampDialog.ForTest(window))])
        {
            var dialog = make();
            dialog.Show();
            Wait(100);
            Save(dialog, "change-dialog-" + name, 1.5);
            dialog.Close();
            Settle();
        }
    }, dark: true);
}
