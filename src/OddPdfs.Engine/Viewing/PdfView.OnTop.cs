using OddPdfs.Engine.Editing;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Viewing;

/// <summary>What lies on top of a page and can be read there: filled in fields, text that somebody added, and stamps.</summary>
public sealed unsafe partial class PdfView
{
    private readonly Lock _onTop = new();
    private readonly IByteSource _source;
    private readonly string? _password;
    private PdfFile? _known;
    private List<PdfRef>? _knownPages;

    /// <summary>
    /// The text of a page as <see cref="GetText"/> gives it, and after it what lies on top of the page. Whoever searches for a
    /// name, or blacks it out, means both.
    /// </summary>
    public PageText GetAllText(int index)
    {
        var text = GetText(index);
        if (!HasWordsOnTop(index) || TextOnTop(index) is not { Text.Length: > 0 } more)
            return text;
        return text.Text.Length == 0 ? more : new PageText(text.Text + "\r\n" + more.Text, [.. text.Areas, default, default, .. more.Areas]);
    }

    private bool HasWordsOnTop(int index)
    {
        const int freeText = 3, stamp = 13, field = 20;
        using (Pdfium.Enter())
        {
            nint page = Page(index);
            for (int i = 0, count = Pdfium.FPDFPage_GetAnnotCount(page); i < count; i++)
            {
                nint note = Pdfium.FPDFPage_GetAnnot(page, i);
                if (note == 0)
                    continue;
                int kind = Pdfium.FPDFAnnot_GetSubtype(note);
                Pdfium.FPDFPage_CloseAnnot(note);
                if (kind is freeText or stamp or field)
                    return true;
            }

            return false;
        }
    }

    /// <summary>For words of which nobody knows where each letter is. Then all of them are meant.</summary>
    internal static PageText Whole(string text, RectD area) => new(text, [.. text.Select(letter => char.IsWhiteSpace(letter) ? default : area)]);

    /// <summary>It is read from a page that has nothing else on it, where all of it was made a part of the page.</summary>
    private PageText? TextOnTop(int index)
    {
        try
        {
            byte[] made;
            IReadOnlyList<Note> written = [];
            IReadOnlyList<FieldPlace> filled = [];
            lock (_onTop)
            {
                _known ??= PdfFile.Load(_source, _password, isQuick: true);
                _knownPages ??= Pages.List(_known);
                if (_knownPages.Count != PageCount)
                    return null;
                made = PdfWriter.ToBytes(PdfDocument.Compose((edit, pages) =>
                {
                    // Letters that are drawn as shapes can't be read from the page. What they say stands beside them.
                    written = [.. Notes.List(_known, _knownPages, index, GetShape(index)).Where(note => note is { Kind: NoteKind.Text, Text.Length: > 0 })];
                    filled = [.. Fields.ListOn(_known, _knownPages, index, GetShape(index)).Where(field => field is { Kind: FieldKind.Text or FieldKind.Combo or FieldKind.List, IsPassword: false, Value.Length: > 0 })];
                    var page = Pages.Import(edit, _known, [index], leaves: ["Contents", "Resources", "Thumb"])[0];
                    Notes.Flatten(edit, page, isAll: true);
                    pages.Add(page);
                }).File);
            }

            using var view = new PdfView(new MemorySource(made)) { Turn = Turn };
            var text = view.GetText(0);
            foreach (var more in written.Select(note => (note.Area, Text: Notes.LettersOf(note))).Concat(filled.Select(field => (field.Area, Text: Whole(field.Value, field.Area)))))
            {
                int there = text.Areas.Where((area, i) => !char.IsWhiteSpace(text.Text[i]) && more.Area.Contains(area.Middle)).Count();
                if (there * 2 < more.Text.Text.Count(letter => !char.IsWhiteSpace(letter)))
                    text = text.Text.Length == 0 ? more.Text : new PageText(text.Text + "\r\n" + more.Text.Text, [.. text.Areas, default, default, .. more.Text.Areas]);
            }

            return text;
        }
        catch (Exception ex) when (ex is PdfFormatException or IOException or InvalidDataException or InvalidOperationException && ex is not ObjectDisposedException)
        {
            // A file that is broken there still has the text of its pages.
            return null;
        }
    }
}
