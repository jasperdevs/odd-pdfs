// The windows of the app as they are drawn, for scripts/make-pictures.py, which builds this together with the files that
// the tests use for their windows (AppThread.cs). Each scene is set up through the same calls that the app itself makes.
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using OddPdfs.Desktop.Tests;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddPdfs.UI;
using static OddPdfs.Desktop.Tests.AppThread;
using Color = System.Windows.Media.Color;
using Point = System.Windows.Point;

string files = args[0], shots = args[1];
var only = args.Skip(2).ToHashSet();
const double sharp = 2.125;
const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;

int failed = 0;
// Every picture is of the dark app on a Mac. The two others are only in the one that shows all three.
#if WPF
foreach (var (system, mac) in new[] { ("windows", false) })
#else
KeepsGlassOpen = TitleBar.IsNewest = true;
foreach (var (system, mac) in new[] { ("linux", false), ("mac", true) })
#endif
    foreach (var (name, make) in Scenes())
    {
        if (only.Count > 0 && !only.Contains(name) || !mac && name != "three")
            continue;
        string shown = $"{system}-dark-{name}";
        try
        {
            Run(() =>
            {
                Look(mac, dark: true);
                SettingsStore.Now.DarkPages = DarkPages.Off;
                make(shown);
            });
            Console.WriteLine(shown);
        }
        catch (Exception ex)
        {
            failed++;
            Console.WriteLine($"{shown}: {ex.GetType().Name} {ex.Message}\n{ex.StackTrace}");
        }
    }

return failed;

IEnumerable<(string, Action<string>)> Scenes()
{
    yield return ("three", shown => With(["Trip to Lisbon.pdf"], shown, (_, view) => At(view, 0), panel: true, height: shown.StartsWith("mac") ? 680 : 760));
    yield return ("tabs", shown => With(["Trip to Lisbon.pdf", "Rental agreement.pdf", "Bread recipes.pdf"], shown, (window, _) => { window.Select(0); At(window.Current!, 0); }, panel: true));
    yield return ("search", shown => With(["Rental agreement.pdf"], shown, (_, view) => Search(view, 1, "deposit"), panel: true));
    yield return ("contents", shown => With(["Coffee machine manual.pdf"], shown, (_, view) => { At(view, 11); view.Panel.Show(PanelPart.Outline); }, panel: true));
    yield return ("night", shown => With(["A long night.pdf"], shown, (_, view) => At(view, 3), panel: true));
    yield return ("night-on", shown => { SettingsStore.Now.DarkPages = DarkPages.On; With(["A long night.pdf"], shown, (_, view) => At(view, 3), panel: true); });
    yield return ("two-pages", shown => With(["Bread recipes.pdf"], shown, (_, view) => { view.Reader.TwoPages = true; At(view, 0, Reader.FitWidth); }));
    yield return ("reorder", shown => With(["Report.pdf"], shown, (_, view) => Hold(view, 1, 6)));
    yield return ("turn", shown => With(["Report.pdf"], shown, (_, view) =>
    {
        view.Organize(true);
        Choose(view, 3);
        typeof(FileView).GetMethod("Turn", hidden)!.Invoke(view, [90]);
    }));
    yield return ("extract", shown => With(["Report.pdf"], shown, (_, view) => { view.Organize(true); Choose(view, 1, 3, 4); }));
    yield return ("remembers", shown =>
    {
        foreach (var (name, page, days) in new[] { ("Coffee machine manual.pdf", 30, 0), ("Trip to Lisbon.pdf", 1, 0), ("Rental agreement.pdf", 0, 1), ("Bread recipes.pdf", 4, 3), ("Report.pdf", 2, 6) })
            SettingsStore.Now.Recent.Add(new RecentFile { Path = "/Users/nora/Documents/" + name, Page = page, Opened = DateTime.Now.AddDays(-days) });
        With([], shown, (_, _) => { });
    });
    yield return ("split", shown =>
    {
        With(["Bread recipes.pdf"], shown, (_, view) =>
        {
            view.Organize(true);
            Choose(view);
            ShowDialog((Window)Activator.CreateInstance(typeof(SplitDialog), hidden, null, [view], null)!, shown + "-dialog");
        });
    });
    yield return ("insert", shown => With(["Report.pdf"], shown, (_, view) =>
    {
        view.Organize(true);
        Finish((Task)typeof(FileView).GetMethod("InsertFilesAsync", hidden)!.Invoke(view, [new[] { Path.Combine(files, "Photo 2.jpg"), Path.Combine(files, "Trip to Lisbon.pdf") }, 2])!);
        Choose(view, 2, 3, 4, 5);
    }));
    yield return ("scripts", shown => With(["Order form.pdf"], shown, (_, view) => At(view, 0)));
    yield return ("pictures-to-pdf", shown => With(["Photo 2.jpg", "Photo 1.jpg", "Photo 3.jpg"], shown, (window, view) => At(view, 0, Reader.FitWidth), panel: true));
    yield return ("pdf-to-pictures", shown => With(["Trip to Lisbon.pdf"], shown, (_, view) => { At(view, 0); ShowDialog(PicturesDialog.ForTest(view), shown + "-dialog"); }, panel: true));
#if !WPF
    yield return ("print", shown => With(["Bread recipes.pdf"], shown, (_, view) => { At(view, 0); ShowDialog(Printing.ForTest(view, ["Office", "Living room"]), shown + "-dialog"); }, panel: true));
#endif
#if !WPF
    yield return ("change-text", shown => With(["Bread recipes.pdf"], shown, (window, view) =>
    {
        At(view, 0);
        view.Reader.Tool = Tool.Edit;
        Until(() => view.Reader.KnowsLinesOf(0), "the lines");
        var line = view.File.Document.GetTextLines(0).Where(line => line.Problem == TextProblem.None).OrderBy(line => line.Area.Middle.Y).Skip(1).First();
        Click((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(0, line.Area.Right - 1, line.Area.Middle.Y));
    }));
    yield return ("stamps", shown => With(["Application.pdf"], shown, (_, view) =>
    {
        At(view, 0);
        StampDialog.Take(view, "Approved", "14 March 2026, Nora", "#137A3F");
        Click((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(0, 300, 330));
    }));
    yield return ("crop", shown => With(["Trip to Lisbon.pdf"], shown, (_, view) =>
    {
        At(view, 0);
        view.Reader.Tool = Tool.Crop;
        Wait(100);
        Drag((FrameworkElement)view.Reader.KeyTarget, view.Reader.OnScreen(0, 24, 30), view.Reader.OnScreen(0, 200, 200), view.Reader.OnScreen(0, 396, 400));
    }));
    yield return ("compare", shown =>
    {
        string newer = Path.Combine(files, "Rental agreement, new.pdf");
        File.Copy(Path.Combine(files, "Rental agreement.pdf"), newer, true);
        With(["Rental agreement.pdf", "Rental agreement, new.pdf"], shown, (window, view) =>
        {
            Finish(view.ReplaceAllAsync("three months", "two months", false, true));
            Question.AnswerInstead = (_, _, answers) => answers.Length - 1;
            Finish(window.CompareAsync(window.Views[0], view));
            Until(() => window.Current!.File.Title == "Changes.pdf", "the changes");
            At(window.Current!, 1, Reader.FitWidth);
        }, panel: true);
    });
    yield return ("read-aloud", shown =>
    {
        ReadingBar.SayInstead = (_, stop) => Task.Delay(-1, stop);
        With(["A long night.pdf"], shown, (_, view) => { At(view, 3); view.ReadAloud(); Until(() => view.IsReading, "a voice"); }, height: 620);
        ReadingBar.SayInstead = null;
    });
    yield return ("full-screen", shown => With(["Holiday photos.pdf"], shown, (window, view) =>
    {
        view.Reader.GoTo(1);
        Press(window, Avalonia.Input.PhysicalKey.F11);
        Until(() => view.Show is not null, "the full screen");
        Wait(1200);
        SaveSharp(view.Show!, shown + "-show");
        Press(view.Show!, Avalonia.Input.PhysicalKey.Escape);
        Wait(200);
    }));
#endif
    yield return ("page-numbers", shown => With(["Report.pdf"], shown, (_, view) =>
    {
        At(view, 1);
        ShowDialog(PageNumberDialog.ForTest(view), shown + "-dialog", wait: 1500);
    }));
    yield return ("to-word", shown => With(["Report.pdf"], shown, (_, view) => { At(view, 1); ShowDialog(ExportDialog.ForTest(view, OddPdfs.Engine.Export.ExportKind.Word), shown + "-dialog"); }, panel: true));
    yield return ("highlight", shown => With(["Rental agreement.pdf"], shown, (_, view) =>
    {
        At(view, 1);
        Mark(view, 1, NoteKind.Highlight, "three months before you leave");
        SettingsStore.Now.PenColor = "#137A3F";
        Mark(view, 1, NoteKind.Underline, "only if you changed the color");
        SettingsStore.Now.PenColor = "#E03131";
        Mark(view, 1, NoteKind.StrikeOut, "The carpet has to be cleaned by a company");
        Mark(view, 1, NoteKind.Highlight, "two months' rent");
        view.Reader.Tool = Tool.Highlight;
    }));
    yield return ("draw", shown => With(["Garden plan.pdf"], shown, (_, view) =>
    {
        At(view, 0);
        var ink = Ui.ToInk("#E03131");
        Edit(view, 0, (edit, page, shape) =>
        {
            var around = Enumerable.Range(0, 70).Select(i => (Angle: i / 62d * Math.Tau - 1.9, i)).Select(a => new PointD(318 + (41 + a.i * .07) * Math.Cos(a.Angle), 272 + (39 - a.i * .05) * Math.Sin(a.Angle))).ToList();
            Notes.Draw(edit, page, shape, [around], ink, 4);
            Notes.Shape(edit, page, shape, NoteKind.Arrow, new PointD(196, 304), new PointD(272, 282), ink, 4);
            Notes.Write(edit, page, shape, new RectD(150, 306, 290, 332), "Keep this tree", ink, 16);
        });
        SettingsStore.Now.PenWidth = 4;
        view.Reader.Tool = Tool.Pen;
    }));
    yield return ("text", shown => With(["Application.pdf"], shown, (_, view) =>
    {
        At(view, 0);
        var ink = Ui.ToInk("#0B57D0");
        Edit(view, 0, (edit, page, shape) =>
        {
            Notes.Write(edit, page, shape, new RectD(92, 90, 300, 110), "Nora Lindqvist", ink, 13);
            Notes.Write(edit, page, shape, new RectD(96, 126, 300, 146), "555 0142", ink, 13);
            Notes.Write(edit, page, shape, new RectD(40, 192, 378, 212), "I have a boat, and nobody to row with.", ink, 13);
        });
        SettingsStore.Now.TextColor = "#0B57D0";
        view.Reader.Tool = Tool.Text;
    }));
    yield return ("notes", shown => With(["First draft.pdf"], shown, (_, view) =>
    {
        At(view, 0);
        Mark(view, 0, NoteKind.Highlight, "the noise of the engine");
        Edit(view, 0, (edit, page, shape) =>
        {
            Notes.Comment(edit, page, shape, new PointD(384, 116), "Can we hear the sea here too? Otherwise I love it.", Ui.ToInk("#FFD84D"), "Tomas");
            Notes.Comment(edit, page, shape, new PointD(384, 188), "Would he not count the lighthouse too?", Ui.ToInk("#7FD3FF"), "Ines");
        });
        view.Panel.Show(PanelPart.Notes);
    }, panel: true));
    yield return ("forms", shown => With(["Registration.pdf"], shown, (_, view) =>
    {
        At(view, 0);
        Until(() => view.File.Fields.Count >= 7, "the fields");
        Edit(view, 0, (edit, _, _) =>
        {
            var fields = view.File.Document.GetFields();
            foreach (var (name, value) in new[] { ("first", "Nora"), ("last", "Lindqvist"), ("street", "14 Harbour Street"), ("city", "Easton"), ("parking", ""), ("news", "") })
            {
                var field = fields.First(field => field.Name == name);
                Fields.Fill(edit, field, value.Length > 0 ? value : field.On);
            }
        });
    }));
    yield return ("sign", shown =>
    {
        With(["Rental agreement.pdf"], shown, (_, view) =>
        {
            At(view, 3);
            var pad = new DrawPad();
            pad.Add(SignaturePoints(1.1, 10, 10));
            var signature = pad.Make("#1F3FA8")!;
            Edit(view, 3, (edit, page, shape) => Signing.Put(edit, page, shape, new RectD(44, 146, 186, 146 + 142 * signature.Ratio), signature));
        });
        var dialog = SignatureDialog.ForTest(0, "");
        typeof(SignatureDialog).GetField("_ink", hidden)!.SetValue(dialog, "#1F3FA8");
        ((DrawPad)Private(dialog, "_pad")!).Add(SignaturePoints(2.1, 60, 26));
        ShowDialog(dialog, shown + "-dialog");
    });
    yield return ("black-out", shown => With(["Statement.pdf"], shown, (_, view) =>
    {
        At(view, 0);
        MarkNames(view);
        Assert(Finish(view.BlackOutAsync(ask: false)), "blacked out");
        Search(view, 0, "Lindqvist");
    }, panel: true));
    yield return ("marked", shown => With(["Statement.pdf"], shown, (_, view) =>
    {
        At(view, 0);
        MarkNames(view);
        view.Reader.Tool = Tool.BlackOut;
    }));
    yield return ("password", shown =>
    {
        With(["Rental agreement.pdf"], shown, (_, view) => At(view, 0), panel: true);
        var dialog = (Window)Activator.CreateInstance(typeof(PasswordDialog), hidden, null, [null, Ui.T("{0} has a password.", "Tax 2026.pdf"), (Func<string, bool>)(_ => false)], null)!;
        var box = (System.Windows.Controls.PasswordBox)Private(dialog, "_box")!;
        box.Password = "12345678";
        typeof(System.Windows.Controls.PasswordBox).GetMethod("Select", hidden, [typeof(int), typeof(int)])?.Invoke(box, [8, 0]);
        ShowDialog(dialog, shown + "-dialog");
    });
    yield return ("signed", shown =>
    {
        With(["Contract, signed.pdf"], shown, (_, view) => At(view, 0), panel: true);
        ShowDialog(Question.ForTest(null, "This file is signed",
            Ui.T("It has a digital signature that shows nobody changed it. After this change the signature is no longer valid. Notes and filled in forms are fine."), "Cancel", "Change it anyway"), shown + "-dialog");
    });
    yield return ("smaller", shown => With(["Holiday photos.pdf"], shown, (_, view) =>
    {
        At(view, 0, Reader.FitWidth);
        ShowDialog(SmallerDialog.ForTest(view), shown + "-dialog", wait: 12000);
    }));
    yield return ("merge", shown => ShowDialog(MergeDialog.ForTest(new OddPdfs.UI.MainWindow(), ["Letter.pdf", "Bills.pdf", "Photo.jpg", "Rental agreement.pdf"]), shown + "-dialog"));
    yield return ("scans", shown => With(["Old letter, scanned.pdf"], shown, (_, view) =>
    {
        At(view, 0);
        // Where the look of a Mac is drawn on another system, "oddpdfs searchable" has read the file before.
        if (view.File.Document.View.GetText(0).Text.Trim().Length == 0)
        {
            var tag = TextReading.Languages().FirstOrDefault(language => language.Tag.StartsWith("en", StringComparison.OrdinalIgnoreCase)).Tag ?? throw new InvalidOperationException("No language to read with.");
            var words = Finish(Task.Run(() => ScanDialog.ReadPagesAsync(view.File.Document.View, [0], tag, null, CancellationToken.None)));
            Edit(view, 0, (edit, page, shape) => Scans.AddWords(edit, page, shape, words[0]));
        }

        Search(view, 0, "harvest");
    }, panel: true));
}

void Look(bool mac, bool dark)
{
    UseLook(mac, dark);
#if WPF
    // The blue that Windows comes with, and not the color that somebody has chosen on this computer.
    static Color C(uint c) => Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c);
    if (dark)
        Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(C(0x0078D4), C(0x0091F8), C(0x4CC2FF), C(0x99EBFF));
    else
        Wpf.Ui.Appearance.ApplicationAccentColorManager.Apply(C(0x0078D4), C(0x0067C0), C(0x0067C0), C(0x003E92));
    var resources = System.Windows.Application.Current.Resources;
    var brushes = OddSnap.Presentation.Look.CreateControlBrushes(dark, (System.Windows.Media.Brush)resources["AccentFillColorDefaultBrush"]);
    foreach (var key in brushes.Keys)
        resources[key] = brushes[key];
    OddSnap.Presentation.Theme.ApplyTo(resources);
    Settle();
#endif
}

void With(string[] names, string shown, Action<OddPdfs.UI.MainWindow, FileView> set, bool panel = false, double height = 760)
{
    SettingsStore.Now.ShowsPanel = panel;
    SettingsStore.Now.PanelWidth = 244;
    var window = new OddPdfs.UI.MainWindow { Width = 960, Height = height };
    window.Show();
    Sharpen(window);
    Settle();
    Finish(window.OpenAsync([.. names.Select(name => Path.Combine(files, name))]));
    Wait(200);
    try
    {
        set(window, window.Current!);
        Wait(900);
        Until(() => window.Current is null || window.Current.IsOrganizing || window.Current!.Reader.IsSharp, "sharp pages");
        Wait(300);
        SaveSharp(window, shown);
    }
    finally
    {
        Question.AnswerInstead = (_, _, _) => 1;
        window.Close();
        Until(() => !window.IsVisible, "the window to close");
    }
}

void ShowDialog(Window dialog, string shown, int wait = 300)
{
    dialog.Show();
    Sharpen(dialog);
    Wait(wait);
    SaveSharp(dialog, shown);
    dialog.Close();
    Settle();
}

// As on a screen with this many pixels, so that nothing is made larger afterwards.
void Sharpen(Window window)
{
#if WPF
    VisualTreeHelper.SetRootDpi(window, new DpiScale(sharp, sharp));
#else
    Avalonia.Headless.HeadlessWindowExtensions.SetRenderScaling(Avalonia.Controls.TopLevel.GetTopLevel(((ViewSurface)window.Surface!).View)!, sharp);
#endif
}

void SaveSharp(Window window, string name)
{
    Settle();
#if WPF
    var content = (FrameworkElement)window.Content;
    var size = content.RenderSize;
    var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Round(size.Width * sharp), (int)Math.Round(size.Height * sharp), 96 * sharp, 96 * sharp, PixelFormats.Pbgra32);
    var back = new DrawingVisual();
    using (var drawing = back.RenderOpen())
        drawing.DrawRectangle((System.Windows.Media.Brush)content.FindResource("SolidBackgroundFillColorBaseBrush"), null, new Rect(size));
    picture.Render(back);
    picture.Render(content);
    var file = new System.Windows.Media.Imaging.PngBitmapEncoder { Frames = { System.Windows.Media.Imaging.BitmapFrame.Create(picture) } };
    using var to = File.Create(Path.Combine(shots, name + ".png"));
    file.Save(to);
#else
    Save(window, name, sharp);
#endif
}

// What is done to the files

void At(FileView view, int page, double zoom = 100)
{
    view.Reader.Zoom = zoom;
    view.Reader.GoTo(page);
    Wait(100);
}

void Search(FileView view, int page, string word)
{
    view.Reader.GoTo(page);
    view.ShowSearch(word);
    Wait(900);
    At(view, page);
}

IReadOnlyList<RectD> Lines(FileView view, int page, params string[] words)
{
    var text = view.File.Document.View.GetText(page);
    return [.. words.SelectMany(word => text.Find(word) is { Count: > 0 } found ? found : throw new InvalidOperationException("Not there: " + word)).SelectMany(hit => text.LinesOf(hit.Start, hit.Length))];
}

void MarkNames(FileView view) => view.File.AddMarks(0, Lines(view, 0, "Nora Lindqvist", "14 Harbour Street", "EA 4471", "Tomas Berg", "555 0142").Select(line => line.Grow(0.5)));

void Edit(FileView view, int page, Action<OddPdfs.Engine.Format.PdfFile.Edit, OddPdfs.Engine.Format.PdfRef, PageShape> change)
{
    var shape = view.File.Document.View.GetShape(page);
    Assert(view.File.Edit("Edit", (edit, pages) => change(edit, pages[page], shape), onlyNotes: true), "changed");
}

void Mark(FileView view, int page, NoteKind kind, params string[] words)
{
    var lines = Lines(view, page, words);
    var color = Ui.ToInk(kind == NoteKind.Highlight ? SettingsStore.Now.MarkColor : SettingsStore.Now.PenColor);
    Edit(view, page, (edit, on, shape) => Notes.Mark(edit, on, shape, kind, lines, color));
}

void Choose(FileView view, params int[] pages)
{
    var grid = (PageGrid)Private(view, "_organizer")!;
    grid.PictureWidth = 150;
    var selected = (HashSet<int>)Private(grid, "_selected")!;
    selected.Clear();
    selected.UnionWith(pages);
    typeof(PageGrid).GetMethod("ShowSelection", hidden)!.Invoke(grid, null);
}

// As while somebody holds a page: the grid shows where it would go.
void Hold(FileView view, int page, int to)
{
    view.Organize(true);
    Choose(view, page);
    Wait(300);
    var grid = (PageGrid)Private(view, "_organizer")!;
    void Set(string field, object? value) => typeof(PageGrid).GetField(field, hidden)!.SetValue(grid, value);
    Set("_isDragging", true);
    Set("_pointer", grid.OnScreen(to));
    Set("_dropAt", (int?)to);
    grid.KeyTarget.InvalidateVisual();
}

object? Private(object of, string field) => of.GetType().GetField(field, hidden)!.GetValue(of);

// The made-up signature of the website.
List<Point> SignaturePoints(double size, double left, double top)
{
    var numbers = File.ReadAllText(Path.Combine(files, "signature.txt")).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(n => double.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    return [.. numbers.Chunk(2).Select(p => new Point(left + p[0] * size, top + p[1] * size))];
}

static void Assert(bool isSo, string what)
{
    if (!isSo)
        throw new InvalidOperationException("Not " + what);
}
