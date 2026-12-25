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
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

internal sealed partial class FileView
{
    // Pages

    private int AfterSelection => Grid.Selected is { Count: > 0 } chosen ? chosen[^1] + 1 : File.PageCount;

    private void Turn(int degrees)
    {
        var chosen = Grid.Selected;
        if (chosen.Count == 0)
            return;
        Grid.SelectNext(chosen);
        File.Edit(degrees > 0 ? "Turn right" : "Turn left", (edit, pages) =>
        {
            foreach (int page in chosen)
                Pages.Rotate(edit, pages[page], degrees);
        }, Rights.Arrange);
    }

    /// <summary>Turns the page that is read.</summary>
    public void TurnCurrent(int degrees)
    {
        if (IsOrganizing)
        {
            Turn(degrees);
            return;
        }

        int page = Reader.CurrentPage;
        File.Edit(degrees > 0 ? "Turn right" : "Turn left", (edit, pages) => Pages.Rotate(edit, pages[page], degrees), Rights.Arrange);
    }

    private void DeletePages()
    {
        var chosen = Grid.Selected.ToHashSet();
        if (chosen.Count == 0)
            return;
        if (chosen.Count >= File.PageCount)
        {
            Question.Tell(Owner, "A file needs a page", T("These are all pages of the file. At least one has to stay."));
            return;
        }

        // Undo brings them back, so nothing is asked.
        int next = Math.Min(chosen.Min(), File.PageCount - chosen.Count - 1);
        Grid.SelectNext([next]);
        if (File.Edit(chosen.Count == 1 ? "Delete page" : "Delete pages", (edit, pages) => Pages.Set(edit, [.. pages.Where((_, index) => !chosen.Contains(index))]), Rights.Arrange))
            Say(Ui.Count(chosen.Count, "1 page deleted", "{0} pages deleted"));
    }

    private void DuplicatePages()
    {
        var chosen = Grid.Selected;
        if (chosen.Count == 0)
            return;
        Grid.SelectNext(Enumerable.Range(chosen[^1] + 1, chosen.Count));
        File.Edit("Duplicate", (edit, pages) =>
        {
            var all = pages.ToList();
            all.InsertRange(chosen[^1] + 1, chosen.Select(page => Pages.Duplicate(edit, pages[page])));
            Pages.Set(edit, all);
        }, Rights.Arrange);
    }

    private void MovePages(IReadOnlyList<int> chosen, int place)
    {
        var moving = chosen.ToHashSet();
        int before = Enumerable.Range(0, place).Count(page => !moving.Contains(page));
        Grid.SelectNext(Enumerable.Range(before, chosen.Count));
        File.Edit(chosen.Count == 1 ? "Move page" : "Move pages", (edit, pages) =>
        {
            var rest = pages.Where((_, index) => !moving.Contains(index)).ToList();
            rest.InsertRange(before, chosen.Select(page => pages[page]));
            Pages.Set(edit, rest);
        }, Rights.Arrange);
    }

    private void InsertBlank()
    {
        int place = AfterSelection;
        // As large as the page it comes after.
        var (width, height) = File.Document.AsItIs(view => view.GetSize(Math.Clamp(place - 1, 0, view.PageCount - 1)));
        Grid.SelectNext([place]);
        File.Edit("Blank page", (edit, pages) =>
        {
            var all = pages.ToList();
            all.Insert(place, Pages.AddBlank(edit, width, height));
            Pages.Set(edit, all);
        }, Rights.Arrange);
    }

    /// <summary>Adds the pages of other files, and pictures as pages.</summary>
    internal async Task InsertFilesAsync(string[]? files, int place)
    {
        files ??= FilePicking.Open(Owner, "Add files", many: true);
        if (files.Length == 0 || !File.MayStart(Rights.Arrange))
            return;
        var sources = await Busy(T("Adding pages..."), (progress, stop) => Sources.Open(files, progress, stop));
        if (sources is null)
            return;
        using (sources)
        {
            if (!sources.AskForPasswords(Owner) || sources.IsEmpty)
                return;
            int count = 0;
            bool isDone = File.Edit("Add pages", (edit, pages) =>
            {
                var all = pages.ToList();
                var added = sources.AddTo(edit);
                count = added.Count;
                Grid.SelectNext(Enumerable.Range(place, count));
                all.InsertRange(Math.Min(place, all.Count), added);
                Pages.Set(edit, all);
            }, Rights.Arrange);
            if (isDone)
                Say(Ui.Count(count, "1 page added", "{0} pages added") + (sources.HasLocked && File.Document.Lock is null ? ". " + T("The password of the added file does not come along.") : ""));
        }
    }

    /// <summary>Pages that were copied, until others are. They stay when their file is closed.</summary>
    private static (PdfDocument Pages, bool WasLocked)? _copied;

    /// <returns>A file with only these pages, or null when that is not possible.</returns>
    internal async Task<PdfDocument?> TakePagesAsync(IReadOnlyList<int> chosen)
    {
        if (chosen.Count == 0 || !File.May(Rights.Arrange))
            return null;
        try
        {
            return await Busy(T("Copying pages..."), (_, _) =>
            {
                var from = File.Document.Copy();
                return PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, from, chosen, staysOpen: true)));
            });
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or OutOfMemoryException)
        {
            AppDiagnostics.LogError("copy-pages", ex);
            Question.Tell(Owner, "That did not work", Ui.Explain(ex));
            return null;
        }
    }

    private async Task CopyPagesAsync()
    {
        var chosen = Grid.Selected;
        if (await TakePagesAsync(chosen) is not { } pages)
            return;
        _copied?.Pages.Dispose();
        _copied = (pages, File.Document.Lock is not null);
        Say(Ui.Count(chosen.Count, "1 page copied", "{0} pages copied"));
        Grid.KeyTarget.Focus();
    }

    private void PastePages(int? place = null)
    {
        if (_copied is { } copied)
            AddPages(copied.Pages, place ?? AfterSelection, copied.WasLocked);
    }

    private void AddPages(PdfDocument from, int place, bool wasLocked)
    {
        int count = from.View.PageCount;
        Grid.SelectNext(Enumerable.Range(place, count));
        if (File.Edit("Add pages", (edit, pages) =>
        {
            var all = pages.ToList();
            all.InsertRange(Math.Min(place, all.Count), Pages.Import(edit, from.File, Enumerable.Range(0, count)));
            Pages.Set(edit, all);
        }, Rights.Arrange))
            Say(Ui.Count(count, "1 page added", "{0} pages added") + (wasLocked && File.Document.Lock is null ? ". " + T("The password of the added file does not come along.") : ""));
    }

    /// <summary>Pages were dragged onto the tab of another file. They stay here too, and are at the end there.</summary>
    public async Task CopyPagesToAsync(IReadOnlyList<int> chosen, FileView other)
    {
        if (await TakePagesAsync(chosen) is not { } pages)
            return;
        using (pages)
            other.AddPages(pages, other.File.PageCount, File.Document.Lock is not null);
    }

    /// <summary>Pages that are dragged out of the pictures, and where they are now on the screen. At the end they are let go there.</summary>
    public event Func<IReadOnlyList<int>, System.Windows.Point, bool, bool>? PagesCarried;

    private void ExtractPages()
    {
        var chosen = Grid.Selected;
        if (chosen.Count == 0 || !File.May(Rights.Arrange))
            return;
        try
        {
            var from = File.Document.Copy();
            var made = PdfDocument.Create((edit, pages) => pages.AddRange(Pages.Import(edit, from, chosen, staysOpen: true)), lockedLike: File.Document);
            DocumentMade?.Invoke(made, Path.GetFileNameWithoutExtension(File.Title) + " " + PageRanges.Write(chosen) + ".pdf");
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException)
        {
            AppDiagnostics.LogError("extract", ex);
            Question.Tell(Owner, "That did not work", Ui.Explain(ex));
        }
    }

    private async Task CopyPageAsync(int page)
    {
        if (!File.May(Rights.Copy))
            return;
        try
        {
            var view = File.Document.View;
            var picture = await Task.Run(() => view.DrawPage(page, 150 / 72d));
            var image = BitmapSource.Create(picture.Width, picture.Height, 150, 150, PixelFormats.Bgr32, null, picture.Pixels, picture.Width * 4);
            image.Freeze();
            await Copying.SetPicture(image);
            Say(T("Copied"));
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("copy.page", ex.Message, ex);
        }
    }

    // Saving

    /// <returns>Whether it is saved now.</returns>
    public async Task<bool> SaveAsync(bool asNew = false)
    {
        var goOn = Reader.LeaveTypingOpen();
        try
        {
            return await SaveNowAsync(asNew);
        }
        finally
        {
            goOn();
        }
    }

    private async Task<bool> SaveNowAsync(bool asNew)
    {
        Reader.EndTyping();
        Reader.FinishStrokes();
        // Marking all places of a word takes a moment. Without waiting, it would be saved as if nothing was marked.
        await Panel.Marking;
        var document = File.Document;
        if (File.MarkCount > 0)
        {
            int answer = Question.Ask(Owner, "Some places are only marked", T("They are not blacked out yet. Everything under them would stay in the file.") + "\n\n" + T("Pages with a black-out become pictures, and their other words can still be searched."), "Cancel", "Save without black-out", "Black out and save");
            if (answer == 0 || answer == 2 && !await BlackOutAsync(ask: false))
                return false;
        }

        string? path = document.Path;
        bool overwrite = false;
        if (path is null || asNew)
        {
            path = FilePicking.Save(Owner, document.Path is { } now ? now : File.Name);
            if (path is null)
                return false;
            overwrite = true; // The window that asked for the name also asked about that.
        }

        while (true)
        {
            try
            {
                string to = path;
                bool replace = overwrite;
                bool isDone = await Busy(T("Saving..."), (_, _) => { document.Save(to, replace); return (object)true; }) is not null;
                if (isDone)
                    Say(T(document.KeepsOnlyOnePassword ? "Saved. From now on only the password that you typed opens it." : "Saved"));
                return isDone;
            }
            catch (FileChangedException)
            {
                int answer = Question.Ask(Owner, "The file was changed", T("Another program changed it since you opened it here."), "Cancel", "Replace it", "Save as new");
                if (answer == 0)
                    return false;
                if (answer == 1)
                    overwrite = true;
                else if (FilePicking.Save(Owner, SafeFile.FreeName(path)) is { } other)
                    (path, overwrite) = (other, true);
                else
                    return false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfFormatException or OutOfMemoryException)
            {
                AppDiagnostics.LogError("save", ex);
                if (Question.Ask(Owner, "It could not be saved", Ui.Explain(ex) + "\n\n" + T("Your file is as it was before."), "Cancel", "Save somewhere else") == 0 || FilePicking.Save(Owner, path) is not { } other)
                    return false;
                (path, overwrite) = (other, true);
            }
        }
    }

    // Black-out

    public async Task<bool> BlackOutAsync(bool ask = true)
    {
        int count = File.MarkCount;
        if (count == 0 || !File.MayStart(Rights.Change))
            return false;
        if (ask && Question.Ask(Owner, "Black out these places?",
                T("Text and pictures under them are taken out of the file, not just covered. Pages with a black-out become pictures, and their other words can still be searched. Hidden information about the file is removed too.")
                + "\n\n" + T("You can undo it until you save. Your original stays as it is if you save a copy."), "Cancel", "Black out") != 1)
            return false;
        File.StraightenView();
        var marks = File.CollectMarks();
        File.Prepare();
        IReadOnlyList<int>? left;
        try
        {
            string name = T("Black out");
            left = await Busy(T("Blacking out..."), (progress, _) => File.Document.BlackOut(name, marks, progress));
            if (left is null)
                return false;
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or OutOfMemoryException or InvalidOperationException or ArgumentException or ArithmeticException)
        {
            AppDiagnostics.LogError("black-out", ex);
            Question.Tell(Owner, "That did not work", Ui.Explain(ex));
            return false;
        }

        File.ClearMarks();
        Reader.Tool = Tool.Select;
        Say(Ui.Count(count, "1 place blacked out. Save to keep it.", "{0} places blacked out. Save to keep it."));
        if (left.Count > 0)
            Question.Tell(Owner, "Some of this text is still in the file", left.Count == 1 ? Ui.T("It, or a part of it, is also on page {0}, where you did not mark it.", left[0] + 1) : Ui.T("It, or a part of it, is also on these pages, where you did not mark it: {0}.", PageRanges.Write(left)));
        return true;
    }

    public void Flatten()
    {
        if (Question.Ask(Owner, "Make notes and forms part of the pages?", T("Then nobody can move, change or remove them, and every program shows them the same way."), "Cancel", "Make them fixed") != 1)
            return;
        if (File.Edit("Fix notes and forms", (edit, pages) =>
        {
            foreach (var page in pages)
                Notes.Flatten(edit, page);
        }))
            Say(T(File.Document.HasNotes ? "Done. Notes with text to open and attached files stay as they are." : "Notes and forms are part of the pages now."));
    }

    // Something that takes a while

    private Border? _busy;

    public bool IsBusy => _busy is not null;

    /// <summary>Does it in the background, with a cover over the pages that says how far it is.</summary>
    /// <returns>Null when it was cancelled.</returns>
    public async Task<TResult?> Busy<TResult>(string what, Func<IProgress<double>, CancellationToken, TResult> work, bool canStop = false) where TResult : class
    {
        using var stop = new CancellationTokenSource();
        var bar = new System.Windows.Controls.ProgressBar { Width = 260, Margin = new Thickness(0, 12, 0, 0), Maximum = 1, IsIndeterminate = true };
        var text = Ui.Text(what);
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
        var parts = new StackPanel { Children = { text, bar } };
        if (canStop)
        {
            var cancel = WindowParts.Answer("Cancel", stop.Cancel);
            cancel.Margin = new Thickness(0, 16, 0, 0);
            cancel.HorizontalAlignment = HorizontalAlignment.Right;
            parts.Children.Add(cancel);
        }

        var card = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(24, 20, 24, 20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = parts };
        card.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorQuarternaryBrush");
        var cover = new Border { Background = Theme.Brush(Color.FromArgb(70, 0, 0, 0)), Child = card, Visibility = Visibility.Hidden };
        _busy = cover;
        Children.Add(cover);
        _content.IsEnabled = false;
        if (_organizerSide is not null)
            _organizerSide.IsEnabled = false;
        StateChanged?.Invoke();
        // What is done in a moment needs no cover, which would only flash.
        var show = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        show.Tick += (_, _) => { show.Stop(); cover.Visibility = Visibility.Visible; };
        show.Start();
        var progress = new Progress<double>(done =>
        {
            bar.IsIndeterminate = false;
            bar.Value = Math.Clamp(done, 0, 1);
        });
        try
        {
            return await Task.Run(() => work(progress, stop.Token));
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            show.Stop();
            Children.Remove(cover);
            _busy = null;
            _content.IsEnabled = true;
            if (_organizerSide is not null)
                _organizerSide.IsEnabled = true;
            StateChanged?.Invoke();
        }
    }
}

/// <summary>The windows of the system for choosing files.</summary>
internal static class FilePicking
{
    /// <summary>For tests, which choose by themselves.</summary>
    internal static Func<string, string?, string[]>? ChooseInstead { get; set; }

    /// <summary>Whether a window of the system is open and somebody chooses in it.</summary>
    public static bool IsOpen { get; private set; }

    /// <summary>Shows a window of the system, and knows of it as long as it is there.</summary>
    public static T While<T>(Func<T> shows)
    {
        IsOpen = true;
        try
        {
            return shows();
        }
        finally
        {
            IsOpen = false;
        }
    }

    public static string[] Open(Window? owner, string title, bool many, bool pictures = true, bool documents = true)
    {
        if (ChooseInstead is not null)
            return ChooseInstead(title, null);
        var kinds = new List<string>();
        if (pictures && documents)
            kinds.Add($"{Ui.T("PDFs and pictures")}|*.pdf;{Dropping.PictureFilter}");
        if (documents)
            kinds.Add($"{Ui.T("PDF files")}|*.pdf");
        if (pictures)
            kinds.Add($"{Ui.T("Pictures")}|{Dropping.PictureFilter}");
        kinds.Add($"{Ui.T("All files")}|*.*");
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = Ui.T(title), Multiselect = many, Filter = string.Join('|', kinds) };
        return While(() => dialog.ShowDialog(owner)) == true ? dialog.FileNames : [];
    }

    public static string? Save(Window? owner, string name, string ending = ".pdf")
    {
        if (ChooseInstead is not null)
            return ChooseInstead("Save", name).FirstOrDefault();
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Ui.T("Save as"), FileName = Path.GetFileName(name), DefaultExt = ending, AddExtension = true, OverwritePrompt = true,
            Filter = ending == ".pdf" ? $"{Ui.T("PDF files")}|*.pdf" : $"*{ending}|*{ending}",
        };
        if (Path.GetDirectoryName(name) is { Length: > 0 } folder && Directory.Exists(folder))
            dialog.InitialDirectory = folder;
        return While(() => dialog.ShowDialog(owner)) == true ? dialog.FileName : null;
    }

    public static string? Folder(Window? owner, string title, string? start = null)
    {
        if (ChooseInstead is not null)
            return ChooseInstead(title, start).FirstOrDefault();
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Ui.T(title) };
        if (start is not null && Directory.Exists(start))
            dialog.InitialDirectory = start;
        return While(() => dialog.ShowDialog(owner)) == true ? dialog.FolderName : null;
    }
}

/// <summary>Files whose pages go into another one: PDFs and pictures, in the order they were chosen.</summary>
internal sealed class Sources : IDisposable
{
    private sealed class Source(string path)
    {
        public string Path { get; } = path;
        public PdfDocument? Document { get; set; }
        public byte[]? Picture { get; set; }
        public bool NeedsPassword { get; set; }
        public Exception? Problem { get; set; }
    }

    private readonly List<Source> _files = [];

    public bool IsEmpty => _files.All(file => file.Document is null && file.Picture is null);

    /// <summary>Another program changed one of them while it was read.</summary>
    public bool IsOvertaken => _files.Any(file => file.Document?.IsOvertaken() == true);

    public static Sources Open(IReadOnlyList<string> paths, IProgress<double>? progress, CancellationToken stop, (string Name, PdfDocument Document)? open = null)
    {
        var all = new Sources();
        for (int i = 0; i < paths.Count; i++)
        {
            stop.ThrowIfCancellationRequested();
            var source = new Source(paths[i]);
            all._files.Add(source);
            try
            {
                if (paths[i] == open?.Name)
                    source.Document = open.Value.Document;
                else if (Dropping.IsPicture(paths[i]))
                    source.Picture = File.ReadAllBytes(paths[i]);
                else
                    _ = (source.Document = PdfDocument.Open(paths[i])).File;
            }
            catch (PasswordNeededException)
            {
                source.NeedsPassword = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfFormatException)
            {
                source.Document?.Dispose();
                source.Document = null;
                source.Problem = ex;
            }

            progress?.Report((i + 1d) / paths.Count);
        }

        return all;
    }

    /// <returns>False when someone does not want to go on.</returns>
    public bool AskForPasswords(Window? owner)
    {
        foreach (var file in _files.Where(file => file.NeedsPassword))
        {
            PasswordDialog.Ask(owner, Ui.T("{0} has a password.", Path.GetFileName(file.Path)), password =>
            {
                try
                {
                    file.Document = PdfDocument.Open(file.Path, password);
                    return true;
                }
                catch (PasswordNeededException)
                {
                    return false;
                }
            });
            if (file.Document is null)
                file.Problem = new PasswordNeededException();
        }

        foreach (var locked in _files.Where(file => file.Document is { } document && !document.Rights.HasFlag(Rights.Arrange)).ToList())
        {
            if (PasswordDialog.Ask(owner, Ui.T("Whoever made {0} does not allow taking its pages. With the password for changing it you can.", Path.GetFileName(locked.Path)), locked.Document!.Unlock))
                continue;
            locked.Document!.Dispose();
            locked.Document = null;
            locked.Problem = new PasswordNeededException();
        }

        var wrong = _files.Where(file => file.Problem is not null).ToList();
        if (wrong.Count == 0)
            return true;
        string list = string.Join("\n", wrong.Take(8).Select(file => Path.GetFileName(file.Path) + ": " + Ui.Explain(file.Problem!)));
        if (wrong.Count == _files.Count)
        {
            Question.Tell(owner, "These files can't be used", list);
            return false;
        }

        return Question.Ask(owner, "Some files can't be used", list, "Cancel", "Go on without them") == 1;
    }

    /// <param name="staysOpen">These files are open for as long as the new one is made, so nothing is copied into memory.</param>
    /// <param name="named">Each file becomes a chapter. Those that they have come along in any case.</param>
    public List<PdfRef> AddTo(PdfFile.Edit edit, bool staysOpen = false, bool named = false)
    {
        var pages = new List<PdfRef>();
        foreach (var file in _files)
        {
            int before = pages.Count, chapters = named ? Chapters.Count(edit) : 0;
            AddPages(file);
            if (named && pages.Count > before)
                Chapters.Surround(edit, chapters, Path.GetFileNameWithoutExtension(file.Path), pages[before]);
        }

        return pages;

        void AddPages(Source file)
        {
            if (file.Document is { } document)
                pages.AddRange(Pages.Import(edit, staysOpen ? document.File : document.Copy(), Enumerable.Range(0, document.View.PageCount), staysOpen));
            else if (file.Picture is { } picture && Pictures.AddPage(edit, picture) is { } page)
                pages.Add(page);
        }
    }

    /// <summary>For the name of what is made of them.</summary>
    public string FirstName => Path.GetFileNameWithoutExtension(_files[0].Path);
    public int Count => _files.Count;

    /// <summary>Whether one of them has a password, which the pages do not take along.</summary>
    public bool HasLocked => _files.Any(file => file.Document?.Lock is not null);

    public void Dispose()
    {
        foreach (var file in _files)
            file.Document?.Dispose();
    }
}
