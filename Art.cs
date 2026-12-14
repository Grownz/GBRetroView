using static Gp;

// retro handheld front, all in mm. Body 90x148, lens 75.0x57.2 r2.55, LCD window 47.6x43.8 and the LED (2.26 mm, 8.3 mm left of /
// 14.7 mm below the LCD corner) are measured (flatbed scan); the rest (offsets, buttons, speaker, wheel, colors) is eyeballed.
static unsafe class Art
{
    public const float BodyW = 90, BodyH = 148, WheelD = 15.6f, WheelOut = 1.6f, WheelY = 42f;
    public static readonly RectF Lens = new() { X = 7.5f, Y = 8f, W = 75f, H = 57.2f };
    public static readonly RectF Lcd = new() { X = Lens.X + 15f, Y = Lens.Y + 6f, W = 47.6f, H = 43.8f };
    public static readonly RectF Switch = new() { X = 65f, Y = .6f, W = 11f, H = 2.8f };
    public static readonly float LedX = Lcd.X - 8.3f - 1.13f, LedY = Lcd.Y + 14.7f + 1.13f;
    public const uint Case = 0xFFC6C3BB, Bezel = 0xFF55565F, Navy = 0xFF2B2E7A, Magenta = 0xFF9C1F56, Dark = 0xFF2E2E34,
        Groove = 0xFF9A9790, LcdOff = 0xFF8D9B6E, LightGrey = 0xFFB4B5C2;

    static nint g; static float sc;

    static nint RoundPath(float x, float y, float w, float h, float r)
    {
        nint p; GdipCreatePath(0, &p);
        GdipAddPathArc(p, x, y, 2 * r, 2 * r, 180, 90); GdipAddPathArc(p, x + w - 2 * r, y, 2 * r, 2 * r, 270, 90);
        GdipAddPathArc(p, x + w - 2 * r, y + h - 2 * r, 2 * r, 2 * r, 0, 90); GdipAddPathArc(p, x, y + h - 2 * r, 2 * r, 2 * r, 90, 90);
        GdipClosePathFigure(p); return p;
    }

    static void FillRR(float x, float y, float w, float h, float r, uint c) // mm
    {
        var p = RoundPath(x * sc, y * sc, w * sc, h * sc, r * sc); GdipFillPath(g, Brush(c), p); GdipDeletePath(p);
    }

    static void Disc(float cx, float cy, float d, uint c) => GdipFillEllipse(g, Brush(c), (cx - d / 2) * sc, (cy - d / 2) * sc, d * sc, d * sc);

    static nint Pen(uint c, float w) { nint p; GdipCreatePen1(c, w, 2, &p); return p; }

    static void Line(float x1, float y1, float x2, float y2, uint c, float w, bool round = false) // mm
    {
        var p = Pen(c, w * sc); if (round) GdipSetPenLineCap197819(p, 2, 2, 0);
        GdipDrawLine(g, p, x1 * sc, y1 * sc, x2 * sc, y2 * sc); GdipDeletePen(p);
    }

    static void Rot(float cx, float cy, float deg) { GdipTranslateWorldTransform(g, cx * sc, cy * sc, 0); GdipRotateWorldTransform(g, deg, 0); }

    static void Print(string t, float cx, float cy, float em, uint c, int style, float deg = 0)
    {
        nint fam, font, sf; GdipCreateFontFamilyFromName("Arial", 0, &fam); GdipCreateFont(fam, em * sc, style, 2, &font);
        GdipCreateStringFormat(0, 0, &sf); GdipSetStringFormatAlign(sf, 1); GdipSetStringFormatLineAlign(sf, 1);
        var r = new RectF();
        Rot(cx, cy, deg); GdipDrawString(g, t, -1, font, &r, sf, Brush(c)); GdipResetWorldTransform(g);
        GdipDeleteStringFormat(sf); GdipDeleteFont(font); GdipDeleteFontFamily(fam);
    }

    static void Pill(float cx, float cy, float w, float h, float deg, uint c)
    {
        var p = RoundPath(-w / 2 * sc, -h / 2 * sc, w * sc, h * sc, h / 2 * sc);
        Rot(cx, cy, deg); GdipFillPath(g, Brush(c), p); GdipResetWorldTransform(g); GdipDeletePath(p);
    }

    // Case without the wheel and glow (those move, see App).
    public static void DrawBody(nint graphics, float scale)
    {
        g = graphics; sc = scale;
        GdipGraphicsClear(g, 0);
        float r = 3 * sc, big = 18 * sc, w = BodyW * sc, h = BodyH * sc;
        nint body; GdipCreatePath(0, &body);
        GdipAddPathArc(body, 0, 0, 2 * r, 2 * r, 180, 90); GdipAddPathArc(body, w - 2 * r, 0, 2 * r, 2 * r, 270, 90);
        GdipAddPathArc(body, w - 2 * big, h - 2 * big, 2 * big, 2 * big, 0, 90); GdipAddPathArc(body, 0, h - 2 * r, 2 * r, 2 * r, 90, 90);
        GdipClosePathFigure(body);
        GdipFillPath(g, Brush(Case), body);
        var edge = Pen(0xFFA5A29A, sc * .4f); GdipDrawPath(g, edge, body); GdipDeletePen(edge); GdipDeletePath(body);
        FillRR(Lens.X, Lens.Y, Lens.W, Lens.H, 2.55f, Bezel);

        // Bezel print: heading flanked by rules, battery LED (unlit here; App adds the glow).
        Print("DOT MATRIX WITH STEREO SOUND", Lens.X + Lens.W / 2, Lens.Y + 3f, 1.9f, LightGrey, 0);
        Line(Lens.X + 3, Lens.Y + 3, Lens.X + 9.5f, Lens.Y + 3, 0xFF8A2F5A, .35f);
        Line(Lens.X + Lens.W - 9.5f, Lens.Y + 3, Lens.X + Lens.W - 3, Lens.Y + 3, 0xFF8A2F5A, .35f);
        Disc(LedX, LedY, 2.26f, 0xFF6A1C1C);
        Print("BATTERY", LedX, LedY + 4.5f, 1.5f, LightGrey, 0);

        Print("Intendo", 22f, 73.5f, 6.24f, Navy, 1);
        Print("PLAY MAN", 58f, 73.5f, 6.46f, Navy, 3);

        // Power slider (shown ON, tab at the right end of its slot).
        FillRR(Switch.X, Switch.Y, Switch.W, Switch.H, 1.2f, Dark);
        FillRR(Switch.X + Switch.W - 5.2f, Switch.Y + .3f, 4.8f, Switch.H - .6f, .9f, Groove);
        for (int i = 0; i < 4; i++) { float x = Switch.X + Switch.W - 4.3f + i * 1.1f; Line(x, Switch.Y + .9f, x, Switch.Y + Switch.H - .9f, Dark, .25f); }
        Print("OFF      ON", Switch.X + Switch.W / 2, Switch.Y + Switch.H + 1.5f, 1.4f, Navy, 1);

        // D-pad: recess ring + cross.
        float dx = 23.5f, dy = 100f;
        Disc(dx, dy, 29, Groove); Disc(dx, dy, 26.4f, Case);
        GdipFillRectangle(g, Brush(Dark), (dx - 4.2f) * sc, (dy - 12) * sc, 8.4f * sc, 24 * sc);
        GdipFillRectangle(g, Brush(Dark), (dx - 12) * sc, (dy - 4.2f) * sc, 24 * sc, 8.4f * sc);

        // A/B: diagonal recess + magenta buttons.
        Pill(64, 105, 34, 15.5f, -26.6f, Groove); Pill(64, 105, 33, 14.2f, -26.6f, Case);
        Disc(57f, 108.5f, 10.4f, Magenta); Print("B", 59f, 118f, 3.4f, Navy, 1);
        Disc(71f, 101.5f, 10.4f, Magenta); Print("A", 73f, 111f, 3.4f, Navy, 1);

        // SELECT / START.
        Pill(36, 129.5f, 11.5f, 3.6f, -25, Dark); Print("SELECT", 34.5f, 134.3f, 2.1f, Navy, 1, -25);
        Pill(50, 123.5f, 11.5f, 3.6f, -25, Dark); Print("START", 48.5f, 128.3f, 2.1f, Navy, 1, -25);

        // Speaker: six slanted grooves.
        for (int i = 0; i < 6; i++)
        {
            float o = (i - 2.5f) * 2.5f;
            Rot(74.5f, 136.5f, -55);
            var p = Pen(Groove, 1.3f * sc); GdipSetPenLineCap197819(p, 2, 2, 0); GdipDrawLine(g, p, -6 * sc, o * sc, 6 * sc, o * sc); GdipDeletePen(p);
            GdipResetWorldTransform(g);
        }
    }
}
