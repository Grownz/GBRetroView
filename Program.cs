using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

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
            Debug.Assert(Retro.Shade(0f, x, y) == 0 && Retro.Shade(1f, x, y) == 3);
            if (Retro.Shade(0f, x, y) != 0 || Retro.Shade(1f, x, y) != 3) throw new Exception("shade");
        }
        using var src = new Bitmap(320, 200);
        using var o = Retro.Filter(src);
        if (o.Width != 160 || o.Height != 144) throw new Exception("size");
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

    // Fit src into 160x144 (black bars), then 4-shade ordered dither.
    public static Bitmap Filter(Bitmap src)
    {
        var o = new Bitmap(160, 144, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(o))
        {
            g.Clear(Color.Black);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            float s = Math.Min(160f / src.Width, 144f / src.Height);
            float w = src.Width * s, h = src.Height * s;
            g.DrawImage(src, (160 - w) / 2, (144 - h) / 2, w, h);
        }
        var d = o.LockBits(new Rectangle(0, 0, 160, 144), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
        var px = new int[160 * 144];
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

class LcdPanel : Panel
{
    public Bitmap? Frame;
    public LcdPanel() { DoubleBuffered = true; BackColor = Color.FromArgb(0x0f, 0x38, 0x0f); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Frame == null) return;
        var g = e.Graphics;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        float s = Math.Min(Width / 160f, Height / 144f);
        float w = 160 * s, h = 144 * s;
        g.DrawImage(Frame, (Width - w) / 2, (Height - h) / 2, w, h);
    }
}

class MainForm : Form
{
    record Win(IntPtr H, string Title) { public override string ToString() => Title; }

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [DllImport("user32")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);

    readonly LcdPanel lcd = new() { Dock = DockStyle.Fill };
    readonly ComboBox wins = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 40 };
    OpenCvSharp.VideoCapture? cap;
    IntPtr hwnd;

    public MainForm(string? file)
    {
        Text = "GBRetroView"; ClientSize = new Size(640, 576 + 40);
        var open = new Button { Text = "Open video…", AutoSize = true };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(4) };
        bar.Controls.AddRange(new Control[] { open, new Label { Text = "or window:", AutoSize = true, Padding = new Padding(8, 6, 0, 0) }, wins });
        Controls.Add(lcd); Controls.Add(bar);

        open.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog { Filter = "Video|*.mp4;*.avi;*.mkv;*.mov;*.wmv;*.webm|All|*.*" };
            if (dlg.ShowDialog() == DialogResult.OK) OpenVideo(dlg.FileName);
        };
        wins.DropDown += (_, _) =>
        {
            wins.Items.Clear();
            foreach (var p in Process.GetProcesses())
                if (p.MainWindowHandle != 0 && p.MainWindowTitle != "" && p.Id != Environment.ProcessId)
                    wins.Items.Add(new Win(p.MainWindowHandle, p.MainWindowTitle));
        };
        wins.SelectionChangeCommitted += (_, _) =>
        {
            if (wins.SelectedItem is not Win w) return;
            Stop(); hwnd = w.H; timer.Interval = 40;
        };
        if (file != null) OpenVideo(file);
        timer.Tick += (_, _) => Tick();
        timer.Start();
        FormClosed += (_, _) => Stop();
    }

    void OpenVideo(string path)
    {
        var c = new OpenCvSharp.VideoCapture(path);
        if (!c.IsOpened()) { c.Dispose(); MessageBox.Show("Cannot open video."); return; }
        Stop(); cap = c; wins.SelectedIndex = -1;
        double fps = c.Fps; timer.Interval = fps > 1 ? (int)(1000 / fps) : 40;
    }

    void Stop() { cap?.Dispose(); cap = null; hwnd = 0; }

    void Tick()
    {
        Bitmap? src = null;
        if (cap != null)
        {
            using var m = new OpenCvSharp.Mat();
            if (!cap.Read(m) || m.Empty()) { cap.PosFrames = 0; return; } // loop
            using var bgra = new OpenCvSharp.Mat(); // 4 channels keeps stride a multiple of 4, which GDI+ requires
            OpenCvSharp.Cv2.CvtColor(m, bgra, OpenCvSharp.ColorConversionCodes.BGR2BGRA);
            src = new Bitmap(bgra.Width, bgra.Height, (int)bgra.Step(), PixelFormat.Format32bppArgb, bgra.Data);
            using (src) { lcd.Frame?.Dispose(); lcd.Frame = Retro.Filter(src); }
            lcd.Invalidate();
            return;
        }
        else if (hwnd != 0 && GetWindowRect(hwnd, out var r) && r.R > r.L && r.B > r.T)
        {
            src = new Bitmap(r.R - r.L, r.B - r.T);
            using var g = Graphics.FromImage(src);
            var dc = g.GetHdc();
            PrintWindow(hwnd, dc, 2); // 2 = PW_RENDERFULLCONTENT
            g.ReleaseHdc(dc);
        }
        if (src == null) return;
        using (src) { lcd.Frame?.Dispose(); lcd.Frame = Retro.Filter(src); }
        lcd.Invalidate();
    }
}
