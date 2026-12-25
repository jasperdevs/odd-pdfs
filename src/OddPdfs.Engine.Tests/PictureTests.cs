using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Tests;

public sealed class PictureTests
{
    /// <summary>A photo of paper that gets darker to one side, with a pen stroke on it.</summary>
    private static Pictures.Raw Paper(int width, int height, bool withInk)
    {
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                bool ink = withInk && x is > 100 and < 300 && Math.Abs(y - 120 - 20 * Math.Sin(x / 20d)) < 3;
                byte light = ink ? (byte)30 : (byte)(230 - x * 90 / width);
                int at = (y * width + x) * 4;
                (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (light, light, ink ? (byte)120 : light, 255);
            }

        return new Pictures.Raw(width, height, rgba);
    }

    [Fact]
    public void TakesASignatureOffItsPaper()
    {
        var signature = SignaturePhoto.Clean(Paper(400, 240, true));
        Assert.NotNull(signature);
        // Cut to the stroke, which is about 200 wide and 46 high.
        Assert.InRange(signature.Width, 195, 220);
        Assert.InRange(signature.Height, 40, 60);
        Assert.Equal(0, signature.Rgba[3]);
        int inked = Enumerable.Range(0, signature.Width * signature.Height).Count(i => signature.Rgba[i * 4 + 3] > 200);
        Assert.InRange(inked, 700, 3000);
    }

    [Fact]
    public void FindsNoSignatureOnEmptyPaper() => Assert.Null(SignaturePhoto.Clean(Paper(400, 240, false)));

    [Theory]
    [InlineData(90, "ECAFDB")]
    [InlineData(180, "FEDCBA")]
    [InlineData(270, "BDFACE")]
    public void TurnsPictures(int degrees, string expected)
    {
        // AB, CD, EF from top to bottom.
        var rgba = "ABCDEF".SelectMany(letter => new byte[] { (byte)letter, 0, 0, 255 }).ToArray();
        var turned = Pictures.Turn(new Pictures.Raw(2, 3, rgba), degrees);
        Assert.Equal(degrees == 180 ? (2, 3) : (3, 2), (turned.Width, turned.Height));
        Assert.Equal(expected, string.Concat(Enumerable.Range(0, 6).Select(i => (char)turned.Rgba[i * 4])));
    }

    [Fact]
    public void MakesPicturesSmallerButNeverLarger()
    {
        var picture = Paper(400, 240, true);
        var small = Pictures.Shrink(picture, 100);
        Assert.Equal((100, 60), (small.Width, small.Height));
        var same = Pictures.Shrink(picture, 1000);
        Assert.Equal((400, 240), (same.Width, same.Height));
        var read = Pictures.Read(Pictures.ToPng(small));
        Assert.Equal(small.Rgba, read!.Rgba);
    }

    [Fact]
    public void ScansBecomeSearchableAndLookTheSame()
    {
        using var written = Samples.Open(Samples.Pages("Garden"));
        Assert.False(Scans.IsScan(written.View, 0));
        byte[] picture = Pictures.ToPng(written.View.DrawPage(0, 2));
        using var scan = PdfDocument.Create((edit, pages) => pages.Add(Pictures.AddPage(edit, picture)!.Value));
        Assert.True(Scans.IsScan(scan.View, 0));
        byte[] before = scan.View.DrawPage(0, 1).Pixels;
        var shape = scan.View.GetShape(0);
        scan.Change("Text", edit => Scans.AddWords(edit, scan.PageList[0], shape, [("Garden", new RectD(20, 20, 120, 40)), ("حديقة", new RectD(20, 60, 120, 80)), ("花园", new RectD(20, 100, 120, 120))]));
        Assert.Equal(before, scan.View.DrawPage(0, 1).Pixels);
        foreach (string word in new[] { "garden", "حديقة", "花园" })
        {
            var hit = Assert.Single(scan.View.GetText(0).Find(word, false, false));
            var place = scan.View.GetText(0).LinesOf(hit.Start, hit.Length);
            Assert.InRange(place[0].Middle.X, 20, 120);
        }
    }

    [Fact]
    public void ShowsWhatSmallerWouldBeWithoutChangingAnything()
    {
        using var document = PdfDocument.Create((edit, pages) => pages.Add(Pictures.AddPage(edit, Samples.Photo(900, 600))!.Value));
        long before = document.Measure();
        Assert.Equal(before, document.Bytes().Length);
        var tried = document.TrySmaller(SmallerOptions.Strong);
        Assert.True(tried.Length < before, $"{tried.Length} of {before}");
        Assert.Equal(before, document.Measure());
        Assert.False(document.CanUndo);
        using var smaller = PdfDocument.Open(tried);
        Assert.Equal(1, smaller.View.PageCount);
    }

    [Fact]
    public void GivesAwayACopyWithoutThePassword()
    {
        using var document = Samples.Open(Samples.Pages("Private"));
        document.SetLock("Password", new PasswordLock("open me", null));
        byte[] locked = document.Bytes();
        Assert.Throws<PasswordNeededException>(() => Samples.Open(locked));
        using var opened = Samples.Open(locked, "open me");
        var free = new MemoryStream();
        opened.WriteUnlocked(free);
        using var copy = Samples.Open(free.ToArray());
        Assert.Contains("Private", copy.TextOf(0));
    }
}
