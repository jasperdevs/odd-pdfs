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


namespace OddPdfs.UI;

/// <summary>One file that is open in the window, and what is done with it. It asks before anything that can't be taken back.</summary>
internal sealed class OpenFile : IDisposable
{
    private IReadOnlyList<PdfRef>? _pages;
    private readonly Dictionary<int, IReadOnlyList<Note>> _notes = [];
    private IReadOnlyList<FieldPlace>? _fields;
    private bool _isAskingForFields;
    private bool _allowsBreakingSignature;

    public PdfDocument Document { get; }
    public PageRenderer Renderer { get; }

    /// <summary>What it is called until it is saved.</summary>
    public string Name { get; }

    /// <summary>What will be blacked out, by page, once that is asked for.</summary>
    public Dictionary<PdfRef, List<RectD>> Marks { get; } = [];

    public OpenFile(PdfDocument document, string name)
    {
        (Document, Name) = (document, name);
        Renderer = new PageRenderer(document);
        document.Changed += OnChanged;
    }

    /// <summary>The window it is in, for questions.</summary>
    public Window? Window { get; set; }

    public string Title => Document.Path is { } path ? Path.GetFileName(path) : Name;
    public int PageCount => Document.View.PageCount;

    /// <summary>After every change, and with null when the pages are the same ones in the same order.</summary>
    public event Action<int?[]?>? Changed;
    public event Action? MarksChanged;

    /// <summary>Something to say in passing, like that it was saved.</summary>
    public event Action<string>? Said;
    public void Say(string text) => Said?.Invoke(text);

    // What is in it

    public IReadOnlyList<Note> NotesOf(int page)
    {
        if (_notes.TryGetValue(page, out var notes))
            return notes;
        try
        {
            notes = Document.GetNotes(page);
        }
        catch (PdfFormatException ex)
        {
            AppDiagnostics.LogWarning("notes", ex.Message);
            notes = [];
        }

        return _notes[page] = notes;
    }

    public IReadOnlyList<Note>? NotesIfRead(int page) => _notes.GetValueOrDefault(page);

    /// <summary>The fields of a form. The first time they are read in the background, and none are there yet.</summary>
    public IReadOnlyList<FieldPlace> Fields
    {
        get
        {
            if (_fields is not null || !Document.View.HasForm || _isAskingForFields)
                return _fields ?? [];
            _isAskingForFields = true;
            var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            int version = Renderer.Version;
            _ = Task.Run(() =>
            {
                IReadOnlyList<FieldPlace> found = [];
                try
                {
                    found = Document.GetFields();
                }
                catch (Exception ex) when (ex is PdfFormatException or ObjectDisposedException or IOException)
                {
                    AppDiagnostics.LogWarning("fields", ex.Message);
                }

                dispatcher.BeginInvoke(() =>
                {
                    _isAskingForFields = false;
                    if (version == Renderer.Version)
                        _fields = found;
                    FieldsRead?.Invoke();
                });
            });
            return [];
        }
    }

    public event Action? FieldsRead;

    // Changing it

    /// <summary>Whether this may be done with the file. Asks for the password of the owner if not.</summary>
    public bool May(Rights rights)
    {
        if (Document.Rights.HasFlag(rights))
            return true;
        return PasswordDialog.Ask(Window, Ui.T("Whoever made this file does not allow that. With the password for changing it you can."), Document.Unlock);
    }

    /// <summary>Changes it, after asking if that needs a password or breaks a digital signature.</summary>
    /// <param name="onlyNotes">It adds notes or fills in a form, which a digital signature allows.</param>
    /// <returns>Whether it was done.</returns>
    public bool Edit(string name, Action<PdfFile.Edit, IReadOnlyList<PdfRef>> change, Rights needs = Rights.Change, bool onlyNotes = false, bool isFinal = false)
    {
        if (!MayStart(needs, onlyNotes))
            return false;
        try
        {
            _pages = Document.PageList;
            Document.Change(Ui.T(name), edit => change(edit, _pages), onlyNotes, isFinal);
            return true;
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or InvalidOperationException or ArgumentException or ArithmeticException or OutOfMemoryException)
        {
            AppDiagnostics.LogError("edit", ex);
            Question.Tell(Window, "That did not work", Ui.Explain(ex));
            return false;
        }
    }

    public bool MayStart(Rights needs, bool onlyNotes = false)
    {
        if (!May(needs))
            return false;
        if (Document.SignatureCount == 0 || _allowsBreakingSignature || !Document.KeepsSignatures)
            return true;
        var allowed = SignedFor.FillingInAndNotes;
        try
        {
            allowed = Document.SignedFor;
        }
        catch (PdfFormatException)
        {
            // Then it can't be changed at all, which is said later.
        }

        if (onlyNotes && Document.KeepsSignatures && (allowed == SignedFor.FillingInAndNotes || allowed == SignedFor.FillingIn && needs == Rights.FillForms))
            return true;
        _allowsBreakingSignature = Question.Ask(Window, "This file is signed",
            Ui.T("It has a digital signature that shows nobody changed it. After this change the signature is no longer valid.")
            + (allowed switch { SignedFor.FillingInAndNotes when !onlyNotes => " " + Ui.T("Notes and filled in forms are fine."), SignedFor.FillingIn => " " + Ui.T("Filled in forms are fine."), _ => "" }),
            "Cancel", "Change it anyway") == 1;
        return _allowsBreakingSignature;
    }

    public void Undo()
    {
        if (!Document.CanUndo)
            return;
        _pages = Document.PageList;
        Document.Undo();
    }

    public void Redo()
    {
        if (!Document.CanRedo)
            return;
        _pages = Document.PageList;
        Document.Redo();
    }

    /// <summary>For a change that is made in the background: call it before.</summary>
    public void Prepare() => _pages = Document.PageList;

    private void OnChanged()
    {
        if (Window is { } window && !window.Dispatcher.CheckAccess())
        {
            window.Dispatcher.Invoke(OnChanged);
            return;
        }

        int?[]? moved = null;
        bool isSame = true;
        if (_pages is not null)
        {
            var before = new Dictionary<PdfRef, int>();
            for (int i = 0; i < _pages.Count; i++)
                before.TryAdd(_pages[i], i);
            var now = Document.PageList;
            moved = [.. now.Select(page => before.TryGetValue(page, out int index) ? index : (int?)null)];
            isSame = now.Count == _pages.Count && moved.Select((was, index) => was == index).All(same => same);
            _pages = now;
            if (!isSame)
            {
                var there = now.ToHashSet();
                foreach (var gone in Marks.Keys.Where(page => !there.Contains(page)).ToList())
                    Marks.Remove(gone);
            }
        }

        _notes.Clear();
        _fields = null;
        Renderer.Changed(moved);
        Changed?.Invoke(isSame ? null : moved ?? []);
    }

    // Black-out

    public IReadOnlyList<RectD> MarksOf(int page) => Marks.Count == 0 ? [] : Marks.GetValueOrDefault(Document.PageList[page]) ?? [];
    public int MarkCount => Marks.Values.Sum(list => list.Count);

    public void AddMarks(int page, IEnumerable<RectD> areas)
    {
        var reference = Document.PageList[page];
        if (!Marks.TryGetValue(reference, out var list))
            Marks[reference] = list = [];
        list.AddRange(areas.Where(area => !area.IsEmpty && !list.Contains(area)));
        MarksChanged?.Invoke();
    }

    public void RemoveMark(int page, RectD area)
    {
        var reference = Document.PageList[page];
        if (!Marks.TryGetValue(reference, out var list))
            return;
        list.Remove(area);
        if (list.Count == 0)
            Marks.Remove(reference);
        MarksChanged?.Invoke();
    }

    public void ClearMarks()
    {
        Marks.Clear();
        MarksChanged?.Invoke();
    }

    /// <summary>The marks by page number, for the engine.</summary>
    public Dictionary<int, IReadOnlyList<RectD>> CollectMarks()
    {
        var pages = Document.PageList;
        var all = new Dictionary<int, IReadOnlyList<RectD>>();
        for (int i = 0; i < pages.Count; i++)
            if (Marks.TryGetValue(pages[i], out var list))
                all[i] = [.. list];
        return all;
    }

    public void Dispose()
    {
        Renderer.Dispose();
        Document.Dispose();
    }
}
