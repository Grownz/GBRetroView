using System.Runtime.InteropServices;
using static Art;
using static Gp;

// Layered (per-pixel alpha) Win32 window: everything is composed into one 32-bit surface with GDI+ and pushed with UpdateLayeredWindow.
static unsafe class App
{
    const int WM_DESTROY = 2, WM_SIZE = 5, WM_SETCURSOR = 0x20, WM_NCHITTEST = 0x84, WM_TIMER = 0x113, WM_MOUSEMOVE = 0x200,
        WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_LBUTTONDBLCLK = 0x203, WM_RBUTTONUP = 0x205, WM_MOUSEWHEEL = 0x20A, WM_SIZING = 0x214;

    // window + canvas
    static nint hwnd, hdcMem, hbm, cBmp, cG, bodyBmp;
    static byte* bits; static int cw, ch, winX, winY, bodyW, bodyH;
    static float sc, alpha = 1; static bool bare; static int fadeDir; static int savedX, savedY;
    static float aspect = Lcd.W / Lcd.H; // width/height of the latest video or window frame

    // LCD frame (160 x gbH palette pixels) + grid overlay
    static uint* gbPix; static int gbH; static nint frameBmp, gridBmp; static uint* gridMem; static (int, int, int) gridKey; static bool hasFrame;

    // sources
    static VideoSource? vid; static IMFSample? pending; static double pendingT, t0;
    static Speaker? spk; static Loopback? loop; static nint capHwnd; static double lastCap;
    static nint capDc, capBmp; static byte* capBits; static int capW, capH;

    // mouse
    static POINT downPt, lastMouse, dragCur; static int dragWinX, dragWinY, lastY; static bool dragged, wheelDrag;

    static bool Active => vid != null || capHwnd != 0;

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--test")) return SelfTest.Run();
        N.CoInitializeEx(0, 2); // STA: file dialog
        N.SetProcessDpiAwarenessContext(-4);
        Startup();
        fixed (char* cls = "GbVideoWnd", title = "GBRetroView")
        {
            var wc = new WNDCLASSEXW { Size = (uint)sizeof(WNDCLASSEXW), Style = 8 /* CS_DBLCLKS */, Proc = (nint)(delegate* unmanaged<nint, uint, nuint, nint, nint>)&WndProc,
                Inst = N.GetModuleHandleW(null), Cursor = N.LoadCursorW(0, 32512), Name = cls };
            N.RegisterClassExW(&wc);
            hwnd = N.CreateWindowExW(0x80000 | 0x40000 /* LAYERED | APPWINDOW */, cls, title, 0x80000000 /* POPUP */, 0, 0, 1, 1, 0, 0, wc.Inst, 0);
        }
        RECT wa; N.SystemParametersInfoW(0x30, 0, &wa, 0);
        SetScale(MathF.Min(5f, (wa.B - wa.T) * .9f / BodyH));
        winX = wa.L + (wa.R - wa.L - cw) / 2; winY = wa.T + (wa.B - wa.T - ch) / 2;
        Render(); N.ShowWindow(hwnd, 5);
        N.SetTimer(hwnd, 1, 10, 0);
        if (args.Length > 1 && args[0] == "--window") // capture the first window whose title contains args[1]
        {
            wins.Clear(); N.EnumWindows(&EnumCb, 0);
            foreach (var (wh, title) in wins) if (title.Contains(args[1], StringComparison.OrdinalIgnoreCase)) { StartWindow(wh); break; }
        }
        else if (args.Length > 0 && File.Exists(args[0])) OpenVideo(args[0]);
        MSG m; while (N.GetMessageW(&m, 0, 0, 0) > 0) { N.TranslateMessage(&m); N.DispatchMessageW(&m); }
        return 0;
    }

    [UnmanagedCallersOnly]
    static nint WndProc(nint h, uint msg, nuint w, nint l)
    {
        try { return Handle(h, (int)msg, w, l); }
        catch (Exception) { return N.DefWindowProcW(h, msg, w, l); }
    }

    static nint Handle(nint h, int msg, nuint w, nint l)
    {
        switch (msg)
        {
            case WM_TIMER:
                if (w == 1) Tick(); else FadeStep();
                return 0;
            case WM_LBUTTONDOWN:
                downPt = lastMouse = Pt(l); dragged = false; wheelDrag = OnWheel(downPt); lastY = downPt.Y;
                fixed (POINT* p = &dragCur) N.GetCursorPos(p);
                dragWinX = winX; dragWinY = winY; N.SetCapture(h);
                return 0;
            case WM_MOUSEMOVE:
                lastMouse = Pt(l);
                if ((w & 1) != 0)
                {
                    if (wheelDrag) { SetVolume(GbAudio.Volume - (lastMouse.Y - lastY) / (25 * sc)); lastY = lastMouse.Y; dragged = true; }
                    else
                    {
                        POINT c; N.GetCursorPos(&c);
                        int dx = c.X - dragCur.X, dy = c.Y - dragCur.Y;
                        if (dx != 0 || dy != 0) { dragged = true; winX = dragWinX + dx; winY = dragWinY + dy; N.SetWindowPos(h, 0, winX, winY, 0, 0, 0x15 /* NOSIZE|NOZORDER|NOACTIVATE */); }
                    }
                }
                return 0;
            case WM_LBUTTONUP:
                N.ReleaseCapture();
                if (!dragged && !wheelDrag && OnSwitch(downPt)) N.DestroyWindow(h); // power off
                wheelDrag = false;
                return 0;
            case WM_LBUTTONDBLCLK: // the second press arrives as this message: reset the drag state it would have set
                ToggleBare(Pt(l)); dragged = true; wheelDrag = false;
                fixed (POINT* p = &dragCur) N.GetCursorPos(p);
                dragWinX = winX; dragWinY = winY;
                return 0;
            case WM_RBUTTONUP:
                ShowMenu();
                return 0;
            case WM_MOUSEWHEEL:
                {
                    int delta = (short)((long)w >> 16); POINT p = new() { X = (short)(l & 0xFFFF), Y = (short)((l >> 16) & 0xFFFF) }; N.ScreenToClient(h, &p);
                    if (fadeDir != 0) return 0;
                    if (OnWheel(p)) { SetVolume(GbAudio.Volume + Math.Sign(delta) * .05f); return 0; }
                    float f = delta > 0 ? 1.1f : 1 / 1.1f;
                    if (bare) FitWidth(Math.Clamp((int)(cw * f), 80, 4096)); else SetScale(Math.Clamp(sc * f, 2f, 8f));
                    return 0;
                }
            case WM_SETCURSOR:
                if ((l & 0xFFFF) == 1 /* HTCLIENT */)
                {
                    N.SetCursor(N.LoadCursorW(0, OnSwitch(lastMouse) ? 32649 : OnWheel(lastMouse) ? 32645 : 32512));
                    return 1;
                }
                break;
            case WM_NCHITTEST:
                if (bare)
                {
                    int x = (short)(l & 0xFFFF) - winX, y = (short)((l >> 16) & 0xFFFF) - winY, g = 8;
                    int cx = x < g ? 0 : x >= cw - g ? 2 : 1, cy = y < g ? 0 : y >= ch - g ? 2 : 1;
                    return HitMap[cy * 3 + cx];
                }
                break;
            case WM_SIZING: // video-only: keep the video's aspect ratio (borderless, so window rect = client rect)
                if (bare)
                {
                    var r = (RECT*)l; int edge = (int)w, rw = r->R - r->L, rh = r->B - r->T;
                    if (edge is 3 or 6) r->R = r->L + (int)(rh * aspect);
                    else { int nh = Math.Max(1, (int)(rw / aspect)); if (edge is 3 or 4 or 5) r->T = r->B - nh; else r->B = r->T + nh; }
                    return 1;
                }
                break;
            case WM_SIZE:
                if (bare && w != 1)
                {
                    RECT r; N.GetWindowRect(h, &r); winX = r.L; winY = r.T;
                    int nw = r.R - r.L, nh = r.B - r.T;
                    if (nw > 0 && nh > 0 && (nw != cw || nh != ch)) { Canvas(nw, nh); Render(); }
                }
                return 0;
            case WM_DESTROY:
                StopSources(); N.PostQuitMessage(0);
                return 0;
        }
        return N.DefWindowProcW(h, (uint)msg, w, l);
    }

    static readonly int[] HitMap = { 13, 12, 14, 10, 1, 11, 16, 15, 17 }; // TOPLEFT.. BOTTOMRIGHT, CLIENT in the middle

    static POINT Pt(nint l) => new() { X = (short)(l & 0xFFFF), Y = (short)((l >> 16) & 0xFFFF) };

    static bool OnWheel(POINT p) => !bare && fadeDir == 0 && p.X >= BodyW * sc - 3 && MathF.Abs(p.Y - WheelY * sc) <= 5.5f * sc;
    static bool OnSwitch(POINT p) => !bare && fadeDir == 0 && p.X >= Switch.X * sc && p.X <= (Switch.X + Switch.W) * sc && p.Y >= Switch.Y * sc && p.Y <= (Switch.Y + Switch.H + 2) * sc;
    static bool OnLcd(POINT p) => !bare && p.X >= Lcd.X * sc && p.X <= (Lcd.X + Lcd.W) * sc && p.Y >= Lcd.Y * sc && p.Y <= (Lcd.Y + Lcd.H) * sc;

    static void SetVolume(float v) { GbAudio.Volume = Math.Clamp(v, 0f, 1f); Render(); }

    // ---- canvas & drawing -------------------------------------------------------------------------------------------

    static void Canvas(int w, int h)
    {
        if (w == cw && h == ch && bits != null) return;
        if (cG != 0) { GdipDeleteGraphics(cG); GdipDisposeImage(cBmp); }
        if (hdcMem == 0) hdcMem = N.CreateCompatibleDC(0);
        nint old = hbm;
        var bi = new BITMAPINFOHEADER { Size = (uint)sizeof(BITMAPINFOHEADER), Width = w, Height = -h, Planes = 1, BitCount = 32 };
        byte* b; hbm = N.CreateDIBSection(hdcMem, &bi, 0, &b, 0, 0); bits = b; N.SelectObject(hdcMem, hbm);
        if (old != 0) N.DeleteObject(old); // only deletable once it is no longer selected
        Surface(w, h, bits, out cBmp, out cG); cw = w; ch = h;
    }

    static void SetScale(float s)
    {
        sc = s; bodyW = (int)((BodyW + WheelOut) * s); bodyH = (int)(BodyH * s);
        if (bodyBmp != 0) GdipDisposeImage(bodyBmp);
        nint bmp, g; GdipCreateBitmapFromScan0(bodyW, bodyH, 0, PARGB, null, &bmp); GdipGetImageGraphicsContext(bmp, &g);
        GdipSetSmoothingMode(g, 4); GdipSetTextRenderingHint(g, 4);
        DrawBody(g, s); GdipDeleteGraphics(g); bodyBmp = bmp;
        Canvas(bodyW, bodyH); Render();
    }

    static void FitWidth(int w) { Canvas(w, Math.Max(1, (int)(w / aspect))); Render(); }

    static void Render()
    {
        if (hwnd == 0 || cG == 0) return;
        GdipGraphicsClear(cG, 0);
        GdipSetInterpolationMode(cG, 5);
        float lx, ly, lw, lh;
        if (bare) { lx = ly = 0; lw = cw; lh = ch; }
        else
        {
            DrawBitmap(cG, bodyBmp, 0, 0, bodyW, bodyH, bodyW, bodyH);
            if (Active) Glow();
            DrawWheel();
            if (alpha < 1) ScaleAlpha(alpha);
            lx = Lcd.X * sc; ly = Lcd.Y * sc; lw = Lcd.W * sc; lh = Lcd.H * sc;
        }
        GdipFillRectangle(cG, Brush(LcdOff), lx, ly, lw, lh);
        if (hasFrame)
        {
            DrawBitmap(cG, frameBmp, lx, ly, lw, lh, 160, gbH);
            int gw = Math.Max(1, (int)MathF.Round(lw)), gh = Math.Max(1, (int)MathF.Round(lh));
            if (gridKey != (gw, gh, gbH)) MakeGrid(gw, gh);
            DrawBitmap(cG, gridBmp, lx, ly, gw, gh, gw, gh);
        }
        Present();
    }

    static void MakeGrid(int w, int h)
    {
        if (gridBmp != 0) GdipDisposeImage(gridBmp);
        var px = GbFilter.Grid(w, h, 160, gbH);
        if (gridMem != null) NativeMemory.Free(gridMem);
        gridMem = (uint*)NativeMemory.Alloc((nuint)(px.Length * 4));
        for (int i = 0; i < px.Length; i++) gridMem[i] = px[i];
        nint b; GdipCreateBitmapFromScan0(w, h, w * 4, PARGB, (byte*)gridMem, &b); gridBmp = b; gridKey = (w, h, gbH);
    }

    static void Present()
    {
        POINT dst = new() { X = winX, Y = winY }, src = default; SIZE size = new() { W = cw, H = ch };
        BLENDFUNCTION bf = new() { Op = 0, Alpha = 255, Format = 1 /* AC_SRC_ALPHA */ };
        N.UpdateLayeredWindow(hwnd, 0, &dst, &size, hdcMem, &src, 0, &bf, 2 /* ULW_ALPHA */);
    }

    static void ScaleAlpha(float a)
    {
        uint k = (uint)(a * 256); uint* p = (uint*)bits;
        for (int i = 0, n = cw * ch; i < n; i++)
        {
            uint v = p[i];
            p[i] = ((((v >> 24) * k) >> 8) << 24) | (((((v >> 16) & 255) * k) >> 8) << 16) | (((((v >> 8) & 255) * k) >> 8) << 8) | (((v & 255) * k) >> 8);
        }
    }

    static void Glow() // power LED: red halo + bright core
    {
        float cx = LedX * sc, cy = LedY * sc, R = 4.5f * sc; nint path, br;
        GdipCreatePath(0, &path); GdipAddPathEllipse(path, cx - R, cy - R, 2 * R, 2 * R);
        GdipCreatePathGradientFromPath(path, &br); GdipSetPathGradientCenterColor(br, 0x96FF2828);
        uint edge = 0x00FF2828; int one = 1; GdipSetPathGradientSurroundColorsWithCount(br, &edge, &one);
        GdipFillPath(cG, br, path); GdipDeleteBrush(br); GdipDeletePath(path);
        GdipFillEllipse(cG, Brush(0xFFFF3A3A), cx - 1.13f * sc, cy - 1.13f * sc, 2.26f * sc, 2.26f * sc);
    }

    static void DrawWheel()
    {
        float x = (BodyW + WheelOut - WheelD) * sc, y = (WheelY - WheelD / 2) * sc, d = WheelD * sc, cx = x + d / 2, cy = y + d / 2, R = d / 2;
        GdipSetClipRect(cG, BodyW * sc, 0, (WheelOut + 1) * sc, BodyH * sc, 0);
        GdipFillEllipse(cG, Brush(0xFF3B3B42), x, y, d, d);
        nint rib, edge; GdipCreatePen1(0xFF6A6B76, .35f * sc, 2, &rib); GdipCreatePen1(0xFF202025, .3f * sc, 2, &edge);
        for (int k = 0; k < 48; k++) // ridges turn with the volume setting
        {
            float a = (k * 7.5f + GbAudio.Volume * 270f) * MathF.PI / 180;
            GdipDrawLine(cG, rib, cx + MathF.Cos(a) * (R - 1.6f * sc), cy + MathF.Sin(a) * (R - 1.6f * sc), cx + MathF.Cos(a) * R, cy + MathF.Sin(a) * R);
        }
        GdipDrawEllipse(cG, edge, x, y, d, d); GdipDeletePen(rib); GdipDeletePen(edge); GdipResetClip(cG);
    }

    // ---- double-click: fade the case out, leave only the video frame ----------------------------------------------------

    static void ToggleBare(POINT p)
    {
        if (fadeDir != 0) return;
        if (bare)
        {
            bare = false; winX = savedX; winY = savedY; alpha = 0; fadeDir = 1; SetScale(sc); // back to the remembered case size and position
        }
        else if (OnLcd(p)) { savedX = winX; savedY = winY; alpha = 1; fadeDir = -1; }
        else return;
        N.SetTimer(hwnd, 2, 25, 0); FadeStep();
    }

    static void FadeStep()
    {
        alpha = Math.Clamp(alpha + fadeDir / 10f, 0, 1);
        if (alpha > 0 && alpha < 1) { Render(); return; }
        N.KillTimer(hwnd, 2);
        if (fadeDir < 0) // case gone: shrink the window to the display
        {
            winX += (int)MathF.Round(Lcd.X * sc); winY += (int)MathF.Round(Lcd.Y * sc);
            bare = true; fadeDir = 0; FitWidth((int)MathF.Round(Lcd.W * sc));
        }
        else { fadeDir = 0; Render(); }
    }

    // ---- menu -------------------------------------------------------------------------------------------------------------

    static readonly List<(nint, string)> wins = new();

    [UnmanagedCallersOnly]
    static int EnumCb(nint h, nint p)
    {
        try
        {
            int cloaked; char* t = stackalloc char[256]; uint pid; N.GetWindowThreadProcessId(h, &pid);
            if (N.IsWindowVisible(h) != 0 && N.GetWindow(h, 4) == 0 && (N.GetWindowLongPtrW(h, -20) & 0x80) == 0 && pid != N.GetCurrentProcessId()
                && N.DwmGetWindowAttribute(h, 14, &cloaked, 4) == 0 && cloaked == 0 && N.GetWindowTextW(h, t, 256) > 0)
                wins.Add((h, new string(t)));
        }
        catch (Exception) { }
        return 1;
    }

    static void ShowMenu()
    {
        wins.Clear(); N.EnumWindows(&EnumCb, 0);
        nint root = N.CreatePopupMenu(), sub = N.CreatePopupMenu();
        for (int i = 0; i < wins.Count && i < 60; i++) N.AppendMenuW(sub, 0, (nuint)(100 + i), wins[i].Item2.Replace("&", "&&"));
        N.AppendMenuW(root, 0, 1, "Open video…"); N.AppendMenuW(root, 0x10, (nuint)sub, "Capture window"); N.AppendMenuW(root, 0, 2, "Quit");
        POINT c; N.GetCursorPos(&c); N.SetForegroundWindow(hwnd);
        int cmd = N.TrackPopupMenu(root, 0x100 | 0x2 /* RETURNCMD | RIGHTBUTTON */, c.X, c.Y, 0, hwnd, 0);
        N.DestroyMenu(root);
        if (cmd == 1) { var f = PickFile(); if (f != null) OpenVideo(f); }
        else if (cmd == 2) N.DestroyWindow(hwnd);
        else if (cmd >= 100 && cmd - 100 < wins.Count) StartWindow(wins[cmd - 100].Item1);
    }

    static string? PickFile()
    {
        char* file = stackalloc char[1024]; file[0] = '\0';
        fixed (char* flt = "Video\0*.mp4;*.avi;*.mkv;*.mov;*.wmv;*.webm;*.m4v\0All\0*.*\0")
        {
            var o = new OPENFILENAMEW { Size = (uint)sizeof(OPENFILENAMEW), Owner = hwnd, Filter = flt, File = file, MaxFile = 1024, Flags = 0x1000 | 0x800 /* FILEMUSTEXIST | PATHMUSTEXIST */ };
            return N.GetOpenFileNameW(&o) != 0 ? new string(file) : null;
        }
    }

    // ---- sources ----------------------------------------------------------------------------------------------------------

    static void StopSources()
    {
        spk?.Stop(); loop?.Stop(); spk = null; loop = null; vid = null; MF.Free(pending); pending = null; capHwnd = 0;
    }

    static void OpenVideo(string path)
    {
        var v = VideoSource.Open(path);
        if (v == null) { N.MessageBoxW(hwnd, "Cannot open this video (Windows needs a decoder for it).", "GBRetroView", 0x10); return; }
        StopSources(); vid = v;
        var a = FileAudio.Open(path);
        if (a != null) { spk = new Speaker(a); if (!spk.Start()) { spk.Stop(); spk = null; } }
        t0 = N.Now(); Render();
    }

    static void StartWindow(nint h)
    {
        StopSources(); capHwnd = h; lastCap = 0;
        uint pid; N.GetWindowThreadProcessId(h, &pid);
        loop = Loopback.Start(pid);
        if (loop != null) { spk = new Speaker(loop, 1024); if (!spk.Start()) { spk.Stop(); spk = null; } } // small blocks: live audio must stay in step with the picture
        Render();
    }

    static void Loop() { vid!.Rewind(); MF.Free(pending); pending = null; if (spk != null) spk.Restart(); else t0 = N.Now(); }

    static void Tick()
    {
        if (vid != null) TickVideo(); else if (capHwnd != 0) TickWindow();
    }

    // The audio clock drives the picture: wait when ahead, skip frames when behind. No audio track = own clock.
    static void TickVideo()
    {
        double clock = spk != null ? spk.Seconds : N.Now() - t0;
        if (spk != null && spk.Ended) { Loop(); return; }
        IMFSample? show = null;
        for (int i = 0; i < 8; i++)
        {
            if (pending == null)
            {
                if (!vid!.Next(out pending, out pendingT)) { if (show == null) Loop(); break; }
            }
            if (pendingT > clock + .005) break;
            MF.Free(show); show = pending; pending = null;
        }
        if (show == null) return;
        UpdateAspect(vid!.W, vid.H);
        EnsureFrame(bare ? Math.Max(1, (int)MathF.Round(160 / aspect)) : 144);
        vid.ToRetro(show, gbPix, gbH); MF.Free(show); hasFrame = true; Render();
    }

    static void TickWindow()
    {
        double now = N.Now(); if (now - lastCap < .035) return; lastCap = now;
        RECT r; if (N.IsWindow(capHwnd) == 0 || N.GetWindowRect(capHwnd, &r) == 0) { StopSources(); Render(); return; } // closed
        int w = r.R - r.L, h = r.B - r.T;
        if (N.IsIconic(capHwnd) != 0 || w <= 0 || h <= 0) return; // minimized: keep the last frame
        if (w != capW || h != capH)
        {
            nint oldCap = capBmp;
            if (capDc == 0) capDc = N.CreateCompatibleDC(0);
            var bi = new BITMAPINFOHEADER { Size = (uint)sizeof(BITMAPINFOHEADER), Width = w, Height = -h, Planes = 1, BitCount = 32 };
            byte* b; capBmp = N.CreateDIBSection(capDc, &bi, 0, &b, 0, 0); capBits = b; N.SelectObject(capDc, capBmp); capW = w; capH = h;
            if (oldCap != 0) N.DeleteObject(oldCap);
        }
        if (N.PrintWindow(capHwnd, capDc, 2) == 0) return; // 2 = PW_RENDERFULLCONTENT
        UpdateAspect(w, h);
        EnsureFrame(bare ? Math.Max(1, (int)MathF.Round(160 / aspect)) : 144);
        GbFilter.Convert(capBits, w, h, w * 4, false, gbPix, gbH); hasFrame = true; Render();
    }

    static void UpdateAspect(int w, int h)
    {
        float a = (float)w / h;
        if (MathF.Abs(a - aspect) > .01f) { aspect = a; if (bare && fadeDir == 0) FitWidth(cw); }
    }

    static void EnsureFrame(int h)
    {
        if (h == gbH && gbPix != null) return;
        if (frameBmp != 0) GdipDisposeImage(frameBmp);
        if (gbPix != null) NativeMemory.Free(gbPix);
        gbH = h; gbPix = (uint*)NativeMemory.AllocZeroed((nuint)(160 * h * 4));
        nint b; GdipCreateBitmapFromScan0(160, h, 640, ARGB, (byte*)gbPix, &b); frameBmp = b;
    }
}
