using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Export;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;
using OddSnap.Helpers;
using OddSnap.Services;
using OddSnap.UI;

namespace OddPdfs.UI;

/// <summary>What the tools for changing pages do once someone has chosen where.</summary>
internal sealed partial class FileView
{
    private ReadingBar _reading = null!;
    private ShowWindow? _show;

    private void HookEditing()
    {
        _reading = new ReadingBar(this);
        _middle.Children.Insert(0, _reading.Docked(Dock.Bottom));
        Panel.ReplaceAllWanted += (find, with, whole, exact) => _ = ReplaceAllAsync(find, with, whole, exact);
        Reader.LinkWanted += ChangeLink;
        Panel.NoteMenuWanted += note =>
        {
            var menu = new ContextMenu { PlacementTarget = Panel };
            AddNoteEntries(menu, note, new PointD(note.Area.Left, note.Area.Top));
            LocalizationService.ApplyTo(menu);
            menu.IsOpen = true;
        };
        Panel.ChaptersWanted += () => _ = FindChaptersAsync();
        Panel.AllNotesUnwanted += () => _ = DeleteAllNotesAsync();
        Reader.SnapWanted += (page, area) => _ = SnapAsync(page, area);
    }

    /// <summary>For the tools of the menus, which work on the pages and not on the small pictures of them.</summary>
    public void Use(Tool tool)
    {
        if (IsOrganizing)
            Organize(false);
        Reader.Tool = tool;
        Reader.KeyTarget.Focus();
    }

    // Text

    public async Task ReplaceAllAsync(string find, string with, bool whole, bool exact)
    {
        if (find.Length == 0 || !File.MayStart(Rights.Change))
            return;
        Reader.EndTyping();
        File.Prepare();
        try
        {
            string name = T("Replace all");
            int pages = File.PageCount;
            var result = await Busy(T("Changing the text..."), (progress, stop) => (object)File.Document.ReplaceText(name, find, with, Enumerable.Range(0, pages), whole, exact, progress, stop), canStop: true);
            if (result is not (int count, IReadOnlyList<(int Page, TextProblem Problem)> left, IReadOnlyList<int> tooLong))
                return;
            string changed = Ui.Count(count, "1 place changed", "{0} places changed");
            if (count > 0)
                Say(changed);
            // The window that tells about the others comes over the message.
            string first = count > 0 ? changed + ".\n\n" : "";
            if (left.Count > 0)
                Question.Tell(Owner, count > 0 ? "Some places stay as they were" : "The text stays as it was", first + string.Join("\n\n", left.GroupBy(one => one.Problem).Select(why =>
                    OpenFile.Explain(why.Key, "") + " " + Ui.T("Pages: {0}", PageRanges.Write([.. why.Select(one => one.Page).Distinct().Order()])))));
            else if (tooLong.Count > 0)
                Question.Tell(Owner, "Some lines are too long now", first + T("The new text is longer than the room it has. The other lines stay where they are.") + " " + Ui.T("Pages: {0}", PageRanges.Write([.. tooLong])));
            else if (count == 0)
                Say(T("Nothing found"));
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or OutOfMemoryException or InvalidOperationException or ArgumentException or ArithmeticException)
        {
            AppDiagnostics.LogError("replace-all", ex);
            Question.Tell(Owner, "That did not work", Ui.Explain(ex));
        }
    }

    /// <summary>Several pages on each sheet, as a new file in a tab of its own.</summary>
    public async Task MakeSheetsAsync(SheetOptions options, string name)
    {
        File.StraightenView();
        try
        {
            if (await Busy(T("Putting the pages on sheets..."), (progress, stop) => Sheets.Make(File.Document, options, progress, stop), canStop: true) is { } made)
                DocumentMade?.Invoke(made, name);
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or OutOfMemoryException or InvalidOperationException or ArgumentException)
        {
            AppDiagnostics.LogError("sheets", ex);
            Question.Tell(Owner, "That did not work", Ui.Explain(ex));
        }
    }

    public async Task ExportAsync(ExportKind kind, IReadOnlyList<int> pages, string path, ExportOptions options)
    {
        File.StraightenView();
        Reader.EndTyping();
        // The window for saving has asked about the file itself. Tables and pictures can become more files.
        options = options with { MayReplace = file => file == path || Dispatcher.Invoke(() => Question.Ask(Owner, "Replace this file?", Ui.T("{0} is there already.", Path.GetFileName(file)), "Cancel", "Replace") == 1) };
        try
        {
            if (await Busy(T("Exporting..."), (progress, stop) => ExportJob.Write(File.Document, kind, pages, path, options, progress, stop), canStop: true) is not { } result)
                return;
            string scans = result.PicturePages.Count == 0 ? "" : T("Some pages are only pictures, so their words can't be used. Make scanned pages searchable first.") + " " + Ui.T("Pages: {0}", PageRanges.Write([.. result.PicturePages]));
            if (result.Files.Count == 0)
            {
                Question.Tell(Owner, "Nothing was saved", kind == ExportKind.Tables && scans.Length == 0 ? T("There are no tables on these pages.") : scans.Length > 0 ? scans : T("There are no words on these pages."));
                return;
            }

            Say(Ui.Count(result.Files.Count, "1 file saved", "{0} files saved"));
            if (scans.Length > 0)
                Question.Tell(Owner, "Saved, but not every page has words", scans);
            FileActions.ShowInFolder(result.Files[0]);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfFormatException or OutOfMemoryException or InvalidOperationException or ArgumentException)
        {
            AppDiagnostics.LogError("export", ex);
            Question.Tell(Owner, "That did not work", Ui.Explain(ex));
        }
    }

    /// <summary>Turns the scanned pages that lie a little crooked.</summary>
    public async Task StraightenScansAsync()
    {
        if (!File.MayStart(Rights.Change))
            return;
        var view = File.Document.View;
        try
        {
            if (await Busy(T("Looking at the pages..."), (progress, stop) =>
            {
                var tilts = new Dictionary<int, double>();
                for (int page = 0; page < view.PageCount; page++)
                {
                    stop.ThrowIfCancellationRequested();
                    if (Scans.TiltOf(view, page) is { } tilt)
                        tilts[page] = tilt;
                    progress.Report((page + 1) / (double)view.PageCount);
                }

                return tilts;
            }, canStop: true) is not { } found)
                return;
            if (found.Count == 0)
            {
                Say(T("No scanned page lies crooked."));
                return;
            }

            var shapes = found.Keys.ToDictionary(page => page, view.GetShape);
            if (File.Edit("Straighten scanned pages", (edit, pages) =>
            {
                foreach (var (page, tilt) in found)
                    Scans.Straighten(edit, pages[page], shapes[page], tilt);
            }))
                Say(Ui.Count(found.Count, "1 page is straight now", "{0} pages are straight now"));
        }
        catch (Exception ex) when (ex is IOException or PdfFormatException or OutOfMemoryException or ObjectDisposedException)
        {
            AppDiagnostics.LogError("straighten", ex);
            Question.Tell(Owner, "That did not work", Ui.Explain(ex));
        }
    }

    // Pictures of the page

    /// <param name="note">One that was put on the page, and otherwise the chosen one that is a part of it.</param>
    public void ReplacePicture(Note? note = null)
    {
        if (!File.MayStart(note is null ? Rights.Change : Rights.Annotate, onlyNotes: note is not null) || FilePicking.Open(Owner, "Replace picture", many: false, documents: false).FirstOrDefault() is not { } path)
            return;
        if (Signing.ReadPicture(Owner, path) is { } picture)
            Reader.ReplacePicture(picture.Data, note);
    }

    /// <summary>Saves the chosen picture of the page.</summary>
    public void SavePicture()
    {
        if (Reader.Chosen is { What: PagePicture picture } piece)
            SavePicture(piece.Page, picture);
    }

    /// <summary>Saves a picture as it is in the file.</summary>
    public void SavePicture(int page, PagePicture picture)
    {
        if (!File.May(Rights.Copy))
            return;
        try
        {
            var (data, isPhoto) = File.Document.AsItIs(view => PagePictures.Save(File.Document.File, view, page, picture));
            string ending = isPhoto ? ".jpg" : ".png";
            if (FilePicking.Save(Owner, Path.GetFileNameWithoutExtension(File.Title) + " " + T("Picture") + ending, ending) is not { } to)
                return;
            SafeFile.Write(to, stream => stream.Write(data), replace: true);
            Say(T("Saved"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PdfFormatException or OutOfMemoryException)
        {
            Question.Tell(Owner, "That did not work", Ui.Explain(ex));
        }
    }

    private async Task SnapAsync(int page, RectD area)
    {
        if (!File.May(Rights.Copy))
            return;
        try
        {
            const int dpi = 200;
            var view = File.Document.View;
            var picture = await Task.Run(() => view.DrawPart(page, area, dpi / 72d));
            var image = BitmapSource.Create(picture.Width, picture.Height, dpi, dpi, PixelFormats.Bgr32, null, picture.Pixels, picture.Width * 4);
            image.Freeze();
            await Copying.SetPicture(image);
            Say(T("Copied as a picture"));
            Reader.Tool = Tool.Select;
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("copy.part", ex.Message, ex);
        }
    }

    // Links

    internal async Task FindChaptersAsync()
    {
        if (!File.MayStart(Rights.Change))
            return;
        var document = File.Document;
        try
        {
            if (await Busy(T("Looking for headings..."), (progress, stop) => Headings.Find(document.View, progress, stop), canStop: true) is not { } found)
                return;
            if (found.Count == 0)
                Say(T("No headings were found. They are larger or bolder than the other text."));
            else if (File.Edit("Make chapters from the headings", (edit, pages) => Chapters.AddAll(edit, found, pages, document.View.GetShape)))
                Say(Ui.Count(found.Count, "1 chapter added", "{0} chapters added"));
        }
        catch (Exception ex) when (ex is IOException or PdfFormatException or OutOfMemoryException or InvalidOperationException or ArgumentException)
        {
            AppDiagnostics.LogError("chapters", ex);
            Question.Tell(Owner, "That did not work", Ui.Explain(ex));
        }
    }

    /// <summary>For a copy without any remarks, such as the one that is handed in.</summary>
    internal async Task DeleteAllNotesAsync()
    {
        if (!File.MayStart(Rights.Annotate, onlyNotes: true))
            return;
        var document = File.Document;
        List<Note> all;
        try
        {
            all = await Task.Run(() => Enumerable.Range(0, document.View.PageCount).SelectMany(document.GetNotes).ToList());
        }
        catch (Exception ex) when (ex is PdfFormatException or ObjectDisposedException)
        {
            AppDiagnostics.LogWarning("notes.all", ex.Message);
            return;
        }

        // Somebody who signed and wrote on the pages wants to keep that, and only the remarks should go.
        var remarks = all.Where(note => note.Kind is not (NoteKind.Text or NoteKind.Picture)).ToList();
        int added = all.Count - remarks.Count;
        if (all.Count == 0)
            return;
        string about = string.Join("\n", new[]
        {
            remarks.Count > 0 ? Ui.Count(remarks.Count, "There is 1 note or mark.", "There are {0} notes and marks.") : "",
            added > 0 ? Ui.Count(added, "There is 1 text, signature, or picture that was added.", "There are {0} texts, signatures, and pictures that were added.") : "",
        }.Where(line => line.Length > 0));
        int answer = remarks.Count > 0 && added > 0 ? Question.Ask(Owner, "Delete all notes?", about, "Cancel", "Delete everything", "Only notes and marks") : Question.Ask(Owner, "Delete all notes?", about, "Cancel", "Delete");
        if (answer <= 0 || document != File.Document)
            return;
        var gone = remarks.Count > 0 && added > 0 && answer == 2 ? remarks : all;
        if (File.Edit("Delete all notes", (edit, pages) =>
            {
                foreach (var note in gone)
                    Notes.Delete(edit, pages[note.Page], note.Reference);
            }, Rights.Annotate, onlyNotes: true))
            Say(Ui.Count(gone.Count, "1 note deleted", "{0} notes deleted"));
    }

    private void ChangeLink(int page, IReadOnlyList<RectD> areas, PageLink? link)
    {
        if (!File.MayStart(Rights.Change) || LinkDialog.Ask(Owner, link, File.PageCount, page) is not { } wanted)
            return;
        var view = File.Document.View;
        var shape = view.GetShape(page);
        if (wanted.IsRemoved)
        {
            RemoveLink(page, areas[0]);
            return;
        }

        if (wanted.Address is { } address)
            File.Edit("Link", (edit, pages) =>
            {
                foreach (var area in areas)
                    Links.Add(edit, pages[page], shape, area, address);
            });
        else if (wanted.Page is { } target)
            File.Edit("Link", (edit, pages) =>
            {
                foreach (var area in areas)
                    Links.Add(edit, pages[page], shape, area, pages[target], view.GetShape(target));
            });
    }

    private void RemoveLink(int page, RectD area)
    {
        var shape = File.Document.View.GetShape(page);
        bool isGone = false;
        // PDFium also finds addresses that are only written there.
        if (File.Edit("Remove link", (edit, pages) => isGone = Links.Remove(edit, pages[page], shape, area)) && !isGone)
            Say(T("This is an address in the text. It works as a link because of how it is written."));
    }

    // Cropping

    public bool IsCropped
    {
        get
        {
            try
            {
                return Engine.Editing.Crop.IsSet(File.Document.File, File.Document.PageList[Reader.CurrentPage]);
            }
            catch (PdfFormatException)
            {
                return false;
            }
        }
    }

    public void Crop(bool all)
    {
        if (Reader.CropArea is not { } crop)
            return;
        var view = File.Document.View;
        var sizes = File.Document.Sizes;
        var (width, height) = sizes[crop.Page];
        if (File.Edit("Crop", (edit, pages) =>
        {
            foreach (int page in all ? Enumerable.Range(0, pages.Count) : [crop.Page])
            {
                // On a page with another size it is the same part of it.
                double x = sizes[page].Width / width, y = sizes[page].Height / height;
                Engine.Editing.Crop.Set(edit, pages[page], view.GetShape(page), new RectD(crop.Area.Left * x, crop.Area.Top * y, crop.Area.Right * x, crop.Area.Bottom * y));
            }
        }))
            Reader.Tool = Tool.Select;
    }

    public async Task CropWhiteAsync()
    {
        int only = Reader.CurrentPage;
        int answer = File.PageCount == 1 ? 2 : Question.Ask(Owner, "Cut off white edges", T("Everything that is on the pages stays visible, with a little room around it."), "Cancel", "This page", "All pages");
        if (answer == 0 || !File.MayStart(Rights.Change))
            return;
        bool all = answer == 2;
        var view = File.Document.View;
        int count = File.PageCount;
        var areas = await Busy(T("Looking for the edges..."), (progress, stop) =>
        {
            var found = new Dictionary<int, RectD>();
            foreach (int page in all ? Enumerable.Range(0, count) : [only])
            {
                stop.ThrowIfCancellationRequested();
                if (Engine.Editing.Crop.Find(view, page) is { } area)
                    found[page] = area;
                progress.Report((page + 1d) / count);
            }

            return found;
        }, canStop: true);
        if (areas is not { Count: > 0 })
            return;
        var shapes = areas.Keys.ToDictionary(page => page, view.GetShape);
        if (File.Edit("Crop", (edit, pages) =>
        {
            foreach (var (page, area) in areas)
                Engine.Editing.Crop.Set(edit, pages[page], shapes[page], area);
        }))
            Reader.Tool = Tool.Select;
    }

    public void Uncrop() => File.Edit("Show whole pages again", (edit, pages) =>
    {
        foreach (var page in pages)
            if (Engine.Editing.Crop.IsSet(edit.File, page))
                Engine.Editing.Crop.Clear(edit, page);
    });

    // Chapters

    public void AddChapter() => Panel.AddChapter();

    // Showing and reading

    public void ShowFullScreen()
    {
        if (_show is not null)
        {
            _show.Close();
            return;
        }

        if (IsOrganizing)
            Organize(false);
        _reading.Stop();
        _show = ShowWindow.Open(this);
        _show.Closed += (_, _) => _show = null;
    }

    internal ShowWindow? Show => _show;

    public void ReadAloud()
    {
        if (IsOrganizing)
            Organize(false);
        _ = _reading.StartAsync();
    }

    internal bool IsReading => _reading.IsOpen;
    public void StopReading() => _reading.Stop();

    public void TurnView(int degrees)
    {
        Reader.EndTyping();
        Reader.FinishStrokes();
        File.TurnView(degrees);
    }
}
