using System.Runtime.InteropServices;

// GDI+ flat API (in-box gdiplus.dll). Handles are plain nint; nothing here needs reflection.
static unsafe partial class Gp
{
    const string D = "gdiplus";
    [StructLayout(LayoutKind.Sequential)] public struct StartupInput { public uint Version; public nint Callback; public int NoBg, NoExt; }
    [StructLayout(LayoutKind.Sequential)] public struct RectF { public float X, Y, W, H; }
    public const int PARGB = 0xE200B, ARGB = 0x26200A;

    [LibraryImport(D)] public static partial int GdiplusStartup(nint* token, StartupInput* input, nint output);
    [LibraryImport(D)] public static partial int GdipCreateBitmapFromScan0(int w, int h, int stride, int fmt, byte* scan0, nint* bmp);
    [LibraryImport(D)] public static partial int GdipGetImageGraphicsContext(nint img, nint* g);
    [LibraryImport(D)] public static partial int GdipDisposeImage(nint img);
    [LibraryImport(D)] public static partial int GdipDeleteGraphics(nint g);
    [LibraryImport(D)] public static partial int GdipGraphicsClear(nint g, uint argb);
    [LibraryImport(D)] public static partial int GdipSetSmoothingMode(nint g, int m);
    [LibraryImport(D)] public static partial int GdipSetInterpolationMode(nint g, int m);
    [LibraryImport(D)] public static partial int GdipSetPixelOffsetMode(nint g, int m);
    [LibraryImport(D)] public static partial int GdipSetTextRenderingHint(nint g, int m);
    [LibraryImport(D)] public static partial int GdipCreateSolidFill(uint argb, nint* b);
    [LibraryImport(D)] public static partial int GdipDeleteBrush(nint b);
    [LibraryImport(D)] public static partial int GdipCreatePen1(uint argb, float w, int unit, nint* p);
    [LibraryImport(D)] public static partial int GdipDeletePen(nint p);
    [LibraryImport(D)] public static partial int GdipSetPenLineCap197819(nint pen, int start, int end, int dash);
    [LibraryImport(D)] public static partial int GdipFillRectangle(nint g, nint b, float x, float y, float w, float h);
    [LibraryImport(D)] public static partial int GdipFillEllipse(nint g, nint b, float x, float y, float w, float h);
    [LibraryImport(D)] public static partial int GdipFillPath(nint g, nint b, nint path);
    [LibraryImport(D)] public static partial int GdipDrawPath(nint g, nint pen, nint path);
    [LibraryImport(D)] public static partial int GdipDrawLine(nint g, nint pen, float x1, float y1, float x2, float y2);
    [LibraryImport(D)] public static partial int GdipDrawEllipse(nint g, nint pen, float x, float y, float w, float h);
    [LibraryImport(D)] public static partial int GdipCreatePath(int fill, nint* path);
    [LibraryImport(D)] public static partial int GdipDeletePath(nint path);
    [LibraryImport(D)] public static partial int GdipAddPathArc(nint path, float x, float y, float w, float h, float start, float sweep);
    [LibraryImport(D)] public static partial int GdipAddPathEllipse(nint path, float x, float y, float w, float h);
    [LibraryImport(D)] public static partial int GdipClosePathFigure(nint path);
    [LibraryImport(D)] public static partial int GdipTranslateWorldTransform(nint g, float dx, float dy, int order);
    [LibraryImport(D)] public static partial int GdipRotateWorldTransform(nint g, float angle, int order);
    [LibraryImport(D)] public static partial int GdipResetWorldTransform(nint g);
    [LibraryImport(D)] public static partial int GdipSetClipRect(nint g, float x, float y, float w, float h, int mode);
    [LibraryImport(D)] public static partial int GdipResetClip(nint g);
    [LibraryImport(D, StringMarshalling = StringMarshalling.Utf16)] public static partial int GdipCreateFontFamilyFromName(string name, nint coll, nint* fam);
    [LibraryImport(D)] public static partial int GdipDeleteFontFamily(nint fam);
    [LibraryImport(D)] public static partial int GdipCreateFont(nint fam, float em, int style, int unit, nint* font);
    [LibraryImport(D)] public static partial int GdipDeleteFont(nint font);
    [LibraryImport(D)] public static partial int GdipCreateStringFormat(int attrs, int lang, nint* sf);
    [LibraryImport(D)] public static partial int GdipDeleteStringFormat(nint sf);
    [LibraryImport(D)] public static partial int GdipSetStringFormatAlign(nint sf, int a);
    [LibraryImport(D)] public static partial int GdipSetStringFormatLineAlign(nint sf, int a);
    [LibraryImport(D, StringMarshalling = StringMarshalling.Utf16)] public static partial int GdipDrawString(nint g, string s, int len, nint font, RectF* layout, nint sf, nint brush);
    [LibraryImport(D)] public static partial int GdipCreatePathGradientFromPath(nint path, nint* brush);
    [LibraryImport(D)] public static partial int GdipSetPathGradientCenterColor(nint b, uint argb);
    [LibraryImport(D)] public static partial int GdipSetPathGradientSurroundColorsWithCount(nint b, uint* colors, int* count);
    [LibraryImport(D)] public static partial int GdipDrawImageRectRect(nint g, nint img, float dx, float dy, float dw, float dh, float sx, float sy, float sw, float sh, int unit, nint attrs, nint cb, nint cbData);
    [LibraryImport(D)] public static partial int GdipCreateImageAttributes(nint* a);
    [LibraryImport(D)] public static partial int GdipDisposeImageAttributes(nint a);
    [LibraryImport(D)] public static partial int GdipSetImageAttributesColorMatrix(nint a, int type, int enable, float* m, float* gray, int flags);

    public static void Startup() { nint t; var i = new StartupInput { Version = 1 }; GdiplusStartup(&t, &i, 0); }

    // A GDI+ bitmap + graphics over memory we own (premultiplied ARGB).
    public static void Surface(int w, int h, byte* mem, out nint bmp, out nint g)
    {
        nint b, gg; GdipCreateBitmapFromScan0(w, h, w * 4, PARGB, mem, &b); GdipGetImageGraphicsContext(b, &gg);
        GdipSetSmoothingMode(gg, 4); GdipSetTextRenderingHint(gg, 4); GdipSetPixelOffsetMode(gg, 4);
        bmp = b; g = gg;
    }

    public static void DrawBitmap(nint g, nint bmp, float x, float y, float w, float h, int srcW, int srcH, nint attrs = 0) =>
        GdipDrawImageRectRect(g, bmp, x, y, w, h, 0, 0, srcW, srcH, 2, attrs, 0, 0);

    static readonly Dictionary<uint, nint> brushes = new();
    public static nint Brush(uint argb) { if (!brushes.TryGetValue(argb, out var b)) { GdipCreateSolidFill(argb, &b); brushes[argb] = b; } return b; }
}
