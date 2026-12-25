using System.Globalization;

namespace OddPdfs.Engine;

/// <summary>Pages as people write them: "1-3, 7, 9-".</summary>
public static class PageRanges
{
    /// <returns>Counted from 0, in the order they are written, or null when it can't be understood.</returns>
    public static List<int>? Read(string text, int count)
    {
        var pages = new List<int>();
        foreach (var part in text.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var ends = part.Split('-', '\u2013');
            int? Number(string end, int otherwise) => end.Length == 0 ? otherwise : int.TryParse(end, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= 1 && number <= count ? number : null;
            if (ends.Length > 2 || part is "-" or "\u2013" || Number(ends[0], 1) is not { } first || (ends.Length == 2 ? Number(ends[1], count) : first) is not { } last)
                return null;
            for (int page = first; ; page += Math.Sign(last - first))
            {
                pages.Add(page - 1);
                if (page == last)
                    break;
            }
        }

        return pages.Count > 0 ? pages : null;
    }

    public static string Write(IEnumerable<int> pages)
    {
        var parts = new List<string>();
        int first = -1, last = -2;
        foreach (int page in pages.Append(int.MaxValue))
        {
            if (page == last + 1)
            {
                last = page;
                continue;
            }

            if (first >= 0)
                parts.Add(first == last ? $"{first + 1}" : $"{first + 1}-{last + 1}");
            first = last = page;
        }

        return string.Join(", ", parts);
    }
}
