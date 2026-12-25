using OddPdfs.Engine.Format;

namespace OddPdfs.Engine;

/// <summary>Writes files so that a full disk, a crash or a lost connection never costs what was there before.</summary>
public static class SafeFile
{
    /// <exception cref="IOException">Also when there is a file already and it may not be replaced.</exception>
    public static void Write(string path, Action<Stream> write, bool replace, Action? beforeReplacing = null)
    {
        path = System.IO.Path.GetFullPath(path);
        // Behind a link, the file it leads to is meant, not the link.
        if (System.IO.File.Exists(path) && System.IO.File.ResolveLinkTarget(path, true) is { } target)
            path = target.FullName;
        if (!replace && System.IO.File.Exists(path))
            throw new IOException("There is a file with this name already.");
        var folder = System.IO.Path.GetDirectoryName(path)!;
        // Beside it, because only there can it take its place in one step.
        string temporary = System.IO.Path.Combine(folder, $".{Guid.NewGuid():N}.oddpdfs");
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, System.IO.FileAccess.Write, FileShare.None, 1 << 16))
            {
                write(output);
                output.Flush(true);
            }

            if (!OperatingSystem.IsWindows() && System.IO.File.Exists(path))
            {
                // There it could be replaced all the same, but that is not what whoever protected it wants.
                var mode = System.IO.File.GetUnixFileMode(path);
                if ((mode & (UnixFileMode.UserWrite | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite)) == 0)
                    throw new UnauthorizedAccessException("The file may only be read.");
                System.IO.File.SetUnixFileMode(temporary, mode);
            }

            try
            {
                Move(temporary, path, replace, beforeReplacing is null ? 12 : 4);
            }
            catch (Exception ex) when (replace && beforeReplacing is not null && ex is IOException or UnauthorizedAccessException)
            {
                beforeReplacing!();
                Move(temporary, path, replace);
            }
        }
        catch
        {
            try
            {
                System.IO.File.Delete(temporary);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // What went wrong before is what counts.
            }

            throw;
        }
    }

    /// <summary>
    /// Virus scanners and programs that make copies hold a new file for a moment. Windows doesn't let it be replaced then, so
    /// it is tried again for about two seconds before anybody hears that it did not work.
    /// </summary>
    /// <param name="tries">Fewer when there is another way to go on.</param>
    public static void Patiently(Action move, int tries = 12)
    {
        for (int turn = 1; ; turn++)
        {
            try
            {
                move();
                return;
            }
            catch (Exception ex) when (OperatingSystem.IsWindows() && turn < tries && ex is IOException or UnauthorizedAccessException && IsHeld(ex))
            {
                Thread.Sleep(Math.Min(20 * turn, 250));
            }
        }

        // Access denied, in use, and three ways to say that a file can't be put in the place of another one.
        static bool IsHeld(Exception ex) => (ex.HResult & 0xFFFF) is 5 or 32 or 33 or 1175 or 1176 or 1177;
    }

    private static void Move(string from, string to, bool replace, int tries = 12)
    {
        if (replace && OperatingSystem.IsWindows() && System.IO.File.Exists(to) && System.IO.File.GetAttributes(to).HasFlag(FileAttributes.ReadOnly))
            throw new UnauthorizedAccessException("The file may only be read.");
        Patiently(() => MoveOnce(from, to, replace), tries);
    }

    private static void MoveOnce(string from, string to, bool replace)
    {
        if (replace && OperatingSystem.IsWindows() && System.IO.File.Exists(to))
        {
            // Keeps who may read it, and when it was made.
            System.IO.File.Replace(from, to, null, true);
        }
        else
            System.IO.File.Move(from, to, replace);
    }

    /// <summary>A name that is free, with a number when it has to be.</summary>
    public static string FreeName(string path)
    {
        string folder = System.IO.Path.GetDirectoryName(path)!, name = System.IO.Path.GetFileNameWithoutExtension(path), ending = System.IO.Path.GetExtension(path), free = path;
        for (int i = 2; System.IO.File.Exists(free) || Directory.Exists(free); i++)
            free = System.IO.Path.Combine(folder, $"{name} ({i}){ending}");
        return free;
    }
}

/// <summary>For what is too large for memory. The system deletes it when it is closed, also after a crash.</summary>
internal static class TemporaryFile
{
    public static FileSource Write(Action<Stream> write)
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"oddpdfs-{Guid.NewGuid():N}.tmp");
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = System.IO.FileAccess.ReadWrite, Share = FileShare.ReadWrite | FileShare.Delete, Options = FileOptions.DeleteOnClose };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        var stream = new FileStream(path, options);
        try
        {
            write(stream);
            stream.Flush();
            return new FileSource(stream);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }
}
