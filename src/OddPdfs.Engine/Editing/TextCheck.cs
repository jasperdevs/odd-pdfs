using System.Text;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>Looks at a page after its text was changed, as somebody would who has the old page beside it.</summary>
internal static class TextCheck
{
    /// <summary>Whether a place of a page has one color, so that nothing is lost when something is written there.</summary>
    public static bool IsEmpty(PdfView view, int page, RectD area)
    {
        double scale = PdfView.MostScale(view.GetShape(page), 1, 4e6);
        return IsEmpty(view.DrawPage(page, scale), scale, area);
    }

    private static bool IsEmpty(PageImage drawn, double scale, RectD area)
    {
        int left = Math.Clamp((int)(area.Left * scale), 0, drawn.Width - 1), right = Math.Clamp((int)(area.Right * scale), left, drawn.Width - 1);
        int top = Math.Clamp((int)(area.Top * scale), 0, drawn.Height - 1), bottom = Math.Clamp((int)(area.Bottom * scale), top, drawn.Height - 1);
        var pixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(drawn.Pixels.AsSpan());
        uint color = pixels[top * drawn.Width + left];
        for (int y = top; y <= bottom; y++)
            if (pixels.Slice(y * drawn.Width + left, right - left + 1).ContainsAnyExcept(color))
                return false;
        return true;
    }

    /// <param name="changes">What was changed on the page.</param>
    /// <param name="isCut">Whether the end of a new text can't be seen, for example because the file only shows a part of a cell.</param>
    public static bool IsFine(PdfView before, PdfView after, int page, IReadOnlyList<TextFlow.Changed> changes, out bool isCut)
    {
        isCut = false;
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
        var moved = changes.Select(change => change.Moved).FirstOrDefault(move => move is not null);
        if (moved is not null && !TextRoom.IsFine(old, now, before.GetText(page), text, old.Height / before.GetShape(page).Height, moved))
            return false;
        foreach (var (_, _, _, area, wanted, _) in changes)
        {
            if (wanted.Length == 0)
                continue;
            var place = area.Grow(2);
            var letters = Enumerable.Range(0, text.Text.Length).Where(i => !char.IsWhiteSpace(text.Text[i]) && (text.Areas[i].IsEmpty || place.Contains(text.Areas[i].Middle))).ToList();
            string all = Fold(string.Concat(wanted.Where(c => !char.IsWhiteSpace(c))));
            // The file can have them in another order, such as the dots of a list after everything else.
            Func<int, double>[] orders = [i => i, i => text.Areas[i].Left, i => -text.Areas[i].Left, i => text.Areas[i].Top, i => -text.Areas[i].Top];
            if (!orders.Any(order => HasInOrder(Fold(string.Concat(letters.OrderBy(order).Select(i => text.Text[i]))), all)))
                return false;
            var last = letters.Where(i => !text.Areas[i].IsEmpty).Select(i => text.Areas[i]).OrderByDescending(letter => letter.Right).FirstOrDefault();
            isCut |= area.Width > area.Height && last.Width > 0.5 && IsEmpty(now, scale, last.Grow(0.5));
        }

        return true;
    }

    private static bool HasInOrder(string found, string wanted)
    {
        int next = 0;
        foreach (char c in wanted)
        {
            next = found.IndexOf(c, next) + 1;
            if (next == 0)
                return false;
        }

        return true;
    }

    private static string Fold(string text) => text.Normalize(NormalizationForm.FormKC).Replace('\u2019', '\'').Replace('\u201D', '"').Replace('\u201C', '"').Replace("\u00AD", "", StringComparison.Ordinal).Replace('\u2010', '-').Replace('\u2011', '-');
}
