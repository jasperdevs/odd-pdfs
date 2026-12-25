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
using Brushes = System.Windows.Media.Brushes;
using ContextMenu = System.Windows.Controls.ContextMenu;
using Cursor = System.Windows.Input.Cursor;
using Cursors = System.Windows.Input.Cursors;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using MenuItem = System.Windows.Controls.MenuItem;
using Panel = System.Windows.Controls.Panel;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = Wpf.Ui.Controls.TextBox;
using ToolTip = System.Windows.Controls.ToolTip;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

/// <summary>Everything below the toolbar for one file: the panel, the pages, and what the tool in use offers.</summary>
internal sealed partial class FileView : Grid
{
    private readonly ColumnDefinition _panelColumn = new();
    private readonly Border _panelSide = new();
    private readonly ToolOptions _options, _look;
    private readonly Border _told = new()
    {
        CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 9), BorderThickness = new Thickness(1), MaxWidth = 320, MaxHeight = 220, HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed, IsHitTestVisible = false,
    };

    /// <summary>What a note says, beside the mouse. A click opens it.</summary>
    private void Tell(Note? note, System.Windows.Point at)
    {
        if (note is null)
            _told.Visibility = Visibility.Collapsed;
        else
            Tell(note.Author, note.Text, at);
    }

    private void Tell(string who, string what, System.Windows.Point at)
    {
        if (what.Length == 0)
            return;
        _told.Visibility = Visibility.Visible;
        _told.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        _told.BorderBrush = Theme.Brush(System.Windows.Media.Color.FromArgb(90, 128, 128, 128));
        var words = new StackPanel();
        if (who.Length > 0)
            words.Children.Add(Ui.Text(who, Sizes.SmallText, quiet: true));
        words.Children.Add(Ui.Text(what));
        _told.Child = words;
        // Where it was the last time would count as a part of its size.
        _told.Margin = default;
        _told.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        double x = Math.Max(4, Math.Min(at.X + 14, Reader.ActualWidth - _told.DesiredSize.Width - 24)), y = at.Y + 18;
        if (y + _told.DesiredSize.Height > Reader.ActualHeight - 8)
            y = Math.Max(4, at.Y - _told.DesiredSize.Height - 10);
        _told.Margin = new Thickness(x, y, 0, 0);
    }

    private readonly Border _message;
    private readonly TextBlock _messageText = Ui.Text("");
    private readonly System.Windows.Threading.DispatcherTimer _messageEnd = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly Grid _content = new();
    private readonly Border _splitter;
    private readonly DockPanel _middle = new();
    private double _head;
    private PageGrid? _organizer;
    private FrameworkElement? _organizerSide;
    private double _dragFrom, _widthBefore;
    private bool _isActive;

    public OpenFile File { get; }
    public Reader Reader { get; }
    public SidePanel Panel { get; }

    /// <summary>Another file should be opened: a new one, made of pages of this one.</summary>
    public event Action<PdfDocument, string>? DocumentMade;

    /// <summary>What the toolbar shows may be different now.</summary>
    public event Action? StateChanged;

    /// <summary>When another program wrote this file the last time, and whether somebody knows about it already.</summary>
    internal (DateTime Time, bool IsDone) SeenOnDisk { get; set; }

    public FileView(OpenFile file)
    {
        File = file;
        Reader = new Reader(file);
        Panel = new SidePanel(file, Reader);
        _options = new ToolOptions(this);
        _look = new ToolOptions(this, floats: true);
        _content.ColumnDefinitions.Add(_panelColumn);
        _content.ColumnDefinitions.Add(new ColumnDefinition());
        _panelSide.Child = Panel;
        TitleBar.DressSide(_panelSide);
        _content.Children.Add(_panelSide);

        _splitter = new Border { Width = 6, HorizontalAlignment = HorizontalAlignment.Right, Background = Brushes.Transparent, Cursor = Cursors.SizeWE };
        _splitter.MouseLeftButtonDown += (_, e) => { (_dragFrom, _widthBefore) = (e.GetPosition(this).X, SettingsStore.Now.PanelWidth); _splitter.CaptureMouse(); e.Handled = true; };
        _splitter.MouseMove += (_, e) =>
        {
            if (!_splitter.IsMouseCaptured)
                return;
            double by = e.GetPosition(this).X - _dragFrom;
            SettingsStore.Now.PanelWidth = Math.Clamp(_widthBefore + by, 180, Math.Max(180, Math.Min(480, ActualWidth / 2)));
            ShowPanel();
        };
        _splitter.MouseLeftButtonUp += (_, _) => { _splitter.ReleaseMouseCapture(); SettingsStore.Save(); };
        _content.Children.Add(_splitter);

        _middle.Children.Add(_options.Docked(Dock.Top));
        _middle.Children.Add(new Grid { Children = { Reader, _look, _told } });
        _content.Children.Add(_middle.At(column: 1));
        Children.Add(_content);

        _message = new Border
        {
            CornerRadius = new CornerRadius(8), Padding = new Thickness(16, 8, 16, 9), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(16, 0, 16, 24), Child = _messageText, Visibility = Visibility.Collapsed, IsHitTestVisible = false,
        };
        // Dark in every look: on white paper, white would look like a part of the page.
        _message.Background = Theme.Brush(System.Windows.Media.Color.FromRgb(0x33, 0x34, 0x3A));
        _message.BorderBrush = Theme.Brush(System.Windows.Media.Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        _message.BorderThickness = new Thickness(1);
        _messageText.Foreground = Brushes.White;
        AutomationProperties.SetLiveSetting(_messageText, AutomationLiveSetting.Polite);
        Children.Add(_message);
        _messageEnd.Tick += (_, _) => { _messageEnd.Stop(); _message.Visibility = Visibility.Collapsed; };

        file.Said += Say;
        file.Changed += _ => StateChanged?.Invoke();
        file.PageNow = () => Reader.CurrentPage;
        file.WentTo += page => { if (!Reader.Sees(page)) Reader.JumpTo(page); };
        file.MarksChanged += () => StateChanged?.Invoke();
        Reader.Moved += () =>
        {
            Panel.Pages.Current = Reader.CurrentPage;
            StateChanged?.Invoke();
        };
        Reader.TypedChanged += () => StateChanged?.Invoke();
        Reader.ToolChanged += () =>
        {
            ShowOptions();
            StateChanged?.Invoke();
        };
        Reader.NoteSelected += _look.ShowLook;
        Reader.SelectionOffered += _look.ShowLook;
        Reader.Scrolls += _look.PlaceBesideSelection;
        Reader.TypedLookChanged += ShowOptions;
        Reader.NoteTold += Tell;
        Reader.LinkTold += (link, at) => Tell("", link.Page >= 0 ? Ui.T("Page {0}", link.Page + 1) : link.Address ?? "", at);
        HookEditing();
        Reader.LinkFollowed += Follow;
        Reader.NoteWanted += WriteNote;
        Reader.CropWanted += () => Crop(all: false);
        Reader.MenuWanted += ShowMenu;
        Panel.Pages.Opened += page => Reader.JumpTo(page);
        Hook(Panel.Pages);
        ShowPanel();
        Panel.Pages.Current = 0;
    }

    /// <summary>The line with the choices takes some room. The pages go along with it, so that they stay where someone looks.</summary>
    internal void ShowOptions()
    {
        _look.ShowLook();
        double before = Room();
        _options.Show(Reader.Tool);
        _middle.UpdateLayout();
        if (Room() != before)
            Reader.Shift(Room() - before);

        double Room() => _options.Visibility == Visibility.Visible ? _options.ActualHeight : 0;
    }

    private static string T(string text) => Ui.T(text);
    private Window? Owner => File.Window;

    /// <summary>It was made to be read once, and nothing is lost when it is closed.</summary>
    public bool IsOnlyToLookAt { get; set; }

    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            Reader.IsActive = value && _organizer is null;
            Panel.IsActive = value && _organizer is null && SettingsStore.Now.ShowsPanel;
            if (_organizer is not null)
                _organizer.IsActive = value;
        }
    }

    public void ShowPanel()
    {
        bool shows = SettingsStore.Now.ShowsPanel && _organizer is null;
        PanelRoom = shows ? SettingsStore.Now.PanelWidth + 2 * TitleBar.SideMargin : 0;
        _panelColumn.Width = new GridLength(PanelRoom);
        _panelSide.Visibility = _splitter.Visibility = shows ? Visibility.Visible : Visibility.Collapsed;
        Panel.Pages.PictureWidth = Math.Clamp(SettingsStore.Now.PanelWidth - 72, 100, 300);
        Panel.IsActive = _isActive && shows;
        PanelMoved?.Invoke();
    }

    /// <summary>How much of the window the panel takes on the left.</summary>
    public double PanelRoom { get; private set; }
    public event Action? PanelMoved;

    /// <summary>What the tabs and the toolbar take at the top, where the panel goes on beside them.</summary>
    public double Head
    {
        get => _head;
        set
        {
            _head = value;
            _middle.Margin = new Thickness(0, value, 0, 0);
            if (_organizerSide is not null)
                _organizerSide.Margin = _middle.Margin;
        }
    }

    internal string SaidLast => _messageText.Text;

    /// <summary>Where the words beside the mouse are, or null. For tests.</summary>
    internal Rect? Told => _told.Visibility == Visibility.Visible ? new Rect(_told.Margin.Left, _told.Margin.Top, _told.ActualWidth, _told.ActualHeight) : null;

    public void Say(string text)
    {
        _messageText.Text = text;
        _message.Visibility = Visibility.Visible;
        _messageEnd.Stop();
        _messageEnd.Start();
    }

    public void LookChanged()
    {
        Reader.LookChanged();
        Panel.LookChanged();
        _organizer?.LookChanged();
        _options.Show(Reader.Tool);
        _look.ShowLook();
    }

    // All pages at once

    public bool IsOrganizing => _organizer is not null;
    private PageGrid Grid => _organizer ?? Panel.Pages;

    public void Organize(bool on)
    {
        if (on == IsOrganizing)
            return;
        if (!on)
        {
            Children.Remove(_organizerSide!);
            (_organizer, _organizerSide) = (null, null);
            _content.Visibility = Visibility.Visible;
            ShowPanel();
            Reader.IsActive = _isActive;
            Reader.KeyTarget.Focus();
            StateChanged?.Invoke();
            return;
        }

        Reader.Tool = Tool.Select;
        Reader.EndTyping();
        _organizer = new PageGrid(File, isPanel: false);
        Hook(_organizer);
        _organizer.Opened += page =>
        {
            Organize(false);
            Reader.GoTo(page);
        };
        _content.Visibility = Visibility.Collapsed;
        ShowPanel();
        Reader.IsActive = false;
        var bar = OrganizerBar(_organizer);
        var side = new DockPanel { Children = { bar.Docked(Dock.Top), _organizer } };
        side.Background = Theme.Brush(Reader.Desk);
        side.Margin = _middle.Margin;
        _organizerSide = side;
        Children.Insert(0, side);
        _organizer.IsActive = _isActive;
        UpdateLayout();
        _organizer.BeginAt(Reader.CurrentPage);
        _organizer.KeyTarget.Focus();
        StateChanged?.Invoke();
    }

    /// <summary>The page that is read, or the one that is chosen while all of them are shown.</summary>
    public int CurrentPage => _organizer is { Selected: [var first, ..] } ? first : Reader.CurrentPage;

    public UIElement KeyTarget => _organizer?.KeyTarget ?? Reader.KeyTarget;

    public void JumpTo(int page)
    {
        if (_organizer is { } organizer)
            organizer.GoTo(page);
        else
            Reader.JumpTo(page);
    }

    private Border OrganizerBar(PageGrid grid)
    {
        var turnLeft = new ToolButton(Icons.RotateLeft, "Turn left", null, () => Turn(-90));
        var turnRight = new ToolButton(Icons.RotateRight, "Turn right", null, () => Turn(90));
        var copy = new ToolButton(Icons.Copy, "Duplicate", null, DuplicatePages);
        var delete = new ToolButton(Icons.Delete, "Delete", "Del", DeletePages);
        var extract = new ToolButton(Icons.Export, "Extract", null, ExtractPages, showText: true) { ToolTip = T("Put copies of the chosen pages into a new file") };
        var insert = new ToolButton(Icons.DocumentAdd, "Add pages", null, showText: true, opens: true);
        insert.Click += () => Open(insert, ("Add files...", () => _ = InsertFilesAsync(null, AfterSelection)), ("Blank page", InsertBlank));
        var split = new ToolButton(Icons.Split, "Split", null, () => SplitDialog.Open(this), showText: true) { ToolTip = T("Make several files of this one") };
        var smaller = new ToolButton(Icons.ZoomOut, "Smaller pictures", null, () => grid.PictureWidth /= 1.25);
        var larger = new ToolButton(Icons.ZoomIn, "Larger pictures", null, () => grid.PictureWidth *= 1.25);
        var done = WindowParts.Answer("Done", () => Organize(false), does: true);
        void Update()
        {
            foreach (var button in (ToolButton[])[turnLeft, turnRight, copy, delete, extract])
                button.IsEnabled = grid.Selected.Count > 0;
        }

        grid.SelectionChanged += Update;
        grid.SelectionChanged += () => StateChanged?.Invoke();
        Update();
        var left = new WrapPanel();
        foreach (var button in (UIElement[])[insert, extract, split, turnLeft, turnRight, copy, delete, smaller, larger])
            left.Children.Add(button);
        done.VerticalAlignment = VerticalAlignment.Center;
        var bar = new Border { Padding = new Thickness(12, 6, 12, 6), Child = new DockPanel { Children = { done.Docked(Dock.Right), left } } };
        bar.SetResourceReference(Border.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        return bar;
    }

    private static void Open(UIElement from, params (string Name, Action Do)[] entries)
    {
        var menu = new ContextMenu { PlacementTarget = from, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (name, act) in entries)
            menu.Items.Add(Entry(name, act));
        LocalizationService.ApplyTo(menu);
        menu.IsOpen = true;
    }

    internal static MenuItem Entry(string name, Action act, string? key = null, bool isEnabled = true)
    {
        var item = new MenuItem { Header = T(name), IsEnabled = isEnabled };
        if (key is not null)
            item.InputGestureText = HotkeyFormatter.Shown(key);
        item.Click += (_, _) => act();
        return item;
    }

    // Menus

    private void Hook(PageGrid grid)
    {
        grid.Reordered += (pages, place) => MovePages(pages, place);
        grid.DeleteWanted += DeletePages;
        grid.FilesDropped += (files, place) => _ = InsertFilesAsync(files, place);
        grid.CopyWanted += () => _ = CopyPagesAsync();
        grid.PasteWanted += () => PastePages();
        grid.Carried += (pages, at, isDone) => PagesCarried?.Invoke(pages, at, isDone) == true;
        grid.MenuWanted += () =>
        {
            var menu = new ContextMenu { PlacementTarget = grid.KeyTarget };
            void Add(string name, Action act, string? key = null) => menu.Items.Add(Entry(name, act, key));
            Add("Copy pages", () => _ = CopyPagesAsync(), "Ctrl+C");
            menu.Items.Add(Entry("Paste pages", () => PastePages(), "Ctrl+V", isEnabled: _copied is not null));
            menu.Items.Add(new Separator());
            Add("Turn left", () => Turn(-90));
            Add("Turn right", () => Turn(90));
            menu.Items.Add(new Separator());
            Add("Add files...", () => _ = InsertFilesAsync(null, AfterSelection));
            Add("Add a blank page", InsertBlank);
            Add("Duplicate", DuplicatePages);
            Add("Extract to a new file", ExtractPages);
            Add("Copy as picture", () => _ = CopyPageAsync(Grid.Selected.FirstOrDefault()));
            menu.Items.Add(new Separator());
            Add("Delete", DeletePages, "Del");
            LocalizationService.ApplyTo(menu);
            menu.IsOpen = true;
        };
    }

    /// <summary>What can be done with a note, on the page and in the list of them.</summary>
    public void AddNoteEntries(ItemsControl menu, Note note, PointD at)
    {
        if (note.Kind == NoteKind.Text)
            menu.Items.Add(Entry("Change text", () => Reader.TypeInto(note)));
        else
            menu.Items.Add(Entry(note.Text.Length > 0 ? "Read note" : "Write a note on it", () => WriteNote(note.Page, at, note)));
        if (Notes.HasColor(note))
        {
            var colors = Entry("Color", () => { });
            foreach (var (name, color) in ToolOptions.ColorsFor(note.Kind))
            {
                var ink = Ui.ToInk(color);
                var entry = Entry(name, () => Recolor(note, ink));
                entry.Icon = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = Theme.Brush(Ui.ToColor(color)) };
                colors.Items.Add(entry);
            }

            menu.Items.Add(colors);
        }

        if (note.Kind == NoteKind.Text)
            menu.Items.Add(Choices("Text size", ToolOptions.TextSizes.Select(size => (size.ToString(System.Globalization.CultureInfo.CurrentCulture), size)), note.Size, size => SetTextSize(note, size)));
        if (note.Kind == NoteKind.Text)
        {
            menu.Items.Add(Choices("Font", ToolOptions.LetterNames.Select(one => (one.Name, (double)one.Kind)), (double)note.Look.Kind, kind => SetLook(note, note.Look with { Kind = (LetterKind)kind })));
            var bold = Entry("Bold", () => SetLook(note, note.Look with { IsBold = !note.Look.IsBold }));
            (bold.IsCheckable, bold.IsChecked) = (true, note.Look.IsBold);
            menu.Items.Add(bold);
        }

        if (Notes.HasThickness(note))
            menu.Items.Add(Choices("Thickness", ToolOptions.Widths.Select(width => (width.Name, width.Width)), note.Size, width => SetThickness(note, width)));
        if (Notes.HasThickness(note) && note.Kind is NoteKind.Rectangle or NoteKind.Oval)
        {
            var fill = Entry("Fill with the color", () => SetFill(note, !note.IsFilled));
            (fill.IsCheckable, fill.IsChecked) = (true, note.IsFilled);
            menu.Items.Add(fill);
        }

        if (PagePictures.Of(File.Document.File, note) is { } picture)
        {
            menu.Items.Add(Entry("Replace picture", () => ReplacePicture(note)));
            menu.Items.Add(Entry("Save picture", () => SavePicture(note.Page, picture)));
        }

        menu.Items.Add(Entry("Delete", () => { Reader.SelectNote(note); Reader.DeleteNote(); }, "Del"));
    }

    private static MenuItem Choices(string name, IEnumerable<(string Name, double Value)> choices, double now, Action<double> choose)
    {
        var all = Entry(name, () => { });
        foreach (var (shown, value) in choices)
        {
            var entry = Entry(shown, () => choose(value));
            (entry.IsCheckable, entry.IsChecked) = (true, Math.Abs(value - now) < 0.05);
            all.Items.Add(entry);
        }

        return all;
    }

    public void Recolor(Note note, Ink color)
    {
        if (Reader.ChangeLook(note, "Color", (edit, page, shape) => Notes.Recolor(edit, page, shape, note, color)) == false)
            Say(T("Another app made this one, and its color can't be changed here."));
    }

    public void SetTextSize(Note note, double size) => Reader.ChangeLook(note, "Text size", (edit, page, shape) =>
    {
        Notes.SetSize(edit, page, shape, note, new PointD(note.Area.Left, note.Area.Top), size);
        return true;
    });

    public void SetLook(Note note, TextLook look) => Reader.ChangeLook(note, "Font", (edit, page, shape) =>
    {
        Notes.SetLook(edit, page, shape, note, look);
        return true;
    });

    public void SetFill(Note note, bool fills) => Reader.ChangeLook(note, "Fill", (edit, page, shape) => Notes.Reshape(edit, page, shape, note, note.Area, note.Size, fills));

    public void SetThickness(Note note, double width) => Reader.ChangeLook(note, "Thickness", (edit, page, shape) => Notes.Reshape(edit, page, shape, note, note.Area, width));

    /// <summary>The menu of the page that was shown last. For tests.</summary>
    internal ContextMenu? PageMenu { get; private set; }

    private void ShowMenu(int page, PointD at, Note? note)
    {
        var menu = PageMenu = new ContextMenu { PlacementTarget = Reader.KeyTarget };
        void Add(string name, Action act, string? key = null) => menu.Items.Add(Entry(name, act, key));
        if (Reader.Tool == Tool.Field)
        {
            // Here the menu is about fields, and nothing else.
            bool isOn = Reader.ChooseAt(page, at);
            if (isOn)
                Add("Copy field", Reader.CopyField, "Ctrl+C");
            if (Reader.HasCopiedField)
                Add("Paste field here", () => Reader.PasteField((page, at)), "Ctrl+V");
            if (isOn)
                Add("Delete field", Reader.DeletePiece, "Del");
            if (menu.Items.Count > 0)
            {
                LocalizationService.ApplyTo(menu);
                menu.IsOpen = true;
                return;
            }
        }

        if (Reader.HasSelection)
        {
            Add("Copy", () => _ = Reader.CopyAsync(), "Ctrl+C");
            Add("Copy as a table", () => _ = Reader.CopyTableAsync());
            Add("Highlight", () => Reader.MarkSelection(NoteKind.Highlight));
            Add("Underline", () => Reader.MarkSelection(NoteKind.Underline));
            Add("Strike out", () => Reader.MarkSelection(NoteKind.StrikeOut));
            Add("Make a link...", Reader.LinkSelection);
            Add("Mark for black-out", () => { Reader.MarkSelection(null); Reader.Tool = Tool.BlackOut; });
            string text = Reader.SelectedText;
            Add("Find in the file", () => { ShowSearch(text); });
            Add("Read aloud from here", ReadAloud);
            menu.Items.Add(new Separator());
        }

        if (note is not null)
        {
            AddNoteEntries(menu, note, at);
            menu.Items.Add(new Separator());
        }
        else if (File.Document.View.GetLinks(page).LastOrDefault(link => link.Area.Contains(at)) is { } link)
        {
            Add(link.Page >= 0 ? Ui.T("Go to page {0}", link.Page + 1) : "Open link", () => Follow(link));
            if (link.Address is { } address)
                Add("Copy address", () => _ = CopyAddressAsync(address));
            Add("Change link...", () => ChangeLink(page, [link.Area], link));
            Add("Remove link", () => RemoveLink(page, link.Area));
            menu.Items.Add(new Separator());
        }
        else if (Reader.PictureAt(page, at) is { What: PagePicture picture } piece)
        {
            void With(Action act)
            {
                Reader.Tool = Tool.Edit;
                Reader.Choose(piece);
                act();
            }

            Add("Replace picture", () => With(() => ReplacePicture()));
            Add("Save picture", () => SavePicture(page, picture));
            Add("Remove picture", () => With(Reader.DeletePiece));
            menu.Items.Add(new Separator());
        }

        Add("Add a note here", () => WriteNote(page, at, null));
        if (Reader.HasSelection)
            Add("Change text", Reader.ChangeSelection);
        Add("Change text and pictures", () => Use(Tool.Edit));
        Add("Select all", Reader.SelectAll, "Ctrl+A");
        Add("Copy page as picture", () => _ = CopyPageAsync(page));
        Add("Copy a part as a picture", () => Use(Tool.Snap));
        LocalizationService.ApplyTo(menu);
        menu.IsOpen = true;
    }

    private async Task CopyAddressAsync(string address)
    {
        await Copying.SetText(address.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ? address[7..] : address);
        Say(T("Copied"));
    }

    private void Follow(PageLink link)
    {
        if (link.Page >= 0)
        {
            Reader.JumpTo(link.Page, link.Y is { } y ? Math.Clamp(y / Math.Max(1, File.Document.View.GetSize(link.Page).Height), 0, 1) : 0);
            return;
        }

        if (link.Address is not { } address)
            return;
        if (Question.Ask(Owner, "Open this link?", address, "Cancel", "Open") == 1)
            Ui.OpenAddress(address);
    }

    public void ShowSearch(string? text = null)
    {
        if (IsOrganizing)
            Organize(false);
        if (!SettingsStore.Now.ShowsPanel)
        {
            SettingsStore.Now.ShowsPanel = true;
            ShowPanel();
            StateChanged?.Invoke();
        }

        text ??= Reader.HasSelection && Reader.SelectedText is { Length: < 100 } selected && !selected.Contains('\n') ? selected : "";
        Panel.Find(text.Trim());
    }

    private bool _isWriting;

    private void WriteNote(int page, PointD at, Note? note)
    {
        // The second click of a double-click comes when the window is there already.
        if (_isWriting)
            return;
        _isWriting = true;
        File.KeepAsItIs();
        var (text, isGone) = NoteDialog.Ask(Owner, note);
        _isWriting = false;
        if (isGone && note is not null)
        {
            File.Edit("Delete note", (edit, pages) => Notes.Delete(edit, pages[page], note.Reference), Rights.Annotate, onlyNotes: true);
            return;
        }

        if (text is null || note is not null && text == note.Text)
            return;
        var now = SettingsStore.Now;
        var shape = File.Document.View.GetShape(page);
        if (note is null)
        {
            if (text.Length > 0 && File.Edit("Note", (edit, pages) => Notes.Comment(edit, pages[page], shape, at, text, Ui.ToInk(now.MarkColor), now.Author), Rights.Annotate, onlyNotes: true))
                Reader.Tool = Tool.Select;
            return;
        }

        if (text.Length == 0 && note.Kind == NoteKind.Note)
            File.Edit("Delete note", (edit, pages) => Notes.Delete(edit, pages[page], note.Reference), Rights.Annotate, onlyNotes: true);
        else
            File.Edit("Change note", (edit, _) => Notes.SetText(edit, note.Reference, text), Rights.Annotate, onlyNotes: true);
    }
}

/// <summary>Reads and writes the text of a note.</summary>
internal sealed class NoteDialog : Dialog
{
    private readonly TextBox _text;
    private string? _answer;
    private bool _isGone;

    private NoteDialog(Window? owner, Note? note) : base(owner, note is null ? "New note" : "Note")
    {
        _text = Entry(note?.Text ?? "", "Write something");
        _text.AcceptsReturn = true;
        _text.TextWrapping = TextWrapping.Wrap;
        _text.Height = 132;
        _text.VerticalContentAlignment = VerticalAlignment.Top;
        _text.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _text.Named(T("Note"));
        Body.Children.Add(_text);
        string about = string.Join(" · ", new[] { note?.Author, note?.Changed?.LocalDateTime.ToString("g", System.Globalization.CultureInfo.CurrentCulture) }.Where(part => part is { Length: > 0 }));
        if (about.Length > 0)
        {
            var line = Ui.Text(about, Sizes.SmallText, quiet: true);
            line.Margin = new Thickness(0, 8, 0, 0);
            Body.Children.Add(line);
        }

        _text.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || !Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
                return;
            e.Handled = true;
            Keep();
        };
        var delete = note is null ? null : new ToolButton(Icons.Delete, "Delete", null, () => { _isGone = true; Close(); }, showText: true);
        Build(delete, WindowParts.Answer("Cancel", () => { _isThrownAway = true; Close(); }, cancels: true), WindowParts.Answer("Save", Keep, does: true, tip: HotkeyFormatter.Shown("Ctrl+Enter")));
        Loaded += (_, _) => { _text.Focus(); _text.CaretIndex = _text.Text.Length; };
        // Escape keeps what was typed, as it does with text on the page. Only "Cancel" throws it away.
        Closing += (_, _) =>
        {
            if (_answer is null && !_isGone && !_isThrownAway && _text.Text.Trim() is { Length: > 0 } typed && typed != (note?.Text ?? "").Trim())
                _answer = typed;
        };
    }

    private bool _isThrownAway;

    private void Keep()
    {
        _answer = _text.Text.Trim();
        Close();
    }

    internal static NoteDialog ForTest(Window owner, Note note) => new(owner, note);
    internal bool IsGone => _isGone;
    internal string? Answer => _answer;

    /// <returns>The text, or null if it stays as it was, and whether the note should go.</returns>
    public static (string? Text, bool IsGone) Ask(Window? owner, Note? note)
    {
        var window = new NoteDialog(owner, note);
        window.ShowDialog();
        return (window._answer, window._isGone);
    }
}
