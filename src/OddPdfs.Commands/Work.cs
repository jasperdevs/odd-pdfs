using Odd.Commands;
using OddPdfs.Engine;
using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;
using OddPdfs.Services;

namespace OddPdfs.Commands;

/// <summary>What nearly every command needs: opening files with their passwords, asking what the window asks, and saving.</summary>
internal sealed class Work(Run run, Host host)
{
    public static readonly Option Pages = new("--pages PAGES", "only these pages, such as 1-3,7 or 5-");
    public static readonly Option Page = new("--page PAGE", "the page, such as 3 or last. The first one if you don't say");

    /// <summary>For every command that makes a PDF of a PDF.</summary>
    public static readonly Option[] Makes = [Option.Output, Passwords.Option, Option.FilesFrom, Option.Yes, Option.DryRun, Option.Json, Option.Quiet];

    /// <summary>The same for one that takes a single file.</summary>
    public static readonly Option[] MakesOne = [.. Makes.Where(option => option != Option.FilesFrom)];

    /// <summary>For every command that only reads.</summary>
    public static readonly Option[] Reads = [Passwords.Option, Option.FilesFrom, Option.Json, Option.Quiet];

    private readonly HashSet<string> _made = new(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
    private string? _password;
    private bool _isAsked;
    private Settings? _settings;

    public Run Run => run;
    public Settings Settings => _settings ??= SettingsFile.Load(host.SettingsPath);

    /// <summary>How a file is named in results: the whole path, or nothing for the pipe.</summary>
    public static string? NameOf(string file) => file == "-" ? null : Path.GetFullPath(file);

    // Opening

    public byte[] ReadAll(string file)
    {
        if (file != "-")
            return File.ReadAllBytes(file);
        if (host.Piped is { } before)
            return before;
        using var stream = run.OpenRead(file);
        using var all = new MemoryStream();
        stream.CopyTo(all);
        return host.Piped = all.ToArray();
    }

    /// <summary>Opens it, with the password that was given or that somebody types.</summary>
    public PdfDocument Open(string file)
    {
        var password = Password(file);
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return file == "-" ? PdfDocument.Open(new MemorySource(ReadAll(file)), null, password) : PdfDocument.Open(file, password);
            }
            catch (PasswordNeededException) when (host.AskPassword is { } ask && attempt < 3)
            {
                if (attempt > 0)
                    run.Note("The password is not right.");
                password = _password = ask($"Password of {file}:");
                run.Stop.ThrowIfCancellationRequested();
                if (string.IsNullOrEmpty(password))
                    throw new IOException("It has a password.");
            }
            catch (PasswordNeededException)
            {
                throw new IOException(password is null ? $"It has a password. Give it with {Passwords.Option.Name}, or in the variable {Passwords.Variable}." : "The password is not right.");
            }
        }
    }

    private string? Password(string file)
    {
        if (_isAsked)
            return _password;
        _isAsked = true;
        if (file == "-" && run.Value(Passwords.Option.Name) == "-")
            throw new Mistake("The file and its password can't both come through the pipe.");
        return _password = Passwords.Given(run, host, Passwords.Option, Passwords.Variable);
    }

    // What the window asks before a change

    /// <summary>Whoever made the file may not allow this. The password for changing it allows everything.</summary>
    public static void Need(PdfDocument document, Rights rights)
    {
        if (!document.Rights.HasFlag(rights))
            throw new IOException("Whoever made this file does not allow that. With the password for changing it you can.");
    }

    /// <summary>Asks before a digital signature stops being valid.</summary>
    public void Ask(string file, PdfDocument document, Rights rights, bool onlyNotes)
    {
        Need(document, rights);
        if (document.SignatureCount == 0 || !document.KeepsSignatures || run.Has(Option.DryRun))
            return;
        if (onlyNotes && (document.SignedFor == SignedFor.FillingInAndNotes || document.SignedFor == SignedFor.FillingIn && rights == Rights.FillForms))
            return;
        run.Confirm($"{file} has a digital signature that shows nobody changed it. After this change it is no longer valid. Change it anyway?");
    }

    // Every file

    /// <summary>One after the other. What goes wrong with one of them doesn't stop the others.</summary>
    public void Each(Action<string> work)
    {
        var files = host.Files(run);
        for (int i = 0; i < files.Count; i++)
        {
            run.Stop.ThrowIfCancellationRequested();
            if (files.Count > 1)
                run.Progress(i, files.Count, files[i]);
            Try(files[i], () => work(files[i]));
        }
    }

    public void Try(string file, Action work)
    {
        try
        {
            work();
        }
        catch (Exception ex) when (Problems.IsOfFile(ex))
        {
            run.Fail(file, Problems.Explain(ex) ?? ex.Message);
        }
    }

    /// <summary>Opens every file, changes it, and saves the result where --output says.</summary>
    /// <param name="change">Gives pages where the same can still be read, or null.</param>
    public Task ChangeAsync(Rights rights, Func<string, PdfDocument, IReadOnlyList<int>?> change, bool onlyNotes = false)
    {
        var many = host.Files(run);
        string output = OutputOption();
        for (int i = 0; i < many.Count; i++)
        {
            string file = many[i];
            run.Stop.ThrowIfCancellationRequested();
            if (many.Count > 1)
                run.Progress(i, many.Count, file);
            Try(file, () =>
            {
                using var document = Open(file);
                long before = document.Path is { } path ? new FileInfo(path).Length : host.Piped?.Length ?? 0;
                Ask(file, document, rights, onlyNotes);
                var left = change(file, document);
                Save(document, Target(output, file, many.Count > 1), before, left);
                if (left is { Count: > 0 })
                    run.Fail(file, $"The same, or a part of it, can still be read on page {PageRanges.Write(left)}. Black it out there too.");
            });
        }

        return Task.CompletedTask;
    }

    /// <summary>The same for one file, where the other words are no files. What goes wrong ends the command.</summary>
    public Task OneAsync(string file, string name, Rights rights, Action<PdfDocument, PdfFile.Edit, IReadOnlyList<PdfRef>> change, bool onlyNotes = true)
    {
        string output = OutputOption();
        using var document = Open(file);
        long before = document.Path is { } path ? new FileInfo(path).Length : host.Piped?.Length ?? 0;
        Ask(file, document, rights, onlyNotes);
        var pages = document.PageList;
        document.Change(name, edit => change(document, edit, pages), onlyNotes);
        Save(document, Target(output, file, many: false), before);
        return Task.CompletedTask;
    }

    /// <summary>The same for a change of the pages.</summary>
    public Task EditAsync(string name, Rights rights, Action<PdfDocument, PdfFile.Edit, IReadOnlyList<PdfRef>> change, bool onlyNotes = false) => ChangeAsync(rights, (_, document) =>
    {
        var pages = document.PageList;
        document.Change(name, edit => change(document, edit, pages), onlyNotes);
        return null;
    }, onlyNotes);

    // Saving

    public string OutputOption() => run.Value("--output") ?? throw new Mistake("Where to? Add -o and a name.");

    private static bool IsFolder(string output) => output.EndsWith('/') || output.EndsWith(Path.DirectorySeparatorChar) || Directory.Exists(output);

    /// <param name="many">Several files go into a folder.</param>
    /// <param name="name">What it is called in the folder, if not like the file it is made of.</param>
    public string Target(string output, string file, bool many, string? name = null)
    {
        if (output == "-")
            return many ? throw new Mistake("Only one file can go into the pipe.") : "-";
        if (!many && !IsFolder(output))
        {
            string one = Path.GetFullPath(output);
            return Directory.Exists(Path.GetDirectoryName(one)) ? one : throw new Mistake($"There is no folder {Path.GetDirectoryName(one)}.");
        }

        if (File.Exists(output))
            throw new Mistake($"Several files need a folder, and {output} is a file.");
        if (!run.Has(Option.DryRun))
            Directory.CreateDirectory(output);
        string to = Path.GetFullPath(Path.Combine(output, name ?? (file == "-" ? "pipe.pdf" : Path.GetFileName(file))));
        // Two files of different folders can have the same name.
        while (!_made.Add(to))
            to = Path.Combine(Path.GetDirectoryName(to)!, Path.GetFileNameWithoutExtension(to) + " (2)" + Path.GetExtension(to));
        return to;
    }

    public void Save(PdfDocument document, string to, long? before = null, IReadOnlyList<int>? left = null)
    {
        run.Stop.ThrowIfCancellationRequested();
        int pages = document.View.PageCount;
        left = left?.Select(page => page + 1).ToList(); // People count from 1.
        if (run.Has(Option.DryRun))
        {
            Made(new MadeFile(to == "-" ? null : to, pages, document.Measure(), false, before, left));
            return;
        }

        if (document.KeepsOnlyOnePassword)
            run.Note("This file was damaged. From now on only the password that you gave opens it.");
        if (to == "-")
        {
            run.SaveAsync(to, stream => { document.Write(new Stoppable(stream, run.Stop)); return Task.CompletedTask; }).GetAwaiter().GetResult();
            return;
        }

        bool isThere = AskToReplace(to);
        if (document.Path is { } own && SamePlace(own, to))
            document.Save(own, overwrite: true); // It knows how to let go of the file that it reads from.
        else
            SafeFile.Write(to, stream => document.Write(new Stoppable(stream, run.Stop)), isThere);
        Made(new MadeFile(to, pages, new FileInfo(to).Length, true, before, left));
    }

    /// <summary>For a new file that is written for the first time.</summary>
    public void Save(Action<Stream> write, int pages, string to)
    {
        run.Stop.ThrowIfCancellationRequested();
        if (run.Has(Option.DryRun))
            Made(new MadeFile(to == "-" ? null : to, pages, PdfDocument.Measure(write), false));
        else if (to == "-")
            run.SaveAsync(to, stream => { write(new Stoppable(stream, run.Stop)); return Task.CompletedTask; }).GetAwaiter().GetResult();
        else
        {
            SafeFile.Write(to, stream => write(new Stoppable(stream, run.Stop)), AskToReplace(to));
            Made(new MadeFile(to, pages, new FileInfo(to).Length, true));
        }
    }

    /// <summary>For what is no PDF, such as a picture.</summary>
    public void Save(byte[] data, string to)
    {
        run.Stop.ThrowIfCancellationRequested();
        if (run.Has(Option.DryRun))
        {
            Made(new MadeFile(to == "-" ? null : to, null, data.Length, false));
            return;
        }

        if (to == "-")
        {
            run.SaveAsync(to, stream => stream.WriteAsync(data).AsTask()).GetAwaiter().GetResult();
            return;
        }

        SafeFile.Write(to, stream => stream.Write(data), AskToReplace(to));
        Made(new MadeFile(to, null, data.Length, true));
    }

    private bool AskToReplace(string to)
    {
        if (!Path.Exists(to))
            return false;
        run.Confirm($"Replace {to}?");
        return true;
    }

    private static bool SamePlace(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    private void Made(MadeFile file) => run.Result(file, ResultJson.Default.MadeFile, made => made.Written ? made.File!
        : $"Would write {made.File ?? "to the pipe"}: {(made.Pages is { } pages ? Count(pages, "page") + ", " : "")}{SizeOf(made.Bytes ?? 0)}" + (made.BytesBefore is > 0 and var before ? $" instead of {SizeOf(before)}" : "") + ".");

    // Words

    public static string Count(int number, string one) => number == 1 ? $"1 {one}" : $"{number} {one}s";

    /// <summary>As the window writes it, with a point on every computer.</summary>
    public static string SizeOf(long bytes) => FormattableString.Invariant(bytes switch
    {
        < 1000 => $"{bytes} bytes",
        < 1_000_000 => $"{Math.Max(1, Math.Round(bytes / 1000d))} KB",
        < 1_000_000_000 => $"{bytes / 1_000_000d:0.0} MB",
        _ => $"{bytes / 1_000_000_000d:0.00} GB",
    });

    /// <summary>Writes on until somebody presses Ctrl+C. What was half written is deleted then.</summary>
    private sealed class Stoppable(Stream to, CancellationToken stop) : Stream
    {
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            stop.ThrowIfCancellationRequested();
            to.Write(buffer);
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Flush() => to.Flush();
        public override bool CanRead => false;
        public override bool CanSeek => to.CanSeek;
        public override bool CanWrite => true;
        public override long Length => to.Length;
        public override long Position { get => to.Position; set => to.Position = value; }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => to.Seek(offset, origin);
        public override void SetLength(long value) => to.SetLength(value);
    }
}
