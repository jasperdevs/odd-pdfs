using OddPdfs.Engine.Format;
using OddPdfs.Engine.Viewing;

namespace OddPdfs.Engine.Editing;

/// <summary>Shows only a part of a page. What is outside stays in the file, so it can be brought back.</summary>
public static class Crop
{
    /// <param name="area">On the page as it is shown now.</param>
    public static void Set(PdfFile.Edit edit, PdfRef page, PageShape shape, RectD area)
    {
        area = area.Intersect(new RectD(0, 0, shape.Width, shape.Height));
        if (area.Width < 10 || area.Height < 10)
            return;
        var box = shape.ToFile(area);
        var dict = edit.ChangeDict(page);
        dict["CropBox"] = PdfArray.Numbers(box.Left, box.Top, box.Right, box.Bottom);
        // They say what is cut off in a print shop, and may not be larger than what is shown.
        foreach (var key in (string[])["TrimBox", "BleedBox", "ArtBox"])
            dict.Remove(key);
    }

    public static bool IsSet(PdfFile file, PdfRef page)
    {
        var dict = file.Dict(page)!;
        RectD crop = Fields.Rect(file.Array(Pages.Inherit(file.Resolve, dict, "CropBox"))), all = Fields.Rect(file.Array(Pages.Inherit(file.Resolve, dict, "MediaBox")));
        return !crop.IsEmpty && (crop.Left > all.Left + 0.5 || crop.Top > all.Top + 0.5 || crop.Right < all.Right - 0.5 || crop.Bottom < all.Bottom - 0.5);
    }

    /// <summary>Shows the whole page again.</summary>
    public static void Clear(PdfFile.Edit edit, PdfRef page)
    {
        var dict = edit.ChangeDict(page);
        // It may come from the list of pages, so it is said here that there is none.
        if (PdfValues.Clone(edit.Get(Pages.Inherit(edit.Get, dict, "MediaBox"))) is PdfArray all)
            dict["CropBox"] = all;
    }

    /// <summary>The part of the page where something is, with a little paper around it. Null for an empty page.</summary>
    public static RectD? Find(PdfView view, int page, double around = 12)
    {
        var shape = view.GetShape(page);
        double scale = PdfView.MostScale(shape, 1, 2e6);
        var picture = view.DrawPage(page, scale);
        int left = picture.Width, top = picture.Height, right = -1, bottom = -1;
        for (int y = 0; y < picture.Height; y++)
        {
            var row = picture.Pixels.AsSpan(y * picture.Width * 4, picture.Width * 4);
            for (int x = 0; x < picture.Width; x++)
                if (row[x * 4] < 244 || row[x * 4 + 1] < 244 || row[x * 4 + 2] < 244)
                    (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
        }

        return right < 0 ? null : new RectD(left / scale, top / scale, (right + 1) / scale, (bottom + 1) / scale).Grow(around).Intersect(new RectD(0, 0, shape.Width, shape.Height));
    }
}
