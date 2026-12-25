using System.Text;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>Looks at a page after its text was changed, as somebody would who has the old page beside it.</summary>
internal static class TextCheck
{
    /// <param name="changes">Where the page may look different, where the new text is, and what it says.</param>
    public static bool IsFine(PdfView before, PdfView after, int page, IReadOnlyList<(RectD Around, RectD Area, string Text)> changes)
    {
        double scale = PdfView.MostScale(before.GetShape(page), 1, 4e6);
        var (old, now) = (before.DrawPage(page, scale), after.DrawPage(page, scale));
        if ((old.Width, old.Height) != (now.Width, now.Height))
            return false;
        int different = 0;
        for (int y = 0; y < old.Height; y++)
        {
            int row = y * old.Width * 4;
            if (old.Pixels.AsSpan(row, old.Width * 4).SequenceEqual(now.Pixels.AsSpan(row, old.Width * 4)))
                continue;
            for (int x = 0; x < old.Width; x++)
            {
                int at = row + x * 4;
                int away = Math.Max(Math.Abs(old.Pixels[at] - now.Pixels[at]), Math.Max(Math.Abs(old.Pixels[at + 1] - now.Pixels[at + 1]), Math.Abs(old.Pixels[at + 2] - now.Pixels[at + 2])));
                if (away > 40 && !changes.Any(change => change.Around.Contains(new PointD((x + 0.5) / scale, (y + 0.5) / scale))) && ++different > 3)
                    return false;
            }
        }

        // The letters have to be there, for searching and for copying.
        var text = after.GetText(page);
        foreach (var (_, area, wanted) in changes)
        {
            var place = area.Grow(2);
            var letters = new StringBuilder();
            for (int i = 0; i < text.Text.Length; i++)
                if (!char.IsWhiteSpace(text.Text[i]) && (text.Areas[i].IsEmpty || place.Contains(text.Areas[i].Middle)))
                    letters.Append(text.Text[i]);
            string found = Fold(letters.ToString());
            int next = 0;
            foreach (char c in Fold(string.Concat(wanted.Where(c => !char.IsWhiteSpace(c)))))
            {
                next = found.IndexOf(c, next) + 1;
                if (next == 0)
                    return false;
            }
        }

        return true;
    }

    private static string Fold(string text) => text.Normalize(NormalizationForm.FormKC).Replace('\u2019', '\'').Replace('\u201D', '"').Replace('\u201C', '"').Replace("\u00AD", "", StringComparison.Ordinal).Replace('\u2010', '-').Replace('\u2011', '-');
}
