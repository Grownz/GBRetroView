// 4-shade retro look: area-averaged downscale to 160 x outH (black bars if the aspect differs), ordered dither, pea-green palette.
static unsafe class GbFilter
{
    static readonly uint[] Pal = { 0xFF0F380F, 0xFF306230, 0xFF8BAC0F, 0xFF9BBC0F };
    static readonly int[] Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

    public static int Shade(float luma, int x, int y) =>
        Math.Clamp((int)MathF.Round(luma * 3 + (Bayer[(y & 3) * 4 + (x & 3)] + .5f) / 16 - .5f), 0, 3);

    // src: BGRA/BGRX pixels. bottomUp: memory starts with the bottom row (DIB convention).
    public static void Convert(byte* src, int w, int h, int stride, bool bottomUp, uint* dst, int outH)
    {
        float s = MathF.Min(160f / w, outH / (float)h), ox = (160 - w * s) / 2, oy = (outH - h * s) / 2;
        for (int y = 0; y < outH; y++)
            for (int x = 0; x < 160; x++)
            {
                float fx0 = (x - ox) / s, fx1 = (x + 1 - ox) / s, fy0 = (y - oy) / s, fy1 = (y + 1 - oy) / s, luma = 0;
                if (fx1 > 0 && fx0 < w && fy1 > 0 && fy0 < h)
                {
                    int x0 = Math.Max(0, (int)MathF.Floor(fx0)), x1 = Math.Min(w, Math.Max(x0 + 1, (int)MathF.Ceiling(fx1)));
                    int y0 = Math.Max(0, (int)MathF.Floor(fy0)), y1 = Math.Min(h, Math.Max(y0 + 1, (int)MathF.Ceiling(fy1)));
                    long sum = 0;
                    for (int yy = y0; yy < y1; yy++)
                    {
                        byte* p = src + (long)(bottomUp ? h - 1 - yy : yy) * stride + x0 * 4;
                        for (int xx = x0; xx < x1; xx++, p += 4) sum += p[2] * 299 + p[1] * 587 + p[0] * 114;
                    }
                    luma = sum / ((float)((x1 - x0) * (y1 - y0)) * 255000f);
                }
                dst[y * 160 + x] = Pal[Shade(luma, x, y)];
            }
    }

    // LCD pixel grid: dark lines between the fw x fh frame pixels, anti-aliased by coverage so it stays even at ~1.5 px per cell.
    // Premultiplied ARGB, w x h.
    public static uint[] Grid(int w, int h, int fw, int fh)
    {
        static float[] Cover(int n, int cells)
        {
            float cell = (float)n / cells, half = cell * .09f; var a = new float[n];
            for (int i = 0; i < n; i++)
            {
                float mid = i + .5f; int k = (int)MathF.Round(mid / cell);
                a[i] = k < 1 || k >= cells ? 0 : Math.Clamp(half + .5f - MathF.Abs(mid - k * cell), 0, 1);
            }
            return a;
        }
        float[] cx = Cover(w, fw), cy = Cover(h, fh); var px = new uint[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                uint a = (uint)(90 * (cx[x] + cy[y] - cx[x] * cy[y]));
                px[y * w + x] = (a << 24) | ((0x0F * a / 255) << 16) | ((0x38 * a / 255) << 8) | (0x0F * a / 255);
            }
        return px;
    }
}
