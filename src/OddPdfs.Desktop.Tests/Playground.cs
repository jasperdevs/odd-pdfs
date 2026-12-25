using System.Windows;
using System.Windows.Threading;
using Avalonia.Headless;
using Avalonia.Input;
using OddPdfs.Services;
using OddPdfs.UI;
using OddSnap.Toolkit;
using static OddPdfs.Desktop.Tests.AppThread;
using Point = Avalonia.Point;

namespace OddPdfs.Desktop.Tests;

/// <summary>
/// The app without a screen, for somebody who tries it from outside. With ODDPDFS_PLAY set to a folder, it reads lines from
/// "do.txt" there, does them with the mouse and the keyboard, and answers with "done.txt" and a picture of the window in front.
/// </summary>
public sealed class Playground
{
    private static readonly string? Room = Environment.GetEnvironmentVariable("ODDPDFS_PLAY");
    private static readonly List<string> Said = [];
    private static string[] _chosen = [];
    private static int _pictures;

    [Fact]
    public void Somebody_tries_the_app()
    {
        if (Room is not { Length: > 0 })
            return;
        Run(() =>
        {
            UseLook(mac: false, dark: Environment.GetEnvironmentVariable("ODDPDFS_PLAY_DARK") is not null);
            FilePicking.ChooseInstead = (title, name) =>
            {
                Said.Add($"[The window of the system for files opened: \"{title}\"{(name is null ? "" : $", with the name \"{name}\"")}. It was answered with: {(_chosen.Length == 0 ? "Cancel" : string.Join(", ", _chosen))}]");
                var answer = _chosen;
                _chosen = [];
                return answer;
            };
            OddSnap.App.BringScrollBarsBack();
            var first = new UI.MainWindow { Width = 1180, Height = 780 };
            first.Show();
            var waiting = new Queue<string>();
            var next = DateTime.UtcNow;
            bool isAsked = false;
            var frame = new Avalonia.Threading.DispatcherFrame();
            var clock = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
            clock.Tick += (_, _) =>
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                if (UI.MainWindow.All.Count == 0)
                {
                    // As when somebody starts it again.
                    Said.Add("[The app was closed, and started again.]");
                    new UI.MainWindow { Width = 1180, Height = 780 }.Show();
                    return;
                }

                if (DateTime.UtcNow < next || _isTyping)
                    return;
                if (waiting.TryDequeue(out string? line))
                {
                    next = DateTime.UtcNow.AddMilliseconds(120);
                    // Not from here: a dialog that opens comes back only when it is closed.
                    if (line.StartsWith("wait ", StringComparison.Ordinal))
                        next = DateTime.UtcNow.AddMilliseconds(int.Parse(line[5..]));
                    else
                        Avalonia.Threading.Dispatcher.UIThread.Post(() => Do(line));
                    if (waiting.Count == 0)
                        next = next.AddMilliseconds(500);
                    return;
                }

                if (isAsked)
                {
                    isAsked = false;
                    Avalonia.Threading.Dispatcher.UIThread.Post(Answer);
                }

                string orders = Path.Combine(Room, "do.txt");
                if (!File.Exists(orders))
                    return;
                try
                {
                    var all = File.ReadAllLines(orders);
                    File.Delete(orders);
                    foreach (string order in all.Where(order => order.Trim().Length > 0))
                        waiting.Enqueue(order.Trim());
                }
                catch (IOException)
                {
                    return; // Another program looks at it right now. Without this, the clock would stop for good.
                }

                isAsked = true;
            };
            clock.Start();
            Avalonia.Threading.Dispatcher.UIThread.PushFrame(frame);
            clock.Stop();
        }, minutes: 120);
    }

    private static List<Window> Windows => [.. System.Windows.Application.Current!.Windows.Cast<Window>().Where(window => window.IsVisible)];

    private static Avalonia.Controls.TopLevel Front => Avalonia.Controls.TopLevel.GetTopLevel(((ViewSurface)Windows[^1].Surface!).View)!;

    private static void Answer()
    {
        var windows = Windows;
        string name = $"picture-{++_pictures}.png";
        Settle();
        Front.CaptureRenderedFrame()?.Save(Path.Combine(Room!, name), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        var lines = new List<string>(Said) { $"Picture: {Path.Combine(Room!, name)}", "Open windows, the last one is in front and gets the mouse and the keyboard: " + string.Join(" | ", windows.Select(window => $"\"{window.Title}\"")) };
        Said.Clear();
        string answer = Path.Combine(Room!, "done.txt");
        File.WriteAllLines(answer + ".new", lines);
        File.Move(answer + ".new", answer, true);
    }

    private static async Task SayClipboard() => Said.Add("[On the clipboard: " + await Clipboards.GetText() + "]");

    private static bool _isTyping;

    private static void Do(string line)
    {
        try
        {
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var held = RawInputModifiers.None;
            foreach (string word in words)
                held |= word switch { "ctrl" => RawInputModifiers.Control, "shift" => RawInputModifiers.Shift, "alt" => RawInputModifiers.Alt, _ => RawInputModifiers.None };
            var numbers = words.Skip(1).Select(word => double.TryParse(word, System.Globalization.CultureInfo.InvariantCulture, out double number) ? number : (double?)null).OfType<double>().ToList();
            Point At(int which) => new(numbers[which * 2], numbers[which * 2 + 1]);
            var top = Front;
            switch (words[0])
            {
                case "click" or "right" or "middle" or "double":
                    var button = words[0] switch { "right" => MouseButton.Right, "middle" => MouseButton.Middle, _ => MouseButton.Left };
                    top.MouseMove(At(0), held);
                    top.MouseDown(At(0), button, held);
                    top.MouseUp(At(0), button, held);
                    if (words[0] == "double")
                    {
                        top.MouseDown(At(0), button, held);
                        top.MouseUp(At(0), button, held);
                    }

                    break;
                case "move":
                    top.MouseMove(At(0), held);
                    break;
                case "drag":
                    top.MouseMove(At(0), held);
                    top.MouseDown(At(0), MouseButton.Left, held);
                    for (int i = 1; i < numbers.Count / 2; i++)
                        for (int step = 1; step <= 8; step++)
                        {
                            top.MouseMove(At(i - 1) + (At(i) - At(i - 1)) * (step / 8d), held | RawInputModifiers.LeftMouseButton);
                            Settle();
                        }

                    top.MouseUp(At(numbers.Count / 2 - 1), MouseButton.Left, held);
                    break;
                case "scroll":
                    top.MouseWheel(At(0), new Avalonia.Vector(0, -numbers[2]), held);
                    break;
                case "key":
                    var keys = words[1].Split('+');
                    foreach (string key in keys[..^1])
                        held |= key switch { "ctrl" => RawInputModifiers.Control, "shift" => RawInputModifiers.Shift, "alt" => RawInputModifiers.Alt, _ => throw new ArgumentException("No such key: " + key) };
                    var pressed = Enum.Parse<PhysicalKey>(keys[^1].Length == 1 && char.IsDigit(keys[^1][0]) ? "Digit" + keys[^1] : keys[^1] switch { "plus" => "Equal", "minus" => "Minus", "left" or "right" or "up" or "down" => "Arrow" + keys[^1], var other => other }, true);
                    top.KeyPressQwerty(pressed, held);
                    if (top.PlatformImpl is not null)
                        top.KeyReleaseQwerty(pressed, held);
                    break;
                case "type":
                    // Each letter lets the clock go on, and the next order must not come in the middle of a word.
                    _isTyping = true;
                    foreach (char letter in line["type ".Length..])
                        top.KeyTextInput(letter.ToString());
                    _isTyping = false;
                    break;
                case "choose":
                    _chosen = line["choose ".Length..].Split('|', StringSplitOptions.TrimEntries);
                    break;
                case "drop":
                    // While pages are arranged, they fall on these. Everywhere else, they are opened.
                    var fallen = line["drop ".Length..].Split('|', StringSplitOptions.TrimEntries);
                    _ = UI.MainWindow.All[^1] is { Current: { IsOrganizing: true } arranged } ? arranged.InsertFilesAsync(fallen, arranged.File.PageCount) : UI.MainWindow.All[^1].OpenAsync(fallen);
                    break;
                case "size":
                    (Windows[0].Width, Windows[0].Height) = (numbers[0], numbers[1]);
                    break;
                case "close":
                    Windows[0].Close();
                    break;
                case "look":
                    break;
                case "clipboard":
                    _ = SayClipboard();
                    break;
                default:
                    Said.Add("[No such order: " + line + "]");
                    break;
            }
        }
        catch (Exception ex)
        {
            Said.Add($"[\"{line}\" did not work: {ex.GetType().Name}: {ex.Message}]");
        }
    }
}
