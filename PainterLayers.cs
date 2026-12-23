using GD = System.Drawing;
using G2 = System.Drawing.Drawing2D;

namespace Brightness;

/// <summary>The scenes built up in layers: misty ridges, cloud banks, city, silk and cut paper.</summary>
sealed partial class Painter
{
    void SkyRows(double to)
    {
        Parallel.For(0, H, y =>
        {
            var r = new Random(ns ^ (y + monitor * 5000) * 7919);
            for (int x = 0; x < W; x++) { Put(x, y, Sky(x, y), r); sky[y * W + x] = y < to; }
        });
    }

    // ---- misty ridges ----

    void MistyRidges()
    {
        SkyRows(H); Stars();
        int n = 6 + place.Next(4); double start = Yh * R(place, .74, .92), steep = R(place, .10, .20), pf = R(place, .7, 1.5);
        bool pines = place.NextDouble() < .8;
        for (int k = 0; k < n; k++)
        {
            double t = k / (n - 1.0), b = start + (H * .97 - start) * Math.Pow(t, 1.15), a = H * steep * (1.15 - .55 * t) * R(place, .7, 1.3), f = pf * (1 + t * 1.4), off = R(place, 0, 999);
            var tops = new double[W];
            for (int x = 0; x < W; x++)
            {
                double u = (x / (double)H + xOff) * f + off;
                double p = .55 * Fbm(u * .9, .3, ns + k, 3) + .55 * (1 - Math.Abs(2 * Fbm(u * 1.3, k, ns + 50 + k, 7) - 1)) - .35;
                tops[x] = b - a * p * 1.7;
            }
            if (k == n / 2 && find == "giant") Giant(tops, W * R(loc, .25, .75), b, Math.Min(H, W * 1.15) * .42, dark ? C.Lerp(ink, horizon, .22) : C.Lerp(horizon, C.Lerp(ink, veg, .5), .55));
            if (pines && t > .45)
            {
                double u = 0, size = H * (.012 + .055 * Math.Pow((t - .45) / .55, 1.6)); var rr = new Random(ns + k * 17 + monitor);
                var trees = new double[W]; Array.Copy(tops, trees, W);
                while (u < W)
                {
                    u += size * (.12 + .32 * rr.NextDouble()); double h = size * (.5 + .8 * rr.NextDouble());
                    if (Fbm((u / H + xOff) * 3, k * 3.1, ns + 90, 3) < .44) continue;
                    double hw = h * .17; int x0 = Math.Max(0, (int)(u - hw)), x1 = Math.Min(W - 1, (int)(u + hw)); if (u >= W) break;
                    double foot = tops[Math.Clamp((int)u, 0, W - 1)]; int tiers = h > 20 ? 7 : 4;
                    for (int x = x0; x <= x1; x++)
                    {
                        double d = Math.Abs(x - u) / hw;   // branches: each tier flares out, then steps back in
                        for (double q = 1; q >= 0; q -= h > 20 ? .01 : .04) { double w = (1 - q) * (.55 + .45 * ((1 - q) * tiers % 1)); if (d <= w + .03) { trees[x] = Math.Min(trees[x], foot - h * q); break; } }
                    }
                }
                tops = trees;
            }
            // each ridge darker than the one behind, sunk in mist at its foot
            var col = C.Lerp(C.Lerp(horizon, veg, .18), dark ? ink : veg * .62, Math.Pow(t, dark ? .7 : .9)); double sink = H * (.10 + .10 * t), ma = (1 - t * .75) * (dark ? .75 : .9);
            int kk = k, blur = Math.Max(1, (int)(H * .035)); var foot0 = new double[W];   // mist lies level, not in every notch
            for (int x = 0; x < W; x++) { double s = 0; int m = 0; for (int q = -blur; q <= blur; q += Math.Max(1, blur / 12)) { s += tops[Math.Clamp(x + q, 0, W - 1)]; m++; } foot0[x] = s / m; }
            Parallel.For(0, H, y =>
            {
                var r = new Random(ns ^ (y + kk * 9000) * 7919);
                for (int x = 0; x < W; x++)
                {
                    double c0 = Math.Clamp(y + 1 - tops[x], 0, 1); if (c0 <= 0) continue;
                    double d = y - foot0[x], roll = Fbm((x / (double)H + xOff) * 2.2 + kk, y / (double)H * 6, ns + 70 + kk, 4);
                    var c = col * (1 + (roll - .5) * .16);
                    c = C.Lerp(c, Haze(x), Math.Clamp(Smooth(0, 1, d / sink) * ma * (.55 + .9 * roll), 0, 1));
                    if (c0 < 1) c = C.Lerp(At(x, y), c, c0);
                    Put(x, y, c, r); if (c0 > .5) sky[y * W + x] = false;
                }
            });
        }
    }

    // ---- cumulus banks ----

    void CloudBanks()
    {
        SkyRows(H); Stars();
        int n = 4 + place.Next(3); double lift = R(place, .35, .72); if (find is "bloodmoon" or "sleigh" or "witch") lift = Math.Max(lift, .66); double sx = Math.Sign(sunX - W / 2.0) * .8;
        var bank = new (double Base, double Amp, double F, double Off)[n];
        for (int k = 0; k < n; k++) { double t = k / (n - 1.0); bank[k] = (H * (lift + (1.02 - lift) * t), H * R(place, .22, .42) * (.65 + .5 * t), R(place, .9, 1.5) * (1.3 - .5 * t), R(place, 0, 999)); }
        for (int k = 0; k < n; k++)
        {
            double t = k / (n - 1.0); var B = bank[k]; int kk = k;
            double Billow(double u, double v, int oct)
            {
                double b = 0, a = .5, f = 2.1; for (int i = 0; i < oct; i++) { double q = Math.Abs(2 * Value(u * f + i * 7, v * f, ns + 110 + kk * 9 + i) - 1); b += a * (1 - q * q); a *= .5; (u, v) = (.8 * u - .6 * v, .6 * u + .8 * v); f *= 2.05; }   // cauliflower
                return b;
            }
            double Dens(double x, double y, out double b)
            {
                double u = (x / H + xOff) * B.F + B.Off, v = y / H * B.F;
                double towers = Smooth(.25, .8, Fbm(u * .75, 1, ns + 100 + kk, 3)), hgt = B.Base - B.Amp * (towers * 1.5 - .3);
                b = Billow(u, v, 7);
                return (y - hgt) / (H * .20) + (b - .62) * 1.35;
            }
            Parallel.For(0, H, y =>
            {
                var r = new Random(ns ^ (y + kk * 9000) * 7919);
                for (int x = 0; x < W; x++)
                {
                    if (y < B.Base - B.Amp * 1.9) continue;
                    double d = Dens(x, y, out var b0); if (d <= 0) continue;
                    double bu = (x / (double)H + xOff) * B.F + B.Off, bv = y / (double)H * B.F, a0 = Billow(bu, bv, 5), s1 = Billow(bu + sx * .025, bv - .03, 5), s2 = Billow(bu + sx * .07, bv - .08, 3), a2 = Billow(bu, bv, 3);
                    double deep = Smooth(0, 3.2, d), lit = Math.Clamp(.42 + (s1 - a0) * 1.5 + (s2 - a2) * 1.1 + .42 * (1 - Smooth(0, 1.1, d)) - .15 * deep, 0, 1);
                    var c = C.Lerp(cloudShade, cloud, lit * (1 - .20 * deep));
                    if (dark) c = C.Lerp(cloudShade, C.Lerp(cloud, snowLit, .3), Math.Pow(lit, 1.4) * (1 - .6 * deep) * (.6 + .4 * moonLit));
                    c = C.Lerp(c, Haze(x), Math.Clamp(.50 * (1 - t) + .38 * deep * (1 - t * .6), 0, .9));
                    if (showSun) { double q = Math.Sqrt((x - sunX) * (x - sunX) + (y - sunY) * (y - sunY)) / H; c = c + glow * (Math.Exp(-q / .10) * Smooth(.35, 0, d) * (dark ? .4 * moonLit : .4)); }
                    double al = Smooth(0, .13, d); if (al < 1) c = C.Lerp(At(x, y), c, al);
                    Put(x, y, c, r); if (al > .3) sky[y * W + x] = false;
                }
            });
        }
    }

    // ---- city ----

    void City()
    {
        double shore = H * (portrait ? .80 : .82);
        SkyRows(Yh); Stars();
        double dens = R(place, .7, 1.3), tall = R(place, .75, 1.2) * (portrait ? .8 : 1);
        for (int k = 0; k < 4; k++)
        {
            double t = k / 3.0; var r = new Random(ns + k * 101 + monitor * 7);
            var body = dark ? C.Lerp(C.Lerp(horizon, mid, .35), ink * 1.4, Math.Pow(t, .6)) : C.Lerp(C.Lerp(horizon, cloudShade, .55), rockShade, Math.Pow(t, 1.1) * .9);
            double u = H / 1440.0, foot = shore - (1 - t) * H * .012;
            if (k == 2 && find == "giant") { }
            Draw(g =>
            {
                double x = -R(r, 0, 60) * u;
                while (x < W)
                {
                    double w = R(r, 34, 100) * u * (.6 + .5 * t), core = Math.Pow(Fbm((x / H + xOff) * 1.3, k * .7, ns + 120, 2), 1.7) * 2.1;
                    double h = H * tall * (.05 + .42 * core * R(r, .35, 1)) * (1 - .38 * t), y0 = foot - h; int roof = r.Next(8);
                    var c = body * R(r, .92, 1.08);
                    using var b = new G2.LinearGradientBrush(new GD.PointF(0, (float)(y0 - 2)), new GD.PointF(0, (float)(foot + 2)), Col(c), Col(C.Lerp(c, mist, dark ? .30 * (1 - t * .6) : .55 * (1 - t * .5))));
                    g.FillRectangle(b, (float)x, (float)y0, (float)w, (float)(h + 2));
                    using var solid = new GD.SolidBrush(Col(c));
                    // roofs: flat, stepped, slanted, spired, domed
                    if (roof <= 1) { g.FillRectangle(solid, (float)(x + w * .2), (float)(y0 - h * .07), (float)(w * .6), (float)(h * .07 + 1)); if (roof == 0) g.FillRectangle(solid, (float)(x + w * .35), (float)(y0 - h * .13), (float)(w * .3), (float)(h * .07 + 1)); }
                    else if (roof == 2) g.FillPolygon(solid, new[] { P(x, y0 + 1), P(x + w, y0 + 1), P(x + w, y0 - w * .45) });
                    else if (roof == 3 && h > H * .12) { g.FillPolygon(solid, new[] { P(x + w * .1, y0 + 1), P(x + w * .9, y0 + 1), P(x + w * .5, y0 - w * .9) }); g.FillRectangle(solid, (float)(x + w * .5 - u), (float)(y0 - w * 1.7), (float)(2 * u), (float)(w)); if (dark) lamps.Add((x + w * .5, y0 - w * 1.7, 2.2 * u, new C(1, .25, .15), .9)); }
                    else if (roof == 4) g.FillPie(solid, (float)(x + w * .1), (float)(y0 - w * .4), (float)(w * .8), (float)(w * .8), 180, 180);
                    else if (roof == 5) { g.FillRectangle(solid, (float)(x + w * .7), (float)(y0 - 26 * u), (float)(1.6 * u), (float)(27 * u)); }
                    // the side facing the sun
                    using var edge = new GD.SolidBrush(Col(dark ? glow : new C(1, 1, 1), (dark ? .05 : .22) * (.4 + .6 * t))); double ew = w * .22;
                    g.FillRectangle(edge, (float)(lx > 0 ? x + w - ew : x), (float)y0, (float)ew, (float)h);
                    // windows
                    double cw = 7 * u * (.7 + .5 * t), ch = 10 * u * (.7 + .5 * t), on = dark ? R(r, .10, .55) : .6; int kind = r.Next(3);
                    if (k > 0)
                        for (double wy = y0 + ch; wy < foot - ch; wy += ch)
                            for (double wx = x + cw * .7; wx < x + w - cw; wx += cw)
                            {
                                double q = r.NextDouble(); if (q > on) continue;
                                var wc = dark ? C.Lerp(accent, accent2, r.NextDouble()) : C.Lerp(top, new(1, 1, 1), r.NextDouble() * .7);
                                using var wb = new GD.SolidBrush(Col(wc, dark ? (.30 + .70 * t) * (.35 + .65 * r.NextDouble()) : .10 + .20 * t));
                                g.FillRectangle(wb, (float)wx, (float)wy, (float)(kind == 1 ? cw * .85 : cw * .5), (float)(ch * (kind == 2 ? .75 : .5)));
                            }
                    x += w * R(r, .75, 1.25) / dens;
                }
            });
            // haze between the rows
            Parallel.For((int)(shore - H * .5), (int)shore + 1, y =>
            {
                double f = Math.Pow(Math.Clamp((y - (shore - H * .5)) / (H * .5), 0, 1), 2) * (dark ? .26 : .34) * (1 - t); if (f <= 0) return;
                var rr = new Random(y * 31 + k); for (int x = 0; x < W; x++) if (y >= 0) Put(x, y, C.Lerp(At(x, y), Haze(x), f), rr);
            });
        }
        MarkSky(shore);
        Lamps();
        // the bay in front mirrors all of it
        double calm = R(mood, .4, 1.2); var src = (byte[])px.Clone();
        Parallel.For((int)shore, H, y =>
        {
            var r = new Random(ns ^ y * 104729); double t = (y - shore) / (H - shore), near = .15 + t;
            for (int x = 0; x < W; x++)
            {
                double u = x / (double)H + xOff, s = (Fbm(u * 9 / near * .4, t * 9 / near, ns + 80, 4) - .5) + .6 * (Fbm(u * 60 / near * .3, t * 60 / near, ns + 81, 3) - .5);
                double my = 2 * shore - y - t * H * .20 + s * H * .10 * calm * near; int mx = Math.Clamp((int)(x + s * H * .012), 0, W - 1), i = (Math.Clamp((int)my, 0, (int)shore - 1) * W + mx) * 4;
                var c = C.Lerp(new C(src[i + 2] / 255.0, src[i + 1] / 255.0, src[i] / 255.0), water, .22 + .42 * t + s * .3);
                if (showSun) { double d = (x - sunX) / (H * (.02 + .09 * t)); c = c + glow * (Math.Exp(-d * d) * Smooth(.05, .35, s) * (dark ? .4 * moonLit : .4)); }
                Put(x, y, c * (1 - .3 * Math.Exp(-(y - shore) / (H * .003))), r);
            }
        });
    }

    /// <summary>After drawing buildings: sky is only where nothing stands.</summary>
    void MarkSky(double to) => Parallel.For(0, H, y =>
    {
        for (int x = 0; x < W; x++)
        {
            if (y >= to) { sky[y * W + x] = false; continue; }
            if (y < Yh * .3) { sky[y * W + x] = true; continue; }
            var a = At(x, y); var b = Sky(x, y); sky[y * W + x] = Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < (dark ? .02 : .04);
        }
    });

    // ---- silk ----

    double silkF, silkK, silkAng; bool silkSet;
    double SilkN(double u, double v)
    {
        double a = Fbm(u * silkF, v * silkF, ns + 5, 2), b = Fbm(u * silkF + 5.2, v * silkF + 1.3, ns + 6, 2);
        return Fbm(u * silkF * .7 + 2.4 * a, v * silkF * .7 + 2.4 * b, ns + 7, 2) + .35 * (a - b);
    }
    void SilkRow(int y)
    {
        lock (place) if (!silkSet) { silkF = R(place, .75, 1.4); silkK = R(place, 22, 46); silkAng = R(place, 0, 6.28); silkSet = true; }
        var r = new Random(ns ^ (y + monitor * 5000) * 7919); double e = .0015;
        for (int x = 0; x < W; x++)
        {
            double u = x / (double)H + xOff, v = y / (double)H, n = SilkN(u, v), gx = (SilkN(u + e, v) - n) / e, gy = (SilkN(u, v + e) - n) / e;
            double ph = n * silkK, fold = Math.Sin(ph), dir = Math.Cos(ph);   // folds in the cloth
            double sx = gx * dir * silkK * .10, sy = gy * dir * silkK * .10, nz = 1 / Math.Sqrt(1 + sx * sx + sy * sy);
            double dif = Math.Clamp((sx * lx * .7 - sy * .5 + .62) * nz, 0, 1), sp = Math.Pow(Math.Clamp((sx * lx * .55 - sy * .4 + .75) * nz, 0, 1), 18);
            double m = Fbm(u * .8, v * .8, ns + 9, 3) * 2.4 + .25 * fold + n; int i = (int)Math.Floor(m * 2); double f = m * 2 - i;
            var c = C.Lerp(fields[((i % 6) + 6) % 6], fields[((i + 1) % 6 + 6) % 6], Smooth(0, 1, f));
            c = c * (dark ? .30 + 1.05 * dif : .62 + .48 * dif) + glow * (sp * (dark ? .16 : .22));
            c = c * (1 + (Fbm(n * 260, (u + v) * 3, ns + 10, 2) - .5) * .05);   // threads
            Put(x, y, c, r);
        }
    }

    // ---- cut paper ----

    void PaperCut()
    {
        int n = 6 + place.Next(4), motif = place.Next(3); double start = R(place, .30, .45), wav = R(place, .8, 1.6);
        double cx = R(loc, .2, .8) * W, cy = H * R(place, .22, .34), cr = Math.Min(W, H) * R(place, .10, .17); int rings = 2 + place.Next(3);
        var tops = new double[n, W];
        for (int k = 0; k < n; k++)
        {
            double t = k / (n - 1.0), off = R(place, 0, 999), a = H * R(place, .05, .11), b = H * (start + (.98 - start) * t);
            for (int x = 0; x < W; x++)
            {
                double u = (x / (double)H + xOff) * wav * (1 + .3 * t) + off, p;
                if (motif == 0) p = Math.Sin(u * 2.6) * .6 + Math.Sin(u * 5.1 + k) * .25 + (Fbm(u, k, ns, 2) - .5);   // hills
                else if (motif == 1) { double q = u * 1.7 - Math.Floor(u * 1.7), pk = .5 + .8 * Hash((int)Math.Floor(u * 1.7), k, ns); p = (1 - Math.Abs(q - .5) * 2) * pk * 1.9 - .7 + .10 * (Fbm(u * 12, k, ns, 3) - .5); }   // peaks
                else { double q = u * 2.2 - Math.Floor(u * 2.2); p = Math.Sqrt(Math.Max(0, 1 - (2 * q - 1) * (2 * q - 1))) * (1 + .5 * Hash((int)Math.Floor(u * 2.2), k, ns)) - .6; }   // scallops, like waves or clouds
                tops[k, x] = b - a * p;
            }
        }
        double soft = H * .020, drop = H * .010; int sx = (int)(-Math.Sign(lx) * H * .008);
        Parallel.For(0, H, y =>
        {
            var r = new Random(ns ^ (y + monitor * 5000) * 7919);
            for (int x = 0; x < W; x++)
            {
                int k = n - 1; while (k >= 0 && y + .5 < tops[k, x]) k--;
                double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                C Layer(int q)
                {
                    C c;
                    if (q >= 0) { double t = q / (n - 1.0); c = dark ? C.Lerp(horizon * 1.05, C.Lerp(ink, top, .5), Math.Pow(t, .75)) : C.Lerp(C.Lerp(mid, horizon, .5), C.Lerp(water, rockShade, .5), Math.Pow(t, 1.05)); }
                    else
                    {   // the sky is paper too: rings cut around the sun or moon
                        c = dark ? C.Lerp(top, mid, .4) : C.Lerp(top, mid, .35); double shade = 0;
                        for (int i = rings; i >= 1; i--) { double rr = cr * (1 + i * .62), a = Math.Clamp(rr - d + .5, 0, 1); shade = d > rr ? .20 * Math.Exp(-(d - rr) / soft) : 0; c = C.Lerp(c * (1 - shade), C.Lerp(dark ? mid : top, dark ? horizon : horizon, .25 + .55 * (1 - (i - 1.0) / rings)) * (dark ? .85 : 1), a); }
                        if (d > cr) c = c * (1 - .22 * Math.Exp(-(d - cr) / soft));
                        c = C.Lerp(c, dark ? glow * .92 : new C(1, 1, 1), Math.Clamp(cr - d + .5, 0, 1));
                    }
                    // the sheet in front casts a soft shadow on this one
                    double sh = 0; int xs = Math.Clamp(x + sx, 0, W - 1);
                    for (int j = q + 1; j < Math.Min(n, q + 3); j++) { double g = tops[j, xs] - drop - y; sh = Math.Max(sh, g < 0 ? 1 : Math.Exp(-g / soft)); }
                    c = c * (1 - sh * (dark ? .55 : .30));
                    if (q >= 0) { double e = y + .5 - tops[q, x]; c = c + new C(1, dark ? .8 : 1, dark ? .55 : 1) * (Smooth(H * .0022, 0, e) * (dark ? .10 : .30)); }   // lit cut edge
                    return c;
                }
                var col = Layer(k);
                if (k >= 0) { double a = y + 1 - tops[k, x]; if (a < 1) col = C.Lerp(Layer(k - 1), col, Math.Clamp(a, 0, 1)); }
                col = col * (1 + (Fbm(x * .35, y * .35, ns + 12, 3) - .5) * (dark ? .12 : .045));   // paper grain
                Put(x, y, col, r); sky[y * W + x] = k < 0 && d > cr * (1 + rings * .62);
            }
        });
        if (dark) { var r = new Random(ns); double u = H / 1440.0; Draw(g => { using var b = new GD.SolidBrush(Col(glow)); for (int i = 0; i < 40 * W / H; i++) { double x = r.NextDouble() * W, y = r.NextDouble() * H * start, s = R(r, 2, 7) * u; if (sky[(int)y * W + (int)x]) Star(g, b, x, y, s); } }); }
    }
}
