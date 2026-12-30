using GD = System.Drawing;
using G2 = System.Drawing.Drawing2D;
namespace Brightness;

/// <summary>Stories: pictures with one idea that everything in them serves. An event that fills the whole picture, or a strange
/// thing (PainterThings) staged in one of several ways. They use the same land, sky and models as every other picture.</summary>
sealed partial class Painter
{
    static double Cell(double x, double y, int s, out double id)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y); double best = 9; id = 0;
        for (int j = -1; j <= 1; j++) for (int i = -1; i <= 1; i++) { int a = ix + i, b = iy + j; double dx = a + .15 + .7 * Hash(a, b, s) - x, dy = b + .15 + .7 * Hash(a, b, s + 1) - y, d = dx * dx + dy * dy; if (d < best) { best = d; id = Hash(a, b, s + 2); } }
        return Math.Sqrt(best);
    }
    /// <summary>Weather and light for the story.</summary>
    void Stage()
    {
        switch (tale)
        {
            case "storm": clouds = 4; cover = .40; heaps = false; band = false; showSun = false; lowMist = 0; fogDist = 40; break;
            case "moon": showSun = true; moonPhase = .5; moonLit = 1; sunR = Math.Min(H * .37, W * .44) * R(place, .8, 1); sunX = W * R(loc, .42, .60); sunY = Yh - H * .02 - (style is "Mountains" or "Lake" or "Canyon" ? sunR * (style == "Canyon" ? .95 : .62) : 0); clouds = Math.Min(clouds, 1); heaps = false; band = false; break;
            case "lanterns": heaps = false; clouds = 0; showSun = false; band = true; bandY = Yh * .4; moonLit = Math.Max(moonLit, .6); break;
            case "balloons": case "whale": case "adrift": clouds = Math.Min(clouds, 2); heaps = false; break;
        }
        if (stage is "hover" or "colossus") heaps = false;
        if (plot != null) { lowMist *= .4; if (clouds == 4) clouds = 2; }
    }
    void StormLight() { Parallel.For(0, W * H, k => Set(k, At(k % W, k / W) * (k / W < Yh ? .55 : .80))); Bolt(); }

    /// <summary>What happens once the place itself is there.</summary>
    void Tell()
    {
        TellPlot();
        switch (tale) { case "balloons": ManyBalloons(); break; case "whale": Whale(1); break; case "storm": Lighthouse(1); Glints(); Rain(); break; case "moon": Hill(); break; }
        if (thing == "" || tale == "moon") return;
        switch (stage) { case "avenue": Avenue(); break; case "circle": Circle(); break; case "scatter": Scatter(); break; case "close": Close(); break; case "drowned": Drowned(); break; case "adrift": Adrift(); break; case "hover": Hover(); break; }
        Lamps();
    }

    // ---- strange things, staged ----

    /// <summary>Puts one down. s: pixels to its unit.</summary>
    void Put3(Thing t, double x, double y, double s, double yaw = 0, double roll = 0, double haze = 0, double foot = 0, Func<int, bool>? hidden = null, bool stands = true, double pitch = .10)
    {
        if (s < 3) return; double own = stage is "adrift" or "hover" ? .34 : stage == "drowned" ? .42 : .26; Func<V3, V3, int, Skin> skin = !dark || tale == "moon" ? t.Skin : (p, n, m) => { var k = t.Skin(p, n, m); return k with { Glow = Math.Max(k.Glow, own) }; };   // enough of its own light to be seen at night
        var to = Sculpt(x, y, s, t.Lo, t.Hi, t.Map, skin, yaw: yaw, pitch: pitch, roll: roll, haze: haze, hazeFoot: foot, hidden: hidden, ground: stands);
        foreach (var (at, size) in t.Lamps)
        {
            if (!dark && size < .2) continue; var p = to(at); int k = Math.Clamp((int)p.Y, 0, H - 1) * W + Math.Clamp((int)p.X, 0, W - 1); if (hidden != null && hidden(k)) continue;
            double a = (dark ? .34 : .10) * (1 - haze); Splat(p.X, p.Y, s * size * .9, Shine, a); if (dark) { Splat(p.X, p.Y, s * size * 2.6, Shine, a * .30); if (stands) { var g = to(new(at.X, 0, t.Lo.Z - .25)); Splat(g.X, g.Y, s * size * 1.3, Shine, .16 * (1 - haze)); } }
        }
        if (thing == "teacup" && stands) for (int i = 0; i < 60; i++) { double q = i / 60.0; Splat(x + Math.Sin(q * 6 + x) * s * .16 * (.3 + q), y - s * (.72 + .9 * q), s * (.05 + .13 * q), dark ? cloud : white, .055 * (1 - q)); }
    }
    /// <summary>What stands in front of something this far away. slack: how far its own foot reaches toward us.</summary>
    Func<int, bool> Behind(double z, double slack) => k => z1[k] > 0 && z1[k] < z - slack || front != null && front[k] > 0 && front[k] < z;
    double SizeAt(double world, double z) => world / z * F;
    /// <summary>One on the ground at a point of the world.</summary>
    void Ground3(Thing t, double wx, double z, double world, double yaw, double roll = 0)
    {
        double h = Height(wx, z, 8); if (h <= waterLevel + .015) return; var (x, y) = Seen(wx, h, z); double s = SizeAt(world, z); if (x < -s || x > W + s) return;
        Put3(t, x, y + s * .012, s, yaw, roll, FogAt(z, .3), 0, Behind(z, world * .45), pitch: Math.Clamp((camH - h) / z * .8, .05, .30));
    }
    int Looks => ns % 9973;

    /// <summary>One, taller than the hills, a long way off.</summary>
    void Colossus()
    {
        if (stage != "colossus") return; bool open = style is "Dunes" or "Far world" or "Sea of clouds"; double zg = open ? 9 : 13, foot = Math.Min(Yh + camH / zg * F * .6, Yh + H * .035), x = 0, low = -1;
        for (int i = 0; i < 9; i++) { double c = R(loc, .24, .76) * W, sum = 0; for (int j = -4; j <= 4; j++) { int cx = (int)Math.Clamp(c + j * H * .025, 0, W - 1), yy = 0; while (yy < H - 1 && !(z1[yy * W + cx] > 0 && z1[yy * W + cx] < zg)) yy++; sum += yy; } if (sum > low) { low = sum; x = c; } }   // where the skyline is lowest
         int n = thing is "bones" or "teacup" or "watch" ? 1 : 1 + (int)(Hash(ns, 3, 71) * 1.7);
        for (int i = n - 1; i >= 0; i--)
        {   // sometimes a second, farther still
            double far = zg * (1 + i * .9), h = Math.Min(Math.Min(H, W * 1.25) * R(place, .50, .66) / (1 + i * .8), foot * .93), xx = i == 0 ? x : x + (x < W / 2.0 ? 1 : -1) * W * R(loc, .28, .42); if (i == 0) { var tops = new List<int>(); for (int c = (int)(xx - h * .2); c < xx + h * .2; c += 8) { int yy = 0; while (yy < H - 1 && (c < 0 || c >= W || z1[yy * W + c] == 0 || z1[yy * W + c] >= far)) yy++; tops.Add(yy); } tops.Sort(); foot = Math.Min(foot, tops[tops.Count / 2] + h * .22); h = Math.Min(h, foot * .95); }   // the hills hide only its foot
            if (thing is "teacup" or "bones") h *= thing == "bones" ? .55 : .8;
            Put3(Make(thing, Looks + i), xx, foot, h, R(place, -.45, .45), (thing is "head" or "watch" or "obelisk" or "umbrella" ? 1 : .3) * R(place, -.16, .16), (dark ? .12 : .20) + .22 * i, dark ? .45 : .60, k => z1[k] > 0 && z1[k] < far, false, -.04);
        }
        Lamps();
    }

    /// <summary>Two rows of them, leading away.</summary>
    void Avenue()
    {
        double aim = R(loc, -.10, .10), gap = R(place, .50, .72), size = R(place, .62, .85); var l = new List<(double X, double Z, int S)>(); for (int i = 0; i < 9; i++) { double z = 1.75 * Math.Pow(1.30, i); l.Add((aim * z - gap, z, -1)); l.Add((aim * z + gap, z, 1)); } int k = 0;
        foreach (var q in l.OrderByDescending(q => q.Z)) { k++; Ground3(Make(thing, Looks + (thing is "column" or "chess" or "umbrella" ? k : 0)), q.X, q.Z, size, q.S * -.35, thing is "column" or "obelisk" && Hash(k, ns, 72) < .15 ? .10 * q.S : 0); }
        if (Hash(ns, 4, 73) < .55) { var end = thing is "door" or "orb" ? "obelisk" : Hash(ns, 5, 73) < .5 ? "door" : "orb"; Ground3(Make(end, Looks), aim * 6, 6, end == "orb" ? 1.0 : 1.5, 0); }   // and something at the end of it
    }

    /// <summary>A ring of them, with something in the middle.</summary>
    void Circle()
    {
        double zc = 0, xc = 0, best = 9, rad = R(place, .85, 1.15), size = R(place, .42, .60);
        for (int i = 0; i < 260; i++) { double z = R(loc, 2.6, 4.6), x = R(loc, -.22, .22) * W / F * z, lo = 9, hi = -9; for (int j = 0; j < 8; j++) { double a = j * .785, g = Height(x + Math.Cos(a) * rad, z + Math.Sin(a) * rad, 5); lo = Math.Min(lo, g); hi = Math.Max(hi, g); } double sc = hi - lo + (lo <= waterLevel + .02 ? 4 : 0) + Math.Abs(z - 3.2) * .05; if (sc < best) { best = sc; xc = x; zc = z; } }
        int n = 9 + place.Next(5); var l = Enumerable.Range(0, n).Select(i => { double a = (i + .5) * 6.283 / n; return (X: xc + Math.Cos(a) * rad, Z: zc + Math.Sin(a) * rad, A: a, I: i); }).OrderByDescending(q => q.Z).ToList(); var mid_ = thing == "orb" ? "ring" : new[] { "orb", "door", "cube", "lamp" }[place.Next(4)]; if (mid_ == thing) mid_ = "orb"; bool put = false;
        foreach (var q in l) { if (!put && q.Z < zc) { put = true; Ground3(Make(mid_, Looks), xc, zc, size * (mid_ is "orb" or "cube" ? .75 : 1.1), .3); } Ground3(Make(thing, Looks + (thing is "column" or "chess" ? q.I : 0)), q.X, q.Z, size, -(q.A - 1.571) * .0 + Math.Sin(q.A) * .2 - Math.Cos(q.A) * .6, Hash(q.I, ns, 74) < .2 ? .12 : 0); }
    }

    /// <summary>A whole field of them, no two alike.</summary>
    void Scatter()
    {
        int n = 34; var l = new List<(double X, double Z, double S, double Y, double R, int I)>(); for (int i = 0; i < n * 8 && l.Count < n; i++) { double z = 1.7 * Math.Exp(Math.Pow(loc.NextDouble(), .8) * 2.1), x = R(loc, -.60, .60) * W / F * z, s = .26 + .55 * Math.Pow(loc.NextDouble(), 2); if (Height(x, z, 5) < waterLevel + .03 || l.Any(q => (q.X - x) * (q.X - x) + (q.Z - z) * (q.Z - z) < .16 * (1 + z * .25) * (1 + z * .25))) continue; l.Add((x, z, s, R(loc, -1.1, 1.1), loc.NextDouble() < .25 ? R(loc, -.30, .30) : R(loc, -.05, .05), i)); }
        foreach (var q in l.OrderByDescending(q => q.Z)) Ground3(Make(thing, Looks + q.I), q.X, q.Z, q.S, q.Y, q.R);
    }

    /// <summary>One right here, bigger than us, the land beyond it.</summary>
    void Close()
    {
        if (spot is not var (sx, sy, z)) return; var t = Make(thing, Looks); double tall = t.Hi.Y, s = Math.Min((sy - H * .10) / tall, Math.Min(H * .74, W * .62 / Math.Max(.5, t.Hi.X - t.Lo.X))); if (thing is "bones") s = Math.Min(W * .30, H * .5);
        Put3(t, sx, sy, s, sx < W / 2.0 ? -.45 : .45, thing is "head" or "watch" or "obelisk" ? .10 * (sx < W / 2.0 ? 1 : -1) : 0, 0, 0, Behind(z, s / F * z * .45), pitch: .13);
    }
    /// <summary>Room for whatever stands close by: no trees there.</summary>
    void Clearing()
    {
        if (stage != "close") return; bool left = loc.Next(2) == 0; (double, double, double)? best = null; double score = 1e9;
        for (int i = 0; i < 6000; i++) { int x = (int)((thing == "bones" ? R(loc, .40, .60) : R(loc, left ? .18 : .64, left ? .36 : .82)) * W), y = (int)(R(loc, .74, .90) * H); double z = z1[y * W + x]; if (z <= 0) continue; double wx = (x + .5 - W / 2.0) / F * z, h = Height(wx, z, 7); if (h <= waterLevel + .02) continue; double q = Math.Abs(Height(wx - .1, z, 5) - Height(wx + .1, z, 5)) + Math.Abs(y - H * .82) / H; if (q < score) { score = q; best = (x, y, z); } }
        spot = best;
    }

    /// <summary>Standing in the water, leaning, its mirror image below.</summary>
    void Drowned()
    {
        int n = Hash(ns, 6, 75) < .45 ? 1 : 3 + place.Next(3); var l = new List<(double X, double Y, double S)>(); double u = Math.Min(H, W * 1.1);
        for (int i = 0; i < n; i++) { double s = u * (n == 1 ? R(loc, .38, .48) : R(loc, .16, .34)); var (x, y) = WaterSpot(n == 1 ? .22 : .06, n == 1 ? .42 : .50, s * .35); if (l.Any(q => Math.Abs(q.X - x) < (q.S + s) * .3)) continue; double near = Math.Clamp((y - Yh) / (H - Yh) * 2.4, .35, 1); l.Add((x, y, n == 1 ? s : s * near)); }
        foreach (var (x, y, s) in l.OrderBy(q => q.Y)) { var t = Make(thing, Looks + (int)x); double lean = R(loc, -.16, .16), yaw = R(loc, -.5, .5); Afloat(y, s * t.Hi.Y * 1.05, () => Put3(t, x, y + (thing is "watch" or "head" or "chair" or "ring" ? s * .10 : 0), s, yaw, lean, .05, 0, k => k / W > y, false, .05)); Draw(g => { for (int i = 0; i < 3; i++) { using var pen = new GD.Pen(Col(Pick(white, snowLit), .30 - .08 * i), (float)(H * .0014)); float rx = (float)(s * (.20 + .10 * i)), ry = rx * .12f; g.DrawEllipse(pen, (float)x - rx, (float)y - ry, rx * 2, ry * 2); } }); }
    }

    /// <summary>A sky full of them.</summary>
    void Adrift()
    {
        double u = Math.Min(H, W * 1.2); int n = thing is "teacup" or "watch" or "chair" ? 34 : 58; var l = Enumerable.Range(0, n).Select(i => (S: .022 + .20 * Math.Pow(loc.NextDouble(), 3.2), X: R(loc, -.02, 1.02), Y: loc.NextDouble(), R: R(loc, -.45, .45), Yaw: R(loc, -1.2, 1.2), I: i)).Append((S: .32, X: R(loc, 0, 1) < .5 ? .24 : .76, Y: .38, R: .16, Yaw: .4, I: 99)).OrderBy(q => q.S).ToList();
        foreach (var q in l) { double s = q.S * u, haze = Math.Clamp(.62 - q.S * 7, 0, .62), y = Yh * (.10 + .92 * q.Y) + s * .5, z = .9 / q.S; Put3(Make(thing, Looks + q.I), q.X * W, y, s, q.Yaw, q.R, haze, 0, k => q.S < .09 && !sky[k] && (z1.Length == 0 || z1[k] < z), false, q.I % 3 == 0 ? .3 : -.12); }
    }

    /// <summary>One enormous thing hanging in the air, small stones around it, its shadow below.</summary>
    void Hover()
    {
        double s = Math.Min(H * .50, W * .58), x = W * R(loc, .36, .64), y = Yh * .98; var t = Make(thing, Looks); s = Math.Min(s, y * .92 / t.Hi.Y); var r = new Random(ns + 76);
        if (ground) { double yy = Yh + (H - Yh) * .34, rx = s * .42, ry = rx * .16; for (int j = Math.Max(0, (int)(yy - ry * 1.5)); j < Math.Min(H, yy + ry * 1.5); j++) for (int i = Math.Max(0, (int)(x - rx * 1.5)); i < Math.Min(W, x + rx * 1.5); i++) { double d = Math.Sqrt((i - x) * (i - x) / (rx * rx) + (j - yy) * (j - yy) / (ry * ry)); if (d < 1.5) Set(j * W + i, dark ? At(i, j) + Shine * (.12 * Smooth(1.5, .1, d)) : At(i, j) * (1 - .30 * Smooth(1.4, .4, d))); } }
        var rocks = Enumerable.Range(0, 11).Select(i => (A: i * .571 + r.NextDouble() * .4, D: R(r, .50, .80), S: R(r, .025, .075), K: i)).ToList(); void Rocks(bool far) { foreach (var q in rocks) if (Math.Sin(q.A) > 0 == far) Sculpt(x + Math.Cos(q.A) * q.D * s, y - s * (.50 + .16 * Math.Sin(q.A) + .10 * Math.Sin(q.A * 3)), q.S * s, new(-1.2, -1.2, -1.2), new(1.2, 1.2, 1.2), p => new Hit((Egg(p, default, new(.9, .65, .8)) + (Fbm3(p * 1.6, 77 + q.K, 3) - .5) * .7) * .6, 0), (p, n, m) => new(Stone * (.7 + .6 * Fbm3(p * 4, 78, 3)))); }
        Rocks(true); Put3(t, x, y, s, R(place, -.4, .4), thing is "ring" or "door" ? 0 : R(place, -.14, .14), .04, 0, null, false, -.06); Rocks(false);
    }

    // ---- events ----

    void ManyBalloons()
    {
        C[] cs = { accent, new(.98, .72, .32), new(.93, .42, .52), new(.42, .72, .86), new(.55, .48, .82), new(.95, .36, .30), new(.30, .62, .60) }; var l = new List<(double X, double H, double Z, int C)>();
        for (int i = 0; i < 230; i++) { double z = 1.9 * Math.Exp(R(loc, 0, 2.75)), wx = R(loc, -.62, .62) * W / F * z, top_ = Math.Max(Height(wx, z, 5), waterLevel); l.Add((wx, top_ + R(loc, style == "Sea of clouds" ? -.05 : .06, 1) * Math.Max(.15, camH - top_ + z * .36), z, loc.Next(7))); }
        l.Add((-.30 * W / F * 1.0, camH + .10, 1.0, 5));
        foreach (var b in l.OrderByDescending(q => q.Z))
        {
            double fog = Math.Min(.8, FogAt(b.Z, .4)); var (x, y) = Seen(b.X, b.H, b.Z); double s = .30 / b.Z * F; double z = b.Z; if (s < H * .006) continue; veil = k => z1[k] > 0 && z1[k] < z;
            Balloon(x, y, s, cs[b.C], b.C % 2 == 0 ? accent2 : C.Lerp(accent2, cs[(b.C + 2) % 7], .5), false, fog);
        }
        veil = null;
    }
    Func<int, bool>? veil;

    /// <summary>Puts the cloud back in front of whatever comes up out of it.</summary>
    void Emerge(byte[] before, double x, double y, double w)
    {
        Parallel.For(0, H, yy =>
        {
            for (int xx = (int)Math.Max(0, x - w); xx < Math.Min(W, x + w); xx++)
            {
                double u = (xx - x) / w, edge = y - H * .13 * (1 - u * u) * (.35 + 1.1 * Fbm(xx / (H * .10), 3, ns + 500, 4)), a = Smooth(edge - H * .012, edge + H * .035, yy); if (a <= 0) continue; int i = (yy * W + xx) * 4; var o = new C(before[i + 2] / 255.0, before[i + 1] / 255.0, before[i] / 255.0);
                double puff = Fbm(xx / (H * .05), yy / (H * .05), ns + 501, 5); o = C.Lerp(o, C.Lerp(cloudShade, cloud, Smooth(.3, .62, puff + .16 * Smooth(H * .07, 0, yy - edge))), Smooth(H * .20, 0, yy - edge) * (1 - u * u) * .9); Set(yy * W + xx, C.Lerp(At(xx, yy), o, a));
            }
        });
    }

    void Bolt()
    {
        var r = new Random(ns + 5); void Go(double x, double y, double to, double w, double a)
        {
            while (y < to) { double nx = x + R(r, -.022, .022) * H, ny = y + R(r, .012, .03) * H; for (int i = 0; i < 12; i++) { double t = i / 12.0; Splat(x + (nx - x) * t, y + (ny - y) * t, w, new(1, .93, .78), a); if (i % 4 == 0) Splat(x, y, H * .035, new(.95, .66, .36), .030 * a); } (x, y) = (nx, ny); if (w > H * .0010 && r.NextDouble() < .16) Go(x, y, Math.Min(to, y + R(r, .06, .18) * H), w * .55, a * .6); }
        }
        Splat(W * .80, H * .06, H * .20, new(.85, .55, .28), .55); Go(W * .80, H * .02, Yh * 1.0, H * .0017, .95);
    }
    /// <summary>Wave tops catching the lamp and the lightning.</summary>
    void Glints() => Parallel.For((int)Yh, H, y =>
    {
        double t = (y - Yh) / (H - Yh), z = 1 / Math.Max(.02, t); for (int x = 0; x < W; x++)
        {
            if (!wet[y * W + x]) continue; double X = (x - W / 2.0) / H * z, w = Fbm(X * 3.2, z * 9, ns + 550, 4), crest = Smooth(.56, .74, w), d1 = (x - W * .30) / (H * (.25 + .5 * t)), d2 = (x - W * .80) / (H * (.05 + .16 * t)); double a = crest * (.10 + .55 * Math.Exp(-d1 * d1) + .85 * Math.Exp(-d2 * d2)) + .10 * Math.Exp(-d2 * d2);
            var c = At(x, y); double r0 = Math.Sqrt(Math.Pow((x - W * .30) / (H * .36), 2) + Math.Pow((y - H * .84) / (H * .05), 2)); if (r0 < 1.05 && c.R > .10) continue; Set(y * W + x, c + new C(1, .76, .44) * (a * .55));
        }
    });
    void Rain()
    {
        var r = new Random(ns + 6); double u = H / 1440.0;
        for (int i = 0; i < 5200 * W / H; i++)
        {
            double x = r.NextDouble() * W, y = r.NextDouble() * H, l = R(r, 14, 60) * u; var c0 = At((int)x, (int)y); double lum = .3 * c0.R + .6 * c0.G + .1 * c0.B, a = .05 + .42 * Smooth(.08, .5, lum); int n = (int)l;
            for (int k = 0; k < n; k++) { int xx = (int)(x - k * .30), yy = (int)(y + k); if (xx < 0 || yy >= H) break; var c = At(xx, yy); Set(yy * W + xx, C.Lerp(c, new(1, .86, .62), a * (1 - Math.Abs(k * 2.0 / n - 1)))); }
        }
    }
    void Hill()
    {
        double Crest(double x) { double u = (x - sunX) / W * Math.Min(1, W / (double)H); return H * (.90 - .30 * Math.Exp(-u * u * 6)) - H * .02 * Fbm(x / H * 3, 1, ns + 510, 4); }
        Parallel.For(0, W, x => { double c = Crest(x); for (int y = Math.Max(0, (int)c - 1); y < H; y++) { double d = (y - c) / H, a = Math.Clamp(y + 1 - c, 0, 1), blades = Fbm(x / (H * .004), y / (H * .03), ns + 511, 3); var k = C.Lerp(ink * 1.2, rockLit, .45 * Math.Exp(-d * 26) * blades * 1.6) + sandLit * (.05 * Math.Exp(-d * 5) * blades); Set(y * W + x, C.Lerp(At(x, y), k, a)); } });
        var r = new Random(ns + 7); var sp = Enumerable.Range(0, 4).Select(i => Baked(0, 900 + i)).ToArray(); double cx = sunX + W * R(place, -.05, .05);
        void Tree(double x, double h, int i) => Bands((a0, b0) => Stamp(sp[i % 4], x, Crest(x) + h * .02, h * sp[i % 4].Wide, 0, 0, -h, i % 2 == 0, W, a0, b0, (k, a, l, s, b) => Set(k, C.Lerp(At(k % W, k / W), C.Lerp(ink * 1.1, rockLit * .55, l), Math.Min(1, a * 1.08)))));
        foreach (var (o, h) in thing == "" ? new[] { (.075, .15), (.105, .10), (-.075, .085), (.14, .12), (-.17, .06) } : new[] { (.17, .05), (-.19, .06), (.20, .035) }) Tree(cx + o * H * 1.3, h * H, (int)(o * 100 + 40));
        if (thing == "") { double s = H * .075; ground_ = true; Cabin(cx, Crest(cx) + s * .10, s, .3); }
        else { double s = sunR * (thing is "bones" or "teacup" ? .55 : .80); Put3(Make(thing, Looks), cx, Crest(cx) + s * .02, s, .35, 0, 0, 0, null, false, .03); }
        Lamps();
    }
    bool ground_;

    /// <summary>The islands from straight above.</summary>
    void TopDown()
    {
        double sc = 7.3 / H * (portrait ? 1.15 : 1), zo = 34; double S0(double x, double z) => Fbm((x + xOff) * freq, (z * freq + variant * 50) * .8, ns, 2);
        double Hh(double x, double z, int o) => Height(x, z, o); C deep = Hsv(212, .82, .46), midW = Hsv(198, .72, .72), shal = Hsv(176, .42, .93), sand = new(.98, .93, .80), leafA = new(.13, .36, .26), leafB = new(.55, .74, .42); lx = -.62; ly = .62; lz = .48;
        double Puff(double X, double Z) => Smooth(.56, .74, Fbm(X * .42 + 31, Z * .55, ns + 540, 6)) ;
        Parallel.For(0, H, y =>
        {
            var r = new Random(ns ^ y * 7919); for (int x = 0; x < W; x++)
            {
                double X = (x - W / 2.0) * sc, Z = zo + (H / 2.0 - y) * sc, h = Hh(X, Z, 9), m = S0(X, Z) + .05 * (Fbm((X + xOff) * 2.2, Z * 2.2, ns + 4, 3) - .5) ; double shelf = Smooth(.40, .565, m + .05 * (Fbm(X * 1.8 + 50, Z * 1.8, ns + 541, 5) - .5)); C c;
                double coast = -9; for (int i = 0; i < 6; i++) { double a = i * 1.047; coast = Math.Max(coast, Hh(X + Math.Cos(a) * .045, Z + Math.Sin(a) * .045, 5)); }
                if (h > 0)
                {
                    double e = .012, nx = Hh(X - e, Z, 8) - Hh(X + e, Z, 8), nz = Hh(X, Z - e, 8) - Hh(X, Z + e, 8), ny = 2 * e * 1.6, nl = Math.Sqrt(nx * nx + ny * ny + nz * nz), dif = Math.Max(0, (nx * lx + ny * ly + nz * lz) / nl), sh = 1, t = .03; for (int i = 0; i < 12; i++) { sh = Math.Min(sh, .5 + 10 * (h + ly * t * .8 + .01 - Hh(X + lx * t, Z + lz * t, 5)) / t); t *= 1.4; } sh = Math.Clamp(sh, 0, 1);
                    double crown = Cell(X * 26, Z * 26, ns + 542, out var id), lump = Smooth(.7, .0, crown); double steep = Smooth(.50, .30, ny / nl), lit = Math.Clamp((.22 + 1.0 * dif * sh) * (.55 + .6 * lump), 0, 1);
                    var trees = C.Lerp(leafA * .75, C.Lerp(leafB, new(.38, .62, .40), id), lit); var rock = C.Lerp(rockShade, new(.93, .92, .92), Math.Clamp(.15 + dif * sh * 1.2, 0, 1)) * (.8 + .4 * Fbm(X * 9, Z * 9 + h * 14, ns + 543, 4)); c = C.Lerp(trees, rock, steep); c = C.Lerp(sand * (.72 + .30 * sh), c, Smooth(.05, .12, h + .05 * (Fbm(X * 7, Z * 7, ns + 544, 3) - .5)));
                }
                else
                {
                    c = shelf < .5 ? C.Lerp(deep, midW, Smooth(0, 1, shelf * 2)) : C.Lerp(midW, shal, Smooth(0, 1, shelf * 2 - 1)); double reef = Smooth(.50, .62, Fbm(X * 5, Z * 5, ns + 545, 5)) * Smooth(.35, .6, shelf) * Smooth(1.0, .85, shelf); c = C.Lerp(c, new(.10, .42, .50), reef * .55);
                    double w = Fbm(X * 9 + Z * 3, Z * 26, ns + 546, 4) - .5; c = c * (1 + w * .16) + white * (.10 * Smooth(.13, .22, w)); double sh2 = Hh(X + lx * .20, Z + lz * .20, 5); if (sh2 > .15) c = c * (1 - .38 * Smooth(.15, .5, sh2));
                    double ring = Math.Max(Smooth(-.10, .02, coast), Smooth(.05, 0, Math.Abs(shelf - .90 - .05 * Fbm(X * 6, Z * 6, ns + 547, 3))) * .8); c = C.Lerp(c, white, ring * Smooth(.38, .62, Fbm(X * 16, Z * 16, ns + 548, 4)) * .85);
                }
                double cs = Puff(X + lx * .55, Z + lz * .55 + .3); c = Mul(c, C.Lerp(white, new(.56, .66, .80), cs * .8)); double pf = Puff(X, Z), pl = Puff(X + lx * .12, Z + lz * .12); c = C.Lerp(c, C.Lerp(new(.80, .87, .95), white, Math.Clamp(.75 + (pf - pl) * 2.2, 0, 1)), pf * .93);
                Put(x, y, c, r); sky[y * W + x] = false;
            }
        });
        // the boat, in open water, with its wake
        double bx = W * .5, by_ = H * .5, best = 1e9; for (int i = 0; i < 4000; i++) { double x = R(loc, .25, .75) * W, y = R(loc, .28, .75) * H, X = (x - W / 2.0) * sc, Z = zo + (H / 2.0 - y) * sc, m = S0(X, Z); if (Puff(X, Z) > 0) continue; bool hit = false; for (int j = -2; j <= 8 && !hit; j++) for (int e = -1; e <= 1; e++) { double a = j * .42, X2 = X - a * .93 - e * a * .12, Z2 = Z + a * .36 - e * a * .12 * 2; hit |= Hh(X2, Z2, 5) > -.17; } if (hit) continue; double q = Math.Abs(m - .47) + .12 * (Math.Abs(x / W - .6)); if (q < best) { best = q; bx = x; by_ = y; } }
        for (int i = 0; i < 500; i++) { double t = loc.NextDouble(), sd = loc.Next(2) * 2 - 1, q = sd * (.02 + .20 * t) * R(loc, .75, 1.05); double dx = -t * H * .26, dy = q * H * .26; Splat(bx + dx * .93 - dy * .36, by_ + dx * .36 + dy * .93, H * (.0012 + .0022 * t), white, .5 * (1 - t)); }
        boatAt = (bx, by_, H * .062); Sailboat(1);
    }
    (double X, double Y, double S)? boatAt;

}
