using System.Globalization;
using System.Text.RegularExpressions;

namespace OddPdfs.Engine.Export;

/// <summary>Reads the bullet or the number in front of a line.</summary>
internal static partial class ListMarks
{
    /// <param name="Length">How many letters it takes, with the space behind it.</param>
    public sealed record Found(ListKind Kind, int Number, string Around, int Length);

    [GeneratedRegex(@"^([\u2022\u2023\u25E6\u25AA\u25AB\u25CF\u25CB\u25A0\u25A1\u2043\u2219\u00B7\u27A2\u27A4\u2713\u2714\u2756\u2666\uF0A7\uF0B7\uF0D8\uF0FC\uF076\uF0A8] ?|[-*\u2013\u2014] )(?=\S)")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"^(?:\((?<in>\d{1,3}|[a-zA-Z]|[ivx]{2,5})\)|(?<in>\d{1,3}|[a-zA-Z]|[ivx]{2,5})(?<end>[.)])) (?=\S)")]
    private static partial Regex Number();

    /// <summary>Some lists have their numbers without any sign behind them, but far from the text.</summary>
    public static Found? Read(Line line) => Read(line.Text) ?? (line.Pieces.Count < 2 ? null : line.Pieces[0].Text switch
    {
        "o" or "\u2022" or "\u25CF" or "\uF0B7" => new Found(ListKind.Bullet, 1, "", 2),
        { Length: <= 3 } number when number.All(char.IsAsciiDigit) => new Found(ListKind.Number, int.Parse(number, CultureInfo.InvariantCulture), "%", number.Length + 1),
        _ => null
    });

    /// <summary>A box to tick stands before a line of its own.</summary>
    public static bool IsBox(string text) => text.Length > 0 && text[0] is '\u2610' or '\u2611' or '\u2612';

    /// <returns>Null when it has none. A letter can be both: i. comes after h. and begins a list with ii.</returns>
    public static Found? Read(string text)
    {
        if (text.Length < 2)
            return null;
        if (Bullet().Match(text) is { Success: true } bullet)
            return new Found(ListKind.Bullet, 1, "", bullet.Length);
        if (Number().Match(text) is not { Success: true } match)
            return null;
        string inside = match.Groups["in"].Value, around = match.Groups["end"].Success ? "%" + match.Groups["end"].Value : "(%)";
        if (char.IsAsciiDigit(inside[0]))
            return new Found(ListKind.Number, int.Parse(inside, CultureInfo.InvariantCulture), around, match.Length);
        if (inside.Length > 1 || inside == "i")
            return Roman(inside) is { } roman ? new Found(ListKind.SmallRoman, roman, around, match.Length) : null;
        return char.IsAsciiLetterLower(inside[0]) ? new Found(ListKind.SmallLetter, inside[0] - 'a' + 1, around, match.Length) : new Found(ListKind.LargeLetter, inside[0] - 'A' + 1, around, match.Length);
    }

    /// <summary>The same sign as another number, when it can go on from this one.</summary>
    public static bool Follows(Found now, Found before) => now.Around == before.Around && (now.Kind == before.Kind && now.Number == before.Number + 1
        || before.Kind == ListKind.SmallRoman && now is { Kind: ListKind.SmallLetter, Length: 3 or 4 } && now.Number is 22 or 24 && before.Number is 4 or 9);

    private static int? Roman(string text)
    {
        int all = 0;
        for (int i = 0; i < text.Length; i++)
        {
            int Value(char letter) => letter switch { 'i' => 1, 'v' => 5, _ => 10 };
            int now = Value(text[i]);
            all += i + 1 < text.Length && Value(text[i + 1]) > now ? -now : now;
        }

        return all is > 0 and < 40 && Write(ListKind.SmallRoman, all) == text ? all : null;
    }

    public static string Write(ListMark mark) => mark.Kind == ListKind.Bullet ? "\u2022" : mark.Around.Replace("%", Write(mark.Kind, mark.Number));

    private static string Write(ListKind kind, int number) => kind switch
    {
        ListKind.SmallLetter => ((char)('a' + (number - 1) % 26)).ToString(),
        ListKind.LargeLetter => ((char)('A' + (number - 1) % 26)).ToString(),
        ListKind.SmallRoman => string.Concat(Enumerable.Repeat("x", number / 10)) + ((string[])["", "i", "ii", "iii", "iv", "v", "vi", "vii", "viii", "ix"])[number % 10],
        _ => number.ToString(CultureInfo.InvariantCulture)
    };
}
