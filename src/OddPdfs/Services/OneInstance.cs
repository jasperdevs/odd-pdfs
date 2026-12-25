using System.IO;
using System.IO.Pipes;
using System.Text;
using OddSnap.Services;

namespace OddPdfs.Services;

/// <summary>
/// A file that is opened while OddPDFs runs becomes a tab in it. The second program hands over the names and ends.
/// </summary>
internal static class OneInstance
{
    private static Mutex? _mutex;
    private static CancellationTokenSource? _stop;

    private static string Name => RunningWindow.NameFor(AppStoragePaths.DataDirectory);

    /// <returns>Whether this is the first one, which goes on.</returns>
    public static bool Start(IReadOnlyList<string> files, Action<string[]> opened)
    {
        _mutex = new Mutex(false, Name);
        bool isFirst;
        try
        {
            isFirst = _mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            isFirst = true;
        }

        if (!isFirst && Tell(files))
            return false;
        // The other one does not answer: better two windows than none.
        if (isFirst)
        {
            _stop = new CancellationTokenSource();
            _ = Task.Run(() => ListenAsync(opened, _stop.Token));
        }

        return true;
    }

    public static void Stop() => _stop?.Cancel();

    internal static bool Tell(IReadOnlyList<string> files) => RunningWindow.Tell(AppStoragePaths.DataDirectory, files, problem: ex => AppDiagnostics.LogWarning("one-instance.tell", ex.Message));

    private static async Task ListenAsync(Action<string[]> opened, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                limit.CancelAfter(5000);
                using var text = new MemoryStream();
                await pipe.CopyToAsync(text, limit.Token);
                if (text.Length < 1_000_000)
                    opened(Encoding.UTF8.GetString(text.ToArray()).Split('\0', StringSplitOptions.RemoveEmptyEntries));
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                AppDiagnostics.LogWarning("one-instance.listen", ex.Message);
                await Task.Delay(1000, CancellationToken.None);
            }
        }
    }
}
