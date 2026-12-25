using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace OddPdfs.Services;

/// <summary>The window that is open, if there is one. Another program with the same settings can tell it something.</summary>
internal static class RunningWindow
{
    /// <summary>What comes before a setting that changed. A file never has this name, because files come with their whole path.</summary>
    public const string Setting = "--setting";

    /// <summary>A copy with its own folder for settings is a program of its own.</summary>
    public static string NameFor(string data)
    {
        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(data));
        if (OperatingSystem.IsWindows())
            folder = folder.ToUpperInvariant();
        return "OddPDFs-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Environment.UserName + "|" + folder)), 0, 8);
    }

    public static bool IsOpen(string data)
    {
        try
        {
            if (!Mutex.TryOpenExisting(NameFor(data), out var mutex))
                return false;
            using (mutex)
            {
                try
                {
                    if (!mutex.WaitOne(0))
                        return true;
                }
                catch (AbandonedMutexException)
                {
                    // It was there and ended without saying so.
                }

                mutex.ReleaseMutex();
                return false;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <returns>Whether somebody listened.</returns>
    public static bool Tell(string data, IReadOnlyList<string> what, int wait = 2000, Action<Exception>? problem = null)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", NameFor(data), PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(wait);
            pipe.Write(Encoding.UTF8.GetBytes(string.Join('\0', what)));
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            problem?.Invoke(ex);
            return false;
        }
    }
}
