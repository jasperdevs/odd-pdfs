using System.Text;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Editing;

/// <summary>Places on a page that lead to an address or to another page.</summary>
public static class Links
{
    /// <summary>The address as a program for the internet wants it, or null when it is none.</summary>
    public static string? Address(string typed)
    {
        typed = typed.Trim();
        if (typed.Length == 0 || typed.Any(char.IsWhiteSpace))
            return null;
        if (typed.Contains('@') && !typed.Contains('/') && !typed.Contains(':'))
            typed = "mailto:" + typed;
        else if (!typed.Contains(':') || !typed.Contains("//", StringComparison.Ordinal) && !typed.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) && !typed.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
            typed = "https://" + typed;
        return Uri.TryCreate(typed, UriKind.Absolute, out var address) && address.Scheme is "http" or "https" or "mailto" or "tel" && (address.Scheme is "mailto" or "tel" || address.Host.Contains('.') || address.Host == "localhost") ? address.AbsoluteUri : null;
    }

    public static PdfRef Add(PdfFile.Edit edit, PdfRef page, PageShape shape, RectD area, string address)
    {
        var action = new PdfDict { ["S"] = new PdfName("URI"), ["URI"] = new PdfString(Encoding.UTF8.GetBytes(address)) };
        return Add(edit, page, shape, area, "A", action);
    }

    /// <param name="y">Where on the other page, as it is shown.</param>
    public static PdfRef Add(PdfFile.Edit edit, PdfRef page, PageShape shape, RectD area, PdfRef target, PageShape targetShape, double y = 0)
    {
        var at = targetShape.ToFile(new PointD(0, y));
        return Add(edit, page, shape, area, "Dest", PdfArray.Of(target, new PdfName("XYZ"), Math.Round(at.X, 2), Math.Round(at.Y, 2), null));
    }

    private static PdfRef Add(PdfFile.Edit edit, PdfRef page, PageShape shape, RectD area, string key, object target)
    {
        // Two links in one place would both answer.
        Remove(edit, page, shape, area);
        var box = shape.ToFile(area);
        var made = edit.Add(new PdfDict
        {
            ["Type"] = new PdfName("Annot"), ["Subtype"] = new PdfName("Link"), ["Rect"] = PdfArray.Numbers(box.Left, box.Top, box.Right, box.Bottom),
            ["Border"] = PdfArray.Of(0L, 0L, 0L), ["F"] = 4L, ["P"] = page, [key] = target
        });
        Notes.AddTo(edit, page, made);
        return made;
    }

    /// <summary>Takes away the links in this place. An address that is only written there still works in most readers.</summary>
    /// <returns>Whether there was one.</returns>
    public static bool Remove(PdfFile.Edit edit, PdfRef page, PageShape shape, RectD area)
    {
        var there = edit.Array(edit.Dict(page)?.Get("Annots")) ?? [];
        bool IsHere(object? item)
        {
            if (edit.Dict(item) is not { } dict || !dict.IsName("Subtype", "Link"))
                return false;
            var own = shape.ToView(Fields.Rect(edit.Array(dict.Get("Rect"))));
            var both = own.Intersect(area);
            return !both.IsEmpty && both.Width * both.Height > 0.6 * Math.Min(own.Width * own.Height, area.Width * area.Height);
        }

        if (!there.Any(IsHere))
            return false;
        edit.ChangeDict(page)["Annots"] = new PdfArray(there.Where(item => !IsHere(item)));
        return true;
    }
}
