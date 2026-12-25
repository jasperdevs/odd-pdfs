using OddPdfs.Engine.Viewing;

namespace OddPdfs.Services;

/// <summary>
/// The words of a whole file, for searching. Reading a page takes a moment, and in a book that adds up to seconds. So every
/// page is read once, beginning while someone still types, and searching again takes no time.
/// </summary>
internal sealed class FileWords(PdfView view, int count) : IDisposable
{
    private readonly string?[] _pages = new string?[count];
    private readonly CancellationTokenSource _stop = new();
    private int _isReading;

    public PdfView View => view;
    public int Count => count;

    /// <exception cref="ObjectDisposedException">The file was changed.</exception>
    public string Of(int page) => _pages[page] ??= view.GetAllText(page).Text;

    /// <summary>Reads ahead, from this page on.</summary>
    public void Prepare(int from)
    {
        if (Interlocked.Exchange(ref _isReading, 1) == 1)
            return;
        var stop = _stop.Token;
        _ = Task.Run(() =>
        {
            try
            {
                for (int i = 0; i < count && !stop.IsCancellationRequested; i++)
                    _ = Of((from + i) % count);
            }
            catch (Exception ex) when (ex is ObjectDisposedException or OddPdfs.Engine.Format.PdfFormatException)
            {
                // Then whoever searches hears of it.
            }
        }, stop);
    }

    public void Dispose() => _stop.Cancel();
}
