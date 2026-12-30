namespace Brightness;

/// <summary>Trees, grass and boulders. A few of each are drawn large, branch by branch, in this picture's light; the thousands
/// on the land are smaller copies of them, each with its own size, color and shadow on the ground.</summary>
sealed partial class Painter
{
    /// <summary>A drawing of one plant, 1 tall, standing at the middle of its lower edge. A: cover, L: light 0..1, S: snow or blossom, B: bark.
    /// Each next level is half the size.</summary>
    sealed class Sprite
    {
        public const int N = 320; public readonly double Wide; public readonly List<(int W, int H, float[] P)> Levels = new(); readonly float[] z; readonly int w;
        public Sprite(double wide) { Wide = wide; w = (int)(N * wide); Levels.Add((w, N, new float[w * N * 4])); z = new float[w * N]; Array.Fill(z, 1e9f); }
        void Dot(int x, int y, double a, double d, double l, double s, double b)
        {
            if (x < 0 || y < 0 || x >= w || y >= N || a <= .02) return; int k = y * w + x; var p = Levels[0].P; if (d > z[k] + .004) { if (p[k * 4] < 1) p[k * 4] = (float)Math.Max(p[k * 4], a); return; }
            float t = (float)a; p[k * 4 + 1] += ((float)l - p[k * 4 + 1]) * t; p[k * 4 + 2] += ((float)s - p[k * 4 + 2]) * t; p[k * 4 + 3] += ((float)b - p[k * 4 + 3]) * t; p[k * 4] = Math.Max(p[k * 4], t); if (a > .5) z[k] = (float)d;
        }
        /// <summary>A twig or needle from a to b (y up from the foot), r thick.</summary>
        public void Line(V3 a, V3 b, double r0, double r1, double l, double s = 0, double bark = 0)
        {
            double x0 = (a.X / Wide + .5) * w, y0 = (1 - a.Y) * N, x1 = (b.X / Wide + .5) * w, y1 = (1 - b.Y) * N, dx = x1 - x0, dy = y1 - y0, len = dx * dx + dy * dy + 1e-9; r0 *= N; r1 *= N; double m = Math.Max(r0, r1) + 1;
            for (int y = (int)(Math.Min(y0, y1) - m); y <= Math.Max(y0, y1) + m; y++) for (int x = (int)(Math.Min(x0, x1) - m); x <= Math.Max(x0, x1) + m; x++)
            {
                double t = Math.Clamp(((x + .5 - x0) * dx + (y + .5 - y0) * dy) / len, 0, 1), ex = x + .5 - x0 - dx * t, ey = y + .5 - y0 - dy * t, r = r0 + (r1 - r0) * t, d = Math.Sqrt(ex * ex + ey * ey);
                Dot(x, y, Math.Clamp(r - d + .5, 0, 1), Mix(a.Z, b.Z, t), bark > 0 ? l * (.75 - .5 * ex / Math.Max(1, r) * Side) : l, s, bark);
            }
        }
        public double Side;   // light from the right (1) or left (-1), for round trunks
        public void Pixel(int x, int y, double a, double l, double s, double b) => Dot(x, y, a, 0, l, s, b);
        public int Width => w;
        public Sprite Done()
        {
            var p = Levels[0].P; for (int k = 0; k < p.Length; k += 4) for (int i = 1; i < 4; i++) p[k + i] *= p[k];
            while (Levels[^1].H > 4)
            {
                var (W0, H0, q) = Levels[^1]; int W1 = Math.Max(1, W0 / 2), H1 = H0 / 2; var r = new float[W1 * H1 * 4];
                for (int y = 0; y < H1; y++) for (int x = 0; x < W1; x++) for (int i = 0; i < 4; i++) { int a = (y * 2 * W0 + x * 2) * 4 + i, b = (y * 2 * W0 + Math.Min(W0 - 1, x * 2 + 1)) * 4 + i; r[(y * W1 + x) * 4 + i] = (q[a] + q[b] + q[a + W0 * 4] + q[b + W0 * 4]) * .25f; }
                Levels.Add((W1, H1, r));
            }
            return this;
        }
    }

    Sprite Baked(int kind, int seed)
    {
        var r = new Random(seed); double side = Math.Sign(lx); double Lit(double x, double y, double z) { var n = new V3(x, y, z).Unit; return Math.Clamp(.30 + .80 * (n.X * lx + n.Y * ly + n.Z * lz), 0, 1); }
        switch (kind)
        {
            case 0: case 2:
            {   // fir; the slim one is kind 2
                double wide = kind == 2 ? .42 : .60, hw = wide * .44; var s = new Sprite(wide) { Side = side }; s.Line(new(0, 0, 0), new(0, .97, 0), .014, .002, .5, 0, 1);
                int rows = 30; for (int i = 0; i < rows; i++)
                {
                    double t = Math.Pow((i + r.NextDouble() * .7) / rows, .92), y = .09 + .89 * t, full = hw * Math.Pow(1 - t, .82) * (.80 + .20 * Math.Cos(i * 2.4)) + .008; int n = 8 + (int)(9 * (1 - t));
                    for (int j = 0; j < n; j++)
                    {
                        double a = r.NextDouble() * 6.283, snow = r.NextDouble() < .55 ? R(r, .5, 1) : .05, len = full * R(r, .62, 1.12), ca = Math.Cos(a), sa = Math.Sin(a), droop = len * R(r, .22, .50); V3 tip = new(ca * len, y - droop, sa * len);
                        for (int q = 1; q <= 9; q++)
                        {
                            double u = q / 9.0; V3 c = new(tip.X * u, y - droop * u * u, tip.Z * u); double nl = .030 * (1.15 - .5 * u) * (.6 + .6 * (1 - t));
                            for (int e = -1; e <= 1; e++)
                            {
                                double b = a + e * .95 + R(r, -.2, .2), l = Lit(Math.Cos(b) * .8, .55, Math.Sin(b) * .8) * (.22 + .78 * u) * R(r, .86, 1.08) * (.68 + .32 * t);
                                s.Line(c, new(c.X + Math.Cos(b) * nl, c.Y - nl * R(r, .15, .7), c.Z + Math.Sin(b) * nl), .0042, .0014, l, snow * Smooth(.15, .6, u));
                            }
                        }
                    }
                }
                return s.Done();
            }
            case 1:
            {   // broad-leaved: boughs, then leaves in round clumps
                var s = new Sprite(.92) { Side = side }; var clumps = new List<(V3 C, double R)>(); double lean = R(r, -.05, .05); V3 fork = new(lean, .30, 0); s.Line(new(0, 0, 0), fork, .030, .021, .55, 0, 1);
                int n = 13 + r.Next(6); for (int i = 0; i < n; i++) { double a = i * 2.4 + R(r, -.3, .3), h = (i + .5) / n, q = Math.Sqrt(Math.Max(0, 1 - Math.Pow(h * 1.7 - .75, 2))) * .25; V3 c = new(lean + Math.Cos(a) * q, .43 + .42 * h, Math.Sin(a) * q); clumps.Add((c, R(r, .085, .135))); s.Line(fork + new V3(0, R(r, -.05, .05), 0), c, .012, .004, .45, 0, 1); }
                V3 mid0 = new(lean, .58, 0);
                foreach (var (c, cr) in clumps) for (int i = 0; i < 420; i++)
                {
                    V3 v = new V3(R(r, -1, 1), R(r, -1, 1), R(r, -1, 1)); double l0 = v.Len; if (l0 > 1 || l0 < .2) continue; v = v * (1 / l0); double q = cr * R(r, .75, 1.08); V3 at = new(c.X + v.X * q, c.Y + v.Y * q * .85, c.Z + v.Z * q); var o = (at - mid0).Unit; var nn = (v * .65 + o * .6).Unit;
                    double l = Lit(nn.X, nn.Y, nn.Z) * R(r, .72, 1.12) * (.55 + .45 * Smooth(.05, .30, (at - mid0).Len)) * (.70 + .30 * Smooth(.38, .7, at.Y)); double lf = R(r, .004, .009), an = r.NextDouble() * 3.14; s.Line(at, new(at.X + Math.Cos(an) * lf, at.Y + Math.Sin(an) * lf, at.Z), .0062, .0045, l, nn.Y > .2 ? R(r, .3, 1) : 0);
                }
                return s.Done();
            }
            case 3:
            {   // the same, bare in winter
                var s = new Sprite(.92) { Side = side }; void Grow(V3 a, V3 dir, double len, double th, int depth)
                {
                    V3 b = a + dir * len; s.Line(a, b, th, th * .7, Lit(side * .5, .5, -.4) * .75, dir.Y < .8 ? .55 : .15, 1); if (depth == 0) return; int n = depth > 4 ? 3 : 2 + r.Next(2);
                    for (int i = 0; i < n; i++) { V3 d = (dir + new V3(R(r, -.75, .75), R(r, -.05, .45), R(r, -.75, .75))).Unit; Grow(depth > 4 ? a + dir * (len * R(r, .72, 1)) : b, d, len * R(r, .66, .84), th * .62, depth - 1); }
                }
                Grow(new(0, 0, 0), new V3(R(r, -.06, .06), 1, 0).Unit, .235, .021, 7); return s.Done();
            }
            case 4:
            {   // palm
                var s = new Sprite(1.05) { Side = side }; double lean = R(r, -.22, .22); V3 T(double t) => new(lean * t * t, .70 * t, 0); for (int i = 0; i < 24; i++) s.Line(T(i / 24.0), T((i + 1) / 24.0), .017 - .007 * i / 24, .015 - .007 * i / 24, i % 2 == 0 ? .6 : .42, 0, 1); V3 crown = T(1);
                int n = 15; for (int i = 0; i < n; i++)
                {
                    double a = i * 6.283 / n + R(r, -.2, .2), len = R(r, .30, .42), rise = R(r, .02, .36); V3 F(double t) => new(crown.X + Math.Cos(a) * len * t, crown.Y + rise * t - .52 * t * t * (.6 + len), Math.Sin(a) * len * t);
                    for (int q = 1; q < 34; q++) { double t = q / 34.0; V3 c = F(t), c1 = F(t + .03); s.Line(c, c1, .004, .003, .5); double nl = .085 * Math.Sin(Math.PI * Math.Min(1, t * .85 + .12)); for (int e = -1; e <= 1; e += 2) { V3 b = new(c.X + Math.Cos(a + e * 1.0) * nl * .8, c.Y - nl * R(r, .45, .8), c.Z + Math.Sin(a + e * 1.0) * nl * .8); s.Line(c, b, .0036, .001, Lit(Math.Cos(a) * .4 + e * .3, .7, Math.Sin(a) * .5) * R(r, .75, 1.05)); } }
                }
                for (int i = 0; i < 4; i++) { double a = i * 1.7; s.Line(crown + new V3(Math.Cos(a) * .022, -.025, Math.Sin(a) * .02), crown + new V3(Math.Cos(a) * .022, -.03, Math.Sin(a) * .02), .015, .015, .4, 0, 1); } return s.Done();
            }
            case 5:
            {   // a tuft of grass, some with flowers
                var s = new Sprite(1.5) { Side = side }; for (int i = 0; i < 90; i++) { double x = R(r, -.32, .32) * (r.NextDouble() + .3), h = R(r, .35, .88) * (1 - Math.Abs(x)), b = x * R(r, .5, 1.4) + R(r, -.16, .16), z = R(r, -.2, .2), l = R(r, .35, 1); V3 a = new(x, 0, z), m = new(x + b * .35, h * .6, z), e = new(x + b, h, z); s.Line(a, m, .010, .007, l * .55); s.Line(m, e, .007, .0015, l, .15); if (i % 11 == 0 && seed % 2 == 0) for (int k = 0; k < 6; k++) { double q = k * 1.047; s.Line(e, e + new V3(Math.Cos(q) * .035, Math.Sin(q) * .035, -.05), .014, .014, k % 2 == 0 ? 1 : .85, 2); } }
                return s.Done();
            }
            default:
            {   // boulder
                var s = new Sprite(1.7); int n = s.Width; double sq = R(r, .75, 1.1);
                for (int y = 0; y < Sprite.N; y++) for (int x = 0; x < n; x++)
                {
                    double h = 1 - (y + .5) / Sprite.N, u = ((x + .5) / n - .5) * 1.7; double Bump(double a, double b) => .78 * (Fbm(a * 2.1 + seed % 77, b * 2.1, seed + 3, 5)) + .16 * Math.Abs(2 * Fbm(a * 3.3, b * 3.3 + seed % 31, seed + 9, 4) - 1);
                    double b0 = Bump(u, h), rr = .60 + .40 * b0, ex = u / .78, ey = (h + .10) / (.95 * sq), d = Math.Sqrt(ex * ex + ey * ey) / rr; if (d > 1.02) continue; double nz = Math.Sqrt(Math.Max(0, 1 - Math.Min(1, d * d))), e = .012, gx = (Bump(u + e, h) - b0) / e, gy = (Bump(u, h + e) - b0) / e; var nn = new V3(ex - gx * .42, ey - gy * .42 + .1, -nz - .1).Unit;
                    s.Pixel(x, y, Smooth(1.015, .985, d), Math.Clamp(Lit(nn.X, nn.Y, nn.Z) * (.72 + .5 * b0) * (.55 + .45 * Smooth(0, .25, h)), 0, 1), Smooth(.42, .72, nn.Y), 1);
                }
                return s.Done();
            }
        }
    }

    struct Plant { public double X, Y, Z, H, Sx, Sy, Ex, Ey; public int S; public bool Flip; public C Shade, Lit, Snow, Bark; public double Cover, Fog; }

    /// <summary>Puts one down: up is where its top goes, ex half... its full width; put gets each pixel's index, cover, light, snow and bark.</summary>
    static void Stamp(Sprite s, double x, double y, double exX, double exY, double upX, double upY, bool flip, int w, int y0, int y1, Action<int, double, double, double, double> put)
    {
        double det = exX * upY - exY * upX; if (Math.Abs(det) < .2) return; double size = Math.Max(Math.Sqrt(upX * upX + upY * upY), 1); int lv = Math.Clamp((int)Math.Floor(Math.Log2(Sprite.N / size) + .25), 0, s.Levels.Count - 1); var (tw, th, p) = s.Levels[lv];
        double ax = Math.Abs(exX) * .5, ay = Math.Abs(exY) * .5; int xa = Math.Max(0, (int)(x + Math.Min(0, upX) - ax - 1)), xb = Math.Min(w - 1, (int)(x + Math.Max(0, upX) + ax + 1)), ya = Math.Max(y0, (int)(y + Math.Min(0, upY) - ay - 1)), yb = Math.Min(y1 - 1, (int)(y + Math.Max(0, upY) + ay + 1));
        for (int yy = ya; yy <= yb; yy++) for (int xx = xa; xx <= xb; xx++)
        {
            double dx = xx + .5 - x, dy = yy + .5 - y, u = (dx * upY - dy * upX) / det + .5, v = (exX * dy - exY * dx) / det; if (u <= 0 || u >= 1 || v < -.02 || v > 1.02) continue; if (flip) u = 1 - u;
            double fx = u * tw - .5, fy = (1 - v) * th - .5; int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy); fx -= ix; fy -= iy; double A = 0, L = 0, S = 0, B = 0;
            for (int j = 0; j < 2; j++) for (int i = 0; i < 2; i++) { int a = ix + i, b = iy + j; if (a < 0 || b < 0 || a >= tw || b >= th) continue; double q = (i == 0 ? 1 - fx : fx) * (j == 0 ? 1 - fy : fy); int k = (b * tw + a) * 4; A += q * p[k]; L += q * p[k + 1]; S += q * p[k + 2]; B += q * p[k + 3]; }
            if (A < .01) continue; put(yy * w + xx, A, L / A, S / A, B / A);
        }
    }

    /// <summary>In bands across the picture, all at once; within a band in the order given.</summary>
    void Bands(Action<int, int> band) { int n = Math.Max(4, Environment.ProcessorCount * 2); Parallel.For(0, n, i => band((int)(H * (long)i / n), (int)(H * (long)(i + 1) / n))); }

    void Plants(List<Plant> list, Sprite[] sprites, bool shadows)
    {
        list.Sort((p, q) => q.Z.CompareTo(p.Z)); front ??= new float[W * H];
        if (shadows)
        {
            var mask = new float[W * H]; var tint = dark ? new C(.42, .42, .42) : new C(.50, .60, .74);
            Bands((y0, y1) =>
            {
                foreach (var t in list) { if (t.H < 3) continue; double f = 1 - t.Fog; Stamp(sprites[t.S], t.X, t.Y, t.Ex, t.Ey, t.Sx, t.Sy, t.Flip, W, y0, y1, (k, a, l, s, b) => { if (!(a * f <= mask[k])) mask[k] = (float)(a * f); }); }
                for (int k = y0 * W; k < y1 * W; k++) if (mask[k] > .01f && !sky[k] && (wet.Length == 0 || !wet[k])) { var c = At(k % W, k / W); double m = mask[k] * (dark ? .30 + .7 * moonLit : .85); Set(k, new(c.R * Mix(1, tint.R, m), c.G * Mix(1, tint.G, m), c.B * Mix(1, tint.B, m))); }
            });
        }
        Bands((y0, y1) =>
        {
            foreach (var t in list) Stamp(sprites[t.S], t.X, t.Y, t.H * sprites[t.S].Wide, 0, 0, -t.H, t.Flip, W, y0, y1, (k, a, l, s, b) =>
            {
                var c = C.Lerp(C.Lerp(t.Shade, t.Lit, l), t.Bark * (.35 + 1.0 * l), Math.Min(1, b)); if (s > 1.2) c = t.Snow; else if (t.Cover > 0) c = C.Lerp(c, t.Snow * Mix(dark ? .16 : .60, dark ? .80 : 1, l), Smooth(.25, .85, s) * t.Cover * .85); Set(k, C.Lerp(At(k % W, k / W), c, Math.Min(1, a * 1.08))); if (a > .5) front[k] = (float)t.Z;
            });
        });
    }

    /// <summary>Where a point of the world is in the picture.</summary>
    (double X, double Y) Seen(double wx, double h, double z) => (W / 2.0 + wx / z * F, Yh + (camH - h) / z * F);

    /// <summary>How much sun gets to a place on the land.</summary>
    double Sun(double wx, double h, double z) { double sh = 1, t = .07 + z * .004; for (int i = 0; i < 9; i++) { sh = Math.Min(sh, .5 + 7 * (h + ly * t + .03 - Height(wx + lx * t, z + lz * t, 5)) / t); if (sh <= 0) return 0; t *= 1.6; } return sh; }

    Plant Planted(double x, double y, double z, double wx, double h, double tall, int sprite, double wide, bool flip, C shade, C lit, C bark, double fog)
    {
        double q = Math.Min(2.4, 1 / Math.Max(.2, ly)) * tall, dx = -lx * q, dz = -lz * q, z2_ = Math.Max(.2, z + dz); var tip = Seen(wx + dx, Height(wx + dx, z2_, 6), z2_); double n = Math.Sqrt(dx * dx + dz * dz) + 1e-9, zz = Math.Max(.2, z - dx / n * tall * wide * .8); var e = Seen(wx + dz / n * tall * wide * .8, h, zz); var o = Seen(wx, h, z); var haze = Haze(x);
        return new() { X = x, Y = y, Z = z, H = tall / z * F, Sx = tip.X - o.X, Sy = tip.Y - o.Y, Ex = e.X - o.X, Ey = e.Y - o.Y, S = sprite, Flip = flip, Shade = C.Lerp(shade, haze, fog), Lit = C.Lerp(lit, haze, fog), Bark = C.Lerp(bark, haze, fog), Snow = C.Lerp(snowLit, haze, fog), Fog = fog };
    }

    void Trees()
    {
        if (!ground || style == "Sea of clouds") return;
        var r = new Random(ns + monitor); var list = new List<Plant>(); bool snowy = winter > .72 && style is "Mountains" or "Lake" && winter > .72, autumn = !dark && winter > .25 && winter < .75 && Math.Abs(date.Month - 10) <= 1, tropic = style == "Islands" && treeKind == 1;
        int kind = tropic ? 4 : treeKind == 1 && snowy ? 3 : treeKind, look2 = treeKind == 1 && !tropic ? 0 : kind; const int V = 5;   // some firs among the others
        var kinds = new[] { kind, look2, 5, 6 }; var sprites = new Sprite[kinds.Length * V]; Parallel.For(0, sprites.Length, i => sprites[i] = Baked(kinds[i / V], ns % 9999 + i * 37));
        var bark = dark ? new C(.12, .075, .045) : new C(.46, .39, .37); var leaf = dark ? veg * 1.9 : C.Lerp(veg, new(.20, .46, .34), .38);
        double Slope(double wx, double z, out double lit) { double e = .03, sx = (Height(wx - e, z, 7) - Height(wx + e, z, 7)) / (2 * e), sz = (Height(wx, z - e, 7) - Height(wx, z + e, 7)) / (2 * e); lit = Math.Clamp((sx * lx + ly + sz * lz) / Math.Sqrt(1 + sx * sx + sz * sz), 0, 1); return sx * sx + sz * sz; }
        if (treeLine > 0)
        {
            int tries = (int)(W / (double)H * 11500 * treeAmount); double aspect = Math.Max(1, H / (double)W * 1.2); tries = (int)(tries * aspect); var spots_ = new (int X, int Y, double A, double B, double J, double K)[tries]; for (int i = 0; i < tries; i++) spots_[i] = (r.Next(W), r.Next((int)(Yh * .6), H), r.NextDouble(), r.NextDouble(), r.NextDouble(), r.NextDouble());
            var made = new Plant?[tries]; var (gx, gy, gz) = spot ?? default; double gw = spot == null || flat ? 0 : plot != null ? plotRoom : (find == "campfire" ? .30 : .13) / gz * F, deep = plot != null ? .32 : .10;
            Parallel.For(0, tries, i =>
            {
                var (x, y, a, b, j, j2) = spots_[i]; double z = z1[y * W + x]; if (z < .6 || z > 16) return;
                if (plot != null && gw > 0) { double ex = (x - gx) / gw, ez = (z - gz) / (gz * deep), e = Math.Sqrt(ex * ex + ez * ez) + (Fbm(x / gw * 5, z / gz * 9, ns + 94, 3) - .5) * .7; if (e < 1 || z < gz && Math.Abs(ex) < .7 + (Fbm(x / gw * 7, z / gz * 9, ns + 96, 3) - .5) * 1.2 && y - .13 / z * F < gy + gw * .10) return; }   // a clearing
                else if (gw > 0 && Math.Abs(x - gx) < gw && (Math.Abs(z - gz) < gz * .10 || z < gz && y - .13 / z * F < gy)) return;   // nothing in the way of the cabin or the fire
                double wx = (x + .5 - W / 2.0) / F * z, h = Height(wx, z, 8), X = wx + xOff; if (h < waterLevel + .02 || h > treeLine) return;
                if (Slope(wx, z, out var lit) > 1.4) return; double wood = Fbm(X * .9, z * .9, ns + 90, 3), edge = wood - (.60 - .22 * treeAmount + a * .08); if (edge < 0) return; if (b > Math.Min(1, z * z / 10)) return;   // near ones cover many pixels, so keep fewer of them
                bool other = j2 > .86 && !tropic; double tall = (kind is 1 or 3 && !other ? .066 : .088) * (.60 + .85 * j) * (.8 + .2 * Smooth(0, .06, edge)), fog = FogAt(z, .3); if (tall / z * F < 2) return;
                double sun = Sun(wx, h + tall * .6, z) * (dark ? .35 + .65 * moonLit : 1); var c = leaf * (.72 + .50 * a); bool turn = autumn && !tropic && !other && treeKind != 0 && Hash(i, 3, ns) > (treeKind == 1 ? .25 : .75); if (turn) c = C.Lerp(Hsv(18 + a * 28, .60, .86), c, .2);
                var litC = dark ? C.Lerp(c, C.Lerp(rockLit, glow, .3), .10 + .38 * sun * (.4 + .6 * lit)) : C.Lerp(c * 1.05, C.Lerp(c, new(.98, 1, .80), .46), .25 + .75 * sun); var sh = dark ? c * .45 : C.Lerp(c, rockShade, .35) * .52;
                var p = Planted(x, y, z, wx, h, tall, (other ? V : 0) + (int)(j2 * 997) % V, kind == 2 && !other ? .40 : .6, a > .5, sh, litC, bark, fog); p.Cover = snowy ? .95 : h > snowLine - .5 ? .6 : 0; made[i] = p;
            });
            foreach (var p in made) if (p is { } q) list.Add(q);
        }
        // grass and boulders near by, and boulders wherever nothing grows
        bool green = treeLine > 0 && style != "Far world"; int more = (int)(W / (double)H * 1100);
        for (int i = 0; i < more; i++)
        {
            int x = r.Next(W), y = r.Next((int)Yh, H); double a = r.NextDouble(), b = r.NextDouble(), j = r.NextDouble(), z = z1[y * W + x]; if (z < .24 || z > 6 || b > z * .9) continue; double wx = (x + .5 - W / 2.0) / F * z, h = Height(wx, z, 8); if (h < waterLevel + .012 || h > 2) continue; if (Slope(wx, z, out var lit) > .8) continue;
            double field = Fbm((wx + xOff) * 2.3, z * 2.3, ns + 93, 3); bool rock = style != "Dunes" && (field > (snowy ? .62 : .57) || a < .03) && j < .6; if (!rock && !green) continue; if (!rock && (field > .56 || snowy && (a < .85 || field < .42))) continue;
            double tall = rock ? .0065 + .030 * Math.Pow(j, 5) + .010 * a : .008 + .010 * a, fog = FogAt(z, .1); if (tall / z * F < 3) continue; double sun = Sun(wx, h + .01, z) * (dark ? .35 + .65 * moonLit : 1); var stone = style == "Canyon" ? C.Lerp(rockLit, sandLit, .5) : rockLit;
            C lo = rock ? C.Lerp(rockShade, rockLit, dark ? .06 : .18) : dark ? leaf * .5 : leaf * .62, hi = rock ? C.Lerp(rockShade, stone, .30 + (dark ? .30 : .52) * sun) : dark ? C.Lerp(leaf, rockLit, .15 + .3 * sun) : C.Lerp(leaf, new(.92, .98, .66), .22 + .28 * sun); if (snowy && !rock) hi = C.Lerp(hi, new(.80, .74, .62), .6);
            var p = Planted(x, y, z, wx, h, tall, (rock ? 3 : 2) * V + (int)(b * 9973) % V, 1.4, a > .5, lo, hi, rock ? hi : bark, fog); p.Cover = rock ? snowy || h > snowLine - .3 && style is "Mountains" or "Lake" ? 1 : 0 : 0; if (!rock) p.Snow = C.Lerp(C.Lerp(j < .5 ? accent : accent2, white, dark ? 0 : .25) * (dark ? .55 : 1), Haze(x), fog); if (rock) { p.Bark = p.Lit * .95; }
            list.Add(p);
        }
        if (list.Count > 0) Plants(list, sprites, true);
    }
}
