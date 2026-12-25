using System.Runtime.InteropServices;
using OddPdfs.Engine.Format;

namespace OddPdfs.Engine.Viewing;

/// <summary>The file has a password, or the one given is wrong.</summary>
public sealed class PasswordNeededException() : Exception("The file has a password.");

public enum LinkKind { Page, Web }

/// <param name="Area">On the page as it is shown.</param>
/// <param name="Y">Where on the target page, or null for its top.</param>
public sealed record PageLink(RectD Area, int Page, double? Y, string? Address);

public sealed record OutlineItem(string Title, int Page, double? Y, string? Address, IReadOnlyList<OutlineItem> Children);

/// <summary>What the author of a locked file lets everyone do who only has the password for reading.</summary>
[Flags]
public enum Rights { None = 0, Print = 1, Change = 2, Copy = 4, Annotate = 8, FillForms = 16, Arrange = 32, All = 63 }

/// <summary>Shows a PDF: draws its pages and reads its text, links and outline. Any thread may use it.</summary>
public sealed unsafe partial class PdfView : IDisposable
{
    private readonly Nesting _nesting;
    private GCHandle _handle;
    private Pdfium.FileAccess* _access;
    private Pdfium.FormFillInfo* _formInfo;
    private nint _document, _form;
    private readonly LinkedList<(int Index, nint Page)> _pages = [];
    private readonly Dictionary<int, PageShape> _shapes = [];
    private const int PagesToKeep = 6;

    /// <summary>For the thread of the window: what it asks comes before what is drawn in the background.</summary>
    public static void PutThisThreadFirst() => Pdfium.IsFirst = true;

    /// <summary>Loads the library that draws, so that the first file does not wait for it.</summary>
    public static void Warm() => System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(Pdfium).TypeHandle);

    private static nint _fontHolder;
    private static readonly Dictionary<(string Name, char Letter), double> _standardWidths = [];

    /// <summary>How wide a letter is in a font that every reader has, for a size of 1.</summary>
    internal static double StandardWidth(string name, char letter)
    {
        using (Pdfium.Enter())
        {
            if (_standardWidths.TryGetValue((name, letter), out double known))
                return known;
            if (_fontHolder == 0)
                _fontHolder = Pdfium.FPDF_CreateNewDocument();
            nint font = Pdfium.FPDFText_LoadStandardFont(_fontHolder, name);
            float width = 0;
            if (font == 0 || Pdfium.FPDFFont_GetGlyphWidth(font, letter, 1000, &width) == 0)
                width = 0;
            if (font != 0)
                Pdfium.FPDFFont_Close(font);
            return _standardWidths[(name, letter)] = width / 1000;
        }
    }

    public int PageCount { get; }
    public bool IsLocked { get; }
    public Rights Rights { get; }
    public int SignatureCount { get; }
    public bool HasForm { get; }

    /// <exception cref="FileTooLargeException" />
    internal static void Need(long length)
    {
        if (OperatingSystem.IsWindows() && length > uint.MaxValue)
            throw new FileTooLargeException();
    }

    /// <param name="source">Has to stay open for as long as this is used.</param>
    /// <param name="file">The same, when it was read already.</param>
    /// <exception cref="PasswordNeededException" />
    /// <exception cref="PdfFormatException" />
    public PdfView(IByteSource source, string? password = null, PdfFile? file = null)
    {
        _nesting = new Nesting(source, password, file);
        _handle = GCHandle.Alloc(source);
        _access = (Pdfium.FileAccess*)NativeMemory.AllocZeroed((nuint)sizeof(Pdfium.FileAccess));
        try
        {
            if (source.Length == 0)
                throw new PdfFormatException("The file is empty.");
            Need(source.Length);
            _access->Length = new CULong(checked((nuint)source.Length));
            _access->GetBlock = &Pdfium.ReadBlock;
            _access->Parameter = GCHandle.ToIntPtr(_handle);
            using (Pdfium.Enter())
            {
                _document = Open(password);
                PageCount = Pdfium.FPDF_GetPageCount(_document);
                int revision = Pdfium.FPDF_GetSecurityHandlerRevision(_document);
                IsLocked = revision > 0;
                Rights = IsLocked ? ToRights((uint)Pdfium.FPDF_GetDocPermissions(_document).Value, revision) : Rights.All;
                SignatureCount = Math.Max(0, Pdfium.FPDF_GetSignatureCount(_document));
                HasForm = Pdfium.FPDF_GetFormType(_document) > 0;
                _formInfo = (Pdfium.FormFillInfo*)NativeMemory.AllocZeroed((nuint)sizeof(Pdfium.FormFillInfo));
                *_formInfo = Pdfium.QuietForm();
                _form = Pdfium.FPDFDOC_InitFormFillEnvironment(_document, _formInfo);
                if (_form != 0)
                    Pdfium.FPDF_SetFormFieldHighlightAlpha(_form, 0);
            }

            if (PageCount == 0)
                throw new PdfFormatException("The file has no pages.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private nint Open(string? password)
    {
        // Old files have passwords in Latin letters, new ones in UTF-8. For most passwords it is the same.
        foreach (var encoding in (System.Text.Encoding[])[System.Text.Encoding.UTF8, System.Text.Encoding.Latin1])
        {
            byte[] bytes = [.. encoding.GetBytes(password ?? ""), 0];
            fixed (byte* text = bytes)
            {
                nint document = Pdfium.FPDF_LoadCustomDocument(_access, password is null ? null : text);
                if (document != 0)
                    return document;
            }
        }

        throw Pdfium.FPDF_GetLastError() switch
        {
            4 => new PasswordNeededException(),
            5 => new PdfFormatException("The file is locked in a way that OddPDFs does not know."),
            _ => new PdfFormatException("The file is not a PDF, or it is too broken to read.")
        };
    }

    private static Rights ToRights(uint bits, int revision)
    {
        var rights = Rights.None;
        void If(int bit, Rights right) => rights |= (bits >> bit - 1 & 1) != 0 ? right : 0;
        If(3, Rights.Print);
        If(4, Rights.Change | Rights.Arrange);
        If(5, Rights.Copy);
        If(6, Rights.Annotate | Rights.FillForms);
        if (revision >= 3)
        {
            If(9, Rights.FillForms);
            If(11, Rights.Arrange);
        }

        return rights;
    }

    public void Dispose()
    {
        using (Pdfium.Enter())
        {
            foreach (var (_, page) in _pages)
                Pdfium.FPDF_ClosePage(page);
            _pages.Clear();
            if (_form != 0)
                Pdfium.FPDFDOC_ExitFormFillEnvironment(_form);
            if (_document != 0)
                Pdfium.FPDF_CloseDocument(_document);
            (_form, _document) = (0, 0);
            NativeMemory.Free(_access);
            NativeMemory.Free(_formInfo);
            _access = null;
            _formInfo = null;
            if (_handle.IsAllocated)
                _handle.Free();
        }
    }

    private nint Page(int index)
    {
        ObjectDisposedException.ThrowIf(_document == 0, this);
        for (var node = _pages.First; node is not null; node = node.Next)
        {
            if (node.Value.Index != index)
                continue;
            _pages.Remove(node);
            _pages.AddFirst(node);
            return node.Value.Page;
        }

        // PDFium would work on such a page for years, and nothing else could be done meanwhile.
        if (!_nesting.IsReasonable(index, PageCount))
            throw new PdfFormatException($"Page {index + 1} is made so that it would take forever to show.");
        nint page = Pdfium.FPDF_LoadPage(_document, index);
        if (page == 0)
            throw new PdfFormatException($"Page {index + 1} can't be read.");
        _pages.AddFirst((index, page));
        if (_pages.Count > PagesToKeep)
        {
            Pdfium.FPDF_ClosePage(_pages.Last!.Value.Page);
            _pages.RemoveLast();
        }

        return page;
    }

    /// <summary>Its size in points as it is shown. Fast, also for a page that was never opened.</summary>
    public (double Width, double Height) GetSize(int index)
    {
        using (Pdfium.Enter())
        {
            ObjectDisposedException.ThrowIf(_document == 0, this);
            var size = stackalloc float[2];
            // A page without a size, or with an impossible one, is shown as a sheet of Letter.
            var (width, height) = Pdfium.FPDF_GetPageSizeByIndexF(_document, index, size) != 0 && size[0] >= 1 && size[1] >= 1 ? (size[0], size[1]) : (612, 792);
            return Turn % 180 == 0 ? (width, height) : (height, width);
        }
    }

    /// <summary>All pages are shown turned by this, in steps of 90 degrees. The file itself stays as it is.</summary>
    public int Turn { get; internal init; }

    public PageShape GetShape(int index)
    {
        using (Pdfium.Enter())
        {
            if (_shapes.TryGetValue(index, out var shape))
                return shape;
            nint page = Page(index);
            Pdfium.RectF box;
            if (Pdfium.FPDF_GetPageBoundingBox(page, &box) == 0)
                box = default;
            double width = Pdfium.FPDF_GetPageWidthF(page), height = Pdfium.FPDF_GetPageHeightF(page);
            return _shapes[index] = new PageShape(Turn % 180 == 0 ? width : height, Turn % 180 == 0 ? height : width, (Pdfium.FPDFPage_GetRotation(page) * 90 + Turn) % 360, box.Left, Math.Min(box.Bottom, box.Top));
        }
    }

    /// <summary>Draws a part of a page.</summary>
    /// <param name="scale">Pixels for each point.</param>
    /// <param name="left">The first pixel, counted on the whole page at this scale.</param>
    /// <param name="pixels">Four bytes each: blue, green, red and one that is always 255.</param>
    /// <returns>False when it was cancelled, or when the window needed something else first.</returns>
    public bool Draw(int index, double scale, int left, int top, int width, int height, Span<byte> pixels, bool annotations = true, bool forPrinting = false, CancellationTokenSource? stop = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pixels.Length, checked(width * height * 4));
        const int showAnnotations = 1, printing = 0x800, bgrx = 3;
        // Who waits at the window gets in before this.
        while (!Pdfium.IsFirst && Pdfium.IsNeeded)
            Thread.Sleep(0);
        using (Pdfium.Enter())
        {
            if (stop?.IsCancellationRequested == true)
                return false;
            nint page = Page(index);
            var shape = GetShape(index);
            int fullWidth = Math.Max(1, (int)Math.Round(shape.Width * scale)), fullHeight = Math.Max(1, (int)Math.Round(shape.Height * scale));
            int flags = (annotations ? showAnnotations : 0) | (forPrinting ? printing : 0);
            var handle = GCHandle.Alloc(stop ?? new CancellationTokenSource());
            fixed (byte* first = pixels)
            {
                nint bitmap = Pdfium.FPDFBitmap_CreateEx(width, height, bgrx, first, width * 4);
                if (bitmap == 0)
                    throw new OutOfMemoryException();
                try
                {
                    Pdfium.FPDFBitmap_FillRect(bitmap, 0, 0, width, height, new CULong(0xFFFFFFFF));
                    var pause = new Pdfium.Pause { Version = 1, NeedToPauseNow = &Pdfium.ShouldStop, User = GCHandle.ToIntPtr(handle) };
                    int state = Pdfium.FPDF_RenderPageBitmap_Start(bitmap, page, -left, -top, fullWidth, fullHeight, Turn / 90, flags, &pause);
                    while (state == 1 && stop?.IsCancellationRequested != true && (Pdfium.IsFirst || stop is null || !Pdfium.IsNeeded))
                        state = Pdfium.FPDF_RenderPage_Continue(page, &pause);
                    Pdfium.FPDF_RenderPage_Close(page);
                    if (state == 1)
                        return false;
                    if (_form != 0 && annotations)
                        Pdfium.FPDF_FFLDraw(_form, bitmap, page, -left, -top, fullWidth, fullHeight, Turn / 90, flags);
                }
                finally
                {
                    Pdfium.FPDFBitmap_Destroy(bitmap);
                    handle.Free();
                }
            }

            for (int i = 3; i < width * height * 4; i += 4)
                pixels[i] = 255;
            return true;
        }
    }

    /// <summary>The scale, or less for a page that is so large or so long that no picture could hold it.</summary>
    /// <param name="mostPixels">On the whole page.</param>
    public static double MostScale(PageShape shape, double scale, double mostPixels = 200e6)
    {
        const double longest = 30_000;
        double width = Math.Max(1e-3, shape.Width), height = Math.Max(1e-3, shape.Height);
        return Math.Min(Math.Min(scale, Math.Sqrt(mostPixels / width / height)), longest / Math.Max(width, height));
    }

    /// <summary>A whole page as a picture.</summary>
    public PageImage DrawPage(int index, double scale, bool annotations = true, bool forPrinting = false)
    {
        var shape = GetShape(index);
        scale = MostScale(shape, scale);
        int width = Math.Max(1, (int)Math.Round(shape.Width * scale)), height = Math.Max(1, (int)Math.Round(shape.Height * scale));
        var pixels = new byte[checked(width * height * 4)];
        Draw(index, scale, 0, 0, width, height, pixels, annotations, forPrinting);
        return new PageImage(width, height, pixels);
    }

    /// <summary>The text of a page, with the place of each letter as the page is shown.</summary>
    public PageText GetText(int index)
    {
        using (Pdfium.Enter())
        {
            var shape = GetShape(index);
            nint text = Pdfium.FPDFText_LoadPage(Page(index));
            if (text == 0)
                return PageText.Empty;
            try
            {
                int count = Math.Max(0, Pdfium.FPDFText_CountChars(text));
                var found = new char[count + 16];
                var areas = new RectD[count + 16];
                int length = 0;
                // Only few pages have something to repair, and that takes longer than all the rest.
                List<TextRepair.Letter>? letters = null;
                var spans = new Dictionary<nint, nint>();
                nint lastPiece = 0, lastSpan = 0;
                for (int i = 0; i < count; i++)
                {
                    uint code = Pdfium.FPDFText_GetUnicode(text, i);
                    if (code is 0 or 0xFFFE or 0xFFFF)
                        continue;
                    // A word that goes on in the next line. PDFium marks it like this, and leaves the line break out.
                    bool isBroken = code == 2;
                    if (isBroken)
                        code = '-';
                    var area = default(RectD);
                    Pdfium.RectF box;
                    if (code is not ('\r' or '\n') && Pdfium.FPDFText_GetLooseCharBox(text, i, &box) != 0)
                        area = shape.ToView(new RectD(box.Left, Math.Min(box.Bottom, box.Top), box.Right, Math.Max(box.Bottom, box.Top)));
                    nint piece = Pdfium.FPDFText_GetTextObject(text, i);
                    if (piece != lastPiece)
                    {
                        if (!spans.TryGetValue(piece, out lastSpan))
                            spans[piece] = lastSpan = SpanOf(piece);
                        lastPiece = piece;
                    }

                    // Some letters take two places, also when PDFium already gives them as two.
                    bool isPair = code is > 0xFFFF and <= 0x10FFFF;
                    if (letters is null && (lastSpan != 0 || !isPair && TextRepair.IsFromTheRight((char)code)))
                    {
                        // From the beginning, because what comes before belongs to it.
                        letters = new List<TextRepair.Letter>(count);
                        i = -1;
                        continue;
                    }

                    if (letters is not null)
                    {
                        letters.Add(new(isPair ? char.ConvertFromUtf32((int)code) : ((char)code).ToString(), area, lastSpan, piece, Pdfium.FPDFText_IsGenerated(text, i) == 1));
                        if (isBroken)
                        {
                            letters.Add(new("\r", default, default, piece, true));
                            letters.Add(new("\n", default, default, piece, true));
                        }

                        continue;
                    }

                    if (length + 3 > found.Length)
                    {
                        Array.Resize(ref found, found.Length * 2);
                        Array.Resize(ref areas, areas.Length * 2);
                    }

                    if (isPair)
                    {
                        (found[length], areas[length++]) = ((char)(0xD7C0 + (code >> 10)), area);
                        code = 0xDC00 | code & 0x3FF;
                    }

                    (found[length], areas[length++]) = ((char)code, area);
                    if (isBroken)
                    {
                        (found[length], areas[length++]) = ('\r', default);
                        (found[length], areas[length++]) = ('\n', default);
                    }
                }

                if (letters is not null)
                    return TextRepair.Apply(letters);
                Array.Resize(ref areas, length);
                return new PageText(new string(found, 0, length), areas);
            }
            finally
            {
                Pdfium.FPDFText_ClosePage(text);
            }
        }
    }

    /// <summary>The part of the page around this piece that says itself what its text is, or 0.</summary>
    private static nint SpanOf(nint piece)
    {
        if (piece == 0)
            return 0;
        for (int i = Pdfium.FPDFPageObj_CountMarks(piece) - 1; i >= 0; i--)
        {
            nint mark = Pdfium.FPDFPageObj_GetMark(piece, (uint)i);
            if (mark != 0 && Pdfium.FPDFPageObjMark_GetParamValueType(mark, "ActualText") == 3)
                return mark;
        }

        return 0;
    }

    public IReadOnlyList<PageLink> GetLinks(int index)
    {
        using (Pdfium.Enter())
        {
            var links = new List<PageLink>();
            var shape = GetShape(index);
            nint page = Page(index), link;
            int position = 0;
            while (Pdfium.FPDFLink_Enumerate(page, &position, &link) != 0)
            {
                Pdfium.RectF box;
                if (Pdfium.FPDFLink_GetAnnotRect(link, &box) == 0)
                    continue;
                var (target, y, address) = Target(Pdfium.FPDFLink_GetDest(_document, link), Pdfium.FPDFLink_GetAction(link));
                if (target >= 0 || address is not null)
                    links.Add(new PageLink(shape.ToView(new RectD(box.Left, Math.Min(box.Bottom, box.Top), box.Right, Math.Max(box.Bottom, box.Top))), target, y, address));
            }

            // Addresses that are only written there.
            nint text = Pdfium.FPDFText_LoadPage(page);
            if (text == 0)
                return links;
            nint found = Pdfium.FPDFLink_LoadWebLinks(text);
            if (found != 0)
            {
                int known = links.Count;
                for (int i = 0, count = Pdfium.FPDFLink_CountWebLinks(found); i < count; i++)
                {
                    int length = Pdfium.FPDFLink_GetURL(found, i, null, 0);
                    if (length <= 1)
                        continue;
                    var buffer = new char[length];
                    fixed (char* start = buffer)
                        Pdfium.FPDFLink_GetURL(found, i, (ushort*)start, length);
                    for (int k = 0, parts = Pdfium.FPDFLink_CountRects(found, i); k < parts; k++)
                    {
                        double left, top, right, bottom;
                        if (Pdfium.FPDFLink_GetRect(found, i, k, &left, &top, &right, &bottom) == 0)
                            continue;
                        var area = shape.ToView(new RectD(left, Math.Min(top, bottom), right, Math.Max(top, bottom)));
                        if (!links.Take(known).Any(other => other.Area.Contains(area.Middle)))
                            links.Add(new PageLink(area, -1, null, new string(buffer, 0, length - 1)));
                    }
                }

                Pdfium.FPDFLink_CloseWebLinks(found);
            }

            Pdfium.FPDFText_ClosePage(text);
            return links;
        }
    }

    private (int Page, double? Y, string? Address) Target(nint destination, nint action)
    {
        if (destination == 0 && action != 0)
        {
            // Going to a page and opening an address are fine. Starting programs and opening other files are not.
            ulong kind = Pdfium.FPDFAction_GetType(action).Value;
            if (kind == 1)
                destination = Pdfium.FPDFAction_GetDest(_document, action);
            else if (kind == 3)
            {
                string address = Pdfium.ReadUtf8((buffer, length) => Pdfium.FPDFAction_GetURIPath(_document, action, buffer, length));
                return (-1, null, address.Length > 0 ? address : null);
            }
        }

        if (destination == 0)
            return (-1, null, null);
        int page = Pdfium.FPDFDest_GetDestPageIndex(_document, destination);
        int hasX, hasY, hasZoom;
        float x, y, zoom;
        if (page < 0 || Pdfium.FPDFDest_GetLocationInPage(destination, &hasX, &hasY, &hasZoom, &x, &y, &zoom) == 0 || hasY == 0)
            return (page, null, null);
        return (page, Math.Max(0, GetShape(page).ToView(new PointD(hasX != 0 ? x : 0, y)).Y), null);
    }

    public IReadOnlyList<OutlineItem> GetOutline()
    {
        using (Pdfium.Enter())
        {
            ObjectDisposedException.ThrowIf(_document == 0, this);
            var seen = new HashSet<nint>();
            return Children(0, 0);

            IReadOnlyList<OutlineItem> Children(nint parent, int depth)
            {
                var items = new List<OutlineItem>();
                // Broken outlines can go in circles.
                for (nint item = Pdfium.FPDFBookmark_GetFirstChild(_document, parent); item != 0 && depth < 32 && seen.Count < 50_000 && seen.Add(item); item = Pdfium.FPDFBookmark_GetNextSibling(_document, item))
                {
                    nint here = item;
                    string title = Pdfium.ReadUtf16((buffer, length) => Pdfium.FPDFBookmark_GetTitle(here, buffer, length)).Trim();
                    var (page, y, address) = Target(Pdfium.FPDFBookmark_GetDest(_document, item), Pdfium.FPDFBookmark_GetAction(item));
                    items.Add(new OutlineItem(title, page, y, address, Children(item, depth + 1)));
                }

                return items;
            }
        }
    }

    /// <param name="tag">Title, Author, Subject, Keywords, Creator, Producer, CreationDate or ModDate.</param>
    public string GetAbout(string tag)
    {
        using (Pdfium.Enter())
        {
            ObjectDisposedException.ThrowIf(_document == 0, this);
            return Pdfium.ReadUtf16((buffer, length) => Pdfium.FPDF_GetMetaText(_document, tag, buffer, length)).Trim();
        }
    }

    /// <summary>Where pictures are on a page, as it is shown. Dark pages keep them as they are.</summary>
    public IReadOnlyList<RectD> GetPictures(int index)
    {
        using (Pdfium.Enter())
        {
            const int picture = 3;
            var shape = GetShape(index);
            nint page = Page(index);
            var areas = new List<RectD>();
            for (int i = 0, count = Math.Min(20_000, Pdfium.FPDFPage_CountObjects(page)); i < count; i++)
            {
                nint item = Pdfium.FPDFPage_GetObject(page, i);
                float left, bottom, right, top;
                if (Pdfium.FPDFPageObj_GetType(item) == picture && Pdfium.FPDFPageObj_GetBounds(item, &left, &bottom, &right, &top) != 0)
                    areas.Add(shape.ToView(new RectD(left, bottom, right, top)));
            }

            return areas;
        }
    }

    /// <summary>Writes the file again as PDFium understands it: repaired, and without its password.</summary>
    public void WriteClean(Stream output)
    {
        const int withoutSecurity = 3;
        var writer = new Pdfium.Writer(output);
        var handle = GCHandle.Alloc(writer);
        try
        {
            using (Pdfium.Enter())
            {
                ObjectDisposedException.ThrowIf(_document == 0, this);
                var target = new Pdfium.FileWrite { Version = 1, WriteBlock = &Pdfium.WriteBlock, Parameter = GCHandle.ToIntPtr(handle) };
                if (Pdfium.FPDF_SaveAsCopy(_document, &target, new CULong(withoutSecurity)) == 0)
                    throw writer.Problem ?? new PdfFormatException("The file is too broken to change.");
            }
        }
        finally
        {
            handle.Free();
        }
    }
}

/// <summary>Four bytes for each pixel: blue, green, red and one that is not used.</summary>
public sealed record PageImage(int Width, int Height, byte[] Pixels);
