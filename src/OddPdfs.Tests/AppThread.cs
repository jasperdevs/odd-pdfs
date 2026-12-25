using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OddPdfs.Services;
using OddPdfs.UI;
using OddSnap;
using OddSnap.Services;
using Application = System.Windows.Application;
using Theme = OddSnap.Presentation.Theme;

namespace OddPdfs.Desktop.Tests;

/// <summary>The one thread with windows, as in OddPdfs.Desktop.Tests, but with the real windows of Windows.</summary>
internal static class AppThread
{
    private static readonly Dispatcher Dispatcher;
    public static string Folder { get; } = Directory.CreateTempSubdirectory("oddpdfs-tests-").FullName;

    static AppThread()
    {
        AppStoragePaths.Override = Path.Combine(Folder, "data");
        FileActions.AreAllowed = false;
        using var ready = new ManualResetEventSlim();
        Dispatcher? made = null;
        var thread = new Thread(() =>
        {
            made = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(made));
            var app = new App { OnlyHasResources = true, ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.InitializeComponent();
            Letters.Register();
            PictureKinds.Register();
            ready.Set();
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "Windows" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        Dispatcher = made!;
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(Folder, true); }
            catch (IOException) { }
        };
    }

    private static readonly Lock OneAtATime = new();

    public static void Run(Action test)
    {
        // A test that waits lets the thread go on, and another one would change the look of its windows.
        using var _ = OneAtATime.EnterScope();
        Exception? problem = null;
        Dispatcher.Invoke(() =>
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
            }
        });
        if (problem is not null)
            ExceptionDispatchInfo.Throw(problem);
    }

    public static void Settle()
    {
        var frame = new DispatcherFrame();
        Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    public static void Wait(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var end = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        end.Tick += (_, _) => { end.Stop(); frame.Continue = false; };
        end.Start();
        Dispatcher.PushFrame(frame);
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

    public static void UseLook(bool mac, bool dark)
    {
        // The system says which one it is, and tests may not change that.
        typeof(Theme).GetProperty(nameof(Theme.IsDark))!.GetSetMethod(true)!.Invoke(null, [dark]);
        typeof(App).GetMethod("ApplyFluentControlTheme", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.Invoke(null, null);
        Settle();
    }

    public static string? Pictures { get; } = Environment.GetEnvironmentVariable("ODDPDFS_TEST_PICTURES") is { Length: > 0 } folder ? Directory.CreateDirectory(folder).FullName : null;

    public static void Save(Window window, string name, double scale = 1.25)
    {
        Settle();
        if (Pictures is null)
            return;
        var content = (FrameworkElement)window.Content;
        var picture = new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth * scale), (int)Math.Ceiling(window.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var back = new DrawingVisual();
        using (var drawing = back.RenderOpen())
            drawing.DrawRectangle(window.Background is SolidColorBrush { Color.A: 255 } solid ? solid : new SolidColorBrush(Theme.BgPrimary), null, new Rect(0, 0, window.ActualWidth, window.ActualHeight));
        picture.Render(back);
        picture.Render(content);
        var file = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        using var to = File.Create(Path.Combine(Pictures, name + ".png"));
        file.Save(to);
    }
}
