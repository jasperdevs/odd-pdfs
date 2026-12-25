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
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;

namespace OddPdfs.UI;

/// <param name="Scale">Pixels per point.</param>
/// <param name="Area">The part of the page, in pixels at that scale.</param>
internal readonly record struct Picture(BitmapSource Image, double Scale, Int32Rect Area, int Version, bool Dark);

internal enum PictureKind { Page, Detail, Small }

/// <param name="Area">The part of the page to draw, in pixels at that scale, or none for the whole page.</param>
internal readonly record struct Job(int Page, PictureKind Kind, double Scale, Int32Rect Area, bool Dark);

/// <summary>
/// Draws the pages of one document in the background, one after the other: what can be seen now comes first, and what
/// nobody wants any more is dropped halfway. Everything but the drawing happens on the thread of the window.
/// </summary>
internal sealed class PageRenderer : IDisposable
{
    /// <summary>A page with more pixels is drawn smaller, and the part that can be seen in full.</summary>
    public const double MostPixels = 9_000_000;
    private const long MostMemory = 140_000_000;

    private readonly PdfDocument _document;
    private readonly System.Windows.Threading.Dispatcher _dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
    private readonly object _gate = new();
    private readonly Dictionary<object, List<Job>> _wanted = [];
    private readonly Dictionary<(int Page, PictureKind Kind), (Picture Picture, long Used)> _pictures = [];
    private readonly Dictionary<int, PageText> _texts = [];
    private readonly HashSet<int> _textsWanted = [];
    private readonly Queue<Job> _drafts = new();
    private readonly Dictionary<int, Picture> _ready = [];
    private CancellationTokenSource? _stop;
    private (object Owner, Job Job)? _current;
    private bool _isRunning, _isClosed, _comesBack;
    private int _version;
    private long _clock;

    public PageRenderer(PdfDocument document) => _document = document;

    /// <summary>A page has a new picture, or its text is here now.</summary>
    public event Action<int>? Drawn;

    public int Version => _version;

    /// <param name="moved">Where each page was before, or null when nothing can be said about that.</param>
    public void Changed(int?[]? moved)
    {
        lock (_gate)
        {
            _version++;
            _stop?.Cancel();
            _wanted.Clear();
            _textsWanted.Clear();
            _drafts.Clear();
            _ready.Clear();
        }

        _texts.Clear();
        var before = new Dictionary<(int, PictureKind), (Picture, long)>(_pictures);
        _pictures.Clear();
        if (moved is null)
            return;
        // The old picture stays until the new one is there, so nothing flashes.
        for (int page = 0; page < moved.Length; page++)
            foreach (var kind in (PictureKind[])[PictureKind.Page, PictureKind.Detail, PictureKind.Small])
                if (moved[page] is { } was && before.TryGetValue((was, kind), out var picture))
                    _pictures[(page, kind)] = picture;
    }

    public Picture? Get(int page, PictureKind kind)
    {
        if (!_pictures.TryGetValue((page, kind), out var found))
            return null;
        _pictures[(page, kind)] = (found.Picture, ++_clock);
        return found.Picture;
    }

    /// <summary>
    /// Rough pictures of pages that have none, for the frame that is drawn right now. Paper without anything on it looks
    /// broken while someone scrolls. The wait is so short that nobody sees it, and what takes longer comes later.
    /// </summary>
    public void Hurry(IEnumerable<int> pages, Func<int, double> scale, bool dark)
    {
        var missing = pages.Where(page => !_pictures.ContainsKey((page, PictureKind.Page)) && !_pictures.ContainsKey((page, PictureKind.Small))).ToList();
        if (missing.Count == 0)
            return;
        lock (_gate)
        {
            _drafts.Clear();
            foreach (int page in missing)
                _drafts.Enqueue(new Job(page, PictureKind.Page, scale(page), default, dark));
            // The sharp one of another page can wait. It is begun again after this.
            if (_current is { } current && !missing.Contains(current.Job.Page) && _stop is { IsCancellationRequested: false })
            {
                _comesBack = true;
                _stop.Cancel();
            }
        }

        Run();
        var since = System.Diagnostics.Stopwatch.StartNew();
        lock (_gate)
        {
            while (missing.Exists(page => !_ready.ContainsKey(page)) && LongestWait - (int)since.ElapsedMilliseconds is > 0 and var left && Monitor.Wait(_gate, left)) { }
        }

        TakeReady();
    }

    private const int LongestWait = 14;

    private void TakeReady()
    {
        lock (_gate)
        {
            foreach (var (page, picture) in _ready)
                if (picture.Version == _version && !_pictures.ContainsKey((page, PictureKind.Page)))
                    _pictures[(page, PictureKind.Page)] = (picture, ++_clock);
            _ready.Clear();
        }
    }

    /// <summary>Everything that one part of the window needs now, the most important first. What it asked for before is forgotten.</summary>
    public void Want(object owner, List<Job> jobs)
    {
        jobs.RemoveAll(job => _pictures.TryGetValue((job.Page, job.Kind), out var there) && IsDone(there.Picture, job));
        lock (_gate)
        {
            // What is being drawn is in no list any more. Only who asked for it can say that it isn't needed.
            if (_current is { } current && ReferenceEquals(current.Owner, owner) && _stop is { IsCancellationRequested: false } && !jobs.Remove(current.Job))
                _stop.Cancel();
            else if (_comesBack && _current is { } pushed && ReferenceEquals(pushed.Owner, owner))
                _comesBack = jobs.Contains(pushed.Job);
            _wanted[owner] = jobs;
        }

        Run();
    }

    private bool IsDone(Picture there, Job job) =>
        there.Version == _version && Math.Abs(there.Scale - job.Scale) < 1e-6 && there.Dark == job.Dark && (job.Kind != PictureKind.Detail || there.Area.Equals(job.Area));

    private void Run()
    {
        lock (_gate)
        {
            if (_isRunning || _isClosed || _wanted.Values.All(list => list.Count == 0) && _textsWanted.Count == 0 && _drafts.Count == 0)
                return;
            _isRunning = true;
        }

        _ = Task.Run(Work);
    }

    private void Work()
    {
        while (true)
        {
            Job? next = null;
            int text = -1, version;
            bool isDraft = false;
            object? from;
            CancellationTokenSource stop;
            lock (_gate)
            {
                var (owner, list) = _wanted.Where(one => one.Value.Count > 0).OrderBy(one => one.Value[0].Kind).FirstOrDefault();
                if (_isClosed || list is null && _textsWanted.Count == 0 && _drafts.Count == 0)
                {
                    _isRunning = false;
                    return;
                }

                if (_drafts.TryDequeue(out var draft))
                    (next, isDraft) = (draft, true);
                else if (list is not null && (_textsWanted.Count == 0 || list[0].Kind != PictureKind.Small))
                {
                    next = list[0];
                    list.RemoveAt(0);
                }
                else
                {
                    text = _textsWanted.First();
                    _textsWanted.Remove(text);
                }

                from = owner;
                _comesBack = false;
                _current = next is { } started && !isDraft ? (owner, started) : null;
                _stop = stop = new CancellationTokenSource();
                version = _version;
            }

            try
            {
                if (next is { } job)
                {
                    var picture = Draw(job, version, stop);
                    if (isDraft)
                    {
                        // The window may be waiting for it. If it isn't any more, it has to hear of it.
                        lock (_gate)
                        {
                            if (picture is not null && picture.Value.Version == _version)
                                _ready[job.Page] = picture.Value;
                            Monitor.PulseAll(_gate);
                        }

                        _dispatcher.BeginInvoke(() =>
                        {
                            if (_isClosed || picture is null)
                                return;
                            TakeReady();
                            Drawn?.Invoke(job.Page);
                        });
                    }
                    else if (picture is not null)
                        _dispatcher.BeginInvoke(() => Keep(job, picture.Value));
                    else
                    {
                        // The window needed something else first. If nobody asked for other pages meanwhile, this one is still wanted.
                        lock (_gate)
                            if ((_comesBack || !stop.IsCancellationRequested) && version == _version && _wanted.TryGetValue(from!, out var again) && !again.Contains(job))
                                again.Insert(0, job);
                    }
                }
                else
                {
                    var read = _document.View.GetAllText(text);
                    _dispatcher.BeginInvoke(() =>
                    {
                        if (version != _version)
                            return;
                        _texts[text] = read;
                        Drawn?.Invoke(text);
                    });
                }
            }
            catch (ObjectDisposedException)
            {
                // The document was changed meanwhile, and whoever needs the page asks again.
            }
            catch (Exception ex)
            {
                // One page that can't be drawn must not keep the others from it.
                AppDiagnostics.LogWarning("draw", ex.Message, ex);
            }
            finally
            {
                lock (_gate)
                {
                    _current = null;
                    _stop = null;
                }

                stop.Dispose();
            }
        }
    }

    private Picture? Draw(Job job, int version, CancellationTokenSource stop)
    {
        var view = _document.View;
        if (job.Page >= view.PageCount)
            return null;
        var area = job.Area;
        if (area.Width == 0)
        {
            var (width, height) = view.GetSize(job.Page);
            area = new Int32Rect(0, 0, Math.Max(1, (int)Math.Round(width * job.Scale)), Math.Max(1, (int)Math.Round(height * job.Scale)));
        }

        var pixels = System.Buffers.ArrayPool<byte>.Shared.Rent(area.Width * area.Height * 4);
        try
        {
            if (!view.Draw(job.Page, job.Scale, area.X, area.Y, area.Width, area.Height, pixels.AsSpan(0, area.Width * area.Height * 4), stop: stop))
                return null;
            if (job.Dark)
                DarkPage.Apply(pixels, area, job.Scale, DarkPage.Photos(view, job.Page));
            var image = BitmapSource.Create(area.Width, area.Height, 96, 96, PixelFormats.Bgr32, null, pixels, area.Width * 4);
            image.Freeze();
            return new Picture(image, job.Scale, area, version, job.Dark);
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(pixels);
        }
    }

    private void Keep(Job job, Picture picture)
    {
        if (_isClosed || picture.Version != _version)
            return;
        _pictures[(job.Page, job.Kind)] = (picture, ++_clock);
        long memory = _pictures.Values.Sum(one => MemoryOf(one.Picture));
        foreach (var (key, old) in _pictures.OrderBy(one => one.Value.Used).ToList())
        {
            if (memory <= MostMemory || key == (job.Page, job.Kind))
                break;
            memory -= MemoryOf(old.Picture);
            _pictures.Remove(key);
        }

        Drawn?.Invoke(job.Page);
    }

    private static long MemoryOf(Picture picture) => picture.Image.PixelWidth * 4L * picture.Image.PixelHeight;

    /// <summary>Lets go of everything but the small pictures, when the document is not in front any more.</summary>
    public void Rest()
    {
        lock (_gate)
        {
            _wanted.Clear();
            _stop?.Cancel();
        }

        foreach (var key in _pictures.Keys.Where(key => key.Kind != PictureKind.Small).ToList())
            _pictures.Remove(key);
        _texts.Clear();
    }

    /// <summary>The text of a page if it is there already. Otherwise it is read, and <see cref="Drawn"/> says when it is.</summary>
    public PageText? TextIfRead(int page)
    {
        if (_texts.TryGetValue(page, out var text))
            return text;
        lock (_gate)
            _textsWanted.Add(page);
        Run();
        return null;
    }

    public bool IsRead(int page) => _texts.TryGetValue(page, out var text) && text.Text.Length > 0;

    public PageText TextOf(int page)
    {
        if (_texts.TryGetValue(page, out var text))
            return text;
        if (_texts.Count > 60)
            _texts.Clear();
        return _texts[page] = _document.View.GetAllText(page);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _isClosed = true;
            _stop?.Cancel();
            _wanted.Clear();
        }

        _pictures.Clear();
        _texts.Clear();
    }
}

/// <summary>Turns a page dark: light becomes dark, red stays red, and photos stay as they are.</summary>
internal static class DarkPage
{
    /// <summary>What white becomes. Pure black next to white letters is hard on the eyes.</summary>
    public const byte Darkest = 30;

    public static Color Paper => Color.FromRgb(Darkest, Darkest, Darkest);

    /// <summary>A scan is one picture as large as the page. That is paper, not a photo.</summary>
    public static IReadOnlyList<RectD> Photos(PdfView view, int page)
    {
        var (width, height) = view.GetSize(page);
        return [.. view.GetPictures(page).Where(picture => picture.Width * picture.Height < width * height * 0.6)];
    }

    public static void Apply(byte[] pixels, Int32Rect area, double scale, IReadOnlyList<RectD> pictures)
    {
        var kept = pictures.Select(picture => (
                Left: (int)Math.Round(picture.Left * scale) - area.X, Top: (int)Math.Round(picture.Top * scale) - area.Y,
                Right: (int)Math.Round(picture.Right * scale) - area.X, Bottom: (int)Math.Round(picture.Bottom * scale) - area.Y))
            .Where(place => place.Right > 0 && place.Bottom > 0 && place.Left < area.Width && place.Top < area.Height).ToList();
        Parallel.For(0, area.Height, new ParallelOptions { MaxDegreeOfParallelism = 4 }, y =>
        {
            var row = pixels.AsSpan(y * area.Width * 4, area.Width * 4);
            int x = 0;
            while (x < area.Width)
            {
                int until = area.Width;
                bool isPicture = false;
                foreach (var place in kept)
                {
                    if (y < place.Top || y >= place.Bottom || place.Right <= x || place.Left >= until)
                        continue;
                    if (place.Left <= x)
                    {
                        (isPicture, until) = (true, Math.Min(area.Width, place.Right));
                        break;
                    }

                    until = place.Left;
                }

                if (!isPicture)
                    Turn(row[(x * 4)..(until * 4)]);
                x = until;
            }
        });
    }

    private static void Turn(Span<byte> row)
    {
        for (int i = 0; i < row.Length; i += 4)
        {
            int b = row[i], g = row[i + 1], r = row[i + 2];
            int shift = 255 - Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            row[i] = Lift(b + shift);
            row[i + 1] = Lift(g + shift);
            row[i + 2] = Lift(r + shift);
        }

        static byte Lift(int value) => (byte)(Darkest + value * (240 - Darkest) / 255);
    }
}
