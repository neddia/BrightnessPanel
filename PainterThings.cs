namespace Brightness;

/// <summary>Strange objects for the stories: one unit tall or so, standing on y = 0, their fronts toward the viewer.
/// Each is a model plus how it's lit; PainterStories decides how many there are, how big, and where.</summary>
sealed partial class Painter
{
    sealed record Thing(V3 Lo, V3 Hi, Func<V3, Hit> Map, Func<V3, V3, int, Skin> Skin) { public (V3 At, double Size)[] Lamps = Array.Empty<(V3, double)>(); }

    C Stone => Pick(C.Lerp(C.Lerp(rockLit, new(.80, .74, .68), .5), rockShade, .25), new(.50, .36, .25));
    C Shine => Pick(C.Lerp(accent, white, .25), new(1, .66, .28));   // what glows at night
    /// <summary>Weathered stone.</summary>
    C Worn(C c, V3 p, V3 n, int s) => C.Lerp(c * (.68 + .62 * Fbm3(new(p.X * 6, p.Y * 15, p.Z * 6), s, 4)), Pick(C.Lerp(veg, rockLit, .3), new(.24, .18, .10)), style is "Dunes" or "Far world" or "Canyon" ? 0 : .65 * Smooth(.35, .8, n.Y * .6 + Fbm3(p * 8, s + 5, 3) * .6 - .05 + .25 * Smooth(.3, 0, p.Y)));

    Thing Make(string id, int seed)
    {
        double q0 = Hash(seed, 1, 77), q1 = Hash(seed, 2, 77); var stone = Stone; var shine = Shine; double lit = dark ? .92 : .25;
        C[] gay = { accent, Pick(new(.98, .76, .36), new(.86, .56, .22)), Pick(new(.36, .70, .74), new(.50, .34, .18)), Pick(new(.62, .54, .86), new(.62, .30, .16)), Pick(new(.95, .52, .58), new(.74, .36, .20)) }; var tint = gay[seed % 5]; var pale = Pick(white, new(.84, .70, .50));
        switch (id)
        {
            case "obelisk":
                return new(new(-.17, 0, -.17), new(.17, 1.02, .17), p =>
                {
                    double t = p.Y / .86, w = p.Y < .86 ? Mix(.115, .070, t) : .070 * (1 - (p.Y - .86) / .15), a = Math.Max(Math.Abs(p.X), Math.Abs(p.Z)) - w; var h = new Hit(Math.Max(a, p.Y - 1.01) * .8 + (Fbm3(p * 18, 41, 2) - .5) * .004, p.Y > .86 ? 1 : 0); h.Add(Box(p, new(0, .02, 0), new(.155, .025, .155), .006), 2); return h;
                }, (p, n, m) =>
                {
                    if (m == 1) return new(Pick(new(.98, .82, .42), new(1, .76, .36)), 1, dark ? .55 : 0); var c = Worn(stone, p, n, 42); if (m == 2 || p.Y < .08) return new(c, .1);
                    double u = (Math.Abs(n.X) > Math.Abs(n.Z) ? p.Z : p.X) / Mix(.115, .070, p.Y / .86), gy = p.Y * 24, gx = (u + 1) * 1.5; int iy = (int)Math.Floor(gy), ix = (int)Math.Floor(gx), k = (int)(Hash(ix + seed, iy, 43) * 6); double a = gx - ix - .5, b = gy - iy - .5; if (Math.Abs(u) > .80) return new(c, .1);
                    double g = k switch { 0 => Math.Abs(Math.Sqrt(a * a + b * b) - .24) - .06, 1 => Math.Min(Math.Max(Math.Abs(a) - .06, Math.Abs(b) - .32), Math.Max(Math.Abs(b - .12) - .06, Math.Abs(a) - .28)), 2 => Math.Max(Math.Abs(Math.Abs(b) - .16) - .055, Math.Abs(a) - .30), 3 => Math.Max(Math.Abs(b - Math.Abs(a) * .9 + .12) - .07, Math.Abs(a) - .3), 4 => Math.Abs(b - .16 * Math.Sin(a * 14)) - .07 + Math.Max(0, Math.Abs(a) - .34), _ => .5 };   // signs nobody can read
                    return g < 0 ? new(dark ? shine : C.Lerp(c * .42, shine, .25), 0, dark ? .95 : 0) : new(c, .1);
                }) { Lamps = new[] { (new V3(0, .96, 0), .05) } };
            case "monolith":
                return new(new(-.23, 0, -.07), new(.23, 1.01, .07), p => new Hit(Box(p, new(0, .5, 0), new(.222, .5, .055), .003), 0), (p, n, m) =>
                {   // black, and mirrors the sky a little
                    double edge = Smooth(.010, .003, Math.Min(.222 - Math.Abs(p.X), Math.Min(1 - p.Y, 1))); var c = C.Lerp(Pick(new(.05, .07, .13), new(.025, .018, .012)), Pick(mid, horizon), .10 + .22 * p.Y); return new(C.Lerp(c, shine, edge * (dark ? 1 : .35)), 1, edge > .5 && dark ? .95 : .35);
                });
            case "ring":
                return new(new(-.55, 0, -.15), new(.55, 1.08, .15), p =>
                {
                    double r = Math.Sqrt(p.X * p.X + (p.Y - .53) * (p.Y - .53)), an = Math.Atan2(p.Y - .53, p.X), a = r - .44, seg = Wave(an * 9 / Math.PI + .5); var h = new Hit((Math.Max(Math.Abs(a) - .070, Math.Abs(p.Z) - .062) + .012 * Smooth(.88, 1, seg)) * .85, 0);
                    h.Add(Math.Max(Math.Max(Math.Abs(a - .035) - .055, Math.Abs(p.Z) - .085), .028 - Math.Abs(Math.Sin(an * 4.5)) * .05 + (.0)) * .7 + .008, 1); h.Add(Math.Max(r - .38, Math.Abs(p.Z) - .004), 2); h.Add(Box(p, new(0, .03, 0), new(.30, .05, .12), .01), 0); return h;
                }, (p, n, m) =>
                {
                    double r = Math.Sqrt(p.X * p.X + (p.Y - .53) * (p.Y - .53)), an = Math.Atan2(p.Y - .53, p.X); if (m == 1) return new(stone * .7, .4); if (m == 0) return new(Worn(stone, p, n, 44), .1);
                    double f = Fbm3(new(Math.Cos(an + r * 6) * r * 9, Math.Sin(an + r * 6) * r * 9, 3), 45, 4); var c = C.Lerp(Pick(C.Lerp(top, new(.35, .30, .72), .5), new(.34, .10, .03)), Pick(white, new(1, .84, .50)), Smooth(.42, .70, f) * .7 + .5 * Smooth(.30, .38, r)); return new(c, .4, .92);   // somewhere else
                }) { Lamps = new[] { (new V3(0, .53, 0), .32) } };
            case "stairs":
                return new(new(-.30, 0, -.30), new(.30, 1.05, .30), p =>
                {
                    const int S = 24; var h = new Hit(Drum(p, 0, 0, 0, 1.03, .028, .028), 0); int i0 = (int)Math.Floor(p.Y * S); for (int i = Math.Max(0, i0 - 1); i <= Math.Min(S - 1, i0 + 2); i++) { var o = p.Yaw(-i * .46); h.Add(Box(o, new(.15, (i + .5) / S, 0), new(.135, .010, .055 * (.5 + o.X * 2.2)), .004) * .8, 1); h.Add(Rod(o, new(.27, (i + .5) / S, 0), new(.27, (i + .5) / S + .075, 0), .004, .004), 2); }
                    double r = Math.Sqrt(p.X * p.X + p.Z * p.Z); h.D = Math.Min(h.D, Math.Max(.055, r - .28)); return h;   // steps not looked at are at least this far
                }, (p, n, m) => m == 1 ? new(C.Lerp(pale, stone, .3) * (.9 + .15 * Hash((int)(p.Y * 24), 3, seed)), .3) : new(m == 2 ? Pick(ink, new(.30, .20, .12)) : stone, .3)) { Lamps = new[] { (new V3(0, 1.05, 0), .03) } };
            case "door":
                return new(new(-.36, 0, -.42), new(.36, 1.04, .12), p =>
                {
                    var h = new Hit(Math.Max(Box(p, new(0, .52, 0), new(.27, .50, .055), .008), -Box(p, new(0, .47, 0), new(.205, .455, .2))), 0); h.Add(Box(p, new(0, 1.0, 0), new(.31, .025, .075), .008), 0); h.Add(Box(p, new(0, .012, -.05), new(.34, .014, .16), .004), 3);
                    var o = (p - new V3(-.20, 0, -.03)).Yaw(1.05); h.Add(Box(o, new(.195, .47, 0), new(.195, .445, .014), .004), 1); h.Add(Egg(o, new(.345, .46, -.025), new(.016, .016, .016)), 2); h.Add(Math.Max(Math.Abs(p.Z - .01) - .003, Box(p, new(0, .47, .01), new(.205, .455, .01))), 4); return h;
                }, (p, n, m) =>
                {
                    if (m == 4) { double y = p.Y; return new(dark ? C.Lerp(new(1, .90, .62), new(1, .58, .22), y * .9 + .25 * (Fbm3(p * 6, 46, 3) - .5)) : C.Lerp(new(1, .96, .84), C.Lerp(tint, white, .55), y), 0, .95); }
                    if (m == 2) return new(new(.95, .76, .36), 1); if (m == 3) return new(Worn(stone, p, n, 47)); if (m == 0) return new(C.Lerp(pale, tint, .15), .3);
                    var o = (p - new V3(-.20, 0, -.03)).Yaw(1.05); bool pan = Math.Abs(Math.Abs(o.X - .195) - .09) < .062 && (Math.Abs(o.Y - .25) < .15 || Math.Abs(o.Y - .68) < .19), rim = Math.Abs(Math.Abs(o.X - .195) - .09) < .074 && (Math.Abs(o.Y - .25) < .162 || Math.Abs(o.Y - .68) < .202); return new(tint * (pan ? .92 : rim ? .60 : 1), .4);
                }) { Lamps = new[] { (new V3(0, .47, -.02), .24) } };
            case "hand":
                return new(new(-.36, 0, -.25), new(.30, 1.02, .20), p =>
                {
                    double b = Melt(Rod(p, new(0, -.1, .02), new(0, .32, 0), .125, .105), Box(p, new(0, .46, 0), new(.165, .155, .066), .06), .10); double[] xs = { -.125, -.042, .042, .122 }, ls = { .29, .35, .32, .24 };
                    for (int i = 0; i < 4; i++) { V3 a = new(xs[i], .57, 0), m = new(xs[i] * 1.25, .57 + ls[i] * .52, -.03 - .02 * i), e = new(xs[i] * 1.3, .57 + ls[i] * .98, -.12 - .03 * i * q0); b = Melt(b, Math.Min(Rod(p, a, m, .046, .042), Rod(p, m, e, .043, .032)), .022); }
                    b = Melt(b, Math.Min(Rod(p, new(-.12, .38, -.01), new(-.25, .52, -.06), .056, .046), Rod(p, new(-.25, .52, -.06), new(-.29, .66, -.10), .046, .034)), .04); return new((b + (Fbm3(p * 11, 48, 3) - .5) * .018) * .8, 0);
                }, (p, n, m) => { double cr = Smooth(.03, 0, Math.Abs(Fbm3(p * 5, 49, 4) - .5)); return new(Worn(stone, p, n, 50) * (1 - .45 * cr), .05); });
            case "head":
                return new(new(-.30, 0, -.36), new(.30, 1.04, .28), p =>
                {
                    double w = .20 + .035 * Smooth(.9, .3, p.Y), b = Box(p, new(0, .48, .02), new(w, .54, .19), .10); b = Melt(b, Box(p, new(0, .735, -.17), new(.185, .035, .065), .025), .05); b = Melt(b, Rod(p, new(0, .72, -.19), new(0, .50, -.265), .034, .056), .03); b = Melt(b, Egg(p, new(0, .20, -.14), new(.15, .10, .10)), .08);
                    var t = new V3(Math.Abs(p.X), p.Y, p.Z); b = Math.Max(b, -Egg(t, new(.095, .655, -.215), new(.062, .040, .065))); b = Melt(b, Math.Min(Box(p, new(0, .385, -.19), new(.105, .016, .05), .014), Box(p, new(0, .335, -.185), new(.095, .016, .05), .014)), .015); b = Melt(b, Rod(t, new(.215, .74, .02), new(.225, .42, .0), .028, .040), .03);
                    return new((b + (Fbm3(p * 9, 51, 4) - .5) * .030) * .8, 0);
                }, (p, n, m) => { bool eye = Math.Abs(Math.Abs(p.X) - .095) < .045 && Math.Abs(p.Y - .652) < .026 && p.Z > -.19 && p.Z < -.05; return eye && dark ? new(shine, 0, .9) : new(Worn(stone * .95, p, n, 52), .05); }) { Lamps = new[] { (new V3(-.095, .652, -.18), .035), (new V3(.095, .652, -.18), .035) } };
            case "orb":
                return new(new(-.51, 0, -.51), new(.51, 1.01, .51), p => new Hit(Egg(p, new(0, .5, 0), new(.5, .5, .5)), 0), (p, n, m) =>
                {   // a mirror: what's behind the viewer is much like what's ahead
                    double nz = Math.Max(0, -n.Z), ry = 2 * nz * n.Y, rx = 2 * nz * n.X; var g = C.Lerp(Pick(C.Lerp(rockLit, sandLit, .4), rockLit * .7), Pick(rockShade, rockShade), Smooth(0, -.8, ry) * .6 + .5 * (Fbm3(new(rx * 5, ry * 16, 1), 53, 4) - .3)); double hill = .10 * (Fbm3(new(rx * 4, 1, 2), 54, 4) - .3);
                    var sk = C.Lerp(horizon, top, Math.Pow(Smooth(-.05, 1, ry), .7)); sk = C.Lerp(sk, cloud, .55 * Smooth(.50, .68, Fbm3(new(rx * 3, ry * 8, 5), 55, 4))); var c = C.Lerp(g, sk, Smooth(hill - .012, hill + .012, ry)); return new(c * (.80 + .20 * nz), 1, .78);
                });
            case "cube":
            {
                var bits = Enumerable.Range(0, 27).Select(i => { V3 c = new(i % 3 - 1, i / 3 % 3 - 1, i / 9 - 1); double k = 1.05 + .50 * Math.Max(0, c.Y + c.X * .6 + .3) * (.6 + .8 * Hash(i, seed, 56)); return (At: c * (.205 * k) + new V3(0, .46 + .05 * Math.Max(0, c.Y), 0), Turn: (Hash(i, seed, 57) - .5) * (k - 1.05) * 1.6, Core: c.Len < .1); }).ToArray();
                return new(new(-.55, 0, -.55), new(.55, 1.1, .55), p => { var h = new Hit(9, 0); for (int i = 0; i < 27; i++) { var o = p - bits[i].At; double far = o.Len - .18; if (far > h.D) continue; if (bits[i].Core) h.Add(Egg(o, default, new(.12, .12, .12)), 1); else h.Add(Box(o.Yaw(bits[i].Turn).Roll(bits[i].Turn * .7), default, new(.099, .099, .099), .008), 0); } return h; },
                    (p, n, m) => m == 1 ? new(Pick(tint, shine), 1, .95) : new(C.Lerp(Pick(C.Lerp(mid, white, .72), new(.42, .30, .20)), Pick(tint, shine), .55 * Smooth(.42, .15, (p - new V3(0, .46, 0)).Len)), .8, dark ? .30 * Smooth(.40, .15, (p - new V3(0, .46, 0)).Len) : 0)) { Lamps = new[] { (new V3(0, .46, 0), .16) } };
            }
            case "chair":
                return new(new(-.28, 0, -.28), new(.28, 1.02, .28), p =>
                {
                    var t = new V3(Math.Abs(p.X), p.Y, p.Z); var h = new Hit(Box(p, new(0, .46, -.01), new(.215, .022, .21), .012), 0); h.Add(Math.Min(Rod(t, new(.18, 0, -.19), new(.175, .45, -.17), .019, .024), Rod(t, new(.18, 0, .22), new(.175, .46, .17), .019, .024)), 0); h.Add(Rod(t, new(.175, .46, .17), new(.170, .99, .235), .022, .018), 0);
                    h.Add(Math.Min(Box(p, new(0, .93, .228), new(.175, .048, .012), .01), Box(p, new(0, .62, .192), new(.175, .020, .010), .008)), 0); h.Add(Rod(new(Math.Abs(t.X - .058), p.Y, p.Z), new(.028, .62, .192), new(.028, .92, .226), .010, .010), 0); h.Add(Math.Min(Rod(t, new(.18, .18, -.185), new(.18, .18, .2), .012, .012), Rod(p, new(-.18, .24, -.18), new(.18, .24, -.18), .012, .012)), 0); return h;
                }, (p, n, m) => new(C.Lerp(Wood, tint, q0 < .5 ? .75 : 0) * (.80 + .4 * Fbm3(new(p.X * 30, p.Y * 5, p.Z * 30), 58, 3)), .35));
            case "umbrella":
                return new(new(-.46, 0, -.46), new(.46, 1.02, .46), p =>
                {
                    double an = Math.Atan2(p.Z, p.X) * 4 / Math.PI, w = Wave(an), r = Math.Sqrt(p.X * p.X + p.Z * p.Z); V3 c = new(0, .52, 0); double l = Math.Sqrt(r * r + (p.Y - .52) * (p.Y - .52) * 1.25) - .45 + .02 * (1 - w) * r, low = .60 + .055 * (1 - w) * Smooth(.2, .42, r) - p.Y; var h = new Hit(Math.Max(Math.Abs(l) - .006, low) * .7, 0);
                    h.Add(Rod(p, new(0, .10, 0), new(0, 1.0, 0), .011, .008), 1); double hx = p.X - .055, hy = p.Y - .10, hr = Math.Sqrt(hx * hx + hy * hy) - .055; h.Add(p.Y < .11 ? Math.Sqrt(hr * hr + p.Z * p.Z) - .015 : 9, 2); if (p.Y >= .11) h.D = Math.Min(h.D, Math.Max(.01, p.Y - .10)); return h;
                }, (p, n, m) => m == 0 ? new(((int)Math.Floor((Math.Atan2(p.Z, p.X) / Math.PI + 1) * 4) % 2 == 0 ? tint : C.Lerp(pale, tint, q1 < .5 ? .05 : .7)), .15, dark ? .14 : 0, .9) : new(m == 2 ? Wood : Pick(ink, new(.3, .2, .13)), .5));
            case "watch":
                return new(new(-.44, 0, -.12), new(.44, 1.10, .12), p =>
                {
                    double x = p.X, y = p.Y - .43, r = Math.Sqrt(x * x + y * y); var h = new Hit(Math.Max(r - .40, Math.Abs(p.Z) - .055), 0); h.Add(Math.Sqrt((r - .40) * (r - .40) + p.Z * p.Z) - .042, 1); h.D *= .9; h.Add(Box(p, new(0, .88, 0), new(.035, .035, .03), .01), 1); double a = Math.Sqrt(x * x + (p.Y - .985) * (p.Y - .985)) - .075; h.Add(Math.Sqrt(a * a + p.Z * p.Z) - .016, 1);
                    V3 T(double an, double l) => new(Math.Sin(an) * l, .43 + Math.Cos(an) * l, -.064); double hr = q0 * 6.283, mi = q0 * 12 % 1 * 6.283; h.Add(Math.Min(Rod(p, T(hr + 3.14, .04), T(hr, .20), .016, .007), Rod(p, T(mi + 3.14, .05), T(mi, .32), .011, .005)), 2); return h;
                }, (p, n, m) =>
                {
                    if (m == 1) return new(Pick(new(.90, .70, .34), new(.74, .48, .20)) * (.85 + .25 * Fbm3(p * 12, 59, 3)), 1); if (m == 2) return new(Pick(ink, new(.10, .06, .03)), .5); double x = p.X, y = p.Y - .43, r = Math.Sqrt(x * x + y * y), an = Math.Atan2(x, y) * 6 / Math.PI, w = Wave(an), w5 = Wave(an * 5); int hh = ((int)Math.Round(an) % 12 + 12) % 12;
                    bool tick = r > .32 && r < .35 && w5 > .78 || r > (hh % 3 == 0 ? .235 : .27) && r < .315 && (1 - w) * r < (hh % 3 == 0 ? .032 : .016) || Math.Abs(r - .36) < .003; return new(tick ? Pick(ink, new(.12, .07, .03)) : Pick(new(1, .98, .92), new(1, .80, .48)) * (1 - .12 * Fbm3(p * 9, 60, 3)), .3, dark ? .75 : .40);
                }) { Lamps = new[] { (new V3(0, .43, -.07), .30) } };
            case "teacup":
                return new(new(-.62, 0, -.60), new(.72, .74, .60), p =>
                {
                    double r = Math.Sqrt(p.X * p.X + p.Z * p.Z), R0 = .18 + .26 * Math.Pow(Math.Clamp((p.Y - .08) / .60, 0, 1), .55), y = p.Y; var h = new Hit(Math.Max(Math.Max(Math.Abs(r - R0) - .017, y - .70), .075 - y) * .75, 0); h.Add(Drum(p, 0, 0, .05, .11, .13, .19), 0); h.Add(Drum(p, 0, 0, .10, .60, .15, .40) + .01, 1); h.Add((Math.Max(Math.Abs(y - .035 - .10 * r * r) - .012, r - .58)) * .85, 0);
                    double hx = p.X - .47, hy = y - .43, a = Math.Sqrt(hx * hx + hy * hy * .8) - .15; h.Add(Math.Sqrt(a * a + p.Z * p.Z) - .030, 0); return h;
                }, (p, n, m) => { if (m == 1) return new(Pick(new(.62, .34, .16), new(.36, .16, .06)), .9); double r = Math.Sqrt(p.X * p.X + p.Z * p.Z), an = Math.Atan2(p.Z, p.X); bool band = p.Y > .645 && p.Y < .68 || p.Y < .12 && r > .52; double fl = Math.Abs(p.Y - .42 - .035 * Math.Sin(an * 8)); return new(band ? tint : p.Y > .15 && fl < .016 ? tint * .85 : p.Y > .15 && Wave(an * 8 / Math.PI / 2 + .25) > .86 && Math.Abs(p.Y - .49) < .03 ? C.Lerp(tint, white, .2) : pale, .9); });
            case "bones":
                return new(new(-1.05, 0, -.42), new(1.25, .80, .42), p =>
                {
                    double Rr(double x) => .22 + .40 * Math.Sqrt(Math.Max(0, 1 - x * x * 1.05)); var h = new Hit(9, 0); double gx = (p.X + .95) / .19; int i0 = (int)Math.Round(gx); for (int i = Math.Max(0, i0 - 1); i <= Math.Min(9, i0 + 1); i++) { double x = -.95 + i * .19, R = Rr(x), k = R * .62, a = Math.Sqrt(p.Y * p.Y + p.Z * p.Z * (R * R) / (k * k)) - R; double lean = p.X - x - .10 * (1 - p.Y / R); if (Hash(i, seed, 61) < .12 && p.Y > .3) continue; h.Add((Math.Sqrt(a * a * .6 + lean * lean) - .024 + .010 * p.Y) * .62, 0); }
                    double sp = Rr(Math.Clamp(p.X, -1, .9)); h.Add((Math.Sqrt((p.Y - sp) * (p.Y - sp) * .8 + p.Z * p.Z) - .036 - .016 * Wave(p.X * 10.5)) * .6 + (p.X > .86 ? (p.X - .86) : p.X < -1 ? -1 - p.X : 0), 0);
                    double sk = Melt(Egg(p, new(1.0, .17, 0), new(.17, .15, .15)), Rod(p, new(1.02, .12, 0), new(1.20, .05, 0), .09, .05), .08); sk = Math.Max(sk, -Egg(p.Twin, new(1.06, .19, .12), new(.050, .045, .06))); h.Add(sk * .85, 0); return h;
                }, (p, n, m) => new(Pick(new(.97, .94, .86), new(.72, .58, .40)) * (.78 + .34 * Fbm3(p * 10, 62, 4)), .15));
            case "lamp":
                return new(new(-.13, 0, -.13), new(.13, 1.02, .13), p =>
                {
                    var h = new Hit(Math.Min(Drum(p, 0, 0, 0, .10, .060, .032), Drum(p, 0, 0, .09, .78, .020, .013)), 0); h.Add(Math.Min(Drum(p, 0, 0, .10, .125, .036, .036), Rod(p, new(-.075, .70, 0), new(.075, .70, 0), .006, .006)), 0); h.Add(Drum(p, 0, 0, .785, .90, .045, .075), 1); h.Add(Math.Min(Drum(p, 0, 0, .90, .965, .092, .018), Drum(p, 0, 0, .77, .79, .050, .050)), 0); h.Add(Egg(p, new(0, .985, 0), new(.014, .022, .014)), 0); double an = Math.Round(Math.Atan2(p.Z, p.X) / 1.5708 - .5) * 1.5708 + .7854; h.Add(Rod(p, new(Math.Cos(an) * .046, .785, Math.Sin(an) * .046), new(Math.Cos(an) * .077, .90, Math.Sin(an) * .077), .005, .005), 0); return h;
                }, (p, n, m) => m == 1 ? new(Pick(new(1, .97, .86), new(1, .84, .50)), .8, dark ? .97 : .4) : new(Pick(C.Lerp(ink, new(.16, .36, .34), .5), new(.16, .11, .07)), .6)) { Lamps = new[] { (new V3(0, .845, 0), .15) } };
            case "chess":
            {
                int kind = seed % 4; bool black = seed / 4 % 2 == 0; double Rev(V3 p, params double[] a) { double d = 9; for (int i = 0; i + 3 < a.Length; i += 2) d = Melt(d, Drum(p, 0, 0, a[i], a[i + 2], a[i + 1], a[i + 3]), .02); return d; } double top_ = kind switch { 0 => .72, 1 => .80, 2 => .94, _ => 1.02 };
                return new(new(-.24, 0, -.24), new(.24, 1.04, .24), p =>
                {
                    double b = Rev(p, 0, .22, .05, .22, .09, .18, .12, .19, .16, .13, .30, .085); b = Math.Min(b, kind switch
                    {
                        0 => Math.Min(Rev(p, .28, .09, .44, .070, .47, .12, .495, .12), Egg(p, new(0, .59, 0), new(.125, .125, .125))),
                        1 => Math.Max(Rev(p, .28, .095, .52, .095, .57, .15, .78, .16), -Math.Min(Drum(p, 0, 0, .70, .9, .105, .105), Math.Max(Math.Min(Math.Abs(p.X), Math.Abs(p.Z)) - .030, .71 - p.Y))),
                        2 => Melt(Rev(p, .28, .085, .58, .065, .61, .12, .635, .12), Math.Max(Egg(p, new(0, .76, 0), new(.095, .15, .095)), .014 - Math.Abs(p.X * .75 - (p.Y - .80)) + Math.Max(0, .76 - p.Y) * 2), .01),
                        _ => Math.Min(Rev(p, .28, .085, .62, .068, .65, .13, .68, .13, .70, .085, .86, .125, .89, .10), Math.Min(Box(p, new(0, .955, 0), new(.014, .065, .014), .004), Box(p, new(0, .965, 0), new(.042, .014, .014), .004)))
                    }); return new(b * .85, 0);
                }, (p, n, m) => { double v = Smooth(.03, 0, Math.Abs(Fbm3(p * 4, 63 + seed, 5) - .5)); return new(black ? C.Lerp(Pick(C.Lerp(ink, new(.10, .12, .20), .5), new(.10, .065, .04)), pale, v * .25) : C.Lerp(Pick(new(.97, .96, .93), new(.80, .64, .44)), stone, v * .35), .85); });
            }
            case "jelly":
                return new(new(-.36, 0, -.36), new(.36, 1.02, .36), p =>
                {
                    double an = Math.Atan2(p.Z, p.X), r = Math.Sqrt(p.X * p.X + p.Z * p.Z), l = Egg(p, new(0, .70, 0), new(.32, .30, .32)); double rim = .66 + .018 * Math.Sin(an * 10); var h = new Hit(Math.Max(Math.Abs(l) - .010, rim - p.Y) * .7, 0); h.Add(Egg(p, new(0, .74, 0), new(.15, .12, .15)), 1);
                    if (p.Y < .74) for (int i = 0; i < 9; i++) { double a = i * 6.283 / 9, rr = i % 3 == 0 ? .10 : .25, sw = (.70 - p.Y) * .10, x = Math.Cos(a) * rr + Math.Sin(p.Y * 11 + i * 2) * sw, z = Math.Sin(a) * rr + Math.Cos(p.Y * 9 + i * 3) * sw, end = .05 + .25 * Hash(i, seed, 64); double d = Math.Sqrt((p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z)) - (i % 3 == 0 ? .026 + .012 * Math.Sin(p.Y * 60) : .008); h.Add(Math.Max(d, Math.Max(end - p.Y, p.Y - .72)) * .6, 2); }
                    return h;
                }, (p, n, m) => { double an = Math.Atan2(p.Z, p.X), ribs = Smooth(.75, 1, Wave(an * 5 / Math.PI)), f = Math.Pow(1 - Math.Abs(n.Z), 1.5); var c = C.Lerp(Pick(C.Lerp(tint, white, .45), new(.86, .40, .16)), Pick(white, new(1, .82, .50)), .25 + .6 * f); return m == 1 ? new(Pick(tint, shine), .5, .9) : new(C.Lerp(c, Pick(tint, shine), ribs * .4), .5, dark ? .62 : .38, .8); }) { Lamps = new[] { (new V3(0, .74, 0), .30) } };
            default:   // a column, whole or broken
            {
                double tall = q0 < .4 ? 1 : .35 + .6 * q1;
                return new(new(-.18, 0, -.18), new(.18, 1.02, .18), p =>
                {
                    double an = Math.Atan2(p.Z, p.X), w = Mix(.098, .082, p.Y) - .007 * Math.Pow(Math.Abs(Math.Sin(an * 9)), .6), r = Math.Sqrt(p.X * p.X + p.Z * p.Z); var h = new Hit(Math.Max(r - w, p.Y - (tall < 1 ? tall + .12 * (Fbm3(new(p.X * 9, 1, p.Z * 9), 65 + seed, 3) - .5) + p.X * .3 : .93)) * .75, 0); h.Add(Math.Min(Box(p, new(0, .02, 0), new(.15, .024, .15), .005), Drum(p, 0, 0, .04, .075, .125, .115)), 0); if (tall >= 1) h.Add(Math.Min(Drum(p, 0, 0, .90, .955, .085, .135), Box(p, new(0, .98, 0), new(.15, .025, .15), .005)), 0); return h;
                }, (p, n, m) => new(Worn(C.Lerp(stone, pale, .5), p, n, 66), .1));
            }
        }
    }
}
