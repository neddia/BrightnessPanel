using GD = System.Drawing;
using G2 = System.Drawing.Drawing2D;
namespace Brightness;

/// <summary>Things to look through: a cave mouth, a window, a porthole. Rare, and dealt fresh each time: another opening,
/// another material, other things lying about, and always something in the frame that's worth finding.</summary>
sealed partial class Painter
{
    void Frame()
    {
        if (frame == "") return; var r = new Random(ns + 800);
        if (frame == "cave") Cave(r); else if (frame == "window") Window(r); else Porthole(r);
    }

    void Cave(Random r)
    {
        bool ice = !dark && r.NextDouble() < .55; double cx = W * R(r, .38, .62), cy = H * R(r, .42, .52), rx = W * (portrait ? .40 : R(r, .30, .40)), ry = H * (portrait ? R(r, .30, .36) : R(r, .35, .41)), pw = R(r, 1.7, 3.2), rag = ice ? .10 : .22, tilt = R(r, -.35, .35);
        bool second = r.NextDouble() < .45; double sx = cx < W / 2.0 ? W * .90 : W * .10, sy = H * R(r, .18, .34), sr = Math.Min(W, H) * R(r, .08, .13);   // another, smaller hole
        C deep, blue, aqua; if (ice) { double hue = R(r, 182, 216); deep = Hsv(hue + 8, .84, .22); blue = Hsv(hue, .72, .68); aqua = Hsv(hue - 16, .34, .97); } else { deep = Pick(Hsv(218, .42, .16), Hsv(18, .6, .03)); blue = Pick(C.Lerp(rockShade, new(.42, .40, .48), .5), new(.16, .09, .045)); aqua = Pick(C.Lerp(rockLit, new(.98, .92, .84), .6), new(.52, .33, .17)); }
        double Hole(double x, double y, double ax, double ay, double qx, double qy, double p_, int s, out double nx, out double ny)
        {
            double dx = (x - ax) / qx, dy = (y - ay) / qy; (dx, dy) = (dx * Math.Cos(tilt) + dy * Math.Sin(tilt) * .5, dy * Math.Cos(tilt) - dx * Math.Sin(tilt) * .5); double an = Math.Atan2(dy, dx); nx = Math.Cos(an); ny = Math.Sin(an); double q = Math.Pow(Math.Pow(Math.Abs(dx), p_) + Math.Pow(Math.Abs(dy), p_), 1 / p_);
            return q / (1 + .36 * (Fbm(nx * 1.6 + 5, ny * 1.6 + 5, ns + s, 3) - .5) + rag * (Fbm(nx * 7 + 5, ny * 7 + 5, ns + s + 1, ice ? 3 : 5) - .5)) - 1;
        }
        var wall = new float[W * H]; var view = (byte[])px.Clone();
        Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                double d = Hole(x, y, cx, cy, rx, ry, pw, 520, out double nx, out double ny); if (second) { double d2 = Hole(x, y, sx, sy, sr, sr * 1.2, 2, 540, out double mx, out double my) * .8; if (d2 < d) { d = d2; nx = mx; ny = my; } }
                if (d < -.006) continue; double dd = Math.Max(0, d), z = Math.Log(1 + dd * 1.6), u = nx * 2.4, v = ny * 2.4, light = Math.Exp(-dd * (ice ? 1.55 : 2.0)); C c;
                double warp = .5 * Fbm(u * 1.5 + 9, v * 1.5 + z * 3, ns + 522, 3), c1 = Cell(u * 2.4 + warp, v * 2.4 + z * 7 + warp, ns + 523, out var id);
                if (ice)
                {
                    double c2 = Cell(u * 6 + warp, v * 6 + z * 17, ns + 526, out _), cup = Smooth(.05, .75, c1), veins = Smooth(.035, 0, Math.Abs(Fbm(u * 2 + z * 2, v * 2 + z, ns + 529, 5) - .5)), lit = Math.Clamp(light * (.52 + .55 * cup * cup + .20 * Smooth(.1, .8, c2) + .16 * (.5 - ny * .28 + .22 * Math.Sin(id * 6.28))) + .06, 0, 1);
                    c = lit < .5 ? C.Lerp(deep, blue, lit * 2) : C.Lerp(blue, aqua, (lit - .5) * 2); c = C.Lerp(c, white, .75 * Math.Exp(-dd * 26) + .22 * veins * light + .35 * Smooth(.80, 1.0, cup) * light);
                }
                else
                {   // rock: ledges running round the mouth, lit where they face it
                    double X = x / (double)H, Y = y / (double)H; double Bump(double a, double b) => Eroded(a * 2.2 + 7, b * 3.6, ns + 530, 7) + .35 * Fbm(a * 9, b * 14, ns + 531, 4); const double e = .004; double b0 = Bump(X, Y), gx = Bump(X + e, Y) - b0, gy = Bump(X, Y + e) - b0, face = Math.Clamp(.5 + (gx * nx + gy * ny) * 26, 0, 1); double lit = Math.Clamp(light * (.16 + .95 * face) * (.65 + .6 * b0) + .02, 0, 1);
                    c = lit < .4 ? C.Lerp(deep, blue, lit * 2.5) : C.Lerp(blue, aqua, (lit - .4) / .6); c = C.Lerp(c, aqua * 1.05, .55 * Math.Exp(-dd * 34));
                }
                wall[y * W + x] = (float)light; double a = Math.Clamp((d + .006) / .006, 0, 1); Set(y * W + x, C.Lerp(At(x, y), c, a)); if (a > .5) sky[y * W + x] = false;
            }
        });
        double side = cx < W / 2.0 ? 1 : -1, q0 = Math.Min(H, W * 1.2); bool Open(int k) => wall[k] <= 0;
        if (ice)
        {   // something has been frozen in here for a long time
            var ids = new[] { "bones", "head", "hand", "watch", "chess", "umbrella", "chair", "jelly", "ring" }; var id = ids[r.Next(ids.Length)]; if (id == thing) id = "bones"; var before = (byte[])px.Clone(); double s = q0 * (id == "bones" ? .17 : .30), x = side > 0 ? W - q0 * .19 : q0 * .19, y = H * (portrait ? .90 : .84);
            Put3(Make(id, r.Next(50)), x, y, s, R(r, -.7, .7), R(r, -.5, .5), .15, 0, Open, false);
            Parallel.For(0, W * H, k => { if (px[k * 4] == before[k * 4] && px[k * 4 + 2] == before[k * 4 + 2] && px[k * 4 + 1] == before[k * 4 + 1]) return; int xx = k % W, yy = k / W; var o = new C(before[k * 4 + 2] / 255.0, before[k * 4 + 1] / 255.0, before[k * 4] / 255.0); var n = At(xx, yy); double lum = .3 * n.R + .6 * n.G + .1 * n.B, vein = Fbm(xx / (H * .03), yy / (H * .05), ns + 545, 4); Set(k, C.Lerp(o, C.Lerp(deep, aqua, lum * .85), .30 + .38 * vein)); });
        }
        else
        {
            if (r.NextDouble() < .6)
            {   // someone was here before, and drew
                var ochre = Pick(new(.66, .26, .14), new(.72, .30, .12)); double x0 = side > 0 ? W * .97 - q0 * .30 : W * .03, y0 = H * (portrait ? .80 : .60), u = q0 * .10; var old = (byte[])px.Clone();
                Draw(g =>
                {
                    using var pen = new GD.Pen(Col(ochre), (float)(u * .075)) { StartCap = G2.LineCap.Round, EndCap = G2.LineCap.Round, LineJoin = G2.LineJoin.Round }; using var b = new GD.SolidBrush(Col(ochre)); void L(double ox, double oy, params double[] p) => g.DrawCurve(pen, Enumerable.Range(0, p.Length / 2).Select(i => P(ox + p[i * 2] * u, oy + p[i * 2 + 1] * u)).ToArray());
                    for (int i = 0; i < 3; i++)
                    {   // deer, running
                        double ox = x0 + u * (.3 + i * 1.05), oy = y0 + u * (.55 + .5 * (i % 2)); g.FillEllipse(b, (float)(ox - u * .05), (float)oy, (float)(u * .62), (float)(u * .24)); L(ox, oy, .52, .10, .66, -.10, .80, -.16); L(ox, oy, .70, -.14, .66, -.34, .78, -.48); L(ox, oy, .72, -.16, .84, -.32, .80, -.44); L(ox, oy, .50, .18, .62, .38, .74, .46); L(ox, oy, .44, .20, .46, .42, .56, .56); L(ox, oy, .02, .16, -.10, .36, -.26, .42); L(ox, oy, .08, .18, .04, .42, -.08, .56);
                    }
                    for (int i = 0; i < 2; i++) { double ox = x0 + u * (.5 + i * 1.5), oy = y0 + u * 2.0; g.FillEllipse(b, (float)(ox - u * .15), (float)(oy - u * .12), (float)(u * .30), (float)(u * .34)); for (int f = 0; f < 5; f++) { double a = -2.5 + f * .42; L(ox, oy, Math.Cos(a) * .1, Math.Sin(a) * .1, Math.Cos(a) * (f == 0 ? .28 : .40), Math.Sin(a) * (f == 0 ? .28 : .40)); } }   // hands
                    for (int i = 0; i < 9; i++) { double a = i * .698; L(x0 + u * 2.9, y0 - u * .15, Math.Cos(a) * .24, Math.Sin(a) * .24, Math.Cos(a) * .36, Math.Sin(a) * .36); } g.DrawEllipse(pen, (float)(x0 + u * 2.74), (float)(y0 - u * .31), (float)(u * .32), (float)(u * .32));
                });
                Parallel.For(0, W * H, k => { int i = k * 4; if (px[i] == old[i] && px[i + 1] == old[i + 1] && px[i + 2] == old[i + 2]) return; var o = new C(old[i + 2] / 255.0, old[i + 1] / 255.0, old[i] / 255.0); if (Open(k)) { Set(k, o); return; } double worn = Smooth(.34, .52, Fbm(k % W / (H * .012), k / W / (H * .012), ns + 548, 4)); double lum = Math.Min(1, (.3 * o.R + .6 * o.G + .1 * o.B) * 1.7 + (dark ? .10 : .22)); Set(k, C.Lerp(o, ochre * lum, .82 * worn)); });
            }
            int n = 2 + r.Next(3); for (int i = 0; i < n; i++) { double x = (side > 0 ? .06 + .12 * i : .94 - .12 * i) * W, y = H * (.99 - .03 * (i % 2)); Crystals(x, y, q0 * R(r, .10, .20), .01, r.Next()); }   // crystals by the wall
            Lamps();
        }
    }

    void Window(Random r)
    {
        double q = Math.Min(H, W * 1.15), x0 = W * (portrait ? .13 : R(r, .17, .25)), x1 = W - x0, y0 = H * (portrait ? .16 : .10), y1 = H * (portrait ? .68 : .77), bar = q * .012, fr = q * .038; int cols = r.Next(1, 4), rows = r.Next(1, 4); bool arch = r.NextDouble() < .35, round = !arch && !portrait && r.NextDouble() < .2; if (portrait) { cols = Math.Min(cols, 2); rows++; } if (round) { double c0 = W / 2.0, rr = (y1 - y0) / 2; x0 = c0 - rr * 1.15; x1 = c0 + rr * 1.15; cols = 2; rows = 2; }
        int curtains = round ? 0 : r.Next(4), cloth = r.Next(4); C[] dayWood = { new(.95, .97, .99), new(.62, .78, .84), new(.86, .74, .60) }, nightWood = { new(.70, .42, .22), new(.52, .30, .16), new(.62, .46, .30) }; var wood = Pick(dayWood[r.Next(3)], nightWood[r.Next(3)]); var wallC = Pick(C.Lerp(new(.72, .84, .92), new(.93, .93, .90), r.NextDouble()), C.Lerp(new(.52, .31, .17), new(.40, .27, .17), r.NextDouble())); bool boards = r.NextDouble() < .6;
        C ca = Pick(C.Lerp(accent, new(.35, .55, .78), r.NextDouble() < .5 ? .8 : .1), r.NextDouble() < .5 ? new(.50, .10, .06) : new(.46, .32, .12)), cb = Pick(new(.97, .97, .95), new(.86, .62, .40)); double fx = W * R(r, .30, .70), fy = y1 - q * .055, mx = (x0 + x1) / 2, my = (y0 + y1) / 2; C lamp = new(1, .66, .30);
        double Lit(double x, double y) { if (!dark) { double ex = Math.Max(0, Math.Max(x0 - x, x - x1)) / q, ey = Math.Max(0, Math.Max(y0 - y, y - y1)) / q; return .60 + .36 * Math.Exp(-(ex * ex + ey * ey) * 9); } double dx = (x - fx) / q, dy = (y - fy) / q; return .12 + .95 * Math.Exp(-(dx * dx + dy * dy) * 5) + .30 * Math.Exp(-(dx * dx + dy * dy) * 1.1); }
        double Out(double x, double y)
        {   // how far outside the opening
            if (round) return Math.Sqrt((x - mx) * (x - mx) / 1.3225 + (y - my) * (y - my)) - (y1 - y0) / 2; double b = Math.Max(Math.Max(x0 - x, x - x1), y - y1); if (!arch) return Math.Max(b, y0 - y); double hw = (x1 - x0) / 2, rise = Math.Min(hw * .55, (y1 - y0) * .42), yc = y0 + rise; return y > yc ? b : Math.Max(b, (Math.Sqrt((x - mx) * (x - mx) / (hw * hw) + (y - yc) * (y - yc) / (rise * rise)) - 1) * rise);
        }
        C Plank(double a, double b, double size, C col) { double g = Fbm(a / q * 5, b / q * 90, ns + 530, 4), kn = Fbm(a / q * 2, b / q * 12, ns + 531, 3), f = b / size - Math.Floor(b / size), id = Hash((int)Math.Floor(b / size), 3, ns + 532), k = dark ? 1 : .35; return col * (Mix(1, .62 + .55 * g + .3 * kn, k) * Mix(1, .8 + .4 * id, k) * (1 - (dark ? .75 : .22) * Smooth(.035, 0, Math.Min(f, 1 - f)))); }
        bool frost = dark && winter > .55;
        Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                double w = Lit(x, y), o = Out(x, y); C c; double cu = 0, cxx = x < W / 2 ? x : W - x, wide = x0 + q * .05 - q * .09 * Smooth(H * .15, H * .72, y) + q * .012 * Math.Sin(y / q * 9 + (x < W / 2 ? 0 : 1)); if (curtains == 1 && x > W / 2 || curtains == 2 && x < W / 2 || curtains == 0) wide = -9; cu = y < y1 + q * .10 + q * .012 * Math.Sin(cxx / q * 60) ? Math.Clamp(wide - cxx, 0, 1) : 0;
                if (o < 0)
                {
                    c = At(x, y); double px_ = (x - x0) / (x1 - x0) * cols, py = (y - y0) / (y1 - y0) * rows, dx = cols < 2 && !round ? 9e9 : Math.Abs(px_ - Math.Clamp(Math.Round(px_), 1, Math.Max(1, cols - 1))) * (x1 - x0) / cols, dy = rows < 2 ? 9e9 : Math.Abs(py - Math.Clamp(Math.Round(py), 1, Math.Max(1, rows - 1))) * (y1 - y0) / rows, m = Math.Min(dx, dy);
                    if (frost) { double cor = Math.Min(Math.Min(-o, m - bar) * 1.1, 9e9) / q + .10 * (Fbm(x / (q * .02), y / (q * .02), ns + 533, 5) - .30) + .05 * (y1 - y) / (y1 - y0); c = C.Lerp(c, new C(.62, .46, .32) * (.55 + .7 * Fbm(x / (q * .006), y / (q * .006), ns + 534, 4)), Smooth(.075, 0, cor) * .7); }
                    if (dark) { double ax = (x - (fx + q * .10)) / q, ay = (y - (fy - q * .07)) / q; c = c + lamp * (.17 * Math.Exp(-(ax * ax + ay * ay) * 420) + .035 * Math.Exp(-(ax * ax + ay * ay) * 14)); } else c = C.Lerp(c, white, .05 + .06 * Smooth(.03, 0, Math.Abs((x + y * .6) / q % .9 - .4) - .05));
                    if (m < bar) { double t = Math.Sqrt(Math.Max(0, 1 - m * m / (bar * bar))); c = Plank(dx < dy ? y : x, dx < dy ? x : y, q, wood) * ((.25 + .75 * t) * w * (dark ? 1.5 : 1.05)); }
                    c = c * (1 - .35 * Smooth(-q * .010, 0, o));
                }
                else if (!round && y > y1 + fr * .3 && y < y1 + fr * 1.9 && x > x0 - q * .07 && x < x1 + q * .07) c = Plank(x, y * .5, q * .2, wood) * (w * (y < y1 + fr * 1.35 ? dark ? 1.35 : 1.06 : dark ? .62 : .80));
                else if (o < fr) c = Plank(x, y, q, wood) * (w * (dark ? 1.2 : 1) * (.65 + .5 * Smooth(0, fr * .3, o) * Smooth(fr, fr * .85, o)));
                else { double shade = Smooth(0, q * .03, o - fr) * .35 + .65; c = boards ? Plank(portrait ? y : x, portrait ? x : y, q * .105, wallC) * (w * shade) : wallC * (w * shade * (.92 + .10 * Fbm(x / (q * .01), y / (q * .01), ns + 536, 4)) * (Math.Abs(Wave(x / (q * .06)) - .5) < .06 && Wave(y / (q * .06)) > .5 ? 1.10 : 1)); }
                if (cu > 0) { double f = cxx / Math.Max(1, wide) * 7.5 + .5 * Math.Sin(y / q * 4), fold = .5 + .5 * Math.Sin(f * 6.283 + Fbm(cxx / q * 6, y / q * 2, ns + 535, 2) * 3), pat = cloth switch { 0 => (Wave(f * .5) > .72 ? .4 : 0) + (Wave(y / (q * .055)) > .72 ? .4 : 0), 1 => Wave(f * .5) > .5 ? .85 : 0, 2 => Cell(f * 1.5, y / (q * .05), ns + 537, out _) < .22 ? .9 : 0, _ => 0 }; c = C.Lerp(c, C.Lerp(ca, cb, pat) * ((dark ? .22 : .62) + (dark ? .85 : .42) * fold) * (w * 1.05 + .03), cu); }
                Set(y * W + x, c); sky[y * W + x] = false;
            }
        });
        // things on the sill
        lx = dark ? -.35 : .25; ly = .55; lz = dark ? -.79 : -.60; double by = round ? my + (y1 - y0) / 2 * .80 : y1 + fr * .95, s0 = q * .115; var slots = Enumerable.Range(0, portrait || round ? 3 : 5).Select(i => (portrait ? .22 : round ? .40 : .27) + i * (portrait ? .28 : round ? .10 : .115)).OrderBy(_ => r.Next()).ToList(); var kinds = new[] { "cat", "plant", "mug", "books", "orb", "chess", "watch", "lamp" }.OrderBy(_ => r.Next()).Take(portrait || round ? 2 : 3).ToList(); if (r.NextDouble() < .45 && !kinds.Contains("cat")) kinds[0] = "cat"; if (dark) { slots.Remove(slots.OrderBy(v => Math.Abs(v * W - fx)).First()); Candle(fx, by, s0); }
        for (int i = 0; i < kinds.Count && i < slots.Count; i++) OnSill(kinds[i], slots[i] * W, by, s0, r);
        Lamps();
    }

    void Candle(double x, double y, double s)
    {
        Sculpt(x, y, s, new(-.4, 0, -.4), new(.4, 1.0, .4), p => { var h = new Hit(Melt(Drum(p, 0, 0, 0, .05, .34, .36), Drum(p, 0, 0, .04, .12, .12, .12), .04), 0); h.Add(Drum(p, 0, 0, .10, .62 + .03 * Math.Sin(Math.Atan2(p.Z, p.X) * 3), .105, .10), 1); h.Add(Rod(p, new(0, .6, 0), new(0, .70, 0), .010, .010), 2); return h; }, (p, n, m) => m == 0 ? new(new C(.52, .34, .14), .9) : m == 1 ? new(C.Lerp(new(.78, .50, .26), new(1, .80, .48), Smooth(.2, .62, p.Y)), .3, .25 + .6 * Smooth(.25, .62, p.Y)) : new(ink), pitch: .22, ground: true);
        for (int i = 0; i < 26; i++) { double t = i / 25.0; Splat(x + Math.Sin(t * 3) * H * .001, y - s * (.72 + .24 * t), s * .042 * Math.Sin(Math.PI * Math.Pow(t * .88 + .12, .6)) + 1, C.Lerp(new(1, .90, .60), new(1, .55, .18), t), .75); }
        Splat(x, y - s * .82, s * .3, new(1, .66, .30), .5); Splat(x, y - s * .82, s * 1.2, new(1, .66, .30), .16);
    }

    void OnSill(string id, double x, double y, double s, Random r)
    {
        int d = r.Next(2) * 2 - 1; C[] cs = { Pick(accent, new(.56, .16, .09)), Pick(new(.30, .52, .70), new(.44, .28, .12)), Pick(new(.96, .80, .44), new(.76, .50, .22)) };
        switch (id)
        {
            case "cat":
            {   // looking out, its back to us
                var fur = r.Next(3) switch { 0 => Pick(new(.20, .22, .28), new(.09, .06, .045)), 1 => Pick(new(.90, .58, .32), new(.58, .32, .14)), _ => Pick(new(.93, .92, .90), new(.72, .58, .42)) }; int coat = r.Next(3); double turn = R(r, -.5, .5);
                Sculpt(x, y, s * 1.5, new(-.62, 0, -.50), new(.62, 1.12, .45), p =>
                {
                    double b = Melt(Egg(p, new(0, .27, 0), new(.27, .30, .26)), Rod(p, new(0, .40, .02), new(0, .66, .05), .175, .115), .12); var h = p - new V3(0, .84, .07); h = h.Yaw(turn); double hd = Melt(Egg(h, default, new(.150, .130, .135)), Egg(h, new(0, -.03, .10), new(.07, .055, .06)), .04); var t = new V3(Math.Abs(h.X), h.Y, h.Z); hd = Melt(hd, Math.Max(Rod(t, new(.085, .06, 0), new(.112, .205, 0), .060, .006), Math.Abs(h.Z + .0) - .035), .02); b = Melt(b, hd, .06);
                    double tl = Math.Min(Rod(p, new(.10, .06, -.20), new(.40, .05, -.22), .050, .046), Rod(p, new(.40, .05, -.22), new(.55, .14, -.14), .046, .030)); return new(Melt(b, tl, .05) * .9, 0);
                }, (p, n, m) => { double st = coat == 0 ? 0 : coat == 1 ? Smooth(.55, .8, Wave(p.Y * 6.5 + .3 * Math.Abs(p.X))) * .35 : Smooth(.54, .60, Fbm3(p * 3.4, 90, 2)) * .65; return new(C.Lerp(fur, Pick(new(.36, .24, .20), new(.16, .09, .05)), st) * (.88 + .24 * Fbm3(new(p.X * 40, p.Y * 14, p.Z * 40), 91, 2)), .06); }, dir: d, pitch: .12, ground: true); break;
            }
            case "plant":
            {
                var pot = cs[r.Next(3)]; Sculpt(x, y, s, new(-.4, 0, -.4), new(.4, .62, .4), p => { var h = new Hit(Math.Min(Drum(p, 0, 0, 0, .46, .20, .29), Drum(p, 0, 0, .42, .55, .32, .33)), 0); h.Add(Drum(p, 0, 0, .5, .56, .28, .28) - .004, 1); return h; }, (p, n, m) => m == 1 ? new(new C(.24, .15, .10)) : new(pot, .3), pitch: .2, ground: true);
                var sp = Baked(r.Next(2) == 0 ? 5 : 1, 640 + r.Next(9)); double h_ = s * 1.7; var leaf = Pick(new(.30, .62, .42), new(.20, .15, .07)); var lite = Pick(new(.72, .90, .62), new(.62, .42, .19)); Bands((a0, b0) => Stamp(sp, x, y - s * .45, h_ * sp.Wide, 0, 0, -h_, d > 0, W, a0, b0, (k, a, l, sn, b) => Set(k, C.Lerp(At(k % W, k / W), sn > 1.2 ? cs[0] : C.Lerp(leaf, lite, l), Math.Min(1, a * 1.08))))); break;
            }
            case "mug":
            {
                var c = cs[r.Next(3)]; Sculpt(x, y, s * .75, new(-.5, 0, -.5), new(.85, .9, .5), p => { double q = Math.Sqrt(p.X * p.X + p.Z * p.Z); var h = new Hit(Math.Max(Drum(p, 0, 0, 0, .78, .36, .40), -Drum(p, 0, 0, .08, .9, .31, .35)), 0); var o = new V3(p.X - .42, p.Y - .40, p.Z); double a = Math.Sqrt(o.X * o.X + o.Y * o.Y) - .21; h.Add(Math.Sqrt(a * a + o.Z * o.Z) - .05, 0); h.Add(Drum(p, 0, 0, .1, .66, .32, .34), 1); return h; }, (p, n, m) => m == 1 ? new(new C(.24, .12, .06), .8) : new(Math.Abs(p.Y - .52) < .05 ? Pick(white, new(.80, .62, .40)) : c, .8), pitch: .26, dir: d, ground: true);
                for (int i = 0; i < 60; i++) { double t = i / 60.0; Splat(x + Math.Sin(t * 7 + 1) * s * .15 * (.3 + t), y - s * (.62 + 1.4 * t), s * (.04 + .10 * t), Pick(white, new(.95, .72, .50)), .05 * (1 - t)); } break;
            }
            case "books":
            {
                var w = Enumerable.Range(0, 3).Select(_ => R(r, .42, .60)).ToArray(); var tw = Enumerable.Range(0, 3).Select(_ => R(r, -.3, .3)).ToArray(); Sculpt(x, y, s, new(-.8, 0, -.6), new(.8, .66, .6), p => { var h = new Hit(9, 0); for (int i = 0; i < 3; i++) { var o = p.Yaw(tw[i]); h.Add(Box(o, new(0, .10 + .2 * i, 0), new(w[i], .09, .36), .02), i); h.Add(Box(o, new(.02, .10 + .2 * i, -.012), new(w[i] - .02, .070, .36), .005), 3); } return h; }, (p, n, m) => m == 3 ? new(Pick(new(.97, .94, .86), new(.76, .60, .40)) * (.85 + .2 * Wave(p.Y * 60))) : new(cs[(m + (int)(w[0] * 100)) % 3], .3), pitch: .2, ground: true); break;
            }
            default: { var keep = thing; Put3(Make(id, r.Next(60)), x, y, s * (id is "chess" or "lamp" ? 1.5 : 1.15), R(r, -.5, .5), 0, 0, 0, null, true, .15); break; }
        }
    }

    void Porthole(Random r)
    {
        double q = Math.Min(H, W), cx = W * (portrait ? .5 : R(r, .42, .58)), cy = H * (portrait ? .46 : .49), R0 = q * (portrait ? .42 : .415), rim = q * .060, wy = cy + R0 * R(r, .08, .38); var brass = Pick(new(.88, .72, .42), new(.62, .40, .17)); var hull = Pick(C.Lerp(new(.70, .82, .88), new(.86, .90, .90), r.NextDouble()), new(.17, .11, .07)); int bolts = 8 + r.Next(3) * 2; double phase = r.NextDouble() * 6;
        var sea = Pick(C.Lerp(water, new(.16, .62, .72), .6), new(.20, .125, .06)); var abyss = Pick(Hsv(212, .78, .34), new(.03, .018, .010)); double Wave_(double x) => wy + q * (.010 * Math.Sin(x / q * 17 + phase) + .006 * Math.Sin(x / q * 41 + 2));
        Parallel.For(Math.Max(0, (int)(cy - R0)), Math.Min(H, (int)(cy + R0) + 1), y =>
        {   // half under water
            for (int x = (int)Math.Max(0, cx - R0); x < Math.Min(W, cx + R0); x++)
            {
                double dw = y - Wave_(x); if (dw < 0) continue; double t = Math.Clamp(dw / (R0 * 1.2), 0, 1), ray = Smooth(.5, .72, Fbm((x + dw * .35) / (q * .06), dw / q * .8, ns + 560, 3)) * (1 - t) * .5; var c = C.Lerp(sea, abyss, Math.Pow(t, .8)); c = C.Lerp(c, At(x, Math.Clamp((int)(2 * wy - y), 0, H - 1)), .12 * (1 - t)); c = c + Pick(new(.5, .8, .8), new(.5, .33, .15)) * (ray * .5); double line = Smooth(q * .006, 0, dw); c = C.Lerp(c, Pick(white, snowLit), line * .8); Set(y * W + x, c);
            }
        });
        bool Dry(int k) => k / W < Wave_(k % W) + q * .01 || (k % W - cx) * (k % W - cx) + (k / W - cy) * (k / W - cy) > R0 * R0; int school = r.Next(2) == 0 ? 7 : 1, face = r.Next(2) * 2 - 1;   // a few small fish, or a big one; sometimes jellyfish
        if (r.NextDouble() < .35) for (int i = 0; i < 4; i++) Put3(Make("jelly", r.Next(40)), cx + R(r, -.65, .65) * R0, cy + R0 * R(r, .70, .95), q * R(r, .08, .20), 0, R(r, -.25, .25), .10, 0, Dry, false);
        else for (int i = 0; i < school; i++)
        {
            double s = q * (school == 1 ? .15 : R(r, .035, .060)), x = cx + (school == 1 ? .1 : R(r, -.55, .55)) * R0, y = wy + (cy + R0 - wy) * R(r, .30, .62); var c = new[] { accent, Pick(new(.98, .76, .30), new(.86, .56, .22)), Pick(new(.42, .68, .86), new(.56, .34, .18)) }[r.Next(3)];
            Sculpt(x, y, s, new(-1.1, -.6, -.3), new(.9, .65, .3), p => { double b = Egg(p, new(.15, 0, 0), new(.68, .34, .17)); b = Math.Min(b, Sheet(p, new(-.42, 0, 0), new(-.98, .40, .03), new(-.80, 0, 0), .018)); b = Math.Min(b, Sheet(p, new(-.42, 0, 0), new(-.98, -.40, .03), new(-.80, 0, 0), .018)); b = Math.Min(b, Sheet(p, new(.30, .28, 0), new(-.25, .56, 0), new(-.30, .20, 0), .016)); return new(Math.Min(b, Sheet(p, new(.20, -.05, -.15), new(-.10, -.24, -.24), new(-.05, .02, -.16), .014)) * .8, 0); }, (p, n, m) => { var e = new V3(p.X - .58, p.Y - .06, 0); return e.Len < .045 ? new(ink * .4, 1) : e.Len < .075 ? new(white) : new(p.X < -.4 || Math.Abs(p.X - .33) < .05 || Math.Abs(p.X + .1) < .05 ? C.Lerp(c, white, .75) : C.Lerp(c, white, .5 * Smooth(0, -.3, p.Y)), .5, dark ? .10 : 0); }, dir: face, yaw: .25, haze: school == 1 ? .03 : .16, hidden: Dry);
        }
        for (int i = 0; i < 46; i++) { double x = cx + R(r, -.8, .8) * R0, y = wy + r.NextDouble() * R0; if ((x - cx) * (x - cx) + (y - cy) * (y - cy) < R0 * R0 * .9) Splat(x, y, q * R(r, .0008, .0035), Pick(white, snowLit), .5); }
        double L0 = Math.Sqrt(.5); Parallel.For(0, H, y =>
        {
            for (int x = 0; x < W; x++)
            {
                double dx = x - cx, dy = y - cy, d = Math.Sqrt(dx * dx + dy * dy), o = d - R0; if (o < -1) { var g = At(x, y); double gl = Smooth(.10, .02, Math.Abs((dx + dy) / R0 + .75)) * Smooth(1, .8, d / R0); Set(y * W + x, C.Lerp(g, white, gl * (dark ? .03 : .10)) * (1 - .35 * Smooth(R0 * .93, R0, d))); continue; }
                double nx = dx / d, ny = dy / d, toward = -(nx * .55 + ny * .85); C c; double t = o / rim;
                if (t < 1)
                {   // the brass ring: rounded, polished, with bolts
                    double a = (t - .5) * 2.6, up = Math.Sin(a) * toward, face_ = Math.Cos(a); double lit = .42 + .30 * face_ + .42 * up; double an = (Math.Atan2(dy, dx) + phase) / 6.283 * bolts, fa = (an - Math.Floor(an) - .5) / bolts * 6.283 * d, fb = o - rim * .52, bd = Math.Sqrt(fa * fa + fb * fb) / (rim * .24); if (bd < 1) { double hx = Math.Cos(Math.Atan2(dy, dx)) * fb / (rim * .24), l2 = .55 + .45 * (-(nx * fb - ny * fa) * .55 - (ny * fb + nx * fa) * .85) / (rim * .24); lit = l2 * (.7 + .3 * Math.Sqrt(1 - bd * bd)); if (Math.Abs(fa) < rim * .035) lit *= .5; } else if (bd < 1.25) lit *= .6;
                    c = C.Lerp(brass * .25, C.Lerp(brass, white, .25), Math.Clamp(lit, 0, 1)) * (.90 + .16 * Fbm(x / (q * .01), y / (q * .01), ns + 561, 4)); c = C.Lerp(c, Pick(white, new(1, .84, .56)), .7 * Smooth(.90, 1.08, lit));
                }
                else
                {   // painted plates with rivets, lamplight from above
                    double gx = Math.Abs(((x / q + 10.13) % .46) - .23), gy = Math.Abs(((y / q + 10.07) % .52) - .26), seam = Math.Min(gx, gy), rust = Smooth(.60, .74, Fbm(x / (q * .08), y / (q * .20), ns + 562, 5)); double shade = (1 - .40 * Math.Exp(-(o - rim) / (q * .025))) * Mix(1.02, .72, y / (double)H); c = C.Lerp(hull, Pick(new(.72, .48, .34), new(.30, .14, .05)), rust * .6) * (shade * (.94 + .10 * Fbm(x / (q * .012), y / (q * .012), ns + 563, 3)));
                    c = c * (1 - .35 * Smooth(.004, .001, seam)); double rv = Math.Min(Math.Sqrt(Math.Pow(gx - .022, 2) + Math.Pow(Math.Abs((y / q + 5) % .065 - .0325), 2)), Math.Sqrt(Math.Pow(gy - .022, 2) + Math.Pow(Math.Abs((x / q + 5) % .065 - .0325), 2))); c = c * (1 + .22 * Smooth(.0065, .004, rv) - .18 * Smooth(.0095, .0065, rv)); if (dark) c = c * (.45 + 1.1 * Math.Exp(-(Math.Pow((x - W * .5) / q, 2) + Math.Pow(y / q, 2)) * 1.6));
                }
                Set(y * W + x, o < 0 ? C.Lerp(At(x, y), c, o + 1) : c);
            }
        });
    }
}
