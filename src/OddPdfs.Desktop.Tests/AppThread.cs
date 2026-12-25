using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using Avalonia.Headless;
using Avalonia.Threading;
using OddPdfs.Services;
using OddPdfs.UI;
using OddSnap;
using OddSnap.Desktop.Tests;
using OddSnap.Services;
using OddSnap.Toolkit;
using OddSnap.UI;
using SkiaSharp;

namespace OddPdfs.Desktop.Tests;

/// <summary>The one thread that all windows of a program live on. They are only in memory. After OddSnap's own.</summary>
internal static class AppThread
{
    private static readonly System.Collections.Concurrent.BlockingCollection<Action> Work = [];
    public static QuietDesktop Quiet { get; } = new();
    public static string Folder { get; } = Directory.CreateTempSubdirectory("oddpdfs-tests-").FullName;

    static AppThread()
    {
        // Before anything reads a path: never the files of whose computer this is.
        AppStoragePaths.Override = Path.Combine(Folder, "data");
        FileActions.AreAllowed = false;
        var thread = new Thread(() =>
        {
            HostApp.Platform = builder => builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
            OddSnap.Toolkit.Desktop.Current = Quiet;
            HostApp.PopupsStayInside = true;
            HostApp.Start();
            Letters.Register();
            PictureKinds.Register();
            foreach (var work in Work.GetConsumingEnumerable())
                work();
        })
        { IsBackground = true, Name = "Windows" };
        thread.Start();
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(Folder, true); }
            catch (IOException) { }
        };
    }

    public static void Run(Action test, double minutes = 3)
    {
        Exception? problem = null;
        using var done = new ManualResetEventSlim();
        Work.Add(() =>
        {
            try
            {
                SettingsStore.Use(new Settings { IsSetUp = true });
                test();
            }
            catch (Exception ex)
            {
                problem = ex;
            }
            finally
            {
                Question.AnswerInstead = null;
                FilePicking.ChooseInstead = null;
                SignatureDialog.AnswerInstead = null;
                done.Set();
            }
        });
        if (!done.Wait(TimeSpan.FromMinutes(minutes)))
            throw new TimeoutException("The window did not finish.");
        if (problem is not null)
            ExceptionDispatchInfo.Throw(problem);
    }

    public static void Settle()
    {
        for (int i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    /// <summary>Lets time go by as it does in the app: timers only run while the loop does.</summary>
    public static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        using var end = new Timer(_ => Dispatcher.UIThread.Post(() => frame.Continue = false), null, milliseconds, Timeout.Infinite);
        Dispatcher.UIThread.PushFrame(frame);
        Settle();
    }

    public static void Until(Func<bool> isSo, string what, int seconds = 30)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!isSo())
        {
            if (clock.Elapsed.TotalSeconds > seconds)
                throw new TimeoutException("Waited too long for: " + what);
            Wait(20);
        }
    }

    public static T Finish<T>(Task<T> task)
    {
        Until(() => task.IsCompleted, "work in the background");
        return task.GetAwaiter().GetResult();
    }

    public static void Finish(Task task)
    {
        Until(() => task.IsCompleted, "work in the background");
        task.GetAwaiter().GetResult();
    }

    public static void UseLook(bool mac, bool dark, GlassKind? glass = null)
    {
        bool isNew = System.Windows.Application.Current is null || SystemLook.IsMac != mac;
        SystemLook.IsMac = OddSnap.Helpers.HotkeyFormatter.IsMacStyle = mac;
        LocalizationService.ForgetLanguages();
        Quiet.Glass = glass ?? (mac ? GlassKind.Liquid : GlassKind.None);
        Quiet.IsDark = dark;
        Quiet.Accent = mac ? System.Drawing.Color.FromArgb(0, 122, 255) : System.Drawing.Color.FromArgb(0x35, 0x84, 0xE4);
        if (isNew)
        {
            var app = new App { OnlyHasResources = true };
            OddSnap.Presentation.Theme.OnSystemThemeChanged();
            App.ApplyFluentControlTheme();
            app.InitializeComponent();
            OddPdfs.UI.MenuSizes.Register();
        }

        OddSnap.Presentation.Theme.OnSystemThemeChanged();
        App.ApplyFluentControlTheme();
        Settle();
    }

    // Using it

    public static Avalonia.Input.RawInputModifiers CommandKey => OperatingSystem.IsMacOS() ? Avalonia.Input.RawInputModifiers.Meta : Avalonia.Input.RawInputModifiers.Control;

    private static (Avalonia.Controls.TopLevel Top, Avalonia.Point At) Place(FrameworkElement element, Point? at)
    {
        var surface = (ViewSurface)element.Surface!;
        var point = element.TransformToAncestor(surface.Root).Transform(at ?? new Point(element.RenderSize.Width / 2, element.RenderSize.Height / 2));
        var top = Avalonia.Controls.TopLevel.GetTopLevel(surface.View)!;
        return (top, Avalonia.VisualExtensions.TranslatePoint(surface.View, new Avalonia.Point(point.X, point.Y), top)!.Value);
    }

    public static void Click(FrameworkElement element, Point? where = null, Avalonia.Input.MouseButton button = Avalonia.Input.MouseButton.Left)
    {
        var (top, at) = Place(element, where);
        top.MouseMove(at);
        top.MouseDown(at, button);
        top.MouseUp(at, button);
        Settle();
    }

    public static void Hover(FrameworkElement element, Point where)
    {
        var (top, at) = Place(element, where);
        top.MouseMove(at);
        Settle();
    }

    /// <summary>Presses, moves through all of these places, and lets go at the last.</summary>
    public static void Turn(FrameworkElement element, double by, Point? where = null)
    {
        var (top, at) = Place(element, where);
        top.MouseWheel(at, new Avalonia.Vector(0, by));
        Settle();
    }

    public static void Drag(FrameworkElement element, params Point[] places) => Drag(element, 0, places);

    /// <summary>With a rest at each place, as somebody does who looks where to go.</summary>
    public static void DragSlowly(FrameworkElement element, params Point[] places) => Drag(element, 150, places);

    private static void Drag(FrameworkElement element, int rest, Point[] places)
    {
        var (top, at) = Place(element, places[0]);
        top.MouseMove(at);
        top.MouseDown(at, Avalonia.Input.MouseButton.Left);
        foreach (var place in places.Skip(1))
        {
            (_, at) = Place(element, place);
            top.MouseMove(at, Avalonia.Input.RawInputModifiers.LeftMouseButton);
            Settle();
            if (rest > 0)
                Wait(rest);
        }

        top.MouseUp(at, Avalonia.Input.MouseButton.Left);
        Settle();
    }

    public static void Type(Window window, string text)
    {
        Avalonia.Controls.TopLevel.GetTopLevel(((ViewSurface)window.Surface!).View)!.KeyTextInput(text);
        Settle();
    }

    public static void Press(Window window, Avalonia.Input.PhysicalKey key, Avalonia.Input.RawInputModifiers modifiers = default)
    {
        var top = Avalonia.Controls.TopLevel.GetTopLevel(((ViewSurface)window.Surface!).View)!;
        top.KeyPressQwerty(key, modifiers);
        // Some keys close the window as soon as they are down.
        if (top.PlatformImpl is not null)
            top.KeyReleaseQwerty(key, modifiers);
        Settle();
    }

    /// <summary>Everything of this type that can be seen in there.</summary>
    public static IEnumerable<T> Inside<T>(Visual from) where T : UIElement
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            if (VisualTreeHelper.GetChild(from, i) is not UIElement { IsVisible: true } child)
                continue;
            if (child is T found)
                yield return found;
            foreach (var deeper in Inside<T>(child))
                yield return deeper;
        }
    }

    // Pictures

    public static string? Pictures { get; } = Environment.GetEnvironmentVariable("ODDPDFS_TEST_PICTURES") is { Length: > 0 } folder ? Directory.CreateDirectory(folder).FullName : null;

    /// <summary>Pictures are see-through where the glass is, and something else is put behind them.</summary>
    public static bool KeepsGlassOpen { get; set; }

    /// <summary>What a window looks like now, in this many pixels per unit.</summary>
    public static void Save(Window window, string name, double scale = 1.25)
    {
        Settle();
        if (Pictures is null)
            return;
        using var picture = Draw(window.Surface!, scale);
        using var file = File.Create(Path.Combine(Pictures, name + ".png"));
        picture.Encode(file, SKEncodedImageFormat.Png, 100);
    }

    /// <summary>The window with the menu that is open over it.</summary>
    public static void SaveWithPopup(string name)
    {
        Settle();
        if (Pictures is null)
            return;
        Avalonia.Controls.TopLevel.GetTopLevel(PopupSurface.All.Last().View)!.CaptureRenderedFrame()?.Save(Path.Combine(Pictures, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    private static SKBitmap Draw(Surface surface, double scale)
    {
        var size = surface.Root.RenderSize;
        var picture = new SKBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(picture);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale((float)(scale / surface.Scale));
        Glass.Collect(() => surface.Draw(canvas));
        if (KeepsGlassOpen)
            return picture;
        // What the system has behind the glass: here plain grey, never a color of ours.
        using var behind = new SKPaint { Color = SystemLook.IsDark ? new SKColor(0x26, 0x27, 0x2B) : new SKColor(0xEC, 0xEC, 0xEE), BlendMode = SKBlendMode.DstOver };
        canvas.ResetMatrix();
        canvas.DrawRect(new SKRect(0, 0, picture.Width, picture.Height), behind);
        return picture;
    }
}
