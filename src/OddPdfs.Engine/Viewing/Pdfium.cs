using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace OddPdfs.Engine.Viewing;

/// <summary>The parts of PDFium that are used. It does one thing at a time, so every call is made while holding <see cref="Gate"/>.</summary>
internal static unsafe partial class Pdfium
{
    private const string Library = "pdfium";
    public static readonly Lock Gate = new();

    private static int _waiting;

    /// <summary>Somebody at the window waits for an answer. Drawing a page in the background stops for that, and starts over.</summary>
    public static bool IsNeeded => Volatile.Read(ref _waiting) > 0;

    /// <summary>What the thread of the window asks comes before what is drawn in the background.</summary>
    [ThreadStatic] public static bool IsFirst;

    /// <summary>Like a lock on <see cref="Gate"/>, but the thread of the window doesn't stand in line.</summary>
    public static Lock.Scope Enter()
    {
        if (!IsFirst)
            return Gate.EnterScope();
        Interlocked.Increment(ref _waiting);
        try
        {
            return Gate.EnterScope();
        }
        finally
        {
            Interlocked.Decrement(ref _waiting);
        }
    }

    static Pdfium()
    {
        lock (Gate)
        {
            var config = new Config { Version = 2 };
            FPDF_InitLibraryWithConfig(&config);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Config { public int Version; public nint UserFontPaths, Isolate; public uint V8Slot; public nint Platform; public int Renderer; }

    [StructLayout(LayoutKind.Sequential)]
    public struct FileAccess { public CULong Length; public delegate* unmanaged[Cdecl]<nint, CULong, byte*, CULong, int> GetBlock; public nint Parameter; }

    [StructLayout(LayoutKind.Sequential)]
    public struct FileWrite { public int Version; public delegate* unmanaged[Cdecl]<FileWrite*, byte*, CULong, int> WriteBlock; public nint Parameter; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Pause { public int Version; public delegate* unmanaged[Cdecl]<Pause*, int> NeedToPauseNow; public nint User; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RectF { public float Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    public struct Matrix { public float A, B, C, D, E, F; }

    /// <summary>What PDFium calls back while it shows a form. Nothing in here lets a form do anything.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FormFillInfo
    {
        public int Version;
        public nint Release;
        public delegate* unmanaged[Cdecl]<nint, nint, double, double, double, double, void> Invalidate;
        public nint OutputSelectedRect;
        public delegate* unmanaged[Cdecl]<nint, int, void> SetCursor;
        public delegate* unmanaged[Cdecl]<nint, int, nint, int> SetTimer;
        public delegate* unmanaged[Cdecl]<nint, int, void> KillTimer;
        public delegate* unmanaged[Cdecl]<nint, SystemTime> GetLocalTime;
        public delegate* unmanaged[Cdecl]<nint, void> OnChange;
        public delegate* unmanaged[Cdecl]<nint, nint, int, nint> GetPage;
        public delegate* unmanaged[Cdecl]<nint, nint, nint> GetCurrentPage;
        public delegate* unmanaged[Cdecl]<nint, nint, int> GetRotation;
        public delegate* unmanaged[Cdecl]<nint, nint, void> ExecuteNamedAction;
        public nint SetTextFieldFocus, DoUriAction, DoGoToAction, JsPlatform;
        // Version 2, which is only read when it says so. There is room for it, in case.
        public fixed long More[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SystemTime { public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds; }

    [LibraryImport(Library)] public static partial void FPDF_InitLibraryWithConfig(Config* config);
    [LibraryImport(Library)] public static partial nint FPDF_LoadCustomDocument(FileAccess* access, byte* password);
    [LibraryImport(Library)] public static partial uint FPDF_GetLastError();
    [LibraryImport(Library)] public static partial void FPDF_CloseDocument(nint document);
    [LibraryImport(Library)] public static partial int FPDF_GetPageCount(nint document);
    [LibraryImport(Library)] public static partial int FPDFPage_GetAnnotCount(nint page);
    [LibraryImport(Library)] public static partial nint FPDFPage_GetAnnot(nint page, int index);
    [LibraryImport(Library)] public static partial int FPDFAnnot_GetSubtype(nint note);
    [LibraryImport(Library)] public static partial void FPDFPage_CloseAnnot(nint note);
    [LibraryImport(Library)] public static partial CULong FPDF_GetDocPermissions(nint document);
    [LibraryImport(Library)] public static partial int FPDF_GetSecurityHandlerRevision(nint document);
    [LibraryImport(Library)] public static partial int FPDF_GetSignatureCount(nint document);
    [LibraryImport(Library)] public static partial int FPDF_GetFormType(nint document);
    [LibraryImport(Library)] public static partial int FPDF_SaveAsCopy(nint document, FileWrite* writer, CULong flags);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] public static partial CULong FPDF_GetMetaText(nint document, string tag, void* buffer, CULong length);
    [LibraryImport(Library)] public static partial int FPDF_GetPageSizeByIndexF(nint document, int index, float* size);

    [LibraryImport(Library)] public static partial nint FPDF_LoadPage(nint document, int index);
    [LibraryImport(Library)] public static partial void FPDF_ClosePage(nint page);
    [LibraryImport(Library)] public static partial float FPDF_GetPageWidthF(nint page);
    [LibraryImport(Library)] public static partial float FPDF_GetPageHeightF(nint page);
    [LibraryImport(Library)] public static partial int FPDFPage_GetRotation(nint page);
    [LibraryImport(Library)] public static partial int FPDF_GetPageBoundingBox(nint page, RectF* rect);

    [LibraryImport(Library)] public static partial nint FPDFBitmap_CreateEx(int width, int height, int format, void* first, int stride);
    [LibraryImport(Library)] public static partial int FPDFBitmap_FillRect(nint bitmap, int left, int top, int width, int height, CULong color);
    [LibraryImport(Library)] public static partial void FPDFBitmap_Destroy(nint bitmap);
    [LibraryImport(Library)] public static partial int FPDF_RenderPageBitmap_Start(nint bitmap, nint page, int x, int y, int width, int height, int rotate, int flags, Pause* pause);
    [LibraryImport(Library)] public static partial int FPDF_RenderPage_Continue(nint page, Pause* pause);
    [LibraryImport(Library)] public static partial void FPDF_RenderPage_Close(nint page);

    [LibraryImport(Library)] public static partial nint FPDFDOC_InitFormFillEnvironment(nint document, FormFillInfo* info);
    [LibraryImport(Library)] public static partial void FPDFDOC_ExitFormFillEnvironment(nint form);
    [LibraryImport(Library)] public static partial void FPDF_FFLDraw(nint form, nint bitmap, nint page, int x, int y, int width, int height, int rotate, int flags);
    [LibraryImport(Library)] public static partial void FPDF_SetFormFieldHighlightAlpha(nint form, byte alpha);

    [LibraryImport(Library)] public static partial nint FPDF_CreateNewDocument();
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] public static partial nint FPDFText_LoadStandardFont(nint document, string name);
    [LibraryImport(Library)] public static partial int FPDFFont_GetGlyphWidth(nint font, uint letter, float size, float* width);
    [LibraryImport(Library)] public static partial void FPDFFont_Close(nint font);

    [LibraryImport(Library)] public static partial nint FPDFText_LoadPage(nint page);
    [LibraryImport(Library)] public static partial void FPDFText_ClosePage(nint text);
    [LibraryImport(Library)] public static partial int FPDFText_CountChars(nint text);
    [LibraryImport(Library)] public static partial uint FPDFText_GetUnicode(nint text, int index);
    [LibraryImport(Library)] public static partial int FPDFText_IsGenerated(nint text, int index);
    [LibraryImport(Library)] public static partial nint FPDFText_GetTextObject(nint text, int index);
    [LibraryImport(Library)] public static partial int FPDFPageObj_CountMarks(nint piece);
    [LibraryImport(Library)] public static partial nint FPDFPageObj_GetMark(nint piece, uint index);
    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)] public static partial int FPDFPageObjMark_GetParamValueType(nint mark, string key);
    [LibraryImport(Library)] public static partial int FPDFText_GetCharBox(nint text, int index, double* left, double* right, double* bottom, double* top);
    [LibraryImport(Library)] public static partial int FPDFText_GetLooseCharBox(nint text, int index, RectF* rect);
    [LibraryImport(Library)] public static partial double FPDFText_GetFontSize(nint text, int index);
    [LibraryImport(Library)] public static partial CULong FPDFText_GetFontInfo(nint text, int index, void* buffer, CULong length, int* flags);
    [LibraryImport(Library)] public static partial int FPDFText_GetFontWeight(nint text, int index);
    [LibraryImport(Library)] public static partial int FPDFText_GetFillColor(nint text, int index, uint* red, uint* green, uint* blue, uint* alpha);

    [LibraryImport(Library)] public static partial int FPDFLink_Enumerate(nint page, int* position, nint* link);
    [LibraryImport(Library)] public static partial int FPDFLink_GetAnnotRect(nint link, RectF* rect);
    [LibraryImport(Library)] public static partial nint FPDFLink_GetDest(nint document, nint link);
    [LibraryImport(Library)] public static partial nint FPDFLink_GetAction(nint link);
    [LibraryImport(Library)] public static partial CULong FPDFAction_GetType(nint action);
    [LibraryImport(Library)] public static partial nint FPDFAction_GetDest(nint document, nint action);
    [LibraryImport(Library)] public static partial CULong FPDFAction_GetURIPath(nint document, nint action, void* buffer, CULong length);
    [LibraryImport(Library)] public static partial int FPDFDest_GetDestPageIndex(nint document, nint destination);
    [LibraryImport(Library)] public static partial int FPDFDest_GetLocationInPage(nint destination, int* hasX, int* hasY, int* hasZoom, float* x, float* y, float* zoom);
    [LibraryImport(Library)] public static partial nint FPDFLink_LoadWebLinks(nint text);
    [LibraryImport(Library)] public static partial int FPDFLink_CountWebLinks(nint links);
    [LibraryImport(Library)] public static partial int FPDFLink_GetURL(nint links, int index, ushort* buffer, int length);
    [LibraryImport(Library)] public static partial int FPDFLink_CountRects(nint links, int index);
    [LibraryImport(Library)] public static partial int FPDFLink_GetRect(nint links, int index, int rect, double* left, double* top, double* right, double* bottom);
    [LibraryImport(Library)] public static partial void FPDFLink_CloseWebLinks(nint links);

    [LibraryImport(Library)] public static partial nint FPDFBookmark_GetFirstChild(nint document, nint bookmark);
    [LibraryImport(Library)] public static partial nint FPDFBookmark_GetNextSibling(nint document, nint bookmark);
    [LibraryImport(Library)] public static partial CULong FPDFBookmark_GetTitle(nint bookmark, void* buffer, CULong length);
    [LibraryImport(Library)] public static partial nint FPDFBookmark_GetDest(nint document, nint bookmark);
    [LibraryImport(Library)] public static partial nint FPDFBookmark_GetAction(nint bookmark);

    [LibraryImport(Library)] public static partial int FPDFPage_CountObjects(nint page);
    [LibraryImport(Library)] public static partial nint FPDFPage_GetObject(nint page, int index);
    [LibraryImport(Library)] public static partial int FPDFPageObj_GetType(nint item);
    [LibraryImport(Library)] public static partial int FPDFPageObj_GetBounds(nint item, float* left, float* bottom, float* right, float* top);

    /// <summary>Text that PDFium writes as UTF-16 into a buffer of the size it first says.</summary>
    public delegate CULong Fill(void* buffer, CULong length);

    public static string ReadUtf16(Fill fill)
    {
        int size = (int)fill(null, new CULong(0)).Value;
        if (size <= 2)
            return "";
        var buffer = new byte[size];
        fixed (byte* start = buffer)
            fill(start, new CULong((uint)size));
        return System.Text.Encoding.Unicode.GetString(buffer, 0, size - 2);
    }

    public static string ReadUtf8(Fill fill)
    {
        int size = (int)fill(null, new CULong(0)).Value;
        if (size <= 1)
            return "";
        var buffer = new byte[size];
        fixed (byte* start = buffer)
            fill(start, new CULong((uint)size));
        return System.Text.Encoding.UTF8.GetString(buffer, 0, size - 1);
    }

    // Callbacks

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    public static int ReadBlock(nint parameter, CULong position, byte* target, CULong size)
    {
        try
        {
            var source = (Format.IByteSource)GCHandle.FromIntPtr(parameter).Target!;
            Format.ByteSources.ReadExactly(source, (long)position.Value, new Span<byte>(target, checked((int)size.Value)));
            return 1;
        }
        catch (Exception)
        {
            return 0; // An exception must not go through PDFium.
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    public static int WriteBlock(FileWrite* self, byte* data, CULong size)
    {
        var target = (Writer)GCHandle.FromIntPtr(self->Parameter).Target!;
        try
        {
            target.Output.Write(new ReadOnlySpan<byte>(data, checked((int)size.Value)));
            return 1;
        }
        catch (Exception ex)
        {
            target.Problem = ex;
            return 0;
        }
    }

    public sealed class Writer(Stream output)
    {
        public Stream Output { get; } = output;
        public Exception? Problem { get; set; }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    public static int ShouldStop(Pause* self) => ((CancellationTokenSource)GCHandle.FromIntPtr(self->User).Target!).IsCancellationRequested || IsNeeded ? 1 : 0;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static void Invalidate(nint self, nint page, double a, double b, double c, double d) { }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static void SetCursor(nint self, int cursor) { }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int SetTimer(nint self, int milliseconds, nint callback) => 0;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static void KillTimer(nint self, int timer) { }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static SystemTime GetLocalTime(nint self) => default;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static void OnChange(nint self) { }
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static nint GetPage(nint self, nint document, int index) => 0;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static nint GetCurrentPage(nint self, nint document) => 0;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static int GetRotation(nint self, nint page) => 0;
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])] private static void ExecuteNamedAction(nint self, nint name) { }

    public static FormFillInfo QuietForm() => new()
    {
        Version = 1,
        Invalidate = &Invalidate,
        SetCursor = &SetCursor,
        SetTimer = &SetTimer,
        KillTimer = &KillTimer,
        GetLocalTime = &GetLocalTime,
        OnChange = &OnChange,
        GetPage = &GetPage,
        GetCurrentPage = &GetCurrentPage,
        GetRotation = &GetRotation,
        ExecuteNamedAction = &ExecuteNamedAction
    };

    // For exporting: how letters look, and what else is drawn.

    [LibraryImport(Library)] public static partial void FPDF_RenderPageBitmap(nint bitmap, nint page, int x, int y, int width, int height, int rotate, int flags);
    [LibraryImport(Library)] public static partial int FPDFText_GetMatrix(nint text, int index, Matrix* matrix);
    [LibraryImport(Library)] public static partial int FPDFText_GetCharOrigin(nint text, int index, double* x, double* y);
    [LibraryImport(Library)] public static partial int FPDFTextObj_GetTextRenderMode(nint piece);
    [LibraryImport(Library)] public static partial int FPDFPageObj_GetMatrix(nint item, Matrix* matrix);
    [LibraryImport(Library)] public static partial int FPDFPageObj_GetFillColor(nint item, uint* red, uint* green, uint* blue, uint* alpha);
    [LibraryImport(Library)] public static partial int FPDFPageObj_SetIsActive(nint item, int active);
    [LibraryImport(Library)] public static partial nint FPDFPageObj_GetClipPath(nint item);
    [LibraryImport(Library)] public static partial int FPDFClipPath_CountPaths(nint clip);
    [LibraryImport(Library)] public static partial int FPDFClipPath_CountPathSegments(nint clip, int path);
    [LibraryImport(Library)] public static partial nint FPDFClipPath_GetPathSegment(nint clip, int path, int index);
    [LibraryImport(Library)] public static partial int FPDFFormObj_CountObjects(nint form);
    [LibraryImport(Library)] public static partial nint FPDFFormObj_GetObject(nint form, CULong index);
    [LibraryImport(Library)] public static partial int FPDFPath_CountSegments(nint path);
    [LibraryImport(Library)] public static partial nint FPDFPath_GetPathSegment(nint path, int index);
    [LibraryImport(Library)] public static partial int FPDFPath_GetDrawMode(nint path, int* fill, int* stroke);
    [LibraryImport(Library)] public static partial int FPDFPathSegment_GetPoint(nint segment, float* x, float* y);
    [LibraryImport(Library)] public static partial int FPDFPathSegment_GetType(nint segment);
    [LibraryImport(Library)] public static partial int FPDFPathSegment_GetClose(nint segment);
}
