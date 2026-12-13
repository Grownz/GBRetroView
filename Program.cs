using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using NAudio.Wave;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Contains("--test")) { SelfTest(); return; }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm(args.FirstOrDefault()));
    }

    static void SelfTest()
    {
        for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++)
        {
            if (Retro.Shade(0f, x, y) != 0 || Retro.Shade(1f, x, y) != 3) throw new Exception("shade");
        }
        using var src = new Bitmap(320, 200);
        using var o = Retro.Filter(src);
        if (o.Width != 160 || o.Height != 144) throw new Exception("size");
        using var wide = Retro.Filter(src, 90);
        if (wide.Height != 90) throw new Exception("video-only height");
        var tone = new NAudio.Wave.SampleProviders.SignalGenerator(44100, 1) { Frequency = 440, Gain = .5 };
        var gb = new GbAudio(tone); var buf = new float[44100]; gb.Read(buf, 0, buf.Length);
        float peak = buf.Max(MathF.Abs);
        if (float.IsNaN(peak) || peak < .1f || peak > 1.2f) throw new Exception("audio peak " + peak);
        Console.WriteLine("ok");
    }
}

static class Retro
{
    // Classic retro pea-green shades, dark to light.
    static readonly int[] Pal = { 0x0f380f, 0x306230, 0x8bac0f, 0x9bbc0f };
    static readonly int[,] Bayer = { { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 } };

    public static int Shade(float luma, int x, int y) =>
        Math.Clamp((int)MathF.Round(luma * 3 + (Bayer[y & 3, x & 3] + .5f) / 16 - .5f), 0, 3);

    // Fit src into 160xh (black bars), then 4-shade ordered dither.
    public static Bitmap Filter(Bitmap src, int h = 144)
    {
        var o = new Bitmap(160, h, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(o))
        {
            g.Clear(Color.Black);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float s = Math.Min(160f / src.Width, h / (float)src.Height);
            float w = src.Width * s, sh = src.Height * s;
            g.DrawImage(src, (160 - w) / 2, (h - sh) / 2, w, sh);
        }
        var d = o.LockBits(new Rectangle(0, 0, 160, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var px = new int[160 * h];
        Marshal.Copy(d.Scan0, px, 0, px.Length);
        for (int i = 0; i < px.Length; i++)
        {
            int c = px[i];
            float l = (.299f * ((c >> 16) & 255) + .587f * ((c >> 8) & 255) + .114f * (c & 255)) / 255f;
            px[i] = unchecked((int)0xFF000000) | Pal[Shade(l, i % 160, i / 160)];
        }
        Marshal.Copy(px, 0, d.Scan0, px.Length);
        o.UnlockBits(d);
        return o;
    }
}

class MainForm : Form
{
    // retro handheld front, all in mm. Body 90x148, lens 75.0x57.2 r2.55, LCD window 47.6x43.8 are measured
    // (flatbed scan, +-0.5 mm); everything else (offsets, buttons, speaker, colors) is eyeballed from photos.
    const float BodyW = 90, BodyH = 148;
    static readonly RectangleF Lens = new(7.5f, 8f, 75f, 57.2f);
    static readonly RectangleF Lcd = new(Lens.X + 15f, Lens.Y + 6f, 47.6f, 43.8f);
    static readonly Dictionary<Color, SolidBrush> Brushes = new();
    static SolidBrush Br(Color c) { if (!Brushes.TryGetValue(c, out var b)) Brushes[c] = b = new SolidBrush(c); return b; }
    // LED: 2.26 mm, 8.3 mm left of / 14.7 mm below the LCD corner (measured). Power slider: on the real retro it sits in the top
    // edge, left of center; its size and exact spot here are eyeballed.
    static readonly float LedX = Lcd.X - 8.3f - 1.13f, LedY = Lcd.Y + 14.7f + 1.13f;
    static readonly RectangleF Switch = new(65f, 0.6f, 11f, 2.8f);
    // Volume wheel on the right edge (contrast is on the left). 15.6 mm dia. comes from replacement-part listings; how far it
    // sticks out and where along the edge are eyeballed.
    const float WheelD = 15.6f, WheelOut = 1.6f, WheelY = 42f;
    static readonly Color LcdOff = Color.FromArgb(0x8d, 0x9b, 0x6e);
    static readonly Color Case = Color.FromArgb(0xc6, 0xc3, 0xbb), Bezel = Color.FromArgb(0x55, 0x56, 0x5f),
        Navy = Color.FromArgb(0x2b, 0x2e, 0x7a), Magenta = Color.FromArgb(0x9c, 0x1f, 0x56),
        Dark = Color.FromArgb(0x2e, 0x2e, 0x34), Groove = Color.FromArgb(0x9a, 0x97, 0x90);

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);

    readonly System.Windows.Forms.Timer timer = new() { Interval = 40 };
    readonly ContextMenuStrip menu = new();
    readonly ToolStripMenuItem winMenu = new("Capture window");
    OpenCvSharp.VideoCapture? cap;
    IntPtr hwnd;
    Bitmap? frame, body, fadeBmp;
    float sc, alpha = 1;  // alpha: how much of the case is visible during the dissolve
    const double GbAudioBytesPerSec = 44100 * 4; // GbAudio output: mono float
    float aspect = Lcd.Width / Lcd.Height; // width/height of the latest video or window frame
    bool bare;           // true = only the video frame is left
    int fadeDir;         // -1 case dissolving out, +1 dissolving back in, 0 idle
    Point savedLoc;
    bool ledOn, dragged;
    WaveOutEvent? wout;
    WindowAudio? winAudio;
    MediaFoundationReader? reader;
    string? videoPath;
    double fps = 25;
    Bitmap? gridBmp;
    (int, int, int, int) gridKey;

    // LCD pixel grid: dark lines between the fw x fh frame pixels, anti-aliased by coverage so it stays even at ~1.5 px per cell.
    static Bitmap MakeGrid(int w, int h, int fw, int fh)
    {
        static float[] Cover(int n, int cells)
        {
            float cell = (float)n / cells, half = cell * .09f;
            var a = new float[n];
            for (int i = 0; i < n; i++)
            {
                float mid = i + .5f; int k = (int)Math.Round(mid / cell);
                a[i] = k < 1 || k >= cells ? 0 : Math.Clamp(half + .5f - Math.Abs(mid - k * cell), 0, 1);
            }
            return a;
        }
        float[] cx = Cover(w, fw), cy = Cover(h, fh);
        var px = new int[w * h];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            px[y * w + x] = ((int)(90 * (cx[x] + cy[y] - cx[x] * cy[y])) << 24) | 0x0f380f;
        var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(px, 0, d.Scan0, px.Length);
        b.UnlockBits(d);
        return b;
    }
    readonly System.Windows.Forms.Timer fade = new() { Interval = 25 };
    static readonly Color Key = Color.FromArgb(1, 254, 1); // transparent while dissolving

    RectangleF LcdPx => bare ? (RectangleF)ClientRectangle : new RectangleF(Lcd.X * sc, Lcd.Y * sc, Lcd.Width * sc, Lcd.Height * sc);

    public MainForm(string? file)
    {
        Text = "GBRetroView"; FormBorderStyle = FormBorderStyle.None; DoubleBuffered = true;
        StartPosition = FormStartPosition.CenterScreen;
        SetScale(Math.Min(5f, Screen.PrimaryScreen!.WorkingArea.Height * .9f / BodyH));

        menu.Items.Add("Open video…", null, (_, _) =>
        {
            using var dlg = new OpenFileDialog { Filter = "Video|*.mp4;*.avi;*.mkv;*.mov;*.wmv;*.webm|All|*.*" };
            if (dlg.ShowDialog() == DialogResult.OK) OpenVideo(dlg.FileName);
        });
        menu.Items.Add(winMenu);
        menu.Items.Add("Quit", null, (_, _) => Close());
        ContextMenuStrip = menu;
        winMenu.DropDownOpening += (_, _) =>
        {
            winMenu.DropDownItems.Clear();
            foreach (var p in Process.GetProcesses())
            {
                var h = p.MainWindowHandle; var t = p.MainWindowTitle; int pid = p.Id;
                if (h != 0 && t != "" && pid != Environment.ProcessId)
                    winMenu.DropDownItems.Add(t, null, (_, _) => { Stop(); hwnd = h; timer.Interval = 40; StartWindowAudio(pid); });
                p.Dispose();
            }
        };

        if (file != null) OpenVideo(file);
        fade.Tick += (_, _) => FadeStep();
        timer.Tick += (_, _) => Tick();
        timer.Start();
        FormClosed += (_, _) => Stop();
    }

    // Drag anywhere to move, wheel to resize, double-click the display to toggle video-only.
    Point dragFrom;
    bool wheelDrag;
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { dragFrom = e.Location; dragged = false; wheelDrag = OnWheel(e.Location); } }
    protected override void OnMouseUp(MouseEventArgs e) { wheelDrag = false; }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && wheelDrag) // dragging the wheel up/down: 25 mm of travel = full range
        {
            SetVolume(GbAudio.Volume - (e.Y - dragFrom.Y) / (25 * sc)); dragFrom = e.Location; dragged = true;
        }
        else if (e.Button == MouseButtons.Left)
        {
            var d = new Size(e.Location.X - dragFrom.X, e.Location.Y - dragFrom.Y);
            if (d != Size.Empty) { dragged = true; Location += d; }
        }
        Cursor = OnSwitch(e.Location) ? Cursors.Hand : OnWheel(e.Location) ? Cursors.SizeNS : Cursors.Default;
    }

    bool OnSwitch(Point p) => !bare && fadeDir == 0 && new RectangleF(Switch.X * sc, Switch.Y * sc, Switch.Width * sc, Switch.Height * sc + 2 * sc).Contains(p);

    protected override void OnMouseClick(MouseEventArgs e) { if (e.Button == MouseButtons.Left && !dragged && OnSwitch(e.Location)) Close(); } // power off

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (fadeDir != 0) return;
        if (OnWheel(e.Location)) { SetVolume(GbAudio.Volume + Math.Sign(e.Delta) * .05f); return; }
        float f = e.Delta > 0 ? 1.1f : 1 / 1.1f;
        if (bare) FitWidth(Math.Max(80, (int)(Width * f)));
        else SetScale(Math.Clamp(sc * f, 2f, 8f));
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (fadeDir != 0) return;
        if (bare)
        {
            bare = false; SetScale(sc); Location = savedLoc; // back to the remembered case size and position
            StartFade(+1, 0);
        }
        else if (LcdPx.Contains(e.Location))
        {
            savedLoc = Location;
            StartFade(-1, 1);
        }
    }

    void StartFade(int dir, float from)
    {
        alpha = from; fadeDir = dir;
        Region = null; BackColor = Key; TransparencyKey = Key;
        fade.Start(); FadeStep();
    }

    void FadeStep()
    {
        alpha = Math.Clamp(alpha + fadeDir / 10f, 0, 1);
        fadeBmp?.Dispose(); fadeBmp = Dissolve(body!, alpha);
        Invalidate();
        if (alpha > 0 && alpha < 1) return;
        fade.Stop(); fadeBmp?.Dispose(); fadeBmp = null;
        if (fadeDir < 0) // case gone: shrink the window to the display
        {
            var r = Rectangle.Round(LcdPx); r.Offset(Location);
            bare = true; TransparencyKey = Color.Empty; BackColor = Color.Black; Bounds = r; FitWidth(r.Width);
        }
        else
        {
            TransparencyKey = Color.Empty; BackColor = SystemColors.Control;
            Region = CaseRegion();
        }
        fadeDir = 0; Invalidate();
    }

    // Screen-door dissolve: ordered-dither mask so pixels are either fully there or fully transparent.
    static readonly int[,] Bayer4 = { { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 } };
    static Bitmap Dissolve(Bitmap src, float a)
    {
        var o = (Bitmap)src.Clone();
        var d = o.LockBits(new Rectangle(0, 0, o.Width, o.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var px = new int[o.Width * o.Height];
        Marshal.Copy(d.Scan0, px, 0, px.Length);
        for (int i = 0; i < px.Length; i++)
            if ((Bayer4[(i / o.Width) & 3, (i % o.Width) & 3] + .5f) / 16 >= a) px[i] = 0;
        Marshal.Copy(px, 0, d.Scan0, px.Length);
        o.UnlockBits(d);
        return o;
    }

    void FitWidth(int w) => ClientSize = new Size(w, Math.Max(1, (int)(w / aspect)));

    // In video-only mode the edges resize the window.
    protected override void WndProc(ref Message m)
    {
        if (bare && m.Msg == 0x84) // WM_NCHITTEST
        {
            int l = (int)(long)m.LParam;
            var p = PointToClient(new Point((short)(l & 0xFFFF), (short)(l >> 16)));
            const int g = 8;
            int cx = p.X < g ? 0 : p.X >= Width - g ? 2 : 1, cy = p.Y < g ? 0 : p.Y >= Height - g ? 2 : 1;
            int[,] map = { { 13, 12, 14 }, { 10, 1, 11 }, { 16, 15, 17 } };
            m.Result = map[cy, cx]; return;
        }
        if (bare && m.Msg == 0x214) // WM_SIZING: keep the video's aspect ratio (borderless, so window rect = client rect)
        {
            var r = Marshal.PtrToStructure<RECT>(m.LParam);
            int edge = (int)m.WParam, w = r.R - r.L, h = r.B - r.T;
            if (edge is 3 or 6) { r.R = r.L + (int)(h * aspect); }          // top/bottom: height drives width
            else
            {
                int nh = Math.Max(1, (int)(w / aspect));                    // else width drives height
                if (edge is 3 or 4 or 5) r.T = r.B - nh; else r.B = r.T + nh;
            }
            Marshal.StructureToPtr(r, m.LParam, false);
            m.Result = 1; return;
        }
        base.WndProc(ref m);
    }

    void SetScale(float s)
    {
        sc = s;
        ClientSize = new Size((int)((BodyW + WheelOut) * s), (int)(BodyH * s));
        body?.Dispose(); body = new Bitmap(ClientSize.Width, ClientSize.Height);
        using (var g = Graphics.FromImage(body)) DrawBody(g);
        Region = CaseRegion();
        Invalidate();
    }

    // Case outline plus the part of the wheel that sticks out of the right edge.
    Region CaseRegion()
    {
        using var path = BodyPath();
        var r = new Region(path);
        using var wheel = new GraphicsPath(); wheel.AddEllipse(WheelRect());
        using var wr = new Region(wheel);
        wr.Intersect(new RectangleF(BodyW * sc, 0, (WheelOut + 1) * sc, BodyH * sc));
        r.Union(wr);
        return r;
    }

    RectangleF WheelRect() => new((BodyW + WheelOut - WheelD) * sc, (WheelY - WheelD / 2) * sc, WheelD * sc, WheelD * sc);
    bool OnWheel(Point p) => !bare && fadeDir == 0 && p.X >= BodyW * sc - 3 && Math.Abs(p.Y - WheelY * sc) <= 5.5f * sc;

    void SetVolume(float v)
    {
        GbAudio.Volume = Math.Clamp(v, 0f, 1f);
        var w = WheelRect(); Invalidate(Rectangle.Ceiling(new RectangleF(w.X + w.Width * .6f, w.Y, w.Width * .4f + 2, w.Height)));
    }

    void DrawWheel(Graphics g)
    {
        var w = WheelRect(); float cx = w.X + w.Width / 2, cy = w.Y + w.Height / 2, R = w.Width / 2;
        g.SetClip(new RectangleF(BodyW * sc, 0, (WheelOut + 1) * sc, BodyH * sc));
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillEllipse(Br(Color.FromArgb(0x3b, 0x3b, 0x42)), w);
        using var rib = new Pen(Color.FromArgb(0x6a, 0x6b, 0x76), .35f * sc);
        for (int k = 0; k < 48; k++) // ridges turn with the volume setting
        {
            float a = (k * 7.5f + GbAudio.Volume * 270f) * MathF.PI / 180;
            g.DrawLine(rib, cx + MathF.Cos(a) * (R - 1.6f * sc), cy + MathF.Sin(a) * (R - 1.6f * sc), cx + MathF.Cos(a) * R, cy + MathF.Sin(a) * R);
        }
        using var edge = new Pen(Color.FromArgb(0x20, 0x20, 0x25), .3f * sc);
        g.DrawEllipse(edge, w);
        g.ResetClip();
    }

    GraphicsPath BodyPath()
    {
        float r = 3 * sc, big = 18 * sc, w = BodyW * sc, h = BodyH * sc;
        var p = new GraphicsPath();
        p.AddArc(0, 0, 2 * r, 2 * r, 180, 90);
        p.AddArc(w - 2 * r, 0, 2 * r, 2 * r, 270, 90);
        p.AddArc(w - 2 * big, h - 2 * big, 2 * big, 2 * big, 0, 90);
        p.AddArc(0, h - 2 * r, 2 * r, 2 * r, 90, 90);
        p.CloseFigure();
        return p;
    }

    GraphicsPath RoundRect(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        p.AddArc(x, y, 2 * r, 2 * r, 180, 90); p.AddArc(x + w - 2 * r, y, 2 * r, 2 * r, 270, 90);
        p.AddArc(x + w - 2 * r, y + h - 2 * r, 2 * r, 2 * r, 0, 90); p.AddArc(x, y + h - 2 * r, 2 * r, 2 * r, 90, 90);
        p.CloseFigure(); return p;
    }

    // Everything below is in mm * sc.
    void Rot(Graphics g, float cx, float cy, float deg) { g.TranslateTransform(cx * sc, cy * sc); g.RotateTransform(deg); }

    void Print(Graphics g, string t, float cx, float cy, float em, Color c, FontStyle st, float deg = 0)
    {
        using var f = new Font("Arial", em * sc, st, GraphicsUnit.Pixel);
        using var b = new SolidBrush(c);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        Rot(g, cx, cy, deg); g.DrawString(t, f, b, 0, 0, sf); g.ResetTransform();
    }

    void Pill(Graphics g, float cx, float cy, float w, float h, float deg, Color c)
    {
        using var b = new SolidBrush(c);
        using var p = RoundRect(-w / 2 * sc, -h / 2 * sc, w * sc, h * sc, h / 2 * sc);
        Rot(g, cx, cy, deg); g.FillPath(b, p); g.ResetTransform();
    }

    void DrawBody(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        using (var p = BodyPath()) using (var edge = new Pen(Color.FromArgb(0xa5, 0xa2, 0x9a), sc * .4f)) { g.FillPath(Br(Case), p); g.DrawPath(edge, p); }
        using (var p = RoundRect(Lens.X * sc, Lens.Y * sc, Lens.Width * sc, Lens.Height * sc, 2.55f * sc)) g.FillPath(Br(Bezel), p);

        // Bezel print: heading flanked by rules, battery LED (2.26 mm, 8.3 mm left of / 14.7 mm below the LCD corner).
        var lightGrey = Color.FromArgb(0xb4, 0xb5, 0xc2);
        Print(g, "DOT MATRIX WITH STEREO SOUND", Lens.X + Lens.Width / 2, Lens.Y + 3f, 1.9f, lightGrey, FontStyle.Regular);
        using (var pen = new Pen(Color.FromArgb(0x8a, 0x2f, 0x5a), sc * .35f))
        {
            float y = (Lens.Y + 3f) * sc;
            g.DrawLine(pen, (Lens.X + 3) * sc, y, (Lens.X + 9.5f) * sc, y);
            g.DrawLine(pen, (Lens.Right - 9.5f) * sc, y, (Lens.Right - 3) * sc, y);
        }
        float lx = Lcd.X - 8.3f - 2.26f / 2, ly = Lcd.Y + 14.7f + 2.26f / 2;
        g.FillEllipse(Br(Color.FromArgb(0x6a, 0x1c, 0x1c)), (lx - 1.13f) * sc, (ly - 1.13f) * sc, 2.26f * sc, 2.26f * sc); // unlit; OnPaint adds the glow
        Print(g, "BATTERY", lx, ly + 4.5f, 1.5f, lightGrey, FontStyle.Regular);
        g.FillRectangle(Br(LcdOff), LcdPx);

        Print(g, "Intendo", 22f, 73.5f, 5.2f, Navy, FontStyle.Bold);
        Print(g, "PLAY MAN", 58f, 73.5f, 6.2f, Navy, FontStyle.Bold | FontStyle.Italic);

        // Power slider (shown ON, tab at the right end of its slot).
        using (var slot = RoundRect(Switch.X * sc, Switch.Y * sc, Switch.Width * sc, Switch.Height * sc, 1.2f * sc)) g.FillPath(Br(Dark), slot);
        using (var tab = RoundRect((Switch.Right - 5.2f) * sc, (Switch.Y + .3f) * sc, 4.8f * sc, (Switch.Height - .6f) * sc, .9f * sc))
        {
            g.FillPath(Br(Groove), tab);
            using var rib = new Pen(Dark, .25f * sc);
            for (int i = 0; i < 4; i++) { float x = (Switch.Right - 4.3f + i * 1.1f) * sc; g.DrawLine(rib, x, (Switch.Y + .9f) * sc, x, (Switch.Bottom - .9f) * sc); }
        }
        Print(g, "OFF      ON", Switch.X + Switch.Width / 2, Switch.Bottom + 1.5f, 1.4f, Navy, FontStyle.Bold);

        // D-pad: recess ring + cross.
        float dx = 23.5f, dy = 100f;
        g.FillEllipse(Br(Groove), (dx - 14.5f) * sc, (dy - 14.5f) * sc, 29 * sc, 29 * sc);
        g.FillEllipse(Br(Case), (dx - 13.2f) * sc, (dy - 13.2f) * sc, 26.4f * sc, 26.4f * sc);
        using (var b = new SolidBrush(Dark)) { g.FillRectangle(b, (dx - 4.2f) * sc, (dy - 12) * sc, 8.4f * sc, 24 * sc); g.FillRectangle(b, (dx - 12) * sc, (dy - 4.2f) * sc, 24 * sc, 8.4f * sc); }

        // A/B: diagonal recess + magenta buttons.
        Pill(g, 64, 105, 34, 15.5f, -26.6f, Groove);
        Pill(g, 64, 105, 33, 14.2f, -26.6f, Case);
        foreach (var (x, y, l) in new[] { (57f, 108.5f, "B"), (71f, 101.5f, "A") })
        {
            g.FillEllipse(Br(Magenta), (x - 5.2f) * sc, (y - 5.2f) * sc, 10.4f * sc, 10.4f * sc);
            Print(g, l, x + 2f, y + 9.5f, 3.4f, Navy, FontStyle.Bold);
        }

        // SELECT / START.
        foreach (var (x, y, l) in new[] { (36f, 129.5f, "SELECT"), (50f, 123.5f, "START") })
        {
            Pill(g, x, y, 11.5f, 3.6f, -25, Dark);
            Print(g, l, x - 1.5f, y + 4.8f, 2.1f, Navy, FontStyle.Bold, -25);
        }

        // Speaker: six slanted grooves.
        for (int i = 0; i < 6; i++)
        {
            float o = (i - 2.5f) * 2.5f;
            using var pen = new Pen(Groove, 1.3f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            Rot(g, 74.5f, 136.5f, -55); g.DrawLine(pen, -6f * sc, o * sc, 6f * sc, o * sc); g.ResetTransform();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (!bare) g.DrawImage(fadeDir != 0 ? fadeBmp! : body!, 0, 0);
        if (ledOn && !bare && fadeDir == 0) // power LED glow
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float cx = LedX * sc, cy = LedY * sc, R = 4.5f * sc;
            using var halo = new GraphicsPath(); halo.AddEllipse(cx - R, cy - R, 2 * R, 2 * R);
            using var pg = new PathGradientBrush(halo) { CenterColor = Color.FromArgb(150, 255, 40, 40), SurroundColors = new[] { Color.FromArgb(0, 255, 40, 40) } };
            g.FillPath(pg, halo);
            g.FillEllipse(Br(Color.FromArgb(0xff, 0x3a, 0x3a)), cx - 1.13f * sc, cy - 1.13f * sc, 2.26f * sc, 2.26f * sc);
        }
        if (!bare && fadeDir == 0) DrawWheel(g);
        if (bare || fadeDir != 0) g.FillRectangle(Br(LcdOff), LcdPx);
        if (frame == null) return;
        g.InterpolationMode = InterpolationMode.NearestNeighbor; g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(frame, LcdPx);

        var r = LcdPx;
        var key = (Math.Max(1, (int)Math.Round(r.Width)), Math.Max(1, (int)Math.Round(r.Height)), frame.Width, frame.Height);
        if (key != gridKey) { gridBmp?.Dispose(); gridBmp = MakeGrid(key.Item1, key.Item2, key.Item3, key.Item4); gridKey = key; }
        g.DrawImage(gridBmp!, r);
    }

    void OpenVideo(string path)
    {
        var c = new OpenCvSharp.VideoCapture(path);
        if (!c.IsOpened()) { c.Dispose(); MessageBox.Show("Cannot open video."); return; }
        Stop(); cap = c; videoPath = path;
        fps = c.Fps > 1 ? c.Fps : 25; timer.Interval = (int)(1000 / fps);
        StartAudio();
    }

    // Video audio through the retro handheld filter. No audio track (or unreadable) = silent, video runs on its own clock.
    void StartAudio()
    {
        StopAudio();
        try
        {
            reader = new MediaFoundationReader(videoPath!);
            wout = new WaveOutEvent();
            wout.Init(new GbAudio(reader.ToSampleProvider()));
            wout.Play();
        }
        catch (Exception) { StopAudio(); }
    }

    // Selected window's audio, same retro handheld filter. Silent if process loopback is unavailable.
    void StartWindowAudio(int pid)
    {
        winAudio = WindowAudio.Start(pid);
        if (winAudio == null) return;
        wout = new WaveOutEvent { DesiredLatency = 100 };
        wout.Init(new GbAudio(winAudio.Buffer.ToSampleProvider()));
        wout.Play();
    }

    void StopAudio() { wout?.Dispose(); reader?.Dispose(); winAudio?.Dispose(); wout = null; reader = null; winAudio = null; }

    void Loop() { cap!.PosFrames = 0; if (wout != null) StartAudio(); }

    void Stop() { StopAudio(); cap?.Dispose(); cap = null; hwnd = 0; }

    void ShowFrame(Bitmap src)
    {
        float a = (float)src.Width / src.Height;
        if (Math.Abs(a - aspect) > .01f) { aspect = a; if (bare && fadeDir == 0) FitWidth(Width); }
        frame?.Dispose(); frame = bare ? Retro.Filter(src, Math.Max(1, (int)Math.Round(160 / aspect))) : Retro.Filter(src);
        Invalidate(Rectangle.Ceiling(LcdPx));
    }

    void Tick()
    {
        bool on = cap != null || hwnd != 0; // LED follows an active display
        if (on != ledOn) { ledOn = on; Invalidate(); }
        if (cap != null)
        {
            if (wout != null) // the audio clock drives the video: wait when ahead, drop frames when behind
            {
                if (wout.PlaybackState == PlaybackState.Stopped) { Loop(); return; }
                double target = wout.GetPosition() / (GbAudioBytesPerSec) * fps;
                if (cap.PosFrames > target) return;
                while (cap.PosFrames < target - 1 && cap.Grab()) { }
            }
            using var m = new OpenCvSharp.Mat();
            if (!cap.Read(m) || m.Empty()) { Loop(); return; }
            // Pre-shrink with area averaging: far cheaper than GDI+ bicubic on 1080p/4K frames.
            double k = Math.Min(1, Math.Min(320.0 / m.Width, 288.0 / m.Height));
            if (k < 1) OpenCvSharp.Cv2.Resize(m, m, new OpenCvSharp.Size(Math.Max(1, (int)(m.Width * k)), Math.Max(1, (int)(m.Height * k))), 0, 0, OpenCvSharp.InterpolationFlags.Area);
            using var bgra = new OpenCvSharp.Mat(); // 4 channels keeps stride a multiple of 4, which GDI+ requires
            OpenCvSharp.Cv2.CvtColor(m, bgra, OpenCvSharp.ColorConversionCodes.BGR2BGRA);
            using var src = new Bitmap(bgra.Width, bgra.Height, (int)bgra.Step(), PixelFormat.Format32bppArgb, bgra.Data);
            ShowFrame(src);
        }
        else if (hwnd != 0)
        {
            if (!GetWindowRect(hwnd, out var r)) { hwnd = 0; return; } // window closed: stop capturing
            if (IsIconic(hwnd) || r.R <= r.L || r.B <= r.T) return;    // minimized: keep the last frame
            bool ok;
            using var src = new Bitmap(r.R - r.L, r.B - r.T);
            using (var g = Graphics.FromImage(src))
            {
                var dc = g.GetHdc();
                ok = PrintWindow(hwnd, dc, 2); // 2 = PW_RENDERFULLCONTENT
                g.ReleaseHdc(dc);
            }
            if (ok) ShowFrame(src);
        }
    }
}
