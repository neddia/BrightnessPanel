using System.Runtime.InteropServices;
using GD = System.Drawing;
using G2 = System.Drawing.Drawing2D;

namespace Brightness;

/// <summary>The things to spot: each is drawn as smooth shapes at the picture's own size.</summary>
sealed partial class Painter
{
    static GD.PointF P(double x, double y) => new((float)x, (float)y);
    static GD.Color Col(C c, double a = 1) => GD.Color.FromArgb(To8(a), To8(c.R), To8(c.G), To8(c.B));

    /// <summary>Draws straight onto the picture.</summary>
    void Draw(Action<GD.Graphics> draw)
    {
        var pin = GCHandle.Alloc(px, GCHandleType.Pinned);
        try
        {
            using var bmp = new GD.Bitmap(W, H, W * 4, GD.Imaging.PixelFormat.Format32bppRgb, pin.AddrOfPinnedObject());
            using var g = GD.Graphics.FromImage(bmp);
            g.SmoothingMode = G2.SmoothingMode.AntiAlias; g.PixelOffsetMode = G2.PixelOffsetMode.HighQuality;
            draw(g);
        }
        finally { pin.Free(); }
    }

    /// <summary>Draws, then puts back everything in front of it.</summary>
    void DrawBehind(Func<int, bool> inFront, Action<GD.Graphics> draw)
    {
        var old = (byte[])px.Clone(); Draw(draw);
        Parallel.For(0, W * H, k => { if (inFront(k)) Buffer.BlockCopy(old, k * 4, px, k * 4, 4); });
    }

    readonly List<(double X, double Y, double S, C Col, double A)> lamps = new();
    void Lamps() { foreach (var l in lamps) { Splat(l.X, l.Y, l.S, l.Col, l.A); Splat(l.X, l.Y, l.S * 5, l.Col, l.A * .18); } lamps.Clear(); }

    double Unit => Math.Min(H, W * 1.2) / 1000.0;   // sizes of things in the sky

    /// <summary>A clear place in the sky: away from the sun and edges, above the land.</summary>
    (double X, double Y) SkySpot(double room, double y0 = .15, double y1 = .7)
    {
        (double, double) best = (W * .5, Yh * .35); double score = -1;
        for (int i = 0; i < 60; i++)
        {
            double m = Math.Clamp(room * 1.1 / W, .12, .46), x = R(loc, m, 1 - m) * W, y = R(loc, y0, y1) * Yh; int ok = 0;
            for (int j = 0; j < 9; j++) { int xx = Math.Clamp((int)(x + (j % 3 - 1) * room), 0, W - 1), yy = Math.Clamp((int)(y + (j / 3 - 1) * room), 0, H - 1); if (sky[yy * W + xx]) ok++; }
            double d = showSun ? Math.Min(1, Math.Sqrt((x - sunX) * (x - sunX) + (y - sunY) * (y - sunY)) / (room + sunR * 3)) : 1, s = ok / 9.0 * d;
            if (s > score) { score = s; best = (x, y); }
        }
        return best;
    }

    /// <summary>Points around (x, y) scaled by s, mirrored if dir is -1, turned by rot.</summary>
    static GD.PointF[] Pts(double x, double y, double s, int dir, double rot, params double[] p)
    {
        var r = new GD.PointF[p.Length / 2]; double c = Math.Cos(rot), n = Math.Sin(rot);
        for (int i = 0; i < r.Length; i++) { double a = p[i * 2] * s, b = p[i * 2 + 1] * s; r[i] = P(x + dir * (a * c - b * n), y + a * n + b * c); }
        return r;
    }
    static void Star(GD.Graphics g, GD.Brush b, double x, double y, double s) => g.FillPolygon(b, Enumerable.Range(0, 8).Select(i => { double a = i * Math.PI / 4, r = i % 2 == 0 ? s : s * .28; return P(x + Math.Sin(a) * r, y - Math.Cos(a) * r); }).ToArray());

    void BehindGround()
    {
        if (find != "giant") return;
        // stands behind a hill far away; the hills in front hide its legs
        double zg = style is "Dunes" or "Far world" ? 11 : 14, x = R(loc, .22, .78) * W, foot = Yh + camH / zg * F * .6, h = Math.Min(H, W * 1.15) * (style is "Dunes" or "Far world" ? R(place, .36, .44) : R(place, .52, .62));
        DrawBehind(k => z1[k] > 0 && z1[k] < zg, g => GiantShape(g, x, Math.Min(foot, Yh + H * .03), h, C.Lerp(rockShade, Haze(x), dark ? .12 : .22)));
        if (dark) GiantEyes(x, Math.Min(foot, Yh + H * .03), h);
    }
    void Giant(double[] tops, double x, double foot, double h, C c) { Draw(g => GiantShape(g, x, foot, h, c)); if (dark) GiantEyes(x, foot, h); }
    int GiantDir => variant > .5 ? 1 : -1;
    void GiantEyes(double x, double y, double h) { foreach (var e in Pts(x, y, h, GiantDir, 0, .052, -.905, .085, -.90)) { Splat(e.X, e.Y, h * .0045, accent2, 1); Splat(e.X, e.Y, h * .02, accent, .25); } }
    void GiantShape(GD.Graphics g, double x, double y, double h, C c)
    {
        int d = GiantDir;
        using var b = new G2.LinearGradientBrush(P(0, y - h * 1.02), P(0, y + 1), Col(c), Col(C.Lerp(c, Haze(x), dark ? .35 : .65)));
        g.FillClosedCurve(b, Pts(x, y, h, d, 0, .00, -.99, .07, -.985, .105, -.93, .10, -.875, .06, -.845, .01, -.85, -.03, -.89, -.035, -.95), G2.FillMode.Winding, .5f);   // head, bowed a little
        g.FillClosedCurve(b, Pts(x, y, h, d, 0, -.02, -.87, .06, -.85, .15, -.80, .18, -.72, .17, -.56, .12, -.42, -.09, -.42, -.13, -.58, -.17, -.72, -.13, -.81), G2.FillMode.Winding, .4f);   // chest
        g.FillClosedCurve(b, Pts(x, y, h, d, 0, -.13, -.80, -.19, -.74, -.22, -.58, -.24, -.42, -.23, -.28, -.18, -.27, -.17, -.41, -.14, -.56, -.10, -.68), G2.FillMode.Winding, .4f);   // arms
        g.FillClosedCurve(b, Pts(x, y, h, d, 0, .12, -.80, .19, -.74, .22, -.60, .27, -.46, .30, -.33, .25, -.31, .21, -.42, .15, -.60, .05, -.70), G2.FillMode.Winding, .4f);
        g.FillClosedCurve(b, Pts(x, y, h, d, 0, -.10, -.46, .01, -.46, .00, -.28, -.04, -.14, -.05, 0, -.17, 0, -.14, -.18), G2.FillMode.Winding, .3f);   // legs, mid-stride
        g.FillClosedCurve(b, Pts(x, y, h, d, 0, .00, -.46, .12, -.46, .13, -.28, .16, -.14, .20, 0, .08, 0, .05, -.18), G2.FillMode.Winding, .3f);
    }

    /// <summary>Paints the find. onGround: the ones standing on land, painted before the water so it mirrors them.</summary>
    void Marks(bool onGround)
    {
        double u = Unit; int dir = loc.Next(2) * 2 - 1;
        if (onGround)
        {
            switch (find)
            {
                case "cabin": if (Spot(2.2, 5) is var (cx, cy, cz)) Cabin(cx, cy, Math.Clamp(.10 / cz * F, H * .022, H * .06)); break;
                case "campfire": if (Spot(1.6, 4) is var (fx, fy, fz)) Campfire(fx, fy, Math.Clamp(.055 / fz * F, H * .016, H * .032)); break;
                case "ufo": if (Spot(3, 7) is var (ux, uy, _)) Ufo(ux, uy); break;
                case "fireflies":
                    for (int i = 0; i < 90; i++) { double x = R(loc, 0, 1) * W, y = R(loc, Yh * 1.12, H * .97), s = R(loc, 1.1, 2.6) * u * (y / H); Splat(x, y, s, new(.95, .90, .30), .95); Splat(x, y, s * 6, new(.80, .72, .16), .14); }
                    break;
            }
            Lamps(); return;
        }
        switch (find)
        {
            case "birds": Birds(u); break;
            case "balloon": { var (x, y) = SkySpot(90 * u); Balloon(x, y, R(loc, 60, 85) * u, accent, accent2, false); break; }
            case "heart": { var (x, y) = SkySpot(110 * u); Balloon(x, y, 90 * u, new(.93, .25, .34), new(1, .85, .87), true); break; }
            case "balloons":
            {
                int n = 7 + loc.Next(6); var l = Enumerable.Range(0, n).Select(_ => (S: R(loc, 16, 74), X: R(loc, .05, .95), Y: R(loc, .12, .8), H: loc.Next(5))).OrderBy(b => b.S);
                C[] cs = { accent, new(.98, .72, .32), new(.93, .42, .52), new(.42, .72, .86), new(.55, .48, .82) };
                foreach (var b in l) { var far = 1 - b.S / 80; Balloon(b.X * W, b.Y * Yh, b.S * u, C.Lerp(cs[b.H], mist, far * .55), C.Lerp(accent2, mist, far * .5), false); }
                break;
            }
            case "contrail": Contrail(u); break;
            case "kite": Kite(u, dir); break;
            case "paperplane": PaperPlane(u, dir); break;
            case "airship": Airship(u, dir); break;
            case "lanterns": Lanterns(u); break;
            case "shootingstar": { var (x, y) = SkySpot(120 * u, .1, .5); Meteor(x, y, 210 * u, dir * R(loc, .3, .7), 1); break; }
            case "meteors":
            {
                double rx = R(loc, .3, .7) * W, ry = Yh * .1;   // all from one point in the sky, as real showers are
                for (int i = 0; i < 22; i++) { double a = R(loc, 0, Math.PI), d = R(loc, .12, .8) * W * .6; double x = rx + Math.Cos(a) * d, y = ry + Math.Sin(a) * d * .8; if (y < Yh * .85) Meteor2(x, y, Math.Cos(a), Math.Sin(a) * .8, R(loc, 50, 200) * u, R(loc, .25, 1)); }
                break;
            }
            case "constellation": Constellation(u); break;
            case "comet": Comet(u, dir); break;
            case "skyisland": SkyIsland(u); break;
            case "dragon": Dragon(u, dir); break;
            case "sleigh": Sleigh(); break;
            case "witch": Witch(); break;
            case "fireworks": Fireworks(u); break;
            case "sailboat": Sailboat(dir); break;
            case "whale": Whale(dir); break;
            case "serpent": Serpent(dir); break;
            case "lighthouse": Lighthouse(dir); break;
        }
        Lamps();
    }

    // ---- by day ----

    void Birds(double u)
    {
        var (cx, cy) = SkySpot(90 * u); int n = 7 + loc.Next(10); double head = R(loc, -.3, .3); bool vee = loc.Next(2) == 0; int d = loc.Next(2) * 2 - 1;
        Draw(g =>
        {
            for (int i = 0; i < n; i++)
            {
                int side = i % 2 * 2 - 1, row = (i + 1) / 2;
                double x = vee ? cx - d * row * 19 * u + R(loc, -3, 3) * u : cx + R(loc, -110, 110) * u, y = vee ? cy + side * row * 9 * u + row * head * 12 * u : cy + R(loc, -50, 50) * u, s = R(loc, 8, 12) * u, f = R(loc, -.15, .75);
                using var b = new GD.SolidBrush(Col(ink, .85));
                for (int w = -1; w <= 1; w += 2)
                    g.FillClosedCurve(b, Pts(x, y, s, w, 0, 0, -.06, .35, -.42 * f - .12, .75, -.42 * f - .04, 1.05, -.18 * f + .10, .72, -.30 * f + .08, .35, -.25 * f + .06, 0, .14), G2.FillMode.Winding, .4f);
                g.FillEllipse(b, (float)(x - s * .16), (float)(y - s * .10), (float)(s * .32), (float)(s * .26));
            }
        });
    }

    void Balloon(double x, double y, double s, C a, C b, bool heart)
    {
        Draw(g =>
        {
            using var env = new G2.GraphicsPath();
            if (heart) { env.AddBezier(P(x, y + s * .62), P(x - s * .75, y + s * .05), P(x - s * .62, y - s * .75), P(x, y - s * .32)); env.AddBezier(P(x, y - s * .32), P(x + s * .62, y - s * .75), P(x + s * .75, y + s * .05), P(x, y + s * .62)); }
            else { env.AddBezier(P(x - s * .10, y + s * .62), P(x - s * .24, y + s * .36), P(x - s * .50, y + s * .20), P(x - s * .50, y - s * .06)); env.AddArc((float)(x - s * .5), (float)(y - s * .56), (float)s, (float)s, 180, 180); env.AddBezier(P(x + s * .50, y - s * .06), P(x + s * .50, y + s * .20), P(x + s * .24, y + s * .36), P(x + s * .10, y + s * .62)); env.CloseFigure(); }
            var st = g.Save(); using (var ba = new GD.SolidBrush(Col(a))) g.FillPath(ba, env);
            g.SetClip(env); using (var bb = new GD.SolidBrush(Col(b)))
                foreach (var (l, r) in new[] { (-.36, -.22), (-.075, .075), (.22, .36) })   // gores, narrowing to the mouth and crown
                    g.FillClosedCurve(bb, Pts(x, y, s, 1, 0, l * .25, -.58, l * .85, -.40, l, -.08, l * .75, .25, l * .22, .64, r * .22, .64, r * .75, .25, r, -.08, r * .85, -.40, r * .25, -.58));
            using (var sh = new G2.LinearGradientBrush(P(x - s * .52, 0), P(x + s * .52, 0), Col(new(1, 1, 1), lx > 0 ? 0 : .28), Col(new(1, 1, 1), lx > 0 ? .28 : 0))) g.FillRectangle(sh, (float)(x - s * .51), (float)(y - s * .7), (float)(s * 1.02), (float)(s * 1.4));
            using (var sh = new G2.LinearGradientBrush(P(x - s * .52, 0), P(x + s * .52, 0), Col(ink, lx > 0 ? .38 : 0), Col(ink, lx > 0 ? 0 : .38))) g.FillRectangle(sh, (float)(x - s * .51), (float)(y - s * .7), (float)(s * 1.02), (float)(s * 1.4));
            g.Restore(st);
            using var rope = new GD.Pen(Col(ink, .7), (float)Math.Max(.7, s * .010)); using var bas = new GD.SolidBrush(Col(C.Lerp(ink, new(.55, .38, .25), .5)));
            foreach (var q in new[] { -.08, 0, .08 }) g.DrawLine(rope, P(x + q * s, y + s * .60), P(x + q * s * .75, y + s * .80));
            g.FillRectangle(bas, (float)(x - s * .075), (float)(y + s * .79), (float)(s * .15), (float)(s * .12));
        });
    }

    void Contrail(double u)
    {
        double a = R(loc, -.35, .35), x0 = R(loc, .55, .9) * W, y0 = Yh * R(loc, .15, .4), len = W * R(loc, .4, .7); int d = loc.Next(2) * 2 - 1; if (d < 0) x0 = W - x0;
        double c = Math.Cos(a) * d, s = -Math.Abs(Math.Sin(a)); int n = (int)len;
        for (int i = 14; i < n; i += 2)
        {
            double t = i / (double)n, w = (1.4 + 7 * t) * u, wob = (Fbm(i / (40 * u), 1, ns + 130, 3) - .5) * 14 * t * u, x = x0 - c * i, y = y0 - s * i;
            foreach (var o in new[] { -2.6, 2.6 }) Splat(x, y + o * u * (1 - t * .5) + wob, w, new(1, 1, 1), .15 * (1 - t) * (1 - t) + .012, true);
        }
        Draw(g => { using var b = new GD.SolidBrush(Col(C.Lerp(ink, cloudShade, .3))); double r = Math.Atan2(s, Math.Abs(c)); g.FillPolygon(b, Pts(x0, y0, 15 * u, d, r, 1, 0, .8, -.08, .25, -.09, -.25, -.75, -.4, -.75, -.1, -.09, -.7, -.07, -.95, -.32, -1.02, -.32, -.9, 0, -1.02, .32, -.95, .32, -.7, .07, -.1, .09, -.4, .75, -.25, .75, .25, .09, .8, .08)); });
    }

    void Kite(double u, int d)
    {
        var (x, y) = SkySpot(110 * u, .2, .55); double s = 46 * u;
        Draw(g =>
        {
            var q = Pts(x, y, s, d, .45, 0, -1, .62, -.25, 0, 1, -.62, -.25); var m = Pts(x, y, s, d, .45, 0, -.25)[0];
            C[] cs = { accent, accent2, accent * .88, C.Lerp(accent2, accent, .35) };
            for (int i = 0; i < 4; i++) { using var b = new GD.SolidBrush(Col(cs[i])); g.FillPolygon(b, new[] { q[i], q[(i + 1) % 4], m }); }
            var tail = Enumerable.Range(0, 9).Select(i => P(q[2].X - d * i * s * .28, q[2].Y + i * s * .16 + Math.Sin(i * 1.1) * s * .20)).ToArray();
            using var pen = new GD.Pen(Col(ink, .7), (float)Math.Max(1, 1.5 * u)); g.DrawCurve(pen, tail);
            for (int i = 2; i < 9; i += 2) { using var b = new GD.SolidBrush(Col(cs[i / 2 % 4])); g.FillPolygon(b, Pts(tail[i].X, tail[i].Y, s * .16, 1, .3 * i, -1, -.6, 0, 0, -1, .6)); g.FillPolygon(b, Pts(tail[i].X, tail[i].Y, s * .16, 1, .3 * i, 1, -.6, 0, 0, 1, .6)); }
        });
    }

    void PaperPlane(double u, int d)
    {
        var (x, y) = SkySpot(100 * u, .2, .6); double s = 42 * u, r = -.22;
        Draw(g =>
        {
            // the loop it flew
            using var dash = new GD.Pen(Col(new(1, 1, 1), .75), (float)(2.4 * u)) { DashStyle = G2.DashStyle.Dash, StartCap = G2.LineCap.Round, EndCap = G2.LineCap.Round };
            g.DrawCurve(dash, Pts(x, y, s, d, 0, -1.2, .35, -2.4, .9, -3.5, .7, -3.9, -.2, -3.2, -.8, -2.6, -.1, -3.2, 1.0, -4.8, 1.6, -6.8, 1.5));
            using var a = new GD.SolidBrush(Col(new(1, 1, 1))); using var b = new GD.SolidBrush(Col(cloudShade)); using var c = new GD.SolidBrush(Col(C.Lerp(cloudShade, rockShade, .35)));
            g.FillPolygon(c, Pts(x, y, s, d, r, 1.1, 0, -.55, .22, -.42, .62)); g.FillPolygon(b, Pts(x, y, s, d, r, 1.1, 0, -.75, .10, -.55, .24)); g.FillPolygon(a, Pts(x, y, s, d, r, 1.1, 0, -1, -.52, -.72, .10));
        });
    }

    void Airship(double u, int d)
    {
        var (x, y) = SkySpot(130 * u, .2, .6); double s = 105 * u; var body = dark ? C.Lerp(rockShade, rockLit, .45) : C.Lerp(accent2, cloudShade, .2);
        Draw(g =>
        {
            using var fin = new GD.SolidBrush(Col(dark ? accent * .5 : accent));
            g.FillPolygon(fin, Pts(x, y, s, d, 0, -.70, -.12, -1.02, -.36, -1.10, -.34, -1.0, 0, -1.10, .34, -1.02, .36, -.70, .12));
            using var hull = new G2.GraphicsPath(); hull.AddClosedCurve(Pts(x, y, s, d, 0, 1, 0, .78, -.19, .3, -.27, -.3, -.24, -.8, -.10, -1.02, 0, -.8, .10, -.3, .24, .3, .27, .78, .19), .5f);
            using var b = new G2.LinearGradientBrush(P(0, y - s * .3), P(0, y + s * .3), Col(C.Lerp(body, glow, dark ? .15 : .6)), Col(body * (dark ? .4 : .68))); g.FillPath(b, hull);
            var st = g.Save(); g.SetClip(hull); using var line = new GD.Pen(Col(ink, .16), (float)(1.2 * u)); for (double q = -.12; q < .2; q += .12) g.DrawCurve(line, Pts(x, y, s, d, 0, -1, 0, -.3, q, .3, q * 1.1, 1, 0));
            using var stripe = new GD.SolidBrush(Col(dark ? accent * .45 : accent, .9)); g.FillPolygon(stripe, Pts(x, y, s, d, 0, .50, -.4, .60, -.4, .60, .4, .50, .4)); g.Restore(st);
            using var gon = new GD.SolidBrush(Col(C.Lerp(ink, body, .15))); g.FillClosedCurve(gon, Pts(x, y, s, d, 0, .30, .25, .32, .34, .24, .39, -.12, .39, -.18, .25), G2.FillMode.Winding, .2f);
            using var win = new GD.SolidBrush(Col(dark ? accent2 : horizon)); for (int i = 0; i < 5; i++) { var p = Pts(x, y, s, d, 0, -.09 + i * .07, .315)[0]; g.FillRectangle(win, p.X, p.Y, (float)(s * .035), (float)(s * .035)); if (dark) lamps.Add((p.X + s * .017, p.Y + s * .017, 1.6 * u, accent, .5)); }
        });
        if (dark) { var p = Pts(x, y, s, d, 0, 1.0, 0)[0]; lamps.Add((p.X, p.Y, 2 * u, new(1, .3, .15), .9)); }
    }

    // ---- by night ----

    void Meteor(double x, double y, double len, double a, double b) => Meteor2(x, y, Math.Sign(a) * Math.Cos(a), Math.Abs(Math.Sin(a)), len, b);
    void Meteor2(double x, double y, double dx, double dy, double len, double b)
    {
        double u = Unit;
        for (double i = 0; i < len; i += .8) { double t = i / len; Splat(x - dx * i, y - dy * i, (1.7 - 1.1 * t) * u, C.Lerp(new(1, .96, .86), glow, t), .55 * b * (1 - t) * (1 - t), true); }
        Splat(x, y, 2.2 * u, star, b, true); Splat(x, y, 9 * u, glow, .28 * b, true);
    }

    void Lanterns(double u)
    {
        int n = 34 + loc.Next(26); double cx = R(loc, .25, .75) * W;
        var l = Enumerable.Range(0, n).Select(_ => { double k = loc.NextDouble(), t = loc.NextDouble(); return (S: 5 + 27 * Math.Pow(k, 3), X: cx + (R(loc, -.45, .45) * (.35 + .9 * (1 - t))) * W, Y: Yh * (.10 + .82 * t)); }).OrderBy(q => q.S).ToList();
        foreach (var q in l) Splat(q.X, q.Y, q.S * u * 1.5, accent, .20, q.S < 15);
        Draw(g =>
        {
            foreach (var q in l)
            {
                double s = q.S * u; using var b = new G2.LinearGradientBrush(P(0, q.Y - s * .75), P(0, q.Y + s * .65), Col(new C(.72, .27, .09)), Col(new C(1, .84, .48)));
                g.FillClosedCurve(b, Pts(q.X, q.Y, s, 1, R(loc, -.1, .1), -.28, -.70, .28, -.70, .50, -.45, .40, .20, .30, .60, -.30, .60, -.40, .20, -.50, -.45), G2.FillMode.Winding, .25f);
            }
        });
    }

    void Constellation(double u)
    {
        // corner points, then the lines between them
        (double[] P, int[] L)[] figs =
        {
            (new[] { -1, -.35, -.78, -.75, -.55, -.38, -.30, -.10, .35, -.12, .62, .10, 1.05, -.30, 1.25, .05, .50, .62, .28, .22, -.25, .25, -.38, .65, -.85, -.12 }, new[] { 0,1,1,2,2,3,3,4,4,5,5,6,6,7,7,5,5,8,8,9,9,10,10,11,10,3,3,12,12,0 }),   // fox
            (new[] { -1.1, .05, -.7, -.38, 0, -.45, .55, -.15, .95, -.10, 1.3, -.45, 1.35, .10, .45, .22, -.2, .38, -.8, .32, -.25, .75 }, new[] { 0,1,1,2,2,3,3,4,4,5,5,6,6,4,4,7,7,8,8,9,9,0,8,10 }),   // whale
            (new[] { 0, -.95, .12, -.35, .85, -.55, 1.2, -.15, .15, .05, .05, .55, .35, .85, -.25, .85, -.12, .05, -1.15, -.15, -.80, -.55, -.10, -.35 }, new[] { 0,1,1,2,2,3,3,4,4,5,5,6,6,7,7,5,4,8,8,9,9,10,10,11,11,0,11,8 }),   // bird
            (new[] { -.9, -.1, -.55, -.85, -.35, -.40, .35, -.40, .55, -.85, .90, -.1, .55, .55, 0, .85, -.55, .55, -.15, .22, .15, .22, 0, .38 }, new[] { 0,1,1,2,2,3,3,4,4,5,5,6,6,7,7,8,8,0,9,10,10,11,11,9 }),   // cat
            (new[] { -1.0, .5, -.85, -.35, -.45, .12, 0, -.70, .45, .12, .85, -.35, 1.0, .5 }, new[] { 0,1,1,2,2,3,3,4,4,5,5,6,6,0 }),   // crown
        };
        var f = figs[loc.Next(figs.Length)]; double s = 125 * u; var (x, y) = SkySpot(s, .25, .6); var p = Pts(x, y, s, loc.Next(2) * 2 - 1, R(loc, -.3, .3), f.P);
        Draw(g =>
        {
            using var pen = new GD.Pen(Col(glow, .34), (float)(1.4 * u));
            for (int i = 0; i < f.L.Length; i += 2) { var a = p[f.L[i]]; var b = p[f.L[i + 1]]; double dx = b.X - a.X, dy = b.Y - a.Y, d = Math.Sqrt(dx * dx + dy * dy), gap = 9 * u / d; if (gap < .4) g.DrawLine(pen, P(a.X + dx * gap, a.Y + dy * gap), P(b.X - dx * gap, b.Y - dy * gap)); }
        });
        foreach (var q in p) { double m = R(loc, .7, 1.2); Splat(q.X, q.Y, 2.1 * m * u, star, 1); Splat(q.X, q.Y, 8 * m * u, glow, .20); }
    }

    void Comet(double u, int d)
    {
        var (x, y) = SkySpot(100 * u, .3, .65); double a = R(loc, .45, .9), len = 420 * u, cx = -d * Math.Cos(a), cy = -Math.Sin(a);
        for (double i = 0; i < len; i += 2.4 * u)
        {
            double t = i / len, bend = 55 * u * t * t, w = (3.5 + 26 * t) * u, b = .075 * Math.Pow(1 - t, 1.6);
            Splat(x + cx * i - cy * bend * d, y + cy * i + cx * bend * d, w, new(1, .74, .42), b, true);
            Splat(x + cx * i * .9, y + cy * i * .9, (1.6 + 4 * t) * u, star, .16 * (1 - t) * (1 - t), true);
        }
        Splat(x, y, 4.2 * u, star, 1); Splat(x, y, 15 * u, glow, .45);
    }

    void Fireworks(double u)
    {
        int n = 5 + loc.Next(4);
        for (int k = 0; k < n; k++)
        {
            double x = R(loc, .1, .9) * W, y = Yh * R(loc, .16, .62), s = R(loc, 60, 150) * u; int rays = 26 + loc.Next(24);
            C c = loc.Next(4) switch { 0 => new(1, .34, .18), 1 => new(1, .78, .32), 2 => new(.80, .85, .26), _ => new(1, .92, .74) };
            Splat(x, y, s * .8, c, .10);
            for (int i = 0; i < rays; i++)
            {
                double a = i * 6.283 / rays + R(loc, -.05, .05), l = s * R(loc, .75, 1);
                for (double q = .12; q < 1; q += .018) { double px_ = x + Math.Cos(a) * l * q, py = y + Math.Sin(a) * l * q + s * .28 * q * q; Splat(px_, py, (.7 + .9 * q) * u, c, .10 + .5 * Math.Pow(q, 3)); }
                Splat(x + Math.Cos(a) * l, y + Math.Sin(a) * l + s * .28, 2 * u, star, .8);
            }
        }
    }

    void Sleigh()
    {
        double s = sunR * .34, x = sunX, y = sunY + sunR * .10; int d = 1;
        Draw(g =>
        {
            using var b = new GD.SolidBrush(Col(ink)); using var pen = new GD.Pen(Col(ink), (float)Math.Max(1, s * .05));
            for (int i = 0; i < 4; i++)
            {
                double rx = x + s * (.95 + i * .92), ry = y - s * (.18 + i * .20), q = s * .42, k = i % 2 == 0 ? .12 : -.10;
                g.FillClosedCurve(b, Pts(rx, ry, q, d, -.15, -.75, -.1, -.3, -.24, .35, -.22, .62, -.62, .82, -.78, 1.08, -.62, .84, -.50, .62, -.06, .3, .12, -.5, .14), G2.FillMode.Winding, .35f);
                foreach (var lx_ in new[] { -.58, -.42, .32, .46 }) g.DrawLines(pen, Pts(rx, ry, q, d, -.15, lx_, .05, lx_ + (lx_ > 0 ? .34 : -.30) + k, .42, lx_ + (lx_ > 0 ? .30 : -.42) + k * 2, .80));
                g.DrawLines(pen, Pts(rx, ry, q, d, -.15, .78, -.74, .60, -1.05, .72, -1.32)); g.DrawLines(pen, Pts(rx, ry, q, d, -.15, .66, -1.02, .44, -1.22));
                if (i == 3) lamps.Add((rx + q * 1.05, ry - q * .80, s * .05, new(1, .15, .08), 1));
            }
            g.DrawLine(pen, P(x + s * .3, y - s * .05), P(x + s * 3.7, y - s * .85));
            g.FillClosedCurve(b, Pts(x - s * .2, y, s, d, -.1, -.62, -.34, -.50, .10, .30, .12, .52, -.22, .42, -.20, .25, -.02, -.25, -.06, -.38, -.30), G2.FillMode.Winding, .3f);
            g.DrawCurve(pen, Pts(x - s * .2, y, s, d, -.1, -.6, .26, .35, .28, .62, .06));
            g.FillEllipse(b, (float)(x - s * .85), (float)(y - s * .62), (float)(s * .58), (float)(s * .62));   // the sack
            g.FillEllipse(b, (float)(x - s * .30), (float)(y - s * .50), (float)(s * .36), (float)(s * .48)); g.FillEllipse(b, (float)(x - s * .20), (float)(y - s * .72), (float)(s * .22), (float)(s * .24));
            g.FillPolygon(b, Pts(x - s * .09, y - s * .62, s, d, 0, -.11, 0, .11, 0, -.14, -.24));
        });
    }

    void Witch()
    {
        double s = sunR * .62, x = sunX, y = sunY + sunR * .05;
        Draw(g =>
        {
            using var b = new GD.SolidBrush(Col(ink)); using var pen = new GD.Pen(Col(ink), (float)(s * .045));
            g.DrawLine(pen, Pts(x, y, s, 1, -.12, -.6, .28)[0], Pts(x, y, s, 1, -.12, 1, .28)[0]);
            g.FillPolygon(b, Pts(x, y, s, 1, -.12, -.55, .24, -1.15, .08, -1.1, .28, -1.15, .48, -.55, .33));
            g.FillClosedCurve(b, Pts(x, y, s, 1, -.12, .12, -.42, .22, -.18, .20, .28, -.30, .30, -.92, -.02, -.60, -.02, -.70, -.22, -.25, -.12, .0, -.40), G2.FillMode.Winding, .3f);
            g.FillClosedCurve(b, Pts(x, y, s, 1, -.12, .10, -.22, .45, .08, .62, .25, .56, .30, .30, .12, .06, 0), G2.FillMode.Winding, .3f);
            g.FillEllipse(b, (float)(x + s * .02), (float)(y - s * .68), (float)(s * .24), (float)(s * .26));
            g.FillPolygon(b, Pts(x + s * .14, y - s * .58, s, 1, -.15, -.32, 0, .30, 0, .30, -.05, .13, -.08, -.10, -.56, -.14, -.07, -.32, -.05));
        });
        for (int k = 0; k < 7; k++)
        {
            double bx = sunX + R(loc, -3.2, 3.2) * sunR, by = sunY + R(loc, -1.4, 1.8) * sunR, q = sunR * R(loc, .10, .20);
            Draw(g => { using var b = new GD.SolidBrush(Col(ink)); for (int w = -1; w <= 1; w += 2) g.FillPolygon(b, Pts(bx, by, q, w, 0, 0, -.15, .10, -.32, .18, -.12, .55, -.42, 1.1, -.10, .80, -.06, .68, .16, .48, .02, .30, .22, .12, .12, 0, .32)); });
        }
    }

    void Ufo(double x, double y)
    {
        double u = Unit, s = 58 * u, top_ = Math.Max(Yh * .35, y - H * .34), w0 = s * .35, w1 = s * 1.15;
        Draw(g =>
        {
            using var beam = new G2.LinearGradientBrush(P(0, top_), P(0, y + 2), Col(new(1, .88, .48), .36), Col(new(1, .82, .40), .06));
            g.FillPolygon(beam, new[] { P(x - w0, top_), P(x + w0, top_), P(x + w1, y), P(x - w1, y) });
            using var pool = new GD.SolidBrush(Col(new(1, .84, .45), .22)); g.FillEllipse(pool, (float)(x - w1), (float)(y - w1 * .16), (float)(w1 * 2), (float)(w1 * .32));
            using var dome = new GD.SolidBrush(Col(new(.95, .78, .42), .85)); g.FillPie(dome, (float)(x - s * .42), (float)(top_ - s * .58), (float)(s * .84), (float)(s * .84), 180, 180);
            using var b = new G2.LinearGradientBrush(P(0, top_ - s * .25), P(0, top_ + s * .2), Col(rockLit * 1.5), Col(ink * 1.5)); g.FillEllipse(b, (float)(x - s), (float)(top_ - s * .27), (float)(s * 2), (float)(s * .46));
            // a cow on its way up
            double cy = top_ + (y - top_) * .55, c = s * .20; using var k = new GD.SolidBrush(Col(ink));
            g.FillClosedCurve(k, Pts(x, cy, c, 1, .25, -.9, -.3, .55, -.35, .85, -.6, 1.35, -.45, 1.25, -.2, .8, -.05, .7, .3, -.8, .3), G2.FillMode.Winding, .25f);
            foreach (var l in new[] { -.75, -.5, .4, .62 }) { using var pen = new GD.Pen(Col(ink), (float)(c * .16)); g.DrawLine(pen, Pts(x, cy, c, 1, .25, l, .2)[0], Pts(x, cy, c, 1, .25, l * 1.25, .85)[0]); }
        });
        for (int i = -3; i <= 3; i++) lamps.Add((x + i * s * .27, top_ + s * .05 - Math.Abs(i) * s * .025, 2.4 * u, i % 2 == 0 ? accent2 : new(1, .4, .2), .9));
        Splat(x, top_, s * 1.1, accent, .10);
    }

    // ---- on land ----

    void Cabin(double x, double y, double s)
    {
        Draw(g =>
        {
            var wall = dark ? C.Lerp(ink, rockLit, .18) : C.Lerp(rockShade, new(.52, .36, .28), .45); var roof = dark ? C.Lerp(snowShade, rockLit, .4) : winter > .6 ? snowLit : accent * .9;
            using var b = new GD.SolidBrush(Col(wall)); using var b2 = new GD.SolidBrush(Col(wall * .75)); using var r = new GD.SolidBrush(Col(roof)); using var r2 = new GD.SolidBrush(Col(roof * .82)); using var lite = new GD.SolidBrush(Col(dark ? accent2 : new(1, .93, .72)));
            g.FillRectangle(b, (float)(x - s * .75), (float)(y - s * .55), (float)(s * .95), (float)(s * .6)); g.FillPolygon(b2, Pts(x, y, s, 1, 0, .2, .05, .2, -.55, .48, -1.0, .76, -.55, .76, .05));
            g.FillRectangle(b2, (float)(x - s * .48), (float)(y - s * 1.22), (float)(s * .13), (float)(s * .4));
            g.FillPolygon(r, Pts(x, y, s, 1, 0, -.84, -.50, -.54, -1.05, .48, -1.05, .16, -.50)); g.FillPolygon(r2, Pts(x, y, s, 1, 0, .48, -1.05, .84, -.50, .75, -.48, .47, -.92));
            foreach (var q in new[] { -.58, -.20 }) g.FillRectangle(lite, (float)(x + q * s), (float)(y - s * .38), (float)(s * .19), (float)(s * .19)); g.FillRectangle(lite, (float)(x + s * .41), (float)(y - s * .42), (float)(s * .14), (float)(s * .18));
        });
        if (dark) { foreach (var q in new[] { -.49, -.10, .48 }) lamps.Add((x + q * s, y - s * .30, s * .11, accent, .55)); Splat(x, y, s * 1.5, accent, .12); }
        for (int i = 0; i < 46; i++) { double t = i / 46.0; Splat(x - s * .41 + Math.Sin(t * 5 + 1) * s * .28 * t + s * .9 * t * t, y - s * (1.3 + 2.6 * t), s * (.05 + .22 * t), dark ? cloud : new C(1, 1, 1), (dark ? .11 : .16) * (1 - t)); }
    }

    void Campfire(double x, double y, double s)
    {
        Splat(x, y, s * 5, new(1, .45, .14), .28); Splat(x, y - s * .3, s * 1.6, new(1, .55, .2), .45);
        Draw(g =>
        {
            using var tent = new GD.SolidBrush(Col(new C(.62, .30, .13))); using var tent2 = new GD.SolidBrush(Col(new C(.27, .12, .06))); using var d = new GD.SolidBrush(Col(ink)); using var f1 = new GD.SolidBrush(Col(new C(1, .46, .12))); using var f2 = new GD.SolidBrush(Col(new C(1, .86, .45))); using var log = new GD.Pen(Col(ink * 2), (float)(s * .16));
            g.FillPolygon(tent2, Pts(x, y, s, 1, 0, 1.6, .15, 2.6, -1.45, 4.3, -.05, 3.7, .2)); g.FillPolygon(tent, Pts(x, y, s, 1, 0, 1.5, .2, 2.6, -1.45, 3.1, .25)); g.FillPolygon(d, Pts(x, y, s, 1, 0, 2.15, .22, 2.55, -.95, 2.65, .23));
            g.DrawLine(log, P(x - s * .5, y + s * .1), P(x + s * .5, y - s * .06)); g.DrawLine(log, P(x + s * .5, y + s * .1), P(x - s * .5, y - s * .06));
            g.FillClosedCurve(f1, Pts(x, y, s, 1, 0, -.34, 0, -.36, -.42, -.12, -.75, -.02, -1.25, .22, -.8, .38, -.4, .30, 0)); g.FillClosedCurve(f2, Pts(x, y, s, 1, 0, -.16, 0, -.18, -.3, .02, -.72, .18, -.28, .14, 0));
            foreach (var (px_, k) in new[] { (-1.35, 1), (-2.1, 1) }) { g.FillEllipse(d, (float)(x + px_ * s - s * .16), (float)(y - s * .95), (float)(s * .32), (float)(s * .32)); g.FillClosedCurve(d, Pts(x + px_ * s, y, s, k, 0, -.24, .12, -.26, -.5, 0, -.68, .22, -.48, .25, -.2, .62, -.16, .60, .12)); }
        });
        for (int i = 0; i < 26; i++) { double t = loc.NextDouble(); Splat(x + R(loc, -.5, .5) * s * (1 + 2 * t), y - s * (1 + 4.5 * t), s * .035, new(1, .6, .2), .9 * (1 - t)); }
    }

    // ---- on the water ----

    /// <summary>A patch of open water between two depths down the picture (0 horizon, 1 bottom).</summary>
    (double X, double Y) WaterSpot(double a, double b, double room)
    {
        double w0 = style == "City" ? H * (portrait ? .80 : .82) : Yh; (double, double) best = (W * .5, w0 + (H - w0) * (a + b) / 2); int score = -1;
        for (int i = 0; i < 500; i++)
        {
            double x = R(loc, .15, .85) * W, y = w0 + (H - w0) * R(loc, a, b); if (style == "City") return (x, y);
            int ok = 0; double z = (camH - waterLevel) * F / Math.Max(1, y - Yh);
            for (int j = -3; j <= 3; j++) { double xx = x + j * room / 3; int k = (int)y * W + Math.Clamp((int)xx, 0, W - 1); if (Height((xx - W / 2.0) / F * z, z, 6) <= waterLevel && z1[k] > z * .9) ok++; }
            if (ok > score) { score = ok; best = (x, y); if (ok == 7) break; }
        }
        return best;
    }

    /// <summary>Things on the water, with a broken-up mirror image below.</summary>
    void Afloat(double y, double h, Action<GD.Graphics> draw)
    {
        var before = (byte[])px.Clone(); Draw(draw); int n = (int)(h * .8);
        Parallel.For((int)y, Math.Min(H, (int)y + n), yy =>
        {
            double t = (yy - y) / n; for (int x = 0; x < W; x++)
            {
                double s = Math.Sin(yy * .9 / Math.Max(1, H / 1000.0) + Value(x * .05, yy * .3, 5) * 6) * h * .025 * (.3 + t); int sx = Math.Clamp((int)(x + s), 0, W - 1), sy = (int)(2 * y - yy * 1.0) ; if (sy < 0) continue; int i = (sy * W + sx) * 4, j = (yy * W + x) * 4;
                if (before[i] == px[i] && before[i + 1] == px[i + 1] && before[i + 2] == px[i + 2]) continue;
                for (int k = 0; k < 3; k++) px[j + k] = (byte)(px[j + k] + (px[i + k] * .9 - px[j + k]) * .45 * (1 - t));
            }
        });
    }

    void Sailboat(int d)
    {
        double s = H * R(loc, .045, .075); var (x, y) = WaterSpot(.10, .32, s);
        var sail = dark ? C.Lerp(snowLit, accent2, .3) : new C(1, 1, 1); var jib = dark ? sail * .75 : accent;
        Afloat(y, s * 1.4, g =>
        {
            using var hull = new GD.SolidBrush(Col(dark ? ink * 1.5 : ink)); using var a = new GD.SolidBrush(Col(sail)); using var b = new GD.SolidBrush(Col(jib)); using var mast = new GD.Pen(Col(ink), (float)Math.Max(1, s * .025));
            g.FillClosedCurve(hull, Pts(x, y, s, d, 0, -.52, -.13, .62, -.17, .45, .015, -.40, .015), G2.FillMode.Winding, .12f); g.DrawLine(mast, Pts(x, y, s, d, 0, .04, -.1)[0], Pts(x, y, s, d, 0, .04, -1.42)[0]);
            g.FillClosedCurve(a, Pts(x, y, s, d, 0, 0, -.22, 0, -1.36, -.22, -.85, -.50, -.24), G2.FillMode.Winding, .12f); g.FillClosedCurve(b, Pts(x, y, s, d, 0, .08, -.24, .08, -1.20, .36, -.70, .58, -.24), G2.FillMode.Winding, .12f);
        });
        if (dark) lamps.Add((Pts(x, y, s, d, 0, .04, -1.44)[0].X, y - s * 1.44, H * .0016, accent2, .9));
    }

    void Whale(int d)
    {
        double s = H * R(loc, .085, .12); var (x, y) = WaterSpot(.30, .62, s * 1.2); var c = dark ? C.Lerp(ink, rockShade, .7) : C.Lerp(ink, rockShade, .45);
        Afloat(y, s * 1.1, g =>
        {
            using var b = new G2.LinearGradientBrush(P(0, y - s * 1.1), P(0, y + s * .05), Col(C.Lerp(c, rockLit, dark ? .28 : .22)), Col(c));
            g.FillClosedCurve(b, Pts(x, y, s, d, 0, -.13, .02, -.09, -.35, -.05, -.66, -.22, -.80, -.55, -.88, -.74, -1.02, -.56, -1.05, -.26, -1.0, .0, -.84, .26, -1.0, .56, -1.05, .74, -1.02, .55, -.88, .22, -.80, .05, -.66, .09, -.35, .15, .02), G2.FillMode.Winding, .45f);   // the tail, going down
            g.FillClosedCurve(b, Pts(x, y, s, d, 0, .75, .02, 1.0, -.10, 1.4, -.16, 1.85, -.08, 2.1, .02), G2.FillMode.Winding, .5f);   // its back
        });
        var foam = dark ? C.Lerp(snowShade, snowLit, .5) : new C(1, 1, 1);
        for (int i = 0; i < 70; i++) { double q = R(loc, -1, 1); Splat(x + q * s * .34, y + R(loc, -.03, .05) * s, s * R(loc, .008, .03), foam, .5); if (i < 45) Splat(x + d * s * R(loc, .72, 2.15), y + R(loc, 0, .05) * s, s * R(loc, .008, .025), foam, .4); }
        for (int i = 0; i < 60; i++) { double t = i / 60.0; Splat(x + d * s * 1.75 + R(loc, -.22, .22) * s * t, y - s * (.12 + .62 * t), s * (.015 + .06 * t), foam, .20 * (1 - t * .7)); }   // spout
    }

    void Serpent(int d)
    {
        double s = H * R(loc, .075, .10); var (x, y) = WaterSpot(.26, .55, s * 2.2); var c = dark ? C.Lerp(ink, rockShade, .8) : C.Lerp(ink, veg, .55);
        Afloat(y, s * 1.8, g =>
        {
            using var b = new G2.LinearGradientBrush(P(0, y - s * 1.8), P(0, y + s * .1), Col(C.Lerp(c, rockLit, .32)), Col(c)); using var fin = new GD.SolidBrush(Col(C.Lerp(c, accent, dark ? .30 : .55)));
            for (int i = 0; i < 3; i++)
            {
                double o = -1.15 - i * 1.0, k = .62 - i * .14; using var hump = new G2.GraphicsPath { FillMode = G2.FillMode.Alternate };
                hump.AddCurve(Pts(x, y, s, d, 0, o - .42, .02, o - .30, -k * .75, o, -k, o + .30, -k * .75, o + .42, .02), .6f); hump.AddLine(Pts(x, y, s, d, 0, o + .42, .02)[0], Pts(x, y, s, d, 0, o + .20, .02)[0]);
                hump.AddCurve(Pts(x, y, s, d, 0, o + .20, .02, o + .12, -k * .42, o, -k * .55, o - .12, -k * .42, o - .20, .02), .6f); hump.CloseFigure();
                for (int j = -1; j <= 1; j++) g.FillPolygon(fin, Pts(x, y, s, d, 0, o + j * .2 - .08, -k * (j == 0 ? .97 : .88), o + j * .2 - .10, -k * (j == 0 ? .97 : .88) - .16, o + j * .2 + .09, -k * (j == 0 ? .97 : .88)));
                g.FillPath(b, hump);
            }
            foreach (var (fx, fy) in new[] { (-.32, -.55), (-.26, -.85), (-.17, -1.12), (-.02, -1.36) }) g.FillPolygon(fin, Pts(x, y, s, d, 0, fx + .06, fy - .12, fx - .16, fy - .10, fx + .06, fy + .12));
            g.FillClosedCurve(b, Pts(x, y, s, d, 0, -.30, .02, -.34, -.45, -.24, -.90, -.05, -1.32, .18, -1.52, .42, -1.50, .66, -1.36, .92, -1.26, .90, -1.14, .60, -1.14, .36, -1.18, .20, -1.12, .06, -.82, .02, -.45, .08, .02), G2.FillMode.Winding, .45f);   // neck and head
            g.FillPolygon(fin, Pts(x, y, s, d, 0, .22, -1.46, .02, -1.80, .34, -1.50)); g.FillPolygon(fin, Pts(x, y, s, d, 0, .12, -1.36, -.16, -1.58, .14, -1.22));
            var e = Pts(x, y, s, d, 0, .47, -1.37)[0]; using var eye = new GD.SolidBrush(Col(accent2)); float q = (float)(s * .035); g.FillEllipse(eye, e.X - q, e.Y - q, q * 2, q * 2); if (dark) lamps.Add((e.X, e.Y, s * .03, accent, .8));
        });
        var foam = dark ? C.Lerp(snowShade, snowLit, .4) : new C(1, 1, 1);
        foreach (var o in new[] { -.1, -.85, -1.45, -1.85, -2.45, -2.85, -3.4 }) for (int i = 0; i < 12; i++) Splat(x + d * s * (o + R(loc, -.2, .2)), y + R(loc, -.02, .05) * s, s * R(loc, .008, .028), foam, .45);
    }

    void Lighthouse(int d)
    {
        double s = H * R(loc, .17, .22), w0 = style == "City" ? .25 : .12; var (x, y) = WaterSpot(w0, w0 + .16, s * .5);
        if (loc.Next(2) == 0) x = W * R(loc, .12, .25); else x = W * R(loc, .75, .88);
        double lampY = y - s * 1.02;
        if (dark)
            for (int k = -1; k <= 1; k += 2)
                Draw(g => { double L = W * .55, a = .10 * k * d; using var b = new G2.LinearGradientBrush(P(x, 0), P(x + k * L, 0), Col(new(1, .84, .50), .42), Col(new(1, .84, .50), 0)) { WrapMode = G2.WrapMode.TileFlipX }; g.FillPolygon(b, new[] { P(x, lampY - s * .012), P(x + k * L * .98, lampY - L * (.07 + a)), P(x + k * L * .98, lampY + L * (.05 - a)), P(x, lampY + s * .012) }); });
        Afloat(y, s * 1.2, g =>
        {
            var white = dark ? C.Lerp(rockShade, snowLit, .55) : new C(1, 1, 1); var red = dark ? new C(.34, .10, .05) : accent;
            using var rock = new GD.SolidBrush(Col(C.Lerp(rockShade, ink, .35))); using var rock2 = new GD.SolidBrush(Col(C.Lerp(rockShade, rockLit, .35)));
            g.FillPolygon(rock, Pts(x, y, s, d, 0, -.62, .02, -.50, -.07, -.36, -.09, -.26, -.17, -.02, -.19, .18, -.16, .30, -.08, .48, -.05, .60, .02)); g.FillPolygon(rock2, Pts(x, y, s, d, 0, -.26, -.17, -.02, -.19, .18, -.16, .05, -.11, -.12, -.12));
            using var tower = new G2.GraphicsPath(); tower.AddPolygon(Pts(x, y, s, 1, 0, -.115, -.15, -.07, -.94, .07, -.94, .115, -.15));
            using (var b = new GD.SolidBrush(Col(white))) g.FillPath(b, tower); var st = g.Save(); g.SetClip(tower); using (var b = new GD.SolidBrush(Col(red))) for (int i = 0; i < 3; i++) g.FillRectangle(b, (float)(x - s * .2), (float)(y - s * (.85 - i * .27)), (float)(s * .4), (float)(s * .135));
            using (var sh = new G2.LinearGradientBrush(P(x - s * .13, 0), P(x + s * .13, 0), Col(ink, lx > 0 ? .5 : 0), Col(ink, lx > 0 ? 0 : .5))) g.FillRectangle(sh, (float)(x - s * .125), (float)(y - s), (float)(s * .25), (float)s); g.Restore(st);
            using var dk = new GD.SolidBrush(Col(ink)); using var lamp = new GD.SolidBrush(Col(dark ? new C(1, .93, .68) : new C(1, .95, .75)));
            g.FillRectangle(dk, (float)(x - s * .095), (float)(y - s * .955), (float)(s * .19), (float)(s * .022)); g.FillRectangle(lamp, (float)(x - s * .048), (float)(y - s * 1.055), (float)(s * .096), (float)(s * .10)); g.FillPolygon(dk, Pts(x, y, s, 1, 0, -.07, -1.05, 0, -1.15, .07, -1.05));
        });
        if (dark) { Splat(x, lampY, s * .05, new(1, .92, .7), 1); Splat(x, lampY, s * .25, accent, .30); }
    }

    // ---- wonders ----

    void SkyIsland(double u)
    {
        double s = 135 * u; var (x, y) = SkySpot(s, .3, .6); double far = .22; C Fog(C c) => C.Lerp(c, mist, far); var r = new Random(ns + 5);
        Draw(g =>
        {
            // rock hanging below
            var under = new List<double> { -1, 0 }; for (int i = 1; i < 14; i++) { double t = i / 14.0; under.Add(-1 + 2 * t); under.Add((Math.Pow(Math.Sin(Math.PI * t), 1.5) * .85 + .05) * R(r, .62, 1.08)); } under.Add(1); under.Add(0);
            using var rock = new G2.LinearGradientBrush(P(0, y - 1), P(0, y + s), Col(Fog(C.Lerp(rockShade, rockLit, .45))), Col(Fog(rockShade))); g.FillPolygon(rock, Pts(x, y, s, 1, 0, under.ToArray()));
            using var facet = new GD.SolidBrush(Col(rockLit, .22)); for (int i = 0; i < 9; i++) { double q = R(r, -.75, .75), h = Math.Pow(1 - q * q, 1.4) * .62; g.FillPolygon(facet, Pts(x, y, s, 1, 0, q, .03, q + .10, .03, q + .03 - q * .1, h)); }
            var gc = dark ? C.Lerp(veg * 2, rockLit, .35) : C.Lerp(veg, new(.62, .86, .66), .5);
            using var grass = new GD.SolidBrush(Col(Fog(gc))); g.FillClosedCurve(grass, Pts(x, y, s, 1, 0, -1.03, .02, -.7, -.10, -.2, -.16, .3, -.13, .75, -.08, 1.03, .02, .5, .07, 0, .05, -.5, .08), G2.FillMode.Winding, .4f);
            // a waterfall off the edge
            using var fall = new G2.LinearGradientBrush(P(0, y), P(0, y + s * 1.35), Col(dark ? snowLit : new(1, 1, 1), .85), Col(new(1, 1, 1), 0)); g.FillPolygon(fall, Pts(x, y, s, 1, 0, .60, -.03, .68, -.03, .73, 1.3, .56, 1.3));
            for (int i = 0; i < 9; i++) { double q = -.8 + i * .13 + R(r, -.04, .04); if (q > -.12 && q < .22) continue; Pine(g, x + q * s, y - s * .08 * (1 - q * q), s * R(r, .20, .38), s * .065, Fog(veg * .8), Fog(C.Lerp(veg, rockLit, .4)), i); }
        });
        Cabin(x + s * .05, y - s * .13, s * .20); Lamps();
    }

    void Dragon(double u, int d)
    {
        double s = Math.Min(125 * u, W * .19); var (x, y) = SkySpot(s * 2, .28, .55); var c = dark ? ink : C.Lerp(ink, cloudShade, .12); double far = 0;
        if (dark && !showSun) { c = C.Lerp(ink, horizon, .75); }
        Draw(g =>
        {
            using var b = new GD.SolidBrush(Col(C.Lerp(c, mist, far))); using var wing2 = new GD.SolidBrush(Col(C.Lerp(c, mist, dark ? .10 : .22)));
            void Wing(GD.Brush br, double ox, double oy, double k, double rot)
            {
                using var p = new G2.GraphicsPath(); GD.PointF[] Q(params double[] a) => Pts(x + d * ox * s, y + oy * s, s * k, d, rot, a);
                p.AddCurve(Q(.12, .04, .16, -.35, .02, -.78, -.28, -1.08), .4f);   // leading edge up to the claw
                p.AddCurve(Q(-.28, -1.08, -.85, -.98, -1.38, -.62), .4f);           // out to the tip
                p.AddCurve(Q(-1.38, -.62, -1.10, -.60, -.98, -.36), .5f); p.AddCurve(Q(-.98, -.36, -.76, -.42, -.62, -.14), .5f); p.AddCurve(Q(-.62, -.14, -.42, -.22, -.26, .08), .5f);   // scalloped trailing edge
                p.CloseFigure(); g.FillPath(br, p);
            }
            Wing(wing2, .28, -.05, .82, .42);
            g.FillClosedCurve(b, Pts(x, y, s, d, 0, 1.28, -.34, 1.16, -.42, 1.02, -.46, .88, -.40, .72, -.20, .45, -.10, .05, -.12, -.35, -.02, -.75, .14, -1.15, .16, -1.55, .02, -1.86, -.14, -1.58, .10, -1.18, .28, -.75, .28, -.35, .20, .05, .18, .42, .12, .74, -.02, .92, -.22, 1.04, -.27, 1.26, -.26), G2.FillMode.Winding, .4f);   // snout to tail
            g.FillPolygon(b, Pts(x, y, s, d, 0, -1.80, -.12, -2.10, -.34, -2.02, -.10, -2.14, .08)); g.FillPolygon(b, Pts(x, y, s, d, 0, 1.03, -.44, .80, -.66, .92, -.40)); g.FillPolygon(b, Pts(x, y, s, d, 0, .98, -.42, .70, -.54, .86, -.33));
            for (int i = 0; i < 9; i++) { double q = .5 - i * .2, h = q > .05 ? -.10 : q > -.75 ? -.10 + (.05 - q) * .30 : .15; g.FillPolygon(b, Pts(x, y, s, d, 0, q + .06, h, q - .07, h - .10, q - .08, h + .02)); }
            foreach (var q in new[] { .30, -.40 }) g.FillClosedCurve(b, Pts(x, y, s, d, 0, q + .08, .08, q - .02, .30, q - .20, .36, q - .26, .44, q - .28, .34, q - .16, .26, q - .12, .08), G2.FillMode.Winding, .3f);
            Wing(b, .18, -.02, 1, 0);
        });
        var m = Pts(x, y, s, d, 0, 1.30, -.29)[0];
        if (dark || loc.Next(2) == 0)
            for (int i = 0; i < 80; i++) { double t = i / 80.0; Splat(m.X + d * s * 1.05 * t, m.Y + s * (.22 * t + (Value(t * 9, 1, ns) - .5) * .20 * t), s * (.012 + .085 * t), C.Lerp(new(1, .85, .45), new(1, .32, .08), t), (dark ? .34 : .42) * (1 - t)); }
        if (dark) { var e = Pts(x, y, s, d, 0, 1.08, -.37)[0]; lamps.Add((e.X, e.Y, s * .014, accent2, 1)); }
    }

    void Snow()
    {
        var r = new Random(ns + monitor * 3 + 1); double u = H / 1440.0; int n = (int)(1100 * snowfall * W / H); var c = dark ? C.Lerp(snowLit, star, .5) : new C(1, 1, 1);
        for (int i = 0; i < n; i++) { double k = Math.Pow(r.NextDouble(), 9); Splat(r.NextDouble() * W, r.NextDouble() * H, (1 + 7 * k) * u, c, (dark ? .42 : .85) * (1 - .72 * k)); }
    }
}
