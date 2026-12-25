using System.Diagnostics;
using OddPdfs.Engine.Editing;

namespace OddPdfs.Engine.Tests;

/// <summary>By themselves, because they measure memory and time.</summary>
[CollectionDefinition("Alone", DisableParallelization = true)]
public sealed class Alone;

/// <summary>Files as large as the ones that make other apps slow.</summary>
[Collection("Alone")]
public sealed class LargeTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("oddpdfs-large-").FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void ThousandsOfPagesStayQuick()
    {
        string path = Path.Combine(_folder, "Many pages.pdf");
        File.WriteAllBytes(path, Samples.Pages([.. Enumerable.Range(1, 5000).Select(number => "Page " + number)]));
        var clock = Stopwatch.StartNew();
        using var document = PdfDocument.Open(path);
        Assert.Equal(5000, document.View.PageCount);
        document.Change("Move", edit => Pages.Set(edit, [document.PageList[4999], .. document.PageList.Take(4999)]));
        document.Change("Delete", edit => Pages.Set(edit, [.. document.PageList.Skip(2000)]));
        document.Undo();
        Assert.Contains("Page 5000", document.TextOf(0));
        document.Save();
        // Much more than it takes, because the machines of GitHub are sometimes slow.
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), clock.Elapsed.ToString());
        using var again = PdfDocument.Open(path);
        Assert.Equal(5000, again.View.PageCount);
        Assert.Contains("Page 1", again.TextOf(1));
    }

    [Fact]
    public void ALargeFileIsNotReadIntoMemory()
    {
        const int part = 12_000_000, parts = 12;
        string path = Path.Combine(_folder, "Large.pdf");
        var noise = new byte[part];
        new Random(4).NextBytes(noise);
        using (var file = File.Create(path))
        {
            var table = new List<long>();
            void Write(string text) => file.Write(System.Text.Encoding.Latin1.GetBytes(text));
            Write("%PDF-1.7\n");
            string[] objects = ["<</Type/Catalog/Pages 2 0 R/Extra 4 0 R>>", "<</Type/Pages/Kids[3 0 R]/Count 1>>", "<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 300]>>", "[" + string.Concat(Enumerable.Range(5, parts).Select(number => number + " 0 R ")) + "]"];
            foreach (string item in objects)
            {
                table.Add(file.Position);
                Write($"{table.Count} 0 obj\n{item}\nendobj\n");
            }

            for (int i = 0; i < parts; i++)
            {
                table.Add(file.Position);
                Write($"{table.Count} 0 obj\n<</Length {part}>>\nstream\n");
                file.Write(noise);
                Write("\nendstream\nendobj\n");
            }

            long start = file.Position;
            Write($"xref\n0 {table.Count + 1}\n0000000000 65535 f \n" + string.Concat(table.Select(place => $"{place:0000000000} 00000 n \n")) + $"trailer\n<</Size {table.Count + 1}/Root 1 0 R>>\nstartxref\n{start}\n%%EOF\n");
        }

        GC.Collect();
        long before = GC.GetTotalMemory(true);
        using var document = PdfDocument.Open(path);
        Assert.Equal(1, document.View.PageCount);
        document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 90));
        document.Save();
        long after = GC.GetTotalMemory(true);
        Assert.True(after - before < part, $"{(after - before) / 1048576} MB more");
        Assert.True(new FileInfo(path).Length > (long)part * parts);
        Assert.Equal(300, document.View.GetSize(0).Width);
    }
}
