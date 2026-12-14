using System.Runtime.InteropServices;

// Raw Win32 declarations (source-generated P/Invokes: Native AOT friendly).
[StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
[StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
[StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
[StructLayout(LayoutKind.Sequential)] struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }
[StructLayout(LayoutKind.Sequential)] struct MSG { public nint Hwnd; public uint Message; public nuint W; public nint L; public uint Time; public POINT Pt; public uint Priv; }
[StructLayout(LayoutKind.Sequential)] unsafe struct WNDCLASSEXW { public uint Size, Style; public nint Proc; public int ClsExtra, WndExtra; public nint Inst, Icon, Cursor, Bg; public char* Menu; public char* Name; public nint IconSm; }
[StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public uint Size; public int Width, Height; public ushort Planes, BitCount; public uint Compression, SizeImage; public int XPels, YPels; public uint ClrUsed, ClrImportant; }
[StructLayout(LayoutKind.Sequential)] unsafe struct OPENFILENAMEW
{
    public uint Size; public nint Owner, Inst; public char* Filter, CustFilter; public uint MaxCustFilter, FilterIndex;
    public char* File; public uint MaxFile; public char* FileTitle; public uint MaxFileTitle; public char* InitialDir, Title;
    public uint Flags; public ushort FileOffset, FileExt; public char* DefExt; public nint CustData, Hook; public char* Template; public nint Reserved; public uint Res2, FlagsEx;
}
[StructLayout(LayoutKind.Sequential)] struct WAVEFORMATEX { public ushort Tag, Channels; public uint Rate, AvgBytes; public ushort Align, Bits, Size; }
[StructLayout(LayoutKind.Sequential)] unsafe struct WAVEHDR { public byte* Data; public uint Len, Recorded; public nuint User; public uint Flags, Loops; public nint Next; public nuint Reserved; }
[StructLayout(LayoutKind.Sequential)] struct MMTIME { public uint Type, Sample, Pad; }
// 24-byte PROPVARIANT: Vt + union (VT_I8 uses L0; VT_BLOB uses L0 = size, L1 = pointer).
[StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Vt, R1, R2, R3; public long L0, L1; }

static unsafe partial class N
{

    // user32
    [LibraryImport("user32")] public static partial ushort RegisterClassExW(WNDCLASSEXW* c);
    [LibraryImport("user32")] public static partial nint CreateWindowExW(uint ex, char* cls, char* title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);
    [LibraryImport("user32")] public static partial nint DefWindowProcW(nint h, uint m, nuint w, nint l);
    [LibraryImport("user32")] public static partial int ShowWindow(nint h, int cmd);
    [LibraryImport("user32")] public static partial int DestroyWindow(nint h);
    [LibraryImport("user32")] public static partial int UpdateLayeredWindow(nint h, nint hdcDst, POINT* dst, SIZE* size, nint hdcSrc, POINT* src, uint key, BLENDFUNCTION* blend, uint flags);
    [LibraryImport("user32")] public static partial int GetMessageW(MSG* m, nint h, uint min, uint max);
    [LibraryImport("user32")] public static partial int TranslateMessage(MSG* m);
    [LibraryImport("user32")] public static partial nint DispatchMessageW(MSG* m);
    [LibraryImport("user32")] public static partial void PostQuitMessage(int code);
    [LibraryImport("user32")] public static partial nuint SetTimer(nint h, nuint id, uint ms, nint proc);
    [LibraryImport("user32")] public static partial int KillTimer(nint h, nuint id);
    [LibraryImport("user32")] public static partial nint SetCapture(nint h);
    [LibraryImport("user32")] public static partial int ReleaseCapture();
    [LibraryImport("user32")] public static partial int GetCursorPos(POINT* p);
    [LibraryImport("user32")] public static partial int ScreenToClient(nint h, POINT* p);
    [LibraryImport("user32")] public static partial int GetWindowRect(nint h, RECT* r);
    [LibraryImport("user32")] public static partial int SetWindowPos(nint h, nint after, int x, int y, int w, int hh, uint flags);
    [LibraryImport("user32")] public static partial nint GetDC(nint h);
    [LibraryImport("user32")] public static partial int ReleaseDC(nint h, nint dc);
    [LibraryImport("user32")] public static partial nint LoadCursorW(nint inst, nint id);
    [LibraryImport("user32")] public static partial nint SetCursor(nint c);
    [LibraryImport("user32")] public static partial nint CreatePopupMenu();
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial int AppendMenuW(nint m, uint flags, nuint id, string text);
    [LibraryImport("user32")] public static partial int TrackPopupMenu(nint m, uint flags, int x, int y, int res, nint h, nint rect);
    [LibraryImport("user32")] public static partial int DestroyMenu(nint m);
    [LibraryImport("user32")] public static partial int EnumWindows(delegate* unmanaged<nint, nint, int> proc, nint param);
    [LibraryImport("user32")] public static partial int IsWindowVisible(nint h);
    [LibraryImport("user32")] public static partial int IsWindow(nint h);
    [LibraryImport("user32")] public static partial int IsIconic(nint h);
    [LibraryImport("user32")] public static partial nint GetWindow(nint h, uint cmd);
    [LibraryImport("user32")] public static partial nint GetWindowLongPtrW(nint h, int idx);
    [LibraryImport("user32")] public static partial int GetWindowTextW(nint h, char* buf, int max);
    [LibraryImport("user32")] public static partial uint GetWindowThreadProcessId(nint h, uint* pid);
    [LibraryImport("user32")] public static partial int PrintWindow(nint h, nint dc, uint flags);
    [LibraryImport("user32")] public static partial int SystemParametersInfoW(uint action, uint p1, RECT* p2, uint ini);
    [LibraryImport("user32")] public static partial int SetForegroundWindow(nint h);
    [LibraryImport("user32")] public static partial nint PostMessageW(nint h, uint m, nuint w, nint l);
    [LibraryImport("user32", StringMarshalling = StringMarshalling.Utf16)] public static partial int MessageBoxW(nint h, string text, string cap, uint type);
    [LibraryImport("user32")] public static partial int SetProcessDpiAwarenessContext(nint ctx);

    // gdi32
    [LibraryImport("gdi32")] public static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32")] public static partial nint CreateDIBSection(nint dc, BITMAPINFOHEADER* bi, uint usage, byte** bits, nint section, uint offset);
    [LibraryImport("gdi32")] public static partial nint SelectObject(nint dc, nint obj);
    [LibraryImport("gdi32")] public static partial int DeleteObject(nint obj);
    [LibraryImport("gdi32")] public static partial int DeleteDC(nint dc);

    // kernel32 / ole32 / dwm / comdlg
    [LibraryImport("kernel32")] public static partial nint GetModuleHandleW(char* name);
    [LibraryImport("kernel32")] public static partial uint GetCurrentProcessId();
    [LibraryImport("kernel32")] public static partial int QueryPerformanceCounter(long* v);
    [LibraryImport("kernel32")] public static partial int QueryPerformanceFrequency(long* v);
    [LibraryImport("kernel32")] public static partial int AttachConsole(int pid);
    [LibraryImport("ole32")] public static partial int CoInitializeEx(nint reserved, uint model);
    [LibraryImport("dwmapi")] public static partial int DwmGetWindowAttribute(nint h, uint attr, int* val, uint size);
    [LibraryImport("comdlg32")] public static partial int GetOpenFileNameW(OPENFILENAMEW* o);

    // winmm
    [LibraryImport("winmm")] public static partial uint waveOutOpen(nint* h, uint dev, WAVEFORMATEX* fmt, nint cb, nint inst, uint flags);
    [LibraryImport("winmm")] public static partial uint waveOutPrepareHeader(nint h, WAVEHDR* hdr, uint size);
    [LibraryImport("winmm")] public static partial uint waveOutUnprepareHeader(nint h, WAVEHDR* hdr, uint size);
    [LibraryImport("winmm")] public static partial uint waveOutWrite(nint h, WAVEHDR* hdr, uint size);
    [LibraryImport("winmm")] public static partial uint waveOutReset(nint h);
    [LibraryImport("winmm")] public static partial uint waveOutClose(nint h);
    [LibraryImport("winmm")] public static partial uint waveOutGetPosition(nint h, MMTIME* t, uint size);

    public static long Qpc() { long v; QueryPerformanceCounter(&v); return v; }
    public static readonly double QpcFreq = Freq();
    static double Freq() { long f; QueryPerformanceFrequency(&f); return f; }
    public static double Now() => Qpc() / QpcFreq;
}
