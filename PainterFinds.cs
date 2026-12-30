using System.Runtime.InteropServices;
using GD = System.Drawing;
using G2 = System.Drawing.Drawing2D;

namespace Brightness;

/// <summary>The things to spot: where they go, and the ones made of light. The solid ones are 3D models (PainterSpots).</summary>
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

    int GiantDir => variant > .5 ? 1 : -1;

    /// <summary>Paints the find. onGround: the ones standing on land, painted before the water so it mirrors them.</summary>
    void Marks(bool onGround)
    {
        double u = Unit; int dir = loc.Next(2) * 2 - 1;
        if (onGround)
        {
            switch (find)
            {
                case "cabin": if (spot is var (cx, cy, cz)) Cabin(cx, cy, Math.Clamp(.10 / cz * F, H * .026, H * .065), cz); break;
                case "campfire": if (spot is var (fx, fy, fz)) Campfire(fx, fy, Math.Clamp(.055 / fz * F, H * .019, H * .036), fz); break;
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
                foreach (var b in l) { var far = 1 - b.S / 80; Balloon(b.X * W, b.Y * Yh, b.S * u, C.Lerp(cs[b.H], mist, far * .3), C.Lerp(accent2, mist, far * .3), false, .05 + far * .35); }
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



    void Contrail(double u)
    {
        double a = R(loc, -.35, .35), x0 = R(loc, .55, .9) * W, y0 = Yh * R(loc, .15, .4), len = W * R(loc, .4, .7); int d = loc.Next(2) * 2 - 1; if (d < 0) x0 = W - x0;
        double c = Math.Cos(a) * d, s = -Math.Abs(Math.Sin(a)); int n = (int)len;
        for (int i = 14; i < n; i += 2)
        {
            double t = i / (double)n, w = (1.4 + 7 * t) * u, wob = (Fbm(i / (40 * u), 1, ns + 130, 3) - .5) * 14 * t * u, x = x0 - c * i, y = y0 - s * i;
            foreach (var o in new[] { -2.6, 2.6 }) Splat(x, y + o * u * (1 - t * .5) + wob, w, new(1, 1, 1), .15 * (1 - t) * (1 - t) + .012, true);
        }
        Jet(x0, y0, 17 * u, d, Math.Atan2(-s, Math.Abs(c)));
    }




    // ---- by night ----

    void Meteor(double x, double y, double len, double a, double b) => Meteor2(x, y, Math.Sign(a) * Math.Cos(a), Math.Abs(Math.Sin(a)), len, b);
    void Meteor2(double x, double y, double dx, double dy, double len, double b)
    {
        double u = Unit;
        for (double i = 0; i < len; i += .8) { double t = i / len; Splat(x - dx * i, y - dy * i, (1.7 - 1.1 * t) * u, C.Lerp(new(1, .96, .86), glow, t), .55 * b * (1 - t) * (1 - t), true); }
        Splat(x, y, 2.2 * u, star, b, true); Splat(x, y, 9 * u, glow, .28 * b, true);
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




    // ---- on land ----



    // ---- on the water ----

    /// <summary>A patch of open water between two depths down the picture (0 horizon, 1 bottom).</summary>
    (double X, double Y) WaterSpot(double a, double b, double room, Random? by = null)
    {
        double w0 = style == "City" ? H * (portrait ? .80 : .82) : Yh; (double, double) best = (W * .5, w0 + (H - w0) * (a + b) / 2); int score = -1;
        for (int i = 0; i < 500; i++)
        {
            double x = R(by ?? loc, .15, .85) * W, y = w0 + (H - w0) * R(by ?? loc, a, b); if (style == "City") return (x, y);
            int ok = 0; double z = (camH - waterLevel) * F / Math.Max(1, y - Yh);
            for (int j = -3; j <= 3; j++) { double xx = x + j * room / 3; int k = (int)y * W + Math.Clamp((int)xx, 0, W - 1); if (Height((xx - W / 2.0) / F * z, z, 6) <= waterLevel && z1[k] > z * .9) ok++; }
            if (ok > score) { score = ok; best = (x, y); if (ok == 7) break; }
        }
        return best;
    }

    /// <summary>Things on the water, with a broken-up mirror image below.</summary>
    void Afloat(double y, double h, Action draw)
    {
        if (boatAt != null || tale == "whale") { draw(); return; }
        var before = (byte[])px.Clone(); draw(); int n = (int)(h * .8);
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





    // ---- wonders ----



    void Snow()
    {
        var r = new Random(ns + monitor * 3 + 1); double u = H / 1440.0; int n = (int)(1100 * snowfall * W / H); var c = dark ? C.Lerp(snowLit, star, .5) : new C(1, 1, 1);
        for (int i = 0; i < n; i++) { double k = Math.Pow(r.NextDouble(), 9); Splat(r.NextDouble() * W, r.NextDouble() * H, (1 + 7 * k) * u, c, (dark ? .42 : .85) * (1 - .72 * k)); }
    }
}
