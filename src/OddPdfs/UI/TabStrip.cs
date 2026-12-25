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
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Panel = System.Windows.Controls.Panel;
using Size = System.Windows.Size;
using TextBlock = System.Windows.Controls.TextBlock;
using ToolTip = System.Windows.Controls.ToolTip;
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

/// <summary>The open files, at the top of the window.</summary>
internal sealed class TabStrip : Grid
{
    private const double Widest = 230, Narrowest = 150;

    private readonly List<Tab> _tabs = [];
    private readonly Row _row;
    private readonly ToolButton _add, _all;
    private int _current = -1;

    public event Action<int>? Selected;
    public event Action<int>? CloseWanted;
    public event Action<int, int>? Moved;
    public event Action<int>? MenuWanted;

    /// <summary>Someone dragged a tab far out of the row, for a window of its own.</summary>
    public event Action<int>? PulledOut;
    public event Action? AddWanted;

    public TabStrip()
    {
        _row = new Row(this) { HorizontalAlignment = HorizontalAlignment.Left };
        _add = new ToolButton(Icons.Add, "Open", "Ctrl+O", () => AddWanted?.Invoke()) { VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(_add, true);
        _all = new ToolButton(Icons.Down, "All open files", null, ListAll) { VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(_all, true);
        _row.Children.Add(_all);
        _row.Children.Add(_add);
        Children.Add(_row);
        ClipToBounds = true;
        this.Named(Ui.T("Open files"));
    }

    public void Show(IReadOnlyList<(string Title, string? Path, bool IsUnsaved)> files, int current)
    {
        while (_tabs.Count > files.Count)
        {
            _row.Tabs.Children.Remove(_tabs[^1]);
            _tabs.RemoveAt(_tabs.Count - 1);
        }

        while (_tabs.Count < files.Count)
        {
            var tab = new Tab(this);
            _tabs.Add(tab);
            _row.Tabs.Children.Add(tab);
        }

        _current = current;
        for (int i = 0; i < files.Count; i++)
            _tabs[i].Show(files[i].Title, files[i].Path, files[i].IsUnsaved, i == current);
        _add.Visibility = files.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _row.Tabs.InvalidateMeasure();
        _row.InvalidateMeasure();
        _row.Reveal(current);
    }

    /// <summary>A menu for one of them is open. The name of the file would lie over it.</summary>
    public bool HasMenu
    {
        get => _hasMenu;
        set
        {
            _hasMenu = value;
            foreach (var tab in _tabs)
                tab.ShowTip();
        }
    }

    private bool _hasMenu;
    private Tab? _target;

    /// <summary>Which file is at this place on the screen, or -1.</summary>
    public int At(System.Windows.Point screen)
    {
        if (!IsVisible)
            return -1;
        return _tabs.FindIndex(tab => tab.IsVisible && new Rect(tab.RenderSize).Contains(tab.PointFromScreen(screen)));
    }

    /// <summary>Pages that are dragged would go into this file. -1 for none of them.</summary>
    public void ShowTarget(int index)
    {
        var target = index >= 0 && index < _tabs.Count ? _tabs[index] : null;
        if (target == _target)
            return;
        var before = _target;
        _target = target;
        before?.Refresh();
        target?.Refresh();
    }

    private void ListAll()
    {
        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = _all, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        for (int i = 0; i < _tabs.Count; i++)
        {
            int number = i;
            var item = MainWindow.NamedLike(_tabs[i].Title, () => Selected?.Invoke(number));
            (item.IsCheckable, item.IsChecked) = (true, i == _current);
            menu.Items.Add(item);
        }

        menu.IsOpen = true;
    }

    /// <summary>
    /// All tabs as wide as each other, and narrower when there are many. As soon as nobody could read them any more, they
    /// keep their width, and the row can be moved with the wheel. A button beside it lists all of them.
    /// </summary>
    private sealed class Row : Panel
    {
        private readonly TabStrip _strip;
        private double _width, _room, _offset;

        public Row(TabStrip strip)
        {
            _strip = strip;
            Children.Add(Tabs = new Holder(this) { ClipToBounds = true });
            Tabs.MouseWheel += (_, e) =>
            {
                if (!IsFull)
                    return;
                e.Handled = true;
                MoveTo(_offset - e.Delta / 120d * _width / 2);
            };
        }

        public Panel Tabs { get; }
        public double TabWidth => _width;
        public double Offset => _offset;
        private bool IsFull => _width * _strip._tabs.Count > _room + 0.5;

        /// <summary>The one that is read can always be seen.</summary>
        public void Reveal(int index)
        {
            if (index < 0)
                return;
            if (index * _width < _offset)
                MoveTo(index * _width);
            else if ((index + 1) * _width > _offset + _room)
                MoveTo((index + 1) * _width - _room);
        }

        private void MoveTo(double offset)
        {
            _offset = Math.Clamp(offset, 0, Math.Max(0, _width * _strip._tabs.Count - _room));
            Tabs.InvalidateArrange();
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            int count = _strip._tabs.Count;
            foreach (var button in new[] { _strip._add, _strip._all })
                button.Measure(availableSize);
            double all = double.IsInfinity(availableSize.Width) ? 2000 : availableSize.Width, before = _width, room = _room;
            _room = Math.Max(0, all - _strip._add.DesiredSize.Width - 8);
            bool isFull = count > 0 && _room / count < Narrowest;
            _strip._all.Visibility = isFull ? Visibility.Visible : Visibility.Collapsed;
            if (isFull)
                _room = Math.Max(0, _room - _strip._all.MinWidth - 4);
            _width = count == 0 ? 0 : Math.Floor(Math.Clamp(_room / count, Math.Min(Narrowest, Math.Max(40, _room)), Widest));
            Tabs.Measure(new Size(Math.Min(_room, _width * count), availableSize.Height));
            if (_width != before || _room != room)
            {
                MoveTo(_offset);
                Reveal(_strip._current);
            }

            double height = double.IsInfinity(availableSize.Height) ? Tabs.DesiredSize.Height : availableSize.Height;
            return new Size(Math.Min(_room, _width * count) + (isFull ? _strip._all.MinWidth + 4 : 0) + _strip._add.DesiredSize.Width + 4, height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            double at = Math.Min(_room, _width * _strip._tabs.Count);
            Tabs.Arrange(new Rect(0, 0, at, finalSize.Height));
            at += 4;
            if (_strip._all.Visibility == Visibility.Visible)
            {
                _strip._all.Arrange(new Rect(at, 0, _strip._all.MinWidth, finalSize.Height));
                at += _strip._all.MinWidth + 4;
            }

            _strip._add.Arrange(new Rect(at, 0, _strip._add.DesiredSize.Width, finalSize.Height));
            return finalSize;
        }

        private sealed class Holder(Row row) : Panel
        {
            protected override Size MeasureOverride(Size availableSize)
            {
                double height = 0;
                foreach (UIElement tab in Children)
                {
                    tab.Measure(new Size(row._width, availableSize.Height));
                    height = Math.Max(height, tab.DesiredSize.Height);
                }

                return new Size(double.IsInfinity(availableSize.Width) ? row._width * Children.Count : availableSize.Width, height);
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                for (int i = 0; i < row._strip._tabs.Count; i++)
                    row._strip._tabs[i].Arrange(new Rect(i * row._width - row._offset, 0, row._width, finalSize.Height));
                return finalSize;
            }
        }
    }

    private sealed class Tab : Border
    {
        private readonly TabStrip _strip;
        private readonly TextBlock _title = Ui.Text("");
        private readonly ToolButton _close;
        private readonly Grid _side = new() { Width = 24 };
        private readonly Border _dot = new() { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
        private bool _isCurrent, _isUnsaved, _isPressed;
        private double _pressedAt;

        public Tab(TabStrip strip)
        {
            _strip = strip;
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(this, true);
            Focusable = true;
            Background = Brushes.Transparent;
            Margin = new Thickness(0, 4, 4, 4);
            CornerRadius = new CornerRadius(ToolButton.ControlRadius);
            Padding = new Thickness(12, 0, 4, 0);
            _title.TextWrapping = TextWrapping.NoWrap;
            _title.TextTrimming = TextTrimming.CharacterEllipsis;
            _title.VerticalAlignment = VerticalAlignment.Center;
            _close = new ToolButton(Icons.Close, "Close", "Ctrl+W", () => strip.CloseWanted?.Invoke(Index)) { Width = 24, MinWidth = 24, Height = 24, VerticalAlignment = VerticalAlignment.Center, Focusable = false };
            _dot.SetResourceReference(BackgroundProperty, "TextFillColorSecondaryBrush");
            _side.Children.Add(_close);
            _side.Children.Add(_dot);
            Child = new DockPanel { Children = { _side.Docked(Dock.Right), _title } };
            MouseEnter += (_, _) => Look();
            MouseLeave += (_, _) => Look();
        }

        private string _name = "", _tip = "";
        private double _fitted = -1;

        public void Refresh() => Look();

        public string Title => _name;

        /// <summary>
        /// A long name loses its middle, because names of files often differ at the end: "Rental agree…ent 10" says more
        /// than "Rental agreement…".
        /// </summary>
        protected override Size MeasureOverride(Size availableSize)
        {
            double room = availableSize.Width - Padding.Left - Padding.Right - Margin.Left - Margin.Right - _side.Width;
            if (!double.IsInfinity(room) && Math.Abs(room - _fitted) > 0.5)
            {
                _fitted = room;
                string text = Fit(_name, room);
                // Two names that differ in the middle: this one shows where.
                if (_strip._tabs.Find(tab => tab != this && tab._name != _name && tab._title.Text == text) is { } other)
                    text = FitAround(_name, _name.Zip(other._name).TakeWhile(pair => pair.First == pair.Second).Count(), room);
                _title.Text = text;
            }

            return base.MeasureOverride(availableSize);
        }

        /// <summary>The part of a name with this letter in it.</summary>
        private static string FitAround(string name, int letter, double room)
        {
            int start = 0, end = name.Length;
            string Cut() => (start > 0 ? "…" : "") + name[start..end].Trim() + (end < name.Length ? "…" : "");
            while (end > letter + 3 && Wide(Cut()) > room)
                end--;
            while (start < letter && Wide(Cut()) > room)
                start++;
            return Cut();
        }

        private static string Fit(string name, double room)
        {
            if (Wide(name) <= room)
                return name;
            string plain = name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
            if (Wide(plain) <= room)
                return plain;
            int end = Math.Min(5, plain.Length / 3), least = 1, most = plain.Length - end;
            while (least < most)
            {
                int middle = (least + most + 1) / 2;
                if (Wide(plain[..middle].TrimEnd() + "…" + plain[^end..].TrimStart()) <= room)
                    least = middle;
                else
                    most = middle - 1;
            }

            return plain[..least].TrimEnd() + "…" + plain[^end..].TrimStart();

        }

        private static double Wide(string text)
        {
            var block = Ui.Text(text);
            block.TextWrapping = TextWrapping.NoWrap;
            block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return block.DesiredSize.Width;
        }

        private int Index => _strip._tabs.IndexOf(this);

        public void Show(string title, string? path, bool isUnsaved, bool isCurrent)
        {
            if (_name != title)
                (_name, _title.Text, _fitted) = (title, title, -1);
            _tip = path ?? title;
            ShowTip();
            (_isUnsaved, _isCurrent) = (isUnsaved, isCurrent);
            AutomationProperties.SetName(this, isUnsaved ? Ui.T("{0}, not saved", title) : title);
            AutomationProperties.SetHelpText(this, isCurrent ? Ui.T("On") : "");
            Look();
        }

        public void ShowTip() => ToolTip = _strip.HasMenu ? null : _tip;

        private void Look()
        {
            if (this == _strip._target)
                SetResourceReference(BackgroundProperty, "AccentFillColorDefaultBrush");
            else if (_isCurrent)
                SetResourceReference(BackgroundProperty, "SubtleFillColorSecondaryBrush");
            else if (IsMouseOver)
                SetResourceReference(BackgroundProperty, "SubtleFillColorTertiaryBrush");
            else
                Background = Brushes.Transparent;
            _title.SetResourceReference(TextBlock.ForegroundProperty, this == _strip._target ? "TextOnAccentFillColorPrimaryBrush" : _isCurrent ? "TextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush");
            _dot.Visibility = _isUnsaved && !IsMouseOver ? Visibility.Visible : Visibility.Collapsed;
            _close.Visibility = _dot.Visibility != Visibility.Visible && (_isCurrent || IsMouseOver) ? Visibility.Visible : Visibility.Hidden;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Handled)
                return;
            e.Handled = true;
            if (e.ChangedButton == MouseButton.Middle)
                _strip.CloseWanted?.Invoke(Index);
            else if (e.ChangedButton == MouseButton.Right)
            {
                _strip.MenuWanted?.Invoke(Index);
            }
            else if (e.ChangedButton == MouseButton.Left)
            {
                _isPressed = true;
                _pressedAt = e.GetPosition(_strip._row).X + _strip._row.Offset;
                CaptureMouse();
                if (!_isCurrent)
                    _strip.Selected?.Invoke(Index);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_isPressed || _strip._row.TabWidth <= 0)
                return;
            double x = e.GetPosition(_strip._row).X + _strip._row.Offset;
            int from = Index, to = Math.Clamp((int)(x / _strip._row.TabWidth), 0, _strip._tabs.Count - 1);
            if (to == from || Math.Abs(x - _pressedAt) < 12)
                return;
            _strip._tabs.RemoveAt(from);
            _strip._tabs.Insert(to, this);
            _strip._row.Tabs.InvalidateArrange();
            _strip.Moved?.Invoke(from, to);
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            if (!_isPressed)
                return;
            _isPressed = false;
            ReleaseMouseCapture();
            e.Handled = true;
            if (Math.Abs(e.GetPosition(_strip._row).Y - _strip._row.ActualHeight / 2) > 90)
                _strip.PulledOut?.Invoke(Index);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || e.Key is not (Key.Enter or Key.Space))
                return;
            e.Handled = true;
            _strip.Selected?.Invoke(Index);
        }

        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Peer(this);

        private sealed class Peer(Tab owner) : System.Windows.Automation.Peers.FrameworkElementAutomationPeer(owner), System.Windows.Automation.Provider.IInvokeProvider
        {
            protected override System.Windows.Automation.Peers.AutomationControlType GetAutomationControlTypeCore() => System.Windows.Automation.Peers.AutomationControlType.Button;
            protected override string GetClassNameCore() => "Tab";
            public override object? GetPattern(System.Windows.Automation.Peers.PatternInterface pattern) => pattern == System.Windows.Automation.Peers.PatternInterface.Invoke ? this : base.GetPattern(pattern);
            public void Invoke() => owner.Dispatcher.BeginInvoke(() => owner._strip.Selected?.Invoke(owner.Index));
        }
    }
}
