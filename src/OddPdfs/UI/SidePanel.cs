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
using Orientation = System.Windows.Controls.Orientation;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = Wpf.Ui.Controls.TextBox;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

internal enum PanelPart { Pages, Outline, Search, Notes }

/// <summary>Beside the pages: small pictures of them, the chapters, what the search found, and all notes.</summary>
internal sealed class SidePanel : Grid
{
    private const int MostRows = 400;

    private readonly OpenFile _file;
    private readonly Reader _reader;
    private readonly Dictionary<PanelPart, ToolButton> _tabs = [];
    private readonly Dictionary<PanelPart, FrameworkElement> _parts = [];
    private readonly StackPanel _outline = new() { Margin = new Thickness(8, 0, 8, 12) }, _found = new() { Margin = new Thickness(8, 4, 8, 12) }, _notes = new() { Margin = new Thickness(8, 0, 8, 12) };
    private readonly TextBox _wanted = new() { ClearButtonEnabled = false, FontSize = Sizes.Text };
    private readonly TextBlock _count = Ui.Text("", Sizes.SmallText, quiet: true);
    private readonly ToolButton _whole, _exact, _blackOut, _replace;
    private readonly TextBox _instead = new() { ClearButtonEnabled = false, FontSize = Sizes.Text };
    private readonly StackPanel _replacing = new() { Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed };
    private readonly System.Windows.Threading.DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private CancellationTokenSource? _searching;
    private Dictionary<int, List<IReadOnlyList<RectD>>> _hits = [];
    private readonly List<(int Page, int Index)> _order = [];
    private int _at = -1;
    private bool _outlineIsRead, _notesAreRead, _isActive;

    public PageGrid Pages { get; }

    public SidePanel(OpenFile file, Reader reader)
    {
        (_file, _reader) = (file, reader);
        Pages = new PageGrid(file, isPanel: true);
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());

        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 8, 8, 8) };
        void Tab(PanelPart part, string icon, string name)
        {
            var button = new ToolButton(icon, name, clicked: () => Show(part)) { Margin = new Thickness(0, 0, 4, 0) };
            _tabs[part] = button;
            tabs.Children.Add(button);
        }

        Tab(PanelPart.Pages, Icons.Pages, "Pages");
        Tab(PanelPart.Outline, Icons.Outline, "Chapters");
        Tab(PanelPart.Search, Icons.Search, "Search");
        Tab(PanelPart.Notes, Icons.Note, "Notes");
        Children.Add(tabs);

        _whole = new ToolButton(null, "Whole words", clicked: () => Toggle(_whole!)) { Margin = new Thickness(0, 0, 4, 4) };
        _exact = new ToolButton(null, "Match case", clicked: () => Toggle(_exact!)) { Margin = new Thickness(0, 0, 4, 4) };
        _blackOut = new ToolButton(null, "Mark all for black-out", clicked: MarkAll) { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 4, 4) };
        _replace = new ToolButton(null, "Replace", clicked: ToggleReplacing) { Margin = new Thickness(0, 0, 4, 4) };
        _instead.PlaceholderText = Ui.T("What to write instead");
        _instead.Named(Ui.T("What to write instead"));
        _instead.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            ReplaceOne();
        };
        _replacing.Children.Add(_instead);
        _replacing.Children.Add(new WrapPanel { Margin = new Thickness(0, 6, 0, 0), Children = { new ToolButton(null, "Replace this one", clicked: ReplaceOne) { Margin = new Thickness(0, 0, 4, 0) }, new ToolButton(null, "Replace all", clicked: () => ReplaceAllWanted?.Invoke(_wanted.Text.Trim(), _instead.Text, _whole.IsOn, _exact.IsOn)) } });
        _wanted.PlaceholderText = Ui.T("Find in the file");
        _wanted.Named(Ui.T("Find in the file"));
        AutomationProperties.SetLiveSetting(_count, AutomationLiveSetting.Polite);
        var arrows = WindowParts.Row(4, new ToolButton(Icons.Up, "Previous", "Shift+F3", () => Go(-1)), new ToolButton(Icons.Down, "Next", "F3", () => Go(1)));
        var line = new DockPanel { Margin = new Thickness(0, 6, 0, 4), Children = { arrows.Docked(Dock.Right), _count } };
        _count.VerticalAlignment = VerticalAlignment.Center;
        var head = new StackPanel { Margin = new Thickness(12, 0, 12, 0), Children = { _wanted, line, new WrapPanel { Children = { _whole, _exact, _replace, _blackOut } }, _replacing } };
        var search = new DockPanel { Children = { head.Docked(Dock.Top), Scrolling(_found) } };

        Add(PanelPart.Pages, Pages);
        var chapter = new ToolButton(Icons.Chapter, "Add a chapter", "Ctrl+B", () => AddChapter(), showText: true) { Margin = new Thickness(8, 0, 8, 8), HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        Add(PanelPart.Outline, new DockPanel { Children = { chapter.Docked(Dock.Top), Scrolling(_outline) } });
        Add(PanelPart.Search, search);
        Add(PanelPart.Notes, Scrolling(_notes));

        _wanted.TextChanged += (_, _) => { _typing.Stop(); _typing.Start(); };
        _wanted.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                if (_typing.IsEnabled)
                    Search();
                Go(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _wanted.Text = "";
                _reader.KeyTarget.Focus();
            }
        };
        _typing.Tick += (_, _) => Search();
        file.Changed += _ =>
        {
            (_outlineIsRead, _notesAreRead) = (false, false);
            if (_wanted.Text.Length > 0)
                Search(stay: true);
            Fill();
        };
        Show(PanelPart.Pages);
    }

    private static ScrollViewer Scrolling(UIElement content) => new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = content };

    private void Add(PanelPart part, FrameworkElement content)
    {
        content.Visibility = Visibility.Collapsed;
        _parts[part] = content;
        Children.Add(content.At(row: 1));
    }

    public PanelPart Part { get; private set; }

    /// <summary>Whether it can be seen, and so whether it needs pictures.</summary>
    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            Pages.IsActive = value && Part == PanelPart.Pages;
            Fill();
        }
    }

    public void Show(PanelPart part)
    {
        Part = part;
        foreach (var (which, button) in _tabs)
            button.IsOn = which == part;
        foreach (var (which, content) in _parts)
            content.Visibility = which == part ? Visibility.Visible : Visibility.Collapsed;
        Pages.IsActive = IsActive && part == PanelPart.Pages;
        Fill();
        if (part == PanelPart.Search)
        {
            UpdateLayout();
            _wanted.Focus();
            _wanted.SelectAll();
        }
    }

    private void Fill()
    {
        if (!IsActive)
            return;
        if (Part == PanelPart.Outline && !_outlineIsRead)
            ReadOutline();
        else if (Part == PanelPart.Notes && !_notesAreRead)
            _ = ReadNotesAsync();
    }

    private static TextBlock Empty(string text)
    {
        var block = Ui.Text(Ui.T(text), quiet: true);
        block.Margin = new Thickness(8, 4, 8, 0);
        return block;
    }

    // Chapters

    private void ReadOutline()
    {
        _outlineIsRead = true;
        _outline.Children.Clear();
        IReadOnlyList<OutlineItem> items = [];
        try
        {
            items = _file.Document.View.GetOutline();
        }
        catch (PdfFormatException ex)
        {
            AppDiagnostics.LogWarning("outline", ex.Message);
        }

        if (items.Count == 0)
            _outline.Children.Add(Empty("This file has no chapters yet. A chapter leads to a place in the file."));
        for (int i = 0; i < items.Count; i++)
            _outline.Children.Add(Chapter(items[i], [i], opened: items.Count == 1));
    }

    /// <summary>The chapters that are open, by their path. They stay so after a change.</summary>
    private readonly HashSet<string> _opened = [];

    /// <param name="path">See <see cref="Chapters"/>.</param>
    private FrameworkElement Chapter(OutlineItem item, int[] path, bool opened = false)
    {
        int depth = path.Length - 1;
        string key = string.Join('.', path);
        var title = Ui.Text(item.Title.Length > 0 ? item.Title : "–");
        var row = new DockPanel();
        if (item.Page >= 0)
        {
            var number = Ui.Text((item.Page + 1).ToString(System.Globalization.CultureInfo.CurrentCulture), Sizes.SmallText, quiet: true);
            number.Margin = new Thickness(8, 1, 0, 0);
            row.Children.Add(number.Docked(Dock.Right));
        }

        var all = new StackPanel();
        var line = new Grid { Margin = new Thickness(Math.Min(depth, 8) * 14, 0, 0, 0) };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        if (item.Children.Count > 0)
        {
            var below = new StackPanel { Visibility = Visibility.Collapsed };
            ToolButton? toggle = null;
            void Open()
            {
                bool open = below.Visibility != Visibility.Visible;
                // Made when they are looked at: some files have thousands.
                if (open && below.Children.Count == 0)
                    for (int i = 0; i < item.Children.Count; i++)
                        below.Children.Add(Chapter(item.Children[i], [.. path, i]));
                if (open)
                    _opened.Add(key);
                else
                    _opened.Remove(key);
                below.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                toggle!.IconOutline = open ? Icons.Down : Icons.Right;
            }

            toggle = new ToolButton(Icons.Right, "Show what is in this chapter", clicked: Open) { MinWidth = 20, Width = 20, Height = 24, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0) };
            line.Children.Add(toggle);
            all.Children.Add(line);
            all.Children.Add(below);
            if (opened || _opened.Contains(key))
                Open();
        }
        else
        {
            all.Children.Add(line);
        }

        row.Children.Add(title);
        var button = new RowButton(row, item.Title, () => Follow(item));
        button.MouseRightButtonUp += (_, e) => { e.Handled = true; ShowChapterMenu(button, item, path); };
        button.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.F2 or Key.Delete or Key.Apps))
                return;
            e.Handled = true;
            if (e.Key == Key.Apps)
                ShowChapterMenu(button, item, path);
            else if (e.Key == Key.F2)
                Rename(item, path);
            else
                DeleteChapter(path);
        };
        line.Children.Add(button.At(column: 1));
        return all;
    }

    private void ShowChapterMenu(UIElement from, OutlineItem item, int[] path)
    {
        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = from };
        void Add(string name, Action act, string? key = null) => menu.Items.Add(FileView.Entry(name, act, key));
        Add("Rename...", () => Rename(item, path), "F2");
        Add("Add a chapter in it...", () => AddChapter(path));
        Add("Let it lead to where I am", () => AimHere(path));
        menu.Items.Add(new Separator());
        Add("Move up", () => Move(path, ChapterMove.Up));
        Add("Move down", () => Move(path, ChapterMove.Down));
        Add("Move into the one above", () => Move(path, ChapterMove.In));
        Add("Move out", () => Move(path, ChapterMove.Out));
        menu.Items.Add(new Separator());
        Add("Delete chapter", () => DeleteChapter(path), "Del");
        LocalizationService.ApplyTo(menu);
        menu.IsOpen = true;
    }

    /// <summary>A new chapter for the place where someone is.</summary>
    /// <param name="inside">The chapter that it is a part of.</param>
    public void AddChapter(int[]? inside = null)
    {
        if (!_file.MayStart(Rights.Change))
            return;
        var (page, y, words) = _reader.PlaceForChapter();
        if (TextDialog.Ask(_file.Window, "New chapter", "Name", words.Length > 0 ? words : Ui.T("Page {0}", page + 1)) is not { Length: > 0 } name)
            return;
        var shape = _file.Document.View.GetShape(page);
        var outline = _file.Document.View.GetOutline();
        if (inside is not null)
            _opened.Add(string.Join('.', inside));
        Edit("Add a chapter", (edit, pages) =>
        {
            if (inside is null)
                Chapters.AddInOrder(edit, outline, name, pages[page], page, shape, y);
            else
                Chapters.Add(edit, name, pages[page], shape, y, inside, isInside: true);
        });
        Show(PanelPart.Outline);
    }

    private void Edit(string name, Action<PdfFile.Edit, IReadOnlyList<PdfRef>> change) => _file.Edit(name, change);

    private void Rename(OutlineItem item, int[] path)
    {
        if (_file.MayStart(Rights.Change) && TextDialog.Ask(_file.Window, "Rename chapter", "Name", item.Title) is { Length: > 0 } name && name != item.Title)
            Edit("Rename chapter", (edit, _) => Chapters.Rename(edit, path, name));
    }

    private void AimHere(int[] path)
    {
        var (page, y, _) = _reader.PlaceForChapter();
        var shape = _file.Document.View.GetShape(page);
        Edit("Move chapter", (edit, pages) => Chapters.Aim(edit, path, pages[page], shape, y));
    }

    private void Move(int[] path, ChapterMove where)
    {
        _opened.Clear();
        Edit("Move chapter", (edit, _) =>
        {
            var to = Chapters.Move(edit, path, where);
            for (int i = 1; to is not null && i < to.Count; i++)
                _opened.Add(string.Join('.', to.Take(i)));
        });
    }

    // Undo brings it back, so nothing is asked.
    private void DeleteChapter(int[] path) => Edit("Delete chapter", (edit, _) => Chapters.Delete(edit, path));

    private void Follow(OutlineItem item)
    {
        if (item.Page >= 0)
            _reader.JumpTo(item.Page, item.Y is { } y ? Math.Clamp(y / Math.Max(1, _file.Document.View.GetSize(item.Page).Height), 0, 1) : 0);
        else if (item.Address is { } address)
            Ui.OpenAddress(address);
    }

    // Searching

    private void Toggle(ToolButton button)
    {
        button.IsOn = !button.IsOn;
        Search();
    }

    public void Find(string text)
    {
        Show(PanelPart.Search);
        if (text.Length > 0 && text.Length < 200 && !text.Contains('\n'))
            _wanted.Text = text;
        _wanted.SelectAll();
    }

    /// <summary>Find, instead, whole words, match case.</summary>
    public event Action<string, string, bool, bool>? ReplaceAllWanted;

    /// <summary>For Ctrl+Shift+H, and for the button.</summary>
    public void ShowReplacing()
    {
        Show(PanelPart.Search);
        if (!_replace.IsOn)
            ToggleReplacing();
        (_wanted.Text.Length > 0 ? _instead : _wanted).Focus();
    }

    private void ToggleReplacing()
    {
        _replace.IsOn = !_replace.IsOn;
        _replacing.Visibility = _replace.IsOn ? Visibility.Visible : Visibility.Collapsed;
        if (_replace.IsOn)
            _instead.Focus();
    }

    private void ReplaceOne()
    {
        if (_typing.IsEnabled)
            Search();
        if (_order.Count == 0)
            return;
        if (_at < 0)
        {
            Go(1);
            return;
        }

        var (page, index) = _order[_at];
        var middle = _hits[page][index][0].Middle;
        string wanted = _wanted.Text.Trim(), instead = _instead.Text;
        var line = _file.Document.GetTextLines(page).Where(line => line.Area.Grow(1).Contains(middle)).MinBy(line => line.Area.Width * line.Area.Height);
        var places = line is null ? [] : new PageText(line.Text, new RectD[line.Text.Length]).Find(wanted, _whole.IsOn, _exact.IsOn);
        // Which of them it is, when a line has it more than once.
        int which = line is null ? -1 : _hits[page].Take(index).Count(hit => line.Area.Grow(1).Contains(hit[0].Middle));
        if (line is null || which >= places.Count)
        {
            Question.Tell(_file.Window, "The text stays as it was", Ui.T("This place goes over two lines, or is not a part of the page. Use the tool for changing text."));
            return;
        }

        var (start, length) = places[which];
        // The next one is at the same place of the list, unless the new text has it too.
        _goOnAt = (page, index + new PageText(instead, new RectD[instead.Length]).Find(wanted, _whole.IsOn, _exact.IsOn).Count);
        if (!_file.ChangeText([(page, line, line.Text[..start] + instead + line.Text[(start + length)..])]))
            _goOnAt = null;
    }

    private (int Page, int Index)? _goOnAt;

    private void Search(bool stay = false)
    {
        _typing.Stop();
        _searching?.Cancel();
        _hits = [];
        _order.Clear();
        _at = -1;
        _found.Children.Clear();
        _reader.ShowHits(_hits);
        _blackOut.Visibility = Visibility.Collapsed;
        string wanted = _wanted.Text.Trim();
        if (wanted.Length == 0)
        {
            _count.Text = "";
            return;
        }

        _searching = new CancellationTokenSource();
        _ = SearchAsync(wanted, _whole.IsOn, _exact.IsOn, stay, _searching.Token);
    }

    private async Task SearchAsync(string wanted, bool whole, bool exact, bool stay, CancellationToken stop)
    {
        _count.Text = Ui.T("Searching...");
        int count = _file.PageCount, done = 0;
        // After one was replaced, it goes on with the next.
        var first = _goOnAt ?? (_reader.CurrentPage, 0);
        bool hasGone = stay && _goOnAt is null;
        _goOnAt = null;
        while (done < count)
        {
            int from = done;
            var view = _file.Document.View;
            List<(int Page, List<(IReadOnlyList<RectD> Areas, string Around, int At, int Length)> Hits)> some;
            try
            {
                some = await Task.Run(() =>
                {
                    var list = new List<(int, List<(IReadOnlyList<RectD>, string, int, int)>)>();
                    var until = Environment.TickCount64 + 80;
                    while (done < count && Environment.TickCount64 < until && !stop.IsCancellationRequested)
                    {
                        int page = done++;
                        var text = view.GetText(page);
                        var hits = text.Find(wanted, whole, exact);
                        if (hits.Count > 0)
                            list.Add((page, [.. hits.Select(hit => Describe(text, hit.Start, hit.Length))]));
                    }

                    return list;
                }, CancellationToken.None);
            }
            catch (ObjectDisposedException)
            {
                return; // The file was changed, and the search started again.
            }

            if (stop.IsCancellationRequested)
                return;
            foreach (var (page, hits) in some)
            {
                _hits[page] = [.. hits.Select(hit => hit.Areas)];
                for (int i = 0; i < hits.Count; i++)
                {
                    _order.Add((page, i));
                    if (_found.Children.Count < MostRows)
                        AddRow(page, i, hits[i].Around, hits[i].At, hits[i].Length);
                }
            }

            if (some.Count > 0)
            {
                _reader.ShowHits(_hits);
                // The first one from where someone is.
                if (!hasGone && _order.FindIndex(hit => hit.CompareTo(first) >= 0) is >= 0 and var next)
                {
                    hasGone = true;
                    GoTo(next);
                }
                else if (_at >= 0)
                {
                    _reader.ShowHit(_order[_at].Page, _order[_at].Index);
                }
            }

            ShowCount(done < count);
        }

        if (!hasGone && _order.Count > 0)
            GoTo(0);

        _blackOut.Visibility = _order.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static (IReadOnlyList<RectD>, string, int, int) Describe(PageText text, int start, int length)
    {
        const int room = 24, after = 60;
        int from = Math.Max(0, start - room), to = Math.Min(text.Text.Length, start + length + after);
        // Not in the middle of a word.
        while (from > 0 && from < start && !char.IsWhiteSpace(text.Text[from - 1]))
            from++;
        // The end of a line can be two characters, and is one space here.
        string before = OnOneLine(text.Text[from..start]), word = OnOneLine(text.Text[start..(start + length)]);
        return (text.LinesOf(start, length), before + word + OnOneLine(text.Text[(start + length)..to]), before.Length, word.Length);
    }

    private static string OnOneLine(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");

    private void AddRow(int page, int index, string around, int at, int length)
    {
        var text = Ui.Text("");
        text.Inlines.Add(new System.Windows.Documents.Run(around[..at]));
        text.Inlines.Add(new System.Windows.Documents.Run(around.Substring(at, Math.Min(length, around.Length - at))) { FontWeight = FontWeights.SemiBold });
        text.Inlines.Add(new System.Windows.Documents.Run(around[Math.Min(around.Length, at + length)..]));
        // Two lines, and no part of a third: every system has its own height for a line.
        text.LineHeight = 18;
        LocalizationService.SetIsLeftToRight(text, true);
        var number = Ui.Text((page + 1).ToString(System.Globalization.CultureInfo.CurrentCulture), Sizes.SmallText, quiet: true);
        number.Margin = new Thickness(8, 1, 0, 0);
        int row = _order.Count - 1;
        _found.Children.Add(new RowButton(new DockPanel { Children = { number.Docked(Dock.Right), new Border { MaxHeight = 36, ClipToBounds = true, Child = text } } }, Ui.T("Page {0}", page + 1) + ": " + around, () => GoTo(row)));
    }

    private void ShowCount(bool goesOn)
    {
        string count = _order.Count == 0 ? goesOn ? Ui.T("Searching...") : Ui.T("Nothing found") : _at >= 0 ? Ui.T("{0} of {1}", _at + 1, _order.Count) : Ui.Count(_order.Count, "1 found", "{0} found");
        if (_order.Count == 0 && !goesOn && _file.PageCount > 0 && IsScan())
            count = Ui.T("Nothing found. These pages are pictures: make them searchable first, in the menu.");
        _count.Text = count;
    }

    /// <summary>Whether there is no text at all to search, as far as one can tell from a few pages.</summary>
    private bool IsScan() => Enumerable.Range(0, Math.Min(3, _file.PageCount)).All(page => _file.Renderer.TextOf(page).Text.Trim().Length == 0);

    public void Go(int by)
    {
        if (_order.Count == 0)
        {
            if (Part != PanelPart.Search)
                Show(PanelPart.Search);
            return;
        }

        GoTo(_at < 0 ? by > 0 ? 0 : _order.Count - 1 : (_at + by + _order.Count) % _order.Count);
    }

    private void GoTo(int row)
    {
        if (row >= _order.Count)
            return;
        if (_at >= 0 && _at < _found.Children.Count)
            ((RowButton)_found.Children[_at]).IsOn = false;
        _at = row;
        _reader.ShowHit(_order[row].Page, _order[row].Index);
        if (row < _found.Children.Count)
        {
            var button = (RowButton)_found.Children[row];
            button.IsOn = true;
            button.BringIntoView();
        }

        ShowCount(false);
    }

    private void MarkAll()
    {
        foreach (var (page, hits) in _hits)
            _file.AddMarks(page, hits.SelectMany(areas => areas).Select(area => area.Grow(0.5)));
        _reader.Tool = Tool.BlackOut;
    }

    // Notes

    private async Task ReadNotesAsync()
    {
        _notesAreRead = true;
        _notes.Children.Clear();
        int version = _file.Renderer.Version;
        var document = _file.Document;
        var found = new List<Note>();
        try
        {
            found = await Task.Run(() =>
            {
                var all = new List<Note>();
                for (int page = 0; page < document.View.PageCount && all.Count < MostRows; page++)
                    all.AddRange(document.GetNotes(page).Where(note => note.Kind != NoteKind.Other));
                return all;
            });
        }
        catch (Exception ex) when (ex is PdfFormatException or ObjectDisposedException)
        {
            AppDiagnostics.LogWarning("notes.list", ex.Message);
        }

        if (version != _file.Renderer.Version)
            return;
        if (found.Count == 0)
            _notes.Children.Add(Empty("Nothing has been marked or written on these pages yet."));
        int last = -1;
        foreach (var note in found)
        {
            if (note.Page != last)
            {
                last = note.Page;
                var page = Ui.Text(Ui.T("Page {0}", last + 1), Sizes.SmallText, quiet: true);
                page.Margin = new Thickness(8, _notes.Children.Count == 0 ? 0 : 10, 0, 2);
                _notes.Children.Add(page);
            }

            var (icon, name) = Describe(note.Kind);
            string text = note.Text.Length > 0 ? note.Text : Ui.T(name);
            var words = Ui.Text(text.Length > 200 ? text[..200] + "…" : text);
            var picture = new IconView(icon, 16) { Margin = new Thickness(0, 2, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            var lines = new StackPanel { Children = { words } };
            if (note.Author.Length > 0)
                lines.Children.Add(Ui.Text(note.Author, Sizes.SmallText, quiet: true));
            var content = new DockPanel { Children = { picture.Docked(Dock.Left), lines } };
            _notes.Children.Add(new RowButton(content, Ui.T(name) + ": " + text, () =>
            {
                _reader.Tool = Tool.Select;
                _reader.Reveal(note.Page, note.Area);
                _reader.SelectNote(_file.NotesOf(note.Page).FirstOrDefault(other => other.Reference == note.Reference));
            }));
        }
    }

    internal static (string Icon, string Name) Describe(NoteKind kind) => kind switch
    {
        NoteKind.Highlight => (Icons.Highlight, "Highlight"),
        NoteKind.Underline => (Icons.Underline, "Underline"),
        NoteKind.StrikeOut => (Icons.Strike, "Strike out"),
        NoteKind.Ink => (Icons.Pen, "Drawing"),
        NoteKind.Text => (Icons.Text, "Text"),
        NoteKind.Picture => (Icons.Picture, "Picture"),
        NoteKind.Rectangle => (Icons.Rectangle, "Rectangle"),
        NoteKind.Oval => (Icons.Oval, "Oval"),
        NoteKind.Line => (Icons.Line, "Line"),
        NoteKind.Arrow => (Icons.Arrow, "Arrow"),
        _ => (Icons.Note, "Note"),
    };

    public void LookChanged() => Pages.LookChanged();
}
