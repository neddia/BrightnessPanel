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
            if (k == n / 2 && find == "giant") Giant(W * R(loc, .25, .75), b, Math.Min(H, W * 1.15) * .44, dark ? .12 : .16, null);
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
                    double ru = (x / (double)H + xOff) * (2.6 + 1.2 * t) + kk * 5.1 + d / H * 1.5, rv = d / H * (1.7 + .8 * t), e = .02, n0 = Eroded(ru, rv, ns + 160 + kk, 5), slope = (Eroded(ru - e * Math.Sign(lx), rv, ns + 160 + kk, 5) - n0) / e * .5 + (Eroded(ru, rv - e, ns + 160 + kk, 5) - n0) / e * -.30;
                    double li = Math.Clamp(-slope * .34, -.4, .45) * (.25 + .75 * Smooth(0, .6, t)); var c = li > 0 ? C.Lerp(col, dark ? C.Lerp(col, glow, .30) : C.Lerp(col, new(1, .99, .92), .55), li) : col * (1 + li * .55); c = c * (1 + (roll - .5) * .16);   // gullies and spurs
                    c = C.Lerp(c, dark ? C.Lerp(col, glow, .35) : C.Lerp(col, white, .6), Smooth(H * .010, 0, y - tops[x]) * .16);   // light along the ridge
                    c = C.Lerp(c, Haze(x), Math.Clamp(Smooth(0, 1, d / sink) * ma * (.55 + .9 * roll), 0, 1));
                    if (c0 < 1) c = C.Lerp(At(x, y), c, c0);
                    Put(x, y, c, r); if (c0 > .5) sky[y * W + x] = false;
                }
            });
            if (pines && t > .30)
            {
                double size = H * (.012 + .085 * Math.Pow((t - .30) / .70, 1.7)); var rr = new Random(ns + k * 17 + monitor); var l = new List<Plant>(); var leaf = C.Lerp(col, dark ? ink : veg * .7, .55);
                for (double q = 0; q < W; q += size * R(rr, .05, .20))
                {
                    if (Fbm((q / H + xOff) * 3, k * 3.1, ns + 90, 3) < .43) continue; double down = Math.Pow(rr.NextDouble(), 1.6), j = rr.NextDouble(), y = tops[Math.Clamp((int)q, 0, W - 1)] + size * (.10 + 1.5 * down), haze = Math.Clamp((1 - t) * .55 + .30 * down * (1 - t * .5), 0, .8); if (y > H + size * .5) continue;
                    var lit = dark ? C.Lerp(leaf, glow, .10 + .08 * moonLit) : C.Lerp(leaf, new(.94, 1, .92), .30); l.Add(new() { X = q, Y = y, Z = 10 - down, H = size * (.6 + .75 * j), S = rr.Next(6), Flip = j > .5, Shade = C.Lerp(leaf * .62, Haze(q), haze), Lit = C.Lerp(lit, Haze(q), haze), Bark = C.Lerp(leaf * .8, Haze(q), haze), Snow = C.Lerp(snowLit, Haze(q), haze), Cover = winter > .72 && snowfall > 0 ? .8 : 0 });
                }
                if (l.Count > 0) { Plants(l, firs ??= Firs(), false); }
            }
        }
    }
    Sprite[]? firs;
    Sprite[] Firs() { var s = new Sprite[6]; Parallel.For(0, 6, i => s[i] = Baked(i % 2 * 2, ns % 9999 + 300 + i)); return s; }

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
            double fine = Math.Sin(ph * 5 + 6 * Fbm(u * 2, v * 2, ns + 15, 3)); c = c * (1 + .045 * fine * (1 - sp)); c = c + glow * (Math.Pow(Math.Clamp((sx * lx * .9 - sy * .2 + .55) * nz, 0, 1), 40) * (dark ? .10 : .16));   // small pleats, a second gleam
            c = c * (1 + (Fbm(n * 260, (u + v) * 3, ns + 10, 2) - .5) * .07 + (Fbm(x * .9, y * .12, ns + 16, 2) + Fbm(x * .12, y * .9, ns + 17, 2) - 1) * .035);   // threads and weave
            Put(x, y, c, r);
        }
    }

    // ---- cut paper ----

    void PaperCut()
    {
        int n = 6 + place.Next(4), motif = place.Next(2); double start = R(place, .30, .45), wav = R(place, .8, 1.6);
        double cx = R(loc, .2, .8) * W, cy = H * R(place, .22, .34), cr = Math.Min(W, H) * R(place, .10, .17); int rings = 2 + place.Next(3); if (!sunHere) cx = -9.0 * W;   // the sun is on another screen
        var tops = new double[n, W];
        for (int k = 0; k < n; k++)
        {
            double t = k / (n - 1.0), off = R(place, 0, 999), a = H * R(place, .05, .11), b = H * (start + (.98 - start) * t);
            for (int x = 0; x < W; x++)
            {
                double u = (x / (double)H + xOff) * wav * (1 + .3 * t) + off, p;
                if (motif == 0) p = Math.Sin(u * 2.6) * .6 + Math.Sin(u * 5.1 + k) * .25 + (Fbm(u, k, ns, 2) - .5);   // hills
                else { double q = u * 1.7 - Math.Floor(u * 1.7), pk = .5 + .8 * Hash((int)Math.Floor(u * 1.7), k, ns); p = (1 - Math.Abs(q - .5) * 2) * pk * 1.9 - .7 + .10 * (Fbm(u * 12, k, ns, 3) - .5); }   // peaks
                tops[k, x] = b - a * p;
            }
        }
            for (int k = 1; k < n; k++)
            {   // little trees and houses cut along the edge of some sheets
                var pr = new Random(ns + k * 53 + monitor * 7); if (pr.NextDouble() < .35) continue; double sz = H * (.030 + .045 * k / n); var edge = new double[W]; for (int x = 0; x < W; x++) edge[x] = tops[k, x];
                for (double at = -sz; at < W + sz; at += sz * R(pr, .35, 2.6))
                {
                    if (Fbm(at / H * 2.5 + xOff + k * 7, 2, ns + 57, 2) < .47) continue; double hh = sz * R(pr, .8, 1.5), foot = edge[Math.Clamp((int)at, 0, W - 1)] + sz * .06; bool house = pr.NextDouble() < .13, round = pr.NextDouble() < .3; double hw = house ? hh * .36 : round ? hh * .30 : hh * .27;
                    for (int x = Math.Max(0, (int)(at - hw)); x < Math.Min(W, at + hw); x++)
                    {
                        double q = Math.Abs(x - at) / hw, up;
                        if (house) up = hh * .42 + hh * .34 * (1 - q); else if (round) up = hh * .62 + hh * .32 * Math.Sqrt(Math.Max(0, 1 - q * q)); else { up = 0; for (int tier = 0; tier < 3; tier++) { double tw = 1 - tier * .24, lo_ = .18 + tier * .24; if (q < tw) up = Math.Max(up, hh * (lo_ + .40 * (1 - q / tw))); } }
                        tops[k, x] = Math.Min(tops[k, x], foot - up);
                    }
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
                double fib = Fbm(x * .35, y * .35, ns + 12, 3) - .5 + .7 * (Fbm(x * .045 + k * 9, y * .32, ns + 18 + k, 3) - .5) + .8 * (Fbm(x / (double)H * 4 + k * 5, y / (double)H * 4, ns + 19, 3) - .5); col = col * (1 + fib * (dark ? .14 : .065));   // paper grain
                Put(x, y, col, r); sky[y * W + x] = k < 0 && d > cr * (1 + rings * .62);
            }
        });
        if (dark) { var r = new Random(ns); double u = H / 1440.0; Draw(g => { using var b = new GD.SolidBrush(Col(glow)); for (int i = 0; i < 40 * W / H; i++) { double x = r.NextDouble() * W, y = r.NextDouble() * H * start, s = R(r, 2, 7) * u; if (sky[(int)y * W + (int)x]) Star(g, b, x, y, s); } }); }
    }
}
