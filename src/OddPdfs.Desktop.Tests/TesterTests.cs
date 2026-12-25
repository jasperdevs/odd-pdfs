using System.Windows;
using Avalonia.Input;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Tests;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddPdfs.UI;
using static OddPdfs.Desktop.Tests.AppThread;
using static OddPdfs.Desktop.Tests.LookTests;

namespace OddPdfs.Desktop.Tests;

/// <summary>What somebody stumbled over who used the app for the first time. Everything is done with the mouse and the keys.</summary>
public sealed partial class UseTests
{
    private static ToolButton Button(Window window, string name) => Inside<ToolButton>(window).First(button => button.Name == name && button.IsEnabled);

    [Fact]
    public void The_buttons_of_the_files_to_merge_work() => Use(() => With(Copy(), (window, _) =>
    {
        string[] files = [.. new[] { "a.pdf", "b.pdf", "c.pdf" }.Select(name => Write(name, Samples.Pages(name)))];
        var dialog = MergeDialog.ForTest(window, files);
        dialog.Show();
        Wait(100);
        Click(Button(dialog, "Down"));
        Assert.Equal([files[1], files[0], files[2]], dialog.Files);
        Click(Inside<ToolButton>(dialog).Last(button => button.Name == "Up" && button.IsEnabled));
        Assert.Equal([files[1], files[2], files[0]], dialog.Files);
        Click(Button(dialog, "Remove"));
        Assert.Equal([files[2], files[0]], dialog.Files);
        dialog.Close();
    }));

    [Fact]
    public void A_file_that_is_not_saved_is_merged_as_it_is_now() => Use(() =>
    {
        string path = Write("Open.pdf", Samples.Pages("A", "B")), other = Write("Other.pdf", Samples.Pages("X"));
        var window = OpenWindow(path);
        var view = window.Current!;
        view.File.Edit("Delete page", (edit, pages) => Pages.Set(edit, [pages[1]]));
        var dialog = MergeDialog.ForTest(window, [other], view);
        dialog.Show();
        Wait(100);
        Assert.Equal([path, other], dialog.Files);
        Click(Button(dialog, "Down"));
        Click(Inside<Wpf.Ui.Controls.Button>(dialog).First(button => Equals(button.Content, "Merge")));
        Until(() => window.Current != view, "the merged file");
        Assert.Equal(["X", "B"], window.Current!.File.Document.Texts());
        Assert.Equal(["B"], view.File.Document.Texts());
        CloseWithoutSaving(window);
    });

    [Fact]
    public void A_letter_that_no_font_of_the_file_has_is_drawn() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.Reader.Tool = Tool.Edit;
        Until(() => view.Reader.KnowsLinesOf(1), "the lines");
        var line = view.File.Document.GetTextLines(1).First(line => line.Problem == TextProblem.None && line.Text.Length > 20);
        ClickPage(view, 1, line.Area.Middle.X, line.Area.Middle.Y);
        Press(window, PhysicalKey.A, CommandKey);
        Type(window, "The town of \u0141\u00F3d\u017A");
        Press(window, PhysicalKey.Enter);
        Wait(200);
        Save(window, "drawn-letters");
        Assert.Contains("The town of \u0141\u00F3d\u017A", view.File.Document.TextOf(1));
        // And it can be changed again.
        line = view.File.Document.GetTextLines(1).First(line => line.Text.Contains("The town of"));
        Assert.Equal(TextProblem.None, line.Problem);
        ClickPage(view, 1, line.Area.Middle.X, line.Area.Middle.Y);
        Press(window, PhysicalKey.End);
        Type(window, " \u0141");
        Press(window, PhysicalKey.Enter);
        Wait(200);
        Assert.Contains("\u0141\u00F3d\u017A \u0141", view.File.Document.TextOf(1));
    }));

    [Fact]
    public void What_was_typed_comes_back_when_it_can_not_be_there() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.Reader.Tool = Tool.Edit;
        Until(() => view.Reader.KnowsLinesOf(1), "the lines");
        var line = view.File.Document.GetTextLines(1).First(line => line.Problem == TextProblem.None && line.Text.Length > 20);
        ClickPage(view, 1, line.Area.Middle.X, line.Area.Middle.Y);
        Press(window, PhysicalKey.A, CommandKey);
        Type(window, "Letters that join: \u0628\u062A");
        string said = "";
        Question.AnswerInstead = (_, text, _) => { said = text; return 0; };
        Press(window, PhysicalKey.Enter);
        Wait(200);
        Question.AnswerInstead = null;
        Assert.Contains("still in the box", said);
        var box = Inside<System.Windows.Controls.TextBox>(view.Reader).Single();
        Assert.Equal("Letters that join: \u0628\u062A", box.Text);
        Press(window, PhysicalKey.Escape);
        Wait(100);
        Assert.Empty(Inside<System.Windows.Controls.TextBox>(view.Reader));
        Assert.False(view.File.Document.IsUnsaved);
    }));

    [Fact]
    public void Cropping_all_pages_keeps_the_place() => Use(() =>
    {
        string path = Write("Long.pdf", Samples.Pages([.. Enumerable.Range(1, 30).Select(i => "Page " + i)]));
        var window = OpenWindow(path);
        var view = window.Current!;
        Go(view, 12);
        int page = view.Reader.CurrentPage;
        view.File.Edit("Crop", (edit, pages) =>
        {
            foreach (var one in pages)
                edit.ChangeDict(one)["CropBox"] = PdfArray.Numbers(50, 100, 250, 300);
        });
        Wait(200);
        Assert.Equal(page, view.Reader.CurrentPage);
        view.File.Undo();
        Wait(200);
        Assert.Equal(page, view.Reader.CurrentPage);
        CloseWithoutSaving(window);
    });

    [Fact]
    public void Pages_go_to_another_file_with_the_keys_and_with_the_mouse() => Use(() =>
    {
        string one = Write("One.pdf", Samples.Pages("A", "B", "C")), two = Write("Two.pdf", Samples.Pages("X", "Y"));
        var window = OpenWindow(one);
        var first = window.Current!;
        Finish(window.OpenAsync([two]));
        var second = window.Current!;
        window.Select(0);
        first.Organize(true);
        Wait(200);
        PageGrid Grid(FileView view) => Inside<PageGrid>(window).First(grid => grid != view.Panel.Pages);
        Click((FrameworkElement)Grid(first).KeyTarget, Grid(first).OnScreen(1));
        Press(window, PhysicalKey.C, CommandKey);
        Wait(400);
        window.Select(1);
        second.Organize(true);
        Wait(200);
        Click((FrameworkElement)Grid(second).KeyTarget, Grid(second).OnScreen(0));
        Press(window, PhysicalKey.V, CommandKey);
        Until(() => second.File.PageCount == 3, "the page that was pasted");
        Assert.Equal(["X", "B", "Y"], second.File.Document.Texts());
        Assert.Equal(["A", "B", "C"], first.File.Document.Texts());

        // Onto the tab of the other file.
        window.Select(0);
        Wait(200);
        var sheet = (FrameworkElement)Grid(first).KeyTarget;
        var from = Grid(first).OnScreen(2);
        var tab = Inside<TabStrip>(window).Single();
        var target = tab.TranslatePoint(new Point(300, tab.ActualHeight / 2), sheet);
        Drag(sheet, from, new Point(from.X, from.Y - 30), target);
        Until(() => second.File.PageCount == 4, "the page that was dragged");
        Assert.Equal(["X", "B", "Y", "C"], second.File.Document.Texts());
        Assert.Equal(["A", "B", "C"], first.File.Document.Texts());

        // Slowly across the other pages, with a rest at the upper edge, where the pages also scroll.
        window.Select(0);
        Wait(300);
        sheet = (FrameworkElement)Grid(first).KeyTarget;
        tab = Inside<TabStrip>(window).Single();
        target = tab.TranslatePoint(new Point(300, tab.ActualHeight / 2), sheet);
        from = Grid(first).OnScreen(0);
        var across = Grid(first).OnScreen(2);
        DragSlowly(sheet, from, new Point(across.X - 5, across.Y), new Point(across.X, 4), new Point(across.X, -4), target);
        Until(() => second.File.PageCount == 5, "the page that was dragged across others");
        Wait(200);
        Assert.Equal(["X", "B", "Y", "C", "A"], second.File.Document.Texts());
        Assert.Equal(["A", "B", "C"], first.File.Document.Texts());
        CloseWithoutSaving(window);
    });

    [Fact]
    public void Text_gets_larger_without_being_squashed() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.Reader.Tool = Tool.Text;
        ClickPage(view, 1, 200, 560);
        Type(window, "Hello world");
        Press(window, PhysicalKey.Escape);
        Wait(200);
        var before = Assert.Single(NotesIn(view.File.Document, 1));
        // Only to the side, which would have made the letters wide.
        DragPage(view, 1, (before.Area.Right + 2, before.Area.Bottom + 2), (before.Area.Right + 30, before.Area.Bottom + 2), (before.Area.Left + before.Area.Width * 2, before.Area.Bottom + 2));
        Wait(200);
        var after = Assert.Single(NotesIn(view.File.Document, 1));
        Assert.Equal(before.Size * 2, after.Size, 1.5);
        Assert.Equal(before.Area.Height / before.Area.Width, after.Area.Height / after.Area.Width, 0.06);
        Assert.Equal("Hello world", after.Text);

        // And with the choice in the bar.
        var sizes = Inside<System.Windows.Controls.ComboBox>(window).First(box => System.Windows.Automation.AutomationProperties.GetName(box) == "Text size");
        sizes.SelectedIndex = sizes.Items.IndexOf("10");
        Wait(200);
        Assert.Equal(10, Assert.Single(NotesIn(view.File.Document, 1)).Size);
        Assert.NotNull(view.Reader.SelectedNote);
        Save(window, "use-text-look");
        Press(window, PhysicalKey.Z, CommandKey);
        Wait(200);
        Assert.Equal(after.Size, Assert.Single(NotesIn(view.File.Document, 1)).Size);
    }));

    [Fact]
    public void A_frame_keeps_its_line_when_it_gets_larger() => Use(() => With(Copy(), (window, view) =>
    {
        SettingsStore.Now.PenWidth = 2;
        Go(view, 1);
        view.Reader.Tool = Tool.Rectangle;
        DragPage(view, 1, (200, 480), (240, 500), (300, 540));
        view.Reader.Tool = Tool.Select;
        ClickPage(view, 1, 250, 510);
        Wait(100);
        var note = view.Reader.SelectedNote!;
        DragPage(view, 1, (note.Area.Right + 2, note.Area.Bottom + 2), (note.Area.Right + 40, note.Area.Bottom + 20), (note.Area.Right + 200, note.Area.Bottom + 100));
        Wait(200);
        var larger = view.Reader.SelectedNote!;
        Assert.True(larger.Area.Width > note.Area.Width + 150);
        Assert.Equal(2, larger.Size);
        Assert.Equal(2, Line(larger), 0.6);
        view.SetThickness(larger, 8);
        Wait(200);
        Assert.Equal(8, view.Reader.SelectedNote!.Size);
        Assert.Equal(8, Line(view.Reader.SelectedNote!), 0.6);

        // How thick the left line is, in points.
        double Line(Note frame)
        {
            var picture = view.File.Document.View.DrawPage(1, 4);
            int y = (int)(frame.Area.Middle.Y * 4), dark = 0;
            for (int x = (int)(frame.Area.Left * 4) - 4; x < (int)(frame.Area.Left * 4) + 60; x++)
            {
                int color = BitConverter.ToInt32(picture.Pixels, (y * picture.Width + x) * 4);
                if ((color >> 16 & 255) > 150 && (color & 255) < 120)
                    dark++;
            }

            return dark / 4d;
        }
    }));

    [Fact]
    public void The_size_is_right_after_two_pages_and_in_a_window_of_its_own() => Use(() => With(Copy(), (window, view) =>
    {
        Finish(window.OpenAsync([Write("Two.pdf", Samples.Pages("X", "Y"))]));
        window.Select(0);
        view.Reader.Zoom = Reader.FitWidth;
        Wait(100);
        string Shown(Window where) => Inside<ToolButton>(where).Select(button => button.Label).First(label => label?.EndsWith('%') == true)!;
        string Now() => Math.Round(view.Reader.Percent) + "%";
        Assert.Equal(Now(), Shown(window));
        view.Reader.TwoPages = true;
        Wait(100);
        Assert.Equal(Now(), Shown(window));
        view.Reader.TwoPages = false;
        Wait(100);
        Assert.Equal(Now(), Shown(window));
        var other = window.MoveToNewWindow(view);
        Wait(300);
        Assert.Equal(Now(), Shown(other));
        Assert.StartsWith("Garden guide", other.Title);
        CloseWithoutSaving(other);
    }));

    [Fact]
    public void Blacking_out_stays_at_the_page() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 2);
        view.Reader.Zoom = Reader.FitWidth;
        view.Reader.GoTo(2);
        Wait(100);
        view.File.AddMarks(2, [new RectD(70, 70, 200, 100)]);
        view.File.AddMarks(5, [new RectD(70, 70, 200, 100)]);
        Question.AnswerInstead = (_, _, answers) => answers.Length - 1;
        Assert.True(Finish(view.SaveAsync()));
        Wait(200);
        Assert.Equal(2, view.Reader.CurrentPage);

        // A mark that is not used yet stays at its page too, when the file is written anew.
        view.File.AddMarks(2, [new RectD(70, 70, 200, 100)]);
        Assert.True(Finish(view.BlackOutAsync(ask: false)));
        view.File.AddMarks(4, [new RectD(70, 70, 200, 100)]);
        Question.AnswerInstead = (_, _, _) => 1;
        Assert.True(Finish(view.SaveAsync()));
        Assert.Single(view.File.MarksOf(4));
        Assert.Equal(1, view.File.MarkCount);
    }));

    [Fact]
    public void Saving_waits_until_everything_is_marked() => Use(() =>
    {
        string path = Copy();
        With(path, (window, view) =>
        {
            view.ShowSearch("bed");
            Until(() => view.Panel.Result.IsDone, "the search");
            Click(Button(window, "Mark all for black-out"));
            string asked = "";
            Question.AnswerInstead = (title, _, _) => { asked = title; return 0; };
            Assert.False(Finish(view.SaveAsync()));
            Assert.Contains("only marked", asked);
        });
    });

    [Fact]
    public void Several_changed_files_are_saved_with_one_answer() => Use(() =>
    {
        string one = Write("One.pdf", Samples.Pages("A", "B")), two = Write("Two.pdf", Samples.Pages("X", "Y"));
        var window = OpenWindow(one);
        Finish(window.OpenAsync([two]));
        foreach (var view in window.Views)
            view.File.Edit("Turn right", (edit, pages) => Pages.Rotate(edit, pages[0], 90));
        var asked = new List<string>();
        Question.AnswerInstead = (title, _, answers) => { asked.Add(title); return answers.Length - 1; };
        window.Close();
        Until(() => !window.IsVisible, "the window to close");
        Assert.Equal(["Save the changes in 2 files?"], asked);
        foreach (string path in new[] { one, two })
            Assert.Equal(300d, Read(path, document => document.View.GetSize(0).Width));
    });

    [Fact]
    public void A_note_that_was_typed_stays_after_escape() => Use(() => With(Copy(), (window, view) =>
    {
        view.File.Edit("Note", (edit, pages) => Notes.Comment(edit, pages[1], view.File.Document.View.GetShape(1), new PointD(100, 100), "Old", default));
        var note = Assert.Single(NotesIn(view.File.Document, 1));
        var dialog = NoteDialog.ForTest(window, note);
        dialog.Show();
        Wait(100);
        Type(dialog, " and new");
        Press(dialog, PhysicalKey.Escape);
        Until(() => !dialog.IsVisible, "the note to close");
        Assert.Equal("Old and new", dialog.Answer);
    }));

    [Fact]
    public void Tab_goes_from_what_is_looked_for_to_what_is_written_instead() => Use(() => With(Copy(), (window, view) =>
    {
        view.ShowSearch("bed");
        view.Panel.ShowReplacing();
        view.Panel.Find("bed");
        Inside<System.Windows.Controls.TextBox>(window).First(box => box.Text == "bed").Focus();
        Press(window, PhysicalKey.Tab);
        Type(window, "plot");
        Assert.Contains(Inside<System.Windows.Controls.TextBox>(window), box => box.Text == "plot");
    }));

    [Fact]
    public void A_line_is_changed_where_it_was_clicked() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.Reader.Zoom = 150;
        view.Reader.Tool = Tool.Edit;
        var line = view.File.Document.GetTextLines(1).First(line => line.Text.Length > 30 && line.Problem == TextProblem.None);
        view.Reader.Reveal(1, line.Area);
        ClickPage(view, 1, line.Area.Left + line.Area.Width * 0.3, line.Area.Middle.Y);
        var box = Inside<System.Windows.Controls.TextBox>(window).First(box => box.Text == line.Text);
        Assert.InRange(box.CaretIndex, line.Text.Length * 0.2, line.Text.Length * 0.4);
    }));

    [Fact]
    public void All_settings_can_be_as_on_the_first_day() => Use(() =>
    {
        SettingsStore.Now.DarkPages = DarkPages.On;
        var settings = new SettingsWindow();
        settings.Show();
        Wait(100);
        var answers = new List<string>();
        Question.AnswerInstead = (title, _, _) => { answers.Add(title); return answers.Count - 1; };
        Click(Inside<System.Windows.Controls.Button>(settings).First(button => button.Content as string == "Reset"));
        Assert.Equal(DarkPages.On, SettingsStore.Now.DarkPages);
        Click(Inside<System.Windows.Controls.Button>(settings).First(button => button.Content as string == "Reset"));
        Wait(100);
        Assert.Equal(DarkPages.Off, SettingsStore.Now.DarkPages);
        Assert.Equal(["Reset all settings?", "Reset all settings?"], answers);
        Assert.NotEmpty(settings.Rows);
        settings.Close();
    });
}
