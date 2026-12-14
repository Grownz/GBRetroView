// `GBRetroView.exe --test`: headless checks of the filter and the audio chain (prints to the parent console).
static unsafe class SelfTest
{
    public static int Run()
    {
        N.AttachConsole(-1);
        try
        {
            for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++)
                if (GbFilter.Shade(0f, x, y) != 0 || GbFilter.Shade(1f, x, y) != 3) throw new Exception("shade");
            var white = new byte[320 * 200 * 4]; Array.Fill(white, (byte)255);
            var dst = new uint[160 * 144];
            fixed (byte* s = white) fixed (uint* d = dst) GbFilter.Convert(s, 320, 200, 320 * 4, false, d, 144);
            if (dst[72 * 160 + 80] != 0xFF9BBC0F || dst[0] != 0xFF0F380F) throw new Exception("convert (white picture, black bars)");
            if (GbFilter.Grid(238, 219, 160, 144).Length != 238 * 219) throw new Exception("grid");
            var gb = new GbAudio(); float peak = 0;
            for (int i = 0; i < 44100; i++) peak = MathF.Max(peak, MathF.Abs(gb.Step(.5f * MathF.Sin(2 * MathF.PI * 440 * i / 44100))));
            if (float.IsNaN(peak) || peak < .1f || peak > 1.001f) throw new Exception("audio peak " + peak);
            Console.WriteLine("ok"); return 0;
        }
        catch (Exception e) { Console.WriteLine("FAIL " + e.Message); return 1; }
    }
}
