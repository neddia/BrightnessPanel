using GD = System.Drawing;
using G2 = System.Drawing.Drawing2D;

namespace Brightness;

/// <summary>The solid things to spot, as 3D models. Sizes follow the pixels they get: s is one model unit.</summary>
sealed partial class Painter
{
    static readonly C white = new(1, 1, 1);
    C Pick(C day, C night) => dark ? night : day;
    static C Mul(C a, C b) => new(a.R * b.R, a.G * b.G, a.B * b.B);
    static double Wave(double v) { v -= Math.Floor(v); return Math.Abs(v * 2 - 1); }   // 1 at whole numbers, 0 halfway
    C Wood => Pick(new(.62, .44, .33), new(.50, .32, .20));
    C Dark => Pick(C.Lerp(ink, rockShade, .25), new(.16, .11, .07));

    // ---- flying by day ----

    void Birds(double u)
    {
        var (cx, cy) = SkySpot(100 * u); int n = 7 + loc.Next(8); double head = R(loc, -.3, .3); bool vee = loc.Next(2) == 0; int d = loc.Next(2) * 2 - 1;
        var back = C.Lerp(ink, cloudShade, .42); var tip = ink * .9;
        for (int i = 0; i < n; i++)
        {
            int side = i % 2 * 2 - 1, row = (i + 1) / 2; double big = R(loc, .85, 1.15);
            double x = vee ? cx - d * row * 23 * u + R(loc, -3, 3) * u : cx + R(loc, -120, 120) * u, y = vee ? cy + side * row * 10 * u + row * head * 12 * u : cy + R(loc, -55, 55) * u, s = 13 * u * big, f = R(loc, -.35, .75);
            V3 sh = new(.12, .05, .08), el = new(.22, .05 + .42 * f, .62), ti = new(-.18, .05 + .25 * f, 1.45), ba = new(-.28, .02, .08), be = new(-.16, .03 + .36 * f, .66);
            Sculpt(x, y, s, new(-.85, -.6, -1.5), new(.95, .7, 1.5), p =>
            {
                var q = p.Twin; double b = Melt(Rod(p, new(-.45, 0, 0), new(.32, .02, 0), .07, .13), Rod(p, new(.32, .02, 0), new(.78, .09, 0), .08, .035), .1);
                b = Math.Min(b, Sheet(q, new(-.4, 0, 0), new(-.8, .02, .02), new(-.78, .02, .15), .015));
                var h = new Hit(b, 0); h.Add(Math.Min(Sheet(q, sh, el, be, .022), Sheet(q, sh, be, ba, .022)), 1); h.Add(Sheet(q, el, ti, be, .018), q.Z > 1.05 ? 2 : 1); return h;
            }, (p, nn, m) => new(m == 2 ? tip : m == 0 && nn.Y < -.1 ? white : C.Lerp(back, white, .35), 0, 0, m > 0 ? .9 : .3), yaw: .5 + R(loc, -.15, .15), pitch: -.35, dir: d, roll: .05);
        }
    }

    void Balloon(double x, double y, double s, C a, C b, bool heart, double haze = .04)
    {
        double turn = R(loc, 0, 6.28); int look = heart ? 0 : loc.Next(4); bool big = s > 40; var basket = new C(.62, .43, .27); double phase = loc.Next(9);
        double Env(V3 p)
        {
            if (heart)
            {   // two lobes running down to a point
                var q = p.Twin; q = new(Math.Abs(p.X), p.Y, p.Z * 1.35);
                return Melt(Rod(q, new(.04, -.46, 0), new(.25, .20, 0), .08, .30), Rod(new(p.X, p.Y, p.Z * 1.35), new(0, -.5, 0), new(0, .02, 0), .10, .26), .12) * .78;
            }
            double r = Math.Sqrt(p.X * p.X + p.Z * p.Z), w = .010 * Wave(Math.Atan2(p.Z, p.X) * 12 / Math.PI);   // gores
            if (p.Y > -.06) return Math.Sqrt(r * r + (p.Y + .06) * (p.Y + .06)) - .5 + w * Smooth(0, .2, r);
            double t = Math.Min(1, (-.06 - p.Y) / .56); return Math.Max((r - (.10 + .40 * (1 - Math.Pow(t, 1.8))) + w) * .74, -.62 - p.Y);
        }
        Sculpt(x, y, s, new(-.56, -.96, -.56), new(.56, .62, .56), p =>
        {
            var h = new Hit(Env(p), 0); double bm = heart ? -.52 : -.62;
            if (p.Y >= -.45) h.Add(p.Y + .50, 1);   // skipped, but the walk must not jump past it
            else
            {
                h.Add(Box(p, new(0, -.85, 0), new(.072, .055, .072), .015) + .003 * Wave(p.Y * 60), 1); h.Add(Box(p, new(0, -.795, 0), new(.08, .010, .08), .008), 2);
                var q = new V3(Math.Abs(p.X), p.Y, Math.Abs(p.Z)); h.Add(Rod(q, new(.065, -.80, .065), new(.08, bm, .06), .005, .005), 2); h.Add(Drum(p, 0, 0, bm - .06, bm, .02, .035), 2);
            }
            return h;
        }, (p, n, m) =>
        {
            if (m == 1) return new(basket * (.8 + .35 * Wave(p.Y * 60) * Wave(Math.Atan2(p.Z, p.X) * 14)), .05); if (m == 2) return new(new C(.30, .22, .17));
            double an = Math.Atan2(p.Z, p.X) + turn, g = an * 12 / Math.PI; int gore = (int)Math.Floor(g + 24); C c;
            if (heart) c = Math.Abs(p.Y + p.X * .35 + .02) < .07 ? b : a;
            else c = look switch
            {
                0 => gore % 2 == 0 ? a : b,
                1 => p.Y > .28 ? a : Math.Abs(p.Y - .04 + .09 * Wave(g)) < .075 ? C.Lerp(a, white, .25) : p.Y < -.30 ? a : b,   // zigzag belt
                2 => ((int)Math.Floor((p.Y + 2) * 7 + g * .5)) % 2 == 0 ? a : b,   // spiral
                _ => p.Y > .30 || p.Y < -.36 ? a * .82 : gore % 4 < 2 ? a : b
            };
            if (big) c = c * (1 - .16 * Smooth(.88, 1, Wave(g)) - .05 * Smooth(.9, 1, Wave(p.Y * 11)));   // seams
            return new(c, .22, 0, .45);
        }, yaw: .3, pitch: -.12, haze: haze, hidden: veil);
    }

    void Jet(double x, double y, double s, int d, double climb) =>
        Sculpt(x, y, s, new(-1.1, -.3, -1), new(1.1, .5, 1), p =>
        {
            var q = p.Twin; var h = new Hit(Math.Min(Rod(p, new(-.5, 0, 0), new(.86, 0, 0), .10, .10), Rod(p, new(-.5, 0, 0), new(-1.02, .05, 0), .10, .03)), 0);
            h.Add(Sheet(q, new(.32, -.03, .05), new(-.22, -.03, .05), new(-.36, .06, .95), .018), 1); h.Add(Sheet(q, new(-.22, -.03, .05), new(-.36, .06, .95), new(-.46, .06, .95), .015), 1);
            h.Add(Sheet(q, new(-.78, .04, .02), new(-.98, .04, .02), new(-1.04, .07, .36), .014), 1); h.Add(Sheet(p, new(-.72, .06, 0), new(-1.0, .06, 0), new(-1.06, .42, 0), .016), 2); h.Add(Rod(q, new(.16, -.10, .36), new(-.06, -.10, .36), .055, .045), 1); return h;
        }, (p, n, m) => new(m == 2 ? accent : m == 0 && Math.Abs(p.Y - .03) < .018 ? ink : white, .5, 0, .8), yaw: -.45, pitch: -.42, dir: d, roll: climb);

    void Kite(double u, int d)
    {
        var (x, y) = SkySpot(110 * u, .2, .55); double s = 50 * u; V3 T(int i) => new(-.10 - .30 * i, -1 - i * .17 + Math.Sin(i * 1.1) * .20, .1 * Math.Sin(i * 1.7));
        V3 top_ = new(0, 1, .12), l = new(-.62, .25, .16), r = new(.62, .25, .16), bot = new(0, -1, .10), mid_ = new(0, .25, -.02); var line = Enumerable.Range(0, 10).Select(T).ToArray();
        C[] cs = { accent, accent2, C.Lerp(accent2, accent, .35), accent * .86 };
        Sculpt(x, y, s, new(-3.1, -3.1, -.4), new(.7, 1.1, .4), p =>
        {
            var h = new Hit(Sheet(p, top_, r, mid_, .008), 0); h.Add(Sheet(p, r, bot, mid_, .008), 1); h.Add(Sheet(p, bot, l, mid_, .008), 2); h.Add(Sheet(p, l, top_, mid_, .008), 3); h.Add(Math.Min(Rod(p, top_, bot, .016, .016), Rod(p, l, r, .014, .014)), 4);
            for (int i = 0; i < 9; i++)
            {
                h.Add(Rod(p, line[i], line[i + 1], .012, .012), 4); if (i % 2 == 0) continue;
                V3 q = p - line[i]; h.Add(Math.Min(Sheet(q, new(0, 0, 0), new(-.15, .12, .04), new(-.17, -.08, -.04), .012), Sheet(q, new(0, 0, 0), new(.15, .12, -.04), new(.17, -.08, .04), .012)), i / 2 % 4);
            }
            return h;
        }, (p, n, m) => new(m == 4 ? Wood * .7 : cs[m], .15, 0, .6), yaw: .35, pitch: -.25, dir: d, roll: -.42);
    }

    void PaperPlane(double u, int d)
    {
        var (x, y) = SkySpot(100 * u, .2, .6); double s = 46 * u, r = .22;
        Draw(g =>
        {
            // the loop it flew
            using var dash = new GD.Pen(Col(white, .6), (float)(2.2 * u)) { DashStyle = G2.DashStyle.Dash, StartCap = G2.LineCap.Round, EndCap = G2.LineCap.Round };
            g.DrawCurve(dash, Pts(x, y, s, d, 0, -1.2, .35, -2.4, .9, -3.5, .7, -3.9, -.2, -3.2, -.8, -2.6, -.1, -3.2, 1.0, -4.8, 1.6, -6.8, 1.5));
        });
        V3 nose = new(1.15, 0, 0), keel = new(-.95, -.34, 0), spine = new(-1, .02, .03), wing = new(-1.05, .16, .62);
        Sculpt(x, y, s, new(-1.1, -.4, -.7), new(1.2, .25, .7), p => { var q = p.Twin; var h = new Hit(Sheet(q, nose, spine, wing, .007), 0); h.Add(Sheet(q, nose, spine, keel, .007), 1); return h; },
            (p, n, m) => new(white * (m == 1 ? .93 : 1 - .10 * Smooth(.03, .0, Math.Abs(Math.Abs(p.Z) - .28 * (1.15 - p.X) / 2.1))), .1, 0, .35), yaw: -.55, pitch: .42, dir: d, roll: r);
    }

    void Airship(double u, int d)
    {
        var (x, y) = SkySpot(130 * u, .22, .6); double s = 112 * u; var body = Pick(C.Lerp(accent2, cloudShade, .12), new(.62, .46, .32)); var trim = Pick(accent, accent * .8); bool lines = loc.Next(2) == 0;
        double Hull(V3 p) { double t = Math.Clamp((p.X + 1.02) / 2.04, .0001, .9999), rad = .285 * Math.Pow(Math.Sin(Math.PI * Math.Pow(t, .86)), .62), r = Math.Sqrt(p.Y * p.Y + p.Z * p.Z); return Math.Max((r - rad + .005 * Wave(Math.Atan2(p.Z, p.Y) * 8 / Math.PI)) * .72, Math.Abs(p.X) - 1.02); }
        var to = Sculpt(x, y, s, new(-1.16, -.46, -.46), new(1.06, .46, .46), p =>
        {
            var h = new Hit(Hull(p), 0); double ay = Math.Abs(p.Y), az = Math.Abs(p.Z);
            if (p.X >= -.5) h.Add(p.X + .60, 1); else { var f = ay > az ? new V3(p.X, ay, az) : new V3(p.X, az, ay); h.Add(Math.Min(Sheet(f, new(-.62, .12, 0), new(-1.0, .10, 0), new(-1.12, .42, 0), .012), Sheet(f, new(-.62, .12, 0), new(-1.12, .42, 0), new(-.94, .42, 0), .012)), 1); }
            if (p.Y >= -.1) h.Add(p.Y + .20, 2);
            else
            {
                h.Add(Box(p, new(.05, -.335, 0), new(.24, .055, .062), .04), 2); h.Add(Rod(p.Twin, new(-.05, -.33, .06), new(-.05, -.31, .17), .010, .010), 3); h.Add(Rod(p.Twin, new(-.12, -.31, .19), new(.02, -.31, .19), .034, .034), 3);
                h.Add(Math.Min(Rod(p, new(-.12, -.3, 0), new(-.12, -.22, 0), .012, .012), Rod(p, new(.2, -.3, 0), new(.2, -.22, 0), .012, .012)), 3); h.Add(Box(p.Twin, new(-.165, -.31, .19), new(.004, .075, .012), .002), 3);
            }
            return h;
        }, (p, n, m) =>
        {
            if (m == 2) { bool win = Math.Abs(p.Y + .325) < .022 && Wave(p.X * 11) > .35 && Math.Abs(p.X - .05) < .21; return win ? dark ? new(accent2, 0, 1) : new(C.Lerp(top, white, .5), .9) : new(Dark * 1.3, .3); }
            if (m == 3) return new(Dark, .3); if (m == 1) return new(trim, .15);
            double g = Wave(Math.Atan2(p.Z, p.Y) * 8 / Math.PI); var c = p.X > .50 && p.X < .60 || p.X > .64 && p.X < .67 || lines && Math.Abs(p.Y) < .035 || p.X > .96 ? trim : body;
            return new(c * (1 - .15 * Smooth(.9, 1, g) - .08 * Smooth(.92, 1, Wave(p.X * 5))), .35);
        }, yaw: -.5, pitch: -.10, dir: d, haze: .05);
        if (!dark) return;
        for (int i = 0; i < 5; i++) { var p = to(new(-.13 + i * .09, -.325, -.07)); lamps.Add((p.X, p.Y, 1.8 * u, accent, .4)); }
        var q = to(new(1.02, 0, 0)); lamps.Add((q.X, q.Y, 2 * u, new(1, .3, .15), .9)); q = to(new(-1.12, .42, 0)); lamps.Add((q.X, q.Y, 1.6 * u, new(1, .3, .15), .8));
    }

    // ---- flying by night ----

    void Lanterns(double u)
    {
        bool all = tale == "lanterns"; int n = all ? 620 : 34 + loc.Next(26); double cx = R(loc, .25, .75) * W;
        var l = Enumerable.Range(0, n).Select(_ => { double k = loc.NextDouble(), t = loc.NextDouble(); return (S: all ? 3.5 + 46 * Math.Pow(k, 7) : 5 + 30 * Math.Pow(k, 3), X: all ? W * (.5 + R(loc, -.62, .62) * (.45 + .75 * (1 - t))) : cx + (R(loc, -.45, .45) * (.35 + .9 * (1 - t))) * W, Y: all ? Yh * (.02 + .95 * t) : Yh * (.10 + .82 * t), Tilt: R(loc, -.14, .14), Turn: R(loc, 0, 3)); }).OrderBy(q => q.S).ToList();
        foreach (var q in l)
        {
            double s = q.S * u; Splat(q.X, q.Y, s * 1.6, accent, .22, q.S < 15);
            Sculpt(q.X, q.Y, s, new(-.56, -.66, -.56), new(.56, .76, .56), p =>
            {
                double w = .012 * Wave(Math.Atan2(p.Z, p.X) * 4 / Math.PI), a = Drum(p, 0, 0, -.6, .38, .30, .47), b = Drum(p, 0, 0, .38, .72, .47, .26); return new(Melt(a, b, .12) + w, 0);
            }, (p, nn, m) =>
            {   // the flame is low inside: brightest there, dimmer up and at the edges, where the paper is seen at a slant
                double t = Smooth(-.75, .75, p.Y), face = Math.Abs(nn.Z), rib = Wave(Math.Atan2(p.Z, p.X) * 4 / Math.PI);
                var c = C.Lerp(C.Lerp(new(1, .90, .58), new(.98, .56, .20), Smooth(0, .5, t)), new(.60, .20, .06), Smooth(.4, 1, t)) * (.62 + .42 * Math.Pow(face, .7)) * (1 - .22 * Smooth(.86, 1, rib));
                if (p.Y < -.54) c = new(.35, .14, .05); return new(c * (.93 + .14 * Value3(p * 9, 12)), 0, .93);
            }, yaw: q.Turn, pitch: -.18, roll: q.Tilt);
        }
    }

    void Sleigh()
    {
        double s = sunR * .36, x = sunX - s * .5, y = sunY + sunR * .22; var red = new C(.85, .13, .08); var gold = new C(1, .74, .36); var hide = new C(.62, .38, .22);
        var to = Sculpt(x, y, s, new(-1.1, -.55, -.5), new(4.4, 1.5, .5), p =>
        {
            var h = new Hit(9, 0); var t = p.Twin;
            if (p.X >= 1.2) h.Add(p.X - .95, 1);
            else
            {   // the sleigh: a curled shell on runners, someone in red, the sack
                double shell = Math.Max(Math.Abs(Egg(p, new(0, .22, 0), new(.62, .42, .30))) - .025, p.Y - (.22 + .22 * Smooth(.05, -.6, p.X) + .10 * Smooth(.3, .6, p.X)));
                h.Add(shell * .8, 1); h.Add(Rod(p, new(.55, .30, 0), new(.72, .50, 0), .05, .03), 2);
                h.Add(Math.Min(Rod(t, new(-.7, -.32, .20), new(.55, -.32, .20), .022, .022), Rod(t, new(.55, -.32, .20), new(.82, -.10, .20), .022, .022)), 2); foreach (var q in new[] { -.35, .25 }) h.Add(Rod(t, new(q, -.32, .20), new(q, -.05, .16), .018, .018), 2);
                h.Add(Melt(Egg(p, new(-.38, .52, 0), new(.32, .36, .26)), Rod(p, new(-.36, .8, 0), new(-.32, .95, 0), .07, .10), .1), 3);
                h.Add(Melt(Egg(p, new(.12, .48, 0), new(.17, .24, .19)), Rod(t, new(.12, .60, .15), new(.42, .48, .10), .06, .045), .06), 4); h.Add(Egg(p, new(.15, .80, 0), new(.095, .10, .09)), 5); h.Add(Egg(p, new(.22, .74, 0), new(.08, .10, .08)), 6); h.Add(Rod(p, new(.13, .87, 0), new(-.08, 1.02, 0), .09, .02), 4); h.Add(Math.Min(Egg(p, new(-.09, 1.02, 0), new(.035, .035, .035)), Drum(p, .135, 0, .85, .89, .10, .10)), 6);
            }
            // four pairs of reindeer, each pair a bit higher
            double id = Math.Clamp(Math.Round((p.X - 1.15) / .88), 0, 3); V3 d = new(p.X - 1.15 - id * .88, p.Y - .10 - id * .17, Math.Abs(p.Z) - .17); if (d.X * d.X + d.Y * d.Y > .75) { h.Add(d.Len - .55, 7); return h; }
            double f = (int)id % 2 == 0 ? .08 : -.08;
            double body = Melt(Rod(d, new(-.22, 0, 0), new(.18, .02, 0), .105, .10), Rod(d, new(.18, .06, 0), new(.32, .27, 0), .065, .05), .08); body = Melt(body, Rod(d, new(.32, .29, 0), new(.47, .24, 0), .055, .03), .04);
            V3 e = d.Twin; body = Math.Min(body, Math.Min(Rod(e, new(.18, -.05, .04), new(.36 + f, -.15, .05), .032, .022), Rod(e, new(.36 + f, -.15, .05), new(.30 + f * 2, -.32, .05), .02, .015))); body = Math.Min(body, Math.Min(Rod(e, new(-.24, -.04, .04), new(-.34 - f, -.18, .05), .036, .022), Rod(e, new(-.34 - f, -.18, .05), new(-.48 - f, -.30, .05), .02, .014)));
            h.Add(Math.Min(body, Rod(d, new(-.31, .05, 0), new(-.38, .09, 0), .03, .015)), 7);
            h.Add(Math.Min(Rod(e, new(.31, .33, .02), new(.24, .50, .10), .012, .010), Math.Min(Rod(e, new(.24, .50, .10), new(.33, .62, .12), .010, .006), Rod(e, new(.26, .45, .08), new(.38, .50, .11), .009, .006))), 8);
            h.Add(Math.Abs(Egg(d, new(.10, .02, 0), new(.03, .115, .11))) - .004, 2); if (id > 2.5) h.Add(Egg(d, new(.50, .24, 0), new(.03, .03, .03)), 9);
            return h;
        }, (p, n, m) => m switch { 1 => new(red, .5), 2 => new(gold, .8), 3 => new(new C(.50, .33, .18) * (.8 + .4 * Value3(p * 14, 3))), 4 => new(red), 5 => new(new C(.95, .66, .48)), 6 => new(new C(1, .95, .85)), 8 => new(new C(.75, .58, .38)), 9 => new(new C(1, .16, .06), 0, 1), _ => new(C.Lerp(hide, hide * 1.7, Smooth(.1, -.5, n.Y))) },
            yaw: -.22, pitch: .05, roll: .12, lights: new[] { (new V3(.75, .9, -.7), new C(1.1, .62, .26) * .9, .9), (new V3(4.35, .85, -.25), new C(1.2, .16, .05), .3) });
        // reins, a lantern on the sleigh, and gold dust behind
        Draw(g => { using var pen = new GD.Pen(Col(new C(.55, .34, .14)), (float)Math.Max(1, s * .018)); g.DrawCurve(pen, new[] { to(new(.42, .48, -.1)), to(new(1.1, .22, -.2)), to(new(2.2, .42, -.2)), to(new(3.95, .75, -.2)) }); });
        var nose = to(new(4.29, .85, 0)); lamps.Add((nose.X, nose.Y, s * .05, new(1, .15, .08), .9)); var lan = to(new(.72, .52, 0)); lamps.Add((lan.X, lan.Y, s * .045, accent2, .9));
        for (int i = 0; i < 170; i++) { double t = Math.Pow(loc.NextDouble(), .8), w = .10 + .55 * t; var p = to(new(-.8 - 4.2 * t, -.25 - .75 * t * t + R(loc, -.5, .5) * w, 0)); Splat(p.X, p.Y, s * R(loc, .006, .020), accent2, (1 - t) * R(loc, .3, 1)); }
    }

    void Witch()
    {
        double s = sunR * .66, x = sunX, y = sunY + sunR * .12; var cloth = new C(.20, .11, .10); var straw = new C(.80, .52, .22);
        Sculpt(x, y, s, new(-1.3, -.55, -.5), new(1.15, 1.15, .5), p =>
        {
            var h = new Hit(Rod(p, new(-.7, -.22, 0), new(1.05, -.18, 0), .026, .022), 0); var t = p.Twin;
            double br = Rod(p, new(-.62, -.22, 0), new(-1.12, -.24, 0), .05, .13); h.Add(Math.Max(br, -1.18 - p.X) + .012 * Wave(Math.Atan2(p.Z, p.Y + .23) * 5), 1); h.Add(Drum(new(p.Y + .22, p.X, p.Z), 0, 0, -.74, -.68, .07, .07), 2);
            double wind = .035 * Math.Sin(p.X * 9 + p.Y * 4);
            h.Add(Melt(Rod(p, new(.05, .02, 0), new(.16, .42, 0), .17, .11), Rod(p, new(.02, -.02, 0), new(.42, -.10, 0), .16, .09), .12), 3);   // body, skirt over the knees
            h.Add(Math.Min(Sheet(new(p.X, p.Y, p.Z + wind), new(.12, .48, 0), new(-.78, .20, .16), new(-.12, -.04, 0), .012), Sheet(new(p.X, p.Y, p.Z + wind), new(.12, .48, 0), new(-.78, .20, .16), new(-.55, .46, .1), .012)), 4);
            h.Add(Rod(t, new(.16, .38, .12), new(.48, -.12, .05), .05, .032), 3); h.Add(Rod(t, new(.42, -.10, .07), new(.34, -.38, .08), .05, .03), 6); h.Add(Rod(t, new(.34, -.38, .08), new(.46, -.42, .08), .035, .02), 3);
            h.Add(Melt(Egg(p, new(.22, .60, 0), new(.105, .12, .10)), Rod(p, new(.30, .58, 0), new(.375, .55, 0), .022, .008), .03), 5); h.Add(Melt(Egg(p, new(.14, .56, 0), new(.10, .15, .11)), Rod(p, new(.10, .50, 0), new(-.18, .42, .02), .07, .02), .08), 7);
            V3 q = (p - new V3(.20, .68, 0)).Roll(-.12); h.Add(Math.Min(Egg(q, new(0, 0, 0), new(.27, .022, .25)), Math.Min(Rod(q, new(0, .02, 0), new(-.04, .24, 0), .125, .06), Rod(q, new(-.04, .24, 0), new(-.18, .36, 0), .06, .012))), 3); h.Add(Drum(q, 0, 0, .02, .07, .13, .12), 2);
            return h;
        }, (p, n, m) => m switch { 0 => new(Wood), 1 => new(straw * (.7 + .5 * Wave(Math.Atan2(p.Z, p.Y + .23) * 5)) ), 2 => new(accent, .3), 4 => new(new C(.50, .16, .08), .1, 0, .7), 5 => new(new C(.72, .62, .32)), 6 => new(Wave(p.Y * 9) > .5 ? new C(.95, .5, .16) : cloth), 7 => new(new C(.62, .28, .12)), _ => new(cloth, .15) },
            yaw: -.35, pitch: -.05, roll: .12, lights: new[] { (new V3(1.2, .4, -.8), new C(.9, .5, .2), .8) });
        for (int k = 0; k < 7; k++)
        {
            double bx = sunX + R(loc, -3.2, 3.2) * sunR, by = sunY + R(loc, -1.4, 1.8) * sunR, q = sunR * R(loc, .10, .20), f = R(loc, .1, .6);
            Sculpt(bx, by, q, new(-.4, -.5, -1.2), new(.5, .7, 1.2), p =>
            {
                var t = p.Twin; V3 sh = new(.12, .05, .06), w = new(.24, .1 + f * .6, .5), ti = new(0, .1 + f * .4, 1.15), m1 = new(-.12, .05 + f * .4, .72), m2 = new(-.28, .02 + f * .3, .55), b0 = new(-.2, 0, .05);
                return new(Math.Min(Math.Min(Egg(p, new(0, 0, 0), new(.26, .12, .11)), Rod(t, new(.2, .05, .03), new(.22, .22, .08), .06, .01)), Math.Min(Sheet(t, sh, w, m2, .012), Math.Min(Sheet(t, w, ti, m1, .012), Math.Min(Sheet(t, w, m1, m2, .012), Sheet(t, sh, m2, b0, .012))))), 0);
            }, (p, n, m) => new(cloth * .9, 0, 0, .5), yaw: 1.2 + R(loc, -.5, .5), pitch: .5, roll: R(loc, -.3, .3));
        }
    }

    void Ufo(double x, double y)
    {
        double u = Unit, s = 62 * u, top_ = Math.Max(Yh * .35, y - H * .34), w0 = s * .35, w1 = s * 1.15;
        // the beam: brighter at its middle, dust drifting in it, a pool of light below
        Parallel.For(Math.Max(0, (int)top_), Math.Min(H, (int)(y + w1 * .2)), yy =>
        {
            double t = Math.Clamp((yy - top_) / (y - top_), 0, 1), w = Mix(w0, w1, t);
            for (int xx = Math.Max(0, (int)(x - w1 * 1.1)); xx < Math.Min(W, x + w1 * 1.1); xx++)
            {
                double q = Math.Abs(xx - x) / w, floor = Math.Sqrt((xx - x) * (xx - x) + (yy - y) * (yy - y) * 38) / w1, a = yy < y ? Smooth(1, .55, q) * (.34 - .20 * t) * (.75 + .5 * Fbm(xx / s * 3, yy / s * 1.2, ns + 140, 4)) : 0;
                a += Smooth(1, .5, floor) * .30; if (a <= 0) continue; int k = yy * W + xx; var c = At(xx, yy); Set(k, c + new C(1, .84, .46) * (a * (1 - .5 * c.R)));
            }
        });
        var metal = C.Lerp(rockLit, new(.8, .7, .58), .5);
        Sculpt(x, top_, s, new(-1.05, -.3, -1.05), new(1.05, .52, 1.05), p =>
        {
            double r = Math.Sqrt(p.X * p.X + p.Z * p.Z); var h = new Hit(Melt(Egg(p, new(0, 0, 0), new(1, .17, 1)), Egg(p, new(0, .07, 0), new(.62, .17, .62)), .1), 0);
            h.Add(Math.Sqrt((r - .97) * (r - .97) + p.Y * p.Y) - .035, 1); h.Add(Egg(p, new(0, .16, 0), new(.38, .33, .38)), 2); h.Add(Drum(p, 0, 0, -.24, -.12, .30, .44), 3); return h;
        }, (p, n, m) => m switch
        {
            1 => new(metal * 1.1, .9), 2 => new(new C(1, .80, .42) * (.45 + .75 * Smooth(.48, .1, p.Y)) * (.8 + .3 * Math.Abs(n.Z)), .9, .75), 3 => new(p.Y < -.22 ? new C(1, .93, .70) : metal * .6, .4, p.Y < -.22 ? 1 : 0),
            _ => new(metal * (.85 - .30 * Smooth(.93, 1, Wave(Math.Atan2(p.Z, p.X) * 8 / Math.PI)) - .22 * Smooth(.9, 1, Wave(Math.Sqrt(p.X * p.X + p.Z * p.Z) * 4))), .75)
        }, pitch: -.13, roll: .06, lights: new[] { (new V3(0, -.55, 0), new C(1, .75, .35) * .9, .7) });
        // a cow on its way up
        double cy = top_ + (y - top_) * .55;
        Sculpt(x, cy, s * .20, new(-1.2, -1, -.5), new(1.5, .8, .5), p =>
        {
            var t = p.Twin; double b = Melt(Rod(p, new(-.55, .05, 0), new(.45, .08, 0), .36, .34), Rod(p, new(.5, .2, 0), new(.92, .42, 0), .22, .17), .15); var h = new Hit(b, 0);
            foreach (var q in new[] { -.6, .5 }) h.Add(Rod(t, new(q, -.1, .18), new(q * 1.35, -.78, .22), .09, .06), 0); h.Add(Rod(p, new(.95, .42, 0), new(1.25, .28, 0), .17, .13), 1); h.Add(Math.Min(Rod(t, new(.9, .52, .12), new(.86, .56, .32), .05, .03), Rod(p, new(-.85, .2, 0), new(-1.1, -.35, .1), .03, .04)), 0); return h;
        }, (p, n, m) => new(m == 1 ? new(.85, .55, .42) : Fbm3(p * 2.2, 77, 2) > .52 ? new C(.10, .07, .05) : new(.98, .93, .84)), yaw: -.5, pitch: -.1, roll: -.25, lights: new[] { (new V3(0, 2, -.6), new C(1.1, .85, .45), 2.0) });
        for (int i = 0; i < 9; i++) { double a = i / 9.0 * 6.283 + .3, zz = Math.Sin(a); if (zz > .25) continue; lamps.Add((x + Math.Cos(a) * s * .97, top_ - zz * s * .10 + Math.Cos(a) * -s * .055, 2.4 * u, i % 2 == 0 ? accent2 : new(1, .4, .2), .85)); }
        for (int i = 0; i < 50; i++) { double t = loc.NextDouble(); Splat(x + R(loc, -.85, .85) * Mix(w0, w1, t), Mix(top_, y, t), s * R(loc, .006, .014), accent2, .5); }
        Splat(x, top_, s * 1.1, accent, .08);
    }

    // ---- on land ----

    /// <summary>A log cabin, 1 wide, its front to the viewer and the ridge along x.</summary>
    static Hit CabinMap(V3 p, bool snow)
    {
        double az = Math.Abs(p.Z), ax = Math.Abs(p.X), slope = az * .727 + (p.Y - .86) * .687, wall = Math.Max(Math.Max(ax - .5, az - .34), slope); var h = new Hit(Math.Max(wall + .010 * Wave(p.Y / .062), -p.Y), 0);
        double slab = Math.Max(Math.Abs(slope - .022) - .022, Math.Max(ax - .60, az - .47)); h.Add(slab * .9, 1);
        if (snow) h.Add(Math.Max(Math.Abs(slope - .070) - .032 - .012 * Math.Sin(p.X * 17) * Math.Sin(p.Z * 13), Math.Max(ax - .605, az - .475)) * .8 - .008, 2);
        h.Add(Box(p, new(-.27, .84, .13), new(.062, .20, .062), .008), 3); h.Add(Box(p, new(0, .02, -.44), new(.16, .025, .10), .006), 4);
        var c = new V3(ax, p.Y, az); h.Add(Rod(c, new(.5, 0, .34), new(.5, .5, .34), .028, .028), 0);
        foreach (var wx in new[] { -.28, .28 }) h.Add(Math.Max(Box(p, new(wx, .27, -.345), new(.095, .095, .012), .004), -Box(p, new(wx, .27, -.36), new(.075, .075, .03))), 4);
        h.Add(Math.Min(Rod(p, new(.56, .035, .02), new(.56, .035, .30), .035, .035), Math.Min(Rod(p, new(.63, .035, .02), new(.63, .035, .30), .035, .035), Rod(p, new(.595, .095, .02), new(.595, .095, .30), .035, .035))), 5); return h;
    }
    Skin CabinSkin(V3 p, V3 n, int m, C roof)
    {
        switch (m)
        {
            case 1: return new(roof * (.78 + .30 * Hash((int)Math.Floor(p.X * 14 + (int)Math.Floor(p.Y * 16) * .5), (int)Math.Floor(p.Y * 16), 5)));
            case 2: return new(Pick(white, new(.80, .68, .54)));
            case 3: return new(Pick(new(.66, .62, .62), new(.42, .33, .26)) * (.75 + .45 * Hash((int)Math.Floor(p.X * 30 + p.Z * 30), (int)Math.Floor(p.Y * 22), 6)));
            case 4: return new(Pick(new(.92, .88, .80), new(.42, .28, .18)));
            case 5: return new(Wood * (n.Z < -.8 ? 1.4 : .75));
        }
        bool front = p.Z < -.32, pane = front && Math.Abs(p.Y - .27) < .075 && Math.Abs(Math.Abs(p.X) - .28) < .075 || p.X > .48 && Math.Abs(p.Z) < .08 && Math.Abs(p.Y - .30) < .09;
        if (pane) { double bar = front ? Math.Min(Math.Abs(p.Y - .27), Math.Abs(Math.Abs(p.X) - .28)) : Math.Min(Math.Abs(p.Y - .30), Math.Abs(p.Z)); if (bar < .008) return new(Wood * .6); return dark ? new(C.Lerp(accent, accent2, .5 + (p.Y - .27) * 4), 0, 1) : new(new C(1, .92, .72), .8, .55); }
        if (front && Math.Abs(p.X) < .085 && p.Y < .37) return new(Pick(accent * .75, new(.36, .15, .07)) * (.85 + .2 * Wave(p.X * 24)), .1);
        return new(Wood * (.72 + .45 * Value3(new(p.X * 5, Math.Floor(p.Y / .062) * 3, p.Z * 5), 8) - .28 * Smooth(.72, 1, 1 - Wave(p.Y / .062))));
    }

    void Smoke(double x, double y, double s)
    {
        for (int i = 0; i < 70; i++) { double t = i / 70.0; Splat(x + (Math.Sin(t * 5 + 1) * .28 * t + .9 * t * t + (Value(t * 9, 3, ns) - .5) * .30 * t) * s, y - s * 2.6 * t, s * (.035 + .20 * t), dark ? cloud : white, (dark ? .10 : .13) * (1 - t)); }
    }

    /// <summary>Whether a tree nearer than this covers the pixel.</summary>
    Func<int, bool>? Nearer(double z) => front == null ? null : k => front[k] > 0 && front[k] < z;

    void Cabin(double x, double y, double s, double z)
    {
        bool snow = winter > .6 && style is "Mountains" or "Lake"; int d = lx > 0 ? 1 : -1; var roof = Pick(accent * .82, new(.40, .20, .11));
        var to = Sculpt(x, y, s * 1.25, new(-.66, 0, -.58), new(.72, 1.1, .5), p => CabinMap(p, snow), (p, n, m) => CabinSkin(p, n, m, roof), yaw: -.62, pitch: .24, dir: d, ground: true, haze: FogAt(z, .1) * .8, hidden: ground_ ? null : Nearer(z));
        if (dark)
        {
            foreach (var q in new[] { new V3(-.28, .27, -.36), new V3(.28, .27, -.36), new V3(.52, .30, 0) }) { var p = to(q); lamps.Add((p.X, p.Y, s * .10, accent, .40)); }
            for (int i = 0; i < 2; i++) { var p = to(new(i * .56 - .28, 0, -.85)); Splat(p.X, p.Y, s * .22, accent, .22); }   // light on the ground
        }
        var c = to(new(-.27, 1.06, .13)); Smoke(c.X, c.Y, s);
    }

    void Campfire(double x, double y, double s, double z)
    {
        Splat(x, y, s * 5, new(1, .45, .14), .24); Splat(x, y, s * 2.2, new(1, .5, .16), .35);
        var fire = new[] { (new V3(0, .45, -.1), new C(1.9, .92, .32), 1.5) }; var hidden = Nearer(z);
        var tent = new C(.86, .46, .20);
        Sculpt(x, y, s, new(1.4, 0, -1.7), new(4.4, 1.6, 1.7), p =>
        {
            V3 q = (p - new V3(2.9, 0, .1)).Yaw(.55); double ax = Math.Abs(q.X), sag = .10 * Math.Sin(Math.Clamp(q.Y / 1.35, 0, 1) * Math.PI), e = (ax + sag) * .80 + (q.Y - 1.36) * .60;
            double shell = Math.Max(Math.Max(Math.Abs(e) - .022, Math.Abs(q.Z) - 1.15), -q.Y); var h = new Hit(shell * .8, 0);
            h.Add(Math.Max(Math.Max(e, Math.Abs(q.Z - .55) - .5), -q.Y) * .8, 1); h.Add(Sheet(new(ax, q.Y, q.Z), new(1.0, .02, -1.15), new(.55, .62, -1.17), new(.62, .02, -1.42), .015), 0);
            h.Add(Rod(q, new(0, 1.30, -1.2), new(0, 1.30, 1.2), .03, .03), 2); h.Add(Math.Min(Rod(q, new(0, 1.3, -1.2), new(0, 0, -1.55), .010, .010), Rod(new(ax, q.Y, q.Z), new(.6, .6, 0), new(1.4, 0, 0), .010, .010)), 2); return h;
        }, (p, n, m) => m == 1 ? new(new C(.55, .27, .10), 0, .35) : new(m == 2 ? new(.6, .45, .3) : tent, .1, 0, .5), pitch: .22, ground: true, lights: fire, hidden: hidden);
        C[] coats = { new(.62, .20, .10), new(.50, .42, .22) };
        Sculpt(x, y, s, new(-3.0, 0, -1.0), new(.95, 1.3, .95), p =>
        {
            var h = new Hit(9, 0);
            // stones round the fire, logs in it, and a log to sit on
            double an = Math.Round(Math.Atan2(p.Z, p.X) / .628) * .628; h.Add(Egg(p, new(Math.Cos(an) * .58, .05, Math.Sin(an) * .58), new(.13, .10, .12)), 1); h.Add(Math.Min(Rod(p, new(-.42, .06, .2), new(.4, .16, -.2), .07, .06), Rod(p, new(.42, .06, .25), new(-.35, .16, -.22), .07, .06)), 2); h.Add(Rod(p, new(-1.8, .16, -.75), new(-1.65, .16, .85), .16, .16), 2);
            for (int i = 0; i < 2; i++)
            {
                V3 q = p - new V3(-1.72, 0, i == 0 ? -.35 : .42); double b = Melt(Rod(q, new(-.02, .38, 0), new(.06, .78, 0), .20, .15), Rod(q.Twin, new(.02, .34, .09), new(.46, .38, .11), .10, .08), .08); b = Melt(b, Rod(q.Twin, new(.46, .38, .11), new(.48, .06, .11), .075, .055), .05); b = Melt(b, Rod(q.Twin, new(.06, .74, .15), new(.42, .50, .07), .065, .05), .05);
                h.Add(b, 3 + i); h.Add(Egg(q, new(.10, 1.03, 0), new(.12, .14, .12)), 5); h.Add(Math.Max(Egg(q, new(.08, 1.06, 0), new(.14, .15, .14)), 1.05 - q.Y), 6 + i);
            }
            return h;
        }, (p, n, m) => m switch { 1 => new(new C(.50, .42, .36)), 2 => new(Wood * (n.Z < -.8 ? 1.3 : .7)), 3 => new(coats[0]), 4 => new(coats[1]), 5 => new(new C(.90, .62, .44)), 6 => new(new C(.75, .55, .25)), _ => new(new C(.42, .16, .10)) }, yaw: .28, pitch: .22, ground: true, lights: fire, hidden: hidden);
        Flames(x, y, s);
    }

    void Flames(double x, double y, double s)
    {
        int bx = (int)(x - s * .5), ex = (int)(x + s * .5), by = (int)(y - s * 1.5), ey = (int)(y - s * .02);
        for (int yy = Math.Max(0, by); yy < Math.Min(H, ey); yy++) for (int xx = Math.Max(0, bx); xx < Math.Min(W, ex); xx++)
        {
            double v = (y - yy) / s, h = (xx - x) / s, n = Fbm(h * 4 + 9, v * 2.4 + 3, ns + 141, 4), w = .30 * Math.Pow(Math.Max(0, 1 - v / 1.4), .8) * Smooth(-.1, .22, v + .1), q = Math.Abs(h + (Value(v * 3, 2, ns + 142) - .5) * .35 * v) / Math.Max(.02, w), a = Smooth(1.15, .35, q + (n - .5) * 1.5 * v); if (a <= 0) continue;
            var c = C.Lerp(new(1, .36, .06), new(1, .92, .56), Smooth(.25, .95, a) * Smooth(1.3, .2, v)); Set(yy * W + xx, C.Lerp(At(xx, yy), c, a * .96));
        }
        for (int i = 0; i < 34; i++) { double t = loc.NextDouble(); Splat(x + R(loc, -.5, .5) * s * (1 + 2 * t), y - s * (1 + 4.5 * t), s * R(loc, .018, .04), new(1, .6, .2), .9 * (1 - t)); }
        Splat(x, y - s * .4, s * .9, new(1, .55, .2), .25);
    }

    // ---- on the water ----

    void Sailboat(int d)
    {
        double s = H * R(loc, .05, .08); var (x, y) = WaterSpot(.10, .32, s); if (boatAt is var (bx_, by_, bs_)) { x = bx_; y = by_; s = bs_; } var sail = Pick(white, new(.86, .72, .52)); var jib = Pick(accent, new(.70, .32, .16)); var hullC = loc.Next(3) switch { 0 => Pick(ink * 1.3, new(.22, .13, .08)), 1 => Pick(white, new(.6, .47, .34)), _ => Pick(accent * .9, new(.42, .15, .08)) };
        Afloat(y, s * 1.4, () => Sculpt(x, y, s, new(-.66, 0, -.45), new(.74, 1.52, .45), p =>
        {
            double q = Math.Clamp((p.X - .02) / .60, -1, 1), taper = q > 0 ? 1 - Math.Pow(q, 2.2) : 1 - .55 * Math.Pow(-q, 3), deck = .11 + .06 * q * q, w = .165 * taper * (.70 + .30 * Smooth(-.05, .14, p.Y));
            var h = new Hit(Math.Max(Math.Max(Math.Abs(p.Z) - w, p.Y - deck), Math.Abs(p.X - .02) - .60) * .72, 0); h.Add(Math.Max(Math.Abs(Math.Abs(p.Z) - w) - .010, Math.Max(Math.Abs(p.Y - deck - .008) - .014, Math.Abs(p.X - .02) - .60)) * .8, 1);
            h.Add(Box(p, new(-.02, .155, 0), new(.17, .045, .075), .02), 2); h.Add(Rod(p, new(.06, .1, 0), new(.05, 1.48, 0), .012, .007), 3); h.Add(Rod(p, new(.05, .245, 0), new(-.50, .235, .13), .010, .009), 3);
            double v = Math.Clamp((p.Y - .25) / 1.15, 0, 1), belly = Math.Clamp((.05 - p.X) / .55, 0, 1), cam = -.235 * (p.X - .05) * (1 - .35 * v) + .11 * Math.Sin(Math.PI * Math.Clamp(belly / (1.02 - v), 0, 1)) * (1 - v);
            h.Add(Sheet(new(p.X, p.Y, p.Z - cam), new(.035, .265, 0), new(.03, 1.43, 0), new(-.50, .25, 0), .005) * .72, 4);
            double t = Math.Clamp((p.X - .06) / .56, 0, 1), cj = .10 * Math.Sin(Math.PI * t) * (1 - v) + .06 * (1 - t) * (1 - v); h.Add(Sheet(new(p.X, p.Y, p.Z - cj), new(.08, .24, 0), new(.10, 1.22, 0), new(.62, .20, 0), .005) * .75, 5);
            h.Add(Rod(p, new(.05, 1.46, 0), new(.62, .18, 0), .003, .003), 3); h.Add(Rod(p, new(-.34, .13, -.03), new(-.33, .26, -.03), .038, .030), 6); h.Add(Egg(p, new(-.325, .315, -.03), new(.027, .032, .027)), 7); return h;
        }, (p, n, m) => m switch
        {
            0 => n.Y > .7 ? new(Wood * (1.25 - .3 * Smooth(.8, 1, Wave(p.Z * 26)))) : new(p.Y < .035 ? Pick(accent, new(.35, .12, .06)) : Math.Abs(p.Y - .075) < .008 ? sail : hullC, .6), 1 => new(Wood, .4), 2 => Math.Abs(p.Y - .16) < .016 && Wave(p.X * 12) > .4 ? dark ? new(accent2, 0, 1) : new(ink, .9) : new(Pick(white, new(.62, .5, .38)), .3), 3 => new(Wood * .8, .3),
            4 => new(sail * (1 - .10 * Smooth(.93, 1, Wave(p.Y * 6.5 + p.X * .8))), 0, 0, .55), 5 => new(jib * (1 - .10 * Smooth(.93, 1, Wave(p.Y * 6.5 - p.X * .8))), 0, 0, .55), 6 => new(Pick(new(.95, .78, .30), new(.6, .4, .16))), _ => new(new C(.85, .62, .50))
        }, yaw: boatAt != null ? .3 : .42, pitch: boatAt != null ? 1.15 : .07, dir: d, roll: boatAt != null ? -.25 : -.05)); if (boatAt != null) return;
        Draw(g => { for (int i = 0; i < 26; i++) { double t = i / 26.0; using var b = new GD.SolidBrush(Col(Pick(white, snowLit), .20 * (1 - t))); g.FillEllipse(b, (float)(x - d * s * (.5 + 1.8 * t) - s * .1), (float)(y + s * (.01 + .10 * t)), (float)(s * (.22 + .2 * t)), (float)(s * .018)); } });   // wake
        if (dark) lamps.Add((x + d * s * .07, y - s * 1.50, H * .0016, accent2, .9));
    }

    void Whale(int d)
    {
        double s = H * R(loc, .10, .14); var (x, y) = WaterSpot(.30, .62, s * 1.2); var skin = Pick(C.Lerp(ink, rockShade, .75) * 1.25, new(.30, .20, .14)); var belly = Pick(new(.93, .95, .97), new(.66, .53, .40)); bool breach = loc.NextDouble() < .55; byte[]? was = null; if (tale == "whale") { s = Math.Min(H * .50, W * .60); x = W * (portrait ? .40 : .42); y = H * .86 - (portrait ? H * .12 : 0); breach = true; was = (byte[])px.Clone(); } var foam = Pick(white, C.Lerp(snowShade, snowLit, .5));
        if (breach)
        {
            V3 up = new V3(.62, 1, 0).Unit, bel = new V3(1, -.62, 0).Unit; s *= 1.15;
            Afloat(y, s * 1.5, () => Sculpt(x, y, s, new(-.6, 0, -1), new(1.25, 1.55, 1), p =>
            {
                double b = Melt(Rod(p, new(-.25, -.35, 0), new(.16, .42, 0), .30, .31), Rod(p, new(.16, .42, 0), new(.52, .95, 0), .30, .21), .25); b = Melt(b, Rod(p, new(.50, .90, 0), new(.80, 1.30, 0), .20, .07), .22);
                double side = (p - new V3(.16, .42, 0)).Dot(bel); if (side > .05) b += .012 * Wave(p.Z * 17) * Smooth(.05, .16, side) * Smooth(1.15, .9, p.Y);   // pleats
                var q = p.Twin; double fin = Melt(Rod(q, new(.24, .50, .24), new(.36, .42, .62), .075, .07), Rod(q, new(.36, .42, .62), new(.22, .22, .95), .07, .02), .08); fin = Math.Max(fin, Math.Abs((q - new V3(.3, .45, .5)).Dot(new V3(.35, .85, .38).Unit)) - .045);
                double hump = Rod(p, new(-.16, .62, 0), new(-.02, .74, 0), .015, .03); return new(Melt(Melt(b, fin, .08), hump, .16) * .85, 0);
            }, (p, n, m) =>
            {
                double side = (p - new V3(.22, .52, 0)).Dot(bel), t = Smooth(.03, .12, side + (Fbm3(p * 5, 61, 3) - .5) * .16), bump = p.Y > 1.0 ? Smooth(.62, .75, Value3(p * 22, 62)) : 0; if (Math.Abs(p.Z) > .42) t = n.Y < 0 ? .9 : Smooth(.45, .7, Fbm3(p * 9, 63, 3)) * .6;
                var c = C.Lerp(skin, belly, t); c = C.Lerp(c, belly, bump * .5); if (t > .5) c = c * (1 - .28 * Smooth(.75, 1, 1 - Wave(p.Z * 17))); var eye = p.Twin - new V3(.60, .86, .185); return eye.Len < .03 ? new(ink * .5, 1) : new(c * (.86 + .28 * Fbm3(p * 14, 64, 2)), .75, dark && tale == "whale" ? .42 : 0);
            }, yaw: -.55, pitch: .06, dir: d));
            for (int i = 0; i < (was != null ? 150 : 420); i++)
            {   // the splash
                double a = R(loc, -1, 1), v = Math.Pow(loc.NextDouble(), 1.6), px_ = x + a * s * (.42 + .55 * v), py = y + s * .05 * R(loc, -1, 1.4) - s * v * .62 * (1 - .55 * a * a); Splat(px_, py, s * R(loc, .004, was != null ? .010 : .020) * (1 - .5 * v), foam, .34 * (1 - .6 * v));
            }
            if (was != null) { Emerge(was, x + s * .05, y, s * 1.35); return; }
            for (int i = 0; i < 50; i++) Splat(x + R(loc, -.6, .6) * s, y + R(loc, -.05, .04) * s, s * R(loc, .05, .11), foam, .16);
            return;
        }
        Afloat(y, s * 1.1, () => Sculpt(x, y, s, new(-.6, 0, -2.3), new(.5, 1.1, 1.0), p =>
        {
            var q = p.Twin; double b = Melt(Rod(p, new(.10, -.1, 0), new(.02, .42, 0), .17, .085), Rod(p, new(.02, .42, 0), new(-.02, .74, 0), .085, .07), .08);
            double az = q.Z, bow = -.05 - .20 * az * az; V3 f = new((q.X - bow) * 2.6, q.Y, q.Z);   // flukes: broad, thin, swept back to the tips
            double fl = Melt(Rod(f, new(0, .70, 0), new(0, .86, .34), .11, .13), Rod(f, new(0, .86, .34), new(0, .99, .86), .13, .012), .10); fl = Math.Max(fl, .055 - new V3(0, q.Y - (.99 + .1 * az), q.Z).Len); b = Melt(b, fl * .42, .10);
            return new(Math.Min(b, Egg(p, new(.05, -.10, -1.45), new(.26, .28, .72)) + .0) * .85, 0);   // the tail going down, and its back
        }, (p, n, m) => { double t = p.X < -.05 && n.X < 0 ? Smooth(.42, .62, Fbm3(p * 5, 65, 3)) : 0; return new(C.Lerp(skin, belly, t * .7) * (.86 + .28 * Fbm3(p * 14, 64, 2)), .8); }, yaw: 1.25, pitch: .10, dir: d));
        for (int i = 0; i < 90; i++) { double q = R(loc, -1, 1); Splat(x + q * s * .30, y + R(loc, -.03, .05) * s, s * R(loc, .006, .028), foam, .5); }
        for (int i = 0; i < 80; i++) { double t = i / 80.0; Splat(x + d * s * 1.75 + R(loc, -.22, .22) * s * t, y - s * (.14 + .62 * t), s * (.012 + .055 * t), foam, .16 * (1 - t * .7)); }   // spout
    }

    void Serpent(int d)
    {
        double s = H * R(loc, .085, .115); var (x, y) = WaterSpot(.26, .55, s * 2.2); var skin = Pick(C.Lerp(veg, rockShade, .35) * 1.25, new(.30, .20, .10)); var belly = Pick(C.Lerp(sandLit, veg, .25), new(.60, .44, .24)); var fin = Pick(accent, accent * .75);
        V3[] n0 = { new(-.10, -.2, 0), new(-.20, .42, .05), new(-.10, .92, .02), new(.16, 1.30, 0), new(.42, 1.36, 0) }; double[] r0 = { .21, .18, .14, .115, .13 };
        var to = (Func<V3, GD.PointF>?)null;
        Afloat(y, s * 1.8, () => to = Sculpt(x, y, s, new(-4.1, 0, -.6), new(1.1, 1.95, .6), p =>
        {
            var h = new Hit(9, 0); double scale = .010 * Wave(p.X * 9 + p.Y * 7) * Wave(p.Y * 9 - p.X * 7 + p.Z * 6);
            if (p.X <= -.75) h.Add(-.66 - p.X, 0);
            else
            {
                double b = 9; for (int i = 0; i < 4; i++) b = Melt(b, Rod(p, n0[i], n0[i + 1], r0[i], r0[i + 1]), .10);
                b = Melt(b, Rod(p, new(.44, 1.35, 0), new(.84, 1.20, 0), .13, .075), .08); b = Math.Max(b, -Sheet(p, new(.62, 1.20, -.3), new(1.1, 1.08, 0), new(.62, 1.20, .3), .012)); h.Add((b + scale) * .85, 0);
                var q = p.Twin; h.Add(Rod(q, new(.36, 1.46, .07), new(.08, 1.74, .13), .035, .006), 2); h.Add(Math.Min(Sheet(q, new(.34, 1.40, .10), new(.02, 1.50, .32), new(.12, 1.22, .28), .010), Sheet(q, new(.34, 1.34, .10), new(.12, 1.22, .28), new(.16, 1.12, .20), .010)), 1); h.Add(Egg(q, new(.56, 1.40, .095), new(.045, .04, .035)), 3);
                foreach (var (a, b1) in crestN) h.Add(Sheet(p, new(a + .12, b1 + .12, 0), new(a - .20, b1 + .13, 0), new(a + .10, b1 - .14, 0), .012), 1);
            }
            if (p.X >= .1) h.Add(p.X + .3, 0);
            else
                for (int i = 0; i < 3; i++)
                {
                    double o = -1.20 - i * .98, k = .60 - i * .13, r = .165 - i * .035; V3 q = new(p.X - o, p.Y + .06, p.Z - .10 * Math.Sin(p.X * 2)); double l = Math.Sqrt(q.X * q.X * 1.5 + q.Y * q.Y) - k;
                    h.Add((Math.Sqrt(l * l + q.Z * q.Z) - r + scale) * .72, 0); double an = Math.Atan2(q.Y, q.X), saw = Wave(an * 2.4) * .13; h.Add(Math.Max(Math.Abs(q.Z) - .012, Math.Max(l - r - saw, r * .5 - l)) * .7, 1);
                }
            return h;
        }, (p, n, m) =>
        {
            if (m == 1) return new(fin * (.75 + .4 * Wave((p.X - p.Y) * 12)), .2, 0, .7); if (m == 2) return new(belly); if (m == 3) return dark ? new(accent2, 0, 1) : new(Math.Abs(p.X - .575) < .010 ? ink * .3 : new C(1, .85, .35), 1);
            double under = p.X > -.35 ? Smooth(.02, .12, p.X - Mix(-.18, .10, Math.Clamp(p.Y - .4, 0, 1)) - .02) * Smooth(1.3, 1.15, p.Y) : 0; var c = C.Lerp(skin * (.75 + .5 * Wave(p.X * 9 + p.Y * 7) * Wave(p.Y * 9 - p.X * 7 + p.Z * 6)), belly * (.8 + .25 * Wave(p.Y * 11)), under); return new(c, .7);
        }, yaw: -.32, pitch: .08, dir: d));
        if (dark && to != null) { var e = to(new(.56, 1.40, -.11)); lamps.Add((e.X, e.Y, s * .03, accent, .6)); }
        var foam = Pick(white, C.Lerp(snowShade, snowLit, .4));
        foreach (var o in new[] { -.15, -.72, -1.65, -1.75, -2.55, -2.8, -3.45 }) for (int i = 0; i < 24; i++) Splat(x + d * s * (o * .95 + R(loc, -.2, .2)), y + R(loc, -.02, .06) * s, s * R(loc, .006, .026), foam, .45);
    }
    static readonly (double, double)[] crestN = { (-.42, .45), (-.37, .72), (-.28, .98), (-.12, 1.22) };

    void Lighthouse(int d)
    {
        double s = H * R(loc, .18, .24), w0 = style == "City" ? .25 : .12; var (x, y) = WaterSpot(w0, w0 + .16, s * .5);
        x = loc.Next(2) == 0 ? W * R(loc, .12, .25) : W * R(loc, .75, .88); if (tale == "storm") { s = Math.Min(H * .50, W * .72); x = W * .30; y = H * .84; } double lampY = y - s * 1.10;
        if (dark)
            for (int k = -1; k <= 1; k += 2)
            {
                double L = W * (tale == "storm" ? 1.25 : .6), a = .055 * k * d; int kk = k;
                Parallel.For(Math.Max(0, (int)(lampY - L * .16)), Math.Min(H, (int)(lampY + L * .16)), yy =>
                {
                    for (int xx = Math.Max(0, (int)(x - L)); xx < Math.Min(W, x + L); xx++)
                    {
                        double q = (xx - x) * kk; if (q < 0) continue; double t = Math.Min(1, q / L), w = s * .012 + q * .055, off = Math.Abs(yy - lampY + q * a) / w; if (off > 1) continue;
                        double b = Math.Pow(1 - off, 1.3) * Math.Pow(1 - t, 1.6) * .50 * (.7 + .6 * Fbm(xx / (H * .12), yy / (H * .05), ns + 143, 4)); var c = At(xx, yy); Set(yy * W + xx, c + new C(1, .84, .50) * (b * (1 - .6 * c.R)));
                    }
                });
            }
        var paint = Pick(white, new(.74, .62, .48)); var red = Pick(accent, new(.52, .15, .07)); var stone = Pick(C.Lerp(rockShade, rockLit, .45), new(.32, .23, .17)); int look = loc.Next(3);
        Afloat(y, s * 1.2, () => Sculpt(x, y, s, new(-.72, 0, -.45), new(.72, 1.27, .45), p =>
        {
            var h = new Hit(Math.Max(.05, p.Y - .27), 0); if (p.Y < .32) { double n = Fbm3(p * 5, ns + 12, 4), q = Math.Sqrt(p.X * p.X * .42 + p.Z * p.Z); h.Add((Math.Max(p.Y - .20, (q - .40 + p.Y * .85)) + (n - .5) * .20) * .55, 0); }
            h.Add(Drum(p, 0, 0, .10, 1.00, .115, .070), 1); h.Add(Math.Min(Drum(p, 0, 0, .985, 1.02, .115, .125), Drum(p, 0, 0, 1.0, 1.045, .055, .055)), 2);
            double r = Math.Sqrt(p.X * p.X + p.Z * p.Z), ry = p.Y - 1.075; h.Add(Math.Sqrt((r - .115) * (r - .115) + ry * ry) - .0045, 2); double an = Math.Round(Math.Atan2(p.Z, p.X) / .524) * .524; h.Add(Rod(p, new(Math.Cos(an) * .115, 1.0, Math.Sin(an) * .115), new(Math.Cos(an) * .115, 1.075, Math.Sin(an) * .115), .004, .004), 2);
            h.Add(Drum(p, 0, 0, 1.03, 1.14, .050, .050), 3); h.Add(Math.Min(Drum(p, 0, 0, 1.135, 1.205, .072, .012), Rod(p, new(0, 1.2, 0), new(0, 1.25, 0), .008, .004)), 4);
            V3 c = p - new V3(.27, .17, -.04); double sl = Math.Abs(c.Z) * .7 + (c.Y - .20) * .714; h.Add(Math.Max(Math.Max(Math.Abs(c.X) - .115, Math.Abs(c.Z) - .075), sl), 5); h.Add(Math.Max(Math.Abs(sl - .008) - .009, Math.Max(Math.Abs(c.X) - .13, Math.Abs(c.Z) - .10)), 4); return h;
        }, (p, n, m) =>
        {
            switch (m)
            {
                case 0: { double st = Fbm3(new(p.X * 6, p.Y * 22, p.Z * 6), ns + 13, 4); var c = stone * (.6 + .8 * st) * Mix(.55, 1, Smooth(.0, .05, p.Y)); return n.Y > .75 && p.Y > .13 ? new(C.Lerp(c, Pick(C.Lerp(veg, white, .2), new(.26, .20, .10)), .7)) : new(c, p.Y < .05 ? .6 : .05); }
                case 1:
                {
                    double an = Math.Atan2(p.Z, p.X); bool win = Math.Abs(an + 1.75) < .10 && (Math.Abs(p.Y - .42) < .025 || Math.Abs(p.Y - .70) < .022), door = Math.Abs(an + 1.25) < .28 && p.Y < .28; if (win) return dark ? new(accent2, 0, 1) : new(ink, .9); if (door) return new(Pick(ink * 1.6, new(.25, .12, .06)));
                    bool band_ = look == 0 ? Wave((p.Y - .1) * 3.35) > .5 : look == 1 ? p.Y > .74 || p.Y < .34 : Wave(an / 6.283 * 1 + p.Y * 2.6) > .5; return new((band_ ? red : paint) * (.94 + .10 * Value3(p * 20, 14)), .25);
                }
                case 2: return new(Pick(ink * 1.4, new(.2, .13, .09)), .4);
                case 3: return new(Wave(Math.Atan2(p.Z, p.X) * 4 / Math.PI) > .9 ? new C(.3, .2, .12) : new C(1, .93, .68), .5, dark ? 1 : .55);
                case 4: return new(red, .3);
                default: return Math.Abs(p.Y - .25) < .03 && Wave((p.X - .27) * 8 + .5) > .55 && Math.Abs(p.X - .27) < .1 && p.Z < 0 ? dark ? new(accent2, 0, 1) : new(ink, .8) : new(paint);
            }
        }, yaw: -.15, pitch: .09, dir: d));
        var foam = Pick(white, snowLit); for (int i = 0; i < 240; i++) { double a = R(loc, -1, 1); Splat(x + a * s * .64, y + s * (.03 * (1 - a * a) + R(loc, -.012, .02)), s * R(loc, .004, .012), foam, .4); }
        if (dark) { Splat(x, lampY, s * .05, new(1, .92, .7), 1); Splat(x, lampY, s * .25, accent, .30); }
    }

    // ---- wonders ----

    void SkyIsland(double u)
    {
        double s = 150 * u; var (x, y) = SkySpot(s, .3, .55); double far = .12; var r = new Random(ns + 5); bool snow = winter > .72 && style != "Islands"; int d = lx > 0 ? 1 : -1; int leafy = r.Next(2);
        double Top(double a, double b) => .055 + .13 * (Fbm(a * 1.6 + 5, b * 1.6 + 5, ns + 6, 3) - .4) * Smooth(1, .4, Math.Sqrt(a * a + b * b));
        V3 house = new(-.02, Top(-.02, -.02) - .012, -.05); var trees = new List<(V3 P, double H)>();
        for (int i = 0; i < 60 && trees.Count < 15; i++) { double a = R(r, 0, 6.28), q = R(r, .32, .84), tx = Math.Cos(a) * q, tz = Math.Sin(a) * q; if (tz < 0 && Math.Abs(tx) < .34 || tx > .42 && tz < 0 || trees.Any(t => (t.P - new V3(tx, t.P.Y, tz)).Len < .13)) continue; trees.Add((new(tx, Top(tx, tz) - .01, tz), R(r, .20, .38))); }
        var grass = Pick(C.Lerp(veg, new(.52, .80, .50), .62), new(.34, .26, .12)); var rock = Pick(C.Lerp(rockLit, new(.72, .62, .58), .45), new(.42, .29, .20)); var needles = Pick(C.Lerp(veg, new(.20, .48, .34), .4), new(.20, .15, .08)); var roof = Pick(accent * .82, new(.40, .20, .11));
        var to = Sculpt(x, y, s, new(-1.08, -1.05, -1.08), new(1.08, .62, 1.08), p =>
        {
            double q = Math.Sqrt(p.X * p.X + p.Z * p.Z), an = Math.Atan2(p.Z, p.X), rim = 1 - .16 * Fbm(Math.Cos(an) * 1.7 + 9, Math.Sin(an) * 1.7 + 9, ns + 7, 3), t = Math.Clamp(q / rim, 0, 1);
            double drop = .92 * Math.Pow(1 - t, .75) * (.55 + .75 * Fbm(p.X * 2.6 + 3, p.Z * 2.6 + 3, ns + 8, 2)) + .05, rough_ = p.Y < 0 ? (Fbm3(new(p.X * 5, p.Y * 2.2, p.Z * 5), ns + 9, 4) - .5) * .22 : 0;
            var h = new Hit(Math.Max(Math.Max(p.Y - Top(p.X, p.Z), -(p.Y + drop) + rough_), q - rim + rough_ * .5) * .50, p.Y > Top(p.X, p.Z) - .045 ? 0 : 1);
            if (p.Y <= -.05) h.Add(Math.Max(.05, -p.Y), 2);
            else
            {
                var c = (p - house) * (1 / .27); if (c.Len < 1.6) { var ch = CabinMap(c.Yaw(.5), snow); h.Add(ch.D * .27, 10 + ch.M); }
                foreach (var (tp, th) in trees)
                {
                    double a = p.X - tp.X, b = p.Z - tp.Z, k = a * a + b * b; if (k > .03) { h.Add(Math.Sqrt(k) - .11, 2); continue; }
                    double v = (p.Y - tp.Y) / th; h.Add(Drum(p, tp.X, tp.Z, tp.Y, tp.Y + th * .3, .012, .010), 3); if (leafy == 1) { h.Add(Egg(p, new(tp.X, tp.Y + th * .62, tp.Z), new(th * .30, th * .36, th * .30)) + (Value3(p * 34, 31) - .5) * .035, 2); continue; }
                    double tier = v * 5 % 1; h.Add(Math.Max(Math.Sqrt(k) - th * .30 * (1.04 - v) * (1.05 - .50 * tier) + (Value3(p * 60, 30) - .5) * .02, Math.Max(tp.Y + th * .16 - p.Y, p.Y - tp.Y - th)) * .55, 2);
                }
            }
            return h;
        }, (p, n, m) =>
        {
            if (m >= 10) return CabinSkin(((p - house) * (1 / .27)).Yaw(.5), n.Yaw(.5), m - 10, roof); if (m == 3) return new(Wood * .8);
            if (m == 2) return new(C.Lerp(needles * (.75 + .5 * Value3(p * 40, 32)), Pick(white, new(.8, .68, .5)), snow ? Smooth(.2, .6, n.Y) * .8 : 0));
            if (m == 0) { var g = grass * (.72 + .55 * Fbm3(p * 16, ns + 10, 3)); double path = Math.Abs(p.X - house.X - .10 * Math.Sin(p.Z * 9)) + (p.Z > -.12 ? 1 : 0); g = C.Lerp(g, Pick(new(.90, .82, .70), new(.42, .32, .2)), Smooth(.045, .02, path) * .8); return new(snow ? C.Lerp(g, Pick(white, new(.8, .68, .5)), Smooth(.3, .6, n.Y) * .9) : g); }
            double st = Fbm3(new(p.X * 3, p.Y * 15, p.Z * 3), ns + 11, 4); return new(rock * (.55 + .85 * st) * Mix(.7, 1, Smooth(-.9, 0, p.Y)));
        }, yaw: .2, pitch: .17, dir: d, haze: far);
        // a waterfall off the edge, breaking into spray
        var a0 = to(new(.62, .02, -.70)); double fw = s * .040;
        for (int i = 0; i < 1500; i++) { double t = Math.Pow(loc.NextDouble(), .8), w = fw * (1 + 1.6 * t); double px_ = a0.X + (loc.NextDouble() + loc.NextDouble() - 1) * w + s * .05 * t * d, py = a0.Y + s * 1.15 * t; Splat(px_, py, s * (.004 + .016 * t * t), Pick(white, snowLit), (dark ? .20 : .30) * (1 - t)); }
        for (int i = 0; i < 40; i++) { double t = R(loc, .55, 1.1); Splat(a0.X + R(loc, -1, 1) * s * .10 * t + s * .05 * d, a0.Y + s * 1.1 * t, s * .06, Pick(white, cloud), .05); }
        var ch0 = to(house + new V3(-.27, 1.06, .13).Yaw(-.5) * .27); Smoke(ch0.X, ch0.Y, s * .22);
        if (dark) foreach (var q in new[] { -.28, .28 }) { var p = to(house + new V3(q, .27, -.36).Yaw(-.5) * .27); lamps.Add((p.X, p.Y, s * .022, accent, .5)); }
    }

    void Dragon(double u, int d)
    {
        double s = Math.Min(150 * u, W * .2); var (x, y) = SkySpot(s * 1.8, .30, .6); y = Math.Max(y, s * 1.55); x = Math.Clamp(x, Math.Min(s * 2.1, W * .5), Math.Max(W - s * 2.1, W * .5));
        var hide = loc.Next(3) switch { 0 => Pick(C.Lerp(ink, rockShade, .8) * 1.3, new(.34, .20, .13)), 1 => Pick(C.Lerp(accent, ink, .35), new(.45, .15, .08)), _ => Pick(C.Lerp(veg, ink, .2) * 1.3, new(.28, .21, .10)) }; var skin = Pick(C.Lerp(accent, accent2, .15), new(.66, .30, .13)); var belly = Pick(C.Lerp(accent2, sandShade, .3), new(.62, .44, .26)); double f = R(loc, .55, 1.0);
        V3[] b0 = { new(-2.15, .05, .10), new(-1.70, -.12, -.10), new(-1.2, -.16, -.12), new(-.70, -.05, 0), new(-.20, .02, 0), new(.32, .06, 0), new(.72, .24, 0), new(.98, .50, 0) }; double[] r0 = { .012, .035, .065, .12, .20, .205, .11, .085 };
        V3 sh = new(.30, .16, .12), el = new(.16, .16 + .42 * f, .55), wr = new(.42, .14 + .72 * f, 1.0), t1 = new(-.10, .10 + .98 * f, 1.95), t2 = new(-.62, .10 + .62 * f, 1.62), t3 = new(-.86, .08 + .34 * f, 1.02), rt = new(-.55, .02, .14);
        V3 m1 = (t1 + t2) * .5 + (wr - (t1 + t2) * .5) * .24, m2 = (t2 + t3) * .5 + (wr - (t2 + t3) * .5) * .24, m3 = (t3 + rt) * .5 + (el - (t3 + rt) * .5) * .28;
        (V3 A, V3 B, V3 C)[] web = { (wr, t1, m1), (wr, m1, t2), (wr, t2, m2), (wr, m2, t3), (el, wr, t3), (el, t3, m3), (sh, el, m3), (sh, m3, rt) };
        var to = Sculpt(x, y, s, new(-2.4, -.62, -2.0), new(1.55, 1.45, 2.0), p =>
        {
            var h = new Hit(9, 0); var q = p.Twin;
            if (Math.Abs(p.Z) >= .55) h.Add(Math.Abs(p.Z) - .35, 0);
            else
            {
                double b = 9; for (int i = 0; i < 7; i++) b = Melt(b, Rod(p, b0[i], b0[i + 1], r0[i], r0[i + 1]), .10);
                double hd = Melt(Egg(p, new(1.08, .53, 0), new(.15, .10, .10)), Rod(p, new(1.14, .52, 0), new(1.40, .44, 0), .068, .042), .06); hd = Math.Min(hd, Rod(p, new(1.08, .46, 0), new(1.34, .345, 0), .045, .022)); b = Melt(b, hd, .06);
                b = Melt(b, Rod(q, new(.30, -.02, .10), new(.42, -.26, .15), .075, .045), .05); b = Math.Min(b, Rod(q, new(.42, -.26, .15), new(.24, -.40, .15), .04, .02)); b = Melt(b, Rod(q, new(-.32, -.02, .12), new(-.26, -.30, .17), .11, .055), .05); b = Math.Min(b, Rod(q, new(-.26, -.30, .17), new(-.52, -.44, .17), .05, .022));
                h.Add((b + .008 * Wave(p.X * 13 + p.Y * 9) * Wave(p.Y * 13 - p.X * 9 + p.Z * 8)) * .85, 0);
                h.Add(Math.Min(Rod(q, new(1.02, .60, .05), new(.72, .76, .13), .032, .005), Rod(q, new(1.02, .52, .08), new(.84, .56, .17), .022, .004)), 2); h.Add(Egg(q, new(1.15, .565, .078), new(.030, .022, .02)), 3);
                if (p.X < .85) { double k = Math.Clamp(Math.Round((p.X + 1.8) / .19), 0, 13), cx = -1.8 + k * .19, cy = 0, z = 0; for (int i = 0; i < 7; i++) if (cx >= b0[i].X && cx <= b0[i + 1].X) { double f0 = (cx - b0[i].X) / (b0[i + 1].X - b0[i].X); cy = Mix(b0[i].Y + r0[i], b0[i + 1].Y + r0[i + 1], f0) - .012; z = Mix(b0[i].Z, b0[i + 1].Z, f0); } h.Add(Sheet(p, new(cx + .07, cy, z), new(cx - .07, cy, z), new(cx - .12, cy + .12, z), .010), 2); }
                h.Add(Math.Min(Sheet(p, b0[0], new(-2.38, .26, .10), new(-2.02, .02, .08), .012), Sheet(p, b0[0], new(-2.36, -.14, .10), new(-2.02, .02, .08), .012)), 1);
            }
            double w = 9; foreach (var (a, b1, c) in web) w = Math.Min(w, Sheet(q, a, b1, c, .006)); h.Add(w, 1);
            h.Add(Math.Min(Math.Min(Rod(q, sh, el, .055, .038), Rod(q, el, wr, .038, .03)), Math.Min(Math.Min(Rod(q, wr, t1, .024, .006), Rod(q, wr, t2, .020, .006)), Math.Min(Rod(q, wr, t3, .020, .006), Rod(q, wr, wr + new V3(.14, .08, .02), .022, .004)))), 4); return h;
        }, (p, n, m) =>
        {
            if (m == 1) return new(skin * (.72 + .40 * Fbm3(p * 5, 41, 3)), .15, 0, .9); if (m == 2) return new(belly); if (m == 3) return new(accent2, 1, dark ? 1 : .5);
            double sc = Wave(p.X * 13 + p.Y * 9) * Wave(p.Y * 13 - p.X * 9 + p.Z * 8), un = m == 0 ? Smooth(-.45, -.8, n.Y) : 0; return new(C.Lerp(hide * (.70 + .55 * sc), belly * (.78 + .3 * Wave(p.X * 12)), un), .5);
        }, yaw: R(loc, -.62, -.42), pitch: -.22, dir: d, roll: .06, haze: .06, lights: dark ? new[] { (new V3(1.75, .45, -.1), new C(1.6, .75, .25), .8) } : null);
        var m0 = to(new(1.42, .40, 0)); var m9 = to(new(2.4, .25, 0)); double fx = m9.X - m0.X, fy = m9.Y - m0.Y;
        if (dark || loc.Next(2) == 0)
            for (int i = 0; i < 260; i++) { double t = Math.Pow(loc.NextDouble(), .8), sp = .11 * t, a = R(loc, -1, 1); Splat(m0.X + fx * t - fy * a * sp * 1.2, m0.Y + fy * t + fx * a * sp * 1.2 - s * .10 * t * t, s * (.010 + .060 * t * loc.NextDouble()), C.Lerp(new(1, .88, .50), new(1, .30, .06), t * .8 + Math.Abs(a) * .3), (dark ? .22 : .30) * (1 - t)); }
    }

    // ---- the giant, a walking hill of stone ----

    void BehindGround()
    {
        if (find != "giant") return;
        // stands behind a hill far away; the hills in front hide its legs
        bool open = style is "Dunes" or "Far world"; double zg = open ? 11 : 14, foot = Yh + camH / zg * F * .6, h = Math.Min(H, W * 1.15) * (open ? R(place, .38, .46) : R(place, .52, .62)), x = R(loc, .22, .78) * W;
        foot = Math.Min(foot, Yh + H * .03); h = Math.Min(h, foot * .90); Giant(x, foot, h, dark ? .10 : .20, k => z1[k] > 0 && z1[k] < zg);
    }
    void Giant(double x, double y, double h, double haze, Func<int, bool>? hidden)
    {
        int d = variant > .5 ? 1 : -1; var stone = Pick(C.Lerp(C.Lerp(rockLit, new(.74, .66, .62), .4), rockShade, .48), new(.44, .31, .22)); var moss = Pick(C.Lerp(veg, rockLit, .25), new(.26, .20, .10)); bool snow = winter > .7 && !(style is "Dunes" or "Far world" or "Canyon");
        var to = Sculpt(x, y, h, new(-.42, 0, -.36), new(.46, 1.06, .36), p =>
        {
            double b = Melt(Rod(p, new(-.02, .50, 0), new(.03, .70, 0), .125, .165), Rod(p, new(.02, .74, -.12), new(.02, .74, .12), .105, .105), .08);   // hips to shoulders
            b = Melt(b, Rod(p, new(.05, .82, 0), new(.10, .90, 0), .06, .07), .05); double hd = Math.Max(Egg(p, new(.115, .925, 0), new(.085, .092, .078)), -Rod(p.Twin, new(.19, .935, .035), new(.21, .935, .035), .017, .017)); b = Melt(b, hd, .02); b = Melt(b, Rod(p.Twin, new(.175, .965, .06), new(.185, .955, 0), .022, .026), .02);   // heavy brow
            // long arms, swinging against the legs
            b = Melt(b, Rod(p, new(.02, .76, -.19), new(-.10, .56, -.24), .070, .055), .05); b = Melt(b, Rod(p, new(-.10, .56, -.24), new(-.07, .33, -.22), .058, .062), .03); b = Melt(b, Egg(p, new(-.06, .285, -.215), new(.06, .065, .05)), .03);
            b = Melt(b, Rod(p, new(.02, .76, .19), new(.12, .57, .24), .070, .055), .05); b = Melt(b, Rod(p, new(.12, .57, .24), new(.24, .38, .22), .058, .062), .03); b = Melt(b, Egg(p, new(.265, .34, .215), new(.06, .06, .05)), .03);
            b = Melt(b, Rod(p, new(.02, .47, -.08), new(.16, .27, -.09), .092, .070), .05); b = Melt(b, Rod(p, new(.16, .27, -.09), new(.17, .02, -.09), .070, .080), .03); b = Melt(b, Rod(p, new(-.03, .47, .08), new(-.08, .25, .09), .092, .070), .05); b = Melt(b, Rod(p, new(-.08, .25, .09), new(-.22, .03, .09), .068, .078), .03);
            double cr = Fbm3(p * 9, ns + 21, 4); return new((b + (cr - .5) * .055 + .014 * Smooth(.06, 0, Math.Abs(Fbm3(p * 6, ns + 22, 3) - .5))) * .62, 0);   // boulders and cracks
        }, (p, n, m) =>
        {
            double st = Fbm3(new(p.X * 6, p.Y * 20, p.Z * 6), ns + 23, 4), g = Smooth(.15, .6, n.Y + (Fbm3(p * 14, ns + 24, 3) - .5) * .8); var c = stone * (.62 + .75 * st); c = C.Lerp(c, snow ? Pick(white, new(.8, .68, .54)) : moss, g * (style is "Dunes" or "Far world" ? .25 : .85)); return new(c);
        }, yaw: -.62, pitch: -.10, dir: d, haze: haze, hazeFoot: dark ? .5 : style == "Misty ridges" ? .5 : .75, hidden: hidden);
        foreach (var z in new[] { -.035, .035 }) { var e = to(new(.198, .935, z)); lamps.Add((e.X, e.Y, h * .0045, dark ? accent2 : new C(1, .95, .80), dark ? 1 : .8)); }
        Lamps();
    }
}
