using System.Text;
using Odd.Commands;

namespace OddPdfs.Commands;

/// <summary>
/// Passwords come from a file, from the pipe, from the environment, or from whoever types. Never from the command
/// itself: others on the same computer could read it there, and the terminal remembers it.
/// </summary>
internal static class Passwords
{
    public static readonly Option Option = new("--password-file FILE", "the password of the PDF is in this file. - reads the pipe");
    public static readonly Option New = new("--new-password-file FILE", "the new password is in this file. - reads the pipe");
    public const string Variable = "ODDPDFS_PASSWORD", NewVariable = "ODDPDFS_NEW_PASSWORD";

    /// <returns>Null when nobody gave one.</returns>
    public static string? Given(Run run, Host host, Option option, string variable)
    {
        if (run.Value(option.Name) is not { } file)
            return host.Environment(variable) is { Length: > 0 } value ? value : null;
        using var reader = new StreamReader(run.OpenRead(file), new UTF8Encoding(false));
        // Only the end of the line is not a part of it. A space may well be.
        return reader.ReadLine() ?? "";
    }

    /// <summary>Asks in the terminal. What is typed doesn't show.</summary>
    public static string? Ask(Terminal terminal, string question, bool hidden)
    {
        terminal.Error.Write(question + " ");
        if (!hidden)
            return terminal.In.ReadLine();
        var typed = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(true);
            if (key.Key == ConsoleKey.Enter)
                break;
            if (key.Key == ConsoleKey.Backspace)
                typed.Length = Math.Max(0, typed.Length - 1);
            else if (key.KeyChar >= ' ')
                typed.Append(key.KeyChar);
        }

        terminal.Error.WriteLine();
        return typed.ToString();
    }
}
