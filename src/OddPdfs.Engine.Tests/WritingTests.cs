using System.Text;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Tests;

public sealed class WritingTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("oddpdfs-test-").FullName;
    private string In(string name) => Path.Combine(_folder, name);
    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData("0", 0)]
    [InlineData("0.5", 0.5)]
    [InlineData("-0.00001", -0.00001)]
    [InlineData("123456.78901", 123456.78901)]
    public void WritesNumbersAsPdfWantsThem(string expected, double number) => Assert.Equal(expected, PdfWriter.Format(number));

    [Fact]
    public void KeepsEveryKindOfValue()
    {
        var value = new PdfDict
        {
            ["A B#/"] = new PdfName("x (y)"),
            ["S"] = new PdfString([0, 13, 10, 40, 41, 92, 255]),
            ["H"] = new PdfString([1, 2, 254], true),
            ["L"] = PdfArray.Of(1L, -2.5, true, false, null, new PdfRef(7), new PdfDict()),
            ["T"] = PdfString.Text("\u00DCber \u6F22\u5B57 \U0001F600")
        };
        using var output = new MemoryStream();
        PdfWriter.Write(output, value);
        var read = Assert.IsType<PdfDict>(new Lexer(output.ToArray()).Read());
        Assert.Equal(new PdfName("x (y)"), read["A B#/"]);
        Assert.Equal([0, 13, 10, 40, 41, 92, 255], ((PdfString)read["S"]!).Bytes);
        Assert.Equal([1, 2, 254], ((PdfString)read["H"]!).Bytes);
        Assert.Equal((object?[])[1L, -2.5, true, false, null, new PdfRef(7)], ((PdfArray)read["L"]!).Take(6));
        Assert.Equal("\u00DCber \u6F22\u5B57 \U0001F600", read["T"]!.ToString());
    }

    [Fact]
    public void WritesAFileThatStaysTheSame()
    {
        foreach (var data in (byte[][])[Samples.Pages("One", "Two"), Samples.Form(), Samples.Secrets()])
        {
            using var before = Samples.Open(data);
            var written = PdfWriter.ToBytes(before.File);
            using var after = Samples.Open(written);
            // Its own files have to be readable without repairing them.
            var file = PdfFile.Load(new MemorySource(written));
            Assert.Equal(before.Texts(), after.Texts());
            Assert.Equal(before.View.DrawPage(0, 1).Pixels, after.View.DrawPage(0, 1).Pixels);
            Assert.Equal(PdfWriter.ToBytes(file).Length, written.Length);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddsChangesToTheEnd(bool packed)
    {
        var data = Samples.Pages("One", "Two");
        if (packed)
            data = PdfWriter.ToBytes(PdfFile.Load(new MemorySource(data)));
        var file = PdfFile.Load(new MemorySource(data));
        var edit = file.Begin();
        Pages.Rotate(edit, Pages.List(file)[0], 90);
        edit.Commit();
        byte[] all = [.. data, .. PdfWriter.WriteChanges(file)];
        using var document = Samples.Open(all);
        Assert.Equal((300, 400), document.View.GetSize(0));
        Assert.Equal(90L, PdfFile.Load(new MemorySource(all)) is var again ? again.Dict(Pages.List(again)[0])!["Rotate"] : null);
    }

    [Fact]
    public void GoesBackAndForth()
    {
        using var document = Samples.Open(Samples.Pages("One", "Two", "Three"));
        var before = document.PageList;
        document.Change("Delete", edit => Pages.Set(edit, [before[0], before[2]]));
        document.Change("Move", edit => Pages.Set(edit, [before[2], before[0]]));
        Assert.Equal(["Three", "One"], document.Texts());
        Assert.Equal("Move", document.UndoName);
        document.Undo();
        Assert.Equal(["One", "Three"], document.Texts());
        document.Undo();
        Assert.Equal(["One", "Two", "Three"], document.Texts());
        Assert.False(document.CanUndo);
        Assert.False(document.IsUnsaved);
        document.Redo();
        document.Redo();
        Assert.Equal(["Three", "One"], document.Texts());
        document.Undo();
        document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 180));
        Assert.False(document.CanRedo);
    }

    [Fact]
    public void LeavesEverythingAsItWasWhenAChangeFails()
    {
        using var document = Samples.Open(Samples.Pages("One"));
        Assert.Throws<InvalidOperationException>(() => document.Change("Fail", edit =>
        {
            Pages.Rotate(edit, document.PageList[0], 90);
            throw new InvalidOperationException();
        }));
        Assert.Equal((400, 300), document.View.GetSize(0));
        Assert.False(document.CanUndo);
    }

    [Fact]
    public void LocksWithAPassword()
    {
        using var document = Samples.Open(Samples.Pages("Private text"));
        document.SetLock("Lock", new PasswordLock("g\u00E9heim", null));
        var locked = document.Bytes();
        Assert.False(Samples.Has(locked, "Private"));
        Assert.Throws<PasswordNeededException>(() => Samples.Open(locked));
        Assert.Throws<PasswordNeededException>(() => Samples.Open(locked, "wrong"));
        using var opened = Samples.Open(locked, "g\u00E9heim");
        Assert.Equal(["Private text"], opened.Texts());
        Assert.Equal(Rights.All, opened.Rights);

        // Changing it keeps the password.
        opened.Change("Turn", edit => Pages.Rotate(edit, opened.PageList[0], 90));
        Assert.Throws<PasswordNeededException>(() => Samples.Open(opened.Bytes()));
        // And it can be taken away.
        opened.SetLock("Unlock", null);
        using var free = Samples.Open(opened.Bytes());
        Assert.Equal(["Private text"], free.Texts());
        Assert.Equal((300, 400), free.View.GetSize(0));
    }

    [Fact]
    public void KnowsWhatMayNotBeDone()
    {
        using var document = Samples.Open(Samples.Pages("Look only"));
        const int printOnly = -4 & ~(1 << 3 | 1 << 4 | 1 << 5 | 1 << 8 | 1 << 10);
        document.SetLock("Lock", new PasswordLock("", "owner", printOnly));
        document.Save(In("locked.pdf"));
        using var opened = PdfDocument.Open(In("locked.pdf"));
        Assert.Equal(Rights.Print, opened.Rights);
        Assert.False(opened.Unlock("wrong"));
        Assert.True(opened.Unlock("owner"));
        Assert.Equal(Rights.All, opened.Rights);
    }

    [Fact]
    public void SavesOverItselfAndGoesOn()
    {
        string path = In("caf\u00E9 \u6F22\u5B57 # 100%.pdf");
        File.WriteAllBytes(path, Samples.Pages("One", "Two"));
        using var document = PdfDocument.Open(path);
        for (int i = 1; i <= 3; i++)
        {
            document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 90));
            Assert.True(document.IsUnsaved);
            document.Save();
            Assert.False(document.IsUnsaved);
            using var saved = PdfDocument.Open(path);
            Assert.Equal(i % 2 == 1 ? (300, 400) : (400, 300), saved.View.GetSize(0));
        }

        document.Undo();
        Assert.True(document.IsUnsaved);
        Assert.Equal(["One", "Two"], document.Texts());
        Assert.Equal([path], Directory.GetFiles(_folder));
    }

    [Fact]
    public void NeverReplacesWhatItShouldNot()
    {
        string path = In("a.pdf"), other = In("b.pdf");
        File.WriteAllBytes(path, Samples.Pages("One"));
        File.WriteAllText(other, "mine");
        using var document = PdfDocument.Open(path);
        document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 90));
        Assert.ThrowsAny<IOException>(() => document.Save(other));
        Assert.Equal("mine", File.ReadAllText(other));

        File.WriteAllBytes(path, Samples.Pages("Changed by somebody else"));
        Assert.Throws<FileChangedException>(() => document.Save());
        using (var theirs = PdfDocument.Open(path))
            Assert.Equal(["Changed by somebody else"], theirs.Texts());
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    [Fact]
    public void KeepsTheOldFileWhenWritingFails()
    {
        string path = In("a.pdf");
        File.WriteAllText(path, "old");
        Assert.Throws<IOException>(() => SafeFile.Write(path, output =>
        {
            output.Write(new byte[1000]);
            throw new IOException("No space left.");
        }, true));
        Assert.Equal("old", File.ReadAllText(path));
        Assert.Single(Directory.GetFiles(_folder));
    }

    [Fact]
    public void KeepsSignaturesWhereItCan()
    {
        var data = Samples.Signed();
        using var document = Samples.Open(data);
        Assert.Equal(1, document.SignatureCount);
        document.Change("Highlight", edit => Notes.Mark(edit, document.PageList[0], document.View.GetShape(0), NoteKind.Highlight, [new RectD(40, 80, 100, 105)], new Ink(255, 220, 0)), onlyNotes: true);
        var field = document.GetFields().Single(place => place.Name == "after");
        document.Change("Fill", edit => Fields.Fill(edit, field, "Yes"), onlyNotes: true);
        Assert.True(document.KeepsSignatures);
        var saved = document.Bytes();
        Assert.True(saved.AsSpan().StartsWith(data));
        document.Change("Turn", edit => Pages.Rotate(edit, document.PageList[0], 90));
        Assert.False(document.KeepsSignatures);
        document.Undo();
        Assert.True(document.KeepsSignatures);
    }

    [Fact]
    public void WritesWhatIsLeftAndNothingElse()
    {
        using var document = Samples.Open(Samples.Pages("Kept page", "Removed page"));
        document.Change("Delete", edit => Pages.Set(edit, [document.PageList[0]]));
        var all = Samples.Everything(document.Bytes());
        Assert.True(Samples.Has(all, "Kept"));
        Assert.False(Samples.Has(all, "Removed"));
    }

    /// <summary>Without going through memory, also from a file with a password, whose parts have to be opened on the way.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WritesANewFileStraightFromItsSources(bool isLocked)
    {
        using var photo = PdfDocument.Create((edit, pages) => pages.Add(Pictures.AddPage(edit, Samples.Photo(900, 700))!.Value));
        if (isLocked)
            photo.SetLock("Lock", new PasswordLock("open", "own"));
        byte[] source = photo.Bytes();
        using var from = Samples.Open(source, isLocked ? "own" : null);
        using var words = Samples.Open(Samples.Pages("one", "two"));

        List<PdfRef> Fill(PdfFile.Edit edit, bool staysOpen) =>
            [.. Pages.Import(edit, from.Copy(), [0], staysOpen), .. Pages.Import(edit, words.Copy(), [1, 0], staysOpen)];
        var (file, count) = PdfDocument.Compose((edit, pages) => pages.AddRange(Fill(edit, true)));
        using var output = new MemoryStream();
        PdfWriter.WriteAll(file, output);
        using var made = Samples.Open(output.ToArray());
        using var before = PdfDocument.Create((edit, pages) => pages.AddRange(Fill(edit, false)));

        Assert.Equal(3, count);
        Assert.Equal(["", "two", "one"], made.Texts());
        Assert.Equal(before.Bytes().Length, output.Length);
        Assert.Equal(before.View.DrawPage(0, 1).Pixels, made.View.DrawPage(0, 1).Pixels);
    }
}
