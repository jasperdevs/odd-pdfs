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
        sizes.IsDropDownOpen = true;
        sizes.SelectedIndex = sizes.Items.IndexOf("10");
        sizes.IsDropDownOpen = false;
        Wait(200);
        Assert.Equal(10, Assert.Single(NotesIn(view.File.Document, 1)).Size);

        Assert.NotNull(view.Reader.SelectedNote);
        Save(window, "use-text-look");

        // Any other size is typed, and counts with Enter and not before.
        sizes = Inside<System.Windows.Controls.ComboBox>(window).First(box => System.Windows.Automation.AutomationProperties.GetName(box) == "Text size");
        var field = Inside<System.Windows.Controls.TextBox>(sizes).First();
        field.Focus();
        field.SelectAll();
        Type(window, "13");
        Assert.Equal(10, Assert.Single(NotesIn(view.File.Document, 1)).Size);
        Press(window, PhysicalKey.Enter);
        Wait(200);
        Assert.Equal(13, Assert.Single(NotesIn(view.File.Document, 1)).Size);
        Press(window, PhysicalKey.Z, CommandKey);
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

    [Fact]
    public void Text_gets_another_font_while_it_is_typed_and_afterwards() => Use(() => With(Write("Empty.pdf", Samples.Pages("A")), (window, view) =>
    {
        view.Reader.Tool = Tool.Text;
        Wait(100);
        ClickPage(view, 0, 60, 150);
        Type(window, "First line and");
        Click(Button(window, "Bold"));
        Type(window, " bold");
        var box = Inside<System.Windows.Controls.TextBox>(view.Reader).Single();
        Assert.Equal("First line and bold", box.Text);
        Assert.Equal(FontWeights.Bold, box.FontWeight);
        Press(window, PhysicalKey.Enter);
        Type(window, "second");
        Click(Button(window, "Lines in the middle"));
        Save(window, "written-before");
        Press(window, PhysicalKey.Enter, CommandKey);
        Wait(300);
        Save(window, "written-after");
        var note = Assert.Single(view.File.NotesOf(0));
        Assert.Equal(("First line and bold\nsecond", new TextLook(LetterKind.Plain, true, TextSide.Middle)), (note.Text, note.Look));
        // It is selected now, and the same choices are there for it.
        view.SetLook(note, note.Look with { Kind = LetterKind.Serif });
        Wait(100);
        Assert.Equal(LetterKind.Serif, view.File.NotesOf(0)[0].Look.Kind);
        // Bigger than the page is wide: its lines break sooner.
        view.SetTextSize(view.File.NotesOf(0)[0], 48);
        Wait(200);
        Save(window, "written-large");
        Assert.True(view.File.NotesOf(0)[0].Area.Right <= view.File.Document.View.GetShape(0).Width);
        // With the tool for text, a click on it goes on with it.
        view.Reader.Tool = Tool.Text;
        Wait(100);
        note = view.File.NotesOf(0)[0];
        ClickPage(view, 0, note.Area.Left + 20, note.Area.Top + 20);
        Assert.Equal("First line and bold\nsecond", Inside<System.Windows.Controls.TextBox>(view.Reader).Single().Text);
        SettingsStore.Now.TextLook = default;
    }));

    [Fact]
    public void The_end_of_an_arrow_goes_somewhere_else() => Use(() => With(Write("Arrow.pdf", Samples.Pages("A")), (window, view) =>
    {
        view.Reader.Tool = Tool.Arrow;
        DragPage(view, 0, (40, 60), (160, 60));
        view.Reader.Tool = Tool.Select;
        Wait(700);
        ClickPage(view, 0, 100, 60);
        var arrow = view.Reader.SelectedNote!;
        Assert.Equal(NoteKind.Arrow, arrow.Kind);
        Wait(700);
        DragPage(view, 0, (160, 60), (120, 180));
        Wait(100);
        Save(window, "arrow-aimed");
        var now = Assert.Single(view.File.NotesOf(0)).Ends!.Value;
        Assert.True(Math.Abs(now.From.X - 40) < 2 && Math.Abs(now.From.Y - 60) < 2 && Math.Abs(now.To.X - 120) < 2 && Math.Abs(now.To.Y - 180) < 2, now.ToString());
        Assert.NotNull(view.Reader.SelectedNote);
        view.File.Undo();
        Assert.True(Math.Abs(view.File.NotesOf(0)[0].Ends!.Value.To.Y - 60) < 2);
    }));

    [Fact]
    public void A_shape_is_filled_so_that_the_text_still_shows() => Use(() => With(Write("Filled.pdf", Samples.Pages("A")), (window, view) =>
    {
        view.Reader.Tool = Tool.Rectangle;
        Wait(100);
        Click(Button(window, "Fill with the color"));
        DragPage(view, 0, (30, 30), (150, 120));
        view.Reader.Tool = Tool.Select;
        Wait(700);
        ClickPage(view, 0, 100, 60);
        Assert.True(view.Reader.SelectedNote!.IsFilled);
        Save(window, "shape-filled");
        Click(Button(window, "Fill with the color"));
        Assert.False(Assert.Single(view.File.NotesOf(0)).IsFilled);
        SettingsStore.Now.FillsShapes = false;
    }));

    [Fact]
    public void One_letter_takes_a_tool_and_lets_go_of_it() => Use(() => With(Copy(), (window, view) =>
    {
        view.Reader.KeyTarget.Focus();
        foreach (var (key, tool) in ((PhysicalKey, Tool)[])[(PhysicalKey.M, Tool.Highlight), (PhysicalKey.D, Tool.Pen), (PhysicalKey.T, Tool.Text), (PhysicalKey.R, Tool.Rectangle), (PhysicalKey.B, Tool.BlackOut), (PhysicalKey.V, Tool.Select), (PhysicalKey.H, Tool.Hand), (PhysicalKey.H, Tool.Select)])
        {
            Press(window, key);
            Assert.Equal(tool, view.Reader.Tool);
        }

        // Where someone types, a letter is a letter.
        Press(window, PhysicalKey.T);
        ClickPage(view, 0, 200, 200);
        Type(window, "m");
        Assert.Equal("m", Inside<System.Windows.Controls.TextBox>(view.Reader).Single().Text);
        Assert.Equal(Tool.Text, view.Reader.Tool);
    }));

    [Fact]
    public void A_letter_takes_a_tool_after_a_question_too() => Use(() => With(Copy(), (window, view) =>
    {
        ClickPage(view, 0, 200, 200);
        var dialog = NoteDialog.ForTest(window, null);
        dialog.Show();
        Wait(100);
        Press(dialog, PhysicalKey.Escape);
        Wait(100);
        Assert.False(dialog.IsVisible);
        Press(window, PhysicalKey.M);
        Assert.Equal(Tool.Highlight, view.Reader.Tool);
    }));

    [Fact]
    public void A_double_click_takes_the_word_under_the_mouse() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.Reader.Tool = Tool.Edit;
        Until(() => view.Reader.KnowsLinesOf(1), "the lines");
        var line = view.File.Document.GetTextLines(1).First(line => line.Problem == TextProblem.None && line.Text.Length > 40);
        var text = view.File.Document.View.GetText(1);
        int first = Enumerable.Range(0, text.Text.Length).First(i => !text.Areas[i].IsEmpty && line.Area.Contains(text.Areas[i].Middle));
        foreach (int word in (int[])[1, 4])
        {
            string wanted = line.Text.Split(' ')[word];
            int at = string.Join(' ', line.Text.Split(' ').Take(word)).Length + 1 + wanted.Length / 2;
            var middle = text.Areas[first + at].Middle;
            Wait(700);
            ClickPage(view, 1, middle.X, middle.Y);
            var box = Inside<System.Windows.Controls.TextBox>(view.Reader).Single();
            Assert.InRange(box.CaretIndex, at, at + 1);
            Click((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(1, middle.X, middle.Y));
            Assert.Equal(wanted, box.SelectedText);
            Assert.Equal(1, box.LineCount);
            if (word == 4)
                Save(window, "use-word-chosen");
            Press(window, PhysicalKey.Escape);
            Wait(100);
        }
    }));

    [Fact]
    public void Text_of_the_page_gets_another_look_and_place() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.Reader.Tool = Tool.Edit;
        Until(() => view.Reader.KnowsLinesOf(1), "the lines");
        TextLine Line(string part) => view.File.Document.GetTextLines(1).First(line => line.Text.Contains(part, StringComparison.Ordinal));
        System.Windows.Controls.TextBox Box() => Inside<System.Windows.Controls.TextBox>(view.Reader).Single();
        uint ColorOf(TextLine line) => view.File.Document.View.LookOf(1, line.Area).Color & 0xFFFFFF;
        var title = Line("What is in here");
        double top = view.Reader.OnScreen(1, 0, 0).Y;
        ClickPage(view, 1, title.Area.Middle.X, title.Area.Middle.Y);
        // The page does not move when the choices come.
        Assert.Equal(top, view.Reader.OnScreen(1, 0, 0).Y, 0.6);
        Assert.DoesNotContain(Inside<ToolButton>(window), button => button.Name == "Whole paragraph");
        Click(Button(window, "Red"));
        Assert.Equal(0xE03131u, ColorOf(Line("What is in here")));
        Assert.Equal(title.Text, Box().Text);
        Click(Button(window, "Bold"));
        Assert.False(view.File.Document.View.LookOf(1, Line("What is in here").Area).IsBold);

        // Words that are typed at the same time are not lost.
        Box().Text = "What is inside";
        Wait(50);
        Click(Button(window, "Blue"));
        Assert.Equal(0x0B57D0u, ColorOf(Line("What is inside")));

        // The grip moves it.
        var was = Line("What is inside").Area;
        var grip = Inside<System.Windows.Controls.Border>(view.Reader).Single(border => border.ToolTip as string == "Drag to move this text");
        Save(window, "use-line-look");
        var page = (FrameworkElement)view.Reader.KeyTarget;
        var from = grip.TranslatePoint(new Point(11, 11), page);
        DragSlowly(page, from, new(from.X + 20, from.Y + 30), new(from.X + 40, from.Y + 60));
        var now = Line("What is inside").Area;
        Assert.Equal(40 / view.Reader.Scale, now.Left - was.Left, 1.5);
        Assert.Equal(60 / view.Reader.Scale, now.Top - was.Top, 1.5);
        Press(window, PhysicalKey.Escape);
        Assert.Empty(Inside<System.Windows.Controls.TextBox>(view.Reader));
        Wait(700);

        // A paragraph goes along when it should.
        var first = Line("This guide");
        ClickPage(view, 1, first.Area.Middle.X, first.Area.Middle.Y);
        Click(Button(window, "Whole paragraph"));
        view.Reader.StyleLine(new TextStyle { Size = 14, Color = new Ink(0, 120, 0) });
        Wait(100);
        Assert.Equal(14, Line("This guide").Size, 0.1);
        Assert.Equal(0x007800u, ColorOf(Line("weekend")));
        Assert.All(view.File.Document.GetTextLines(1).Where(line => Math.Abs(line.Size - 14) < 0.1), line => Assert.True(line.Area.Right < first.Area.Right + 2));
        Save(window, "use-paragraph-look");

        // Only what is chosen, also while the button for the paragraph is on. The words of the page show how it looks.
        Assert.True(Button(window, "Whole paragraph").IsOn);
        Box().Select(5, 5);
        view.Reader.StyleLine(new TextStyle { Color = new Ink(200, 0, 0) });
        Assert.Equal("guide", Box().SelectedText);
        Assert.Equal(0x007800u, ColorOf(Line("weekend")));
        Assert.Equal(0x007800u, ColorOf(Line("This guide")));
        Assert.Equal(new Reader.LineLook("#C80000", 14, false, view.Reader.EditedLine!.Family), view.Reader.EditedLine);
        for (int i = 0; i < 4; i++)
        {
            bool isBold = i % 2 == 0;
            if (i < 2)
                Click(Button(window, "Bold"));
            else
                Press(window, PhysicalKey.B, CommandKey);
            Assert.Equal("guide", Box().SelectedText);
            Assert.Equal(isBold, view.Reader.EditedLine.IsBold);
            Assert.Equal(isBold, Button(window, "Bold").IsOn);
            Assert.False(view.File.Document.View.LookOf(1, Line("This guide").Area).IsBold);
            Wait(200);
            if (i == 0)
                Save(window, "use-word-bold");
        }

        // One word is much larger, and the mouse and the keys still go by what is seen.
        view.Reader.StyleLine(new TextStyle { Size = 30 });
        Assert.Equal(0, ((System.Windows.Media.SolidColorBrush)Box().Foreground).Color.A);
        var open = view.File.Document.GetTextLines(1).First(line => line.Text.Contains("This guide", StringComparison.Ordinal));
        Assert.Equal(14, open.UsualSize, 0.1);
        var shape = view.File.Document.View.GetShape(1);
        Point There(int from, int to) => open.Between(from, to, shape) is var there ? view.Reader.OnScreen(1, there.Middle.X, there.Middle.Y) : default;
        var surface = (FrameworkElement)view.Reader.KeyTarget;
        int is_ = open.Text.IndexOf(" is ", StringComparison.Ordinal) + 1;
        Wait(700);
        DragSlowly(surface, There(is_, is_), There(is_ + 1, is_ + 1), There(is_ + 2, is_ + 2));
        Assert.Equal("is", Box().SelectedText);
        Wait(700);
        Click(surface, There(is_ + 2, is_ + 2));
        Assert.Equal((is_ + 2, 0), (Box().CaretIndex, Box().SelectionLength));
        Save(window, "use-word-large");
        Press(window, PhysicalKey.End);
        Type(window, " too");
        Assert.EndsWith(" too", Box().Text);
        Box().Text = open.Text;
        Wait(50);
        Box().Text += " x";
        Wait(50);
        Assert.Equal(((System.Windows.Media.SolidColorBrush)Box().Foreground).Color.A, 255);
        Press(window, PhysicalKey.Escape);
        for (int i = 0; i < 12 && view.File.Document.CanUndo; i++)
            Press(window, PhysicalKey.Z, CommandKey);
        Assert.Equal(title.Text, Line("What is").Text);
        Assert.False(view.File.Document.CanUndo);
    }));

    [Fact]
    public void Selected_text_offers_what_can_be_done_with_it() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 2);
        ToolButton? Offered(string name) => Inside<ToolOptions>(view).Where(options => options.Visibility == Visibility.Visible && options.Opacity > 0).SelectMany(Inside<ToolButton>).FirstOrDefault(button => button.Name == name);
        Assert.Null(Offered("Highlight"));
        DragPage(view, 2, (66, 126), (120, 126), (320, 126));
        Assert.NotNull(Offered("Copy"));
        Save(window, "use-selected");
        var bar = Inside<ToolOptions>(view).Single(options => options.Visibility == Visibility.Visible);
        double line = view.Reader.OnScreen(2, 0, 126).Y, top = bar.TranslatePoint(default, view.Reader).Y;
        Assert.True(top + bar.ActualHeight < line || top > line);
        Click(Offered("Highlight")!);
        Assert.Null(Offered("Highlight"));
        Assert.False(view.Reader.HasSelection);
        Assert.Single(NotesIn(view.File.Document, 2), note => note.Kind == NoteKind.Highlight);

        // A click beside it takes the offer away.
        Wait(700);
        DragPage(view, 2, (66, 126), (120, 126), (320, 126));
        Assert.NotNull(Offered("Copy"));
        Wait(700);
        ClickPage(view, 2, 30, 30);
        Assert.Null(Offered("Copy"));

        // The line opens for changing, with the caret where the words were selected.
        Wait(700);
        DragPage(view, 2, (66, 126), (120, 126), (320, 126));
        string words = view.Reader.SelectedText;
        Save(window, "use-selected-change");
        Click(Offered("Change text")!);
        Assert.Equal(Tool.Edit, view.Reader.Tool);
        Until(() => Inside<System.Windows.Controls.TextBox>(view.Reader).Any(), "the open line");
        var box = Inside<System.Windows.Controls.TextBox>(view.Reader).Single();
        Assert.Contains(words.Trim()[..12], box.Text);
        Assert.True(box.IsKeyboardFocusWithin);
        Press(window, PhysicalKey.Escape);
        view.Reader.Tool = Tool.Select;

        // A key marks what is selected, and Escape in the search selects what was found.
        Press(window, PhysicalKey.F, CommandKey);
        Type(window, "water");
        Press(window, PhysicalKey.Enter);
        Until(() => view.Panel.Result is { Count: > 0, IsDone: true }, "the words");
        Press(window, PhysicalKey.Enter);
        int before = Enumerable.Range(0, view.File.PageCount).Sum(page => NotesIn(view.File.Document, page).Count(note => note.Kind == NoteKind.Underline));
        Press(window, PhysicalKey.Escape);
        Assert.Equal("water", view.Reader.SelectedText, ignoreCase: true);
        Press(window, PhysicalKey.U);
        Assert.False(view.Reader.HasSelection);
        Assert.Equal(Tool.Select, view.Reader.Tool);
        Assert.Equal(before + 1, Enumerable.Range(0, view.File.PageCount).Sum(page => NotesIn(view.File.Document, page).Count(note => note.Kind == NoteKind.Underline)));

        // The keys are back in the window after the settings were there.
        SettingsWindow.Open(window);
        Wait(200);
        var settings = window.OwnedWindows.OfType<SettingsWindow>().Single();
        Press(settings, PhysicalKey.Escape);
        Until(() => view.Reader.KeyTarget.IsKeyboardFocused, "the keys");
    }));

    [Fact]
    public void A_field_follows_what_is_typed() => Use(() => With(Copy(), (window, view) =>
    {
        Until(() => view.File.Fields.Count >= 7, "the fields");
        var name = view.File.Fields.First(field => field.Name == "name");
        Go(view, name.Page);
        ClickPage(view, name.Page, name.Area.Middle.X, name.Area.Middle.Y);
        var box = Inside<System.Windows.Controls.TextBox>(view.Reader).Single();
        double wide = box.ActualWidth;
        Type(window, string.Concat(Enumerable.Repeat("a long name ", 30)));
        Wait(150);
        Assert.Equal(wide, box.ActualWidth, 1.5);
        var inside = Inside<System.Windows.Controls.ScrollViewer>(box).Single();
        Assert.True(inside.HorizontalOffset > 0 || inside.ExtentWidth <= inside.ViewportWidth + 1, $"{inside.HorizontalOffset} {inside.ExtentWidth} {inside.ViewportWidth}");
        Assert.True(inside.ViewportWidth <= wide);
        Press(window, PhysicalKey.Escape);
    }));

    [Fact]
    public void What_was_added_can_be_changed_with_the_edit_tool_too() => Use(() => With(Write("a.pdf", Samples.Pages("One line")), (window, view) =>
    {
        view.File.Edit("Shape", (edit, pages) => Notes.Shape(edit, pages[0], view.File.Document.View.GetShape(0), NoteKind.Rectangle, new PointD(100, 150), new PointD(200, 220), new Ink(200, 0, 0), 2, ""));
        view.File.Edit("Text", (edit, pages) => Notes.Write(edit, pages[0], view.File.Document.View.GetShape(0), new RectD(100, 240, 220, 260), "My own words", new Ink(0, 0, 0), 12, ""));
        Go(view, 0);
        view.Reader.Tool = Tool.Edit;
        Until(() => view.Reader.KnowsLinesOf(0), "the lines");
        DragPage(view, 0, (150, 185), (170, 185), (190, 185));
        Assert.Equal(NoteKind.Rectangle, view.Reader.SelectedNote?.Kind);
        Assert.Equal(140, view.Reader.SelectedNote!.Area.Left, 3.0);
        view.Reader.Tool = Tool.Edit;
        Wait(700);
        ClickPage(view, 0, 130, 250);
        Assert.Equal("My own words", Inside<System.Windows.Controls.TextBox>(view.Reader).Single().Text); Save(window, "own-text-with-edit");
        Press(window, PhysicalKey.Escape);
        // In a page that fits the window, the bar that comes with it leaves the page less room.
        view.Reader.Tool = Tool.Select;
        Go(view, 0);
        Wait(700);
        ClickPage(view, 0, 130, 250);
        ClickPage(view, 0, 130, 250);
        Wait(200);
        Assert.Equal("My own words", Inside<System.Windows.Controls.TextBox>(view.Reader).Single().Text);
        Press(window, PhysicalKey.Escape);
    }));

    [Fact]
    public void Half_covered_words_are_blacked_out_as_a_whole() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        var line = view.File.Document.GetTextLines(1).First(line => line.Text.Contains("What is in here", StringComparison.Ordinal));
        view.Reader.Tool = Tool.BlackOut;
        // Too low, and only from the middle of the first word to the middle of the last one.
        DragPage(view, 1, (line.Area.Left + 8, line.Area.Middle.Y), (line.Area.Middle.X, line.Area.Bottom + 4), (line.Area.Right - 8, line.Area.Bottom + 8));
        var mark = Assert.Single(view.File.MarksOf(1));
        Assert.True(mark.Left <= line.Area.Left + 2 && mark.Right >= line.Area.Right - 2 && mark.Top <= line.Area.Top + 6, $"{mark} {line.Area}");
        view.File.ClearMarks();
    }));

    [Fact]
    public void Undo_goes_to_the_page_that_changes() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.File.Edit("Shape", (edit, pages) => Notes.Shape(edit, pages[1], view.File.Document.View.GetShape(1), NoteKind.Rectangle, new PointD(100, 100), new PointD(200, 200), new Ink(200, 0, 0), 2, ""));
        Go(view, 5);
        Assert.False(view.Reader.Sees(1));
        Press(window, PhysicalKey.Z, CommandKey);
        Wait(100);
        Assert.Equal(1, view.Reader.CurrentPage);
        // What can be seen anyway does not move.
        double at = view.Reader.OnScreen(1, 0, 0).Y;
        Press(window, PhysicalKey.Y, CommandKey);
        Assert.Equal(at, view.Reader.OnScreen(1, 0, 0).Y, 0.5);
    }));

    [Fact]
    public void The_first_file_is_in_the_list_after_it_was_closed() => Use(() =>
    {
        SettingsStore.Now.Recent.Clear();
        var window = OpenWindow();
        try
        {
            Assert.DoesNotContain(Inside<ToolButton>(window), button => button.Name == "Clear list");
            string path = Copy();
            Finish(window.OpenAsync([path]));
            Until(() => window.Current is not null, "the file");
            Press(window, PhysicalKey.W, CommandKey);
            Until(() => window.Current is null, "closing");
            Wait(100);
            Assert.Contains(Inside<ToolButton>(window), button => button.Name == "Clear list" && button.IsVisible);
        }
        finally
        {
            CloseWithoutSaving(window);
        }
    });

    [Fact]
    public void Text_gets_any_color() => Use(() => With(Write("a.pdf", Samples.Pages("One line")), (window, view) =>
    {
        Go(view, 0);
        view.Reader.Tool = Tool.Text;
        ClickPage(view, 0, 100, 220);
        Type(window, "Mine");
        Click(Button(window, "More colors"));
        Wait(50);
        Save(window, "more-colors");
        Click(Button(window, "Brown"));
        Wait(50);
        // Typing goes on, and the bar shows the color that is not one of the usual ones.
        Type(window, " too");
        Assert.Contains(Inside<ToolButton>(window), button => button.Name == "#7A4B2A");
        Click(Button(window, "More colors"));
        Wait(50);
        var box = Inside<System.Windows.Controls.TextBox>(window).Single(one => one.Text == "#7A4B2A");
        Click(box);
        box.SelectAll();
        Type(window, "0f8");
        Press(window, PhysicalKey.Enter);
        Wait(50);
        Type(window, "!");
        view.Reader.EndTyping();
        var note = Assert.Single(NotesIn(view.File.Document, 0));
        Assert.Equal(("Mine too!", new Ink(0, 255, 136)), (note.Text, note.Color));
    }));

    [Fact]
    public void What_was_filled_in_or_added_is_found() => Use(() => With(Write("Form.pdf", Samples.Form()), (window, view) =>
    {
        var field = view.File.Fields.First(one => one.Kind == FieldKind.Text && !one.IsReadOnly);
        ClickPage(view, field.Page, field.Area.Middle.X, field.Area.Middle.Y);
        Type(window, "Ada Harbour");
        Press(window, PhysicalKey.Enter);
        view.File.Edit("Text", (edit, pages) => Notes.Write(edit, pages[0], view.File.Document.View.GetShape(0), new RectD(100, 300, 300, 320), "Paid by Ada", new Ink(0, 0, 0), 12));
        view.ShowSearch("ada");
        Until(() => view.Panel.Result.IsDone, "the search");
        Assert.True(view.Panel.Result.Count == 2, string.Join(" | ", Enumerable.Range(0, view.File.PageCount).Select(page => view.File.Document.View.GetAllText(page).Text)) + " / " + string.Join(" | ", view.File.Fields.Select(one => one.Value)));
        Wait(200);
        Save(window, "found-on-top");
        Click(Button(window, "Mark all for black-out"));
        Finish(view.Panel.Marking);
        view.Panel.Show(PanelPart.Notes);
        Assert.False(view.Reader.ShowsHits);
        view.Panel.Go(1);
        Assert.True(view.Reader.ShowsHits);
        Assert.Contains(view.File.MarksOf(field.Page), area => area.Contains(new PointD(field.Area.Left + 8, field.Area.Middle.Y)));
    }));

    [Fact]
    public void Turned_text_is_typed_in_one_line() => Use(() => With(Copy(), (window, view) =>
    {
        view.File.Edit("Turn", (edit, pages) => Pages.Rotate(edit, pages[1], 90));
        Go(view, 1);
        view.Reader.Tool = Tool.Edit;
        var line = view.File.Document.GetTextLines(1).First(line => line.Text.Length > 30 && line.Problem == TextProblem.None);
        view.Reader.Reveal(1, line.Area);
        ClickPage(view, 1, line.Area.Middle.X, line.Area.Middle.Y);
        var box = Inside<System.Windows.Controls.TextBox>(window).First(box => box.Text == line.Text);
        Wait(100);
        Save(window, "typed-turned");
        Assert.True(box.ActualHeight < box.FontSize * 2.2 && box.ActualWidth > line.Area.Height * 0.8, $"{box.ActualWidth} {box.ActualHeight} {box.FontSize}");
    }));

    [Fact]
    public void Enter_crops_the_page() => Use(() => With(Copy(), (window, view) =>
    {
        view.Reader.Tool = Tool.Crop;
        double before = view.File.Document.View.GetShape(0).Width;
        DragPage(view, 0, (100, 100), (300, 400));
        Press(window, PhysicalKey.Enter);
        Wait(100);
        Assert.True(view.File.Document.View.GetShape(0).Width < before * 0.6);
        Assert.Equal(Tool.Select, view.Reader.Tool);
    }));

    [Fact]
    public void Letters_of_an_installed_font_are_there() => Use(() =>
    {
        // No system has all of these, and every one has one of them.
        var found = ((string[])["Arial", "Helvetica", "Liberation Sans", "DejaVu Sans", "Noto Sans"]).Select(family => (family, letter: Fields.Shaper!.Letter(family, false, false, "K"))).First(one => one.letter is not null);
        Assert.InRange(found.letter!.Value.Width, 600, 720);
        Assert.Contains(" l", found.letter.Value.Path);
        Assert.Null(Fields.Shaper!.Letter("No Such Font", false, false, "K"));
        Assert.Null(Fields.Shaper.Letter(found.family, false, false, "\U00012345"));
    });

    [Fact]
    public void The_list_goes_to_the_place_that_is_shown() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, view.File.PageCount / 2);
        view.ShowSearch("the");
        Until(() => view.Panel.Result.IsDone, "the search");
        var (count, at, _, _, list) = view.Panel.Result;
        Assert.True(at > 8, $"{at} of {count}");
        Wait(100);
        var (first, rows) = list.Shown;
        Assert.InRange(at, first, first + rows.Count - 1);
        var row = rows[at - first];
        double top = row.TranslatePoint(new System.Windows.Point(0, 0), list).Y;
        Assert.True(top >= 0 && top + row.ActualHeight <= list.ActualHeight + 1, $"{top} {list.ActualHeight}");
    }));

    [Fact]
    public void Save_and_undo_work_while_something_is_typed() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.Reader.Tool = Tool.Edit;
        Until(() => view.Reader.KnowsLinesOf(1), "the lines");
        TextLine Line() => view.File.Document.GetTextLines(1).First(line => line.Text.StartsWith("What is", StringComparison.Ordinal));
        System.Windows.Controls.TextBox Box() => Inside<System.Windows.Controls.TextBox>(view.Reader).Single();
        bool Can(string name) => Inside<ToolButton>(window).First(button => button.Name == name).IsEnabled;
        void Open()
        {
            Wait(700);
            var line = Line();
            ClickPage(view, 1, line.Area.Middle.X, line.Area.Middle.Y);
        }

        Open();
        Assert.False(Can("Save") || Can("Undo"));
        Box().Text = "What is inside";
        Wait(50);
        Assert.True(Can("Save") && Can("Undo"));
        Click(Button(window, "Save"));
        Until(() => !view.File.Document.IsUnsaved && !view.IsBusy, "saving");
        using (var saved = PdfDocument.Open(view.File.Document.Path!))
            Assert.Contains(saved.GetTextLines(1), line => line.Text == "What is inside");
        Assert.False(Can("Save"));

        // What was typed and taken back again is no change.
        Open();
        Box().Text = "Something else";
        Wait(50);
        Assert.True(Can("Save"));
        Press(window, PhysicalKey.Escape);
        Assert.False(Can("Save"));

        // In an open line where nothing was typed, the keys take back what was done to it before.
        Open();
        view.Reader.StyleLine(new TextStyle { Size = 40 });
        Assert.Equal(40, Line().UsualSize, 0.1);
        Press(window, PhysicalKey.Z, CommandKey);
        Assert.Equal(26, Line().UsualSize, 0.1);
        Press(window, PhysicalKey.Z, CommandKey);
        Assert.Equal("What is in here", Line().Text);
    }));

    [Fact]
    public void All_pages_begin_at_the_one_that_is_read() => Use(() => With(Write("Long.pdf", Samples.Pages([.. Enumerable.Range(1, 200).Select(i => "Page " + i)])), (window, view) =>
    {
        Go(view, 120);
        view.Organize(true);
        Wait(100);
        var grid = Inside<PageGrid>(window).Single(one => one.IsVisible && one.ActualWidth > 400);
        Assert.InRange(120, grid.Shown.First, grid.Shown.Last);
        Assert.Empty(grid.Selected);
        Press(window, PhysicalKey.ArrowRight);
        Assert.Equal([121], grid.Selected);

        // Another size of the window or of the pictures keeps the pages that somebody scrolled to.
        var target = (FrameworkElement)grid.KeyTarget;
        for (int i = 0; i < 6; i++)
            Turn(target, 1);
        Wait(500);
        int middle = (grid.Shown.First + grid.Shown.Last) / 2;
        Assert.True(middle < 118);
        foreach (double width in (double[])[800, 1500, 1000])
        {
            window.Width = width;
            Wait(150);
            Assert.InRange((grid.Shown.First + grid.Shown.Last) / 2, middle - 12, middle + 12);
        }

        for (int i = 0; i < 3; i++)
        {
            grid.PictureWidth /= 1.25;
            Wait(100);
            Assert.InRange(middle, grid.Shown.First, grid.Shown.Last);
        }

        view.Organize(false);
        Assert.Equal(120, view.Reader.CurrentPage);
    }));

    [Fact]
    public void Pictures_are_replaced_and_saved_with_the_right_button() => Use(() => With(Copy(), (window, view) =>
    {
        string folder = Path.GetDirectoryName(view.File.Document.Path!)!, photo = Path.Combine(folder, "photo.jpg"), to = Path.Combine(folder, "Saved.jpg");
        byte[] data = Samples.Photo(300, 150);
        File.WriteAllBytes(photo, data);
        System.Windows.Controls.MenuItem Entry(string name)
        {
            Wait(200);
            Assert.True(view.PageMenu!.IsOpen);
            return view.PageMenu.Items.OfType<System.Windows.Controls.MenuItem>().First(item => item.Header as string == name);
        }

        void Choose(System.Windows.Controls.MenuItem item)
        {
            view.PageMenu!.IsOpen = false;
            item.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
        }


        // One that somebody put on the page.
        var shape = view.File.Document.View.GetShape(1);
        view.File.Edit("Add", (edit, pages) => Notes.Stamp(edit, pages[1], shape, new RectD(200, 420, 400, 520), Engine.Editing.Pictures.Add(edit, Samples.Photo(200, 100, 3))!.Value.Reference, "Picture"));
        Go(view, 1);
        Wait(200);
        try
        {
            FilePicking.ChooseInstead = (_, _) => [photo];
            Click((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(1, 300, 470), MouseButton.Right);
            Choose(Entry("Replace picture"));
            Wait(200);
            Assert.Equal(300, PagePictures.Of(view.File.Document.File, NotesIn(view.File.Document, 1).Single(note => note.Kind == NoteKind.Picture))!.Width);
            FilePicking.ChooseInstead = (_, _) => [to];
            Click((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(1, 300, 470), MouseButton.Right);
            Choose(Entry("Save picture"));
            Until(() => File.Exists(to), "the picture");
            Assert.Equal(data, File.ReadAllBytes(to));

            // All of them at once, each as it is.
            string all = Directory.CreateDirectory(Path.Combine(folder, "All")).FullName;
            FilePicking.ChooseInstead = (_, _) => [all];
            var dialog = PicturesDialog.ForTest(view);
            dialog.OnlyInsideForTest();
            dialog.Show();
            Wait(100);
            Save(dialog, "use-pictures-inside");
            Press(dialog, PhysicalKey.Enter);
            Until(() => !dialog.IsVisible, "the pictures");
            Assert.Contains(Directory.GetFiles(all, "*.jpg"), file => File.ReadAllBytes(file).AsSpan().SequenceEqual(data));

            // One that is a part of a page.
            view.File.Edit("Flatten", (edit, pages) =>
            {
                var (made, _, _, _, _) = Engine.Editing.Pictures.Add(edit, data)!.Value;
                var dict = edit.ChangeDict(pages[0]);
                dict["Contents"] = edit.Add(new PdfStream([], "q 200 0 0 100 100 300 cm /Im Do Q"u8.ToArray()));
                dict["Resources"] = new PdfDict { ["XObject"] = new PdfDict { ["Im"] = made } };
            });
            Go(view, 0);
            Wait(200);
            var area = PagePictures.List(view.File.Document.File, view.File.Document.PageList[0], view.File.Document.View.GetShape(0)).Single().Area;
            var at = view.Reader.OnScreen(0, area.Middle.X, area.Middle.Y);
            Click((FrameworkElement)view.Reader.KeyTarget, at, MouseButton.Right);
            Assert.NotNull(Entry("Save picture"));
            Choose(Entry("Remove picture"));
            Wait(200);
            Assert.Empty(PagePictures.List(view.File.Document.File, view.File.Document.PageList[0], view.File.Document.View.GetShape(0)));
        }
        finally
        {
            FilePicking.ChooseInstead = null;
        }
    }));

    [Fact]
    public void A_header_is_corrected_where_it_was_left() => Use(() => With(Copy(), (window, view) =>
    {
        var dialog = HeaderFooterDialog.ForTest(view, "A smal garden");
        dialog.Show();
        Inside<System.Windows.Controls.ComboBox>(dialog).Last().SelectedIndex = 0;
        Inside<System.Windows.Controls.CheckBox>(dialog).Last().IsChecked = true;
        Until(() => dialog.IsReady, "the preview");
        Press(dialog, PhysicalKey.Enter);
        Wait(200);
        Assert.DoesNotContain("A smal garden", view.File.Document.TextOf(0));
        Assert.Contains("A smal garden", view.File.Document.TextOf(1));

        var again = HeaderFooterDialog.ForTest(view);
        again.Show();
        Assert.Equal("A smal garden", Inside<System.Windows.Controls.TextBox>(again).First().Text);
        Assert.True(Inside<System.Windows.Controls.CheckBox>(again).Last().IsChecked);
        Assert.Equal(0, Inside<System.Windows.Controls.ComboBox>(again).Last().SelectedIndex);
        again.Close();

        // Numbers on the ones that the file has already. The cover, which is seen now, has none.
        var numbers = PageNumberDialog.ForTest(view);
        numbers.UseForTest(2, 3, "");
        numbers.Show();
        bool Warns() => Inside<System.Windows.Controls.TextBlock>(numbers).Any(text => text.IsVisible && text.Text.StartsWith("There are words in this place on page 2", StringComparison.Ordinal));
        Until(() => numbers.IsReady && Warns(), "the warning");
        Save(numbers, "use-numbers-over-words");
        numbers.UseForTest(3, 3, "");
        Until(() => !Warns(), "no warning");
        numbers.Close();
    }));

    [Fact]
    public void A_crooked_scan_is_straightened() => Use(() =>
    {
        var sheet = new Sheet();
        for (int i = 0; i < 20; i++)
            sheet.Text(12, 70, 90 + i * 26, "The rent is paid on the first day of each month, and the water too.");
        using var made = Samples.Open(sheet.Pdf());
        made.Change("Tilt", edit => Scans.Straighten(edit, made.PageList[0], made.View.GetShape(0), 2));
        var picture = made.View.DrawPage(0, 2);
        using var scan = Samples.Open(Samples.Pages(["One"]));
        scan.Change("Scan", edit =>
        {
            var dict = edit.ChangeDict(scan.PageList[0]);
            dict["MediaBox"] = PdfArray.Numbers(0, 0, 600, 800);
            dict["Contents"] = edit.Add(new PdfStream([], "600 0 0 800 0 0 cm /Im Do"u8.ToArray()));
            dict["Resources"] = new PdfDict { ["XObject"] = new PdfDict { ["Im"] = Engine.Editing.Pictures.Add(edit, Engine.Editing.Pictures.ToPng(picture))!.Value.Reference } };
        });
        string path = Path.Combine(Path.GetDirectoryName(Write("x.pdf", Samples.Pages(["One"])))!, "Scan.pdf");
        scan.Save(path);
        With(path, (window, view) =>
        {
            Assert.NotNull(Scans.TiltOf(view.File.Document.View, 0));
            Finish(view.StraightenScansAsync());
            Assert.Null(Scans.TiltOf(view.File.Document.View, 0));
            Assert.True(view.File.Document.IsUnsaved);
            Press(window, PhysicalKey.Z, CommandKey);
            Wait(100);
            Assert.NotNull(Scans.TiltOf(view.File.Document.View, 0));
        });
    });

    [Fact]
    public void The_cover_can_stand_alone() => Use(() => With(Copy(), (window, view) =>
    {
        double Top(int page) => view.Reader.OnScreen(page, 0, 0).Y;
        view.Reader.TwoPages = true;
        Assert.Equal(Top(0), Top(1), 1);
        view.Reader.CoverAlone = true;
        Wait(100);
        Assert.True(Top(1) > Top(0) + 100);
        Assert.Equal(Top(1), Top(2), 1);
        Assert.Equal(Top(3), Top(4), 1);
        Assert.True(Top(5) > Top(4) + 100);
        view.Reader.GoTo(0);
        view.Reader.Zoom = Reader.FitPage;
        view.Reader.GoTo(2);
        Wait(200);
        Save(window, "use-cover-alone");
        Assert.True(view.Reader.OnScreen(1, 0, 0).X > 0 && view.Reader.OnScreen(2, view.File.Document.Sizes[2].Width, 0).X < view.Reader.ActualWidth, "Both pages are seen");
        view.Reader.CoverAlone = false;
        Assert.Equal(Top(2), Top(3), 1);
    }));

    [Fact]
    public void A_file_that_another_program_wrote_is_shown_again() => Use(() =>
    {
        string path = Write("Long.pdf", Samples.Pages([.. Enumerable.Range(1, 9).Select(i => "Page " + i)]));
        var window = OpenWindow(path);
        var view = window.Current!;
        void Look()
        {
            for (int i = 0; i < 2; i++)
                Finish(window.TakeNewerAsync());
        }

        view.Reader.GoTo(4, 0.5);
        Wait(200);
        File.WriteAllBytes(path, Samples.Pages([.. Enumerable.Range(1, 7).Select(i => "New page " + i)]));
        Look();
        Assert.NotSame(view, window.Current);
        view = Assert.Single(window.Views);
        Assert.Contains("New page 5", view.File.Document.TextOf(4));
        Wait(200);
        Assert.Equal(4, view.Reader.Place.Page);

        // Nor what is just being drawn or typed.
        Go(view, 4);
        view.Reader.Tool = Tool.Pen;
        DragPage(view, 4, (100, 100), (150, 120), (200, 160));
        Assert.True(view.Reader.IsInHand);
        File.WriteAllBytes(path, Samples.Pages([.. Enumerable.Range(1, 8).Select(i => "Third " + i)]));
        Look();
        Assert.Same(view, window.Current);
        view.Reader.FinishStrokes();
        Look();
        Assert.Same(view, window.Current);
        Assert.Single(NotesIn(view.File.Document, 4));
        view.File.Undo();
        view.Reader.Tool = Tool.Select;

        // A line that is open, as the first change of all. The file is written over in its place, as some programs do.
        CloseWithoutSaving(window);
        path = Write("Typed.pdf", Samples.Pages(["One line", "Two"]));
        window = OpenWindow(path);
        view = window.Current!;
        view.Reader.Tool = Tool.Edit;
        Until(() => view.Reader.KnowsLinesOf(0), "the lines");
        ClickPage(view, 0, 60, 95);
        Type(window, "Mine ");
        Until(() => view.File.Document.IsKept, "the copy");
        using (var over = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
            over.Write(Samples.Pages(["Something else", "that is longer", "than before"]));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(2));
        Look();
        Assert.Same(view, window.Current);
        view.Reader.EndTyping();
        Wait(200);
        Assert.Contains("Mine", view.File.Document.TextOf(0));
        Assert.Contains("One", view.File.Document.TextOf(0).Replace("Mine ", ""));
        view.File.Undo();

        // What somebody changed is never given up for it.
        view.File.Edit("Turn", (edit, pages) => Pages.Rotate(edit, pages[0], 90));
        File.WriteAllBytes(path, Samples.Pages(["Another one"]));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        Look();
        Assert.Same(view, window.Current);
        Assert.True(view.File.Document.IsUnsaved);
        CloseWithoutSaving(window);
    });

    [Fact]
    public void Typing_goes_on_after_saving() => Use(() =>
    {
        string path = Write("Letter.pdf", new Sheet().Text(12, 60, 100, "The rent is due on the first day.").Text(12, 60, 116, "A second line of words.").Pdf());
        With(path, (window, view) =>
        {
            view.Reader.Tool = Tool.Edit;
            Until(() => view.Reader.KnowsLinesOf(0), "the lines");
            ClickPage(view, 0, 100, 97);
            Wait(100);
            Press(window, PhysicalKey.End);
            Type(window, " It is ");
            Finish(view.SaveAsync());
            Type(window, "paid ");
            Until(() => !view.Reader.IsComingBack, "the box");
            Assert.True(view.Reader.TypesWithLook);
            Type(window, "at once.");
            view.Reader.EndTyping();
            Wait(300);
            Assert.Contains("It is paid at once.", view.File.Document.TextOf(0).Replace("\r\n", " "));
            Assert.Equal(Tool.Edit, view.Reader.Tool);

            // Also words of one's own.
            view.Reader.Tool = Tool.Text;
            ClickPage(view, 0, 100, 300);
            Type(window, "My own ");
            Press(window, PhysicalKey.S, CommandKey);
            Until(() => !view.Reader.IsComingBack && !view.IsBusy && view.Reader.TypesWithLook, "the box");
            Type(window, "words");
            view.Reader.EndTyping();
            Wait(200);
            Assert.Equal("My own words", Assert.Single(NotesIn(view.File.Document, 0)).Text);
            Finish(view.SaveAsync());
        });
    });

    [Fact]
    public void Fields_are_copied() => Use(() => With(Write("Form.pdf", Samples.Pages(["One", "Two"])), (window, view) =>
    {
        view.Reader.Tool = Tool.Field;
        view.Reader.NewField = FieldType.CheckBox;
        ClickPage(view, 0, 100, 60);
        Until(() => view.Reader.Chosen is not null, "the field");
        Press(window, PhysicalKey.C, CommandKey);
        for (int i = 0; i < 3; i++)
        {
            Press(window, PhysicalKey.V, CommandKey);
            Wait(150);
        }

        var fields = view.File.Document.GetFields();
        Assert.Equal(4, fields.Count);
        Assert.Equal(4, fields.Select(field => field.Name).Distinct().Count());
        Assert.All(fields, field => Assert.Equal(fields[0].Area.Left, field.Area.Left, 0.1));
        Assert.All(fields.Zip(fields.Skip(1)), two => Assert.True(two.Second.Area.Top > two.First.Area.Bottom));
        Click((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(0, fields[1].Area.Middle.X, fields[1].Area.Middle.Y), MouseButton.Right);
        Wait(100);
        Assert.Equal(["Copy field", "Paste field here", "Delete field"], view.PageMenu!.Items.OfType<System.Windows.Controls.MenuItem>().Select(item => (string)item.Header));
        Save(window, "use-fields-copied");
        view.PageMenu.IsOpen = false;
    }));

    [Fact]
    public void A_wide_page_does_not_push_the_others_aside() => Use(() => With(Write("Long.pdf", Samples.Pages([.. Enumerable.Range(1, 5).Select(i => "Page " + i)])), (window, view) =>
    {
        double Off() => (view.Reader.OnScreen(0, 0, 0).X + view.Reader.OnScreen(0, view.File.Document.View.GetShape(0).Width, 0).X) / 2 - view.Reader.ActualWidth / 2;
        view.File.Edit("Turn", (edit, pages) =>
        {
            foreach (var page in pages)
                Pages.Rotate(edit, page, 90);
        });
        view.Reader.Zoom = Reader.FitWidth;
        Wait(100);
        double before = Off();
        view.Organize(!view.IsOrganizing);
        Wait(200);
        view.File.Edit("Turn", (edit, pages) => Pages.Rotate(edit, pages[1], 90));
        Wait(100);
        view.Organize(!view.IsOrganizing);
        Wait(200);
        Assert.InRange(Off() - before, -12, 12);
        Assert.Equal(0, view.Reader.CurrentPage);
        view.Reader.Zoom = 200;
        view.Reader.Reveal(0, new RectD(0, 0, 5, 5));
        view.Reader.Zoom = Reader.FitWidth;
        Assert.InRange(Off() - before, -12, 12);
    }));

    [Fact]
    public void A_narrow_window_shows_the_tool_that_is_in_use() => Use(() => With(Copy(), (window, view) =>
    {
        window.Width = 820;
        Wait(300);
        var menu = Inside<ToolButton>(window).First(button => button.Name == "Tools" && button.IsVisible);
        string? before = menu.IconOutline;
        view.Reader.Tool = Tool.Arrow;
        Wait(50);
        Assert.True(menu.IsOn);
        Assert.Equal(Icons.Arrow, menu.IconOutline);
        view.Reader.Tool = Tool.Select;
        Wait(50);
        Assert.Equal(before, menu.IconOutline);
    }));

    [Fact]
    public void The_place_stays_when_a_tool_is_open_at_the_end() => Use(() =>
    {
        string path = Write("Long.pdf", Samples.Pages([.. Enumerable.Range(1, 9).Select(i => "Page " + i)]));
        double[] places = [0, 0, 0];
        for (int i = 0; i < places.Length; i++)
        {
            var window = OpenWindow(path);
            var view = window.Current!;
            if (i == 0)
                view.Reader.GoTo(4, 0.5);
            Wait(200);
            var (page, down) = view.Reader.Place;
            places[i] = page + down;
            view.Reader.Tool = Tool.BlackOut;
            Wait(200);
            CloseWithoutSaving(window);
        }

        Assert.InRange(places[2] - places[0], -0.02, 0.02);
    });

    [Fact]
    public void The_whole_page_is_shown_from_its_top() => Use(() =>
    {
        var window = OpenWindow(Write("Long.pdf", Samples.Pages([.. Enumerable.Range(1, 9).Select(i => "Page " + i)])));
        var view = window.Current!;
        view.Reader.Zoom = 300;
        view.Reader.GoTo(4, 0.6);
        Wait(100);
        int page = view.Reader.CurrentPage;
        Press(window, PhysicalKey.Digit0, CommandKey);
        Wait(100);
        Assert.Equal(page, view.Reader.CurrentPage);
        var shape = view.File.Document.View.GetShape(page);
        Assert.True(view.Reader.OnScreen(page, 0, 0).Y >= 0);
        Assert.True(view.Reader.OnScreen(page, 0, shape.Height).Y <= view.Reader.ActualHeight);
        CloseWithoutSaving(window);
    });

    [Fact]
    public void A_note_is_read_by_resting_on_it() => Use(() => With(Write("Noted.pdf", Samples.Pages("A")), (window, view) =>
    {
        view.File.Edit("Note", (edit, pages) => Notes.Comment(edit, pages[0], view.File.Document.View.GetShape(0), new PointD(100, 100), "Is this still true?", new Ink(255, 200, 0), "Jane"));
        Wait(200);
        Hover((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(0, 110, 110));
        Wait(700);
        Save(window, "note-told");
        Assert.Contains(Inside<System.Windows.Controls.TextBlock>(window), text => text.Text == "Is this still true?" && text.IsVisible && Inside<System.Windows.Controls.TextBlock>(view.Panel).All(other => other != text));
        Hover((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(0, 20, 180));
        Wait(100);
        Assert.DoesNotContain(Inside<System.Windows.Controls.TextBlock>(window), text => text.Text == "Is this still true?" && text.IsVisible && Inside<System.Windows.Controls.TextBlock>(view.Panel).All(other => other != text));
    }));

    [Fact]
    public void A_comparison_that_nobody_changed_closes_without_a_question() => Use(() =>
    {
        var window = OpenWindow(Write("One.pdf", Samples.Pages("Same", "Old words")));
        var view = window.Add(PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, window.Current!.File.Document.Copy(), [0], staysOpen: true))), "Changes.pdf");
        view.IsOnlyToLookAt = true;
        Question.AnswerInstead = (_, _, _) => throw new InvalidOperationException("It asked.");
        Finish(window.CloseAsync(view));
        Question.AnswerInstead = null;
        Assert.DoesNotContain(view, window.Views);
        CloseWithoutSaving(window);
    });

    [Fact]
    public void Text_in_a_field_is_as_large_as_it_will_be() => Use(() => With(Write("Form.pdf", Samples.Form()), (window, view) =>
    {
        var field = view.File.Fields.First(one => one.Kind == FieldKind.Text && !one.IsReadOnly);
        ClickPage(view, field.Page, field.Area.Middle.X, field.Area.Middle.Y);
        var box = Inside<System.Windows.Controls.TextBox>(view.Reader).Single();
        double before = box.FontSize;
        Type(window, "1234 Old Boulevard of the Long Names, Building Seven, Second Floor");
        Save(window, "field-typed");
        double now = box.FontSize, scale = view.Reader.Percent / 100 * 96 / 72;
        double size = Fields.LookOf(field, box.Text).Size;
        Assert.InRange(now, size * scale * 0.95, size * scale);
        Assert.True(now <= before);
        Press(window, PhysicalKey.Enter);
        Wait(200);
        Save(window, "field-filled");
    }));

    [Fact]
    public void In_a_low_window_the_menu_has_everything() => Use(() => With(Copy(), (window, view) =>
    {
        (window.Width, window.Height) = (700, 500);
        Wait(200);
        Click(Button(window, "More"));
        Wait(300);
        SaveWithPopup("low-menu");
        Press(window, PhysicalKey.Escape);
    }));

    [Fact]
    public void The_watermark_window_shows_the_one_that_is_there() => Use(() => With(Copy(), (window, view) =>
    {
        WatermarkDialog Show()
        {
            var dialog = WatermarkDialog.ForTest(view);
            dialog.Show();
            Until(() => dialog.IsReady, "the preview");
            return dialog;
        }

        void Put(WatermarkDialog dialog)
        {
            Press(dialog, PhysicalKey.Enter);
            Until(() => !dialog.IsVisible, "the dialog to close");
            Wait(200);
        }

        var first = Show();
        first.ForTest("#C2141B");
        Put(first);
        var second = Show();
        Assert.Equal(("Draft", "#C2141B", null), second.ForTest());
        byte[] logo = Samples.Photo(200, 100);
        second.ForTest(picture: logo);
        Put(second);
        Assert.DoesNotContain("Draft", view.File.Document.TextOf(0));

        // Only on two pages now. The others keep theirs, and that is said.
        var third = Show();
        Assert.Equal("", third.ForTest().Words);
        Assert.Equal(logo, third.ForTest().Picture);
        Save(third, "watermark-again");
        Inside<System.Windows.Controls.TextBox>(third).Last().Text = "1-2";
        Wait(100);
        Put(third);
        Assert.Equal("2 pages changed. The other pages keep what they had.", view.SaidLast);
        for (int page = 0; page < view.File.PageCount; page++)
            Assert.True(PageMarks.Has(view.File.Document.File, [view.File.Document.PageList[page]]).HasFlag(MarkKind.Watermark));
    }));

    [Fact]
    public void A_larger_app_has_larger_menus_and_the_same_pages() => Use(() => With(Copy(), (window, view) =>
    {
        static double High(FrameworkElement element)
        {
            DependencyObject top = element;
            while (System.Windows.Media.VisualTreeHelper.GetParent(top) is { } above)
                top = above;
            return element.TransformToAncestor((System.Windows.Media.Visual)top).TransformBounds(new Rect(element.RenderSize)).Height;
        }

        (double Menu, double Page) Look()
        {
            Wait(200);
            Go(view, 0);
            view.Reader.Zoom = 100;
            view.Reader.GoTo(0);
            Wait(100);
            double page = view.Reader.OnScreen(0, 0, 100).Y - view.Reader.OnScreen(0, 0, 0).Y;
            Click((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(0, 30, 30), MouseButton.Right);
            Wait(200);
            double menu = High(view.PageMenu!.Items.OfType<System.Windows.Controls.MenuItem>().First());
            SaveWithPopup("menu-size-" + OddSnap.UI.UiScale.Current.ToString(System.Globalization.CultureInfo.InvariantCulture));
            view.PageMenu.IsOpen = false;
            return (menu, page * OddSnap.UI.UiScale.Current);
        }

        try
        {
            var usual = Look();
            OddSnap.UI.UiScale.Set(1.5);
            var large = Look();
            Assert.Equal(usual.Menu * 1.5, large.Menu, 1.0);
            Assert.Equal(usual.Page, large.Page, 1.0);
            Assert.Equal(100, view.Reader.Percent, 0.5);
        }
        finally
        {
            OddSnap.UI.UiScale.Set(1);
        }

        Assert.Equal(Look().Page, 100 * 96 / 72d, 1.0);
    }));

    [Fact]
    public void Where_a_link_leads_is_told_beside_the_mouse() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        var links = view.File.Document.View.GetLinks(1).OrderBy(link => link.Area.Top).ToList();
        Assert.True(links.Count > 1);
        foreach (var link in links.Append(links[0]).Append(links[^1]))
        {
            var at = view.Reader.OnScreen(1, link.Area.Middle.X, link.Area.Middle.Y);
            Hover((FrameworkElement)view.Reader.KeyTarget, at);
            Until(() => view.Told is not null, "the words");
            Wait(50);
            var told = view.Told!.Value;
            Assert.InRange(told.Top, at.Y - told.Height - 30, at.Y + 30);
            Assert.InRange(told.Left, 0, at.X + 30);
            Hover((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(1, 5, 5));
            Until(() => view.Told is null, "the words to go");
        }

        Hover((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(1, links[0].Area.Middle.X, links[0].Area.Middle.Y));
        Until(() => view.Told is not null, "the words");
        view.Reader.GoTo(3);
        Wait(100);
        Assert.Null(view.Told);
    }));

    [Fact]
    public void In_the_smallest_window_every_tool_can_be_reached() => Use(() => With(Copy(), (window, view) =>
    {
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
        Wait(200);
        Click(Button(window, "Tools"));
        Wait(300);
        SaveWithPopup("small-tools");
        var menu = PopupSurface.All.Last();
        Assert.True(menu.Root.DesiredSize.Height <= window.ActualHeight, $"{menu.Root.DesiredSize.Height} in {window.ActualHeight}");
        Press(window, PhysicalKey.Escape);
    }));

    [Fact]
    public void Escape_closes_a_list_and_not_its_window() => Use(() => With(Copy(), (window, view) =>
    {
        var dialog = PageNumberDialog.ForTest(view);
        dialog.Show();
        Until(() => dialog.IsReady, "the preview");
        var box = Inside<System.Windows.Controls.ComboBox>(dialog).First();
        box.IsDropDownOpen = true;
        Wait(150);
        Press(dialog, PhysicalKey.Escape);
        Wait(150);
        Assert.False(box.IsDropDownOpen);
        Assert.True(dialog.IsVisible);
        Press(dialog, PhysicalKey.Escape);
        Wait(150);
        Assert.False(dialog.IsVisible);
    }));

    [Fact]
    public void A_copied_field_is_pasted_into_another_file() => Use(() => With(Write("Form.pdf", Samples.Pages(["One"])), (window, view) =>
    {
        view.File.Edit("Add", (edit, pages) => Fields.Create(edit, pages[0], view.File.Document.View.GetShape(0), FieldKind.Text, new RectD(60, 100, 200, 120), "Name", false, null));
        view.Use(Tool.Field);
        Wait(200);
        ClickPage(view, 0, 120, 110);
        Press(window, PhysicalKey.C, CommandKey);
        var other = window.Add(PdfDocument.Open(Write("Other.pdf", Samples.Pages(["Two"]))), null);
        Wait(300);
        Assert.Equal(Tool.Select, other.Reader.Tool);
        other.Reader.KeyTarget.Focus();
        Press(window, PhysicalKey.V, CommandKey);
        Wait(200);
        Assert.Single(other.File.Document.GetFields());
        Assert.Equal(Tool.Field, other.Reader.Tool);
        other.File.Undo();
    }));

    [Fact]
    public void A_drawing_says_that_it_is_none_of_the_pictures() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 0);
        view.Use(Tool.Edit);
        Until(() => view.Reader.KnowsLinesOf(0), "the lines");
        // The green hill of the cover.
        ClickPage(view, 0, 100, view.File.Document.View.GetShape(0).Height - 60);
        Until(() => view.SaidLast.StartsWith("This is drawn", StringComparison.Ordinal), "the reason");
    }));

    [Fact]
    public void All_notes_go_at_once_and_what_was_signed_can_stay() => Use(() => With(Copy(), (window, view) =>
    {
        int before = Enumerable.Range(0, view.File.PageCount).Sum(page => NotesIn(view.File.Document, page).Count);
        view.File.Edit("Add", (edit, pages) =>
        {
            for (int page = 0; page < 3; page++)
            {
                var shape = view.File.Document.View.GetShape(page);
                Notes.Shape(edit, pages[page], shape, NoteKind.Rectangle, new PointD(100, 100), new PointD(200, 150), new Ink(200, 0, 0), 2);
                if (page == 1)
                    Notes.Write(edit, pages[page], shape, new RectD(100, 300, 300, 320), "Signed by Ada", new Ink(0, 0, 0), 12);
            }
        });
        List<Note> Now() => [.. Enumerable.Range(0, view.File.PageCount).SelectMany(page => NotesIn(view.File.Document, page))];
        Assert.Equal(before + 4, Now().Count);
        int texts = Now().Count(note => note.Kind is NoteKind.Text or NoteKind.Picture);
        try
        {
            Question.AnswerInstead = (_, _, answers) => { Assert.Equal(3, answers.Length); return 0; };
            Finish(view.DeleteAllNotesAsync());
            Assert.Equal(before + 4, Now().Count);
            Question.AnswerInstead = (_, _, _) => 2;
            Finish(view.DeleteAllNotesAsync());
            Assert.Equal(texts, Now().Count);
            Assert.All(Now(), note => Assert.True(note.Kind is NoteKind.Text or NoteKind.Picture));
            view.File.Undo();
            Assert.Equal(before + 4, Now().Count);
            Question.AnswerInstead = (_, _, _) => 1;
            Finish(view.DeleteAllNotesAsync());
            Assert.Empty(Now());
            view.File.Undo();
        }
        finally
        {
            Question.AnswerInstead = null;
        }
    }));

    [Fact]
    public void After_a_deleted_note_the_next_one_of_the_list_is_chosen() => Use(() => With(Write("Notes.pdf", Samples.Pages("One", "Two", "Three")), (window, view) =>
    {
        view.File.Edit("Add", (edit, pages) =>
        {
            for (int page = 0; page < 3; page++)
                Notes.Shape(edit, pages[page], view.File.Document.View.GetShape(page), NoteKind.Rectangle, new PointD(100, 100), new PointD(200, 150), new Ink(200, 0, 0), 2);
        });
        view.Panel.Show(PanelPart.Notes);
        Until(() => Inside<ToolButton>(view.Panel).Any(button => button.Name == "Next note" && button.IsVisible), "the notes");
        Click(Inside<ToolButton>(view.Panel).First(button => button.Name == "Next note"));
        Wait(100);
        view.Reader.KeyTarget.Focus();
        for (int left = 2; left > 0; left--)
        {
            Press(window, PhysicalKey.Delete);
            Until(() => view.Reader.SelectedNote is not null, "the next note");
            Assert.Equal(left, Enumerable.Range(0, 3).Sum(page => NotesIn(view.File.Document, page).Count));
        }
    }));

    [Fact]
    public void Selected_text_becomes_a_link() => Use(() => With(Write("Links.pdf", Samples.Pages("Visit the garden")), (window, view) =>
    {
        try
        {
            LinkDialog.AnswerInstead = _ => ("https://example.com/", null, false);
            Go(view, 0);
            view.Reader.KeyTarget.Focus();
            view.Reader.SelectAll();
            view.Reader.LinkSelection();
            Assert.Equal("https://example.com/", Assert.Single(view.File.Document.View.GetLinks(0)).Address);
        }
        finally
        {
            LinkDialog.AnswerInstead = null;
        }
    }));

    [Fact]
    public void Headings_become_chapters() => Use(() => With(Write("Report.pdf", Headed()), (window, view) =>
    {
        view.Panel.Show(PanelPart.Outline);
        Wait(100);
        Click(Inside<ToolButton>(view.Panel).First(button => button.Name == "Make chapters from the headings"));
        Until(() => view.File.Document.View.GetOutline().Count > 0, "the chapters");
        Assert.Equal(["The garden", "Water", "Light"], view.File.Document.View.GetOutline().Select(chapter => chapter.Title));
        view.File.Undo();
        Assert.Empty(view.File.Document.View.GetOutline());
    }));

    private static byte[] Headed()
    {
        const string body = "Most of the beds got water twice a week, and that was enough for all of them this year.";
        var sheet = new Sheet().Text(26, 64, 90, "The garden");
        double at = 130;
        foreach (string heading in (string[])["Water", "Light"])
        {
            sheet.Text(16, 64, at += 40, heading);
            for (int i = 0; i < 5; i++)
                sheet.Text(11, 64, at += 16, body);
        }

        return sheet.Pdf();
    }

    /// <summary>What a menu offers is for the file that is shown, so another one must not take its place meanwhile.</summary>
    [Fact]
    public void A_newer_file_waits_until_the_menu_is_closed() => Use(() =>
    {
        string path = Write("Menu.pdf", Samples.Pages("Old"));
        var window = OpenWindow(path);
        var view = window.Current!;
        Wait(200);
        Click(Button(window, "More"));
        Wait(100);
        Assert.True(MenuSizes.IsMenuOpen);
        File.WriteAllBytes(path, Samples.Pages("New", "Second"));
        for (int i = 0; i < 3; i++)
            Finish(window.TakeNewerAsync());
        Assert.Same(view, window.Current);
        Press(window, PhysicalKey.Escape);
        Until(() => !MenuSizes.IsMenuOpen, "the menu to close");
        for (int i = 0; i < 3; i++)
            Finish(window.TakeNewerAsync());
        Assert.NotSame(view, window.Current);
        CloseWithoutSaving(window);
    });

    [Fact]
    public void A_size_that_was_only_tried_leaves_no_gap() => Use(() => With(Copy(), (window, view) =>
    {
        Go(view, 1);
        view.Reader.Tool = Tool.Edit;
        Until(() => view.Reader.KnowsLinesOf(1), "the lines");
        List<(string, double)> Now() => [.. view.File.Document.GetTextLines(1).Select(line => (line.Text, Math.Round(line.Area.Top, 1)))];
        var before = Now();
        var line = view.File.Document.GetTextLines(1).First(line => line.Text.StartsWith("This guide", StringComparison.Ordinal));
        ClickPage(view, 1, line.Area.Middle.X, line.Area.Middle.Y);
        Inside<System.Windows.Controls.TextBox>(view.Reader).First(box => box.Text == line.Text).Select(5, 5);
        view.Reader.StyleLine(new TextStyle { Size = 40 });
        Assert.NotEqual(before, Now());
        view.Reader.StyleLine(new TextStyle { Size = line.UsualSize });
        Assert.Equal(before, Now());
    }));

    [Fact]
    public void The_print_window_shows_the_page_on_its_paper() => Use(() => With(Write("Print.pdf", Samples.Pages("One", "Two", "Three")), (window, view) =>
    {
        var dialog = PrintWindow.ForTest(view, ["Office"]);
        dialog.Show();
        Until(() => dialog.IsReady, "the preview");
        var print = Inside<Wpf.Ui.Controls.Button>(dialog).First(button => button.Content as string == "Print");
        Assert.True(print.IsEnabled);
        var pages = Inside<System.Windows.Controls.TextBox>(dialog).First(box => System.Windows.Automation.AutomationProperties.GetName(box) == "Pages");
        pages.Text = "5-300, abc";
        Wait(50);
        Assert.False(print.IsEnabled);
        Assert.Contains(Inside<System.Windows.Controls.TextBlock>(dialog), text => text.Text == "These page numbers don't fit this file.");
        pages.Text = "2-3";
        Wait(100);
        Assert.True(print.IsEnabled);
        Save(dialog, "print-window");
        dialog.Close();

        // Small pages keep their size, and larger ones are made to fit.
        Assert.Equal(1, PrintWindow.ScaleOn((300, 400), (595, 842), (580, 830), null));
        Assert.Equal(0.5, PrintWindow.ScaleOn((1190, 1684), (595, 842), (595, 842), null), 0.01);
        Assert.Equal(1, PrintWindow.ScaleOn((1190, 1684), (595, 842), (595, 842), "real"));
        Assert.Equal(2, PrintWindow.ScaleOn((297.5, 421), (595, 842), (595, 842), "paper"), 0.01);
        foreach (string? size in (string?[])[null, "real", "paper"])
            Assert.InRange(PrintWindow.Draw(view.File.Document.View, 0, (300, 300), size, 200, 200).PixelWidth, 199, 200);
    }));
}
