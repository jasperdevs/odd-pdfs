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
using VerticalAlignment = System.Windows.VerticalAlignment;

namespace OddPdfs.UI;

/// <summary>Reads the pages out loud, sentence by sentence, and shows which one it is at.</summary>
internal sealed class ReadingBar : Border
{
    private static readonly (double Speed, string Name)[] Speeds = [(0.75, "Slow"), (1, "Usual speed"), (1.25, "Faster"), (1.6, "Fast")];

    private readonly FileView _view;
    private readonly ToolButton _go;
    private readonly ComboBox _voice = new() { MinWidth = 168, MaxWidth = 240, MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text, Margin = new Thickness(12, 0, 0, 0) };
    private readonly ComboBox _speed = new() { MinWidth = 128, MinHeight = Sizes.ControlHeight, FontSize = Sizes.Text, Margin = new Thickness(8, 0, 0, 0) };
    private CancellationTokenSource? _saying;
    private List<(int Start, int Length)> _sentences = [];
    private int _page, _at;
    private bool _isFilling;

    /// <summary>For tests, which make no sound.</summary>
    internal static Func<string, CancellationToken, Task>? SayInstead { get; set; }

    public ReadingBar(FileView view)
    {
        _view = view;
        Padding = new Thickness(12, 6, 12, 6);
        BorderThickness = new Thickness(0, 1, 0, 0);
        SetResourceReference(BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        SetResourceReference(BorderBrushProperty, "DividerStrokeColorDefaultBrush");
        Visibility = Visibility.Collapsed;
        _go = new ToolButton(Icons.Pause, "Pause", null, () => { if (IsSaying) Pause(); else Continue(); });
        _voice.Named(Ui.T("Voice"));
        _speed.Named(Ui.T("Speed"));
        foreach (var (_, name) in Speeds)
            _speed.Items.Add(Ui.T(name));
        _speed.SelectionChanged += (_, _) => Changed(() => SettingsStore.Now.ReadingSpeed = Speeds[Math.Max(0, _speed.SelectedIndex)].Speed);
        _voice.SelectionChanged += (_, _) => Changed(() => SettingsStore.Now.Voice = _voice.SelectedItem as string ?? "");
        var close = new ToolButton(Icons.Close, "Stop reading aloud", null, Stop);
        var parts = WindowParts.Row(2, new ToolButton(Icons.Left, "Sentence before", null, () => Move(-1), turns: true), _go, new ToolButton(Icons.Right, "Next sentence", null, () => Move(1), turns: true), _voice, _speed);
        parts.VerticalAlignment = VerticalAlignment.Center;
        Child = new DockPanel { Children = { close.Docked(Dock.Right), parts } };
        view.File.Changed += _ => Stop();
    }

    private bool IsSaying => _saying is not null;
    public bool IsOpen => Visibility == Visibility.Visible;

    private void Changed(Action set)
    {
        if (_isFilling)
            return;
        set();
        SettingsStore.Save();
        if (IsSaying)
            Continue();
    }

    public async Task StartAsync()
    {
        if (IsOpen)
        {
            Stop();
            return;
        }

        if (!_view.File.May(Rights.Copy))
            return;
        IReadOnlyList<string> voices;
        try
        {
            voices = SayInstead is null ? await Task.Run(Speaking.Voices) : ["Test"];
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogWarning("voices", ex.Message, ex);
            voices = [];
        }

        if (voices.Count == 0)
        {
            Question.Tell(_view.File.Window, "There is no voice", Ui.T(Speaking.Missing));
            return;
        }

        _isFilling = true;
        _voice.Items.Clear();
        foreach (string voice in voices)
            _voice.Items.Add(voice);
        _voice.SelectedIndex = Math.Max(0, voices.ToList().IndexOf(SettingsStore.Now.Voice));
        _voice.Visibility = voices.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _speed.SelectedIndex = Math.Max(0, Array.FindIndex(Speeds, speed => speed.Speed >= SettingsStore.Now.ReadingSpeed - 0.01));
        _isFilling = false;
        Visibility = Visibility.Visible;
        var (page, place) = _view.Reader.WhereToRead();
        if (!Load(page) && !Next())
        {
            Stop();
            _view.Say(Ui.T("There is no text to read from here on. Scanned pages can be made searchable first, in the menu."));
            return;
        }

        if (_page == page)
            _at = Math.Max(0, _sentences.FindIndex(sentence => sentence.Start + sentence.Length > place));
        Continue();
    }

    private bool Load(int page)
    {
        _page = page;
        _at = 0;
        _sentences = Sentences(page);
        return _sentences.Count > 0;
    }

    /// <summary>All of a page but what stands at the top or the bottom of every page, such as its number.</summary>
    private List<(int Start, int Length)> Sentences(int page)
    {
        var text = _view.File.Renderer.TextOf(page);
        var others = new HashSet<string>();
        foreach (int other in (int[])[page - 2, page - 1, page + 1, page + 2])
            if (other >= 0 && other < _view.File.PageCount)
                others.UnionWith(AtTheEdge(other).Select(line => line.Words));
        var found = new List<(int, int)>();
        int from = 0;
        void Add(int to) => found.AddRange(Split(text.Text[from..to]).Select(part => (part.Start + from, part.Length)));
        foreach (var (start, length, words) in AtTheEdge(page))
        {
            if (words.Length > 0 && !others.Contains(words))
                continue;
            Add(start);
            from = start + length;
        }

        Add(text.Text.Length);
        return found;
    }

    /// <summary>The lines in the margins, without their numbers.</summary>
    private List<(int Start, int Length, string Words)> AtTheEdge(int page)
    {
        var text = _view.File.Renderer.TextOf(page);
        double height = _view.File.Document.Sizes[page].Height;
        var found = new List<(int, int, string)>();
        for (int start = 0; start < text.Text.Length;)
        {
            int end = text.Text.IndexOf('\n', start);
            int length = (end < 0 ? text.Text.Length : end + 1) - start;
            var areas = text.LinesOf(start, length);
            if (areas.Count > 0 && (areas.All(area => area.Bottom < height * 0.09) || areas.All(area => area.Top > height * 0.91)))
                found.Add((start, length, string.Concat(text.Text.AsSpan(start, length).ToString().Where(char.IsLetter))));
            start += length;
        }

        return found;
    }

    /// <summary>The first page after this one that has text.</summary>
    private bool Next()
    {
        for (int page = _page + 1; page < _view.File.PageCount; page++)
            if (Load(page))
                return true;
        return false;
    }

    /// <summary>Where each sentence is. A line that ends is no end, but an empty line or a short title is one.</summary>
    internal static List<(int Start, int Length)> Split(string text)
    {
        var found = new List<(int, int)>();
        int start = 0;
        void End(int end)
        {
            while (start < end && char.IsWhiteSpace(text[start]))
                start++;
            int last = end;
            while (last > start && char.IsWhiteSpace(text[last - 1]))
                last--;
            if (text.AsSpan(start, last - start).ContainsAnyExceptInRange('\0', '/') )
                found.Add((start, last - start));
            start = end;
        }

        for (int i = 0; i < text.Length; i++)
        {
            char letter = text[i];
            bool isBreak = i + 1 >= text.Length || char.IsWhiteSpace(text[i + 1]);
            if (letter is '。' or '！' or '？' || letter is '.' or '!' or '?' or '…' && isBreak && !IsShortened(text, start, i) || i - start > 600 && char.IsWhiteSpace(letter))
                End(i + 1);
            else if (letter == '\n' && LineLength(text, i) < 40 && i + 1 < text.Length && !char.IsLower(text[i + 1]))
                End(i + 1);
        }

        End(text.Length);
        return found;
    }

    /// <summary>"Dr." and "3." and "e.g." go on.</summary>
    private static bool IsShortened(string text, int start, int dot)
    {
        if (text[dot] != '.' || dot + 2 >= text.Length)
            return false;
        int from = dot;
        while (from > start && !char.IsWhiteSpace(text[from - 1]))
            from--;
        string word = text[from..dot];
        return char.IsLower(text[dot + 2]) || word is "Dr" or "Mr" or "Mrs" or "Ms" or "Prof" or "St" or "No" or "Nr" or "vs" or "Fig" || word.Length == 1 && char.IsUpper(word[0]);
    }

    private static int LineLength(string text, int end)
    {
        int start = end;
        while (start > 0 && text[start - 1] != '\n')
            start--;
        return end - start;
    }

    private void Continue()
    {
        _saying?.Cancel();
        _saying = new CancellationTokenSource();
        Show();
        _ = SayOnAsync(_saying);
    }

    private async Task SayOnAsync(CancellationTokenSource mine)
    {
        try
        {
            while (!mine.IsCancellationRequested)
            {
                var (start, length) = _sentences[_at];
                var text = _view.File.Renderer.TextOf(_page);
                _view.Reader.ShowSpoken(_page, text.LinesOf(start, length));
                string words = System.Text.RegularExpressions.Regex.Replace(text.Text.Substring(start, length), @"\s+", " ");
                var now = SettingsStore.Now;
                string voice = _voice.SelectedItem as string ?? "";
                await (SayInstead is { } instead ? instead(words, mine.Token) : Task.Run(() => Speaking.SayAsync(words, voice, now.ReadingSpeed, mine.Token), mine.Token));
                if (mine.IsCancellationRequested)
                    return;
                if (++_at < _sentences.Count || Next())
                    continue;
                Stop();
                return;
            }
        }
        catch (OperationCanceledException)
        {
            // Someone paused, or went somewhere else.
        }
        catch (Exception ex)
        {
            AppDiagnostics.LogError("read-aloud", ex);
            Stop();
            Question.Tell(_view.File.Window, "Reading aloud did not work", ex.Message);
        }
    }

    private void Move(int by)
    {
        bool goesOn = IsSaying;
        Pause();
        if (_at + by >= 0 && _at + by < _sentences.Count)
            _at += by;
        else if (by > 0 && !Next())
            _at = Math.Max(0, _sentences.Count - 1);
        else if (by < 0)
        {
            int page = _page;
            while (--page >= 0 && !Load(page)) { }
            if (page < 0)
                Load(_page < 0 ? 0 : _page);
            else
                _at = _sentences.Count - 1;
        }

        if (_sentences.Count == 0)
        {
            Stop();
            return;
        }

        if (goesOn)
            Continue();
        else
            _view.Reader.ShowSpoken(_page, _view.File.Renderer.TextOf(_page).LinesOf(_sentences[_at].Start, _sentences[_at].Length));
    }

    private void Pause()
    {
        _saying?.Cancel();
        _saying = null;
        Show();
    }

    private void Show()
    {
        _go.IconOutline = IsSaying ? Icons.Pause : Icons.Play;
        _go.ToolTip = Ui.T(IsSaying ? "Pause" : "Go on");
        AutomationProperties.SetName(_go, Ui.T(IsSaying ? "Pause" : "Go on"));
    }

    public void Stop()
    {
        Pause();
        if (!IsOpen)
            return;
        Visibility = Visibility.Collapsed;
        _view.Reader.ShowSpoken(-1, []);
    }
}
