using System.Text;
using System.Text.RegularExpressions;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>
/// Finds what was blacked out where it is written again, also when it is written a little differently: with other hyphens
/// and spaces, in capitals, without its accents, or with signs in it that nobody sees.
/// </summary>
internal sealed partial class Secrets
{
    private const string Black = "\u2588\u2588\u2588";
    private readonly List<Regex> _texts;
    private readonly List<string> _folded;
    private readonly HashSet<string> _words;

    /// <param name="texts">What was blacked out.</param>
    /// <param name="words">The words that can't be read anywhere any more.</param>
    public Secrets(IEnumerable<string> texts, IEnumerable<string> words)
    {
        var plain = texts.Select(Plain).Where(text => text.Length >= 2).Distinct().OrderByDescending(text => text.Length).ToList();
        _texts = [.. plain.Select(text => string.Join(@"\s+", text.Split(' ').Select(Regex.Escape)))
            // A short one can be a part of many other words.
            .Select(text => new Regex(text.Length < 5 ? $@"(?<![\p{{L}}\p{{N}}]){text}(?![\p{{L}}\p{{N}}])" : text, RegexOptions.IgnoreCase))];
        _folded = [.. plain.Select(text => Fold(text)).Where(text => text.Length >= 3).Distinct()];
        _words = [.. words.Select(word => Fold(word)).Where(word => word.Length > 0)];
    }

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}\p{Cf}]+")]
    private static partial Regex LettersAndDigits();

    /// <summary>The words in a text, without what is between them.</summary>
    public static IEnumerable<string> Split(string text) => LettersAndDigits().Matches(text).Select(word => word.Value);

    /// <summary>Words that go on in the next line, put together.</summary>
    public static IEnumerable<(string Text, bool IsGone)> Joined(IReadOnlyList<(string Text, bool IsGone)> words)
    {
        for (int i = 0; i + 1 < words.Count; i++)
            if (words[i].Text is [.., '-' or '\u00AD' or '\u2010'] text && text.Length > 1)
                yield return (text[..^1] + words[i + 1].Text, words[i].IsGone || words[i + 1].IsGone);
    }

    private static string Plain(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Only its letters and digits, as capitals without accents.</summary>
    /// <param name="places">Gets the place in the text for each of them.</param>
    public static string Fold(string text, List<int>? places = null)
    {
        var folded = new StringBuilder(text.Length);
        int at = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.IsAscii)
            {
                if (Rune.IsLetterOrDigit(rune))
                {
                    folded.Append((char)Rune.ToUpperInvariant(rune).Value);
                    places?.Add(at);
                }
            }
            else
            {
                foreach (char c in rune.Value == 'ß' ? "SS" : rune.ToString().Normalize(NormalizationForm.FormKD).ToUpperInvariant())
                {
                    if (c is >= '\u0300' and <= '\u036F' || !(char.IsLetterOrDigit(c) || char.IsSurrogate(c) || char.IsNumber(c) || IsMark(c)))
                        continue;
                    folded.Append(c);
                    places?.Add(at);
                }
            }

            at += rune.Utf16SequenceLength;
        }

        return folded.ToString();
    }

    private static bool IsMark(char c) => char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.SpacingCombiningMark or System.Globalization.UnicodeCategory.EnclosingMark;

    /// <summary>Where a folded text is written in another one. A short one has to be a word of its own.</summary>
    private static List<(int Start, int End)> Find(string text, IEnumerable<string> wanted)
    {
        var places = new List<int>();
        string folded = Fold(text, places);
        var found = new List<(int, int)>();
        foreach (var one in wanted)
        {
            for (int at = 0; (at = folded.IndexOf(one, at, StringComparison.Ordinal)) >= 0; at += one.Length)
            {
                int start = places[at], end = places[at + one.Length - 1] + 1;
                while (end < text.Length && (IsMark(text[end]) || char.IsLowSurrogate(text[end])))
                    end++;
                if (one.Length >= 8 || !(start > 0 && char.IsLetterOrDigit(text[start - 1])) && !(end < text.Length && char.IsLetterOrDigit(text[end])))
                    found.Add((start, end));
            }
        }

        return found;
    }

    public string Clean(string text)
    {
        foreach (var secret in _texts)
            text = secret.Replace(text, Black);
        int before = int.MaxValue;
        foreach (var (start, end) in Find(text, _folded).OrderByDescending(place => place.End))
        {
            if (end > before)
                continue;
            text = text[..start] + Black + text[end..];
            before = start;
        }

        return LettersAndDigits().Replace(text, word => _words.Contains(Fold(word.Value)) ? Black : word.Value);
    }

    public bool IsIn(string text) => Clean(text) != text;

    /// <summary>
    /// Whether somebody who reads this learns something of what was blacked out: all of it, two names or numbers in a row,
    /// a name when that was all there was, or a good piece of a sentence.
    /// </summary>
    public static Func<string, bool> Reader(IEnumerable<string> texts)
    {
        const int sentence = 5;
        var whole = new HashSet<string>();
        var parts = new HashSet<string>();
        foreach (var text in texts.Select(Plain).Distinct())
        {
            if (Fold(text) is { Length: >= 3 } folded)
                whole.Add(folded);
            var words = Told(text);
            for (int i = 0; i < words.Count; i++)
            {
                if (words[i] is (var word, true) && (word.Count(char.IsDigit) >= 5 || words.Count <= 3 && word.Length >= 4))
                    parts.Add(word);
                if (i + 1 < words.Count && words[i].IsName && words[i + 1].IsName)
                    parts.Add(words[i].Word + " " + words[i + 1].Word);
                if (i + sentence <= words.Count && string.Join(' ', words.Skip(i).Take(sentence).Select(item => item.Word)) is { Length: >= 24 } piece)
                    parts.Add(piece);
            }
        }

        return text =>
        {
            var words = Told(text);
            for (int i = 0; i < words.Count; i++)
                foreach (int count in (int[])[1, 2, sentence])
                    if (i + count <= words.Count && parts.Contains(string.Join(' ', words.Skip(i).Take(count).Select(item => item.Word))))
                        return true;
            return Find(text, whole).Count > 0;
        };
    }

    /// <summary>Names and numbers of more than one word, which say more than each word alone.</summary>
    public static IEnumerable<string> Names(IEnumerable<string> texts)
    {
        foreach (var words in texts.Distinct().Select(text => Split(text).ToList()))
            for (int i = 0; i + 1 < words.Count; i++)
                if (!char.IsLower(words[i][0]) && !char.IsLower(words[i + 1][0]))
                    yield return words[i] + " " + words[i + 1];
    }

    /// <summary>The words, and whether each is a name or a number, as far as can be seen: it does not begin small.</summary>
    private static List<(string Word, bool IsName)> Told(string text) =>
        [.. Split(text).Select(word => (Word: Fold(word), IsName: !char.IsLower(word[0]))).Where(word => word.Word.Length > 0)];
}
