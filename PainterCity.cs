using GD = System.Drawing;
using G2 = System.Drawing.Drawing2D;

namespace Brightness;

/// <summary>The city: towers with two faces in perspective, set back in steps, lit from the sun's side; sometimes a bridge.</summary>
sealed partial class Painter
{
    enum Face { Punched, Ribbon, Glass, Fins }

    void City()
    {
        double shore = H * (portrait ? .80 : .82), u = H / 1440.0;
        SkyRows(Yh); Stars();
        double dens = R(place, .7, 1.3), tall = R(place, .75, 1.2) * (portrait ? .8 : 1); var extra = new Random(ns + 77); bool bridge = extra.NextDouble() < .45 && wonderHere; int bridgeSide = extra.Next(2) * 2 - 1;
        for (int k = 0; k < 4; k++)
        {
            double t = k / 3.0; var r = new Random(ns + k * 101 + monitor * 7);
            var body = dark ? C.Lerp(C.Lerp(horizon, mid, .35), ink * 1.4, Math.Pow(t, .6)) : C.Lerp(C.Lerp(horizon, cloudShade, .55), rockShade, Math.Pow(t, 1.1) * .82); double foot = shore - (1 - t) * H * .012;
            if (k == 2 && bridge) Bridge(shore, bridgeSide, u, C.Lerp(body, dark ? glow : white, dark ? .10 : .12), C.Lerp(body, dark ? ink : rockShade, .35));
            Draw(g =>
            {
                double x = -R(r, 0, 60) * u; var row = new List<(double X, double W, double H, int Seed, double Tone)>();
                while (x < W)
                {
                    double w = R(r, 42, 108) * u * (.72 + .38 * t), core = Math.Pow(Fbm((x / H + xOff) * 1.3, k * .7, ns + 120, 2), 1.7) * 2.1, h = H * tall * (.05 + .42 * core * R(r, .35, 1)) * (1 - .38 * t);
                    row.Add((x, w, h, r.Next(), R(r, .90, 1.10))); x += w * R(r, .80, 1.25) / dens;
                }
                foreach (var b in row.OrderByDescending(b => Math.Abs(b.X + b.W / 2 - W / 2.0))) Tower(g, b.X, b.W, foot, b.H, t, body * b.Tone, new Random(b.Seed), u, k);   // outer ones first: their inner sides are hidden by the next
            });
            // haze between the rows
            Parallel.For((int)(shore - H * .5), (int)shore + 1, y =>
            {
                double f = Math.Pow(Math.Clamp((y - (shore - H * .5)) / (H * .5), 0, 1), 2) * (dark ? .24 : .38) * (1 - t); if (f <= 0) return;
                var rr = new Random(y * 31 + k); for (int x = 0; x < W; x++) if (y >= 0) { double q = f * (.6 + .8 * Fbm(x / (double)H * 3 + k * 9, y / (double)H * 9, ns + 125, 3)); Put(x, y, C.Lerp(At(x, y), Haze(x), Math.Min(1, q)), rr); }
            });
        }
        Quay(shore, u);
        MarkSky(shore); Lamps();
        // the bay in front mirrors all of it
        double calm = R(mood, .4, 1.2); var src = (byte[])px.Clone();
        Parallel.For((int)shore, H, y =>
        {
            var r = new Random(ns ^ y * 104729); double t = (y - shore) / (H - shore), near = .15 + t;
            for (int x = 0; x < W; x++)
            {
                double q = x / (double)H + xOff, s = (Fbm(q * 9 / near * .4, t * 9 / near, ns + 80, 4) - .5) + .6 * (Fbm(q * 60 / near * .3, t * 60 / near, ns + 81, 3) - .5), wind = Smooth(.45, .7, Fbm(q * 1.1, t * 5, ns + 82, 3)) * t;
                C m = default; for (int j = 0; j < 3; j++)
                {   // light smears down on ripples
                    double my = 2 * shore - y - t * H * .20 + s * H * .10 * calm * near + (j - 1) * H * .022 * near * (.4 + calm + 2 * wind); int mx = Math.Clamp((int)(x + s * H * .012), 0, W - 1), i = (Math.Clamp((int)my, 0, (int)shore - 1) * W + mx) * 4; m = m + new C(src[i + 2] / 255.0, src[i + 1] / 255.0, src[i] / 255.0) * (1 / 3.0);
                }
                var c = C.Lerp(m, water, Math.Clamp(.20 + .38 * t + s * .35 + .22 * wind, 0, 1)) * (1 + s * .22);
                if (showSun) { double d = (x - sunX) / (H * (.02 + .09 * t)); c = c + glow * (Math.Exp(-d * d) * Smooth(.05, .35, s) * (dark ? .4 * moonLit : .4)); }
                Put(x, y, c * (1 - .35 * Math.Exp(-(y - shore) / (H * .003))), r);
            }
        });
    }

    void Tower(GD.Graphics g, double x, double w, double foot, double h, double t, C c, Random r, double u, int k)
    {
        double cx = x + w / 2 - W / 2.0; int side = cx < 0 ? 1 : -1;   // the side we see is the one toward the middle
        double sw = w * Math.Clamp(.10 + .42 * Math.Abs(cx) / (W * .5), .1, .5), deep = .10 * sw / w; bool sunny = side > 0 == lx > 0; var kind = (Face)r.Next(4); int roof = r.Next(9), steps = h > H * .16 ? r.Next(4) : 0; if (steps == 3) steps = 1;
        double on = dark ? R(r, .12, .55) : 1, tint = r.NextDouble(); var stone = dark ? c : C.Lerp(c, tint < .3 ? C.Lerp(horizon, new(1, .90, .84), .7) : tint < .6 ? mid : c, .20 * (.4 + .6 * t));
        C lite = dark ? C.Lerp(stone, glow, .05 + .09 * moonLit) : C.Lerp(stone, new(1, .98, .94), .30), shade = dark ? stone * .72 : C.Lerp(stone, rockShade, .30) * .94;
        double top_ = foot - h, y1 = foot; int blocks = steps + 1; double bx = x, bw = w;
        for (int b = 0; b < blocks; b++)
        {   // from the ground up, each block narrower
            double y0 = b == blocks - 1 ? top_ : foot - h * (.55 + .27 * b) * R(r, .92, 1.05); if (b > 0) { double nw = w * (1 - .16 * b); bx = x + (w - nw) * .5; bw = nw; }
            double bs = sw * bw / w; Block(g, bx, bw, bs, side, y0, y1, foot, sunny ? shade : lite, sunny ? lite : shade, kind, on, t, u, r, k, deep); y1 = y0;
        }
        // roofs
        using var f1 = new GD.SolidBrush(Col(sunny ? shade : lite)); using var f2 = new GD.SolidBrush(Col(sunny ? lite : shade)); using var dk = new GD.SolidBrush(Col(shade * .85));
        double mx = bx + bw / 2; void Mast(double at, double len, double wide) { using var pen = new GD.Pen(Col(shade), (float)Math.Max(.8, wide)); g.DrawLine(pen, P(at, top_ + 1), P(at, top_ - len)); if (dark && k > 0) lamps.Add((at, top_ - len, 2.0 * u, new C(1, .25, .15), .85)); }
        switch (roof)
        {
            case 0: g.FillRectangle(dk, (float)(bx + bw * .25), (float)(top_ - 9 * u), (float)(bw * .4), (float)(10 * u)); Mast(bx + bw * .4, 34 * u * (.6 + .6 * t), 1.4 * u); break;
            case 1: g.FillRectangle(f1, (float)(bx + bw * .18), (float)(top_ - h * .05), (float)(bw * .64), (float)(h * .05 + 1)); g.FillRectangle(dk, (float)(bx + bw * .34), (float)(top_ - h * .085), (float)(bw * .32), (float)(h * .035 + 1)); break;
            case 2: g.FillPolygon(side > 0 ? f1 : f2, new[] { P(bx, top_ + 1), P(bx + bw, top_ + 1), P(bx + bw, top_ - bw * .42) }); break;
            case 3 when h > H * .12:
            {   // a spire: the corner between the two faces runs up to the point
                double corner = side > 0 ? bx + bw - sw * .8 : bx + sw * .8, py = top_ - bw * .95; g.FillPolygon(side > 0 ? f1 : f2, new[] { P(bx + bw * .06, top_ + 1), P(corner, top_ + 1), P(mx, py) }); g.FillPolygon(side > 0 ? f2 : f1, new[] { P(corner, top_ + 1), P(bx + bw * .94, top_ + 1), P(mx, py) }); using var pen = new GD.Pen(Col(shade), (float)Math.Max(.8, 1.8 * u)); g.DrawLine(pen, P(mx, py + 3 * u), P(mx, py - bw * .7)); if (dark) lamps.Add((mx, py - bw * .7, 2.2 * u, new C(1, .25, .15), .9)); break;
            }
            case 4:
            {
                using var path = new G2.GraphicsPath(); path.AddEllipse((float)(bx + bw * .12), (float)(top_ - bw * .36), (float)(bw * .76), (float)(bw * .74)); var st = g.Save(); g.SetClip(new GD.RectangleF((float)bx, (float)(top_ - bw), (float)bw, (float)(bw + 1))); using var dome = new G2.LinearGradientBrush(P(bx, 0), P(bx + bw, 0), Col(lx > 0 ? shade : lite), Col(lx > 0 ? lite : shade)); g.FillPath(dome, path); g.Restore(st); break;
            }
            case 5: Mast(bx + bw * .7, 44 * u * (.5 + .7 * t), 1.5 * u); Mast(bx + bw * .55, 24 * u * (.5 + .7 * t), 1.1 * u); break;
            case 6 when t > .5:
            {   // water tank on legs
                double q = 11 * u, tx = bx + bw * .35; g.FillRectangle(dk, (float)(tx - q * .7), (float)(top_ - q * 2.1), (float)(q * 1.4), (float)(q * 1.4)); g.FillPolygon(dk, new[] { P(tx - q * .85, top_ - q * 2.05), P(tx + q * .85, top_ - q * 2.05), P(tx, top_ - q * 2.8) }); using var pen = new GD.Pen(Col(shade * .85), (float)(1.2 * u)); g.DrawLine(pen, P(tx - q * .55, top_), P(tx - q * .55, top_ - q)); g.DrawLine(pen, P(tx + q * .55, top_), P(tx + q * .55, top_ - q)); break;
            }
            case 7: for (int i = 0; i < 3; i++) g.FillRectangle(dk, (float)(bx + bw * (.12 + .28 * i)), (float)(top_ - R(r, 4, 9) * u), (float)(bw * .16), (float)(10 * u)); break;
            case 8 when h > H * .2 && t > 0 && t < .9 && r.Next(3) == 0:
            {   // a crane at work
                using var pen = new GD.Pen(Col(dark ? shade * 1.3 : C.Lerp(shade, accent, .4)), (float)Math.Max(.8, 1.7 * u)); double ch = 52 * u, a = r.Next(2) * 2 - 1; g.DrawLines(pen, new[] { P(mx, top_), P(mx, top_ - ch), P(mx + a * 62 * u, top_ - ch) }); g.DrawLine(pen, P(mx, top_ - ch), P(mx - a * 20 * u, top_ - ch)); g.DrawLines(pen, new[] { P(mx - a * 20 * u, top_ - ch), P(mx, top_ - ch - 12 * u), P(mx + a * 62 * u, top_ - ch) }); using var thin = new GD.Pen(pen.Color, (float)Math.Max(.5, .7 * u)); g.DrawLine(thin, P(mx + a * 46 * u, top_ - ch), P(mx + a * 46 * u, top_ - ch * .45)); if (dark) lamps.Add((mx, top_ - ch - 12 * u, 2 * u, new C(1, .25, .15), .9)); break;
            }
        }
    }

    void Block(GD.Graphics g, double x, double w, double sw, int side, double y0, double y1, double foot, C front_, C flank, Face kind, double on, double t, double u, Random r, int k, double deep)
    {
        double fx0 = side > 0 ? x : x + sw, fw = w - sw, edge = side > 0 ? x + fw : x + sw, far = side > 0 ? x + w : x; double Slant(double y) => y + (Yh - y) * deep;   // lines on the side run to the horizon
        double fogTop = foot - H * .34; G2.LinearGradientBrush Fog(C c, double amount) => new(P(0, Math.Min(fogTop, y0) - 2), P(0, foot + 2), Col(c), Col(C.Lerp(c, mist, amount)));
        double fa = dark ? .30 * (1 - t * .6) : .52 * (1 - t * .55); bool glass = kind == Face.Glass; var fc = glass && !dark ? C.Lerp(front_, C.Lerp(top, mid, .5), .38) : front_; var sc = glass && !dark ? C.Lerp(flank, mid, .35) : flank;
        using (var b = Fog(fc, fa)) g.FillRectangle(b, (float)fx0, (float)y0, (float)(fw + .5), (float)(y1 - y0 + 1.5));
        var quad = new[] { P(edge, y0), P(far, Slant(y0)), P(far, Slant(y1) + 1.5), P(edge, y1 + 1.5) }; using (var b = Fog(sc, fa)) g.FillPolygon(b, quad);
        if (glass && !dark)
        {   // the sky, mirrored
            using var sheen = new G2.LinearGradientBrush(P(fx0 - 1, y0), P(fx0 + fw + 1, y0 + fw * 1.2), Col(white, .34 * (.4 + .6 * t)), Col(white, 0)); g.FillRectangle(sheen, (float)fx0, (float)y0, (float)fw, (float)(y1 - y0));
        }
        using (var hi = new GD.Pen(Col(dark ? glow : white, dark ? .10 : .38), (float)Math.Max(.7, 1.2 * u))) { g.DrawLine(hi, P(fx0, y0), P(fx0 + fw, y0)); g.DrawLine(hi, P(edge, y0), P(far, Slant(y0))); }
        double cw = 7.5 * u * (.7 + .5 * t), ch = 10.5 * u * (.7 + .5 * t); int cols = Math.Max(2, (int)((fw - cw * .5) / cw)), rows = Math.Max(1, (int)((y1 - y0 - ch * .6) / ch)), scol = Math.Max(1, (int)(sw / cw * 1.4)); double x0 = fx0 + (fw - cols * cw) / 2, seed = r.Next(1000);
        C dim = dark ? fc * .55 : C.Lerp(fc, C.Lerp(top, rockShade, .45), .55), sdim = dark ? sc * .55 : C.Lerp(sc, C.Lerp(top, rockShade, .45), .50); double a = dark ? .7 : .30 + .45 * t; if (k == 0) a = dark ? .30 : .16;
        using var pane = new GD.SolidBrush(Col(dim, a)); using var spane = new GD.SolidBrush(Col(sdim, a)); double wide = kind switch { Face.Punched => .52, Face.Ribbon => .96, Face.Glass => .86, _ => .60 }, high = kind switch { Face.Punched => .55, Face.Ribbon => .46, Face.Glass => .80, _ => .88 };
        for (int j = 0; j < rows; j++)
        {
            double wy = y0 + ch * (.5 + j), rowLit = Hash(j, (int)seed, 7); if (wy > foot) break; bool lobby = kind != Face.Punched && rowLit > .93;
            for (int i = 0; i < cols + scol; i++)
            {
                bool flankSide = i >= cols; double lit = Hash(i / (kind == Face.Ribbon ? 2 : 1), j, (int)seed), p = lobby ? .9 : on * (.55 + .9 * rowLit); C wc; double al; bool shine = lit < p;
                GD.PointF[] q;
                if (!flankSide) { double wx = x0 + i * cw + cw * (1 - wide) / 2; q = new[] { P(wx, wy), P(wx + cw * wide, wy), P(wx + cw * wide, wy + ch * high), P(wx, wy + ch * high) }; }
                else { double s0 = (i - cols + .5 - wide * .42) / scol, s1 = (i - cols + .5 + wide * .42) / scol, a0 = edge + (far - edge) * s0, a1 = edge + (far - edge) * s1; double Y(double y, double s) => y + (Yh - y) * deep * s; q = new[] { P(a0, Y(wy, s0)), P(a1, Y(wy, s1)), P(a1, Y(wy + ch * high, s1)), P(a0, Y(wy + ch * high, s0)) }; }
                if (dark && shine) { wc = C.Lerp(accent, accent2, Hash(i, j, (int)seed + 5)); if (Hash(i, j, (int)seed + 6) > .9) wc = new(1, .92, .74); al = (k == 0 ? .16 : .30 + .70 * t) * (.35 + .65 * Hash(j, i, (int)seed + 8)) * (flankSide ? .75 : 1); using var wb = new GD.SolidBrush(Col(wc, al)); g.FillPolygon(wb, q); }
                else if (!dark && lit > .90) { using var wb = new GD.SolidBrush(Col(C.Lerp(horizon, white, .6), k == 0 ? .12 : .25 + .5 * t)); g.FillPolygon(wb, q); }   // here and there a pane catches the sky
                else g.FillPolygon(flankSide ? spane : pane, q);
            }
        }
    }

    /// <summary>A suspension bridge running off one side of the picture.</summary>
    void Bridge(double shore, int side, double u, C lit, C shade) => Draw(g =>
    {
        double X(double f) => side > 0 ? W * f : W * (1 - f); double deck = shore - H * .050, th = H * .20; double[] at = { portrait ? .42 : .56, portrait ? .86 : .84 }; double span = at[1] - at[0];
        using var road = new GD.Pen(Col(shade), (float)(6 * u)); using var rail = new GD.Pen(Col(lit), (float)(1.8 * u)); using var cable = new GD.Pen(Col(shade), (float)(2.4 * u)); using var hang = new GD.Pen(Col(shade, .75), (float)Math.Max(.6, 1 * u)); using var a = new GD.SolidBrush(Col(shade)); using var b = new GD.SolidBrush(Col(lit));
        double Sag(double f) { double m = (f - at[0]) / span; if (m is >= 0 and <= 1) return deck - 8 * u - (th - 8 * u) * Math.Pow(2 * m - 1, 2); double o = m < 0 ? -m : m - 1; return deck - th * Math.Pow(Math.Max(0, 1 - o * 1.55), 1.15); }
        g.DrawLine(road, P(X(at[0] - .24), deck), P(X(1.05), deck)); g.DrawLine(rail, P(X(at[0] - .24), deck - 4 * u), P(X(1.05), deck - 4 * u));
        var pts = Enumerable.Range(0, 90).Select(i => at[0] - .60 * span + i / 89.0 * (span * 2.2)).ToArray(); g.DrawLines(cable, pts.Select(f => P(X(f), Sag(f))).ToArray()); foreach (var f in pts.Where((_, i) => i % 1 == 0)) if (Sag(f) < deck - 6 * u) g.DrawLine(hang, P(X(f), Sag(f)), P(X(f), deck));
        for (double f = at[0] - .24; f < 1.05; f += .06) g.FillRectangle(a, (float)(X(f) - 3 * u), (float)deck, (float)(6 * u), (float)(shore - deck + 2));
        foreach (var f in at)
        {
            double x = X(f), w = 17 * u; for (int e = -1; e <= 1; e += 2) { g.FillPolygon(a, new[] { P(x + e * w - 4.5 * u, shore + 2), P(x + e * w + 4.5 * u, shore + 2), P(x + e * w * .8 + 3.4 * u, deck - th - 6 * u), P(x + e * w * .8 - 3.4 * u, deck - th - 6 * u) }); g.FillPolygon(b, new[] { P(x + e * w + (lx > 0 ? 2 : -4.5) * u, shore + 2), P(x + e * w + (lx > 0 ? 4.5 : -2) * u, shore + 2), P(x + e * w * .8 + (lx > 0 ? 3.4 : -1.6) * u, deck - th - 6 * u), P(x + e * w * .8 + (lx > 0 ? 1.6 : -3.4) * u, deck - th - 6 * u) }); }
            foreach (var q in new[] { .02, .36, .68, 1.0 }) g.FillRectangle(a, (float)(x - w), (float)(deck - th * q - 5 * u), (float)(w * 2), (float)(5 * u)); if (dark) lamps.Add((x, deck - th - 10 * u, 2.6 * u, new C(1, .25, .15), .9));
        }
        if (dark) for (int i = 0; i < pts.Length; i += 2) lamps.Add((X(pts[i]), Sag(pts[i]), 1.5 * u, accent2, .7));
        if (dark) for (double f = at[0] - .22; f < 1.02; f += .022) lamps.Add((X(f), deck - 7 * u, 1.3 * u, accent, .55));
    });

    /// <summary>The embankment: a wall, trees and street lamps along the water.</summary>
    void Quay(double shore, double u)
    {
        var r = new Random(ns + monitor * 5 + 61); var wall = dark ? ink * 1.6 : C.Lerp(rockShade, rockLit, .35);
        Draw(g => { using var a = new GD.SolidBrush(Col(wall)); using var b = new GD.SolidBrush(Col(dark ? C.Lerp(wall, glow, .12) : C.Lerp(wall, white, .45))); g.FillRectangle(a, 0, (float)(shore - 7 * u), W, (float)(9 * u)); g.FillRectangle(b, 0, (float)(shore - 8 * u), W, (float)(1.8 * u)); });
        bool bare_ = winter > .72; var sprites = new Sprite[5]; Parallel.For(0, 5, i => sprites[i] = Baked(bare_ && i < 3 ? 3 : i < 4 ? 1 : 0, ns % 9999 + 700 + i)); var leaf = dark ? veg * 1.6 : C.Lerp(veg, new(.20, .46, .34), .38); var bark = dark ? new C(.10, .06, .04) : new C(.44, .38, .37); var l = new List<Plant>();
        for (double x = -20 * u; x < W; x += R(r, 14, 60) * u) { if (Fbm(x / H * 2.2 + xOff, 5, ns + 62, 2) < .42) continue; double j = r.NextDouble(); l.Add(new() { X = x, Y = shore - 7 * u, Z = 5 + j, H = R(r, 24, 42) * u, S = r.Next(5), Flip = j > .5, Shade = leaf * .55, Lit = dark ? C.Lerp(leaf, accent, .16) : C.Lerp(leaf, new(.96, 1, .80), .36), Bark = bark, Snow = snowLit, Cover = bare_ ? .5 : 0 }); }
        if (l.Count > 0) Plants(l, sprites, false);
        if (dark) for (double x = 12 * u; x < W; x += 46 * u) lamps.Add((x, shore - 19 * u, 2.1 * u, accent, .8));
    }
}
