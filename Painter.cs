using System.Runtime.InteropServices;
using GD = System.Drawing;
using G2 = System.Drawing.Drawing2D;

namespace Brightness;

/// <summary>Paints one generated wallpaper. Most scenes are real 3D ground: a height map seen in perspective with sunlight,
/// shadows, haze, forests and true reflections. The rest (ridges, clouds, city, silk, paper) are layered.
/// The place (shape of the land, where things are) comes from the recipe's place seed and is the same day and night;
/// the light and weather come from its mood seed. Each monitor looks at another stretch of the same place:
/// the sun or moon is over one of them, and one-off sights (the ringed planet, the Milky Way, a bridge) over one too.</summary>
sealed partial class Painter
{
    internal struct C
    {
        public double R, G, B;
        public C(double r, double g, double b) { R = r; G = g; B = b; }
        public static C operator +(C a, C b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
        public static C operator *(C a, double k) => new(a.R * k, a.G * k, a.B * k);
        public static C Lerp(C a, C b, double t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
    }

    /// <summary>Hue in degrees, saturation and value 0..1.</summary>
    static C Hsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360 / 60; s = Math.Clamp(s, 0, 1); int i = (int)h; double f = h - i, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
        return i switch { 0 => new(v, t, p), 1 => new(q, v, p), 2 => new(p, v, t), 3 => new(p, q, v), 4 => new(t, p, v), _ => new(v, p, q) };
    }

    readonly int W, H, ns, monitor, sunSide;   // sunSide: which way the sun is when another monitor has it
    bool dark, portrait, ground, sunHere, wonderHere, fullMoon;
    readonly string style, find, tale, thing, stage;   // tale: an event that is the whole picture; or a strange thing, and how it is staged
    readonly DateTime date;
    readonly Random place, mood, loc;   // loc: where things are on this monitor
    readonly byte[] px;
    readonly double Yh, F, xOff;        // horizon row, focal length in pixels, this monitor's stretch of the world
    readonly double winter;             // 0 midsummer .. 1 midwinter
    readonly float[] z1, z2, cov, refl; // nearest ground, ground behind its edge, how much of the pixel the nearest covers, reflected ground
    readonly bool[] sky, wet;           // open sky; water still to be painted
    float[]? front;                     // how near the tree covering a pixel is
    (double X, double Y, double Z)? spot; // where the cabin or campfire goes: nothing grows in front of it
    byte[]? bare;                       // the ground before anything was put on it

    // palette
    C top, mid, horizon, glow, cloud, cloudShade, rockLit, rockShade, snowLit, snowShade, veg, sandLit, sandShade, water, mist, ink, star, accent, accent2;
    C[] fields = Array.Empty<C>();

    // light
    double sunX, sunY, sunR, lx, ly, lz, moonPhase, moonLit; bool showSun;
    // weather
    int clouds; double cover, cloudScale, fogDist, lowMist, snowfall; bool band, heaps; double bandX, bandY, bandCos, bandSin, bandW;
    // land
    double amp, freq, camH, waterLevel = double.NegativeInfinity, snowLine, treeLine, envStart, rough, variant; int treeKind; double treeAmount;

    static double R(Random r, double a, double b) => a + r.NextDouble() * (b - a);

    public static byte[] Paint(Recipe r, DateTime date, bool dark, int monitor, int w, int h, bool south = false)
    {
        var p = new Painter(r, date, dark, monitor, w, h, south);
        p.Run();
        return p.px;
    }

    Painter(Recipe r, DateTime date, bool dark, int monitor, int w, int h, bool south)
    {
        W = w; H = h; this.dark = dark; this.monitor = monitor; this.date = date; style = r.Style; find = r.Spot?.Id ?? ""; tale = r.Tale; thing = r.Thing; stage = r.Stage; plot = r.Plot;
        sunHere = r.SunSide == 0; sunSide = r.SunSide; wonderHere = r.Wonder; fullMoon = r.FullMoon;
        portrait = H > W; ns = r.PlaceSeed % 1000003;
        place = new(r.PlaceSeed); mood = new(r.MoodSeed); loc = new(r.MoodSeed ^ (monitor + 1) * 7919);
        px = new byte[W * H * 4]; sky = new bool[W * H];
        ground = style is "Mountains" or "Lake" or "Islands" or "Dunes" or "Canyon" or "Sea of clouds" or "Far world";
        z1 = new float[ground ? W * H : 0]; z2 = new float[z1.Length]; cov = new float[z1.Length];
        refl = new float[style is "Lake" or "Islands" ? W * H : 0]; wet = new bool[refl.Length];
        double doy = date.DayOfYear + (south ? 182 : 0);
        winter = .5 + .5 * Math.Cos(2 * Math.PI * (doy - 15) / 365);

        F = portrait ? H * .72 : Math.Min(H * 1.2, W * .8);
        double hz = style switch { "Clouds" => .93, "City" => .74, "Sea of clouds" => R(place, .44, .56), "Dunes" => R(place, .40, .50), "Far world" => R(place, .55, .66), "Islands" => R(place, .48, .60), _ => R(place, .48, .58) };
        Yh = Math.Round(H * (portrait && style is not ("Clouds" or "City") ? hz + .06 : hz));
        xOff = monitor * 9.3 + R(place, 0, 400);
        if (tale == "moon") Yh = Math.Round(H * .62); Colors(); Light(south); Weather(); Stage(); Land();
    }

    void Colors()
    {
        if (!dark)
        {
            // Light and blue, but not the same blue: teal, sky, cornflower or periwinkle, some with a blush or cream horizon.
            double hue = R(mood, 194, 226), h2 = hue + R(mood, -16, 14);
            top = Hsv(hue, R(mood, .48, .70), R(mood, .74, .90));
            mid = Hsv(h2, R(mood, .26, .40), R(mood, .90, .97));
            double k = mood.NextDouble();
            horizon = k < .5 ? Hsv(h2, R(mood, .06, .15), 1) : k < .78 ? new(1, R(mood, .90, .94), R(mood, .88, .94)) : new(1, R(mood, .95, .97), R(mood, .84, .90));
            glow = k < .5 ? new(1, 1, 1) : new(1, .97, .90);
            cloud = new(1, 1, 1); cloudShade = Hsv(h2 + 4, R(mood, .20, .32), R(mood, .76, .86));
            rockLit = Hsv(h2 + 5, R(mood, .14, .24), R(mood, .80, .88)); rockShade = Hsv(hue + 6, R(mood, .46, .60), R(mood, .40, .50));
            snowLit = new(1, 1, 1); snowShade = Hsv(hue + 2, R(mood, .26, .36), R(mood, .84, .92));
            double vh = hue - R(mood, 14, 44);
            veg = Hsv(vh, R(mood, .42, .56), R(mood, .38, .50));
            sandLit = C.Lerp(Hsv(h2, .10, .98), horizon, .5); sandShade = Hsv(hue + 6, R(mood, .36, .50), R(mood, .58, .70));
            water = Hsv(hue - R(mood, 0, 14), R(mood, .52, .68), R(mood, .52, .66));
            mist = C.Lerp(horizon, mid, .35); ink = Hsv(hue + 8, .55, .26); star = new(1, 1, 1);
            accent = mood.Next(4) switch { 0 => new(.95, .42, .36), 1 => new(.98, .70, .30), 2 => new(.93, .36, .50), _ => new(.98, .84, .42) };
            accent2 = new(1, .98, .94);
            fields = new[] { Hsv(hue, .62, .78), Hsv(h2, .14, 1), Hsv(hue - 26, .42, .90), Hsv(hue + 18, .48, .84), Hsv(hue, .74, .62), horizon };
            return;
        }
        // Dark with no blue: ember, maroon, umber, bronze, moss or warm charcoal.
        double m = mood.NextDouble(), h = m < .30 ? R(mood, 7, 15) : m < .75 ? R(mood, 16, 34) : R(mood, 24, 31), s = mood.NextDouble() < .2 ? R(mood, .36, .48) : R(mood, .56, .84); if (h < 15) s = Math.Max(s, .66);   // dull reds turn mauve
        top = Hsv(h - 4, s * .7, R(mood, .025, .045)); mid = Hsv(h, s, R(mood, .11, .16)); horizon = Hsv(h + 6, s, R(mood, .34, .46));
        glow = Hsv(h * .5 + 20, R(mood, .30, .48), R(mood, .88, .98));
        cloud = Hsv(h + 8, s * .75, R(mood, .30, .40)); cloudShade = Hsv(h, s * .7, R(mood, .05, .08));
        rockLit = Hsv(h + 6, s * .85, R(mood, .32, .40)); rockShade = Hsv(h, s * .7, R(mood, .035, .05));
        snowLit = Hsv(h + 10, s * .50, R(mood, .48, .58)); snowShade = Hsv(h + 2, s * .65, R(mood, .11, .15));
        veg = Hsv(h + 8, s * .6, R(mood, .045, .06));
        sandLit = Hsv(h + 8, s * .95, R(mood, .38, .48)); sandShade = Hsv(h, s * .85, R(mood, .035, .055));
        water = Hsv(h, s * .7, R(mood, .03, .045)); mist = C.Lerp(horizon, mid, .4); ink = Hsv(h, .4, .02);
        star = Hsv(36, .12, 1); accent = new(1, .62, .26); accent2 = new(1, .80, .48);
        fields = new[] { Hsv(h, Math.Max(s, .6), .28), Hsv(h + 8, Math.Max(s, .6), .46), Hsv(h - 6, s * .8, .06), Hsv(h + 11, Math.Max(s, .5), .30), Hsv(h, s * .5, .03), Hsv(h - 8, Math.Max(s, .7), .18) };
    }

    void Light(bool south)
    {
        double a = R(loc, .12, .88); if (!sunHere) a = sunSide > 0 ? 1.4 : -.4;   // the light still comes from there
        sunX = a * W; sunY = Yh * (portrait ? R(mood, .30, .58) : R(mood, .22, .55));
        moonPhase = ((date.Date.AddHours(22).ToUniversalTime() - new DateTime(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc)).TotalDays / 29.530588853) % 1;   // the real one
        if (south) moonPhase = 1 - moonPhase;
        moonLit = .5 - .5 * Math.Cos(2 * Math.PI * moonPhase);
        if (fullMoon) { moonPhase = .5; moonLit = 1; }
        showSun = dark ? moonLit > .03 && mood.NextDouble() < .85 || find is "bloodmoon" or "sleigh" or "witch" : mood.NextDouble() < .7;
        showSun &= sunHere;
        sunR = H * (portrait ? .75 : 1) * (dark ? R(mood, .022, .036) : R(mood, .014, .022));
        if (find is "bloodmoon" or "sleigh" or "witch") { sunR *= 2; if (style == "Clouds") sunY = Yh * .13; }   // clear of the cloud banks
        // light from the side the sun is on; not from straight behind the hills, which would leave all of them in shade
        double el = style == "Dunes" ? R(mood, .20, .34) : R(mood, .40, .70), az = R(mood, .1, .6);
        lx = (a > .5 ? 1 : -1) * Math.Cos(az); lz = -Math.Sin(az); ly = el;
        double n = Math.Sqrt(lx * lx + ly * ly + lz * lz); lx /= n; ly /= n; lz /= n;
    }

    void Weather()
    {
        clouds = mood.Next(dark ? 4 : 5);   // 0 clear, 1 cirrus, 2 puffs, 3 mackerel, 4 heavy
        if (clouds == 0 && !dark) clouds = 1 + mood.Next(4);
        if (style == "Far world") clouds = Math.Min(clouds, 1);
        if (find is "constellation" or "meteors" or "comet" or "aurora") clouds = 0;
        if (find is "sleigh" or "witch") clouds = Math.Min(clouds, 1);   // the moon has to be seen
        cover = R(mood, .46, .60); cloudScale = R(mood, .7, 1.3);
        fogDist = R(mood, 16, 40); lowMist = mood.NextDouble() < .5 ? R(mood, .3, .9) : 0;
        band = dark && mood.NextDouble() < (moonLit < .4 || !sunHere ? .9 : .4) && find != "aurora" && wonderHere;
        heaps = mood.NextDouble() < (dark ? .35 : .55) && ground && style is not ("Far world" or "Sea of clouds") && find is not ("sleigh" or "witch" or "bloodmoon" or "constellation" or "meteors" or "comet" or "aurora"); if (heaps && clouds == 4) clouds = 2;
        double ang = R(mood, .35, 1.2) * (mood.Next(2) * 2 - 1); bandCos = Math.Cos(ang); bandSin = Math.Sin(ang);
        bandX = R(loc, .25, .75) * W; bandY = Yh * .45; bandW = H * R(mood, .08, .13);
        snowfall = mood.NextDouble() < Math.Max(0, winter - .55) * .9 && style is "Mountains" or "Lake" or "Misty ridges" or "City" && mood.NextDouble() < Math.Max(0, winter - .55) * .9 ? R(mood, .4, 1) : 0;
    }

    // ---------------- running ----------------

    void Run()
    {
        if (tale == "top") { TopDown(); Finish(); return; }
        if (ground)
        {
            March();
            if (find is "sleigh" or "witch" or "bloodmoon") Clear();
            Parallel.For(0, H, y => ShadeRow(y));
            Stars();
            BehindGround();
            Colossus();
            if (tale == "lanterns") Lanterns(Unit);
            if (refl.Length > 0) bare = (byte[])px.Clone();
            if (find == "cabin") spot = Spot(2.2, 5); else if (find == "campfire") spot = Spot(1.6, 4); else if (plot != null) PlotSite(); else if (thing != "") Clearing();
            Trees();
            if (refl.Length > 0) Water();
            Props(); Marks(true);
        }
        else if (style == "Silk") Parallel.For(0, H, SilkRow);
        else if (style == "Paper cut") PaperCut();
        else if (style == "Misty ridges") MistyRidges();
        else if (style == "Clouds") CloudBanks();
        else if (style == "City") City();
        if (tale == "storm") StormLight();
        Marks(false); Tell();
        if (snowfall > 0) Snow();
        Finish();
    }

    void Put(int x, int y, C c, Random r)
    {
        double g = (r.NextDouble() - r.NextDouble()) / 255;   // dither, so gradients don't band
        int i = (y * W + x) * 4;
        px[i] = To8(c.B + g); px[i + 1] = To8(c.G + g); px[i + 2] = To8(c.R + g); px[i + 3] = 255;
    }
    C At(int x, int y) { int i = (Math.Clamp(y, 0, H - 1) * W + Math.Clamp(x, 0, W - 1)) * 4; return new(px[i + 2] / 255.0, px[i + 1] / 255.0, px[i] / 255.0); }

    // ---------------- sky ----------------

    C Sky(double x, double y, bool withClouds = true)
    {
        double v = Math.Clamp(y / Yh, 0, 1);
        var c = v < .55 ? C.Lerp(top, mid, Smooth(0, 1, v / .55) * .5 + v / .55 * .5) : C.Lerp(mid, horizon, Math.Pow((v - .55) / .45, dark ? 1.6 : 1.2));
        if (band)
        {
            double du = x - bandX, dv = y - bandY, acr = (-du * bandSin + dv * bandCos) / bandW, alg = (du * bandCos + dv * bandSin) / H;
            double b = Math.Exp(-acr * acr);
            if (b > .01)
            {
                double g = Fbm(alg * 5 + 11, acr * 1.1, ns + 40, 6), lane = 1 - .85 * Smooth(.46, .64, Fbm(alg * 4 + 3, acr * 1.3 + 5, ns + 41, 6)) * Math.Exp(-acr * acr * 2.5);
                c = c + C.Lerp(horizon, glow, .35) * (b * (.10 + .62 * g * g) * lane * (1 - moonLit * .4) * Smooth(1, .7, v));
            }
        }
        if (find == "aurora") c = c + Aurora(x, y);
        double dens = 0; C cc;
        if (showSun)
        {
            double dx = x - sunX, dy = y - sunY, d2 = dx * dx + dy * dy, d = Math.Sqrt(d2), h2 = (double)H * H;
            if (!dark)
            {
                double g = Math.Exp(-d / (H * .16)) * .34 + Math.Exp(-d2 / (h2 * .0012)) * .35 + Math.Exp(-d / (H * .42)) * .14;
                c = C.Lerp(c, glow, Math.Min(1, g));
                c = C.Lerp(c, new(1, 1, 1), Smooth(sunR * 1.12, sunR * .86, d));
            }
            else
            {
                c = c + glow * ((Math.Exp(-d / (H * .10)) * .13 + Math.Exp(-d2 / (sunR * sunR * 5)) * .10) * (.25 + .75 * moonLit));
                if (d < sunR + 1) c = C.Lerp(c, Moon(dx / sunR, dy / sunR, out var ml), Math.Clamp(sunR - d + .5, 0, 1) * (.10 + .90 * ml));
            }
        }
        if (style == "Far world") c = Planets(x, y, c);
        if (withClouds && clouds > 0 && style != "Clouds" && y < Yh)
        {
            dens = Clouds(x, y, out cc);
            c = C.Lerp(c, cc, dens);
        }
        if (heaps && withClouds && y < Yh) c = Heaps(x, y, c);
        return find == "rainbow" ? Rainbow(x, y, c) : c;
    }

    C Moon(double nx, double ny, out double lit)
    {
        double nz = Math.Sqrt(Math.Max(0, 1 - nx * nx - ny * ny)), a = 2 * Math.PI * moonPhase, tilt = .35;
        double tx = nx * Math.Cos(tilt) + ny * Math.Sin(tilt);
        lit = Smooth(-.06, .22, tx * Math.Sin(a) - nz * Math.Cos(a));
        double maria = Smooth(.46, .62, Fbm(nx * 1.6 + 4, ny * 1.6 + 7, 51, 4)), cr = Fbm(nx * 9, ny * 9, 50, 4);
        var c = glow * ((.72 + .28 * nz) * (1 - .26 * maria) * (.86 + .24 * cr));
        if (find == "bloodmoon") c = C.Lerp(new(.62, .17, .07), new(.95, .50, .22), Smooth(-.9, 1, nx * .7 - ny * .7)) * (.75 + .35 * cr) * (1 - .3 * maria);
        return C.Lerp(rockLit * .7, c, lit);   // the dark side, faintly
    }

    C Aurora(double x, double y)
    {
        C sum = default;
        for (int k = 0; k < 3; k++)
        {
            double u = x / H * 1.3 + k * 7.3 + ns % 97, fold = Fbm(u * .8, k, ns + 45, 3), foot = Yh * (.42 + .5 * fold + .06 * k);
            double d = (foot - y) / H; if (d < -.03) continue;
            double rays = .35 + .65 * Fbm(u * 16 + fold * 20, y / H * .7, ns + 46 + k, 3), len = .18 + .22 * Value(u * 2, k, ns + 47);
            double b = Smooth(-.03, .015, d) * Math.Exp(-Math.Max(0, d) / len) * rays;
            sum = sum + C.Lerp(new(.62, .42, .10), new(.78, .10, .07), Smooth(0, .22, d)) * (b * .42);
        }
        return sum;
    }

    C Rainbow(double x, double y, C c)
    {
        double cx = Math.Clamp(W - sunX, W * .3, W * .7), cy = Yh * 1.08, r = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)), r0 = Math.Min(Yh * .86, W * .62), w = H * .045;
        double fade = Smooth(Yh * 1.05, Yh * .75, y) * .5 + .5, t = (r - r0) / w, t2 = 1 - (r - r0 * 1.22) / (w * 1.5);   // the second bow is fainter, its colors the other way round
        if (r < r0 + w * .5) c = C.Lerp(c, new(1, 1, 1), .13 * fade);   // brighter inside
        if (t > 0 && t < 1) c = C.Lerp(c, Hsv(275 - t * 275, .62, 1), Smooth(0, .22, t) * Smooth(1, .78, t) * .62 * fade);
        if (t2 > 0 && t2 < 1) c = C.Lerp(c, Hsv(275 - t2 * 275, .55, 1), Smooth(0, .3, t2) * Smooth(1, .7, t2) * .22 * fade);
        return c;
    }

    // A cloud deck in true perspective: big overhead, thin and crowded toward the horizon.
    double CloudN(double cx, double cy, int oct)
    {
        switch (clouds)
        {
            case 1:
            {
                double w = Fbm(cx * .5, cy * .5, ns + 60, 3);
                return Fbm(cx * .45 + w * 2.2, cy * 1.7 + w * 1.4 + cx * .5, ns + 62, oct + 1);
            }
            case 3:
            {
                double wx = cx + .5 * Fbm(cx * 1.2, cy * 1.2, ns + 60, 2), wy = cy + .5 * Fbm(cx * 1.2 + 9, cy * 1.2, ns + 61, 2);
                return .55 * Fbm(cx * .5, cy * .5, ns + 63, 3) + .30 * Fbm(wx * 4.2, wy * 6.5, ns + 62, Math.Max(2, oct - 2)) + .1;
            }
            default:
            {
                double n = 0, a = .5, f = 1, nn = 0;
                for (int i = 0; i < oct; i++) { double q = Value(cx * f + i * 3.1, cy * f, ns + 62 + i * 31); if (i > 1) q = Math.Abs(2 * q - 1); n += a * q; nn += a; a *= .52; f *= 2.03; }
                return n / nn + (clouds == 4 ? .07 : 0);
            }
        }
    }

    double Clouds(double x, double y, out C c)
    {
        double t = (Yh - y) / F, dist = 1 / (t + .055), cx = (x - W / 2.0) / F * dist * cloudScale + xOff, cy = dist * cloudScale + variant * 10;
        int oct = clouds == 1 ? 6 : 7;
        double n = CloudN(cx, cy, oct), soft = clouds == 1 ? .30 : clouds == 3 ? .13 : .15, cv = cover - (clouds == 1 ? .02 : clouds == 3 ? .02 : .06);
        double d = Smooth(cv, cv + soft, n);
        c = default; if (d <= 0) return 0;
        double lit = 1;
        if (clouds != 1)
        {
            double sx = Math.Sign(sunX - x) * Math.Min(1, Math.Abs(sunX - x) / (W * .2)), shade = 0;
            for (int i = 1; i <= 3; i++) shade += Math.Max(0, CloudN(cx + sx * .05 * i, cy - .06 * i, 5) - cv);
            lit = Math.Exp(-shade * 2.6) * .75 + .25 * (1 - Smooth(0, .35, n - cv)); if (!dark) lit = .22 + .78 * lit;
        }
        c = C.Lerp(cloudShade, cloud, Math.Clamp(lit, 0, 1));
        if (showSun)
        {
            double dd = Math.Sqrt((x - sunX) * (x - sunX) + (y - sunY) * (y - sunY)) / H;
            c = c + glow * (Math.Exp(-dd / .09) * (1 - d * .7) * (dark ? .55 * moonLit : .4));   // silver lining
        }
        double far = Smooth(.0, .16, t);
        c = C.Lerp(mist, c, .35 + .65 * far);
        return d * (clouds == 1 ? .75 : .96) * (dark ? .85 : 1) * Smooth(-.01, .07, t);
    }

    void Stars()
    {
        if (!dark) return;
        var r = new Random(ns + monitor * 31);
        int count = (int)(W * (long)H / 420 * (1 - .55 * moonLit));
        for (int s = 0; s < count; s++)
        {
            double x = r.NextDouble() * W, y = r.NextDouble() * Yh; double keep = r.NextDouble(), m0 = r.NextDouble(), tint = r.NextDouble();
            double inBand = 0;
            if (band) { double acr = (-(x - bandX) * bandSin + (y - bandY) * bandCos) / bandW; inBand = Math.Exp(-acr * acr); }
            if (keep > .30 + .7 * inBand || !sky[(int)y * W + (int)x]) continue;
            if (showSun && (x - sunX) * (x - sunX) + (y - sunY) * (y - sunY) < sunR * sunR * 5) continue;
            if (style == "Far world" && OnPlanet(x, y)) continue;
            double veil = clouds > 0 && style != "Clouds" ? 1 - Clouds(x, y, out _) : 1; if (heaps) { Heaps(x, y, default, out var hid); veil *= 1 - hid; } if (veil < .25) continue;
            double mag = Math.Pow(m0, 6), u = H / 1440.0;
            var col = C.Lerp(star, tint < .3 ? new C(1, .62, .36) : glow, tint) * (veil * Smooth(1, .75, y / Yh));
            Splat(x, y, (.55 + .85 * mag) * Math.Max(.8, u), col, .25 + 1.3 * mag);
            if (mag > .5) Splat(x, y, (4 + 4 * mag) * u, col, .07 * mag);
        }
    }

    void Splat(double cx, double cy, double sigma, C col, double amount, bool skyOnly = false)
    {
        int r = (int)Math.Ceiling(sigma * 3.2);
        for (int y = Math.Max(0, (int)cy - r); y <= Math.Min(H - 1, (int)cy + r); y++)
            for (int x = Math.Max(0, (int)cx - r); x <= Math.Min(W - 1, (int)cx + r); x++)
            {
                if (skyOnly && !sky[y * W + x]) continue;
                double dx = x - cx, dy = y - cy, w = Math.Exp(-(dx * dx + dy * dy) / (2 * sigma * sigma)) * amount;
                if (w < .004) continue;
                int i = (y * W + x) * 4;
                double q = ((x * 73 + y * 151) % 17) / 17.0 - .5;   // dither wide, faint glows
                for (int k = 0; k < 3; k++)
                {
                    double v = px[i + k] / 255.0, a = (k == 0 ? col.B : k == 1 ? col.G : col.R) * w;
                    px[i + k] = (byte)Math.Clamp((int)Math.Round((v + a * (1 - v * .7)) * 255 + q), 0, 255);
                }
            }
    }

    // planets hanging over the far world
    (double X, double Y, double R, double Tilt, bool Ring, double Hue, double Band)[]? planets;
    void MakePlanets()
    {
        if (!wonderHere)
        {   // the big one hangs over another monitor: a few small, far ones here, each its own
            var o = new Random(ns + 700 + monitor * 37); var few = new List<(double, double, double, double, bool, double, double)>(); int m = 1 + o.Next(3);
            for (int i = 0; i < m; i++) few.Add((R(o, .10, .90) * W, Yh * R(o, .12, .55), (i == 0 ? R(o, .055, .095) : R(o, .014, .035)) * Math.Min(H, W * 1.2), R(o, -.9, .9), false, R(o, -40, 60), R(o, 1, 6)));
            planets = few.ToArray(); return;
        }
        int n = 1 + place.Next(3); var l = new List<(double, double, double, double, bool, double, double)>();
        double big = R(place, .13, .27) * Math.Min(H, W * 1.2);
        double bx = R(loc, .2, .8) * W; if (showSun && Math.Abs(bx - sunX) < big * 1.6) bx = sunX < W / 2.0 ? Math.Max(bx, W * .7) : Math.Min(bx, W * .3);
        l.Add((bx, Yh * R(place, .28, .62), big, R(place, -.6, .6), place.NextDouble() < .65, R(place, -20, 30), R(place, 3, 9)));
        for (int i = 1; i < n; i++) l.Add((R(loc, .06, .94) * W, Yh * R(loc, .12, .6), big * R(place, .10, .26), R(place, -.5, .5), false, R(place, -30, 40), R(place, 1, 5)));
        planets = l.ToArray();
    }
    bool OnPlanet(double x, double y) { foreach (var p in planets!) if ((x - p.X) * (x - p.X) + (y - p.Y) * (y - p.Y) < p.R * p.R * 1.02) return true; return false; }

    C Planets(double x, double y, C c)
    {
        for (int k = planets!.Length - 1; k >= 0; k--)
        {
            var p = planets[k];
            double dx = (x - p.X) / p.R, dy = (y - p.Y) / p.R, d2 = dx * dx + dy * dy;
            if (d2 > 7) continue;
            double ca = Math.Cos(p.Tilt), sa = Math.Sin(p.Tilt), qx = dx * ca + dy * sa, qy = -dx * sa + dy * ca;
            double d = Math.Sqrt(d2), aa = Math.Clamp((1 - d) * p.R + .5, 0, 1);
            C Ring(C c0)
            {
                double rr = Math.Sqrt(qx * qx + qy * qy * 14); if (rr < 1.32 || rr > 2.35) return c0;
                double t = (rr - 1.32) / 1.03, dens = Smooth(0, .04, t) * Smooth(1, .93, t) * (.35 + .65 * Value(t * 26, 1, ns + 33)) * (1 - .9 * Smooth(.03, .012, Math.Abs(t - .62)));
                // the planet's shadow across the ring
                double along = -(qx * Math.Sign(lx)), sh = along > 0 && Math.Abs(qy * 3.74) < 1 ? .25 : 1;
                return C.Lerp(c0, dark ? glow * .62 : C.Lerp(glow, cloudShade, .25), dens * (dark ? .75 : .62) * sh);
            }
            if (p.Ring && qy < 0) c = Ring(c);
            if (aa > 0)
            {
                double nz = Math.Sqrt(Math.Max(0, 1 - d2)), lat = qy, lon = qx / (nz + .4);
                double turb = Fbm(lon * 1.5 + 5, lat * 5, ns + 30 + k + (wonderHere ? 0 : 60 + monitor * 5), 5);
                double bands = Fbm(lat * p.Band + turb * .9, 2, ns + 35 + k + (wonderHere ? 0 : 60 + monitor * 5), 3);
                double lit = Smooth(-.12, .9, dx * lx * .9 - dy * .35 + nz * .28);
                C a = dark ? Hsv(18 + p.Hue * .5, .62, .75) : C.Lerp(top, rockShade, .55), b = dark ? Hsv(36 + p.Hue * .4, .42, .95) : new(1, 1, 1);
                var body = C.Lerp(a, b, Smooth(.3, .7, bands)) * (.9 + .2 * turb);
                if (p.Ring) body = body * (1 - .35 * Smooth(.09, .02, Math.Abs(qy + .16 + .05 * qx * qx)));
                c = C.Lerp(c, C.Lerp(dark ? top : C.Lerp(c, top, .35), body, lit * .9), aa * (dark ? 1 : .92));
                c = c + glow * (Math.Pow(1 - nz, 3) * lit * aa * .16);   // air at the rim
            }
            else if (d < 1.25) c = c + glow * (Math.Exp(-(d - 1) * 14) * .07 * Smooth(-.3, .8, dx * lx - dy * .35));
            if (p.Ring && qy >= 0) c = Ring(c);
        }
        return c;
    }

    // ---------------- noise ----------------

    static byte To8(double v) => (byte)Math.Clamp((int)Math.Round(v * 255), 0, 255);
    static double Smooth(double a, double b, double x) { double t = Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }

    static double Hash(int x, int y, int s)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216.0;
        }
    }

    static double Value(double x, double y, int s)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double fx = x - xi, fy = y - yi, ux = fx * fx * (3 - 2 * fx), uy = fy * fy * (3 - 2 * fy);
        double a = Hash(xi, yi, s), b = Hash(xi + 1, yi, s), c = Hash(xi, yi + 1, s), d = Hash(xi + 1, yi + 1, s);
        return a + (b - a) * ux + (c - a) * uy + (a - b - c + d) * ux * uy;
    }

    static double Fbm(double x, double y, int s, int oct)
    {
        double sum = 0, amp = .5, norm = 0;
        for (int i = 0; i < oct; i++) { sum += amp * Value(x, y, s + i * 31); norm += amp; amp *= .5; (x, y) = (1.6 * x - 1.2 * y, 1.2 * x + 1.6 * y); }
        return sum / norm;
    }

    /// <summary>Noise that goes quiet where it is already steep: ridges and gullies like worn-down mountains.</summary>
    static double Eroded(double x, double y, int s, int oct)
    {
        double sum = 0, amp = .5, gx = 0, gy = 0;
        for (int i = 0; i < oct; i++)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            double fx = x - xi, fy = y - yi, ux = fx * fx * (3 - 2 * fx), uy = fy * fy * (3 - 2 * fy);
            double a = Hash(xi, yi, s), b = Hash(xi + 1, yi, s), c = Hash(xi, yi + 1, s), d = Hash(xi + 1, yi + 1, s), k = a - b - c + d;
            gx += 6 * fx * (1 - fx) * (b - a + k * uy); gy += 6 * fy * (1 - fy) * (c - a + k * ux);
            sum += amp * (a + (b - a) * ux + (c - a) * uy + k * ux * uy) / (1 + gx * gx + gy * gy);
            amp *= .5; s += 31; (x, y) = (1.6 * x - 1.2 * y, 1.2 * x + 1.6 * y);
        }
        return sum;
    }
}
