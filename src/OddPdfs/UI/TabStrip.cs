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
    private const double Widest = 230, Narrowest = 64;

    private readonly List<Tab> _tabs = [];
    private readonly Row _row;
    private readonly ToolButton _add;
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
        _row.Children.Add(_add);
        Children.Add(_row);
        ClipToBounds = true;
        this.Named(Ui.T("Open files"));
    }

    public void Show(IReadOnlyList<(string Title, string? Path, bool IsUnsaved)> files, int current)
    {
        while (_tabs.Count > files.Count)
        {
            _row.Children.Remove(_tabs[^1]);
            _tabs.RemoveAt(_tabs.Count - 1);
        }

        while (_tabs.Count < files.Count)
        {
            var tab = new Tab(this);
            _tabs.Add(tab);
            _row.Children.Insert(_tabs.Count - 1, tab);
        }

        _current = current;
        for (int i = 0; i < files.Count; i++)
            _tabs[i].Show(files[i].Title, files[i].Path, files[i].IsUnsaved, i == current);
        _add.Visibility = files.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _row.InvalidateMeasure();
    }

    /// <summary>All tabs as wide as each other, and narrower when there are many.</summary>
    private sealed class Row(TabStrip strip) : Panel
    {
        private double _width;

        protected override Size MeasureOverride(Size availableSize)
        {
            strip._add.Measure(availableSize);
            double room = (double.IsInfinity(availableSize.Width) ? 2000 : availableSize.Width) - strip._add.DesiredSize.Width - 8;
            _width = strip._tabs.Count == 0 ? 0 : Math.Floor(Math.Clamp(room / strip._tabs.Count, Narrowest, Widest));
            double height = 0;
            foreach (var tab in strip._tabs)
            {
                tab.Measure(new Size(_width, availableSize.Height));
                height = Math.Max(height, tab.DesiredSize.Height);
            }

            return new Size(_width * strip._tabs.Count + strip._add.DesiredSize.Width + 4, double.IsInfinity(availableSize.Height) ? height : availableSize.Height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            for (int i = 0; i < strip._tabs.Count; i++)
                strip._tabs[i].Arrange(new Rect(i * _width, 0, _width, finalSize.Height));
            strip._add.Arrange(new Rect(strip._tabs.Count * _width + 4, 0, strip._add.DesiredSize.Width, finalSize.Height));
            return finalSize;
        }

        public double TabWidth => _width;
    }

    private sealed class Tab : Border
    {
        private readonly TabStrip _strip;
        private readonly TextBlock _title = Ui.Text("");
        private readonly ToolButton _close;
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
            Child = new DockPanel { Children = { new Grid { Width = 24, Children = { _close, _dot } }.Docked(Dock.Right), _title } };
            MouseEnter += (_, _) => Look();
            MouseLeave += (_, _) => Look();
        }

        private int Index => _strip._tabs.IndexOf(this);

        public void Show(string title, string? path, bool isUnsaved, bool isCurrent)
        {
            _title.Text = title;
            ToolTip = path ?? title;
            (_isUnsaved, _isCurrent) = (isUnsaved, isCurrent);
            AutomationProperties.SetName(this, isUnsaved ? Ui.T("{0}, not saved", title) : title);
            AutomationProperties.SetHelpText(this, isCurrent ? Ui.T("On") : "");
            Look();
        }

        private void Look()
        {
            if (_isCurrent)
                SetResourceReference(BackgroundProperty, "SubtleFillColorSecondaryBrush");
            else if (IsMouseOver)
                SetResourceReference(BackgroundProperty, "SubtleFillColorTertiaryBrush");
            else
                Background = Brushes.Transparent;
            _title.SetResourceReference(TextBlock.ForegroundProperty, _isCurrent ? "TextFillColorPrimaryBrush" : "TextFillColorSecondaryBrush");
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
                _strip.MenuWanted?.Invoke(Index);
            else if (e.ChangedButton == MouseButton.Left)
            {
                _isPressed = true;
                _pressedAt = e.GetPosition(_strip._row).X;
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
            double x = e.GetPosition(_strip._row).X;
            int from = Index, to = Math.Clamp((int)(x / _strip._row.TabWidth), 0, _strip._tabs.Count - 1);
            if (to == from || Math.Abs(x - _pressedAt) < 12)
                return;
            _strip._tabs.RemoveAt(from);
            _strip._tabs.Insert(to, this);
            _strip._row.InvalidateArrange();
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
