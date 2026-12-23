using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Brightness;

/// <summary>Paints a new pair of wallpapers every day: a light, blue one for the day and a dark one with no blue
/// for the night. Each monitor gets its own picture at its exact size and orientation, in the same style and
/// colors so they match. Four styles rotate (mountain ridges, dunes, clouds, soft color fields); the date picks
/// the style, colors and shapes, so every day is different.</summary>
static class WallpaperMaker
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Daily wallpapers");
    public static readonly string[] Styles = { "Ridges", "Lake", "Dunes", "Clouds", "Color fields" };
    static readonly object gate = new();

    public sealed record Mon(string Id, int X, int Y, int W, int H);

    /// <summary>Monitors as the wallpaper interface sees them (call on an STA thread).</summary>
    public static List<Mon> Monitors()
    {
        var list = new List<Mon>();
        var dw = (IDesktopWallpaper)new DesktopWallpaperClass();
        try
        {
            uint n = dw.GetMonitorDevicePathCount();
            for (uint i = 0; i < n; i++)
            {
                var id = dw.GetMonitorDevicePathAt(i);
                try { dw.GetMonitorRECT(id, out var r); if (r.R > r.L && r.B > r.T) list.Add(new(id, r.L, r.T, r.R - r.L, r.B - r.T)); }
                catch { /* monitor that's off */ }
            }
        }
        finally { Marshal.ReleaseComObject(dw); }
        return list.OrderBy(m => m.X).ThenBy(m => m.Y).ToList();
    }

    /// <summary>The night of the 14th lasts until the morning of the 15th.</summary>
    public static DateTime PictureDate(bool dark, DateTime now) => dark && now.Hour < 12 ? now.Date.AddDays(-1) : now.Date;

    public static string Style(DateTime date, int reroll) => Styles[(int)(((long)Day(date) + reroll) % Styles.Length)];

    static string Slot(DateTime date, bool dark, int reroll) => $"{date:yyyy-MM-dd} {(dark ? "night" : "day")}{(reroll > 0 ? $" v{reroll + 1}" : "")}";

    /// <summary>.png = painted here, .jpg = a photo or painting from online.</summary>
    static string FileFor(DateTime date, bool dark, int reroll, int index, Mon m, string ext) =>
        Path.Combine(Folder, $"{Slot(date, dark, reroll)} - {index + 1} ({m.W}x{m.H}){ext}");

    /// <summary>Monitor id to picture file; makes the ones that don't exist yet. With online on, each monitor gets a
    /// photo or painting; if that can't be had right now (no network), a painted one stands in and online is
    /// tried again on a later call, once RetryDue.</summary>
    public static Dictionary<string, string> Ensure(DateTime date, bool dark, int reroll, List<Mon> mons, bool online)
    {
        var map = new Dictionary<string, string>();
        lock (gate)
        {
            Directory.CreateDirectory(Folder);
            for (int i = 0; i < mons.Count; i++)
            {
                var png = FileFor(date, dark, reroll, i, mons[i], ".png");
                var jpg = FileFor(date, dark, reroll, i, mons[i], ".jpg");
                if (online)
                {
                    if (File.Exists(jpg)) { map[mons[i].Id] = jpg; continue; }
                    if ((!File.Exists(png) || RetryDue) && OnlineWallpaper.Make(date, dark, reroll, i, mons[i].W, mons[i].H, jpg)) { map[mons[i].Id] = jpg; continue; }
                }
                if (!File.Exists(png))
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    Save(Paint(date, dark, reroll, i, mons[i].W, mons[i].H), mons[i].W, mons[i].H, png);
                    Log.Write($"wallpaper: painted {Path.GetFileName(png)} ({Style(date, reroll)}) in {sw.ElapsedMilliseconds} ms");
                }
                map[mons[i].Id] = png;
            }
            if (online && map.Values.All(f => f.EndsWith(".jpg"))) OnlineWallpaper.ClearFailure();
            Cleanup();
        }
        return map;
    }

    /// <summary>A download failed a while ago: worth trying online again.</summary>
    public static bool RetryDue => OnlineWallpaper.RetryDue;

    /// <summary>The slot's files that exist (for the panel's previews), online ones first when online is on.</summary>
    public static List<string> Existing(DateTime date, bool dark, int reroll, bool online)
    {
        if (!Directory.Exists(Folder)) return new();
        var all = Directory.GetFiles(Folder, $"{Slot(date, dark, reroll)} - *.*").Where(f => f.EndsWith(".png") || f.EndsWith(".jpg"));
        return all.GroupBy(f => Path.GetFileNameWithoutExtension(f))
                  .Select(g => g.OrderBy(f => f.EndsWith(".jpg") == online ? 0 : 1).First())
                  .OrderBy(f => f).ToList();
    }

    /// <summary>For testing: a few days of online picks into a folder, without marking them used.</summary>
    public static void OnlineSamples(string dir, int days, int w, int h)
    {
        Directory.CreateDirectory(dir);
        for (int d = 0; d < days; d++)
            foreach (var dark in new[] { false, true })
            {
                var date = DateTime.Today.AddDays(d);
                var f = Path.Combine(dir, $"{d} {(dark ? "night" : "day")} {w}x{h}.jpg");
                if (!OnlineWallpaper.Make(date, dark, 0, w > h ? 1 : 0, w, h, f, remember: false)) Log.Write($"samples: none for {f}");
            }
    }

    /// <summary>For testing: a few days of pictures, small, into a folder.</summary>
    public static void Samples(string dir, int days, int w, int h)
    {
        Directory.CreateDirectory(dir);
        for (int d = 0; d < days; d++)
            foreach (var dark in new[] { false, true })
            {
                var date = DateTime.Today.AddDays(d);
                Save(Paint(date, dark, 0, 0, w, h), w, h, Path.Combine(dir, $"{d} {(dark ? "night" : "day")} {Style(date, 0)} {w}x{h}.png"));
            }
    }

    /// <summary>Keeps two weeks of pictures. Anything you move into a subfolder (say "Keep") is left alone.</summary>
    static void Cleanup()
    {
        var cutoff = DateTime.Today.AddDays(-14);
        foreach (var f in Directory.GetFiles(Folder, "*.*").Where(f => f.EndsWith(".png") || f.EndsWith(".jpg")))
        {
            var name = Path.GetFileName(f);
            if (name.Length >= 10 && DateTime.TryParseExact(name[..10], "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var d) && d < cutoff)
                try { File.Delete(f); } catch { }
        }
    }

    static void Save(byte[] px, int w, int h, string path)
    {
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
        var tmp = path + ".tmp";
        using (var fs = File.Create(tmp)) enc.Save(fs);
        File.Move(tmp, path, true);
    }

    // ---------------- painting ----------------

    struct C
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
        h = ((h % 360) + 360) % 360 / 60; int i = (int)h; double f = h - i, p = v * (1 - s), q = v * (1 - s * f), t = v * (1 - s * (1 - f));
        return i switch { 0 => new(v, t, p), 1 => new(q, v, p), 2 => new(p, v, t), 3 => new(p, q, v), 4 => new(t, p, v), _ => new(v, p, q) };
    }

    sealed class Palette
    {
        public C Top, Horizon, Far, Near, Glow, Cloud, CloudShade, Star, Mist, Water, Band, Bird;
        public C[] Fields = Array.Empty<C>();
    }

    static Palette Colors(bool dark, Random r)
    {
        double R(double a, double b) => a + r.NextDouble() * (b - a);
        if (!dark)
        {
            // Light and blue: pale sky, soft blue layers; sometimes a hint of teal or periwinkle.
            double hue = R(198, 222), hue2 = hue + R(-14, 18);
            return new Palette
            {
                Top = Hsv(hue, R(.42, .62), R(.80, .92)),
                Horizon = Hsv(hue2, R(.08, .18), R(.95, 1)),
                Far = Hsv(hue2, R(.16, .26), R(.86, .93)),
                Near = Hsv(hue + R(-4, 6), R(.48, .64), R(.50, .64)),
                Glow = Hsv(hue2, .04, 1),
                Cloud = Hsv(hue, .03, 1),
                CloudShade = Hsv(hue, R(.15, .25), R(.78, .86)),
                Star = new(1, 1, 1),
                Mist = Hsv(hue2, R(.05, .10), R(.96, 1)),
                Water = Hsv(hue, R(.38, .52), R(.62, .74)),
                Band = new(0, 0, 0),
                Bird = Hsv(hue, R(.35, .5), R(.30, .40)),
                Fields = new[] { Hsv(hue, R(.50, .68), R(.72, .85)), Hsv(hue2, R(.10, .20), R(.95, 1)), Hsv(hue + R(-28, -12), R(.30, .50), R(.82, .94)),
                                 Hsv(hue + R(10, 24), R(.40, .60), R(.70, .84)), Hsv(hue - R(2, 8), R(.65, .80), R(.58, .70)), Hsv(hue, .05, .99) },
            };
        }
        // Dark with no blue: ember, umber, maroon or warm charcoal.
        double h = R(4, 36), sat = r.NextDouble() < .25 ? R(.12, .25) : R(.45, .75);
        return new Palette
        {
            Top = Hsv(h, sat * .6, R(.03, .05)),
            Horizon = Hsv(h + R(0, 8), sat, R(.24, .32)),
            Far = Hsv(h + R(0, 6), sat * .85, R(.17, .21)),
            Near = Hsv(h, sat * .5, R(.03, .045)),
            Glow = Hsv(h + R(10, 18), R(.35, .55), R(.80, .92)),
            Cloud = Hsv(h + 6, sat * .8, R(.22, .30)),
            CloudShade = Hsv(h, sat * .6, R(.05, .08)),
            Star = Hsv(R(28, 40), R(.06, .16), 1),
            Mist = Hsv(h + 4, sat * .8, R(.17, .23)),
            Water = Hsv(h, sat * .6, R(.035, .055)),
            Band = Hsv(h + R(10, 18), R(.25, .40), R(.10, .15)),
            Bird = new(0, 0, 0),
            Fields = new[] { Hsv(h, Math.Max(sat, .55), R(.16, .24)), Hsv(h + R(8, 16), Math.Max(sat, .6), R(.24, .34)), Hsv(h - R(2, 8), sat * .7, R(.05, .08)),
                             Hsv(h + R(18, 28), Math.Max(sat, .5), R(.18, .26)), Hsv(h, sat * .4, .025), Hsv(h - R(6, 12), Math.Max(sat, .6), R(.12, .18)) },
        };
    }

    static byte[] Paint(DateTime date, bool dark, int reroll, int monitor, int W, int H)
    {
        int seed = unchecked(Day(date) * 7919 + (dark ? 104729 : 0) + reroll * 15485863);   // same picture every time for the same day
        var rnd = new Random(seed);
        var pal = Colors(dark, rnd);
        string style = Style(date, reroll);
        var px = new byte[W * H * 4];
        double U = H, A = W / U;                        // one unit = screen height; A = width in units
        bool portrait = H > W;
        double xOff = monitor * 3.7 + rnd.NextDouble() * 50;   // each monitor sees a different stretch of the same land
        int ns = seed;
        double R(double a, double b) => a + rnd.NextDouble() * (b - a);

        bool land = style is "Ridges" or "Dunes" or "Lake";
        bool lake = style == "Lake";
        double water = lake ? (portrait ? R(.62, .70) : R(.60, .68)) : 9;
        double horizon = lake ? water - R(.10, .16) : portrait ? R(.56, .66) : R(.50, .62);

        // sun by day, moon at night
        double sunU = R(.18, .82) * A, sunV = lake ? R(.14, Math.Max(.18, horizon - .16)) : portrait ? R(.20, .38) : R(.14, .32);
        bool showSun = style != "Color fields" && rnd.NextDouble() < (dark ? .65 : .75);
        double sunR = dark ? R(.018, .03) : R(.012, .02);

        // a faint warm band of stars on some nights
        bool band = dark && style != "Color fields" && rnd.NextDouble() < .55;
        double bandAng = R(-1.1, 1.1), bandU = R(.2, .8) * A, bandV = R(.12, .32), bandW = R(.06, .11);
        double bcos = Math.Cos(bandAng), bsin = Math.Sin(bandAng);

        // land layers, far (0) to near
        int layers = style == "Ridges" ? 5 + rnd.Next(3) : lake ? 3 + rnd.Next(2) : 4 + rnd.Next(2);
        var lay = new (double Base, double Amp, double Freq, double Off, C Col, double Mist, double T)[layers];
        for (int k = 0; k < layers; k++)
        {
            double t = layers == 1 ? 1 : k / (layers - 1.0);
            double bottom = lake ? water - .01 : 1.04;
            lay[k] = (horizon + (bottom - horizon) * Math.Pow(t, 1.2) * (lake ? .92 : .8),
                      (style == "Dunes" ? .07 : lake ? .12 : .17) * (1 - .4 * t) * R(.7, 1.3),
                      style == "Dunes" ? .9 + k * .5 : 1.2 + k * .7, R(0, 1000),
                      C.Lerp(pal.Far, pal.Near, Math.Pow(t, dark ? 1.3 : .85)),
                      (1 - t) * (dark ? .45 : .65), t);
        }
        double lightDir = sunU < A / 2 ? 1 : -1;
        var tops = new double[land ? layers : 0, W];
        var lights = new double[land ? layers : 0, W];
        if (land)
        {
            for (int k = 0; k < layers; k++)
                for (int x = 0; x < W; x++)
                {
                    var L = lay[k]; double gx = x / U + xOff;
                    tops[k, x] = L.Base - L.Amp * Profile(style, gx * L.Freq + L.Off, ns + k, L.T);
                    if (style == "Dunes")
                    {
                        double e = .002;
                        double slope = (Profile(style, (gx + e) * L.Freq + L.Off, ns + k, L.T) - Profile(style, (gx - e) * L.Freq + L.Off, ns + k, L.T)) / (2 * e) * L.Amp;
                        lights[k, x] = Smooth(-.35, .35, slope * lightDir);
                    }
                }
            // forests: pine silhouettes along the nearest one or two ridges, in patches
            if (style != "Dunes")
                for (int k = layers - 1; k >= Math.Max(1, layers - 2); k--)
                {
                    double sc = k == layers - 1 ? 1 : .55;
                    var trees = new double[W];
                    double u0 = 0;
                    while (u0 < A)
                    {
                        u0 += R(.003, .009) * sc;
                        if (Fbm((u0 + xOff) * 2.5, k * 3.1, ns + 90 + k, 3) < .47) continue;   // clearings
                        double hw = R(.0028, .005) * sc, th = R(.014, .034) * sc;
                        int x0 = (int)((u0 - hw) * U), x1 = (int)((u0 + hw) * U);
                        for (int x = Math.Max(0, x0); x <= Math.Min(W - 1, x1); x++)
                        {
                            double d = Math.Abs(x / U - u0) / hw;
                            // a pine: a narrow cone with a few stepped tiers
                            double cone = th * (1 - d);
                            double tiers = 1 - .18 * ((cone / th * 4) % 1) * d;
                            trees[x] = Math.Max(trees[x], cone * tiers);
                        }
                    }
                    for (int x = 0; x < W; x++) tops[k, x] -= trees[x];
                }
        }

        double cover = (dark ? .44 : .50) + R(0, .14);
        int nf = 5 + rnd.Next(3);
        var fields = Enumerable.Range(0, nf).Select(i => (X: R(0, 1) * A, Y: R(0, 1), R: R(.22, .57), Col: pal.Fields[i % pal.Fields.Length])).ToArray();
        double sheenAng = R(-.8, .8), sheenPos = R(.2, .8);

        double CloudDensity(double u, double v, out double lit)
        {
            double persp = 1 + Math.Max(0, v - .2) * 2.2;   // flatter toward the horizon
            double px_ = (u + xOff) * 1.4, py = v * 3.2 * persp;
            double qx = Fbm(px_, py, ns + 60, 4), qy = Fbm(px_ + 5.2, py + 1.3, ns + 61, 4);
            double n = Fbm(px_ + 1.7 * qx, py + 1.7 * qy, ns + 62, 7);
            double dens = Smooth(cover, cover + .2, n) * (1 - Math.Max(0, v - .75) * 2);
            lit = 1;
            if (dens <= 0) return 0;
            double lx = sunU - u, ly = sunV - v, ll = Math.Sqrt(lx * lx + ly * ly) + 1e-6;
            double n2 = Fbm(px_ + 1.7 * qx + lx / ll * .03, py + 1.7 * qy + ly / ll * .03 * 3.2 * persp, ns + 62, 7);
            lit = Math.Clamp(.62 - (n2 - n) * 9, 0, 1);   // denser toward the sun = in shadow
            return dens;
        }

        C SkyAt(double u, double v)
        {
            if (style == "Color fields")
            {
                C sum = new(0, 0, 0); double wsum = 0;
                double wu = u + (Fbm((u + xOff) * 1.3, v * 1.3, ns + 5, 4) - .5) * .35, wv = v + (Fbm((u + xOff) * 1.3 + 7, v * 1.3, ns + 6, 4) - .5) * .35;   // swirl
                foreach (var f in fields)
                {
                    double dx = wu - f.X, dy = wv - f.Y, w = Math.Pow(Math.Exp(-(dx * dx + dy * dy) / (f.R * f.R)), 1.5) + 1e-6;
                    sum = sum + f.Col * w; wsum += w;
                }
                var fc = sum * (1 / wsum);
                // a soft sheen across, and fine silky streaks
                double across = (u / A - sheenPos) * Math.Cos(sheenAng) + (v - .5) * Math.Sin(sheenAng);
                fc = fc + pal.Glow * (Math.Exp(-across * across / .02) * (dark ? .03 : .07));
                fc = fc * (1 + (Fbm(wu * 3 + xOff, wv * 30, ns + 7, 4) - .5) * (dark ? .10 : .05));
                return fc;
            }
            double skyEnd = land ? horizon + .06 : 1;
            C c = C.Lerp(pal.Top, pal.Horizon, Math.Pow(Math.Clamp(v / skyEnd, 0, 1), dark ? 1.7 : 1.25));
            if (band)
            {
                double du = u - bandU, dv = v - bandV, acr = -du * bsin + dv * bcos, alg = du * bcos + dv * bsin;
                double b = Math.Exp(-acr * acr / (bandW * bandW));
                if (b > .01)
                {
                    double glowN = Fbm(alg * 6 + 11, acr * 14, ns + 40, 5);
                    double lane = 1 - .75 * Smooth(.48, .68, Fbm(alg * 5 + 3, acr * 11, ns + 41, 5)) * Math.Exp(-acr * acr / (bandW * bandW * .3));
                    c = c + pal.Band * (b * (.3 + .7 * glowN) * lane);
                }
            }
            if (showSun)
            {
                double dx = u - sunU, dy = v - sunV, d2 = dx * dx + dy * dy, d = Math.Sqrt(d2);
                if (!dark)
                {
                    c = c + pal.Glow * (Math.Exp(-d2 / (2 * .13 * .13)) * .14 + Math.Exp(-d2 / (2 * .03 * .03)) * .18);
                    if (d < sunR + 1 / U) c = C.Lerp(c, pal.Glow, Math.Clamp((sunR - d) * U + .5, 0, 1) * .9);
                }
                else
                {
                    c = c + pal.Glow * (Math.Exp(-d2 / (2 * .07 * .07)) * .05 + Math.Exp(-d2 / (2 * .028 * .028)) * .06);
                    if (d < sunR + 1 / U)
                    {
                        double limb = Math.Sqrt(Math.Max(0, 1 - d2 / (sunR * sunR)));
                        double craters = .84 + .16 * Fbm(dx * 70, dy * 70, ns + 50, 4) - .16 * Smooth(.55, .7, Fbm(dx * 28 + 9, dy * 28, ns + 51, 3));
                        c = C.Lerp(c, pal.Glow * ((.72 + .28 * limb) * craters), Math.Clamp((sunR - d) * U + .5, 0, 1));
                    }
                }
            }
            if (style == "Clouds")
            {
                double dens = CloudDensity(u, v, out var lit);
                if (dens > 0)
                {
                    var cc = C.Lerp(pal.CloudShade, pal.Cloud, lit);
                    if (showSun) { double dx = u - sunU, dy = v - sunV; cc = cc + pal.Glow * (Math.Exp(-(dx * dx + dy * dy) / (2 * .09 * .09)) * (1 - dens) * (dark ? .25 : .5)); }   // bright edges near the sun
                    c = C.Lerp(c, cc, dens * (dark ? .8 : .95));
                }
            }
            else if (!dark && land)
            {
                double st = Smooth(.55, .76, Fbm((u + xOff) * .9, v * 9, ns + 3, 6)) * Smooth(horizon, horizon * .45, v);
                c = C.Lerp(c, pal.Cloud, st * .55);
            }
            return c;
        }

        C LayerColor(int k, int x, double u, double v, double depth)
        {
            var L = lay[k]; C col = L.Col;
            if (style == "Dunes")
            {
                double l = lights[k, x];
                col = C.Lerp(col * (dark ? .68 : .8), C.Lerp(col, pal.Horizon, dark ? .25 : .45), l);
                // wind ripples across the sand
                double rip = Math.Sin((u + xOff) * 260 * (1 + L.T) + Fbm((u + xOff) * 6, v * 6, ns + 75 + k, 3) * 30 + v * 120);
                col = col * (1 + rip * (dark ? .025 : .02) * L.T);
            }
            else
            {
                // rock texture on the nearer ridges
                double rock = Fbm((u + xOff) * 30 * (1 + L.T), v * 45, ns + 70 + k, 4) - .5;
                col = col * (1 + rock * .10 * L.T);
            }
            // mist settling into the low parts of each layer
            col = C.Lerp(col, pal.Mist, L.Mist * Smooth(0, .07 + .12 * L.T, depth));
            return col;
        }

        C Cover(int k, int x, double u, double v)
        {
            for (; k >= 0; k--)
            {
                double top = tops[k, x], d = (v - top) * U;
                if (d >= .5) return LayerColor(k, x, u, v, v - top);
                if (d > -.5) return C.Lerp(Cover(k - 1, x, u, v), LayerColor(k, x, u, v, Math.Max(0, v - top)), d + .5);   // smooth edge
            }
            return SkyAt(u, v);
        }

        C Above(int x, double u, double v) => land ? Cover(layers - 1, x, u, v) : SkyAt(u, v);

        Parallel.For(0, H, y =>
        {
            var hrand = new Random(seed ^ (y * 7919));
            double v = y / U;
            for (int x = 0; x < W; x++)
            {
                double u = x / U;
                C c;
                if (lake && v > water)
                {
                    double dv = v - water, kk = dv / (1 - water);
                    double ripple = (Fbm((u + xOff) * 3, dv * 90 / (.2 + kk), ns + 80, 3) - .5) * .014 * (.25 + kk * 2.2);
                    double mu = u + ripple, mv = water - dv * .9;
                    int mx = Math.Clamp((int)(mu * U), 0, W - 1);
                    c = C.Lerp(Above(mx, mu, mv), pal.Water, .2 + .45 * kk) * (dark ? .82 : .92);
                    double sh = Smooth(.58, .72, Fbm((u + xOff) * 1.6, dv * 170 / (.3 + kk), ns + 81, 3));
                    c = c + pal.Glow * (sh * (dark ? .025 : .06) * (1 - kk * .6));
                    if (showSun) { double w = .012 + dv * .3; c = c + pal.Glow * (Math.Exp(-(u - sunU) * (u - sunU) / (w * w)) * sh * (dark ? .3 : .35)); }
                    c = c * (1 - .25 * Math.Exp(-dv * U / 3));   // thin dark line where land meets water
                }
                else c = Above(x, u, v);

                // gentle vignette, stronger at night
                double vx = (u / A - .5) * 2, vy = (v - .5) * 2;
                c = c * (1 - (dark ? .22 : .06) * Smooth(.35, 1.6, vx * vx * .7 + vy * vy * .8));

                // grain + dither so gradients don't band
                double g = (hrand.NextDouble() - .5) * (dark ? 1.6 : 2.2) / 255;
                int i = (y * W + x) * 4;
                px[i] = To8(c.B + g); px[i + 1] = To8(c.G + g); px[i + 2] = To8(c.R + g); px[i + 3] = 255;
            }
        });

        bool InSky(double u, double v, int x)
        {
            if (lake && v > water - 2 / U) return false;
            if (land && v >= tops[0, x] - 3 / U) return false;
            if (style == "Clouds" && CloudDensity(u, v, out _) > .08) return false;
            if (showSun) { double dx = u - sunU, dy = v - sunV; if (dx * dx + dy * dy < (sunR * 3) * (sunR * 3)) return false; }
            return true;
        }

        void Splat(double cx, double cy, double sigma, C col, double amount, bool darken)
        {
            int r = (int)Math.Ceiling(sigma * 3);
            for (int yy = (int)cy - r; yy <= (int)cy + r; yy++)
                for (int xx = (int)cx - r; xx <= (int)cx + r; xx++)
                {
                    if (xx < 0 || yy < 0 || xx >= W || yy >= H) continue;
                    double dx = xx - cx, dy = yy - cy, w = Math.Exp(-(dx * dx + dy * dy) / (2 * sigma * sigma)) * amount;
                    if (w < .003) continue;
                    int i = (yy * W + xx) * 4;
                    if (darken)
                    {
                        px[i] = To8(px[i] / 255.0 + (col.B - px[i] / 255.0) * Math.Min(1, w));
                        px[i + 1] = To8(px[i + 1] / 255.0 + (col.G - px[i + 1] / 255.0) * Math.Min(1, w));
                        px[i + 2] = To8(px[i + 2] / 255.0 + (col.R - px[i + 2] / 255.0) * Math.Min(1, w));
                    }
                    else { px[i] = To8(px[i] / 255.0 + col.B * w); px[i + 1] = To8(px[i + 1] / 255.0 + col.G * w); px[i + 2] = To8(px[i + 2] / 255.0 + col.R * w); }
                }
        }

        // stars: many faint, a few bright with a soft halo; more of them inside the star band
        if (dark && style != "Color fields")
        {
            int count = (int)(W * H / 900.0);
            for (int s = 0; s < count; s++)
            {
                int sx = rnd.Next(W), sy = rnd.Next(H);
                double v = sy / U, u = sx / U;
                double inBand = 0;
                if (band) { double du = u - bandU, dv = v - bandV, acr = -du * bsin + dv * bcos; inBand = Math.Exp(-acr * acr / (bandW * bandW)); }
                if (rnd.NextDouble() > .3 + .7 * inBand) continue;
                if (!InSky(u, v, sx)) continue;
                double mag = Math.Pow(rnd.NextDouble(), 5) * (1 - v * .5);
                var col = C.Lerp(pal.Star, pal.Glow, rnd.NextDouble() * .5);
                Splat(sx, sy, .55 + 1.1 * mag, col, .35 + 1.2 * mag, false);
                if (mag > .45) Splat(sx, sy, 3.5 + 3 * mag, col, .05 * mag, false);
            }
        }

        // a few birds on some days
        if (!dark && style != "Color fields" && rnd.NextDouble() < .45)
        {
            int n = 3 + rnd.Next(6);
            double cu = R(.15, .85) * A, cv = R(.12, Math.Max(.14, (land ? horizon : .6) - .15));
            for (int b = 0; b < n; b++)
            {
                double bu = cu + R(-.08, .08), bv = cv + R(-.04, .04), size = R(.006, .011), flap = R(.25, .6);
                if (!InSky(bu, bv, Math.Clamp((int)(bu * U), 0, W - 1))) continue;
                for (int side = -1; side <= 1; side += 2)
                    for (double t = 0; t <= 1; t += .04)
                    {
                        double wx = bu + side * size * t, wy = bv - size * flap * Math.Sin(Math.PI * t * .9) + size * .15 * t;
                        Splat(wx * U, wy * U, .7, pal.Bird, .55, true);
                    }
            }
        }
        return px;
    }

    static double Profile(string style, double x, int s, double t) => style == "Dunes"
        ? .5 + .32 * Math.Sin(x * 2.1 + s % 7) + .18 * Math.Sin(x * 4.7 + s % 5) + .25 * (Fbm(x * .8, .5, s, 3) - .5)   // smooth swells
        : .55 * Fbm(x * .6, .3, s + 5, 3)                                                                                 // broad shape
          + .45 * (1 - Math.Abs(2 * Fbm(x, .5, s, 6) - 1)) * (.55 + .45 * t)                                              // sharp peaks
          + .12 * (Fbm(x * 5, 1.5, s + 9, 4) - .5) * (.3 + t);                                                             // fine crags

    static int Day(DateTime d) => (int)(d.Date.Ticks / TimeSpan.TicksPerDay);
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
        double sum = 0, amp = .5, f = 1, norm = 0;
        for (int i = 0; i < oct; i++) { sum += amp * Value(x * f, y * f, s + i * 31); norm += amp; amp *= .5; f *= 2; }
        return sum / norm;
    }

    // ---- Windows wallpaper interface ----

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId, out Rect r);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
    }
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int L, T, R, B; }
    [ComImport, Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")] internal class DesktopWallpaperClass { }
}
