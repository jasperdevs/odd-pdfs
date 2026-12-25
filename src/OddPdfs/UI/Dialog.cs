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
using ComboBox = System.Windows.Controls.ComboBox;
using FontFamily = System.Windows.Media.FontFamily;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace OddPdfs.UI;

/// <summary>A small window that asks something: some content, a line that says how it is going, and the answers.</summary>
internal class Dialog : Window
{
    protected static string T(string text) => Ui.T(text);

    protected StackPanel Body { get; }
    protected TextBlock Status { get; } = Ui.Text("", quiet: true);
    private Border? _footer;
    private readonly DockPanel _layout = new();

    public Dialog(Window? owner, string title, double width = Sizes.DialogWidth)
    {
        Body = new Growing(this) { Margin = WindowParts.Edge };
        Title = T(title);
        Width = width;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        FontFamily = UiChrome.UiFontFamily;
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        SetResourceReference(ForegroundProperty, "TextFillColorPrimaryBrush");
        if (owner is { IsVisible: true })
        {
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        Status.Margin = new Thickness(0, 12, 0, 0);
        AutomationProperties.SetLiveSetting(Status, AutomationLiveSetting.Polite);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || !CanClose)
                return;
            e.Handled = true;
            if (!MenuSizes.CloseList(this))
                Close();
        };
        // Without this the keys would still go to the window behind it.
        Focusable = true;
        FocusVisualStyle = null;
        Loaded += (_, _) =>
        {
            if (!IsKeyboardFocusWithin)
                Focus();
        };
        // Another one can still be open, and then the keys are for that one.
        Closed += (_, _) => (Owner?.OwnedWindows.OfType<Dialog>().LastOrDefault(other => other.IsVisible && other != this) ?? Owner)?.Activate();
    }

    /// <summary>
    /// Outside of Windows, what comes into an open window is measured for the room it has, and the window never hears that it
    /// needs more. A message at its end would be there, and nobody would see it.
    /// </summary>
    private sealed class Growing(Window window) : StackPanel
    {
        private double _height = double.NaN;

        protected override System.Windows.Size MeasureOverride(System.Windows.Size available)
        {
            var wanted = base.MeasureOverride(available);
            if (!double.IsNaN(_height) && Math.Abs(wanted.Height - _height) > 0.5)
                _ = Dispatcher.BeginInvoke(window.InvalidateMeasure);
            _height = wanted.Height;
            return wanted;
        }
    }

    private Rect Room => WindowPlacement.WorkAreaOf(Owner ?? this);

    private void StayOnScreen()
    {
        if (!IsLoaded)
            return;
        var room = Room;
        double top = Math.Max(room.Top, Math.Min(Top, room.Bottom - ActualHeight));
        if (Math.Abs(top - Top) > 0.5)
            Top = top;
    }

    /// <summary>False while something goes on that must not be left halfway.</summary>
    protected virtual bool CanClose => true;

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = !CanClose;
        base.OnClosing(e);
    }

    /// <summary>Puts it together. The last thing a constructor does.</summary>
    protected void Build(UIElement? about, params UIElement[] answers)
    {
        Status.Visibility = Status.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        Body.Children.Add(Status);
        if (about is FrameworkElement first)
            first.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        if (about is not null || answers.Length > 0)
        {
            _footer = WindowParts.Footer(about, answers);
            _layout.Children.Add(_footer.Docked(Dock.Bottom));
        }
        else
        {
            Body.Margin = new Thickness(Sizes.WindowEdge);
        }

        // On a small screen the middle is scrolled, and the title and the answers stay where they can be seen.
        _layout.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = Body });
        Content = _layout;
        LocalizationService.ApplyTo(this);
        WindowReveal.ShowWhenDrawn(this);
        UiScale.ApplyToWindow(this, _layout, scaleWindowBounds: true);
        MaxHeight = Math.Max(240, Room.Height);
        Loaded += (_, _) => StayOnScreen();
        SizeChanged += (_, _) => StayOnScreen();
        OddSnapWindowChrome.BlendTitleBar(this);
    }

    /// <summary>A small button for whoever wants to do the same again in a script.</summary>
    /// <param name="line">Null when it can't be a command yet, for example because the file was never saved.</param>
    protected ToolButton CopyAsCommand(Func<string?> line) => new(Icons.Terminal, "Copy as command", null, async () =>
    {
        if (line() is not { } text)
        {
            Say(T("Save the file first. A command needs its name."));
            return;
        }

        await Copying.SetText(text);
        Say(T("Copied. Paste it into a terminal."));
    });

    protected void Say(string text, bool working = false)
    {
        Status.Text = text;
        Status.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        WindowParts.ShowWorking(Status, working);
    }

    protected static FrameworkElement Labeled(string label, FrameworkElement control, double top = 12)
    {
        var text = Ui.Text(T(label));
        text.Margin = new Thickness(0, 0, 0, 6);
        if (AutomationProperties.GetName(control) is null or "")
            AutomationProperties.SetName(control, T(label));
        return new StackPanel { Margin = new Thickness(0, top, 0, 0), Children = { text, control } };
    }

    protected static ComboBox Choice(int selected, params string[] names)
    {
        var box = new ComboBox { MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text };
        foreach (string name in names)
            box.Items.Add(T(name));
        box.SelectedIndex = selected;
        return MenuSizes.Follow(box);
    }

    protected static System.Windows.Controls.CheckBox Check(string text)
    {
        var box = new System.Windows.Controls.CheckBox { Content = T(text), FontSize = Sizes.Text, Margin = new Thickness(0, 12, 0, 0) };
#if WINDOWS
        box.Padding = new Thickness(0, box.Padding.Top, 0, box.Padding.Bottom);
#endif
        return box;
    }

    protected static TextBox Entry(string text = "", string placeholder = "") =>
        new() { Text = text, PlaceholderText = placeholder.Length > 0 ? T(placeholder) : "", ClearButtonEnabled = false, FontSize = Sizes.Text };
}

/// <summary>A question with up to three answers, for when yes and no are not enough.</summary>
internal sealed class Question : Dialog
{
    private int _answer = -1;

    private Question(Window? owner, string title, string message, string[] answers) : base(owner, title)
    {
        var text = Ui.Text(message);
        text.LineHeight = 20;
        Body.Children.Add(text);
        var buttons = new List<UIElement>();
        // Names of files are long. What does not fit beside each other goes below each other, and nothing is cut off.
        double wide = answers.Sum(answer => Math.Max(Sizes.AnswerWidth, WidthOf(T(answer)) + 44) + 8);
        bool isStacked = wide > 560;
        if (!isStacked)
            Width = Math.Max(Width, wide + 2 * Sizes.WindowEdge);
        for (int i = 0; i < answers.Length; i++)
        {
            int number = i;
            var button = WindowParts.Answer(answers[i], () => { _answer = number; Close(); }, does: i == answers.Length - 1, cancels: i == 0);
            button.IsDefault = i == answers.Length - 1;
            buttons.Add(button);
        }

        if (isStacked)
        {
            var stack = new StackPanel { Margin = new Thickness(0, 20, 0, 0) };
            foreach (var button in buttons.OfType<FrameworkElement>().Reverse())
            {
                button.Margin = new Thickness(0, 8, 0, 0);
                button.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
                stack.Children.Add(button);
            }

            Body.Children.Add(stack);
            Build(null);
        }
        else
        {
            Build(null, [.. buttons]);
        }

        Loaded += (_, _) => ((UIElement)buttons[^1]).Focus();
    }

    private static double WidthOf(string text)
    {
        var words = Ui.Text(text);
        words.TextWrapping = TextWrapping.NoWrap;
        words.FontWeight = FontWeights.SemiBold; // as on a button
        words.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        return words.DesiredSize.Width;
    }

    /// <summary>For tests, which answer by themselves.</summary>
    internal static Func<string, string, string[], int>? AnswerInstead { get; set; }

    internal static Question ForTest(Window? owner, string title, string message, params string[] answers) => new(owner, title, message, answers);

    /// <param name="answers">From the one that does nothing to the one that is meant.</param>
    /// <returns>Which one, or 0 when the window was closed.</returns>
    public static int Ask(Window? owner, string title, string message, params string[] answers)
    {
        if (AnswerInstead is not null)
            return AnswerInstead(title, message, answers);
        var window = new Question(owner, title, message, answers);
        window.ShowDialog();
        return Math.Max(0, window._answer);
    }

    public static void Tell(Window? owner, string title, string message) => Ask(owner, title, message, "OK");
}

/// <summary>Asks for the password of a file.</summary>
internal sealed class PasswordDialog : Dialog
{
    private readonly PasswordBox _box = new() { FontSize = Sizes.Text };
    private readonly Func<string, bool> _try;
    private bool _isRight;

    private PasswordDialog(Window? owner, string message, Func<string, bool> attempt) : base(owner, "Password")
    {
        _try = attempt;
        Body.Children.Add(Ui.Text(message));
        _box.Margin = new Thickness(0, 12, 0, 0);
        _box.Named(T("Password"));
        Body.Children.Add(_box);
        var open = WindowParts.Answer("Open", Try, does: true);
        open.IsDefault = true;
        Build(null, WindowParts.Answer("Cancel", Close, cancels: true), open);
        Loaded += (_, _) => _box.Focus();
    }

    private void Try()
    {
        if (_try(_box.Password))
        {
            _isRight = true;
            Close();
            return;
        }

        Say(T("The password is not right."));
        _box.Clear();
        _box.Focus();
    }

    /// <param name="attempt">Whether it is the right one.</param>
    public static bool Ask(Window? owner, string message, Func<string, bool> attempt)
    {
        var window = new PasswordDialog(owner, message, attempt);
        window.ShowDialog();
        return window._isRight;
    }
}
