using GD = System.Drawing;

namespace Brightness;

/// <summary>Small 3D models, for the things to spot. A model is a distance function (how far is this point from the surface?);
/// each pixel's line of sight is walked up to the surface, which is then lit by the picture's own sun or moon and sky, with
/// shadows, and sinks into the same haze as the land around it.
/// Model space: x forward, y up, z away from the viewer.</summary>
sealed partial class Painter
{
    readonly struct V3
    {
        public readonly double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        public static V3 operator *(V3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
        public double Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;
        public double Len => Math.Sqrt(X * X + Y * Y + Z * Z);
        public V3 Unit { get { double l = Len; return l > 1e-12 ? this * (1 / l) : new(0, 1, 0); } }
        public V3 Cross(V3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
        /// <summary>Turned around the upright axis.</summary>
        public V3 Yaw(double a) { double c = Math.Cos(a), s = Math.Sin(a); return new(X * c - Z * s, Y, X * s + Z * c); }
        /// <summary>Turned in the x-y plane.</summary>
        public V3 Roll(double a) { double c = Math.Cos(a), s = Math.Sin(a); return new(X * c - Y * s, X * s + Y * c, Z); }
        /// <summary>Both sides at once: the model's left is its right in the mirror.</summary>
        public V3 Twin => new(X, Y, Math.Abs(Z));
    }

    /// <summary>Distance to the nearest part, and what it's made of.</summary>
    struct Hit
    {
        public double D; public int M;
        public Hit(double d, int m) { D = d; M = m; }
        public void Add(double d, int m) { if (d < D) { D = d; M = m; } }
    }

    /// <summary>Gloss 0..1; Glow: shines by itself; Thin: cloth and paper, the sun comes through.</summary>
    struct Skin
    {
        public C Col; public double Gloss, Glow, Thin;
        public Skin(C col, double gloss = 0, double glow = 0, double thin = 0) { Col = col; Gloss = gloss; Glow = glow; Thin = thin; }
    }

    // ---- shapes ----

    static double Mix(double a, double b, double t) => a + (b - a) * t;
    /// <summary>The nearer of two, melting into each other over k.</summary>
    static double Melt(double a, double b, double k) { double h = Math.Max(k - Math.Abs(a - b), 0) / k; return Math.Min(a, b) - h * h * k * .25; }
    /// <summary>A rod from a to b, thickness going from r1 to r2.</summary>
    static double Rod(V3 p, V3 a, V3 b, double r1, double r2)
    {
        V3 pa = p - a, ba = b - a; double h = Math.Clamp(pa.Dot(ba) / ba.Dot(ba), 0, 1);
        double x = pa.X - ba.X * h, y = pa.Y - ba.Y * h, z = pa.Z - ba.Z * h; return Math.Sqrt(x * x + y * y + z * z) - (r1 + (r2 - r1) * h);
    }
    static double Egg(V3 p, V3 c, V3 r)
    {
        double x = p.X - c.X, y = p.Y - c.Y, z = p.Z - c.Z, a = x / r.X, b = y / r.Y, d = z / r.Z, k0 = Math.Sqrt(a * a + b * b + d * d); if (k0 < 1e-9) return -Math.Min(r.X, Math.Min(r.Y, r.Z));
        a /= r.X; b /= r.Y; d /= r.Z; return k0 * (k0 - 1) / Math.Sqrt(a * a + b * b + d * d);
    }
    static double Box(V3 p, V3 c, V3 h, double round = 0)
    {
        double x = Math.Abs(p.X - c.X) - h.X + round, y = Math.Abs(p.Y - c.Y) - h.Y + round, z = Math.Abs(p.Z - c.Z) - h.Z + round, ax = Math.Max(x, 0), ay = Math.Max(y, 0), az = Math.Max(z, 0);
        return Math.Sqrt(ax * ax + ay * ay + az * az) + Math.Min(Math.Max(x, Math.Max(y, z)), 0) - round;
    }
    /// <summary>An upright cylinder or cone between two heights.</summary>
    static double Drum(V3 p, double x, double z, double y0, double y1, double r0, double r1)
    {
        double q = Math.Sqrt((p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z)), t = Math.Clamp((p.Y - y0) / (y1 - y0), 0, 1), s = (r1 - r0) / (y1 - y0), a = (q - Mix(r0, r1, t)) / Math.Sqrt(1 + s * s), b = Math.Max(y0 - p.Y, p.Y - y1);
        double u = Math.Max(a, 0), v = Math.Max(b, 0); return Math.Sqrt(u * u + v * v) + Math.Min(Math.Max(a, b), 0);
    }
    /// <summary>A thin three-cornered sheet: sails, wings, fins.</summary>
    static double Sheet(V3 p, V3 a, V3 b, V3 c, double thick)
    {
        V3 ba = b - a, pa = p - a, cb = c - b, pb = p - b, ac = a - c, pc = p - c, n = ba.Cross(ac);
        double d;
        if (Math.Sign(ba.Cross(n).Dot(pa)) + Math.Sign(cb.Cross(n).Dot(pb)) + Math.Sign(ac.Cross(n).Dot(pc)) < 2)
        {
            static double Edge(V3 e, V3 q) { var r = e * Math.Clamp(e.Dot(q) / e.Dot(e), 0, 1) - q; return r.Dot(r); }
            d = Math.Min(Math.Min(Edge(ba, pa), Edge(cb, pb)), Edge(ac, pc));
        }
        else { double q = n.Dot(pa); d = q * q / n.Dot(n); }
        return Math.Sqrt(d) - thick;
    }

    static double Hash3(int x, int y, int z, int s) => Hash(x + z * 7919, y - z * 104729, s);
    static double Value3(V3 p, int s)
    {
        int xi = (int)Math.Floor(p.X), yi = (int)Math.Floor(p.Y), zi = (int)Math.Floor(p.Z); double x = p.X - xi, y = p.Y - yi, z = p.Z - zi; x *= x * (3 - 2 * x); y *= y * (3 - 2 * y); z *= z * (3 - 2 * z);
        double L(int k) => Mix(Mix(Hash3(xi, yi, zi + k, s), Hash3(xi + 1, yi, zi + k, s), x), Mix(Hash3(xi, yi + 1, zi + k, s), Hash3(xi + 1, yi + 1, zi + k, s), x), y);
        return Mix(L(0), L(1), z);
    }
    static double Fbm3(V3 p, int s, int oct)
    {
        double sum = 0, a = .5, n = 0; for (int i = 0; i < oct; i++) { sum += a * Value3(p, s + i * 31); n += a; a *= .5; p = new V3(p.Y * 1.6 + p.Z * 1.2, p.Z * 1.6 - p.X * 1.2, p.X * 1.6 + p.Y * 1.2 + 3.7); }
        return sum / n;
    }

    /// <summary>What the light in this picture is like, for models and trees.</summary>
    C SunCol => dark ? glow * (.16 + .42 * moonLit) : C.Lerp(new(1, .98, .93), glow, .4) * .92;
    C SkyCol => dark ? C.Lerp(mid, horizon, .5) * .95 : C.Lerp(mid, new(1, 1, 1), .35) * .76;

    /// <summary>Renders a model with its origin at (x, y), one unit being s pixels, and gives back where any point of it is in the
    /// picture. lo and hi: the box it fits in (water models end at y = 0). haze 0..1, and more of it toward the foot.
    /// ground: it stands on y = 0 and throws a shadow there. solid: triangles, instead of a map and a skin.</summary>
    Func<V3, GD.PointF> Sculpt(double x, double y, double s, V3 lo, V3 hi, Func<V3, Hit> map, Func<V3, V3, int, Skin> skin,
        double yaw = 0, double pitch = 0, int dir = 1, double roll = 0, double haze = 0, double hazeFoot = 0, Func<int, bool>? hidden = null, bool ground = false, (V3 At, C Col, double Reach)[]? lights = null, Solid? solid = null)
    {
        // the picture's right, up and away as directions in the model
        V3 In(V3 v) { v = new V3(v.X * dir, v.Y, v.Z).Roll(-roll); double c = Math.Cos(pitch), n = Math.Sin(pitch); v = new(v.X, v.Y * c - v.Z * n, v.Y * n + v.Z * c); return v.Yaw(-yaw); }
        V3 ex = In(new(1, 0, 0)), ey = In(new(0, 1, 0)), ez = In(new(0, 0, 1)), L = In(new V3(lx, ly, lz)).Unit;
        GD.PointF To(V3 p) => P(x + p.Dot(ex) * s, y - p.Dot(ey) * s);
        double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9; double reach = !ground ? 0 : solid != null ? 5 : 1.6;
        for (int i = 0; i < 8; i++)
        {
            var q = To(new((i & 1) == 0 ? lo.X - reach : hi.X + reach, (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z - reach : hi.Z + reach));
            x0 = Math.Min(x0, q.X); x1 = Math.Max(x1, q.X); y0 = Math.Min(y0, q.Y); y1 = Math.Max(y1, q.Y);
        }
        int bx = Math.Max(0, (int)x0 - 2), by = Math.Max(0, (int)y0 - 2), bw = Math.Min(W - 1, (int)x1 + 2) - bx + 1, bh = Math.Min(H - 1, (int)y1 + 2) - by + 1;
        if (bw <= 0 || bh <= 0) return To;
        double eps = Math.Max(.0004, .3 / s), ne = Math.Max(.0012, .55 / s);
        C sun = solid != null && dark ? SunCol * 1.5 : SunCol, air = solid != null && dark ? C.Lerp(SkyCol, glow, .12) * 1.5 : SkyCol, bounce = dark ? horizon * .10 : C.Lerp(horizon, mist, .5) * .16;

        bool Inside(V3 o, V3 d, out double a, out double b)
        {
            a = -1e9; b = 1e9;
            for (int i = 0; i < 3; i++)
            {
                double oo = i == 0 ? o.X : i == 1 ? o.Y : o.Z, dd = i == 0 ? d.X : i == 1 ? d.Y : d.Z, l = i == 0 ? lo.X : i == 1 ? lo.Y : lo.Z, h = i == 0 ? hi.X : i == 1 ? hi.Y : hi.Z;
                if (Math.Abs(dd) < 1e-9) { if (oo < l || oo > h) return false; continue; }
                double t0 = (l - oo) / dd, t1 = (h - oo) / dd; if (t0 > t1) (t0, t1) = (t1, t0); a = Math.Max(a, t0); b = Math.Min(b, t1);
            }
            return a < b;
        }
        double Shadow(V3 p, double soft)
        {
            if (!Inside(p, L, out _, out double end)) return 1; if (solid != null) return solid.Lit(p, L, end + .1, .07);
            double sh = 1, t = eps * 6 + .012; for (int i = 0; i < 30 && t < end; i++) { double d = map(p + L * t).D; sh = Math.Min(sh, .5 + .5 * soft * d / t); if (sh <= 0.02) return 0; t += Math.Clamp(d * .8, .012, .25); }
            return Smooth(0, 1, Math.Clamp(sh, 0, 1));
        }
        // what light does to a point of the surface
        C Lit(double sx, V3 p, V3 n, Skin k)
        {
            double nl = n.Dot(L), sh = nl > -.2 || k.Thin > 0 ? Shadow(p + n * (eps * 3 + .004), 9) : 0, ao = 1, q = .5;
            if (solid != null) ao = solid.Open(p + n * .004, n, .7); else for (int j = 1; j <= 4; j++) { double r = .035 * j * j * .6; ao -= q * Math.Max(0, r - map(p + n * r).D) / r * .55; q *= .62; }
            ao = Math.Clamp(ao, 0, 1);
            double up = n.Dot(ey) * .5 + .5, dif = Math.Max(0, nl) * sh, back = k.Thin * Math.Max(0, .45 - nl * .65);
            var li = sun * (dif * .92 + back) + air * ((.25 + .75 * up) * ao) + bounce * ((1 - up) * ao);
            if (lights != null) foreach (var (at, col, rr) in lights) { var d = at - p; double l = d.Len; double sees = solid == null ? 1 : solid.Lit(p + n * .01, d * (1 / l), l, .12); li = li + col * (Math.Max(0, n.Dot(d) / l * .8 + .2) * ao * sees / (1 + l * l / (rr * rr))); }
            C c = new(k.Col.R * li.R, k.Col.G * li.G, k.Col.B * li.B);
            var half = (L - ez).Unit; double fres = Math.Pow(1 - Math.Max(0, -n.Dot(ez)), 3);
            c = c + sun * (k.Gloss * sh * Math.Pow(Math.Max(0, n.Dot(half)), 8 + 90 * k.Gloss) * .9) + (dark ? horizon : C.Lerp(mid, horizon, .5)) * (fres * ao * (dark ? .30 : .16 + .4 * k.Gloss));
            if (k.Glow > 0) c = C.Lerp(c, k.Col, Math.Min(1, k.Glow));
            double f = haze + hazeFoot * Math.Pow(1 - Math.Clamp((p.Y - lo.Y) / (hi.Y - lo.Y), 0, 1), 1.5);
            if (f > 0) c = C.Lerp(c, Haze(sx), Math.Min(1, f));
            return c;
        }
        // the color seen at a point of the picture, or nothing
        bool Look(double sx, double sy, out C c, out int m, out double depth)
        {
            c = default; m = -1; depth = 0; V3 o = ex * ((sx - x) / s) + ey * ((y - sy) / s);
            if (!Inside(o, ez, out double t, out double end)) return false;
            if (solid != null)
            {
                if (!solid.Meet(o, ez, t - .001, end + .001, out t, out int tri)) return false;
                m = tri; depth = t; var p = o + ez * t; var n = solid.Normal(tri); if (n.Dot(ez) > 0) n = n * -1; c = Lit(sx, p, n, solid.Skin(tri)); return true;
            }
            for (int i = 0; i < 110 && t < end; i++)
            {
                var p = o + ez * t; var h = map(p);
                if (h.D < eps)
                {
                    m = h.M; depth = t;
                    V3 k1 = new(1, -1, -1), k2 = new(-1, -1, 1), k3 = new(-1, 1, -1), k4 = new(1, 1, 1);
                    var n = (k1 * map(p + k1 * ne).D + k2 * map(p + k2 * ne).D + k3 * map(p + k3 * ne).D + k4 * map(p + k4 * ne).D).Unit;
                    if (n.Dot(ez) > 0) n = (n - ez * (n.Dot(ez) * 1.02)).Unit;
                    c = Lit(sx, p, n, skin(p, n, m));
                    return true;
                }
                t += h.D * .85;
            }
            return false;
        }

        var cols = new C[bw * bh]; var mats = new int[bw * bh]; var deep = new float[bw * bh];
        Parallel.For(0, bh, j => { for (int i = 0; i < bw; i++) { int k = j * bw + i; if (Look(bx + i + .5, by + j + .5, out cols[k], out int m, out double d)) { mats[k] = m + 1; deep[k] = (float)d; } } });
        Parallel.For(0, bh, j =>
        {
            for (int i = 0; i < bw; i++)
            {
                int k = j * bw + i, at = (by + j) * W + bx + i; if (hidden != null && hidden(at)) continue;
                double a = mats[k] > 0 ? 1 : 0; var c = cols[k]; bool edge = false;
                for (int q = 0; q < 8 && !edge; q++)
                {
                    int ii = i + (q < 3 ? q - 1 : q < 5 ? (q - 3) * 2 - 1 : q - 6), jj = j + (q < 3 ? -1 : q < 5 ? 0 : 1); if (ii < 0 || jj < 0 || ii >= bw || jj >= bh) continue;
                    int o = jj * bw + ii; edge = mats[o] != mats[k] || mats[k] > 0 && (Math.Abs(deep[o] - deep[k]) > 6 / s || Math.Abs(cols[o].R - c.R) + Math.Abs(cols[o].G - c.G) + Math.Abs(cols[o].B - c.B) > .14);
                }
                if (edge)
                {   // look again, more closely
                    C sum = default; int n = 0; const int S = 4;
                    for (int q = 0; q < S * S; q++) if (Look(bx + i + (q % S + .5) / S, by + j + (q / S + .5) / S, out var c1, out _, out _)) { sum = sum + c1; n++; }
                    a = n / (double)(S * S); if (n > 0) c = sum * (1.0 / n);
                }
                if (ground && a < 1 && !sky[at] && Math.Abs(ez.Y) > .02)
                {   // its shadow on the ground
                    V3 o = ex * ((bx + i + .5 - x) / s) + ey * ((y - by - j - .5) / s), p = o + ez * (-o.Y / ez.Y);
                    double off = Math.Max(Math.Max(lo.X - p.X, p.X - hi.X), Math.Max(lo.Z - p.Z, p.Z - hi.Z)), fade = Smooth(reach, reach * .5, off);
                    if (fade > 0)
                    {
                        double sh = Shadow(p + new V3(0, .01, 0), 7), near = off >= .3 ? 1 : solid != null ? solid.Open(p + new V3(0, .01, 0), new(0, 1, 0), .8) : Smooth(0, .22, map(p).D), dim = 1 - fade * (1 - (.35 + .65 * near) * (dark ? .55 + .45 * sh : .50 + .50 * sh));
                        var g = At(bx + i, by + j); var tint = dark ? g * dim : new C(g.R * dim, g.G * (dim * .96 + .04), g.B * (dim * .88 + .12));
                        if (solid != null && lights != null) foreach (var (l_, col, rr) in lights) { var d = l_ - p; double l = d.Len; if (l < rr * 5) tint = tint + Mul(col, C.Lerp(g, SkyCol, .3) * 1.6 + new C(.05, .05, .05)) * (fade * near * (.25 + .75 * solid.Lit(p + new V3(0, .02, 0), d * (1 / l), l, .12)) * Math.Clamp(d.Y / l + .35, 0, 1) / (1 + l * l / (rr * rr))); }
                        Set(at, tint);
                    }
                }
                if (a > 0) Set(at, C.Lerp(At(bx + i, by + j), c, a));
            }
        });
        return To;
    }
    void Set(int k, C c) { int i = k * 4; double q = (((k % W) * 73 + k / W * 151) % 17 / 17.0 - .5) / 255; px[i] = To8(c.B + q); px[i + 1] = To8(c.G + q); px[i + 2] = To8(c.R + q); }
}
