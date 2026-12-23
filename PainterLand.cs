using GD = System.Drawing;
using G2 = System.Drawing.Drawing2D;

namespace Brightness;

/// <summary>The 3D ground: its shape, how it's seen, lit and planted, and the water that mirrors it.
/// The camera stands at x = 0, z = 0 looking along z; distances are in units of roughly a kilometer.</summary>
sealed partial class Painter
{
    void Land()
    {
        variant = place.NextDouble();
        if (!ground) return;
        rough = place.NextDouble(); freq = R(place, .24, .42); envStart = R(place, 1.5, 4);
        amp = R(place, 3.6, 5.6); treeKind = place.Next(3); treeAmount = R(place, .35, 1);
        snowLine = 3.4 - 2.4 * winter + R(place, -.5, .5); treeLine = R(place, .7, 1.2);
        double above = R(place, .30, .5);
        switch (style)
        {
            case "Lake": waterLevel = 0; amp *= .95; above = R(place, .22, .42); break;
            case "Islands": waterLevel = 0; amp = R(place, .7, 1.5); freq = R(place, .35, .6); treeLine = place.NextDouble() < .6 ? 9 : 0; snowLine = 99; above = R(place, .3, .6); fogDist *= 1.2; break;
            case "Dunes": amp = R(place, .5, .9); freq = R(place, .45, .75); snowLine = 99; treeLine = -9; above = R(place, .4, .7); break;
            case "Canyon": amp = R(place, 1.2, 2.2); freq = R(place, .30, .48); snowLine = 99; treeLine = -9; above = R(place, .5, .8); break;
            case "Sea of clouds": amp = R(place, 3.2, 4.8); treeLine = -9; snowLine = 2.6 - 1.6 * winter; above = R(place, .45, .8); lowMist = 0; break;
            case "Far world": amp = R(place, 1.2, 3); snowLine = 99; treeLine = -9; above = R(place, .4, .8); MakePlanets(); break;
        }
        // above the highest ground close by, on all monitors
        double g = waterLevel > -9 ? waterLevel : double.NegativeInfinity;
        for (double x = -2; x <= 2; x += .1) for (double z = 0; z < 1.6; z += .1) g = Math.Max(g, Height(x, z, 6));
        camH = g + above;
    }

    double Height(double x, double z, int oct)
    {
        x += xOff;
        double px_ = x * freq, pz = z * freq + variant * 50;
        switch (style)
        {
            case "Mountains":
            {
                double env = Smooth(envStart * .5, envStart + 7, z);
                return env * amp * Math.Pow(Eroded(px_, pz, ns, oct) * 1.25, 1.25 + rough * .35) + .30 * Fbm(x * .7, z * .7, ns + 9, Math.Min(oct, 5)) * (1 - env * .5);
            }
            case "Lake":
            {
                double shore = z + (Fbm(x * .35, z * .2, ns + 8, 3) - .5) * 5, env = Smooth(envStart + 1.5, envStart + 9, shore);
                double near = Smooth(1.7, .8, z + (Fbm(x * 1.3, 3, ns + 11, 3) - .5) * 1.5) * .20;   // a bit of our own shore
                return env * amp * Math.Pow(Eroded(px_, pz, ns, oct) * 1.25, 1.2 + rough * .3) - .16 * (1 - env) + near + .05 * (Fbm(x * 2.5, z * 2.5, ns + 9, Math.Min(oct, 5)) - .5);
            }
            case "Islands":
            {
                double m = Fbm(px_, pz * .8, ns, 2), up = Smooth(.56, .56 + .05 + rough * .10, m + .05 * Fbm(x * 2.2, z * 2.2, ns + 4, 3) - .025) * Smooth(2.6, 5.5, z);
                if (up <= 0) return -.2;
                return up * amp * (.45 + .9 * Fbm(x * .9, z * .9, ns + 5, Math.Min(oct, 7))) + .22 * up * (Eroded(x * 2, z * 2, ns + 6, Math.Min(oct, 6)) - .3) - .2 * (1 - up);
            }
            case "Dunes":
            {
                double w = Fbm(px_ * .7, pz * .7, ns + 3, 3) * 2.4, q = pz * 1.1 + px_ * (rough < .5 ? -1 : 1) * (.7 + rough) + w, f = q - Math.Floor(q);
                double crest = f < .72 ? Smooth(0, .74, f) : 1 - (f - .72) / .28; crest = crest * .88 + .12 * Math.Sin(f * Math.PI);   // long windward side, steep slip face
                double size = .35 + .9 * Fbm(px_ * .8 + 7, pz * .8, ns + 5, 3);
                return amp * crest * size + amp * 1.1 * Fbm(px_ * .35, pz * .35, ns + 6, 3) * (.5 + .5 * Smooth(3, 14, z));
            }
            case "Canyon":
            {
                double n = Fbm(px_, pz, ns, Math.Min(oct, 8)) + .12 * (Eroded(x * 1.1, z * 1.1, ns + 3, Math.Min(oct, 7)) - .4), env = Smooth(1.2, 5, z);
                double s1 = Smooth(.47, .49, n), s2 = Smooth(.545, .56, n), s3 = Smooth(.62, .632, n);
                return env * amp * (.34 * s1 + .36 * s2 + .30 * s3 + .35 * (n - .4)) + .16 * Fbm(x * 1.5, z * 1.5, ns + 9, Math.Min(oct, 6));
            }
            case "Sea of clouds":
                return Math.Max(CloudTop(x, z, oct), Peaks(x, z, oct));
            default:
            {
                double env = Smooth(1.5, 9, z), h;
                if (rough < .4) h = env * (Spires(x * .42, z * .42, ns + 24) * amp * 1.15 + Spires(x * 1.1, z * 1.1, ns + 26) * amp * .32) * (.86 + .28 * Fbm(x * 5, z * 5, ns + 28, Math.Min(oct, 4)));
                else if (rough < .7) h = env * amp * Math.Pow(Eroded(px_, pz, ns, oct) * 1.2, 1.3);
                else h = env * amp * .5 * Fbm(px_, pz, ns, Math.Min(oct, 6));
                h += .25 * Fbm(x * .8, z * .8, ns + 9, Math.Min(oct, 6));
                for (int k = 0; k < 2; k++)
                {   // craters
                    double cs = k == 0 ? .45 : 1.3, gx = x * cs, gz = z * cs; int ix = (int)Math.Floor(gx), iz = (int)Math.Floor(gz);
                    if (Hash(ix, iz, ns + 20 + k) > .55) continue;
                    double ox = gx - ix - .5, oz = gz - iz - .5, d = Math.Sqrt(ox * ox + oz * oz) / (.18 + .26 * Hash(ix, iz, ns + 22 + k));
                    if (d < 1.15) h += .20 / cs * .45 * (d < .9 ? d * d * 1.6 - 1 : Smooth(1.15, .9, d) * .3);
                }
                return h;
            }
        }
    }

    /// <summary>Lone rock needles, about one to a cell.</summary>
    static double Spires(double x, double z, int s)
    {
        int ix = (int)Math.Floor(x), iz = (int)Math.Floor(z); double m = 0;
        for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++)
        {
            int a = ix + i, b = iz + j; double k = Hash(a, b, s); if (k < .35) continue;
            double dx = x - a - .2 - .6 * Hash(a, b, s + 1), dz = z - b - .2 - .6 * Hash(a, b, s + 40), d = Math.Sqrt(dx * dx + dz * dz) / (.22 + .3 * k);
            if (d < 1) m = Math.Max(m, k * Math.Pow(1 - d, 1.9) * 1.15);
        }
        return m;
    }

    double CloudTop(double x, double z, int oct)
    {
        double n = 0, a = .5, X = x * 1.05, Z = z * 1.05;
        for (int i = 0; i < Math.Min(oct, 6); i++) { double q = Math.Abs(2 * Value(X, Z, ns + 14 + i) - 1); n += a * Math.Sqrt(q * q + .012) * 1.1; a *= .44; (X, Z) = (1.6 * X - 1.2 * Z, 1.2 * X + 1.6 * Z); }
        return .46 * n + CloudBase(x, z);
    }
    double CloudBase(double x, double z) => .60 * Fbm(x * .30, z * .30, ns + 13, 2);
    double Peaks(double x, double z, int oct) => Smooth(3, 9, z) * amp * Math.Pow(Eroded(x * freq, z * freq + variant * 50, ns, oct) * 1.25, 1.5) - .25;

    const double Near = .22, Far = 90;

    /// <summary>For every column of the picture walks away from the camera, filling in ground from the bottom up.</summary>
    void March()
    {
        int steps = (int)(Math.Log(Far / Near) / .0055);
        var zs = new double[steps]; for (int i = 0; i < steps; i++) zs[i] = Near * Math.Exp(i * .0055);
        Parallel.For(0, W, x =>
        {
            double dx = (x + .5 - W / 2.0) / F, best = H, bestR = H, py = 1e9, pz = Near, pr = 1e9; bool wet = refl.Length > 0;
            for (int i = 0; i < steps; i++)
            {
                double z = zs[i], h0 = Height(dx * z, z, z > 25 ? 7 : 9), h = Math.Max(h0, waterLevel), y = Yh + (camH - h) / z * F;
                if (y < best) { Fill(x, y, best, py, y, pz, z); best = y; }
                if (wet)
                {
                    // the same ground seen from under the water: what the water mirrors
                    double r = Yh + (h0 - (2 * waterLevel - camH)) / z * F;
                    if (h0 > waterLevel && r > bestR + 0 || bestR == H && h0 > waterLevel && z > envStart * .5)
                    {
                        int from = bestR == H ? (int)Yh : (int)Math.Ceiling(bestR - .5), to = Math.Min(H - 1, (int)Math.Floor(r - .5));
                        for (int yy = Math.Max(0, from); yy <= to; yy++) if (refl[yy * W + x] == 0) refl[yy * W + x] = (float)z;
                        bestR = bestR == H ? r : Math.Max(bestR, r);
                    }
                    pr = r;
                }
                py = y; pz = z;
                if (best <= 0) break;
            }
            for (int y = 0; y < H; y++) { int k = y * W + x; sky[k] = cov[k] < .5f; if (cov[k] >= .995f || z2[k] > 0) continue; }
        });
    }

    void Fill(int x, double y0, double y1, double ya, double yb, double za, double zb)
    {
        for (int y = Math.Max(0, (int)Math.Floor(y0)); y <= Math.Min(H - 1, (int)Math.Ceiling(y1) - 1); y++)
        {
            double c = Math.Min(y1, y + 1) - Math.Max(y0, y); if (c <= 0) continue;
            double t = Math.Clamp((y + .5 - ya) / (yb - ya - 1e-9), 0, 1), z = 1 / (1 / za + (1 / zb - 1 / za) * t);
            int k = y * W + x;
            if (z1[k] == 0) { z1[k] = (float)z; cov[k] = (float)c; }
            else if (z > z1[k] * 1.03) { if (z2[k] == 0) z2[k] = (float)z; }
            else cov[k] += (float)c;
        }
    }

    void ShadeRow(int y)
    {
        var r = new Random(ns ^ (y + monitor * 5000) * 7919);
        for (int x = 0; x < W; x++)
        {
            int k = y * W + x; C c;
            if (z1[k] == 0) c = Sky(x, y);
            else
            {
                c = Ground(x, y, z1[k]);
                double cv = Math.Min(1, cov[k]);
                if (cv < .995) c = C.Lerp(z2[k] > 0 ? Ground(x, y, z2[k]) : Sky(x, y), c, cv);
            }
            Put(x, y, c, r);
        }
    }

    C Haze(double x)
    {
        var c = C.Lerp(mist, horizon, .5);
        if (showSun) { double d = (x - sunX) / (H * .5); c = C.Lerp(c, dark ? c + glow * .10 : glow, Math.Exp(-d * d) * .55); }
        return c;
    }
    double FogAt(double z, double h)
    {
        double f = 1 - Math.Exp(-Math.Pow(z / fogDist, 1.35));
        if (lowMist > 0) f = 1 - (1 - f) * (1 - lowMist * .75 * Math.Exp(-Math.Max(0, h) * 3.5) * Smooth(1.5, 7, z));
        return f;
    }

    C Ground(int x, int y, double z)
    {
        double dirX = (x + .5 - W / 2.0) / F, h = camH - (y + .5 - Yh) / F * z;   // where the line of sight is, which on a cliff is smoother than asking the ground
        if (h > waterLevel + .012 && waterLevel > -9) for (int i = 0; i < 10 && Height(dirX * z, z, 9) <= waterLevel; i++) z *= 1.0012;   // just short of a cliff
        double wx = dirX * z; if (waterLevel > -9 && h <= waterLevel + .012) h = Height(wx, z, 9);
        if (h <= waterLevel) { if (z == z1[y * W + x]) wet[y * W + x] = true; return C.Lerp(water, Haze(x), FogAt(z, 0)); }   // painted over later, but edges keep a bit of this
        double e = style == "Sea of clouds" ? .02 + z * .002 : .003 + z * .0013;
        double nx = Height(wx - e, z, 9) - Height(wx + e, z, 9), nz = Height(wx, z - e, 9) - Height(wx, z + e, 9), ny = 2 * e, nl = Math.Sqrt(nx * nx + ny * ny + nz * nz);
        nx /= nl; ny /= nl; nz /= nl;
        double sh = 1, t = .07 + z * .004;
        for (int i = 0; i < 13; i++) { double hh = Height(wx + lx * t, z + lz * t, 5); sh = Math.Min(sh, .5 + 7 * (h + ly * t + .03 - hh) / t); if (sh <= 0) { sh = 0; break; } t *= 1.42; }
        double dif = Math.Max(0, nx * lx + ny * ly + nz * lz) * sh, amb = .5 + .5 * ny, lit = Math.Clamp(dif * 1.15 + amb * (style == "Dunes" ? .26 : .10), 0, 1);
        if (dark) lit = Math.Pow(lit, 1.7) * (.55 + .45 * Smooth(H * 1.05, Yh, y));   // moonlight: deep shade, and darker underfoot
        double X = wx + xOff; C c;
        switch (style)
        {
            case "Dunes":
            {
                double rip = Math.Sin((z * 34 + X * 9 + Fbm(X * 2, z * 2, ns + 75, 3) * 9) * 2.2) * Smooth(5, 1.2, z) * .05;
                c = C.Lerp(sandShade, sandLit, Math.Clamp(lit * 1.1 + rip, 0, 1));
                c = c * (1 + (Hash(x, y, ns) - .5) * .05 * Smooth(6, 1, z));
                break;
            }
            case "Canyon":
            {
                double s = Fbm(h * 9 + .25 * Fbm(X * .8, z * .8, ns + 76, 3), 3, ns + 77, 3), flat = Smooth(.75, .95, ny);
                var a = C.Lerp(rockShade, sandShade, .4); var b = C.Lerp(rockLit, sandLit, s > .5 ? .9 : .2);
                c = C.Lerp(a, b, lit) * (1 + (s - .5) * .9 * (1 - flat));
                double bush = Smooth(.60, .66, Fbm(X * 9, z * 9, ns + 78, 4)) * flat * .55; c = C.Lerp(c, veg * (dark ? 1 : .6 + .6 * lit), bush);
                break;
            }
            case "Sea of clouds" when CloudTop(X, z, 9) >= Peaks(X, z, 9) - .015:
            {
                double soft = Math.Clamp(.62 * (nx * lx + ny * ly + nz * lz) * (.4 + .6 * sh) + .60 * Smooth(.06, .30, h - CloudBase(X, z)) - .08, 0, 1);
                if (dark) soft = Math.Pow(soft, 1.6) * .8;
                c = C.Lerp(cloudShade, dark ? C.Lerp(cloud, snowLit, .25) : cloud, soft);
                break;
            }
            case "Far world":
            {
                double st = Fbm(X * 2.5, z * 2.5, ns + 77, 5);
                c = C.Lerp(C.Lerp(rockShade, sandShade, .5), C.Lerp(rockLit, sandLit, .3 + .7 * st), lit) * (.86 + .28 * st);
                break;
            }
            default:
            {
                double tx = Fbm(X * 3, z * 3 + h * 4, ns + 77, 5);
                c = C.Lerp(rockShade, rockLit, lit) * (.80 + .40 * tx);
                if (treeLine > 0)
                {
                    double g = Smooth(treeLine + .25, treeLine - .2, h + (tx - .5) * .7) * Smooth(.45, .8, ny);
                    var gc = C.Lerp(veg * (dark ? .8 : .85), C.Lerp(veg, rockLit, dark ? .35 : .42), lit) * (.82 + .36 * Fbm(X * 14, z * 14, ns + 79, 3));
                    c = C.Lerp(c, gc, g);
                }
                double sn = Smooth(snowLine - .22, snowLine + .22, h + (tx - .5) * 1.1) * Smooth(.38, .62, ny + (tx - .5) * .3);
                if (style != "Islands" && winter > .72) sn = Math.Max(sn, Smooth(.55, .85, ny) * Smooth(.72, .9, winter) * Smooth(.35, .55, tx + .1));   // snow on the ground
                c = C.Lerp(c, C.Lerp(snowShade, snowLit, Math.Clamp(lit * 1.2, 0, 1)), sn);
                if (waterLevel > -9) c = C.Lerp(c, dark ? rockShade : snowLit, Smooth(.035, .005, h) * (dark ? .6 : .75));   // foam or wet shore
                break;
            }
        }
        return C.Lerp(c, Haze(x), FogAt(z, h));
    }

    // ---------------- trees ----------------

    readonly List<(double X, double Y, double Z)> spots = new();

    /// <summary>Somewhere on the ground to put things: visible, dry, not steep, between two distances.</summary>
    (double X, double Y, double Z)? Spot(double z0, double z1_, double margin = .08)
    {
        (double, double, double)? best = null; double flat = -1;
        for (int i = 0; i < 24000; i++)
        {
            if (i % 6000 == 5999) { if (best != null) break; z0 = i > 12000 ? .3 : z0 * .5; z1_ *= 2; }   // nothing there (a lake, say): look nearer and farther
            int x = (int)(R(loc, margin, 1 - margin) * W), y = (int)R(loc, Yh * .9, H * .95), k = y * W + x; double z = z1[k];
            if (z < z0 || z > z1_) continue;
            double wx = (x + .5 - W / 2.0) / F * z, h = Height(wx, z, 9); if (h <= waterLevel + .02) continue;
            double d = Math.Abs(Height(wx - .06, z, 6) - Height(wx + .06, z, 6)), ny = 1 / (1 + d * 8);
            if (ny > flat) { flat = ny; best = (x, y, z); if (ny > .93) break; }
        }
        return best;
    }

    void Trees()
    {
        if (treeLine <= 0) return;
        var r = new Random(ns + monitor); var list = new List<(double X, double Y, double Z, double H, double Lit, double J, double J2)>();
        int tries = (int)(W * (long)H / 130 * treeAmount);
        for (int i = 0; i < tries; i++)
        {
            int x = r.Next(W), y = r.Next((int)(Yh * .6), H); double a = r.NextDouble(), b = r.NextDouble(), j = r.NextDouble(); int k = y * W + x; double z = z1[k];
            if (z < .6 || z > 16) continue;
            double wx = (x + .5 - W / 2.0) / F * z, h = Height(wx, z, 8), X = wx + xOff;
            if (h < waterLevel + .02 || h > treeLine) continue;
            double e = .03, sx = (Height(wx - e, z, 7) - Height(wx + e, z, 7)) / (2 * e), sz = (Height(wx, z - e, 7) - Height(wx, z + e, 7)) / (2 * e);
            if (sx * sx + sz * sz > 1.4) continue;
            if (Fbm(X * .9, z * .9, ns + 90, 3) < .60 - .22 * treeAmount + a * .08) continue;
            // near ones cover many pixels, so keep fewer of them
            if (b > Math.Min(1, z * z / 10)) continue;
            double nl = 1 / Math.Sqrt(1 + sx * sx + sz * sz), lit = Math.Clamp((sx * lx + ly + sz * lz) * nl, 0, 1);
            list.Add((x, y, z, (treeKind == 1 ? .062 : .085) * (.6 + .8 * j) / z * F, lit, a, b));
        }
        list.Sort((p, q) => q.Z.CompareTo(p.Z));
        bool autumn = !dark && winter > .25 && winter < .75 && Math.Abs(date.Month - 10) <= 1;
        Draw(g =>
        {
            foreach (var t in list)
            {
                if (t.H < 2) continue;
                double fog = FogAt(t.Z, .3); var haze = Haze(t.X);
                var baseC = veg * (.75 + .5 * t.J);
                if (autumn && treeKind != 0 && t.J2 % .1 > (treeKind == 1 ? .03 : .075)) baseC = C.Lerp(Hsv(18 + t.J * 28, .55, .82), baseC, .25);
                var shade = C.Lerp(baseC * (dark ? .55 : .72), haze, fog); var lite = C.Lerp(C.Lerp(baseC, rockLit, (dark ? .30 : .32) * (.3 + .7 * t.Lit)), haze, fog);
                if (winter > .72 && treeKind == 0) lite = C.Lerp(lite, C.Lerp(snowLit, haze, fog), .45);
                if (treeKind == 1) Leafy(g, t.X, t.Y, t.H, shade, lite, (int)(t.J * 9999)); else Pine(g, t.X, t.Y, t.H, t.H * (treeKind == 2 ? .17 : .24), shade, lite, (int)(t.J * 9999));
            }
        });
    }

    void Pine(GD.Graphics g, double x, double y, double h, double hw, C shade, C lit, int seed)
    {
        int n = h < 10 ? 2 : h < 30 ? 4 : 7; var l = new List<GD.PointF> { P(x, y - h) }; var rr = new List<GD.PointF>();
        for (int i = 1; i <= n; i++)
        {
            double t = i / (double)n, w = hw * (.18 + .82 * t) * (.8 + .4 * Hash(i, 1, seed)), w2 = hw * (.18 + .82 * t) * (.8 + .4 * Hash(i, 2, seed)), yy = y - h * (1 - t * .92);
            l.Add(P(x - w, yy)); if (i < n) l.Add(P(x - w * .45, yy - h * .025));
            rr.Add(P(x + w2, yy)); if (i < n) rr.Add(P(x + w2 * .45, yy - h * .025));
        }
        var all = new List<GD.PointF>(l); for (int i = rr.Count - 1; i >= 0; i--) all.Add(rr[i]);
        using var bs = new GD.SolidBrush(Col(shade)); g.FillPolygon(bs, all.ToArray());
        if (h < 5) return;
        var side = lx > 0 ? new List<GD.PointF>(rr) : l.Skip(1).ToList(); side.Insert(0, P(x, y - h)); side.Add(P(x - (lx > 0 ? hw * .12 : -hw * .12), y - h * .08));
        using var bl = new GD.SolidBrush(Col(lit)); g.FillPolygon(bl, side.ToArray());
    }

    void Leafy(GD.Graphics g, double x, double y, double h, C shade, C lit, int seed)
    {
        using var bs = new GD.SolidBrush(Col(shade)); using var bl = new GD.SolidBrush(Col(lit));
        g.FillRectangle(bs, (float)(x - h * .035), (float)(y - h * .4), (float)(h * .07), (float)(h * .42));
        int n = h < 10 ? 2 : 6;
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < n; i++)
            {
                double a = Hash(i, 3, seed) * 6.28, d = Hash(i, 4, seed) * h * .2, r = h * (.17 + .12 * Hash(i, 5, seed)), cx = x + Math.Cos(a) * d * 1.2, cy = y - h * .62 + Math.Sin(a) * d;
                if (pass == 1) { cx += Math.Sign(lx) * r * .22; cy -= r * .25; r *= .72; }
                g.FillEllipse(pass == 0 ? bs : bl, (float)(cx - r), (float)(cy - r), (float)(r * 2), (float)(r * 2));
            }
    }

    // ---------------- water ----------------

    void Water()
    {
        var src = (byte[])px.Clone();
        C From(double x, double y)
        {
            int i = (Math.Clamp((int)y, 0, H - 1) * W + Math.Clamp((int)x, 0, W - 1)) * 4; return new(src[i + 2] / 255.0, src[i + 1] / 255.0, src[i] / 255.0);
        }
        double calm = style == "Lake" ? R(mood, .25, .9) : R(mood, .9, 1.6), waveS = R(mood, .8, 1.3);
        Parallel.For((int)Yh, H, y =>
        {
            var r = new Random(ns ^ y * 104729);
            double z = Math.Min(Far * .97, (camH - waterLevel) * F / Math.Max(.5, y + .5 - Yh));
            for (int x = 0; x < W; x++)
            {
                int k = y * W + x; double wx = (x + .5 - W / 2.0) / F * z;
                if (!wet[k]) continue;
                int b = k * 4; if (src[b] != bare![b] || src[b + 1] != bare[b + 1] || src[b + 2] != bare[b + 2]) continue;   // a tree stands in front
                double hh = Math.Min(-.001, Height(wx, z, 9));
                double X = wx + xOff, fade = Smooth(30, 3, z);
                double w1 = Fbm(X * 5 * waveS, z * 13 * waveS, ns + 80, 4) - .5, w2 = Fbm(X * 22 * waveS, z * 50 * waveS, ns + 81, 3) - .5, wind = Smooth(.35, .7, Fbm(X * .5, z * .9, ns + 82, 3));
                double slope = (w1 * .8 + w2 * .6 * fade) * calm * (.35 + .9 * wind);
                double my = Math.Clamp(y + slope * H * .055 * (.25 + (y - Yh) / (H - Yh)), Yh + 1, H - 1), mx = Math.Clamp(x + slope * H * .012, 0, W - 1);
                float rz = refl[(int)my * W + (int)mx]; double sy;
                if (rz > z) { double hr = (my + .5 - Yh) / F * rz - camH; sy = Yh + (camH - Math.Max(hr, 0)) / rz * F; }   // where that ground is in the picture
                else sy = 2 * Yh - my;
                var m = From(mx, Math.Max(0, sy));
                double down = Smooth(0, 1, (y - Yh) / (H - Yh)), fres = .92 - .55 * down + slope * .5;
                var c = C.Lerp(water * (1 + slope * .5), m, Math.Clamp(fres, .15, .96)) * (dark ? .92 : .97);
                if (showSun)
                {
                    double d = (x - sunX) / (H * (.018 + .10 * down)), sp = Smooth(.06, .30, slope + (Hash(x / 2, y, ns) - .5) * .12);
                    c = c + glow * (Math.Exp(-d * d) * (.10 + sp) * (dark ? .55 * moonLit : .5));
                }
                double foam = Smooth(-.05, -.002, hh) * Smooth(.42, .6, Fbm(X * 9, z * 9, ns + 83, 3)); c = C.Lerp(c, dark ? c * 1.6 : snowLit, foam * .5);
                Put(x, y, C.Lerp(c, Haze(x), FogAt(z, .4) * .8), r);
            }
        });
    }
}
