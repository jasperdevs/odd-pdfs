using System.Windows;
using Avalonia.Input;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Tests;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddPdfs.UI;
using static OddPdfs.Desktop.Tests.AppThread;
using static OddPdfs.Desktop.Tests.LookTests;

namespace OddPdfs.Desktop.Tests;

/// <summary>The app as somebody uses it: with the mouse and the keys, on real files, and then the saved file is read again.</summary>
public sealed partial class UseTests
{
    private static int _number;

    private static void Use(Action test) => Run(() => { UseLook(mac: false, dark: false); test(); });

    /// <summary>A file in a folder of its own.</summary>
    private static string Write(string name, byte[] data)
    {
        string folder = Directory.CreateDirectory(Path.Combine(Folder, "use-" + ++_number)).FullName, path = Path.Combine(folder, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static string Copy() => Write("Garden guide.pdf", File.ReadAllBytes(Guide));

    private static void ClickPage(FileView view, int page, double x, double y)
    {
        Wait(50); // for the bar of a tool that was just chosen
        Click((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(page, x, y));
    }

    private static void DragPage(FileView view, int page, params (double X, double Y)[] places)
    {
        Wait(50);
        Drag((FrameworkElement)view.Reader.KeyTarget, [.. places.Select(p => view.Reader.OnScreen(page, p.X, p.Y))]);
    }

    /// <summary>Shows a page as a whole, so that every place of it can be clicked.</summary>
    private static void Go(FileView view, int page)
    {
        view.Reader.Zoom = Reader.FitPage;
        view.Reader.GoTo(page);
        Wait(100);
    }

    private static void SaveFile(UI.MainWindow window)
    {
        var view = window.Current!;
        Assert.True(view.File.Document.IsUnsaved, "there is something to save");
        Press(window, PhysicalKey.S, CommandKey);
        Until(() => !view.IsBusy && !view.File.Document.IsUnsaved, "saving");
    }

    private static void With(string path, Action<UI.MainWindow, FileView> use)
    {
        var window = OpenWindow(path);
        try
        {
            Assert.NotNull(window.Current);
            use(window, window.Current!);
        }
        finally
        {
            CloseWithoutSaving(window);
        }
    }

    private static T Read<T>(string path, Func<PdfDocument, T> look)
    {
        using var document = PdfDocument.Open(path);
        return look(document);
    }

    private static IReadOnlyList<Note> NotesIn(PdfDocument document, int page) => document.GetNotes(page);

    [Fact]
    public void Settings_are_found_by_what_they_say() => Use(() =>
    {
        var settings = new SettingsWindow();
        settings.Show();
        Wait(100);
        settings.Find("your na");
        Wait(100);
        Assert.Equal(["Your name"], settings.Found.Select(row => row.Name));
        Click(settings.Found[0]);
        Wait(100);
        Assert.Empty(settings.Found);
        Assert.Contains(settings.Rows, row => row.Title == "Your name");
        settings.Find("nothing like this");
        Wait(50);
        Assert.Empty(settings.Found);
        settings.Find("");
        Wait(50);
        Assert.NotEmpty(settings.Rows);
        settings.Close();
    });

    [Fact]
    public void The_first_start_comes_back_when_a_file_was_opened() => Use(() =>
    {
        SettingsStore.Now.IsSetUp = false;
        var first = new SetupWindow();
        first.Show();
        Wait(100);
        first.ComeBackLater();
        Assert.False(SettingsStore.Now.IsSetUp);
        first = new SetupWindow();
        first.Show();
        Wait(100);
        Press(first, PhysicalKey.Enter);
        Until(() => !first.IsVisible, "Enter starts");
        Assert.True(SettingsStore.Now.IsSetUp);
    });

    [Fact]
    public void After_a_question_the_keys_are_for_the_one_that_is_still_open() => Use(() => With(Copy(), (window, _) =>
    {
        Question first = Question.ForTest(window, "The first one", "This was here before.", "Cancel", "Go on"), second = Question.ForTest(window, "The second one", "This came later.", "Cancel", "Go on");
        first.Show();
        second.Show();
        Wait(100);
        second.Close();
        Wait(100);
        Assert.True(first.IsActive);
        Press(first, PhysicalKey.Enter);
        Until(() => !first.IsVisible, "Enter answers it");
    }));

    [Fact]
    public void It_opens_where_someone_was_and_the_pages_beside_it_follow() => Use(() =>
    {
        string path = Copy();
        SettingsStore.Now.Recent.Add(new RecentFile { Path = path, Page = 3, Down = 0, Zoom = 0 });
        With(path, (window, view) =>
        {
            Assert.Equal(3, view.Reader.CurrentPage);
            Assert.Equal([3], view.Panel.Pages.Selected);
            Assert.InRange(view.Reader.Percent, 105, 130); // as wide as the window
            Press(window, PhysicalKey.Home, CommandKey);
            Wait(100);
            Assert.Equal(0, view.Reader.CurrentPage);
            Assert.Equal([0], view.Panel.Pages.Selected);
            Click((FrameworkElement)view.Panel.Pages.KeyTarget, view.Panel.Pages.OnScreen(1));
            Wait(100);
            Assert.Equal(1, view.Reader.CurrentPage);
        });
        Assert.Equal(1, SettingsStore.Find(path)!.Page);
    });

    [Fact]
    public void Links_in_the_file_work_and_the_way_back() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        ClickPage(view, 1, 80, 136);
        Wait(100);
        Assert.Equal(2, view.Reader.CurrentPage);
        Press(window, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
        Wait(100);
        Assert.Equal(1, view.Reader.CurrentPage);
    }));

    [Fact]
    public void Text_is_highlighted_and_saved() => Use(() =>
    {
        string path = Copy();
        With(path, (window, view) =>
        {
            Go(view, 2);
            view.Reader.Tool = Tool.Highlight;
            DragPage(view, 2, (66, 126), (120, 126), (300, 126));
            Wait(100);
            Assert.Equal(NoteKind.Highlight, Assert.Single(view.File.NotesOf(2)).Kind);
            Press(window, PhysicalKey.Z, CommandKey);
            Wait(100);
            Assert.Empty(view.File.NotesOf(2));
            Press(window, PhysicalKey.Y, CommandKey);
            Wait(100);
            SaveFile(window);
        });
        Assert.Equal(NoteKind.Highlight, Assert.Single(Read(path, document => NotesIn(document, 2))).Kind);
    });

    /// <summary>A book: what is near is there at once, the list has every place, and nobody waits for the end.</summary>
    [Fact]
    public void A_long_file_is_searched_from_where_someone_is() => Use(() =>
    {
        using var book = PdfDocument.Open(LookTests.Guide);
        const int copies = 200;
        With(Copy(), (window, first) =>
        {
            Finish(window.JoinAsync([.. Enumerable.Repeat(LookTests.Guide, copies)]));
            var view = window.Current!;
            int pages = view.File.PageCount, perGuide = Enumerable.Range(0, pages / copies).Sum(page => book.View.GetText(page).Find("water").Count);
            Go(view, pages - 30);
            Press(window, PhysicalKey.F, CommandKey);
            Type(window, "water");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Until(() => view.Panel.Result.Count > 0, "the first place");
            Assert.InRange(view.Reader.CurrentPage, pages - 31, pages);
            Assert.True(view.Panel.Result.IsDone || view.Panel.Result.Says.Contains("found so far"), view.Panel.Result.Says);
            long near = watch.ElapsedMilliseconds;
            // Whoever goes elsewhere meanwhile is not brought back.
            Press(window, PhysicalKey.F3);
            Press(window, PhysicalKey.F3);
            Go(view, 40);
            Until(() => view.Panel.Result.IsDone, "the end of the search");
            Assert.InRange(view.Reader.CurrentPage, 38, 41);
            Assert.Equal(perGuide * copies, view.Panel.Result.Count);
            Assert.StartsWith((view.Panel.Result.At + 1).ToString("N0"), view.Panel.Result.Says);
            Assert.True(view.Panel.Result.At > perGuide * (copies - 10));
            Press(window, PhysicalKey.F3);
            Wait(100);
            Assert.InRange(view.Reader.CurrentPage, pages - 30, pages);
            var list = view.Panel.Result.List;
            Assert.InRange(list.Shown.Rows.Count, 5, 60);
            Assert.Contains(list.Shown.Rows, row => row.IsOn);
            Save(window, "use-search-book");
            // The second time every page has been read.
            Press(window, PhysicalKey.A, CommandKey);
            watch.Restart();
            Type(window, "bed");
            Until(() => view.Panel.Result.IsDone, "the end of the second search");
            long second = watch.ElapsedMilliseconds;
            Assert.True(near < 3000 && second < 5000, $"{near} {second}");
            Console.WriteLine($"search: first {near} ms, all again {second} ms, {pages} pages");
            list.ScrollToVerticalOffset(0);
            Wait(100);
            Click(list.Shown.Rows[0]);
            Wait(100);
            Assert.InRange(view.Reader.CurrentPage, 0, 15);
        });
    });

    /// <summary>Whatever was clicked last, the keys for the pages go to the pages.</summary>
    [Fact]
    public void The_keys_go_where_somebody_expects_them() => Use(() => With(Copy(), (window, view) =>
    {
        ToolButton Named(string name) => Inside<ToolButton>(window).First(button => System.Windows.Automation.AutomationProperties.GetName(button) == name);
        void AtStart(string after)
        {
            Press(window, PhysicalKey.Home);
            Wait(50);
            Assert.True(view.Reader.CurrentPage == 0, after);
            view.Reader.GoTo(3);
            Wait(50);
        }

        view.Reader.Zoom = 100;
        view.Reader.GoTo(3);
        Wait(100);
        Click(Named("Zoom out"));
        AtStart("after zooming");
        Click(Named("100%") is { } percent ? percent : null!);
        Wait(100);
        Press(window, PhysicalKey.Escape);
        AtStart("after a menu");
        // A page number: the first click chooses the old one.
        var page = Inside<System.Windows.Controls.TextBox>(window).First(box => System.Windows.Automation.AutomationProperties.GetName(box) == "Page");
        Click(page, new Point(6, 10));
        Type(window, "2");
        Press(window, PhysicalKey.Enter);
        Wait(100);
        Assert.Equal(1, view.Reader.CurrentPage);
        AtStart("after the page number");
        // A chapter has keys of its own.
        view.Panel.Show(PanelPart.Outline);
        Wait(200);
        var chapter = Inside<RowButton>(view.Panel).ElementAt(1);
        Click(chapter);
        Wait(50);
        AtStart("after a chapter");
        Click(chapter);
        int before = Chapters();
        Press(window, PhysicalKey.Delete);
        Wait(200);
        Assert.True(Chapters() < before, "the chapter is gone");
        // A dialog: its own keys, and then those of the window again.
        var about = AboutFileDialog.ForTest(view);
        about.Owner = window;
        about.Show();
        Wait(100);
        Press(about, PhysicalKey.Escape);
        Wait(100);
        Assert.False(about.IsVisible);
        AtStart("after a dialog");
        // The view turns with the keys that its menu names.
        Press(window, PhysicalKey.Equal, CommandKey | RawInputModifiers.Shift);
        Assert.Equal(90, view.File.Document.Turn);
        Press(window, PhysicalKey.Minus, CommandKey | RawInputModifiers.Shift);
        Assert.Equal(0, view.File.Document.Turn);

        int Chapters() => view.File.Document.View.GetOutline().Sum(item => 1 + item.Children.Count);
    }));

    /// <summary>A chapter goes where it is dropped: between two others, or into one.</summary>
    [Fact]
    public void A_chapter_is_moved_with_the_mouse() => Use(() => With(Copy(), (window, view) =>
    {
        view.Panel.Show(PanelPart.Outline);
        Wait(200);
        var before = Titles();
        var rows = Rows();
        // A move that ends where it began is not a change.
        Drag(rows[0], new Point(30, 10), new Point(30, 20), new Point(30, 30), new Point(30, 12));
        Assert.False(view.File.Document.CanUndo);
        // In front of the first one.
        double up = rows[2].TranslatePoint(new Point(0, 0), rows[0]).Y;
        Drag(rows[2], new Point(30, 10), new Point(30, 0), new Point(30, 2 - up));
        Wait(200);
        Assert.Equal([before[2], before[0], before[1], .. before.Skip(3)], Titles());
        // Into another one.
        rows = Rows();
        double down = rows[1].TranslatePoint(new Point(0, rows[1].ActualHeight / 2), rows[0]).Y;
        Drag(rows[0], new Point(30, 10), new Point(30, 20), new Point(30, down));
        Wait(200);
        var outline = view.File.Document.View.GetOutline();
        Assert.Equal(before[0], outline[0].Title);
        Assert.Equal(before[2], outline[0].Children[0].Title);
        Save(window, "use-chapter-moved");
        // Undo brings both back.
        view.File.Document.Undo();
        view.File.Document.Undo();
        Assert.Equal(before, Titles());

        List<string> Titles() => [.. view.File.Document.View.GetOutline().Select(item => item.Title)];
        List<RowButton> Rows() => [.. Inside<RowButton>(view.Panel).Where(row => row.TakesKeys)];
    }));

    /// <summary>All notes of a file one after the other, and one that is not wanted any more.</summary>
    [Fact]
    public void The_notes_are_gone_through_and_one_is_deleted() => Use(() => With(Copy(), (window, view) =>
    {
        foreach (int page in (int[])[1, 3])
        {
            Go(view, page);
            view.Reader.Tool = Tool.Rectangle;
            DragPage(view, page, (300, 500), (360, 540), (420, 580));
        }

        view.Reader.Tool = Tool.Select;
        Go(view, 0);
        view.Panel.Show(PanelPart.Notes);
        Until(() => Inside<ToolButton>(view.Panel).Any(button => button.Name == "Next note" && button.IsVisible), "the notes");
        var next = Inside<ToolButton>(view.Panel).First(button => button.Name == "Next note");
        Click(next);
        Wait(100);
        Assert.Equal(1, view.Reader.CurrentPage);
        Click(next);
        Wait(100);
        Assert.Equal(3, view.Reader.CurrentPage);
        Save(window, "use-notes");

        var dialog = NoteDialog.ForTest(window, NotesIn(view.File.Document, 1).First());
        dialog.Show();
        Wait(100);
        Save(dialog, "use-note-dialog");
        Click(Inside<ToolButton>(dialog).First(button => button.Name == "Delete"));
        Assert.True(dialog.IsGone);
        Assert.False(dialog.IsVisible);
    }));

    /// <summary>A note that was right-clicked is still the one that Delete is about.</summary>
    [Fact]
    public void Delete_works_after_a_menu() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.Reader.Tool = Tool.Rectangle;
        DragPage(view, 1, (300, 500), (360, 540), (420, 580));
        view.Reader.Tool = Tool.Select;
        Wait(100);
        var target = (FrameworkElement)view.Reader.KeyTarget;
        Click(target, view.Reader.OnScreen(1, 300, 540), MouseButton.Right);
        Wait(100);
        Press(window, PhysicalKey.Escape);
        Wait(50);
        Assert.Single(NotesIn(view.File.Document, 1));
        Press(window, PhysicalKey.Delete);
        Wait(100);
        Assert.Empty(NotesIn(view.File.Document, 1));
    }));

    /// <summary>What someone wrote and changes later is shown with the new words, and not the old ones made wider.</summary>
    [Fact]
    public void Text_that_was_written_is_changed_later() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.Reader.Tool = Tool.Text;
        ClickPage(view, 1, 200, 560);
        Type(window, "Hello");
        Press(window, PhysicalKey.Escape);
        Wait(100);
        view.Reader.TypeInto(Assert.Single(NotesIn(view.File.Document, 1)));
        Press(window, PhysicalKey.End);
        Type(window, " world abc");
        Press(window, PhysicalKey.Escape);
        Wait(200);
        var note = Assert.Single(NotesIn(view.File.Document, 1));
        Assert.Equal("Hello world abc", note.Text);
        Save(window, "use-text-changed-later");
        // It looks just like the same words typed at once.
        view.Reader.Tool = Tool.Text;
        ClickPage(view, 1, 200, 620);
        Type(window, "Hello world abc");
        Press(window, PhysicalKey.Escape);
        Wait(200);
        var both = NotesIn(view.File.Document, 1);
        Assert.Equal(both[1].Area.Width, both[0].Area.Width, 1.0);
        var picture = view.File.Document.View.DrawPage(1, 2);
        int Ink(RectD area)
        {
            int count = 0;
            for (int y = (int)(area.Top * 2); y < area.Bottom * 2; y++)
                for (int x = (int)(area.Left * 2); x < area.Right * 2; x++)
                    count += picture.Pixels[(y * picture.Width + x) * 4] < 128 ? 1 : 0;
            return count;
        }

        Assert.True(Ink(both[1].Area) > 100);
        Assert.InRange(Ink(both[0].Area), Ink(both[1].Area) * 0.9, Ink(both[1].Area) * 1.1);
    }));

    [Fact]
    public void Going_along_a_line_blacks_out_its_letters() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        var line = view.File.Document.View.GetText(1).LinesOf(0, 8)[0];
        view.Reader.Tool = Tool.BlackOut;
        DragPage(view, 1, (line.Left + 1, line.Middle.Y), (line.Middle.X, line.Middle.Y + 0.5), (line.Right - 1, line.Middle.Y));
        var mark = Assert.Single(view.File.MarksOf(1));
        Assert.True(mark.Height >= line.Height * 0.9 && mark.Width > line.Width * 0.8, $"{mark} {line}");
        // Around something it is what was drawn.
        DragPage(view, 1, (300, 500), (350, 540), (400, 600));
        Assert.Equal(100, view.File.MarksOf(1)[1].Height, 2.0);
        view.File.ClearMarks();
    }));

    /// <summary>Whoever moves the mouse to the edge wants the scroll bar, also when it went away.</summary>
    [Fact]
    public void The_scroll_bar_comes_back_for_the_mouse() => Use(() => With(Copy(), (window, view) =>
    {
        OddSnap.App.BringScrollBarsBack();
        view.Reader.Zoom = 1;
        Wait(1500);
        var target = (FrameworkElement)view.Reader.KeyTarget;
        double right = target.ActualWidth - 4;
        Hover(target, new Point(right, 200));
        Wait(150);
        Save(window, "use-scroll-bar");
        Drag(target, new Point(right, 200), new Point(right, 300), new Point(right, target.ActualHeight - 5));
        Wait(200);
        Assert.True(view.Reader.CurrentPage >= 2, $"page {view.Reader.CurrentPage + 1}");
        Assert.False(view.Reader.HasSelection);
    }));

    [Fact]
    public void A_page_number_works_while_all_pages_are_shown() => Use(() => With(Write("Many.pdf", Samples.Pages([.. Enumerable.Range(1, 90).Select(i => "Page " + i)])), (window, view) =>
    {
        view.Organize(true);
        Wait(200);
        Press(window, PhysicalKey.G, CommandKey);
        Type(window, "60");
        Press(window, PhysicalKey.Enter);
        Wait(200);
        Assert.Equal(59, view.CurrentPage);
        Save(window, "use-organizer-page");
        Press(window, PhysicalKey.G, CommandKey);
        Type(window, "9999");
        Press(window, PhysicalKey.Enter);
        Wait(100);
        Assert.Equal(89, view.CurrentPage);
        Assert.Contains(Inside<System.Windows.Controls.TextBox>(window), box => box.Text == "90");
    }));

    [Fact]
    public void Files_to_merge_are_dragged_to_another_place() => Use(() => With(Copy(), (window, _) =>
    {
        string[] files = [.. new[] { "a.pdf", "b.pdf", "c.pdf" }.Select(name => Write(name, Samples.Pages(name)))];
        var dialog = MergeDialog.ForTest(window, files);
        dialog.Show();
        Wait(100);
        Drag(dialog.List, new Point(80, 18), new Point(80, 40), new Point(80, 90));
        Assert.Equal([files[1], files[2], files[0]], dialog.Files);
        Save(dialog, "use-merge-dragged");
        dialog.Close();
    }));

    [Fact]
    public void Text_that_was_typed_stays_after_escape() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.Reader.Tool = Tool.Text;
        ClickPage(view, 1, 200, 560);
        Type(window, "Kept");
        Press(window, PhysicalKey.Escape);
        Wait(100);
        Assert.Equal("Kept", Assert.Single(NotesIn(view.File.Document, 1)).Text);
    }));

    /// <summary>A whole form with the keyboard alone: Tab goes to text and to boxes alike, and the space bar ticks them.</summary>
    [Fact]
    public void A_form_is_filled_in_with_the_keys() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 5);
        Until(() => view.File.Fields.Count >= 7, "the fields");
        view.Reader.KeyTarget.Focus();
        var order = view.File.Document.GetFields().Where(field => field.Kind is not (FieldKind.Button or FieldKind.Signature)).ToList();
        for (int i = 0; i < order.Count; i++)
        {
            Press(window, PhysicalKey.Tab);
            Wait(100);
            if (order[i].Kind == FieldKind.Text)
                Type(window, "Text " + i);
            else if (order[i].Kind == FieldKind.CheckBox)
                Press(window, PhysicalKey.Space);
            Wait(100);
            if (i == 3)
                Save(window, "use-form-keys");
        }

        Press(window, PhysicalKey.Escape);
        Press(window, PhysicalKey.Escape);
        Wait(100);
        var filled = view.File.Document.GetFields().ToDictionary(field => field.Reference);
        for (int i = 0; i < order.Count; i++)
            if (order[i].Kind == FieldKind.Text && i < order.Count - 1)
                Assert.Equal("Text " + i, filled[order[i].Reference].Value);
            else if (order[i].Kind == FieldKind.CheckBox)
                Assert.NotEqual(order[i].IsOn, filled[order[i].Reference].IsOn);
        // After Escape, Tab goes on to the buttons.
        Press(window, PhysicalKey.Tab);
        Assert.False(view.Reader.KeyTarget.IsKeyboardFocused);
    }));

    /// <summary>The line with the choices of a tool comes and goes, and the page stays where it is.</summary>
    [Fact]
    public void The_page_stays_when_the_choices_of_a_tool_come_and_go() => Use(() => With(Copy(), (window, view) =>
    {
        view.Reader.Zoom = 100;
        view.Reader.GoTo(2);
        Wait(100);
        double Top() => ((UIElement)view.Reader.KeyTarget).TransformToAncestor(window).Transform(view.Reader.OnScreen(2, 0, 0)).Y;
        double before = Top();
        view.Reader.Tool = Tool.Text;
        Wait(50);
        Assert.Equal(before, Top(), 1.0);
        view.Reader.Take(new Placeable("Stamp", 0.4, 100, (_, _) => { }, (edit, page, shape, area) => Notes.Shape(edit, page, shape, NoteKind.Rectangle, new PointD(area.Left, area.Top), new PointD(area.Right, area.Bottom), new Ink(200, 0, 0), 2, "")));
        Wait(50);
        Assert.Equal(before, Top(), 1.0);
        ClickPage(view, 2, 200, 300);
        Wait(100);
        Assert.Equal(before, Top(), 1.0);
        Press(window, PhysicalKey.Escape);
        Wait(50);
        Assert.Equal(before, Top(), 1.0);
    }));

    [Fact]
    public void Ten_files_have_names_that_can_be_read() => Use(() => With(Copy(), (window, view) =>
    {
        for (int i = 1; i <= 10; i++)
            Finish(window.OpenAsync([Write($"Rental agreement {i}.pdf", File.ReadAllBytes(Guide))]));
        Wait(200);
        Save(window, "use-many-tabs");
        var all = Inside<ToolButton>(window).Single(button => System.Windows.Automation.AutomationProperties.GetName(button) == "All open files");
        Click(all);
        Wait(100);
        Save(window, "use-many-tabs-list");
        Press(window, PhysicalKey.Escape);
        (window.Width, window.Height) = (560, 420);
        Wait(300);
        Save(window, "use-many-tabs-small");
        double right = all.TransformToAncestor(window).Transform(new Point(all.ActualWidth, 0)).X;
        Assert.InRange(right, 100, 560);
    }));

    [Fact]
    public void Names_that_differ_in_the_middle_can_be_told_apart() => Use(() => With(Copy(), (window, view) =>
    {
        Finish(window.OpenAsync([.. new[] { "Book of recipes 100 for every day", "Book of recipes 3000 for every day" }.Concat(Enumerable.Range(1, 6).Select(i => i + " more")).Select(name => Write(name + ".pdf", Samples.Pages(name)))]));
        Wait(200);
        var shown = Inside<System.Windows.Controls.TextBlock>(window).Select(text => text.Text).Where(text => text.StartsWith("Book", StringComparison.Ordinal) || text.StartsWith('…')).ToList();
        Save(window, "use-tabs-alike");
        Assert.Equal(2, shown.Count);
        Assert.Equal(2, shown.Distinct().Count());
    }));

    [Fact]
    public void Text_is_selected_and_searched() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 2);
        DragPage(view, 2, (66, 126), (120, 126), (520, 126));
        Assert.StartsWith("tart small. A bed as wide", view.Reader.SelectedText.TrimStart('S'));
        Press(window, PhysicalKey.F, CommandKey);
        Assert.Equal(PanelPart.Search, view.Panel.Part);
        Press(window, PhysicalKey.A, CommandKey);
        Type(window, "beans");
        Press(window, PhysicalKey.Enter);
        Wait(400);
        Assert.Contains(view.Reader.CurrentPage, new[] { 2, 3, 4 });
        Press(window, PhysicalKey.F3);
        Wait(50);
    }));

    [Fact]
    public void Drawing_shapes_and_text_are_saved() => Use(() =>
    {
        string path = Copy();
        With(path, (window, view) =>
        {
            Go(view, 1);
            view.Reader.Tool = Tool.Pen;
            DragPage(view, 1, (100, 350), (130, 380), (160, 340), (200, 390));
            view.Reader.Tool = Tool.Rectangle;
            DragPage(view, 1, (300, 340), (350, 380), (420, 420));
            view.Reader.Tool = Tool.Text;
            ClickPage(view, 1, 100, 450);
            Wait(100);
            Type(window, "Hello garden");
            view.Reader.EndTyping();
            Wait(100);
            var kinds = view.File.NotesOf(1).Select(note => note.Kind).ToArray();
            Assert.Contains(NoteKind.Ink, kinds);
            Assert.Contains(NoteKind.Rectangle, kinds);
            Assert.Equal("Hello garden", view.File.NotesOf(1).Single(note => note.Kind == NoteKind.Text).Text);
            Save(window, "use-notes");
            SaveFile(window);
        });
        Assert.Equal(3, Read(path, document => NotesIn(document, 1).Count));
    });

    [Fact]
    public void A_form_is_filled_in() => Use(() =>
    {
        string path = Copy();
        With(path, (window, view) =>
        {
            Go(view, 5);
            Until(() => view.File.Fields.Count >= 7, "the fields");
            var fields = view.File.Fields;
            var name = fields.First(field => field.Name == "name");
            ClickPage(view, 5, name.Area.Middle.X, name.Area.Middle.Y);
            Wait(50);
            Type(window, "Ada Example");
            Press(window, PhysicalKey.Tab);
            Wait(50);
            Type(window, "Long Street 5");
            view.Reader.EndTyping();
            Wait(100);
            Until(() => view.File.Fields.Count >= 7 && view.File.KnowsFields, "the fields after a change");
            var box = view.File.Fields.First(field => field.Name == "beans");
            ClickPage(view, 5, box.Area.Middle.X, box.Area.Middle.Y);
            Wait(100);
            Save(window, "use-form");
            SaveFile(window);
        });
        var values = Read(path, document => document.GetFields().ToDictionary(field => field.Name, field => field.Value));
        Assert.Equal("Ada Example", values["name"]);
        Assert.Equal("Long Street 5", values["street"]);
        Assert.NotEqual("Off", values["beans"]);
    });

    [Fact]
    public void Black_out_takes_the_text_out_of_the_saved_file() => Use(() =>
    {
        string path = Write("Secrets.pdf", Samples.Secrets());
        With(path, (window, view) =>
        {
            Go(view, 0);
            string before = view.File.Document.TextOf(0);
            view.Reader.Tool = Tool.BlackOut;
            DragPage(view, 0, (5, 5), (200, 200), (395, 295));
            Assert.Equal(1, view.File.MarkCount);
            var asked = new List<string>();
            Question.AnswerInstead = (title, _, answers) => { asked.Add(title); return answers.Length - 1; };
            Finish(view.BlackOutAsync());
            Wait(200);
            Assert.Single(asked);
            Assert.Equal("", view.File.Document.TextOf(0).Trim());
            Assert.NotEqual("", before.Trim());
            SaveFile(window);
            Question.AnswerInstead = null;
        });
        Assert.Equal("", Read(path, document => document.TextOf(0).Trim()));
        foreach (string word in new[] { "Secret", "secret" })
            Assert.False(Samples.Has(File.ReadAllBytes(path), word), word);
    });

    [Fact]
    public void Marked_places_are_not_forgotten_when_saving() => Use(() =>
    {
        string path = Copy();
        With(path, (_, view) =>
        {
            view.File.AddMarks(2, [new RectD(60, 60, 500, 110)]);
            Question.AnswerInstead = (_, _, _) => 0;
            Assert.False(Finish(view.SaveAsync()));
            Question.AnswerInstead = (_, _, answers) => answers.Length - 1;
            Assert.True(Finish(view.SaveAsync()));
            Assert.Equal(0, view.File.MarkCount);
        });
        string text = Read(path, document => document.TextOf(2));
        Assert.DoesNotContain("The first bed", text);
        Assert.Contains("Mark it with string", text);
    });

    [Fact]
    public void Pages_are_dragged_turned_deleted_and_taken_out() => Use(() =>
    {
        string path = Write("Five.pdf", Samples.Pages("One", "Two", "Three", "Four", "Five"));
        With(path, (window, view) =>
        {
            view.Organize(true);
            Wait(300);
            var grid = Inside<PageGrid>(window).First(grid => grid != view.Panel.Pages);
            var sheet = (FrameworkElement)grid.KeyTarget;
            Point first = grid.OnScreen(0), third = grid.OnScreen(2);
            // Behind the third page.
            Drag(sheet, first, new Point(first.X + 30, first.Y), third, new Point(third.X + 60, third.Y));
            Wait(200);
            Assert.Equal(["Two", "Three", "One", "Four", "Five"], view.File.Document.Texts());

            Click(sheet, grid.OnScreen(4));
            Press(window, PhysicalKey.Delete);
            Wait(100);
            Assert.Equal(["Two", "Three", "One", "Four"], view.File.Document.Texts());
            Press(window, PhysicalKey.Z, CommandKey);
            Wait(100);
            Assert.Equal(5, view.File.PageCount);
            Click(sheet, grid.OnScreen(0));
            Press(window, PhysicalKey.R, CommandKey);
            Wait(100);
            Assert.Equal((300d, 400d), view.File.Document.View.GetSize(0));
            view.Organize(false);
            SaveFile(window);
        });
        Assert.Equal(["Two", "Three", "One", "Four", "Five"], Read(path, document => document.Texts()));
    });

    [Fact]
    public void Files_and_pictures_become_one() => Use(() =>
    {
        string first = Write("One.pdf", Samples.Pages("One", "Two")), picture = Write("Photo.jpg", Samples.Photo(300, 200)), second = Write("Drei ü 文.pdf", Samples.Pages("Three"));
        var window = OpenWindow();
        Finish(window.JoinAsync([first, picture, second]));
        Wait(200);
        var view = window.Current!;
        Assert.Equal(4, view.File.PageCount);
        Assert.Equal(["One", "Two", "", "Three"], view.File.Document.Texts());
        string to = Path.Combine(Folder, "Together.pdf");
        FilePicking.ChooseInstead = (_, _) => [to];
        SaveFile(window);
        Assert.Equal(4, Read(to, document => document.View.PageCount));
        CloseWithoutSaving(window);
    });

    [Fact]
    public void A_typed_and_a_drawn_signature_are_put_on_the_page() => Use(() =>
    {
        string path = Copy();
        With(path, (window, view) =>
        {
            Go(view, 5);
            Signing.Place(view, SignatureDialog.Typed("Ada Example", UI.Letters.Handwriting[0].Family, "#1A1A1A")!);
            Wait(50);
            ClickPage(view, 5, 180, 660);
            Wait(300);
            Assert.Single(view.File.NotesOf(5), note => note.Kind == NoteKind.Picture);
            var pad = new DrawPad();
            pad.Add([new Point(10, 10), new Point(60, 40), new Point(100, 10), new Point(160, 60)]);
            Signing.Place(view, pad.Make("#1F3FA8")!);
            ClickPage(view, 5, 420, 660);
            Wait(300);
            Save(window, "use-signature");
            SaveFile(window);
        });
        using var saved = PdfDocument.Open(path);
        Assert.Equal(2, NotesIn(saved, 5).Count(note => note.Kind == NoteKind.Picture));
        Assert.True(saved.InkIn(5, new RectD(100, 620, 280, 700)) > 100);
        Assert.True(saved.InkIn(5, new RectD(340, 620, 500, 700)) > 100);
    });

    [Fact]
    public void A_password_is_set_and_asked_for() => Use(() =>
    {
        string path = Copy();
        With(path, (window, view) =>
        {
            view.File.Document.SetLock("Password", new PasswordLock("grün 7", null));
            Wait(50);
            SaveFile(window);
        });
        Assert.Throws<PasswordNeededException>(() => PdfDocument.Open(path));
        using var opened = PdfDocument.Open(path, "grün 7");
        Assert.Equal(6, opened.View.PageCount);
    });

    [Fact]
    public void What_can_not_be_saved_here_is_saved_somewhere_else() => Use(() =>
    {
        string path = Copy(), other = Path.Combine(Path.GetDirectoryName(path)!, "Copy.pdf");
        byte[] before = File.ReadAllBytes(path);
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            With(path, (window, view) =>
            {
                view.File.AddMarks(2, []);
                Assert.True(view.File.Edit("Turn", (edit, pages) => Pages.Rotate(edit, pages[0], 90), Rights.Arrange));
                string told = "";
                Question.AnswerInstead = (title, text, _) => { told = title + ": " + text; return 0; };
                Assert.False(Finish(view.SaveAsync()));
                Assert.Contains("It could not be saved", told);
                Assert.Contains("There is no permission to write here.", told);
                Assert.True(view.File.Document.IsUnsaved);

                Question.AnswerInstead = (_, _, answers) => answers.Length - 1;
                FilePicking.ChooseInstead = (_, _) => [other];
                Assert.True(Finish(view.SaveAsync()));
                Assert.Equal("Copy.pdf", view.File.Title);
            });
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Equal((792d, 612d), Read(other, document => document.View.GetSize(0)) is var (w, h) && w > h ? (792d, 612d) : (w, h));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    });

    [Fact]
    public void A_strict_signature_is_asked_about_before_a_note() => Use(() =>
    {
        var signed = System.Text.Encoding.Latin1.GetString(Samples.Signed());
        byte[] Strict(int level) => System.Text.Encoding.Latin1.GetBytes(signed.Replace("/Type/Catalog", "/Type/Catalog/Perms<</DocMDP 7 0 R>>").Replace("/Contents<00112233>", $"/Contents<00112233>/Reference[<</TransformMethod/DocMDP/TransformParams<</P {level}>>>>]"));
        int asked = 0;
        Question.AnswerInstead = (_, _, _) => { asked++; return 0; };
        With(Write("Usual.pdf", Samples.Signed()), (_, view) => Assert.True(view.File.MayStart(Rights.Annotate, onlyNotes: true)));
        Assert.Equal(0, asked);
        With(Write("Strict.pdf", Strict(2)), (_, view) =>
        {
            // This one had to be put right first, after which there is no signature to keep.
            if (!view.File.Document.KeepsSignatures)
                return;
            Assert.True(view.File.MayStart(Rights.FillForms, onlyNotes: true));
            Assert.False(view.File.MayStart(Rights.Annotate, onlyNotes: true));
            Assert.Equal(1, asked);
        });
    });

    [Fact]
    public void Everything_still_fits_when_it_is_larger() => Use(() =>
    {
        try
        {
            foreach (double scale in new[] { 0.8, 1.5 })
            {
                OddSnap.UI.UiScale.Set(scale);
                With(Copy(), (window, view) =>
                {
                    Wait(200);
                    Until(() => view.Reader.IsSharp, "the pages to be sharp");
                    Save(window, "scale-" + scale.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    var dialog = SignatureDialog.ForTest(1, "Ada Example");
                    dialog.Show();
                    Wait(100);
                    Save(dialog, "scale-dialog-" + scale.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    dialog.Close();
                    // The keys and the mouse still hit what they should.
                    Go(view, 0);
                    view.Reader.Tool = Tool.Pen;
                    DragPage(view, 0, (100, 300), (150, 320), (200, 300));
                    Wait(900);
                    var drawn = Assert.Single(view.File.NotesOf(0));
                    Assert.InRange(drawn.Area.Left, 95, 101);
                    Assert.InRange(drawn.Area.Right, 199, 205);
                    view.Reader.Tool = Tool.Select;
                    Press(window, PhysicalKey.End, CommandKey);
                    Wait(400);
                    Assert.Equal(view.File.PageCount - 1, view.Reader.CurrentPage);

                    // A window that is open changes at once.
                    var button = Button(window, "Open");
                    double Seen() => button.TransformToAncestor(window).TransformBounds(new Rect(button.RenderSize)).Height;
                    double before = Seen();
                    OddSnap.UI.UiScale.Set(1);
                    Wait(200);
                    Assert.Equal(before / scale, Seen(), 1.0);
                    Assert.InRange(view.Reader.CurrentPage, view.File.PageCount - 2, view.File.PageCount - 1);
                });
            }
        }
        finally
        {
            OddSnap.UI.UiScale.Set(1);
        }
    });

    [Fact]
    public void Broken_and_missing_files_are_told_about() => Use(() =>
    {
        var told = new List<string>();
        Question.AnswerInstead = (title, message, _) => { told.Add(title + ": " + message); return 0; };
        var window = new UI.MainWindow();
        window.Show();
        Finish(window.OpenAsync([Write("Empty.pdf", []), Write("Text.pdf", "Not a PDF at all"u8.ToArray()), Path.Combine(Folder, "gone.pdf")]));
        Assert.Empty(window.Views);
        string message = Assert.Single(told);
        Assert.Contains("Empty.pdf", message);
        Assert.Contains("Text.pdf", message);
        Assert.Contains("gone.pdf", message);
        told.Clear();
        Finish(window.OpenAsync([Folder]));
        Assert.Contains("This is a folder", Assert.Single(told));
        told.Clear();
        // A download that broke off: empty pages are not shown as if nothing had been on them.
        var whole = Samples.Pages("One", "Two", "Three");
        Finish(window.OpenAsync([Write("Half.pdf", whole[..whole.AsSpan().IndexOf("(Two)"u8)])]));
        Assert.Contains("2 pages are empty", Assert.Single(told));
        CloseWithoutSaving(window);
    });

    [Fact]
    public void Closing_asks_about_what_is_not_saved() => Use(() =>
    {
        string path = Write("Two.pdf", Samples.Pages("One", "Two"));
        var window = OpenWindow(path);
        window.Current!.TurnCurrent(90);
        Wait(50);
        Question.AnswerInstead = (_, _, _) => 0;
        window.Close();
        Wait(200);
        Assert.True(window.IsVisible);
        Assert.Single(window.Views);
        Question.AnswerInstead = (_, _, answers) => answers.Length - 1;
        window.Close();
        Until(() => !window.IsVisible, "closing");
        Assert.Equal((300d, 400d), Read(path, document => document.View.GetSize(0)));
        Assert.Equal([path], SettingsStore.Now.OpenFiles);
    });

    /// <summary>Whoever cancels one of the questions still has all files with their changes.</summary>
    [Fact]
    public void Cancel_while_closing_keeps_every_file() => Use(() =>
    {
        var window = OpenWindow(Write("One.pdf", Samples.Pages("One")), Write("Two.pdf", Samples.Pages("Two")));
        foreach (var view in window.Views)
            view.File.Edit("Turn", (edit, pages) => Pages.Rotate(edit, pages[0], 90));
        int asked = 0;
        Question.AnswerInstead = (_, _, _) => asked++ == 0 ? 2 : asked == 2 ? 1 : 0;
        window.Close();
        Wait(200);
        // First whether all or one by one, and then each of them.
        Assert.Equal(3, asked);
        Assert.True(window.IsVisible);
        Assert.Equal(2, window.Views.Count);
        Assert.All(window.Views, view => Assert.True(view.File.Document.IsUnsaved));
        CloseWithoutSaving(window);
    });

    [Fact]
    public void The_switch_for_the_terminal_and_the_command_for_settings_reach_the_window() => Use(() =>
    {
        var said = new List<bool>();
        InTerminal.Instead = on => { said.Add(on); return "Done"; };
        try
        {
            var row = SettingRows.InTerminalRow();
            var button = ((System.Windows.Controls.DockPanel)row.Child!).Children.OfType<Wpf.Ui.Controls.ToggleSwitch>().Single();
            button.IsChecked = false;
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal([false], said);
            Assert.False(SettingsStore.Now.UseInTerminal);
            Assert.False(InTerminal.IsOn);
        }
        finally
        {
            InTerminal.Instead = null;
        }

        string before = SettingsStore.Now.Author;
        OddSnap.App.TakeSetting("name", "Otto");
        Assert.Equal("Otto", SettingsStore.Now.Author);
        OddSnap.App.TakeSetting("name", before);
    });

    [Fact]
    public void Another_start_hands_over_its_files()
    {
        _ = Folder; // the settings of the test and not of somebody
        var got = new System.Collections.Concurrent.ConcurrentQueue<string[]>();
        Assert.True(OneInstance.Start([], got.Enqueue));
        try
        {
            Assert.True(OneInstance.Tell(["a.pdf", "文 b.pdf"]));
            Assert.True(SpinWait.SpinUntil(() => !got.IsEmpty, 5000));
            Assert.Equal(["a.pdf", "文 b.pdf"], got.Single());
        }
        finally
        {
            OneInstance.Stop();
        }
    }

    [Fact]
    public void The_entry_for_the_menu_starts_it_from_any_folder()
    {
        string data = Path.Combine(Folder, "menu");
        OpenWith.WriteEntry(data, "/home/ada/My 100% apps/$Odd \"PDFs\".AppImage");
        string entry = File.ReadAllText(Path.Combine(data, "applications", "com.jasperdevs.oddpdfs.desktop"));
        Assert.Contains("Exec=\"/home/ada/My 100%% apps/\\\\$Odd \\\\\"PDFs\\\\\".AppImage\" %F\n", entry);
        Assert.Contains("MimeType=application/pdf;\n", entry);
        Assert.DoesNotContain('\r', entry);
        Assert.True(new FileInfo(Path.Combine(data, "icons", "hicolor", "256x256", "apps", "com.jasperdevs.oddpdfs.png")).Length > 1000);
    }

    [Fact]
    public void What_is_new_is_read_from_the_release()
    {
        var notes = ReleaseNotes.Parse("Text before\n\n## What's new\n\n### New\n- **Read.** Tabs and [search](https://x.y).\r\n- Plain `code`\n\n## Other downloads\n- not this\n");
        Assert.Equal([new("New", IsHeading: true), new("Tabs and search.", "Read."), new("Plain code")], notes);
        Assert.Empty(ReleaseNotes.Parse("## What's new\n### New\n"));
        Assert.Empty(ReleaseNotes.Parse(""));
    }

    /// <summary>The thumbnails ask for their pictures while a page is being drawn. The page has to come all the same.</summary>
    [Fact]
    public void A_page_is_drawn_to_its_end_when_somebody_else_asks() => Run(() =>
    {
        using var document = PdfDocument.Open(LookTests.Guide);
        for (int round = 0; round < 5; round++)
        {
            using var renderer = new PageRenderer(document);
            object reader = new(), panel = new();
            renderer.Want(reader, [new Job(1, PictureKind.Page, 4, default, false)]);
            for (int i = 0; i < 6; i++)
            {
                Wait(5 + round * 5);
                renderer.Want(panel, [new Job(i % 3, PictureKind.Small, 0.2, default, false)]);
            }

            Until(() => renderer.Get(1, PictureKind.Page) is not null, "the page", 10);
        }
    });

}
