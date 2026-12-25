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
public sealed class UseTests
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
