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
        (_source, _password) = (source, password);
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
                // Gaps that PDFium takes for spaces, each behind a letter that stands alone.
                var gaps = new List<int>();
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
                        letters.Add(new(isPair ? char.ConvertFromUtf32((int)code) : TextRepair.Joined(code) ?? ((char)code).ToString(), area, lastSpan, piece, Pdfium.FPDFText_IsGenerated(text, i) == 1));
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
                    else if (TextRepair.Joined(code) is { } joined)
                    {
                        // Each of them is where all are, as everywhere else where one drawing stands for more letters.
                        foreach (char one in joined.AsSpan(0, joined.Length - 1))
                            (found[length], areas[length++]) = (one, area);
                        code = joined[^1];
                    }

                    if (code == ' ' && length > 0 && char.IsLetterOrDigit(found[length - 1]) && (length == 1 || char.IsWhiteSpace(found[length - 2])) && Pdfium.FPDFText_IsGenerated(text, i) == 1)
                        gaps.Add(length);
                    (found[length], areas[length++]) = ((char)code, area);
                    if (isBroken)
                    {
                        (found[length], areas[length++]) = ('\r', default);
                        (found[length], areas[length++]) = ('\n', default);
                    }
                }

                if (letters is not null)
                    return TextRepair.Apply(letters);
                if (gaps.Count >= 4)
                    length = TextRepair.Tighten(found, areas, length, gaps);
                length = TextRepair.JoinRaised(found, areas, length);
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

    // For exporting

    /// <summary>The text of a page as <see cref="GetText"/> gives it, and for each letter how it looks and which line it stands on.</summary>
    internal PageLetters GetLetters(int index)
    {
        using (Pdfium.Enter())
        {
            var all = GetText(index);
            var looks = new LetterStyle[all.Text.Length];
            var baselines = new double[all.Text.Length];
            var shape = GetShape(index);
            nint text = Pdfium.FPDFText_LoadPage(Page(index));
            if (text == 0)
                return new PageLetters(PageText.Empty, [], []);
            try
            {
                var known = new Dictionary<nint, LetterStyle>();
                var fonts = new Dictionary<string, (string Family, bool Bold, bool Italic)>();
                // The same walk as for the text. Only where that put something right, the places say what belongs together.
                int count = Math.Max(0, Pdfium.FPDFText_CountChars(text)), at = 0;
                var found = new List<(RectD Area, LetterStyle Look, double Baseline)>(count);
                var last = LetterStyle.Plain;
                nint lastPiece = 0;
                double baseline = 0;
                bool isSame = true;
                for (int i = 0; i < count; i++)
                {
                    uint code = Pdfium.FPDFText_GetUnicode(text, i);
                    if (code is 0 or 0xFFFE or 0xFFFF)
                        continue;
                    nint piece = Pdfium.FPDFText_GetTextObject(text, i);
                    if (piece != 0 && piece != lastPiece)
                    {
                        if (!known.TryGetValue(piece, out var look))
                            known[piece] = look = LookOf(text, i, piece, shape, fonts);
                        (last, lastPiece) = (look, piece);
                    }

                    double x, y;
                    if (piece != 0 && Pdfium.FPDFText_GetCharOrigin(text, i, &x, &y) != 0)
                        baseline = shape.ToView(new PointD(x, y)).Y;
                    Pdfium.RectF box;
                    found.Add((code is not ('\r' or '\n') && Pdfium.FPDFText_GetLooseCharBox(text, i, &box) != 0
                        ? shape.ToView(new RectD(box.Left, Math.Min(box.Bottom, box.Top), box.Right, Math.Max(box.Bottom, box.Top))) : default, last, baseline));
                    for (int k = code == 2 ? 3 : code is > 0xFFFF and <= 0x10FFFF ? 2 : 1; k > 0 && isSame; k--, at++)
                    {
                        isSame = at < looks.Length && (code is 2 or > 0xFFFF || all.Text[at] == (char)code);
                        if (isSame)
                            (looks[at], baselines[at]) = (last, baseline);
                    }
                }

                if (!isSame || at != looks.Length)
                    FindByPlace(all, found, looks, baselines);
                return new PageLetters(all, looks, baselines);
            }
            finally
            {
                Pdfium.FPDFText_ClosePage(text);
            }
        }
    }

    private static void FindByPlace(PageText all, List<(RectD Area, LetterStyle Look, double Baseline)> found, LetterStyle[] looks, double[] baselines)
    {
        var places = new Dictionary<RectD, (LetterStyle Look, double Baseline)>();
        foreach (var (area, look, baseline) in found)
            places.TryAdd(area, (look, baseline));
        var now = (Look: LetterStyle.Plain, Baseline: 0d);
        for (int i = 0; i < looks.Length; i++)
        {
            var area = all.Areas[i];
            if (!area.IsEmpty)
            {
                if (!places.TryGetValue(area, out var there))
                {
                    // Several pieces became one, which is where all of them were.
                    there = found.Where(letter => !letter.Area.IsEmpty && area.Contains(letter.Area.Middle)).Select(letter => (letter.Look, letter.Baseline)).FirstOrDefault((now.Look, area.Bottom));
                    places[area] = there;
                }

                now = there;
            }

            (looks[i], baselines[i]) = now;
        }
    }

    private static LetterStyle LookOf(nint text, int index, nint piece, PageShape shape, Dictionary<string, (string Family, bool Bold, bool Italic)> fonts)
    {
        Pdfium.Matrix matrix;
        if (Pdfium.FPDFText_GetMatrix(text, index, &matrix) == 0)
            matrix = new Pdfium.Matrix { A = 1, D = 1 };
        double size = Math.Abs(Pdfium.FPDFText_GetFontSize(text, index)) * Math.Sqrt((double)matrix.C * matrix.C + (double)matrix.D * matrix.D);
        double angle = Math.Atan2(matrix.B, matrix.A) * 180 / Math.PI - shape.Rotation;
        int flags = 0;
        var buffer = stackalloc byte[256];
        int length = (int)Pdfium.FPDFText_GetFontInfo(text, index, buffer, new CULong(256), &flags).Value;
        string name = length is > 1 and <= 256 ? System.Text.Encoding.UTF8.GetString(buffer, length - 1) : "";
        if (!fonts.TryGetValue(name, out var font))
            fonts[name] = font = FontNames.Read(name, flags, Pdfium.FPDFText_GetFontWeight(text, index));
        uint red, green, blue, alpha;
        int color = Pdfium.FPDFText_GetFillColor(text, index, &red, &green, &blue, &alpha) != 0 ? (int)(red << 16 | green << 8 | blue) : 0;
        int mode = Pdfium.FPDFTextObj_GetTextRenderMode(piece);
        // Drawn with an outline around it is how some programs make a font bold that has no bold letters.
        return new LetterStyle(size, font.Bold || mode == 2, font.Italic || matrix.B == 0 && matrix.D != 0 && matrix.C / matrix.D is > 0.15f and < 0.6f, font.Family, color, ((angle + 540) % 360) - 180, mode is 3 or 7);
    }

    /// <summary>Lines, areas, and pictures of a page: what can be a table, a chart, or a photo.</summary>
    internal List<PageMark> GetMarks(int index)
    {
        using (Pdfium.Enter())
        {
            var shape = GetShape(index);
            nint page = Page(index);
            var marks = new List<PageMark>();
            int left = 20_000;
            for (int i = 0, count = Pdfium.FPDFPage_CountObjects(page); i < count && left > 0; i++)
                Look(Pdfium.FPDFPage_GetObject(page, i), new Pdfium.Matrix { A = 1, D = 1 }, 0);
            return marks;

            void Look(nint item, Pdfium.Matrix around, int depth)
            {
                left--;
                const int path = 2, picture = 3, form = 5;
                int kind = Pdfium.FPDFPageObj_GetType(item);
                if (kind == form && depth < 8)
                {
                    Pdfium.Matrix own;
                    if (Pdfium.FPDFPageObj_GetMatrix(item, &own) == 0)
                        return;
                    own = Multiply(own, around);
                    for (int i = 0, count = Pdfium.FPDFFormObj_CountObjects(item); i < count && left > 0; i++)
                        Look(Pdfium.FPDFFormObj_GetObject(item, new CULong((uint)i)), own, depth + 1);
                }
                else if (kind == path)
                    AddPath(item, around);
                else if (kind == picture)
                {
                    float x0, y0, x1, y1;
                    if (Pdfium.FPDFPageObj_GetBounds(item, &x0, &y0, &x1, &y1) == 0)
                        return;
                    // Only the part that is seen, which is less when it is cut.
                    var area = ToView(new RectD(x0, y0, x1, y1), around);
                    if (depth == 0)
                        area = Cut(item, area);
                    area = area.Intersect(new RectD(0, 0, shape.Width, shape.Height));
                    if (!area.IsEmpty)
                        marks.Add(new PageMark(DrawnKind.Picture, area, 0));
                }
            }

            RectD ToView(RectD area, Pdfium.Matrix matrix) => shape.ToView(RectOf([Apply(matrix, area.Left, area.Top), Apply(matrix, area.Right, area.Top), Apply(matrix, area.Left, area.Bottom), Apply(matrix, area.Right, area.Bottom)]));

            RectD Cut(nint item, RectD area)
            {
                nint clip = Pdfium.FPDFPageObj_GetClipPath(item);
                for (int i = 0, count = clip == 0 ? 0 : Math.Min(16, Pdfium.FPDFClipPath_CountPaths(clip)); i < count; i++)
                {
                    var points = new List<PointD>();
                    for (int k = 0, parts = Math.Min(200, Pdfium.FPDFClipPath_CountPathSegments(clip, i)); k < parts; k++)
                    {
                        float x, y;
                        if (Pdfium.FPDFPathSegment_GetPoint(Pdfium.FPDFClipPath_GetPathSegment(clip, i, k), &x, &y) != 0)
                            points.Add(new PointD(x, y));
                    }

                    if (points.Count > 2 && shape.ToView(RectOf(points)).Intersect(area) is { IsEmpty: false } less)
                        area = less;
                }

                return area;
            }

            void AddPath(nint item, Pdfium.Matrix around)
            {
                int fill, stroke;
                Pdfium.Matrix own;
                if (Pdfium.FPDFPath_GetDrawMode(item, &fill, &stroke) == 0 || fill == 0 && stroke == 0 || Pdfium.FPDFPageObj_GetMatrix(item, &own) == 0)
                    return;
                uint red, green, blue, alpha = 255;
                int color = fill != 0 && Pdfium.FPDFPageObj_GetFillColor(item, &red, &green, &blue, &alpha) != 0 ? (int)(red << 16 | green << 8 | blue) : 0;
                bool isFilled = fill != 0 && alpha > 0, isStroked = stroke != 0;
                if (!isFilled && !isStroked)
                    return;
                own = Multiply(own, around);
                int count = Pdfium.FPDFPath_CountSegments(item);
                const int most = 4000;
                var points = new List<PointD>();
                bool isCurved = false;
                for (int i = 0; i < Math.Min(count, most); i++)
                {
                    nint segment = Pdfium.FPDFPath_GetPathSegment(item, i);
                    int kind = Pdfium.FPDFPathSegment_GetType(segment);
                    float x, y;
                    if (Pdfium.FPDFPathSegment_GetPoint(segment, &x, &y) == 0)
                        continue;
                    const int curve = 1, move = 2;
                    if (kind == move)
                        Close(false);
                    points.Add(shape.ToView(Apply(own, x, y)));
                    isCurved |= kind == curve;
                    if (Pdfium.FPDFPathSegment_GetClose(segment) != 0)
                        Close(true);
                }

                Close(false);

                void Close(bool closed)
                {
                    if (points.Count > 1)
                    {
                        var area = RectOf(points);
                        const double thin = 2.5;
                        bool isFlat = !isCurved && (area.Height <= thin || area.Width <= thin), isBox = !isCurved && points.Count is 4 or 5 && points.All(point => (Math.Abs(point.X - area.Left) < 0.1 || Math.Abs(point.X - area.Right) < 0.1) && (Math.Abs(point.Y - area.Top) < 0.1 || Math.Abs(point.Y - area.Bottom) < 0.1));
                        if (isFlat && Math.Max(area.Width, area.Height) > thin)
                            marks.Add(new PageMark(DrawnKind.Line, area, color));
                        else if (isBox)
                        {
                            if (isFilled)
                                marks.Add(new PageMark(DrawnKind.Area, area, color));
                            if (isStroked)
                                marks.AddRange([new(DrawnKind.Line, area with { Bottom = area.Top }, 0), new(DrawnKind.Line, area with { Top = area.Bottom }, 0), new(DrawnKind.Line, area with { Right = area.Left }, 0), new(DrawnKind.Line, area with { Left = area.Right }, 0)]);
                        }
                        else if (isStroked && !closed && !isCurved && points.Zip(points.Skip(1)).All(pair => Math.Abs(pair.First.X - pair.Second.X) < 0.1 || Math.Abs(pair.First.Y - pair.Second.Y) < 0.1))
                            marks.AddRange(points.Zip(points.Skip(1)).Select(pair => new PageMark(DrawnKind.Line, RectD.Around(pair.First, pair.Second), 0)));
                        else
                            marks.Add(new PageMark(DrawnKind.Drawing, area, color));
                    }

                    points.Clear();
                    isCurved = false;
                }
            }
        }
    }

    private static RectD RectOf(IReadOnlyList<PointD> points) => new(points.Min(point => point.X), points.Min(point => point.Y), points.Max(point => point.X), points.Max(point => point.Y));
    private static PointD Apply(Pdfium.Matrix m, double x, double y) => new(m.A * x + m.C * y + m.E, m.B * x + m.D * y + m.F);
    private static Pdfium.Matrix Multiply(Pdfium.Matrix a, Pdfium.Matrix b) => new()
    {
        A = a.A * b.A + a.B * b.C, B = a.A * b.B + a.B * b.D, C = a.C * b.A + a.D * b.C, D = a.C * b.B + a.D * b.D,
        E = a.E * b.A + a.F * b.C + b.E, F = a.E * b.B + a.F * b.D + b.F
    };

    /// <summary>A part of a page as a picture.</summary>
    /// <param name="withText">Without it, words that stand over a photo are left out, because they are written beside it.</param>
    internal PageImage DrawPart(int index, RectD area, double scale, bool withText)
    {
        using (Pdfium.Enter())
        {
            var shape = GetShape(index);
            scale = MostScale(shape with { Width = area.Width, Height = area.Height }, Math.Min(scale, MostScale(shape, scale, 2e9)), 60e6);
            int left = (int)Math.Floor(area.Left * scale), top = (int)Math.Floor(area.Top * scale);
            int width = Math.Max(1, (int)Math.Ceiling(area.Right * scale) - left), height = Math.Max(1, (int)Math.Ceiling(area.Bottom * scale) - top);
            var pixels = new byte[checked(width * height * 4)];
            nint page = Page(index);
            var hidden = new List<nint>();
            try
            {
                const int text = 1;
                for (int i = 0, count = withText ? 0 : Pdfium.FPDFPage_CountObjects(page); i < count; i++)
                    if (Pdfium.FPDFPage_GetObject(page, i) is var item && Pdfium.FPDFPageObj_GetType(item) == text && Pdfium.FPDFPageObj_SetIsActive(item, 0) != 0)
                        hidden.Add(item);
                // In one go, because nobody else may see the page while a part of it is hidden.
                fixed (byte* first = pixels)
                {
                    const int bgrx = 3;
                    nint bitmap = Pdfium.FPDFBitmap_CreateEx(width, height, bgrx, first, width * 4);
                    if (bitmap == 0)
                        throw new OutOfMemoryException();
                    Pdfium.FPDFBitmap_FillRect(bitmap, 0, 0, width, height, new CULong(0xFFFFFFFF));
                    Pdfium.FPDF_RenderPageBitmap(bitmap, page, -left, -top, Math.Max(1, (int)Math.Round(shape.Width * scale)), Math.Max(1, (int)Math.Round(shape.Height * scale)), 0, 0);
                    Pdfium.FPDFBitmap_Destroy(bitmap);
                }
            }
            finally
            {
                foreach (nint item in hidden)
                    Pdfium.FPDFPageObj_SetIsActive(item, 1);
            }

            return new PageImage(width, height, pixels);
        }
    }
}

/// <summary>Four bytes for each pixel: blue, green, red and one that is not used.</summary>
public sealed record PageImage(int Width, int Height, byte[] Pixels);
