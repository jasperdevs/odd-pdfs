using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine;

/// <summary>Somebody else changed the file since it was opened here.</summary>
public sealed class FileChangedException() : IOException("Another program changed the file since it was opened here.");

/// <summary>PDFium counts the bytes of a file with a number that ends at 4 GB on Windows.</summary>
public sealed class FileTooLargeException() : IOException("On Windows, files can have up to 4 GB.");

/// <summary>What a digital signature says may still be done with the file.</summary>
public enum SignedFor { Nothing = 1, FillingIn = 2, FillingInAndNotes = 3 }

/// <param name="Open">Needed to open the file. Empty when it only says what may not be done with it.</param>
/// <param name="Owner">Needed for everything else, or null when it is the same.</param>
public sealed record PasswordLock(string Open, string? Owner, int Permissions = -4);

/// <summary>
/// A PDF that is open: how it looks, and everything that can be done with it. The file itself stays as it is until it is saved.
/// </summary>
public sealed class PdfDocument : IDisposable
{
    private sealed record Moment(string Name, PdfFile.State State, PasswordLock? Lock, bool OnlyNotes, bool IsFinal);

    /// <summary>What is larger is not kept in memory.</summary>
    internal static long Large { get; set; } = 200_000_000;

    private readonly System.Threading.Lock _gate = new();
    private IByteSource _source;
    private PdfFile? _file;
    private readonly List<Moment> _moments = [];
    private int _now, _saved;
    private (long Length, DateTime Written)? _onDisk;
    private bool _isRepaired, _isTooBroken, _isHeld;
    private string? _password;

    /// <summary>The lock that the file came with, which keeps all its passwords, also those that nobody typed here.</summary>
    private (PasswordLock For, Encryption With, string? Password)? _own;

    /// <summary>Where it is, or null when it was never saved.</summary>
    public string? Path { get; private set; }
    public PdfView View { get; private set; }

    /// <summary>What may be done with it. A password for everything gives all of them.</summary>
    public Rights Rights { get; private set; }

    /// <summary>How many digital signatures it has. Every change but notes and filling in makes them worthless.</summary>
    public int SignatureCount { get; private set; }

    /// <summary>The way it will be locked when it is saved, or null.</summary>
    public PasswordLock? Lock { get; private set; }

    /// <summary>After every change, on the thread that made it. The old <see cref="View"/> is closed.</summary>
    public event Action? Changed;

    /// <summary>The file was written anew, and its pages have other numbers now. With the old ones, from the first page to the last. <see cref="Changed"/> comes after it.</summary>
    public event Action<IReadOnlyList<PdfRef>>? Renumbered;

    private PdfDocument(IByteSource source, string? path, PdfView view)
    {
        (_source, Path, View) = (source, path, view);
        Rights = view.Rights;
        SignatureCount = view.SignatureCount;
    }

    /// <exception cref="PasswordNeededException" />
    /// <exception cref="PdfFormatException" />
    /// <exception cref="IOException" />
    public static PdfDocument Open(string path, string? password = null)
    {
        path = System.IO.Path.GetFullPath(path);
        var info = new FileInfo(path);
        var source = new FileSource(path);
        try
        {
            var document = Open(source, path, password);
            document._onDisk = (info.Length, info.LastWriteTimeUtc);
            return document;
        }
        catch
        {
            source.Dispose();
            throw;
        }
    }

    public static PdfDocument Open(IByteSource source, string? path = null, string? password = null)
    {
        PdfView view;
        bool isRescued = false;
        int gone = 0;
        try
        {
            view = new PdfView(source, password);
        }
        catch (PdfFormatException)
        {
            if (Rescue.Repair(source, out gone) is not { } rescued)
                throw;
            view = new PdfView(rescued);
            source.Dispose();
            (source, isRescued) = (rescued, true);
        }

        var document = new PdfDocument(source, path, view) { _isRepaired = isRescued, IsIncomplete = isRescued, LostPages = gone, _password = isRescued ? null : password };
        if (view.IsLocked)
            document.Lock = new PasswordLock(password ?? "", null, view.Rights == Rights.All ? -4 : ToBits(view.Rights));
        return document;
    }

    /// <summary>A new file made of pictures and other PDFs, for writing it where it belongs. What it is made of stays open until then.</summary>
    public static (PdfFile File, int Pages) Compose(Action<PdfFile.Edit, List<PdfRef>> fill)
    {
        var file = PdfFile.Create();
        var edit = file.Begin();
        var pages = new List<PdfRef>();
        fill(edit, pages);
        if (pages.Count == 0)
            throw new PdfFormatException("The file has no pages.");
        Pages.Set(edit, pages);
        edit.Commit();
        return (file, pages.Count);
    }

    /// <summary>A new file made of pictures and other PDFs, in this order.</summary>
    /// <param name="lockedLike">Its pages come from this one, so it gets the same passwords, title, and author.</param>
    public static PdfDocument Create(Action<PdfFile.Edit, List<PdfRef>> fill, PdfDocument? lockedLike = null)
    {
        var file = Compose((edit, pages) =>
        {
            fill(edit, pages);
            var about = ((string[])["Title", "Author", "Subject", "Keywords"]).Select(key => (Key: key, Text: lockedLike?.View.GetAbout(key) ?? "")).Where(one => one.Text.Length > 0).ToDictionary(one => one.Key, one => one.Text);
            if (about.Count > 0)
                AboutFile.Set(edit, about);
        }).File;
        long size = file.Current.Changes.Sum(change => change.Value is PdfStream stream ? stream.Length : 0);
        PdfView.Need(size);
        var document = Open(size > Large ? TemporaryFile.Write(output => PdfWriter.WriteAll(file, output)) : new MemorySource(PdfWriter.ToBytes(file)));
        document._saved = -1;
        if (lockedLike?.IsOvertaken() == true)
        {
            document.Dispose();
            throw new FileChangedException();
        }

        if (lockedLike?.Lock is { } same)
        {
            _ = lockedLike.File;
            document.Lock = same;
            document._own = (same, lockedLike.MakeLock()!, lockedLike._own is { } own && ReferenceEquals(own.For, same) ? own.Password : same.Owner ?? same.Open);
        }

        return document;
    }

    private static int ToBits(Rights rights)
    {
        int bits = -4 & ~(1 << 2 | 1 << 3 | 1 << 4 | 1 << 5 | 1 << 8 | 1 << 10 | 1 << 11);
        void If(Rights right, params int[] places) => bits |= rights.HasFlag(right) ? places.Sum(place => 1 << place - 1) : 0;
        If(Rights.Print, 3, 12);
        If(Rights.Change, 4);
        If(Rights.Copy, 5);
        If(Rights.Annotate, 6);
        If(Rights.FillForms, 9);
        If(Rights.Arrange, 11);
        return bits;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            View.Dispose();
            _source.Dispose();
        }
    }

    // What is in it

    /// <summary>What it consists of. The first time this takes a moment, for a large file.</summary>
    public PdfFile File
    {
        get
        {
            lock (_gate)
            {
                if (_file is not null)
                    return _file;
                if (_isTooBroken)
                    throw new PdfFormatException("The file is too broken to change.");
                PdfFile file;
                List<PdfRef> pages;
                try
                {
                    file = PdfFile.Load(_source, _password);
                    pages = Pages.List(file);
                    if (pages.Count != View.PageCount)
                        throw new PdfFormatException("The pages are not in order.");
                }
                catch (PdfFormatException)
                {
                    // Broken in a way that PDFium can live with.
                    IByteSource? clean = null;
                    PdfView? view = null;
                    try
                    {
                        clean = Clean(View, _source.Length);
                        file = PdfFile.Load(clean);
                        view = new PdfView(clean, null, file) { Turn = _turn };
                        pages = Pages.List(file);
                        if (pages.Count != view.PageCount)
                            throw new PdfFormatException("The file is too broken to change.");
                    }
                    catch
                    {
                        view?.Dispose();
                        clean?.Dispose();
                        _isTooBroken = true;
                        throw;
                    }

                    View.Dispose();
                    _source.Dispose();
                    (_source, View, _isRepaired, _password) = (clean, view, true, null);
                }

                Take(file, pages);
                return file;
            }
        }
    }

    private static IByteSource Clean(PdfView view, long length)
    {
        if (length < Large)
        {
            using var output = new MemoryStream();
            view.WriteClean(output);
            return new MemorySource(output.ToArray());
        }

        return TemporaryFile.Write(view.WriteClean);
    }

    private (PdfFile File, PdfFile.State State, IReadOnlyList<PdfRef> Pages)? _pages;

    public IReadOnlyList<PdfRef> PageList
    {
        get
        {
            lock (_gate)
            {
                var file = File;
                if (_pages is { } known && ReferenceEquals(known.File, file) && ReferenceEquals(known.State, file.Current))
                    return known.Pages;
                IReadOnlyList<PdfRef> pages = Pages.List(file);
                // The same list stays the same object, so that others see at once that nothing moved.
                if (_pages is { } before && before.Pages.SequenceEqual(pages))
                    pages = before.Pages;
                _pages = (file, file.Current, pages);
                return pages;
            }
        }
    }

    private (PdfFile.State? State, IReadOnlyList<PdfRef>? Pages, (double Width, double Height)[] Sizes)? _sizes;

    /// <summary>The size of every page as it is shown. After a change only those are asked for again that can be others now.</summary>
    public (double Width, double Height)[] Sizes
    {
        get
        {
            lock (_gate)
            {
                var state = _file?.Current;
                if (_sizes is { } same && ReferenceEquals(same.State, state) && same.Sizes.Length == View.PageCount)
                    return same.Sizes;
                var pages = _file is null ? null : PageList;
                // Before the first change nobody needed the list, and it was the one the file came with.
                if (_sizes is { } before && _file is not null && before.Sizes.Length == View.PageCount && (before.Pages is null ? !_isRepaired && _first.SequenceEqual(pages!) : ReferenceEquals(before.Pages, pages))
                    && Touched(before.State ?? _file.Original, state!) is { } touched)
                {
                    var sizes = ((double, double)[])before.Sizes.Clone();
                    for (int page = 0; page < pages!.Count; page++)
                        if (touched.Contains(pages[page].Number))
                            sizes[page] = View.GetSize(page);
                    _sizes = (state, pages, sizes);
                }
                else
                    _sizes = (state, pages, [.. Enumerable.Range(0, View.PageCount).Select(View.GetSize)]);
                return _sizes.Value.Sizes;
            }
        }
    }

    private IReadOnlyList<PdfRef> _first = [];

    /// <summary>What is not the same in both, or null when it is something that all pages take their size from.</summary>
    private static HashSet<int>? Touched(PdfFile.State a, PdfFile.State b)
    {
        var numbers = new HashSet<int>();
        foreach (var (one, other) in (ReadOnlySpan<(PdfFile.State, PdfFile.State)>)[(a, b), (b, a)])
            foreach (var (number, value) in one.Changes)
            {
                if (other.Changes.TryGetValue(number, out var there) && ReferenceEquals(there, value))
                    continue;
                if (value is PdfDict dict && dict.ContainsKey("Kids") && dict.ContainsKey("Count"))
                    return null;
                numbers.Add(number);
            }

        return numbers;
    }

    /// <summary>
    /// Reads what a change needs, while nobody waits for it. In a file with thousands of pages the first change would take
    /// a second otherwise.
    /// </summary>
    public void GetReady()
    {
        IByteSource source;
        lock (_gate)
        {
            if (_file is not null || _isTooBroken || _isHeld)
                return;
            source = _source;
        }

        try
        {
            var file = PdfFile.Load(source, _password);
            var pages = Pages.List(file);
            lock (_gate)
            {
                if (_file is null && ReferenceEquals(source, _source) && pages.Count == View.PageCount)
                    Take(file, pages);
            }
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or ObjectDisposedException or OutOfMemoryException)
        {
            // Then it is found out when it matters, and said there.
        }
    }

    private void Take(PdfFile file, IReadOnlyList<PdfRef> pages)
    {
        if (Lock is { } known && file.Lock is { } opened)
            _own = (known, opened, _password);
        _file = file;
        _first = pages;
        _pages = (file, file.Current, pages);
        _moments.Add(new Moment("", file.Current, Lock, true, false));
    }
    public IReadOnlyList<FieldPlace> GetFields() => View.HasForm ? Fields.List(File, PageList, View.GetShape) : [];
    public IReadOnlyList<Note> GetNotes(int page) => Notes.List(File, PageList, page, View.GetShape(page));

    /// <summary>Whether there is something on a page that is not a link, a form field, or a part of the page itself.</summary>
    public bool HasNotes => Enumerable.Range(0, View.PageCount).Any(page => GetNotes(page).Count > 0);

    /// <summary>The file as it is now, on its own, for working on it elsewhere.</summary>
    public PdfFile Copy()
    {
        lock (_gate)
            return PdfFile.Load(File.IsChanged ? new JoinedSource(_source, PdfWriter.WriteChanges(File)) : _source, _password);
    }

    // Changing it

    public bool CanUndo => _now > 0;
    public bool CanRedo => _now < _moments.Count - 1;
    /// <summary>The same object as long as nothing was changed, and again after coming back to it.</summary>
    public object State => _moments[_now];
    /// <summary>How many changes were made up to now.</summary>
    public int Step => _now;
    public string UndoName => CanUndo ? _moments[_now].Name : "";
    public string RedoName => CanRedo ? _moments[_now + 1].Name : "";
    public bool IsUnsaved => _now != _saved;

    /// <summary>Whether a digital signature in it is still good after what was done so far.</summary>
    public bool KeepsSignatures => !_isRepaired && Lock == (_moments.Count > 0 ? _moments[0].Lock : Lock) && _moments.Take(_now + 1).All(moment => moment.OnlyNotes);

    /// <summary>What a digital signature allows. Most of them say nothing about it, and then it is notes and forms.</summary>
    public SignedFor SignedFor
    {
        get
        {
            if (SignatureCount == 0)
                return SignedFor.FillingInAndNotes;
            var file = File;
            var signature = file.Dict(file.Dict(file.Catalog.Get("Perms"))?.Get("DocMDP"));
            foreach (var reference in file.Array(signature?.Get("Reference")) ?? [])
                if (file.Dict(reference) is { } about && file.Name(about.Get("TransformMethod")) == "DocMDP")
                    return (SignedFor)Math.Clamp((int)file.Number(file.Dict(about.Get("TransformParams"))?.Get("P"), 2), 1, 3);
            return SignedFor.FillingInAndNotes;
        }
    }

    /// <summary>
    /// Another program may write into the file while it is open here, and then what was not read yet would not fit to the
    /// rest. So from the first change on, this one goes on with a copy.
    /// </summary>
    private void HoldOn()
    {
        // A file of our own can't be changed by others, and what was saved from it lies elsewhere in the file at its place.
        if (_isHeld || Path is null || _source is not FileSource { IsOurs: false } file)
            return;
        if (IsChangedOnDisk())
            throw new FileChangedException();
        // Of a large one there is no copy where the system can keep others from writing.
        if (OperatingSystem.IsWindows() && file.Length > Large)
        {
            try
            {
                file.MoveTo(new FileSource(Path, keepAsItIs: true));
            }
            catch (IOException)
            {
                file.MoveTo(TemporaryFile.Write(file.CopyTo));
            }
        }
        else
            file.MoveTo(TemporaryFile.Write(file.CopyTo));
        if (IsChangedOnDisk())
            throw new FileChangedException();
        _isHeld = true;
    }

    /// <summary>Whether nobody else can change what this one is read from.</summary>
    public bool IsKept => _isHeld || Path is null || _source is not FileSource { IsOurs: false };

    /// <summary>
    /// Somebody begins to change something. From now on, another program that writes into the file can't take away what it
    /// is changed in.
    /// </summary>
    /// <returns>False when it is too late for that.</returns>
    public bool KeepAsItIs()
    {
        lock (_gate)
        {
            try
            {
                HoldOn();
                return true;
            }
            catch (Exception ex) when (ex is FileChangedException or IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                return false;
            }
        }
    }

    /// <param name="name">For the undo button.</param>
    /// <param name="onlyNotes">It adds notes or fills in a form, which a digital signature allows.</param>
    /// <param name="isFinal">Once it is saved, there is no way back, not even with undo.</param>
    /// <param name="check">Compares the file before and after. When it throws, everything stays as it was.</param>
    public void Change(string name, Action<PdfFile.Edit> change, bool onlyNotes = false, bool isFinal = false, Action<PdfView, PdfView>? check = null)
    {
        lock (_gate)
        {
            HoldOn();
            var file = File;
            var before = file.Current;
            var edit = file.Begin();
            change(edit);
            // Not in a signed file, where every change but the allowed ones would break the signature.
            if (SignatureCount == 0)
                AboutFile.Touch(edit);
            edit.Commit();
            try
            {
                Show(check);
            }
            catch
            {
                file.GoTo(before);
                throw;
            }

            Remember(new Moment(name, file.Current, Lock, onlyNotes, isFinal));
        }

        Changed?.Invoke();
    }

    private void Remember(Moment moment)
    {
        _moments.RemoveRange(_now + 1, _moments.Count - _now - 1);
        if (_saved > _now)
            _saved = -1;
        _moments.Add(moment);
        _now++;
    }

    /// <summary>The end of the file was missing or broken, as after a download that broke off. What was left of it is shown.</summary>
    public bool IsIncomplete { get; private init; }

    /// <summary>How many of its pages are gone, or have lost something that was on them.</summary>
    public int LostPages { get; private init; }

    private int _turn;

    private PdfView Look(int turn) => new(_file?.IsChanged == true ? new JoinedSource(_source, PdfWriter.WriteChanges(_file)) : _source, _password, _file) { Turn = turn };

    /// <summary>Another version of this file, turned as this one is, to show them beside each other.</summary>
    public PdfView LookAt(IByteSource other) => new(other) { Turn = _turn };

    /// <summary>All pages are shown turned by this, in degrees. That is only a way to look at them, and is not saved.</summary>
    public int Turn
    {
        get => _turn;
        set
        {
            value = (value % 360 + 360) % 360;
            if (value == _turn)
                return;
            lock (_gate)
            {
                var view = Look(value);
                View.Dispose();
                (_turn, View, _sizes) = (value, view, null);
            }

            Changed?.Invoke();
        }
    }

    /// <summary>Does something with the pages as they are in the file, and not as they are turned for looking at them.</summary>
    public T AsItIs<T>(Func<PdfView, T> work)
    {
        if (_turn == 0)
            return work(View);
        PdfView plain;
        lock (_gate)
            plain = Look(0);

        using (plain)
            return work(plain);
    }

    /// <summary>Makes the view that of the file as it is now.</summary>
    private void Show(Action<PdfView, PdfView>? check = null)
    {
        var view = Look(_turn);
        try
        {
            check?.Invoke(View, view);
        }
        catch
        {
            view.Dispose();
            throw;
        }

        View.Dispose();
        View = view;
    }

    /// <summary>Changes the password, or takes it away. It counts from when the file is saved.</summary>
    public void SetLock(string name, PasswordLock? wanted)
    {
        lock (_gate)
        {
            HoldOn();
            _ = File;
            Lock = wanted;
            Remember(new Moment(name, _file!.Current, wanted, false, false));
        }

        Changed?.Invoke();
    }

    /// <summary>With the password of the owner, everything may be done.</summary>
    public bool Unlock(string password)
    {
        if (Lock is null || Path is null && !View.IsLocked)
            return false;
        try
        {
            // One that had to be repaired has no lock here any more, but its file still has.
            using var source = View.IsLocked ? null : new FileSource(Path!);
            using var view = new PdfView(source ?? _source, password);
            if (!view.IsLocked || view.Rights != Rights.All)
                return false;
            Rights = Rights.All;
            return true;
        }
        catch (PasswordNeededException)
        {
            return false;
        }
    }

    public void Undo() => GoTo(_now - 1);
    public void Redo() => GoTo(_now + 1);

    private void GoTo(int moment)
    {
        lock (_gate)
        {
            if (moment < 0 || moment >= _moments.Count)
                return;
            _now = moment;
            _file!.GoTo(_moments[moment].State);
            Lock = _moments[moment].Lock;
            Show();
        }

        Changed?.Invoke();
    }

    /// <summary>The lines of a page that are a part of it, for changing them.</summary>
    public IReadOnlyList<TextLine> GetTextLines(int page) => TextLines.List(File, PageList[page], View.GetShape(page));

    /// <summary>
    /// Writes something else in a line of a page. Afterwards the page is compared with how it was: when anything else on it
    /// looks different, nothing is changed.
    /// </summary>
    /// <exception cref="TextProblemException" />
    public TextChange ChangeText(string name, int page, TextLine line, string text) => ChangeText(name, [(page, line, text)])[0];

    public IReadOnlyList<TextChange> ChangeText(string name, IReadOnlyList<(int Page, TextLine Line, string Text)> changes)
    {
        var changed = new Dictionary<int, List<TextFlow.Changed>>();
        try
        {
            return ChangeText(name, changes, changed, canMove: true);
        }
        catch (TextProblemException ex) when (ex.Problem == TextProblem.Unsafe && changed.Values.Any(on => on.Exists(one => one.Moved is not null)))
        {
            // Something below does not look the same when it moves, so it stays where it is.
            changed.Clear();
            return ChangeText(name, changes, changed, canMove: false);
        }
    }

    private TextChange[] ChangeText(string name, IReadOnlyList<(int Page, TextLine Line, string Text)> changes, Dictionary<int, List<TextFlow.Changed>> changed, bool canMove)
    {
        var done = new TextChange[changes.Count];
        var (pages, view) = (PageList, View);
        Change(name, edit =>
        {
            // From the bottom to the top, because words only move down.
            foreach (var (i, (page, line, text)) in changes.Index().OrderByDescending(change => change.Item.Line.Area.Top))
            {
                if (!changed.TryGetValue(page, out var on))
                    changed[page] = on = [];
                // With several changes on a page, the others would not find their lines where they were.
                done[i] = TextFlow.Change(edit, pages[page], view.GetShape(page), line, text, area => TextCheck.IsEmpty(view, page, area), on, canMove && changes.Count(change => change.Page == page) == 1);
            }
        }, check: (before, after) =>
        {
            foreach (var (page, on) in changed)
            {
                if (!TextCheck.IsFine(before, after, page, on, out bool isCut))
                    throw new TextProblemException(TextProblem.Unsafe);
                foreach (var (i, change) in changes.Index())
                    if (isCut && change.Page == page)
                        done[i] = done[i] with { IsCut = true };
            }
        });
        return done;
    }

    /// <summary>The lines of the paragraph that a line belongs to, from the top to the bottom.</summary>
    public IReadOnlyList<TextLine> GetParagraph(int page, TextLine line) => TextFlow.ParagraphOf(GetTextLines(page), line);

    /// <summary>
    /// Gives a line, a part of it, or its whole paragraph another look or another place, and other words at the same time.
    /// When anything else on the page looks different then, nothing is changed.
    /// </summary>
    /// <param name="text">What the line says then, or null when it stays.</param>
    /// <param name="range">Which letters of the line, and otherwise all of them.</param>
    /// <exception cref="TextProblemException" />
    public TextChange StyleText(string name, int page, TextLine line, TextStyle style, string? text = null, bool isParagraph = false, (int Start, int Length)? range = null)
    {
        var changed = new List<TextFlow.Changed>();
        try
        {
            return Style(canMove: true);
        }
        catch (TextProblemException ex) when (ex.Problem == TextProblem.Unsafe && changed.Exists(one => one.Moved is not null))
        {
            changed.Clear();
            return Style(canMove: false);
        }

        TextChange Style(bool canMove)
        {
            var (pages, view) = (PageList, View);
            var shape = view.GetShape(page);
            TextChange? done = null;
            bool isCut = false;
            Change(name, edit =>
            {
                var (now, other, isTooLong) = (line, false, false);
                if (text is not null && text != line.Text)
                {
                    var words = new List<TextFlow.Changed>();
                    var made = isParagraph ? TextFlow.Change(edit, pages[page], shape, line, text, area => TextCheck.IsEmpty(view, page, area), words) : TextLines.Change(edit, pages[page], shape, line, text);
                    (other, isTooLong) = (made.UsesOtherFont, isParagraph && made.IsTooLong);
                    now = TextLines.List(edit, pages[page], shape).Where(one => Math.Abs(one.Baseline - line.Baseline) < 0.01 && one.Area.Grow(1).Touches(made.Area)).MinBy(one => Math.Abs(one.Area.Left - made.Area.Left)) ?? throw new TextProblemException(TextProblem.Unsafe);
                    // What the words were before has to be looked at too.
                    changed.AddRange(words.Append(new TextFlow.Changed(double.NaN, 0, line.Area.Union(made.Area).Grow(0.4 * line.Size + 1), made.Area, "")).Select(one => one with { Across = double.NaN, Text = "" }));
                }

                var there = TextLines.List(edit, pages[page], shape);
                var lines = isParagraph ? TextFlow.ParagraphOf(there, now) : [now];
                var flow = isParagraph || style.Right != 0 || style.Down != 0 ? null : TextFlow.FlowOf(there, there.FirstOrDefault(one => one.Inner == now.Inner && one.Baseline == now.Baseline && one.Start == now.Start) ?? now);
                done = TextLines.Restyle(edit, pages[page], shape, lines, style, isParagraph ? null : range, canMove ? area => TextCheck.IsEmpty(view, page, area) : null, changed, flow);
                done = done with { UsesOtherFont = done.UsesOtherFont || other, IsTooLong = done.IsTooLong || isTooLong };
            }, check: (before, after) =>
            {
                if (!TextCheck.IsFine(before, after, page, changed, out isCut))
                    throw new TextProblemException(TextProblem.Unsafe);
            });
            return done! with { IsCut = done!.IsCut || isCut };
        }
    }

    /// <summary>
    /// Writes something else in every place where a text stands. Places that can't be changed stay as they are, and all
    /// others are one change.
    /// </summary>
    /// <returns>How many places there were, what stayed, and the pages where a line is longer now than the room it has.</returns>
    public (int Count, IReadOnlyList<(int Page, TextProblem Problem)> Left, IReadOnlyList<int> TooLong) ReplaceText(string name, string find, string with, IEnumerable<int> pages, bool wholeWords = false, bool exact = false, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        var left = new List<(int, TextProblem)>();
        var tooLong = new List<int>();
        int count = 0;
        var wanted = pages.Distinct().ToList();
        // Finding the lines takes longer than finding the text, and most pages don't have it.
        wanted = [.. wanted.Where(page =>
        {
            stop.ThrowIfCancellationRequested();
            bool isThere = View.GetText(page).Find(find, wholeWords, exact).Count > 0;
            if (!isThere && View.GetAllText(page).Find(find, wholeWords, exact).Count > 0)
                left.Add((page, TextProblem.OnTop));
            return isThere;
        })];
        lock (_gate)
        {
            HoldOn();
            var (file, before) = (File, File.Current);
            var (list, view) = (PageList, View);
            try
            {
                for (int i = 0; i < wanted.Count; i++)
                {
                    stop.ThrowIfCancellationRequested();
                    progress?.Report((double)i / wanted.Count);
                    int page = wanted[i];
                    var shape = view.GetShape(page);
                    int seen = 0;
                    var lines = TextLines.List(file, list[page], shape);
                    // What was looked at and is right, and what was changed since then.
                    var (settled, looked) = (file.Current, view);
                    var (changed, found, isTooLong) = (new List<TextFlow.Changed>(), 0, false);
                    bool Settle()
                    {
                        if (changed.Count == 0)
                            return true;
                        var after = Look(_turn);
                        bool isFine = TextCheck.IsFine(looked, after, page, changed, out bool isCut);
                        if (isFine)
                        {
                            if (looked != view)
                                looked.Dispose();
                            (settled, looked) = (file.Current, after);
                            count += found;
                            if ((isTooLong || isCut) && !tooLong.Contains(page))
                                tooLong.Add(page);
                        }
                        else
                        {
                            after.Dispose();
                            file.GoTo(settled);
                        }

                        (changed, found, isTooLong) = ([], 0, false);
                        return isFine;
                    }

                    TextChange Change(TextLine line, string text, int places, bool canMove)
                    {
                        var edit = file.Begin();
                        var done = TextFlow.Change(edit, list[page], shape, line, text, area => TextCheck.IsEmpty(looked, page, area), changed, canMove);
                        edit.Commit();
                        (found, isTooLong) = (found + places, isTooLong | done.IsTooLong);
                        return done;
                    }

                    // From the bottom to the top, because words that have no room move down.
                    foreach (var line in lines.Reverse())
                    {
                        var places = new PageText(line.Text, new RectD[line.Text.Length]).Find(find, wholeWords, exact);
                        if (places.Count == 0)
                            continue;
                        seen += places.Count;
                        string text = line.Text;
                        foreach (var (start, length) in places.OrderByDescending(place => place.Start))
                            text = text[..start] + with + text[(start + length)..];
                        if (text == line.Text)
                            continue;
                        var good = (file.Current, Changed: (List<TextFlow.Changed>)[.. changed], found, isTooLong);
                        void Back()
                        {
                            file.GoTo(good.Current);
                            (changed, found, isTooLong) = ([.. good.Changed], good.found, good.isTooLong);
                        }

                        try
                        {
                            if (line.Problem != TextProblem.None)
                                throw new TextProblemException(line.Problem);
                            if (!Change(line, text, places.Count, canMove: false).IsTooLong)
                                continue;
                            // What is below makes room. That is a step of its own, which is looked at by itself.
                            Back();
                            if (!Settle())
                                left.Add((page, TextProblem.Unsafe));
                            good = (file.Current, [], 0, false);
                            try
                            {
                                if (!Change(line, text, places.Count, canMove: true).IsTooLong && Settle())
                                    continue;
                            }
                            catch (TextProblemException)
                            {
                            }

                            Back();
                            if (Change(line, text, places.Count, canMove: false).IsCut)
                                throw new TextProblemException(TextProblem.NoRoom);
                        }
                        catch (TextProblemException ex)
                        {
                            Back();
                            left.Add((page, ex.Problem));
                        }
                    }

                    // Whoever searches finds more than the lines have. Nobody should think that all of them were changed.
                    int inPage = view.GetText(page).Find(find, wholeWords, exact).Count;
                    if (inPage > seen)
                        left.Add((page, lines.Any(line => line.Problem == TextProblem.UnknownLetters) ? TextProblem.UnknownLetters : TextProblem.Apart));
                    if (view.GetAllText(page).Find(find, wholeWords, exact).Count > inPage)
                        left.Add((page, TextProblem.OnTop));
                    if (!Settle())
                        left.Add((page, TextProblem.Unsafe));
                    if (looked != view)
                        looked.Dispose();
                }

                if (count == 0)
                {
                    file.GoTo(before);
                    return (0, left, tooLong);
                }

                Show();
            }
            catch
            {
                file.GoTo(before);
                throw;
            }

            Remember(new Moment(name, file.Current, Lock, false, false));
        }

        Changed?.Invoke();
        return (count, left, tooLong);
    }

    /// <summary>Blacks out these areas for good.</summary>
    /// <returns>The pages where the same can still be read: elsewhere in the text, in a form, or in text that was put there.</returns>
    public IReadOnlyList<int> BlackOut(string name, IReadOnlyDictionary<int, IReadOnlyList<RectD>> areas, IProgress<double>? progress = null)
    {
        // The page is made anew as it is shown, and would be turned twice.
        if (_turn != 0)
            throw new InvalidOperationException("The pages are only turned for looking at them.");
        var pages = PageList;
        var view = View;
        var texts = new List<string>();
        var readable = new Dictionary<int, string>();
        var (gone, left) = (new HashSet<string>(), new HashSet<string>());
        for (int page = 0; page < pages.Count; page++)
        {
            var places = areas.GetValueOrDefault(page) ?? [];
            var text = view.GetAllText(page);
            var words = text.WordPlaces().Select(word => (Text: text.Text.Substring(word.Start, word.Length), IsGone: Editing.BlackOut.IsCovered(text, word, places), Place: word)).ToList();
            foreach (var place in places)
                texts.Add(string.Join(' ', words.Where(word => word.IsGone && Editing.BlackOut.IsCovered(text, word.Place, [place])).Select(word => word.Text)));
            // Also over the end of a line, where one place ends and the next begins.
            for (int i = 0, end; i < words.Count; i = end + 1)
            {
                for (end = i; end < words.Count && words[end].IsGone; end++) { }
                if (end > i + 1)
                    texts.Add(string.Join(' ', words[i..end].Select(word => word.Text)));
            }

            readable[page] = string.Join(' ', words.Where(word => !word.IsGone).Select(word => word.Text));
            // On a page that becomes a picture, nothing of these is left.
            if (places.Count == 0)
                readable[page] += "\n" + string.Join('\n', GetNotes(page).Where(note => note.Kind == NoteKind.Text).Select(note => note.Text));
            var each = words.Select(word => (word.Text, word.IsGone)).ToList();
            foreach (var (word, isGone) in each.Concat(Secrets.Joined(each)))
                foreach (var part in Secrets.Split(word))
                    (isGone ? gone : left).Add(Secrets.Fold(part));
        }

        foreach (var field in GetFields().Where(field => !areas.ContainsKey(field.Page) && field.Kind is FieldKind.Text or FieldKind.List or FieldKind.Combo && !field.IsPassword))
            readable[field.Page] += "\n" + field.Value;

        // What can still be read somewhere is no secret. Everything else may not be repeated by a bookmark.
        gone.ExceptWith(left);
        var seen = readable.Values.Select(text => Secrets.Fold(text)).ToList();
        var names = Secrets.Names(texts).Distinct().Where(name => Secrets.Fold(name) is { Length: >= 6 } folded && !seen.Any(text => text.Contains(folded, StringComparison.Ordinal))).ToList();
        Change(name, edit =>
        {
            // Every page by itself, so that nothing of one is left in the lists above it.
            Pages.Set(edit, pages);
            int done = 0;
            foreach (var (page, places) in areas)
            {
                Editing.BlackOut.Page(edit, view, page, pages[page], places);
                progress?.Report((double)++done / areas.Count);
            }

            Editing.BlackOut.Everywhere(edit, new Secrets([.. texts, .. names], gone));
        }, isFinal: true);

        foreach (var (page, text) in TextOfLooks([.. Enumerable.Range(0, pages.Count).Where(page => !areas.ContainsKey(page))]))
            readable[page] += "\n" + text;
        var tells = Secrets.Reader(texts);
        return [.. readable.Where(page => tells(page.Value)).Select(page => page.Key).Order()];
    }

    /// <summary>What stamps, fields and other notes show on these pages. It is read from the pages with all of them made a part of them.</summary>
    private List<(int Page, string Text)> TextOfLooks(IReadOnlyList<int> among)
    {
        var from = Copy();
        var pages = Pages.List(from);
        var wanted = among.Where(page => (from.Array(from.Dict(pages[page])?.Get("Annots")) ?? []).Any(note => from.Dict(note) is { } dict && !dict.IsName("Subtype", "Link") && !dict.IsName("Subtype", "Popup"))).ToList();
        if (wanted.Count == 0)
            return [];
        using var flat = Create((edit, made) =>
        {
            foreach (var page in Pages.Import(edit, from, wanted))
            {
                Notes.Flatten(edit, page, isAll: true);
                made.Add(page);
            }
        });
        return [.. wanted.Select((page, i) => (page, flat.View.GetText(i).Text))];
    }

    // Saving it

    /// <summary>The file is so broken that only the password that was typed can be kept, and not a second one it may have.</summary>
    public bool KeepsOnlyOnePassword => _isRepaired && Lock is { } now && _own is null && (_moments.Count == 0 || ReferenceEquals(_moments[0].Lock, now));

    private Encryption? MakeLock() => Lock is not { } wanted ? null
        : _own is { } own && ReferenceEquals(own.For, wanted) ? own.With
        // Without the password of the owner nobody has more rights than the file gives. So it gets one that nobody knows.
        : new Encryption(wanted.Open, wanted.Owner ?? (wanted.Permissions == -4 ? wanted.Open : Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24))), wanted.Permissions);

    public void Write(Stream output)
    {
        lock (_gate)
        {
            // What was made here of a locked file is not locked itself yet.
            bool isAsItWas = !_isRepaired && View.IsLocked == Lock is not null;
            if (!File.IsChanged && _now == 0 && isAsItWas)
                _source.CopyTo(output);
            else if (SignatureCount > 0 && KeepsSignatures && isAsItWas)
            {
                _source.CopyTo(output);
                output.Write(PdfWriter.WriteChanges(File));
            }
            else
                PdfWriter.WriteAll(File, output, MakeLock(), Pages.Removed(File));
        }
    }

    /// <summary>The file as it is now, without a password: for printing and for other programs that only read it.</summary>
    public void WriteUnlocked(Stream output)
    {
        lock (_gate)
            PdfWriter.WriteAll(File, output, null, Pages.Removed(File));
    }

    /// <summary>How the file would be if it was made smaller this way. The file itself stays as it is.</summary>
    public IByteSource TrySmaller(SmallerOptions options, IProgress<double>? progress = null, CancellationToken stop = default)
    {
        var file = Copy();
        var edit = file.Begin();
        Smaller.Apply(edit, options, progress, stop);
        edit.Commit();
        stop.ThrowIfCancellationRequested();
        return TemporaryFile.Write(output => PdfWriter.WriteAll(file, output, null, Pages.Removed(file)));
    }

    /// <summary>How large it would be if it was saved now.</summary>
    public long Measure() => Measure(Write);

    public static long Measure(Action<Stream> write)
    {
        using var counter = new CountingStream();
        write(counter);
        return counter.Length;
    }

    private sealed class CountingStream : Stream
    {
        private long _length;
        public override void Write(byte[] buffer, int offset, int count) => _length += count;
        public override void Write(ReadOnlySpan<byte> buffer) => _length += buffer.Length;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => _length;
        public override long Position { get => _length; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }

    /// <summary>Whether the file is not as it was when it was opened, because of another program.</summary>
    public bool IsChangedOnDisk()
    {
        if (Path is null || _onDisk is not { } before)
            return false;
        var now = new FileInfo(Path);
        return now.Exists && (now.Length, now.LastWriteTimeUtc) != before;
    }

    /// <summary>Whether another program changed the file while this one still reads from it, so what was read may be of both.</summary>
    public bool IsOvertaken() => !_isHeld && _source is FileSource { IsOurs: false } && IsChangedOnDisk();

    /// <summary>Saves it here, or somewhere else. The old file is only replaced once the new one is complete.</summary>
    /// <param name="overwrite">Also when another program changed it, or another file is there.</param>
    /// <exception cref="FileChangedException" />
    /// <exception cref="IOException" />
    /// <exception cref="UnauthorizedAccessException" />
    public void Save(string? path = null, bool overwrite = false)
    {
        path = System.IO.Path.GetFullPath(path ?? Path ?? throw new InvalidOperationException("It has no place yet."));
        IReadOnlyList<PdfRef>? before;
        lock (_gate)
        {
            bool isOwn = path == Path;
            before = null;
            if (isOwn && !overwrite && IsChangedOnDisk())
                throw new FileChangedException();
            bool isFinal = _moments.Take(_now + 1).Any(moment => moment.IsFinal);
            SafeFile.Write(path, Write, isOwn || overwrite, beforeReplacing: () =>
            {
                // Some places don't let a file be replaced while it is open.
                // Everything that was read from it by its place finds the same in the copy.
                if (_source is FileSource file)
                    file.MoveTo(TemporaryFile.Write(stream => file.CopyTo(stream)));
            });
            Path = path;
            var info = new FileInfo(path);
            _onDisk = (info.Length, info.LastWriteTimeUtc);
            _saved = _now;
            if (isFinal)
            {
                before = PageList;
                StartOver();
            }
        }

        if (before is not null)
            Renumbered?.Invoke(before);

        Changed?.Invoke();
    }

    /// <summary>Forgets everything that was before, and goes on with what was saved.</summary>
    private void StartOver()
    {
        var password = _own is { } own && ReferenceEquals(own.For, Lock) ? own.Password : Lock?.Owner ?? Lock?.Open;
        View.Dispose();
        _source.Dispose();
        (_source, _password, _own, _isHeld) = (new FileSource(Path!), password, null, false);
        View = new PdfView(_source, _password) { Turn = _turn };
        SignatureCount = View.SignatureCount;
        _file = null;
        _moments.Clear();
        (_pages, _sizes, _first) = (null, null, []);
        (_now, _saved, _isRepaired) = (0, 0, false);
    }
}
