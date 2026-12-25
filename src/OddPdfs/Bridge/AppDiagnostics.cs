using System.IO;

namespace OddSnap.Services;

/// <summary>A small log, one file a day, for what went wrong. Never the content or the name of a document.</summary>
public static class AppDiagnostics
{
    private static readonly object Gate = new();
    public static bool Enabled { get; set; } = true;
    public static string CurrentLogPath => Path.Combine(AppStoragePaths.LogDirectory, $"oddpdfs-{DateTime.Now:yyyyMMdd}.log");

    public static void LogInfo(string context, string message) => Write("INFO", context, message, null);
    public static void LogWarning(string context, string message, Exception? exception = null) => Write("WARN", context, message, exception);
    public static void LogError(string context, Exception exception, string? message = null) => Write("ERROR", context, message ?? exception.Message, exception);

    private static void Write(string level, string context, string message, Exception? exception)
    {
        if (!Enabled)
            return;
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppStoragePaths.LogDirectory);
                File.AppendAllText(CurrentLogPath, $"{DateTime.Now:HH:mm:ss} {level} {context}: {message}{(exception is null ? "" : Environment.NewLine + exception)}{Environment.NewLine}");
            }
        }
        catch (Exception)
        {
            // A log that can't be written must not stop the app.
        }
    }
}
