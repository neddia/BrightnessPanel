using GD = System.Drawing;

namespace Brightness;

/// <summary>Light and air: heaped clouds, sunbeams, the bloom round bright things, and the things that grow or stand in some places.</summary>
sealed partial class Painter
{
    /// <summary>Raises the moon until it's clear of the land.</summary>
    void Clear()
    {
        double x0 = sunX, y0 = sunY;
        for (int side = 0; side < 40; side++)
        {   // straight up if there's room, otherwise a little to either side
            sunX = Math.Clamp(x0 + (side + 1) / 2 * (side % 2 * 2 - 1) * W * .02, W * .12, W * .88);
            for (sunY = y0; sunY > sunR * 1.8; sunY -= H * .01)
            {
                bool ok = true; for (int i = 0; i < 90 && ok; i++) { double a = i * .2094, q = i < 30 ? 1.5 : i < 60 ? 1.1 : .6; int x = Math.Clamp((int)(sunX + Math.Cos(a) * sunR * q), 0, W - 1), y = Math.Clamp((int)(sunY + Math.Sin(a) * sunR * q), 0, H - 1); ok = sky[y * W + x]; }
                if (ok) return;
            }
        }
        (sunX, sunY) = (x0, y0);
    }

    /// <summary>Fair-weather clouds piled up over the horizon: round heads in the light, level bases in shade.</summary>
    C Heaps(double x, double y, C c) => Heaps(x, y, c, out _);
    C Heaps(double x, double y, C c, out double cover)
    {
        cover = 0;
        double sx = Math.Sign(lx) * .8;
        for (int k = 0; k < 3; k++)
        {
            // each cloud is a pile of round puffs, biggest in the middle, on a level base
            double foot = Yh * (.99 - .17 * k), f = 1.9 - .45 * k, X = x / H + xOff * .3, wide = .62 + .22 * k, cell = X / wide; if (y > foot || y < foot - H * (.34 + .18 * k)) continue;
            double pile = -1; int c0 = (int)Math.Floor(cell);
            for (int i = c0 - 1; i <= c0 + 1; i++)
            {
                double have = Hash(i, k, ns + 150); if (have < .42) continue; double mid_ = (i + .3 + .4 * Hash(i, k, ns + 151)) * wide, size = (.045 + .028 * k) * (.55 + .85 * Hash(i, k, ns + 152)), span = size * (2.0 + 2.2 * Hash(i, k, ns + 149)); if (Math.Abs(X - mid_) > span + size * 2.6) continue;
                if (showSun && Math.Abs(mid_ - (sunX / H + xOff * .3)) < span * .7 && Hash(i, k, ns + 148) < .8) continue;   // keep most of them off the sun
                for (int j = 0; j < 9; j++)
                {
                    double q = (j + .5) / 9 * 2 - 1, rad = size * (.45 + .75 * (1 - q * q)) * (.7 + .6 * Hash(i * 11 + j, k, ns + 147)), cx = mid_ + q * span, cy = rad * (.35 + 1.0 * Hash(i * 11 + j, k, ns + 146) * (1 - q * q)), dx = X - cx, dy = (foot - y) / H - cy; pile = Math.Max(pile, 1 - Math.Sqrt(dx * dx + dy * dy) / rad);
                }
            }
            if (pile < -.8) continue; double u = X * f + k * 13.7, v = (y - foot) / H * f, amp_ = H * (.085 + .045 * k);
            double Puff(double a, double b, int oct) { double n = 0, q = .5; for (int i = 0; i < oct; i++) { double w = Math.Abs(2 * Value(a * 5.2 + i * 7, b * 5.2, ns + 153 + k * 9 + i) - 1); n += q * (1 - w * w); q *= .5; (a, b) = (1.64 * a - 1.23 * b, 1.23 * a + 1.64 * b); } return n; }
            double b0 = Puff(u, v, 6), d = pile * 2.3 + (b0 - .60) * 4.2; if (d <= 0) continue;
            double al = Smooth(0, .30, d) * Smooth(foot + 1, foot - H * .012 * (1 + b0), y); if (al <= 0) continue;
            double a0 = Puff(u, v, 4), s1 = Puff(u + sx * .035, v - .040, 4), s2 = Puff(u + sx * .10, v - .11, 2), a2 = Puff(u, v, 2), low = Smooth(foot - amp_ * .9, foot, y);
            double lit = Math.Clamp(.66 + (s1 - a0) * -1.5 + (s2 - a2) * -.9 + .22 * (1 - Smooth(0, 1.2, d)) - .52 * low, 0, 1);
            var cc = dark ? C.Lerp(cloudShade, C.Lerp(cloud, glow, .12), lit * lit * (.30 + .70 * moonLit)) : C.Lerp(C.Lerp(cloudShade, rockShade, .12), cloud, lit);
            if (showSun) { double q = Math.Sqrt((x - sunX) * (x - sunX) + (y - sunY) * (y - sunY)) / H; cc = cc + glow * (Math.Exp(-q / .11) * Smooth(.8, 0, d) * (dark ? .4 * moonLit : .35)); }
            cover = Math.Max(cover, al); c = C.Lerp(c, C.Lerp(cc, C.Lerp(mist, horizon, .5), .50 - .16 * k), al * (dark ? .9 : .97));
        }
        return c;
    }

    /// <summary>What some places have, whether or not there's something to spot.</summary>
    void Props()
    {
        var r = new Random(ns + 501); var keep = new Random(ns + monitor * 91 + 7); double chance = r.NextDouble();
        (double X, double Y, double Z)? At_(double z0, double z1_)
        {
            for (int i = 0; i < 4000; i++)
            {
                int x = (int)(R(keep, .06, .94) * W), y = (int)R(keep, Yh, H * .92), k = y * W + x; double z = z1[k]; if (z < z0 || z > z1_) continue; if (plot != null && spot is var (sx, _, sz) && Math.Abs(x - sx) < plotRoom * 1.2 && Math.Abs(z / sz - 1) < .7) continue; double wx = (x + .5 - W / 2.0) / F * z, h = Height(wx, z, 9); if (h < waterLevel + .02) continue;
                if (Math.Abs(Height(wx - .08, z, 6) - Height(wx + .08, z, 6)) + Math.Abs(Height(wx, z - .08, 6) - Height(wx, z + .08, 6)) < .07) return (x, y, z);
            }
            return null;
        }
        if (style == "Far world" && chance < .65) { int n = 2 + r.Next(4); var l = new List<(double X, double Y, double Z)>(); for (int i = 0; i < n; i++) if (At_(1.1, 6) is { } p) l.Add(p); foreach (var (x, y, z) in l.OrderByDescending(q => q.Z)) Crystals(x, y, R(keep, .10, .20) / z * F, z, keep.Next()); }
        if (style == "Canyon" && wonderHere && chance < .5 && At_(2.4, 6) is { } a) Arch(a.X, a.Y, R(keep, .42, .60) / a.Z * F, a.Z);
        if (style == "Dunes" && wonderHere && chance < .5 && At_(1.8, 5) is { } o) Oasis(o.X, o.Y, o.Z, keep);
    }

    void Crystals(double x, double y, double s, double z, int seed)
    {
        var r = new Random(seed); int n = 7 + r.Next(5); var l = new (V3 At, V3 Up, V3 U, V3 V, double R, double Len)[n]; double turn = r.NextDouble() * 6;
        for (int i = 0; i < n; i++) { double a = turn + i * 2.4, q = i == 0 ? 0 : R(r, .12, .42), lean = i == 0 ? .08 : q * 1.3; V3 up = new V3(Math.Cos(a) * lean, 1, Math.Sin(a) * lean).Unit, u = up.Cross(new(0, .3, 1)).Unit; l[i] = (new(Math.Cos(a) * q, -.05, Math.Sin(a) * q), up, u, up.Cross(u), i == 0 ? .13 : R(r, .05, .10), i == 0 ? 1.0 : R(r, .30, .78)); }
        var tint = dark ? C.Lerp(accent, new(1, .40, .22), r.NextDouble()) : C.Lerp(C.Lerp(top, white, .35), accent, r.NextDouble() < .4 ? .45 : .08); double glow_ = dark ? .55 : .12; var hue = tint;
        if (dark) Splat(x, y - s * .3, s * .9, tint, .20);
        Sculpt(x, y, s, new(-.95, 0, -.95), new(.95, 1.1, .95), p =>
        {
            var h = new Hit(9, 0); for (int i = 0; i < l.Length; i++)
            {
                var c = l[i]; V3 q = p - c.At; double t = q.Dot(c.Up), a = Math.Abs(q.Dot(c.U)), b = Math.Abs(q.Dot(c.V)), hex = Math.Max(a, a * .5 + b * .866); h.Add(Math.Max(Math.Max(hex - c.R, (hex * 1.5 + t - c.Len) * .555), -t), i);
            }
            h.Add(Egg(p, new(0, -.04, 0), new(.52, .13, .48)) + (Fbm3(p * 7, 91, 3) - .5) * .08, 99); return h;
        }, (p, n, m) =>
        {
            if (m == 99) return new(C.Lerp(rockShade, rockLit, .55)); var c = l[m]; double t = Math.Clamp((p - c.At).Dot(c.Up) / c.Len, 0, 1), vein = Fbm3(p * 9, 92, 3); return new(C.Lerp(hue * .75, C.Lerp(hue, white, dark ? .25 : .55), t * .7 + vein * .3) * (dark ? .45 + .75 * t : 1), .95, glow_ * (.35 + .65 * t), .5);
        }, pitch: .2, ground: true, haze: FogAt(z, .1), hidden: Nearer(z), lights: dark ? new[] { (new V3(0, .35, -.3), tint * .8, .5) } : null);
        if (dark) lamps.Add((x, y - s * .55, s * .16, tint, .16));
    }

    void Arch(double x, double y, double s, double z)
    {
        int d = lx > 0 ? 1 : -1; var a = C.Lerp(rockLit, dark ? sandLit : C.Lerp(sandLit, new(1, .90, .82), .55), .3); var b = C.Lerp(rockLit, rockShade, .35);
        Sculpt(x, y, s, new(-.85, 0, -.40), new(.85, 1.02, .40), p =>
        {
            V3 q = new(p.X / 1.15, p.Y / 1.02 - .16, p.Z); double an = Math.Atan2(q.Y, q.X), thick = .135 + .055 * Math.Sin(an * 2.3 + 1) + (q.Y < 0 ? -q.Y * .35 : 0), l = Math.Sqrt(q.X * q.X + Math.Max(q.Y, 0) * Math.Max(q.Y, 0)) - .52, t = Math.Sqrt(l * l * 1.1 + q.Z * q.Z * .8) - thick;
            t = Melt(t, Rod(p, new(-.95, -.05, .1), new(.95, -.05, -.1), .12, .12), .16); double n = Fbm3(new(p.X * 4, p.Y * 9, p.Z * 4), ns + 31, 4), beds = Fbm(p.Y * 15 + p.X, 3, ns + 32, 3); return new((t + (n - .5) * .13 + (beds - .5) * .06) * .62, 0);
        }, (p, n, m) => { double st = .5 * Fbm(p.Y * 9 + p.X * .7, 3, ns + 33, 3) + .5 * Fbm(p.Y * 40 + p.X * 2, 9, ns + 34, 2); return new(C.Lerp(b, a, Smooth(.35, .62, st)) * (.72 + .5 * Fbm3(p * 9, ns + 35, 3))); }, yaw: .35 * d, pitch: .14, dir: d, ground: true, haze: FogAt(z, .3), hidden: Nearer(z));
    }

    /// <summary>Palms round a pool.</summary>
    void Oasis(double x, double y, double z, Random r)
    {
        double w = .16 / z * F, hh = w * Math.Clamp(camH / z, .10, .4); var src = (byte[])px.Clone();
        for (int yy = Math.Max(1, (int)(y - hh * 1.3)); yy < Math.Min(H, y + hh * 1.3); yy++) for (int xx = Math.Max(0, (int)(x - w * 1.3)); xx < Math.Min(W, x + w * 1.3); xx++)
        {
            double dx = (xx - x) / w, dy = (yy - y) / hh, d = Math.Sqrt(dx * dx + dy * dy) + (Fbm(dx * 2 + 5, dy * 1.4, ns + 160, 3) - .5) * .5; var c = At(xx, yy); c = C.Lerp(c, C.Lerp(veg, sandLit, dark ? .1 : .3), Smooth(1.25, .95, d) * .75);
            if (d < 1) { int my = Math.Clamp((int)(Yh - (yy - y + hh) * 3 - H * .05), 0, H - 1); var sk = Sky(xx, my, false); c = C.Lerp(c, C.Lerp(water, sk, .62) * (.94 + .12 * Fbm(xx / w * 9, yy / hh * 9, ns + 161, 2)), Smooth(1, .90, d)); } Set(yy * W + xx, c);
        }
        var sprites = new Sprite[6]; Parallel.For(0, 6, i => sprites[i] = Baked(i < 4 ? 4 : 5, ns % 9999 + 400 + i * 2 + 1)); var l = new List<Plant>(); var leaf = dark ? veg * 2 : C.Lerp(veg, new(.24, .54, .36), .5); var bark = dark ? new C(.14, .09, .05) : new C(.62, .52, .44);
        for (int i = 0; i < 26; i++)
        {
            double a = r.NextDouble() * 6.283, q = R(r, 1.22, 1.6); bool palm = i < 10; int xx = Math.Clamp((int)(x + Math.Cos(a) * w * q), 0, W - 1), yy = Math.Clamp((int)(y + Math.Sin(a) * hh * q), 0, H - 1); double zz = z1[yy * W + xx]; if (zz == 0 || Math.Abs(zz - z) > z * .3) continue; double wx = (xx + .5 - W / 2.0) / F * zz, h = Height(wx, zz, 9), sun = Sun(wx, h + .03, zz);
            l.Add(Planted(xx, yy, zz, wx, h, palm ? R(r, .11, .20) : R(r, .018, .035), palm ? i % 4 : 4 + i % 2, .8, r.Next(2) == 0, leaf * .5, dark ? C.Lerp(leaf, rockLit, .4 * sun) : C.Lerp(leaf, new(.96, 1, .74), .25 + .25 * sun), bark, FogAt(zz, .1)));
        }
        if (l.Count > 0) Plants(l, sprites, true);
    }

    // ---------------- finishing ----------------

    /// <summary>Sunbeams, bloom, a little contrast, vignette, and a last guarantee that night pictures hold no blue.</summary>
    void Finish()
    {
        const int Q = 4; int w = (W + Q - 1) / Q, h = (H + Q - 1) / Q; var bright = new float[w * h * 3]; bool flat = style is "Silk" or "Paper cut"; bool beams = showSun && !flat; var open = new float[beams ? w * h : 0];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                double r = 0, g = 0, b = 0, o = 0; int n = 0; for (int j = 1; j < Q; j += 2) for (int i = 1; i < Q; i += 2) { int xx = Math.Min(W - 1, x * Q + i), yy = Math.Min(H - 1, y * Q + j); var c = At(xx, yy); r += c.R; g += c.G; b += c.B; n++; if (beams && sky[yy * W + xx]) o += .3 * c.R + .6 * c.G + .1 * c.B; }
                int k = y * w + x; r /= n; g /= n; b /= n; double lum = .3 * r + .6 * g + .1 * b, keep = dark ? Smooth(.38, .85, lum) : Smooth(.90, 1, lum) * .8; bright[k * 3] = (float)(r * keep); bright[k * 3 + 1] = (float)(g * keep); bright[k * 3 + 2] = (float)(b * keep);
                if (beams) { double dx = (x * Q - sunX) / H, dy = (y * Q - sunY) / H; open[k] = (float)(o / n * Math.Exp(-(dx * dx + dy * dy) / (dark ? .012 : .05))); }
            }
        });
        var wide = (float[])bright.Clone(); Blur(bright, w, h, 3, Math.Max(1, (int)(H * .0035 / Q * 2))); Blur(wide, w, h, 3, Math.Max(1, (int)(H * .022 / Q)));
        var rays = new float[open.Length];
        if (beams)
        {
            Parallel.For(0, h, y => { for (int x = 0; x < w; x++) { double sx = sunX / Q, sy = sunY / Q, s = 0, a = 1, n = 0; for (int i = 0; i < 40; i++) { double t = i / 40.0 * .96; int xx = (int)(x + (sx - x) * t), yy = (int)(y + (sy - y) * t); if (xx >= 0 && yy >= 0 && xx < w && yy < h) s += open[yy * w + xx] * a; n += a; a *= .975; } rays[y * w + x] = (float)(s / n); } });
            Blur(rays, w, h, 1, 2);
        }
        double Pull(float[] f, int n, int i, double x, double y) { x = Math.Clamp(x, 0, w - 1.001); y = Math.Clamp(y, 0, h - 1.001); int a = (int)x, b = (int)y, a1 = Math.Min(w - 1, a + 1), b1 = Math.Min(h - 1, b + 1); x -= a; y -= b; return Mix(Mix(f[(b * w + a) * n + i], f[(b * w + a1) * n + i], x), Mix(f[(b1 * w + a) * n + i], f[(b1 * w + a1) * n + i], x), y); }
        double near = flat ? .06 : dark ? .30 : .10, far = flat ? .06 : dark ? .34 : .13, shine = dark ? .55 * moonLit : .34; var ray = dark ? glow : C.Lerp(glow, new(1, .97, .88), .5);
        Parallel.For(0, H, y =>
        {
            var r = new Random(ns ^ y * 7919); double vy = (y / (double)H - .5) * 2;
            for (int x = 0; x < W; x++)
            {
                double vx = (x / (double)W - .5) * 2, k = 1 - (dark ? .30 : .09) * Smooth(.35, 1.7, vx * vx * .8 + vy * vy * .8), bx = (x + .5) / Q - .5, by = (y + .5) / Q - .5; var c = At(x, y);
                C add = new(near * Pull(bright, 3, 0, bx, by) + far * Pull(wide, 3, 0, bx, by), near * Pull(bright, 3, 1, bx, by) + far * Pull(wide, 3, 1, bx, by), near * Pull(bright, 3, 2, bx, by) + far * Pull(wide, 3, 2, bx, by)); if (beams) add = add + ray * (Pull(rays, 1, 0, bx, by) * shine);
                c = new(1 - (1 - c.R) * (1 - Math.Min(1, add.R)), 1 - (1 - c.G) * (1 - Math.Min(1, add.G)), 1 - (1 - c.B) * (1 - Math.Min(1, add.B)));   // screen: never burns out
                double S(double v) { v = Math.Clamp(v, 0, 1); return Mix(v, v * v * (3 - 2 * v), dark ? .10 : .16); }
                c = new C(S(c.R), S(c.G), S(c.B)) * k; if (dark) c.B = Math.Min(c.B, Math.Min(c.R, c.G) * .86);
                Put(x, y, c, r);
            }
        });
    }

    /// <summary>Three passes of a box blur, which is close to a Gaussian one.</summary>
    static void Blur(float[] f, int w, int h, int n, int r)
    {
        for (int pass = 0; pass < 3; pass++)
        {
            Parallel.For(0, h, y => { var t = new float[w * n]; for (int i = 0; i < n; i++) { double s = 0; for (int q = -r; q <= r; q++) s += f[(y * w + Math.Clamp(q, 0, w - 1)) * n + i]; for (int x = 0; x < w; x++) { t[x * n + i] = (float)(s / (2 * r + 1)); s += f[(y * w + Math.Min(w - 1, x + r + 1)) * n + i] - f[(y * w + Math.Max(0, x - r)) * n + i]; } } Array.Copy(t, 0, f, y * w * n, w * n); });
            Parallel.For(0, w, x => { var t = new float[h * n]; for (int i = 0; i < n; i++) { double s = 0; for (int q = -r; q <= r; q++) s += f[(Math.Clamp(q, 0, h - 1) * w + x) * n + i]; for (int y = 0; y < h; y++) { t[y * n + i] = (float)(s / (2 * r + 1)); s += f[(Math.Min(h - 1, y + r + 1) * w + x) * n + i] - f[(Math.Max(0, y - r) * w + x) * n + i]; } } for (int y = 0; y < h; y++) for (int i = 0; i < n; i++) f[(y * w + x) * n + i] = t[y * n + i]; });
        }
    }
}
