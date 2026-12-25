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
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using Orientation = System.Windows.Controls.Orientation;
using TextBlock = System.Windows.Controls.TextBlock;
using ToolTip = System.Windows.Controls.ToolTip;
using VerticalAlignment = System.Windows.VerticalAlignment;
using System.Collections.Concurrent;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace OddPdfs.UI;

/// <summary>Small things that every window here needs.</summary>
internal static class Ui
{
    public static string T(string text) => LocalizationService.Translate(text);
    public static string T(string text, params object?[] values) => string.Format(System.Globalization.CultureInfo.CurrentCulture, LocalizationService.Translate(text), values);

    /// <summary>"1 page" and "3 pages": some languages have more forms, so both are texts of their own.</summary>
    public static string Count(int number, string one, string many) => number == 1 ? T(one) : T(many, number);

    public static TextBlock Text(string text, double size = Sizes.Text, bool quiet = false, bool bold = false)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
        block.SetResourceReference(TextBlock.ForegroundProperty, quiet ? "TextFillColorSecondaryBrush" : "TextFillColorPrimaryBrush");
        return block;
    }

    public static string SizeOf(long bytes) => bytes switch
    {
        < 1000 => T("{0} bytes", bytes),
        < 1_000_000 => T("{0} KB", Math.Max(1, Math.Round(bytes / 1000d))),
        < 1_000_000_000 => T("{0} MB", (bytes / 1_000_000d).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)),
        _ => T("{0} GB", (bytes / 1_000_000_000d).ToString("0.00", System.Globalization.CultureInfo.CurrentCulture)),
    };

    public static T Named<T>(this T element, string name) where T : UIElement
    {
        AutomationProperties.SetName(element, name);
        return element;
    }

    public static T At<T>(this T element, int column = 0, int row = 0) where T : UIElement
    {
        Grid.SetColumn(element, column);
        Grid.SetRow(element, row);
        return element;
    }

    public static T Docked<T>(this T element, Dock side) where T : UIElement
    {
        DockPanel.SetDock(element, side);
        return element;
    }

    public static Color ToColor(string text)
    {
        try
        {
            return System.Drawing.ColorTranslator.FromHtml(text) is var c ? Color.FromRgb(c.R, c.G, c.B) : Colors.Black;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            return Colors.Black;
        }
    }

    public static Ink ToInk(string text) => ToColor(text) is var c ? new Ink(c.R, c.G, c.B) : default;

    /// <summary>What to tell someone about a problem. The texts of .NET are in English and name classes.</summary>
    public static string Explain(Exception problem) => problem switch
    {
        PasswordNeededException => T("The password is not right."),
        PdfFormatException => T("This file is damaged, or it is not a PDF."),
        FileChangedException => T("Another program changed this file. Open it again to go on with the new version."),
        FileTooLargeException => T("On Windows, files can have up to 4 GB."),
        DirectoryNotFoundException => T("This folder is not there any more."),
        FileNotFoundException => T("The file is not there any more."),
        UnauthorizedAccessException => T("There is no permission to write here."),
        IOException io when (io.HResult & 0xFFFF) is 112 or 39 || io.HResult == 28 => T("There is not enough space on the disk."),
        IOException io when (io.HResult & 0xFFFF) is 32 or 33 => T("Another program is using this file."),
        IOException io when (io.HResult & 0xFFFF) is 80 or 183 => T("There is a file with this name already."),
        OutOfMemoryException => T("There is not enough memory for this."),
        _ => problem.Message,
    };

    public static void OpenAddress(string address)
    {
        // Only what a browser or a mail program opens: a file may name any program on this computer.
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https" or "mailto"))
            return;
        try
        {
            using var _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("open-address", ex);
        }
    }
}

/// <summary>One of the <see cref="Icons"/>, in the color of the text around it.</summary>
internal sealed class IconView : FrameworkElement
{
    private static readonly ConcurrentDictionary<string, Geometry> Outlines = new();
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register("Fill", typeof(Brush), typeof(IconView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private string _icon;

    /// <param name="turns">It points somewhere, so it is the other way around in languages that read from the right.</param>
    public IconView(string icon, double size = Sizes.PictureIcon, bool turns = false)
    {
        _icon = icon;
        Width = Height = size;
        IsHitTestVisible = false;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;
        SetResourceReference(FillProperty, "TextFillColorPrimaryBrush");
        if (!turns)
            LocalizationService.SetIsLeftToRight(this, true);
    }

    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

    public string Icon
    {
        get => _icon;
        set
        {
            if (_icon == value)
                return;
            _icon = value;
            InvalidateVisual();
        }
    }

    public static Geometry Outline(string icon) => Outlines.GetOrAdd(icon, static text =>
    {
        var outline = Geometry.Parse(text);
        if (outline.CanFreeze)
            outline.Freeze();
        return outline;
    });

    protected override void OnRender(DrawingContext drawing)
    {
        double scale = Math.Min(RenderSize.Width, RenderSize.Height) / 20;
        if (scale <= 0)
            return;
        drawing.PushTransform(new ScaleTransform(scale, scale));
        drawing.DrawGeometry(Fill, null, Outline(_icon));
        drawing.Pop();
    }
}

/// <summary>
/// A flat button of a toolbar: only its icon, until the mouse is over it. The buttons of the systems are for what a
/// window asks; twenty of those in a row would be all one sees.
/// </summary>
internal class ToolButton : Border
{
    private readonly IconView? _icon;
    private readonly TextBlock? _text;
    private bool _isOn, _isPressed;
    protected bool IsPressed => _isPressed;

    public event Action? Click;

    /// <param name="key">The shortcut for it, which the tip shows too.</param>
    /// <param name="opens">It opens a menu, which a small arrow shows.</param>
    public ToolButton(string? icon, string name, string? key = null, Action? clicked = null, bool showText = false, bool opens = false, bool turns = false)
    {
        string translated = Ui.T(name);
        Name = translated;
        Height = Sizes.ControlHeight;
        MinWidth = Sizes.ControlHeight;
        CornerRadius = new CornerRadius(ControlRadius);
        Focusable = true;
        Background = Brushes.Transparent;
        SnapsToDevicePixels = true;
        var content = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (icon is not null)
            content.Children.Add(_icon = new IconView(icon, turns: turns));
        if (showText || icon is null)
        {
            _text = Ui.Text(translated);
            _text.VerticalAlignment = VerticalAlignment.Center;
            _text.TextWrapping = TextWrapping.NoWrap;
            _text.Margin = new Thickness(icon is null ? 0 : 6, 0, 2, 0);
            content.Children.Add(_text);
        }

        if (opens)
            content.Children.Add(new IconView(Icons.Down, 12) { Margin = new Thickness(4, 0, 0, 0) });
        if (showText || opens || icon is null)
            Padding = new Thickness(8, 0, 8, 0);
        Child = content;
        if (!showText || key is not null)
            ToolTip = key is null ? translated : $"{translated} ({HotkeyFormatter.Shown(key)})";
        AutomationProperties.SetName(this, translated);
        if (clicked is not null)
            Click += clicked;
        IsEnabledChanged += (_, _) => Show();
        MouseEnter += (_, _) => Show();
        MouseLeave += (_, _) => { _isPressed = false; Show(); };
    }

    /// <summary>With something else in it than an icon and a word.</summary>
    protected ToolButton(UIElement content, string name, Action clicked)
    {
        Name = name;
        CornerRadius = new CornerRadius(ControlRadius);
        Focusable = true;
        Background = Brushes.Transparent;
        Child = content;
        AutomationProperties.SetName(this, name);
        Click += clicked;
        MouseEnter += (_, _) => Show();
        MouseLeave += (_, _) => { _isPressed = false; Show(); };
    }

    public static double ControlRadius => Math.Max(4, Look.ControlRadius);
    public new string Name { get; }

    public string? IconOutline { get => _icon?.Icon; set { if (_icon is not null && value is not null) _icon.Icon = value; } }
    public string? Label
    {
        get => _text?.Text;
        set
        {
            if (_text is null || value is null)
                return;
            _text.Text = value;
        }
    }

    /// <summary>Whether what it does is on. A tool in use has the accent color, anything else a quiet background.</summary>
    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (_isOn == value)
                return;
            _isOn = value;
            AutomationProperties.SetHelpText(this, value ? Ui.T("On") : "");
            Show();
        }
    }

    public bool IsTool { get; init; }

    /// <summary>For words without an icon, which would look like text and not like something to click.</summary>
    public bool HasFrame { get => _hasFrame; init { _hasFrame = value; Show(); } }

    private readonly bool _hasFrame;

    protected virtual void Show()
    {
        Opacity = IsEnabled ? 1 : 0.4;
        string? background = _isOn && IsTool ? "AccentFillColorDefaultBrush" : _isPressed ? "SubtleFillColorTertiaryBrush" : IsMouseOver && IsEnabled || _isOn ? "SubtleFillColorSecondaryBrush" : null;
        if (background is null && _hasFrame)
            background = "ControlFillColorDefaultBrush";
        if (_hasFrame)
        {
            BorderThickness = new Thickness(1);
            SetResourceReference(BorderBrushProperty, _isOn ? "AccentFillColorDefaultBrush" : "ControlStrokeColorDefaultBrush");
        }

        if (background is null)
            Background = Brushes.Transparent;
        else
            SetResourceReference(BackgroundProperty, background);
        string text = _isOn && IsTool ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush";
        _icon?.SetResourceReference(IconView.FillProperty, text);
        _text?.SetResourceReference(TextBlock.ForegroundProperty, text);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _isPressed = true;
        CaptureMouse();
        Show();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        bool was = _isPressed;
        _isPressed = false;
        ReleaseMouseCapture();
        Show();
        e.Handled = true;
        if (was && new Rect(RenderSize).Contains(e.GetPosition(this)))
            Press();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key is not (Key.Enter or Key.Space))
            return;
        e.Handled = true;
        Press();
    }

    /// <summary>The mouse is let go without a click.</summary>
    protected void LetGo()
    {
        _isPressed = false;
        ReleaseMouseCapture();
        Show();
    }

    public void Press()
    {
        if (IsEnabled)
            Click?.Invoke();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(ToolButton owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;
        protected override string GetClassNameCore() => nameof(ToolButton);
        protected override bool IsControlElementCore() => true;
        protected override bool IsContentElementCore() => true;
        public override object? GetPattern(PatternInterface patternInterface) => patternInterface == PatternInterface.Invoke ? this : base.GetPattern(patternInterface);
        public void Invoke() => owner.Dispatcher.BeginInvoke(owner.Press);
    }
}

/// <summary>One line of a list that is clicked, like a chapter or a file.</summary>
internal sealed class RowButton : ToolButton
{
    /// <summary>For a row that has keys of its own, such as Delete. They go to the one that was clicked.</summary>
    public bool TakesKeys { get; init; }

    protected override void OnMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (TakesKeys)
            Focus();
        _pressedAt = e.GetPosition(this);
    }

    /// <summary>For a row that can be moved with the mouse: where it is now, and whether it was let go there.</summary>
    public Action<System.Windows.Point, bool>? Carried { get; init; }
    public bool IsCarried { get; private set; }
    private System.Windows.Point? _pressedAt;

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Carried is null || _pressedAt is not { } from)
            return;
        var at = e.GetPosition(this);
        if (!IsCarried && Math.Abs(at.X - from.X) + Math.Abs(at.Y - from.Y) < 8)
            return;
        IsCarried = true;
        Carried(at, false);
    }

    protected override void OnMouseLeftButtonUp(System.Windows.Input.MouseButtonEventArgs e)
    {
        _pressedAt = null;
        if (IsCarried)
        {
            IsCarried = false;
            LetGo();
            e.Handled = true;
            Carried!(e.GetPosition(this), true);
            return;
        }

        base.OnMouseLeftButtonUp(e);
    }

    /// <summary>It stays where it was.</summary>
    public void StopCarrying()
    {
        (_pressedAt, IsCarried) = (null, false);
        LetGo();
    }

    public RowButton(UIElement content, string name, Action clicked) : base(content, name, clicked)
    {
        Padding = new Thickness(8, 6, 8, 6);
        MinHeight = Sizes.ControlHeight;
    }
}
