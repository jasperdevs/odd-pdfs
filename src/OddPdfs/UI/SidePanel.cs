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
    private readonly StackPanel _outline = new() { Margin = new Thickness(8, 0, 8, 12) }, _notes = new() { Margin = new Thickness(8, 0, 8, 12) };
    private readonly TextBox _wanted = new() { ClearButtonEnabled = false, FontSize = Sizes.Text };
    private readonly TextBlock _count = Ui.Text("", Sizes.SmallText, quiet: true);
    private readonly ToolButton _whole, _exact, _blackOut, _replace;
    private readonly TextBox _instead = new() { ClearButtonEnabled = false, FontSize = Sizes.Text };
    private readonly StackPanel _replacing = new() { Margin = new Thickness(0, 4, 0, 4), Visibility = Visibility.Collapsed };
    private readonly System.Windows.Threading.DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private CancellationTokenSource? _searching;
    private readonly LongList _found;
    private FileWords _words;
    private Dictionary<int, IReadOnlyList<(int Start, int Length)>> _hits = [];
    // Until all pages are searched, null.
    private string? _isFoundIn;
    private readonly List<(int Page, int Index)> _order = [];
    private int _at = -1;
    private bool _outlineIsRead, _notesAreRead, _isActive;

    public PageGrid Pages { get; }

    public SidePanel(OpenFile file, Reader reader)
    {
        (_file, _reader) = (file, reader);
        _words = new FileWords(file.Document.View, file.PageCount);
        _found = new LongList(50, Row);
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

        _whole = new ToolButton(null, "Whole words", clicked: () => Toggle(_whole!)) { HasFrame = true, Margin = new Thickness(0, 0, 4, 4) };
        _exact = new ToolButton(null, "Match case", clicked: () => Toggle(_exact!)) { HasFrame = true, Margin = new Thickness(0, 0, 4, 4) };
        _blackOut = new ToolButton(null, "Mark all for black-out", clicked: () => Marking = MarkAllAsync()) { HasFrame = true, IsEnabled = false, Margin = new Thickness(0, 0, 4, 4) };
        _replace = new ToolButton(null, "Replace", clicked: ToggleReplacing) { HasFrame = true, Margin = new Thickness(0, 0, 4, 4) };
        _instead.PlaceholderText = Ui.T("What to write instead");
        _instead.Named(Ui.T("What to write instead"));
        _instead.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.Shift)
            {
                e.Handled = true;
                _wanted.Focus();
                return;
            }

            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                LeaveSearch();
                return;
            }

            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            ReplaceOne();
        };
        _replacing.Children.Add(_instead);
        _replacing.Children.Add(new WrapPanel { Margin = new Thickness(0, 6, 0, 0), Children = { new ToolButton(null, "Replace this one", clicked: ReplaceOne) { HasFrame = true, Margin = new Thickness(0, 0, 8, 6) }, new ToolButton(null, "Replace all", clicked: () => ReplaceAllWanted?.Invoke(_wanted.Text.Trim(), _instead.Text, _whole.IsOn, _exact.IsOn)) { HasFrame = true, Margin = new Thickness(0, 0, 0, 6) } } });
        _wanted.PlaceholderText = Ui.T("Find in the file");
        _wanted.Named(Ui.T("Find in the file"));
        AutomationProperties.SetLiveSetting(_count, AutomationLiveSetting.Polite);
        var arrows = WindowParts.Row(4, new ToolButton(Icons.Up, "Previous", "Shift+F3", () => Go(-1)), new ToolButton(Icons.Down, "Next", "F3", () => Go(1)));
        var line = new DockPanel { Margin = new Thickness(0, 6, 0, 4), Children = { arrows.Docked(Dock.Right), _count } };
        _count.VerticalAlignment = VerticalAlignment.Center;
        var head = new StackPanel { Margin = new Thickness(12, 0, 12, 6), Children = { _wanted, line, new WrapPanel { Children = { _whole, _exact, _replace, _blackOut } }, _replacing } };
        var search = new DockPanel { Children = { head.Docked(Dock.Top), _found } };

        Add(PanelPart.Pages, Pages);
        var chapter = new ToolButton(Icons.Chapter, "Add a chapter", "Ctrl+B", () => AddChapter(), showText: true) { Margin = new Thickness(8, 0, 8, 8), HorizontalAlignment = System.Windows.HorizontalAlignment.Left };
        _outlineScroll = Scrolling(new Grid { Children = { _outline, _dropMark } });
        Add(PanelPart.Outline, new DockPanel { Children = { chapter.Docked(Dock.Top), _outlineScroll } });
        Add(PanelPart.Search, search);
        var next = WindowParts.Row(0, new ToolButton(Icons.Up, "Previous note", null, () => GoToNote(-1)), new ToolButton(Icons.Down, "Next note", null, () => GoToNote(1)), new ToolButton(Icons.Delete, "Delete all notes", null, () => AllNotesUnwanted?.Invoke()));
        // Whoever goes through the list and deletes one wants the next one then.
        _reader.NoteDeleted += note => _nextNote = IsActive && Part == PanelPart.Notes && note.Reference == _atNote ? _noteRows.FindIndex(one => one.Note.Reference == note.Reference) : -1;
        _noteCount.VerticalAlignment = VerticalAlignment.Center;
        _noteHead = new DockPanel { Margin = new Thickness(16, 0, 12, 4), Visibility = Visibility.Collapsed, Children = { next.Docked(Dock.Right), _noteCount } };
        Add(PanelPart.Notes, new DockPanel { Children = { _noteHead.Docked(Dock.Top), Scrolling(_notes) } });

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
            else if (e.Key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None && _replace.IsOn)
            {
                // What to write instead is next, and not the buttons that are between the two.
                e.Handled = true;
                _instead.Focus();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                LeaveSearch();
            }
        };
        _typing.Tick += (_, _) => Search();
        file.Changed += _ =>
        {
            (_outlineIsRead, _notesAreRead) = (false, false);
            _words.Dispose();
            _words = new FileWords(_file.Document.View, _file.PageCount);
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
            _reader.ShowsHits = value && Part == PanelPart.Search;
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
        _reader.ShowsHits = IsActive && part == PanelPart.Search;
        Fill();
        if (part == PanelPart.Search)
        {
            _words.Prepare(_reader.CurrentPage);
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
        _chapterRows.Clear();
        _dropMark.Visibility = Visibility.Collapsed;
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
        {
            _outline.Children.Add(Empty("This file has no chapters yet. A chapter leads to a place in the file."));
            _outline.Children.Add(new ToolButton(null, "Make chapters from the headings", clicked: () => ChaptersWanted?.Invoke()) { HasFrame = true, Margin = new Thickness(8, 12, 8, 0), HorizontalAlignment = System.Windows.HorizontalAlignment.Left });
        }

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
        var button = new RowButton(row, item.Title, () => Follow(item))
        {
            TakesKeys = true,
            Carried = (_, isLetGo) => Carry(path, isLetGo),
        };
        _chapterRows.Add((button, path));
        button.MouseRightButtonUp += (_, e) => { e.Handled = true; ShowChapterMenu(button, item, path); };
        button.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && button.IsCarried)
            {
                e.Handled = true;
                button.StopCarrying();
                _dropMark.Visibility = Visibility.Collapsed;
            }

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
        void Add(string name, Action act, string? key = null, bool isEnabled = true) => menu.Items.Add(FileView.Entry(name, act, key, isEnabled));
        var beside = _file.Document.View.GetOutline();
        foreach (int index in path.SkipLast(1))
            beside = beside[index].Children;
        Add("Rename...", () => Rename(item, path), "F2");
        Add("Add a chapter in it...", () => AddChapter(path));
        Add("Let it lead to where I am", () => AimHere(path));
        menu.Items.Add(new Separator());
        Add("Move up", () => Move(path, ChapterMove.Up), isEnabled: path[^1] > 0);
        Add("Move down", () => Move(path, ChapterMove.Down), isEnabled: path[^1] + 1 < beside.Count);
        Add("Move into the one above", () => Move(path, ChapterMove.In), isEnabled: path[^1] > 0);
        Add("Move out", () => Move(path, ChapterMove.Out), isEnabled: path.Length > 1);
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

    // Moving chapters with the mouse

    private readonly List<(RowButton Row, int[] Path)> _chapterRows = [];
    private ScrollViewer _outlineScroll = null!;

    /// <summary>A line between two chapters, or a frame around the one that it goes into.</summary>
    private readonly Border _dropMark = new() { Visibility = Visibility.Collapsed, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(ToolButton.ControlRadius) };

    private void Carry(int[] path, bool isLetGo)
    {
        double y = Mouse.GetPosition(_outlineScroll).Y;
        if (!isLetGo && (y < 16 || y > _outlineScroll.ActualHeight - 16))
            _outlineScroll.ScrollToVerticalOffset(_outlineScroll.VerticalOffset + (y < 16 ? -12 : 12));

        var target = PlaceFor(path);
        if (target is not { } to)
        {
            _dropMark.Visibility = Visibility.Collapsed;
            return;
        }

        if (isLetGo)
        {
            _dropMark.Visibility = Visibility.Collapsed;
            MoveChapter(path, to.Path, to.Place);
            return;
        }

        var row = to.Row;
        var corner = row.TranslatePoint(new System.Windows.Point(0, 0), _outline);
        bool isInside = to.Place == ChapterPlace.Inside;
        double top = to.Place == ChapterPlace.Behind ? corner.Y + row.ActualHeight - 1 : corner.Y - (isInside ? 0 : 1);
        _dropMark.Margin = new Thickness(corner.X + _outline.Margin.Left, Math.Max(0, top + _outline.Margin.Top), _outline.Margin.Right, 0);
        _dropMark.Height = isInside ? row.ActualHeight : 2;
        _dropMark.BorderThickness = new Thickness(isInside ? 2 : 0);
        _dropMark.SetResourceReference(Border.BorderBrushProperty, "AccentFillColorDefaultBrush");
        if (isInside)
            _dropMark.Background = null;
        else
            _dropMark.SetResourceReference(Border.BackgroundProperty, "AccentFillColorDefaultBrush");
        _dropMark.Visibility = Visibility.Visible;
    }

    /// <summary>Where the chapter goes when the mouse is let go here. The middle of a row means into that chapter.</summary>
    private (RowButton Row, int[] Path, ChapterPlace Place)? PlaceFor(int[] moved)
    {
        (RowButton Row, int[] Path)? nearest = null;
        double distance = double.MaxValue, at = 0;
        foreach (var (row, path) in _chapterRows)
        {
            if (!row.IsVisible || row.ActualHeight <= 0)
                continue;
            double y = Mouse.GetPosition(row).Y;
            double away = Math.Max(0, Math.Max(-y, y - row.ActualHeight));
            if (away < distance)
                (nearest, distance, at) = ((row, path), away, y / row.ActualHeight);
        }

        if (nearest is not { } found || found.Path.Length >= moved.Length && found.Path.Take(moved.Length).SequenceEqual(moved))
            return null;
        // Below an open chapter comes the first one in it.
        bool isOpen = _opened.Contains(string.Join('.', found.Path));
        var place = at < 0.3 ? ChapterPlace.Before : at > 0.7 && !isOpen ? ChapterPlace.Behind : ChapterPlace.Inside;
        // It is there already.
        int off = found.Path[^1] - moved[^1];
        if (found.Path.Length == moved.Length && found.Path.Take(moved.Length - 1).SequenceEqual(moved.Take(moved.Length - 1)) && (off, place) is (1, ChapterPlace.Before) or (-1, ChapterPlace.Behind))
            return null;
        return (found.Row, found.Path, place);
    }

    private void MoveChapter(int[] path, int[] other, ChapterPlace place)
    {
        if (!_file.MayStart(Rights.Change))
            return;
        Edit("Move chapter", (edit, _) =>
        {
            if (Chapters.MoveTo(edit, path, other, place) is not { } to)
                return;
            _opened.Clear();
            for (int i = 1; i < to.Count; i++)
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

    /// <summary>What was found last is selected then, so that it can be copied or marked with the keys.</summary>
    private void LeaveSearch()
    {
        _reader.SelectHit();
        _wanted.Text = "";
        _reader.KeyTarget.Focus();
    }

    private void ToggleReplacing()
    {
        _replace.IsOn = !_replace.IsOn;
        _replacing.Visibility = _replace.IsOn ? Visibility.Visible : Visibility.Collapsed;
        // Beside "Replace all" it would be hit by mistake.
        _blackOut.Visibility = _replace.IsOn ? Visibility.Collapsed : Visibility.Visible;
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
        var text = _file.Renderer.TextOf(page);
        PointD MiddleOf((int Start, int Length) hit) => text.LinesOf(hit.Start, hit.Length) is [var line, ..] ? line.Middle : default;
        var middle = MiddleOf(_hits[page][index]);
        string wanted = _wanted.Text.Trim(), instead = _instead.Text;
        var line = _file.Document.GetTextLines(page).Where(line => line.Area.Grow(1).Contains(middle)).MinBy(line => line.Area.Width * line.Area.Height);
        var places = line is null ? [] : new PageText(line.Text, new RectD[line.Text.Length]).Find(wanted, _whole.IsOn, _exact.IsOn);
        // Which of them it is, when a line has it more than once.
        int which = line is null ? -1 : _hits[page].Take(index).Count(hit => line.Area.Grow(1).Contains(MiddleOf(hit)));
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
        _isFoundIn = null;
        _found.Clear();
        _reader.ShowHits(_hits);
        _blackOut.IsEnabled = false;
        string wanted = _wanted.Text.Trim();
        if (wanted.Length == 0)
        {
            _count.Text = "";
            return;
        }

        _searching = new CancellationTokenSource();
        _ = SearchAsync(wanted, _whole.IsOn, _exact.IsOn, stay, _searching.Token);
    }

    /// <summary>Begins at the page that is read, goes on to the end, and then from the beginning. So the nearest are there at once.</summary>
    private async Task SearchAsync(string wanted, bool whole, bool exact, bool stay, CancellationToken stop)
    {
        var words = _words;
        int count = words.Count, done = 0, before = 0;
        // After one was replaced, it goes on with the next.
        var first = _goOnAt ?? (_reader.CurrentPage, 0);
        int start = Math.Clamp(first.Page, 0, Math.Max(0, count - 1));
        bool hasGone = stay && _goOnAt is null;
        _goOnAt = null;
        ShowCount(0);
        while (done < count)
        {
            List<(int Page, IReadOnlyList<(int Start, int Length)> Hits)> some;
            int from = done;
            try
            {
                some = await Task.Run(() =>
                {
                    var list = new List<(int, IReadOnlyList<(int, int)>)>();
                    // The first ones right away, and later not so often that the window has no time for anything else.
                    var until = Environment.TickCount64 + (from == 0 ? 25 : 120);
                    while (done < count && Environment.TickCount64 < until && !stop.IsCancellationRequested)
                    {
                        int page = (start + done++) % count;
                        // The same line for both halves of the list, because one goes below and the other above.
                        if (page == 0 && done > 1 && list.Count > 0)
                        {
                            done--;
                            break;
                        }

                        var hits = new PageText(words.Of(page), []).Find(wanted, whole, exact);
                        if (hits.Count > 0)
                            list.Add((page, hits));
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
            var rows = new List<(int, int)>();
            foreach (var (page, hits) in some)
            {
                _hits[page] = hits;
                for (int i = 0; i < hits.Count; i++)
                    rows.Add((page, i));
            }

            if (some.Count > 0)
            {
                bool isBefore = some[0].Page < start;
                _order.InsertRange(isBefore ? before : _order.Count, rows);
                if (isBefore)
                {
                    before += rows.Count;
                    if (_at >= 0)
                        _at += rows.Count;
                }

                _found.Resize(_order.Count, isBefore ? rows.Count : 0);
                _reader.HitsCame(some.Select(one => one.Page));
                // The first one from where someone is.
                if (!hasGone && _order.FindIndex(hit => hit.CompareTo(first) >= 0) is >= 0 and var next)
                {
                    hasGone = true;
                    GoTo(next);
                }
            }

            ShowCount((double)done / count);
        }

        _isFoundIn = wanted;
        if (!hasGone && _order.Count > 0)
            GoTo(0);
        ShowCount(1);
        _blackOut.IsEnabled = _order.Count > 0;
    }

    /// <summary>One of the places that were found, with the words around it.</summary>
    private ToolButton Row(int number)
    {
        const int room = 24, after = 60;
        var (page, index) = _order[number];
        var (start, length) = _hits[page][index];
        string all = _words.Of(page);
        int from = Math.Max(0, start - room), to = Math.Min(all.Length, start + length + after);
        // Not in the middle of a word.
        while (from > 0 && from < start && !char.IsWhiteSpace(all[from - 1]))
            from++;
        // The end of a line can be two characters, and is one space here.
        string before = OnOneLine(all[from..start]).TrimStart(), word = OnOneLine(all[start..(start + length)]), rest = OnOneLine(all[(start + length)..to]);
        var text = Ui.Text("");
        text.Inlines.Add(new System.Windows.Documents.Run(before));
        text.Inlines.Add(new System.Windows.Documents.Run(word) { FontWeight = FontWeights.SemiBold });
        text.Inlines.Add(new System.Windows.Documents.Run(rest));
        // Two lines, and no part of a third: every system has its own height for a line.
        text.LineHeight = 18;
        LocalizationService.SetIsLeftToRight(text, true);
        var where = Ui.Text((page + 1).ToString(System.Globalization.CultureInfo.CurrentCulture), Sizes.SmallText, quiet: true);
        where.Margin = new Thickness(8, 1, 0, 0);
        return new RowButton(new DockPanel { Children = { where.Docked(Dock.Right), new Border { MaxHeight = 36, ClipToBounds = true, Child = text } } }, Ui.T("Page {0}", page + 1) + ": " + before + word + rest, () => GoToHit(page, index));
    }

    private static string OnOneLine(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ");

    private double _searched = 1;

    /// <param name="searched">How much of the file, up to 1.</param>
    private void ShowCount(double? searched = null)
    {
        _searched = searched ?? _searched;
        int percent = (int)(_searched * 100);
        string N(int number) => number.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
        _count.Text = (_order.Count, _searched < 1) switch
        {
            (0, true) => percent == 0 ? Ui.T("Searching...") : Ui.T("Searching... {0}%", percent),
            (0, _) when _file.PageCount > 0 && IsScan() => Ui.T("Nothing found. These pages are pictures: make them searchable first, in the menu."),
            (0, _) => Ui.T("Nothing found"),
            (_, true) => Ui.T("{0} found so far, still searching... {1}%", N(_order.Count), percent),
            _ => _at >= 0 ? Ui.T("{0} of {1}", N(_at + 1), N(_order.Count)) : _order.Count == 1 ? Ui.T("1 found") : Ui.T("{0} found", N(_order.Count))
        };
    }

    /// <summary>Whether there is no text at all to search, as far as one can tell from a few pages.</summary>
    private bool IsScan() => Enumerable.Range(0, Math.Min(3, _file.PageCount)).All(page => _file.Renderer.TextOf(page).Text.Trim().Length == 0);

    /// <summary>What was found, for tests: how many, which one is shown, and whether all pages were searched.</summary>
    internal (int Count, int At, bool IsDone, string Says, LongList List) Result => (_order.Count, _at, _isFoundIn == _wanted.Text.Trim(), _count.Text, _found);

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

    // Its place in the list can be another one by now.
    private void GoToHit(int page, int index) => GoTo(_order.BinarySearch((page, index)));

    private void GoTo(int row)
    {
        if (row < 0 || row >= _order.Count)
            return;
        _at = row;
        _reader.ShowHit(_order[row].Page, _order[row].Index);
        _found.Choose(row);
        ShowCount();
    }

    /// <summary>Done as soon as all places are marked for black-out.</summary>
    internal Task Marking { get; private set; } = Task.CompletedTask;

    private async Task MarkAllAsync()
    {
        _blackOut.IsEnabled = false;
        var (hits, view) = (_hits, _file.Document.View);
        try
        {
            // In a long file this takes a while, because the place of every letter is needed.
            var places = await Task.Run(() => hits.Select(page => (page.Key, Areas: AreasOn(view.GetAllText(page.Key), page.Value))).ToList());
            if (view != _file.Document.View)
                return;
            foreach (var (page, areas) in places)
                _file.AddMarks(page, areas);
            _reader.Tool = Tool.BlackOut;
        }
        catch (ObjectDisposedException)
        {
            // The file was changed meanwhile, and the search starts again.
        }
        finally
        {
            _blackOut.IsEnabled = _isFoundIn is not null && _order.Count > 0;
        }

        static List<RectD> AreasOn(PageText text, IReadOnlyList<(int Start, int Length)> hits) => [.. hits.SelectMany(hit => text.LinesOf(hit.Start, hit.Length)).Select(area => area.Grow(0.5))];
    }

    // Notes

    private readonly TextBlock _noteCount = Ui.Text("", Sizes.SmallText, quiet: true);
    private readonly DockPanel _noteHead;
    private readonly List<(Note Note, RowButton Row)> _noteRows = [];
    private PdfRef? _atNote;

    private void GoToNote(int by)
    {
        if (_noteRows.Count == 0)
            return;
        int at = _noteRows.FindIndex(one => one.Note.Reference == _atNote);
        // The first time it begins at the page that is read.
        if (at < 0)
            at = by > 0 ? Math.Max(0, _noteRows.FindIndex(one => one.Note.Page >= _reader.CurrentPage)) : _noteRows.FindLastIndex(one => one.Note.Page <= _reader.CurrentPage) is >= 0 and var last ? last : _noteRows.Count - 1;
        else
            at = (at + by + _noteRows.Count) % _noteRows.Count;
        ShowNote(_noteRows[at].Note);
    }

    private void ShowNote(Note note)
    {
        _reader.Tool = Tool.Select;
        _reader.Reveal(note.Page, note.Area);
        _reader.SelectNote(_file.NotesOf(note.Page).FirstOrDefault(other => other.Reference == note.Reference));
        _atNote = note.Reference;
        ShowNoteCount();
    }

    private void ShowNoteCount()
    {
        int at = -1;
        for (int i = 0; i < _noteRows.Count; i++)
        {
            bool isIt = _noteRows[i].Note.Reference == _atNote;
            if (isIt)
            {
                at = i;
                _noteRows[i].Row.BringIntoView();
            }

            _noteRows[i].Row.IsOn = isIt;
        }

        _noteHead.Visibility = _noteRows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        string of = _noteRows.Count >= MostRows ? _noteRows.Count + "+" : _noteRows.Count.ToString(System.Globalization.CultureInfo.CurrentCulture);
        _noteCount.Text = at < 0 ? _noteRows.Count == 1 ? Ui.T("1 note") : Ui.T("{0} notes", of) : Ui.T("{0} of {1}", at + 1, of);
    }

    /// <summary>What somebody marked is what the list says, because "Highlight" twenty times helps nobody.</summary>
    private static string MarkedText(PdfView view, Note note)
    {
        var text = view.GetText(note.Page);
        var words = new System.Text.StringBuilder();
        for (int i = 0; i < text.Text.Length && words.Length < 200; i++)
            if (text.Areas[i].IsEmpty ? words.Length > 0 && char.IsWhiteSpace(text.Text[i]) && words[^1] != ' ' : note.Lines.Any(line => line.Contains(text.Areas[i].Middle)))
                words.Append(char.IsWhiteSpace(text.Text[i]) ? ' ' : text.Text[i]);
        return words.ToString().Trim();
    }

    public event Action<Note>? NoteMenuWanted;
    public event Action? AllNotesUnwanted;
    public event Action? ChaptersWanted;

    /// <summary>Which place of the list is shown when it is read again, or -1.</summary>
    private int _nextNote = -1;

    private async Task ReadNotesAsync()
    {
        _notesAreRead = true;
        _notes.Children.Clear();
        _noteRows.Clear();
        int version = _file.Renderer.Version;
        var document = _file.Document;
        var found = new List<(Note Note, string Marked)>();
        try
        {
            found = await Task.Run(() =>
            {
                var all = new List<(Note, string)>();
                for (int page = 0; page < document.View.PageCount && all.Count < MostRows; page++)
                    all.AddRange(document.GetNotes(page).Where(note => note.Kind != NoteKind.Other)
                        .Select(note => (note, note.Text.Length == 0 && note.Kind is (NoteKind.Highlight or NoteKind.Underline or NoteKind.StrikeOut) ? MarkedText(document.View, note) : "")));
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
        foreach (var (note, marked) in found)
        {
            if (note.Page != last)
            {
                last = note.Page;
                var page = Ui.Text(Ui.T("Page {0}", last + 1), Sizes.SmallText, quiet: true);
                page.Margin = new Thickness(8, _notes.Children.Count == 0 ? 0 : 10, 0, 2);
                _notes.Children.Add(page);
            }

            var (icon, name) = Describe(note.Kind);
            string text = note.Text.Length > 0 ? note.Text : marked.Length > 0 ? marked : Ui.T(name);
            var words = Ui.Text(text.Length > 200 ? text[..200] + "…" : text);
            var picture = new IconView(icon, 16) { Margin = new Thickness(0, 2, 8, 0), VerticalAlignment = VerticalAlignment.Top };
            var lines = new StackPanel { Children = { words } };
            string about = string.Join(" · ", new[] { note.Author, note.Changed?.LocalDateTime.ToString("g", System.Globalization.CultureInfo.CurrentCulture) ?? "" }.Where(part => part.Length > 0));
            if (about.Length > 0)
                lines.Children.Add(Ui.Text(about, Sizes.SmallText, quiet: true));
            var content = new DockPanel { Children = { picture.Docked(Dock.Left), lines } };
            var line = new RowButton(content, Ui.T(name) + ": " + text, () => ShowNote(note));
            line.MouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                ShowNote(note);
                NoteMenuWanted?.Invoke(note);
            };
            _noteRows.Add((note, line));
            _notes.Children.Add(line);
        }

        ShowNoteCount();
        if (_nextNote >= 0 && _noteRows.Count > 0)
            ShowNote(_noteRows[Math.Min(_nextNote, _noteRows.Count - 1)].Note);
        _nextNote = -1;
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
