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
        document.Renumbered += OnRenumbered;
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

    private readonly HashSet<(int Page, int Version)> _asked = [];

    /// <summary>Reads the notes of a page in the background, unless they are known, and says when they are there.</summary>
    public void AskForNotes(int page, Action known)
    {
        int version = Renderer.Version;
        if (_notes.ContainsKey(page) || !_asked.Add((page, version)))
            return;
        var (dispatcher, document) = (System.Windows.Threading.Dispatcher.CurrentDispatcher, Document);
        _ = Task.Run(() =>
        {
            try
            {
                var notes = document.GetNotes(page);
                dispatcher.BeginInvoke(() =>
                {
                    if (version == Renderer.Version && _notes.TryAdd(page, notes))
                        known();
                });
            }
            catch (Exception ex) when (ex is PdfFormatException or ObjectDisposedException or IOException)
            {
                AppDiagnostics.LogWarning("notes", ex.Message);
            }
        });
    }

    /// <summary>The fields of a form. The first time they are read in the background, and none are there yet.</summary>
    public IReadOnlyList<FieldPlace> Fields
    {
        get
        {
            if (_fields is not null || !Document.View.HasForm || _isAskingForFields)
                return _fields ?? _fieldsBefore;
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
            return _fieldsBefore;
        }
    }

    /// <summary>They are shown until the new ones are read, so that nothing flashes after every change.</summary>
    private IReadOnlyList<FieldPlace> _fieldsBefore = [];

    /// <summary>Whether <see cref="Fields"/> are those of the file as it is now.</summary>
    public bool KnowsFields => _fields is not null || !Document.View.HasForm;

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

    /// <summary>Writes something else in lines of the pages, and says what someone should know about it.</summary>
    /// <returns>Whether it was done.</returns>
    /// <param name="isTyped">Whether somebody typed it into the line, and will see the box again.</param>
    public bool ChangeText(IReadOnlyList<(int Page, TextLine Line, string Text)> changes, bool isTyped = false)
    {
        if (changes.Count == 0 || !MayStart(Rights.Change))
            return false;
        try
        {
            _pages = Document.PageList;
            var done = Document.ChangeText(Ui.T("Change text"), changes);
            if (done.Any(change => change.IsCut))
                Say(Ui.T("Some of the new words can't be seen, because there is no room for them. Ctrl+Z brings the old text back."));
            else if (done.Any(change => change.IsTooLong))
                Say(Ui.T("The new text is longer than the room it has. The other lines stay where they are."));
            else if (done.Any(change => change.UsesOtherFont))
                Say(Ui.T("Some letters are not in the font of this file. A similar font shows them."));
            return true;
        }
        catch (TextProblemException ex)
        {
            Question.Tell(Window, "The text stays as it was", Explain(ex.Problem, ex.Letter) + (isTyped ? " " + Ui.T("What you typed is still in the box. The Esc key brings the old text back.") : ""));
            return false;
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or InvalidOperationException or ArgumentException or ArithmeticException or OutOfMemoryException)
        {
            AppDiagnostics.LogError("change-text", ex);
            Question.Tell(Window, "That did not work", Ui.Explain(ex));
            return false;
        }
    }

    /// <summary>The last size that was tried, and the line before it.</summary>
    private (object State, int Page, TextLine Line, (int Start, int Length)? Range, bool IsParagraph)? _sized;

    /// <summary>Gives a line of a page another look or another place, and says what someone should know about it.</summary>
    /// <returns>Where the line is then, or null when it stays as it was.</returns>
    public RectD? StyleText(int page, TextLine line, TextStyle style, string? text, bool isParagraph, (int Start, int Length)? range)
    {
        if (!MayStart(Rights.Change))
            return null;
        // Somebody who tries sizes chooses each from how the text was. Otherwise the room that a large one made would stay.
        bool isBack = false;
        if (_sized is { } was && was.State == Document.State && IsOnlySize(style) && text is null && was.Page == page && was.IsParagraph == isParagraph && was.Range == range && Words(was.Line, range) == Words(line, range))
        {
            Document.Undo();
            isBack = true;
            line = was.Line;
            var shape = Document.View.GetShape(page);
            var (from, length) = range ?? (0, line.Text.Length);
            if (!isParagraph && Enumerable.Range(from, length).All(i => line.PartOf(i, 1, shape) is not { } letter || Math.Abs(letter.Size - style.Size!.Value) < 0.01))
                return line.Area;
        }

        _sized = null;
        static bool IsOnlySize(TextStyle style) => style is { Size: not null, Color: null, IsBold: null, IsItalic: null, Kind: null, Right: 0, Down: 0 };
        static string Words(TextLine line, (int Start, int Length)? range) => range is { } some ? line.Text[..Math.Min(line.Text.Length, some.Start + some.Length)] : line.Text;
        void AsItWas()
        {
            if (isBack)
                Document.Redo();
        }

        try
        {
            _pages = Document.PageList;
            var done = Document.StyleText(Ui.T(style is { Right: 0, Down: 0 } ? "Change text" : "Move"), page, line, style, text, isParagraph, range);
            if (done.IsCut)
                Say(Ui.T("Some of the words can't be seen now, because there is no room for them. Ctrl+Z brings the old text back."));
            else if (done.IsTooLong)
                Say(Ui.T("The text runs into something else now. Ctrl+Z brings the old text back."));
            else if (done.UsesOtherFont && style is { Kind: null, IsBold: null, IsItalic: null })
                Say(Ui.T("This font has no such letters in the file. A similar font shows them."));
            if (IsOnlySize(style) && text is null)
                _sized = (Document.State, page, line, range, isParagraph);
            return done.Area;
        }
        catch (TextProblemException ex)
        {
            AsItWas();
            Question.Tell(Window, "The text stays as it was", Explain(ex.Problem, ex.Letter));
            return null;
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or InvalidOperationException or ArgumentException or ArithmeticException or OutOfMemoryException)
        {
            AsItWas();
            AppDiagnostics.LogError("style-text", ex);
            Question.Tell(Window, "That did not work", Ui.Explain(ex));
            return null;
        }
    }

    /// <summary>Whether a line is still on its page as it was.</summary>
    internal bool IsHere(int page, TextLine line) => page < PageCount && Document.GetTextLines(page).Any(other => other.Text == line.Text && other.Area == line.Area);

    /// <summary>Why the text of a line can't be another one.</summary>
    internal static string Explain(TextProblem problem, string letter) => problem switch
    {
        TextProblem.Hidden => Ui.T("This page is a picture, for example a scan. Its text can't be changed."),
        TextProblem.UnknownLetters => Ui.T("This file does not say which letters these are, so this line can't be changed."),
        TextProblem.Script => Ui.T("Lines in this script can't be changed yet."),
        TextProblem.Shared => Ui.T("This text is on several pages at once, so it can't be changed here."),
        TextProblem.Special => Ui.T("This line is drawn in a special way, so it can't be changed."),
        TextProblem.NoRoom => Ui.T("The page has no room for the longer text, so it stays as it was."),
        TextProblem.OnTop => Ui.T("This stands in a field or in text that was added. Click it to change it."),
        TextProblem.Apart => Ui.T("This place goes over two lines. Change each of them with the tool for changing text."),
        TextProblem.MissingLetter when letter.Length == 0 => Ui.T("No font here has all letters of the new text."),
        TextProblem.MissingLetter => Ui.T("No font here has the letter {0}.", letter),
        _ => Ui.T("Something else on the page would look different then."),
    };

    /// <summary>Turns all pages for looking at them. The file stays as it is.</summary>
    public void TurnView(int degrees)
    {
        var before = Marks.Keys.Select(page => Document.PageList.ToList().IndexOf(page)).Where(page => page >= 0).Distinct().ToDictionary(page => page, page => Document.View.GetShape(page));
        _pages = Document.PageList;
        _isTurning = true;
        try
        {
            Document.Turn += degrees;
        }
        finally
        {
            _isTurning = false;
        }

        foreach (var (page, shape) in before)
        {
            var now = Document.View.GetShape(page);
            var list = Marks[Document.PageList[page]];
            for (int i = 0; i < list.Count; i++)
                list[i] = now.ToView(shape.ToFile(list[i]));
        }

        if (before.Count > 0)
            MarksChanged?.Invoke();
    }

    /// <summary>Pages that are made anew are made the way they are in the file.</summary>
    public void StraightenView()
    {
        if (Document.Turn != 0)
            TurnView(-Document.Turn);
    }

    private bool _isTurning;

    /// <summary>Somebody begins to change something, which must have its file until it is done. See <see cref="PdfDocument.KeepAsItIs"/>.</summary>
    public void KeepAsItIs()
    {
        var document = Document;
        if (!document.IsKept)
            _ = Task.Run(document.KeepAsItIs);
    }

    public bool MayStart(Rights needs, bool onlyNotes = false)
    {
        if (!May(needs))
            return false;
        KeepAsItIs();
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
        int step = Document.Step;
        Go(Document.Undo, step);
    }

    /// <summary>The page that is read, for coming back to it when a change is undone.</summary>
    public Func<int>? PageNow { get; set; }

    /// <summary>A change was undone or made again, which was made while this page was read.</summary>
    public event Action<int>? WentTo;

    private readonly Dictionary<int, int> _pageOfStep = [];
    private bool _isGoing;

    private void Go(Action go, int step)
    {
        _isGoing = true;
        try
        {
            go();
        }
        finally
        {
            _isGoing = false;
        }

        if (_pageOfStep.TryGetValue(step, out int page) && page < PageCount)
            WentTo?.Invoke(page);
    }

    public void Redo()
    {
        if (!Document.CanRedo)
            return;
        _pages = Document.PageList;
        Go(Document.Redo, Document.Step + 1);
    }

    /// <summary>For a change that is made in the background: call it before.</summary>
    public void Prepare() => _pages = Document.PageList;

    /// <summary>The numbers are used again for other pages, so nothing may be looked up with the old ones.</summary>
    private void OnRenumbered(IReadOnlyList<PdfRef> before)
    {
        if (Window is { } window && !window.Dispatcher.CheckAccess())
        {
            window.Dispatcher.Invoke(() => OnRenumbered(before));
            return;
        }

        var now = Document.PageList;
        var marks = Marks.ToList();
        Marks.Clear();
        for (int i = 0; i < Math.Min(before.Count, now.Count); i++)
            if (marks.Find(mark => mark.Key == before[i]) is { Value: { } places })
                Marks[now[i]] = places;
        _pages = now;
    }

    private void OnChanged()
    {
        if (Window is { } window && !window.Dispatcher.CheckAccess())
        {
            window.Dispatcher.Invoke(OnChanged);
            return;
        }

        if (!_isGoing && PageNow is not null)
            _pageOfStep[Document.Step] = PageNow();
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
        _fieldsBefore = isSame && !_isTurning ? _fields ?? _fieldsBefore : [];
        _fields = null;
        // Turned pages have other pictures and sizes, as if all of them were new.
        Renderer.Changed(_isTurning ? [] : moved);
        Changed?.Invoke(isSame && !_isTurning ? null : moved ?? []);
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
