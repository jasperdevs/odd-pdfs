using System.Diagnostics;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Tests;

/// <summary>
/// The main jobs stay quick. The limits are about twenty times what a normal computer needs, so a slow machine passes, and
/// a change that makes something take much longer does not. The numbers against other apps are in docs-internal/SPEED.md.
/// </summary>
[Collection("Alone")]
public sealed class SpeedTests(ITestOutputHelper output)
{
    private const int Count = 1000;

    private static readonly Lazy<byte[]> Long = new(() => Samples.Pages([.. Enumerable.Range(1, Count).Select(page =>
        page == Count ? "The last page has the word zanzibar" : $"Page {page} has a few words that are not looked for")]));

    [Fact]
    public void OpensAtOnce() => Within(200, () =>
    {
        using var document = Samples.Open(Long.Value);
        document.View.DrawPage(0, 1.25);
    });

    [Fact]
    public void FindsAWordOnTheLastPage() => Within(1500, () =>
    {
        using var document = Samples.Open(Long.Value);
        Assert.Equal([Count - 1], Enumerable.Range(0, Count).Where(page => document.View.GetText(page).Find("zanzibar").Count > 0));
    });

    [Fact]
    public void TurnsAPageAndSaves() => Within(800, () =>
    {
        using var document = Samples.Open(Long.Value);
        document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 90));
        Assert.NotEmpty(document.Bytes());
    });

    [Fact]
    public void Merges() => Within(3000, () =>
    {
        using var one = Samples.Open(Long.Value);
        using var merged = PdfDocument.Create((edit, pages) =>
        {
            for (int i = 0; i < 3; i++)
                pages.AddRange(Pages.Import(edit, one.Copy(), Enumerable.Range(0, Count)));
        });
        Assert.NotEmpty(merged.Bytes());
        Assert.Equal(3 * Count, merged.View.PageCount);
    });

    [Fact]
    public void ShrinksAPhoto()
    {
        byte[] photo = Samples.Photo(2000, 1500);
        Within(1000, () => Assert.NotEmpty(PictureWork.Photo(photo, 2000, 1500, 3, 1000, 750, 75)!));
    }

    /// <summary>The best of three counts, because other things run on the machine as well.</summary>
    private void Within(int most, Action job)
    {
        _ = Long.Value;
        double best = double.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            var clock = Stopwatch.StartNew();
            job();
            best = Math.Min(best, clock.Elapsed.TotalMilliseconds);
        }
        output.WriteLine($"{best:0} ms, and {most} ms are allowed");
        Assert.True(best < most, $"It took {best:0} ms, and {most} ms are allowed.");
    }
}
