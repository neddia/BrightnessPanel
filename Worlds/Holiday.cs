#nullable disable
using V = System.Numerics.Vector3; using M4 = System.Numerics.Matrix4x4; using static Brightness.Worlds.Fn;
namespace Brightness.Worlds;

/// <summary>A day with rules of its own: things that belong to it, its colors, and what people do with whatever else is there.</summary>
sealed class Feast
{
    public string Name; public string[] Things, Places; public float Own = .65f; public bool Snowy; public string Sky = "";   // Sky: what is up there at night
    static readonly string[] open = "meadow snow islands beach fields valley mirror clouds dunes moor terraces".Split(' ');
    static readonly Feast christmas = new() { Name = "Christmas", Things = "christmastree present bauble candycane snowman snowglobe star sleigh gingerbread bell".Split(' '), Places = "snow forest valley meadow terraces islands moor clouds".Split(' '), Own = .72f, Snowy = true },
        eve = new() { Name = "Christmas Eve", Things = christmas.Things, Places = christmas.Places, Own = .72f, Snowy = true, Sky = "sleigh" },
        halloween = new() { Name = "Halloween", Things = "pumpkin pumpkin ghost witchhat skull cat skeleton hand octopus tree head".Split(' '), Places = "moor forest meadow fields valley canyon terraces islands".Split(' '), Own = .9f, Sky = "witch" },
        valentine = new() { Name = "Valentine's Day", Things = "heart heart present balloon cup key".Split(' '), Places = open, Own = .75f },
        easter = new() { Name = "Easter", Things = "egg egg egg cup boot duck".Split(' '), Places = "meadow fields terraces islands valley forest".Split(' '), Own = .8f },
        july = new() { Name = "Independence Day", Things = "star tophat balloon bell boot lighthouse gramophone boat".Split(' '), Places = open, Own = .7f, Sky = "fireworks" },
        newYear = new() { Name = "New Year", Things = "clock clock star bottle bell cup tophat balloon".Split(' '), Places = open, Own = .7f, Sky = "fireworks" },
        thanksgiving = new() { Name = "Thanksgiving", Things = "pumpkin pumpkin teapot cup chair tree mushroom gramophone".Split(' '), Places = "fields forest meadow moor valley terraces".Split(' '), Own = .8f },
        meteors = new() { Name = "Meteor shower", Things = Array.Empty<string>(), Places = open, Own = 0, Sky = "meteors" };

    static DateTime Easter(int y) { int a = y % 19, b = y / 100, c = y % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451, n = h + l - 7 * m + 114; return new(y, n / 31, n % 31 + 1); }
    public static Feast On(DateTime d) => (d.Month, d.Day) switch
    {
        (12, 24) => eve, (12, 25) => christmas, (10, 31) => halloween, (2, 14) => valentine, (7, 4) => july, (12, 31) or (1, 1) => newYear,
        // nights the real showers peak
        (1, 3) or (4, 22) or (5, 5) or (8, 11) or (8, 12) or (8, 13) or (10, 21) or (11, 17) or (12, 13) or (12, 14) => d.Date == Easter(d.Year) ? easter : meteors,
        _ => d.Date == Easter(d.Year) ? easter : d.Month == 11 && d.DayOfWeek == DayOfWeek.Thursday && d.Day is >= 22 and <= 28 ? thanksgiving : null
    };
}

static partial class Things
{
    static float Tri2(float x, float y, float w, float h) => Math.Max(-y, (y - h) * w / MathF.Sqrt(w * w + h * h) + Math.Abs(x) * h / MathF.Sqrt(w * w + h * h));   // a triangle standing on y = 0
    static float Heart2(float x, float y) { x = Math.Abs(x); if (x + y > 1) return MathF.Sqrt((x - .25f) * (x - .25f) + (y - .75f) * (y - .75f)) - .35355f; float m = .5f * Math.Max(x + y, 0), a = x * x + (y - 1) * (y - 1), b = (x - m) * (x - m) + (y - m) * (y - m); return MathF.Sqrt(Math.Min(a, b)) * Math.Sign(x - y); }
    static float Star2(float x, float y, float r, float rf) { const float ax = .809017f, ay = -.587785f; x = Math.Abs(x); float d = Math.Max(x * ax + y * ay, 0); x -= 2 * d * ax; y -= 2 * d * ay; d = Math.Max(-x * ax + y * ay, 0); x += 2 * d * ax; y -= 2 * d * ay; x = Math.Abs(x); y -= r; float bx = rf * -ay, by = rf * ax - 1, h = Cl((x * bx + y * by) / (bx * bx + by * by), 0, r); float ex = x - bx * h, ey = y - by * h; return MathF.Sqrt(ex * ex + ey * ey) * Math.Sign(y * bx - x * by); }
    /// <summary>A flat shape made plump.</summary>
    static float Plump(float d2, float z, float r) { float q = d2 + r; return MathF.Sqrt(MathF.Pow(Math.Max(q, 0), 2) + z * z) - r + Math.Min(Math.Max(q, Math.Abs(z) - r), 0) * 0; }

    static Shape Festive(string name, Rnd r, Pal c)
    {
        Mat main = new(K.Plain, c.Main, gloss: .5f), pale = new(K.Plain, c.Pale, gloss: .4f), trim = new(K.Plain, c.Trim, gloss: .5f), dark = new(K.Plain, c.Dark, gloss: .3f), wood = new(K.Wood, c.Wood, gloss: .15f), gold = new(K.Metal, c.Gold, gloss: .8f), glow = new(K.Lamp, c.Lamp, emit: 1), white = new(K.Plain, Lin(V3(.97f, .97f, .96f)), gloss: .15f), coal = new(K.Plain, Lin(V3(.10f, .10f, .11f)), gloss: .4f); V red = Hsv(356, .80f, .84f), green = Hsv(142, .66f, .48f), orange = Hsv(r.R(20, 30), .84f, .95f);
        float a = r.F(), b = r.F(); int n0 = r.I(1000);
        switch (name)
        {
            case "pumpkin":
            {
                float wd = Mix(.44f, .56f, a), ht = Mix(.33f, .40f, b); bool face = c.Carved; int mouth = r.I(2);
                return S(name, V3(-wd - .04f, 0, -wd - .04f), V3(wd + .04f, 1.0f, wd + .04f), "hollow old round" + (face ? " lit" : ""), new[] { new Mat(K.Plain, orange, gloss: .35f), new Mat(K.Wood, Hsv(95, .45f, .42f)), new Mat(K.Lamp, V3(1.7f, .80f, .20f), emit: 1) }, p =>
                {
                    float an = MathF.Atan2(p.Z, p.X), rr = MathF.Sqrt(p.X * p.X + p.Z * p.Z), rib = .045f * MathF.Pow(1 - Math.Abs(MathF.Cos(an * 5.5f)), 2.2f), dip = .10f * MathF.Exp(-rr * rr * 26);
                    float o = Sd.Egg(V3(p.X, p.Y + (p.Y > ht ? dip : -dip * .5f), p.Z), V3(0, ht, 0), V3(wd, ht, wd)) + rib * Sm(0, .2f, rr); var h = new D(o * .85f);
                    if (face)
                    {
                        float inn = o + .055f, x = p.X, y = p.Y, ax = Math.Abs(x); float eye = Tri2(ax - .18f, y - ht - .05f, .105f, .16f), nose = Tri2(x, y - ht - .035f, .05f, .08f), my = y - ht * .56f - x * x * .85f, m = Math.Max(Math.Abs(my) - .062f, ax - .29f); float tooth = Math.Max(Math.Abs(ax - .09f) - .035f, mouth == 0 ? -my : my); m = Math.Max(m, -tooth);
                        float cut = Math.Max(Math.Min(Math.Min(eye, nose), m), -p.Z); if (-inn > h.V) { h.V = -inn; h.S = 2; } if (-cut > h.V) { h.V = -cut; h.S = o > -.03f ? 0 : 2; }
                    }
                    h.Add(Sd.Chain(p, new[] { V3(0, ht * 1.72f, 0), V3(.01f, ht * 2 + .06f, 0), V3(.10f * (a - .5f) * 2, ht * 2 + .17f, .02f) }, new[] { .060f, .036f, .040f }), 1); return h;
                });
            }
            case "heart": return S(name, V3(-.62f, 0, -.22f), V3(.62f, 1.13f, .22f), "alive round light soft", new[] { r.P(.7f) ? new Mat(K.Plain, c.Main, gloss: .8f) : new Mat(K.Metal, c.Main, gloss: .8f) }, p => new D(Plump(Heart2(p.X, p.Y), p.Z, .20f) * .8f));
            case "star": return S(name, V3(-.53f, 0, -.16f), V3(.53f, 1.02f, .16f), "lit light", new[] { r.P(.5f) ? new Mat(K.Lamp, V3(1.6f, 1.18f, .42f), emit: .9f) : gold }, p => { float d = Star2(p.X, p.Y - .46f, .54f, .46f), th = Math.Max(.008f, -d * .62f); return new D(Math.Max(d, Math.Abs(p.Z) - th) * .7f); });
            case "egg":
            {
                V p1 = Hsv(r.R(0, 360), r.R(.28f, .45f), .97f), p2 = Hsv(r.R(0, 360), r.R(.35f, .55f), .92f); K k = r.Of(K.Stripe, K.Check, K.Willow, K.Tile, K.Stripe); int bands = r.I(3, 6); bool banded = r.P(.5f);
                return S(name, V3(-.40f, 0, -.40f), V3(.40f, 1.02f, .40f), "round hollow fragile", new[] { new Mat(banded ? K.Plain : k, p1, p2, .6f, 0, r.R(.6f, 1.1f)), new Mat(K.Plain, p2, gloss: .6f), new Mat(K.Plain, Lin(V3(.99f, .96f, .88f)), gloss: .6f) }, p => { float w = .385f * (1 - .24f * (p.Y - .45f)); var h = new D(Sd.Egg(p, V3(0, .5f, 0), V3(w, .5f, w)) * .9f); if (banded) { float an = MathF.Atan2(p.Z, p.X), y = p.Y * bands + .10f * MathF.Sin(an * 12); int i = (int)MathF.Floor(y); h.S = (i & 1) == 0 ? 0 : (i & 2) == 0 ? 1 : 2; } return h; });
            }
            case "present":
            {
                V wrap = r.Of(c.Main, c.Trim, c.Pale), rib = wrap == c.Pale ? c.Main : r.P(.5f) ? c.Pale : c.Gold; float w = Mix(.30f, .46f, a), d = Mix(.30f, .42f, b); var mm = r.P(.45f) ? new Mat(K.Plain, wrap, gloss: .5f) : new Mat(r.P(.5f) ? K.Stripe : K.Check, wrap, Mix(wrap, V.One, .65f), .5f, 0, .8f);
                return S(name, V3(-w - .04f, 0, -d - .04f), V3(w + .04f, 1.02f, d + .04f), "hollow flat home", new[] { mm, new Mat(K.Plain, rib, gloss: .7f) }, p => { var h = new D(Sd.Box(p, V3(0, .32f, 0), V3(w, .32f, d))); h.Add(Sd.Box(p, V3(0, .66f, 0), V3(w + .025f, .075f, d + .025f)), 0); float q = Math.Min(Sd.Box(p, V3(0, .37f, 0), V3(.055f, .378f, d + .034f), .004f), Sd.Box(p, V3(0, .37f, 0), V3(w + .034f, .378f, .055f), .004f)); h.Add(q, 1); V s = V3(Math.Abs(p.X), p.Y, p.Z), o = Sd.RotZ(s - V3(.03f, .75f, 0), -.55f); float lp = Math.Max(Math.Abs(MathF.Sqrt(MathF.Pow((o.X - .13f) / 1.35f, 2) + o.Y * o.Y) - .085f) - .014f, Math.Abs(p.Z) - .055f); h.Add(lp * .8f, 1); h.Add(Sd.Egg(p, V3(0, .77f, 0), V3(.06f, .05f, .065f)), 1); return h; });
            }
            case "candycane": return S(name, V3(-.09f, 0, -.09f), V3(.45f, 1.03f, .09f), "long tall hang", new[] { new Mat(K.Stripe, red, Lin(V3(.98f, .97f, .95f)), .7f, 0, .75f) }, p => { float d = Sd.Rod(p, V3(0, .04f, 0), V3(0, .76f, 0), .072f, .072f); V o = p - V3(.18f, .76f, 0); if (o.Y > 0) d = Math.Min(d, Sd.Ring(o, default, .18f, .072f)); else d = Math.Min(d, Sd.Rod(p, V3(.36f, .76f, 0), V3(.36f, .66f, 0), .072f, .072f)); return new D(d); });
            case "snowman": return S(name, V3(-.42f, 0, -.32f), V3(.42f, 1.14f, .38f), "alive round body", new[] { white, coal, new Mat(K.Plain, orange), main, wood }, p => { float d = Melt(Sd.Ball(p, V3(0, .24f, 0), .27f), Sd.Ball(p, V3(0, .57f, 0), .195f), .04f); d = Melt(d, Sd.Ball(p, V3(0, .83f, 0), .145f), .03f); var h = new D(Math.Max(d, -p.Y)); V s = V3(Math.Abs(p.X), p.Y, p.Z); h.Add(Sd.Ball(s, V3(.05f, .86f, .132f), .018f), 1); for (int i = 0; i < 3; i++) h.Add(Sd.Ball(p, V3(0, .50f + i * .075f, .185f - .012f * Math.Abs(i - 1)), .018f), 1); h.Add(Sd.Rod(p, V3(0, .82f, .13f), V3(.01f, .81f, .30f), .026f, .006f), 2); h.Add(Sd.RingY(p, V3(0, .705f, 0), .135f, .034f), 3); h.Add(Sd.Box(Sd.RotZ(p - V3(.08f, .60f, .175f), .15f), default, V3(.034f, .10f, .016f)), 3); h.Add(Sd.Drum(p, V3(0, .95f, 0), .165f, .010f), 1); h.Add(Sd.Drum(p, V3(0, 1.03f, 0), .105f, .085f), 1); h.Add(Sd.Drum(p, V3(0, .975f, 0), .108f, .018f), 3); h.Add(Sd.Rod(s, V3(.17f, .60f, 0), V3(.38f, .74f, .02f), .013f, .009f), 4); h.Add(Sd.Rod(s, V3(.31f, .695f, .01f), V3(.36f, .82f, .04f), .008f, .006f), 4); return h; });
            case "bauble": { int k = r.I(4); var m = k == 0 ? new Mat(K.Metal, c.Main, gloss: .9f) : k == 1 ? new Mat(K.Stripe, c.Main, c.Pale, .8f, 0, .5f) : k == 2 ? new Mat(K.Plain, c.Main, gloss: .9f) : new Mat(K.Check, c.Main, c.Pale, .8f, 0, .7f); return S(name, V3(-.44f, 0, -.44f), V3(.44f, 1.05f, .44f), "round hollow fragile hang light", new[] { m, gold }, p => { var h = new D(Sd.Ball(p, V3(0, .42f, 0), .42f)); if (Math.Abs(p.Y - .42f) < .05f) h.S = 1; h.Add(Sd.Drum(p, V3(0, .86f, 0), .095f, .055f), 1); h.Add(Sd.Ring(p, V3(0, .97f, 0), .055f, .014f), 1); return h; }); }
            case "snowglobe": return S(name, V3(-.46f, 0, -.46f), V3(.46f, 1.06f, .46f), "hollow glass fragile round home", new[] { new Mat(K.Glass, V3(.92f, .96f, .98f), gloss: 1), wood, white, new Mat(K.Plain, green), main, new Mat(K.Lamp, c.Lamp, emit: 1), gold }, p =>
            {
                float bl = Sd.Ball(p, V3(0, .60f, 0), .43f); var h = new D(Math.Max(Math.Abs(bl) - .010f, .22f - p.Y)); float rr = MathF.Sqrt(p.X * p.X + p.Z * p.Z); h.Add(Sd.Drum(p, V3(0, .13f, 0), .40f - .06f * Sm(.05f, .2f, p.Y), .13f, .03f), 1); h.Add(Sd.RingY(p, V3(0, .235f, 0), .335f, .018f), 6);
                h.Add(Math.Max(Sd.Egg(p, V3(0, .24f, 0), V3(.40f, .13f, .40f)), bl + .03f), 2); for (int i = 0; i < 5; i++) { float an = i * 1.35f + a * 6, q = i == 0 ? .10f : .24f, s = i == 0 ? 1.5f : .8f; V o = p - V3(MathF.Cos(an) * q, .33f - q * .16f, MathF.Sin(an) * q); float or = MathF.Sqrt(o.X * o.X + o.Z * o.Z); for (int k = 0; k < 3; k++) { float y = o.Y / s - .03f - k * .055f; h.Add(Math.Max(or / s - (.075f - k * .016f) * Cl(1 - y / .085f), Math.Abs(y - .042f) - .042f) * s * .7f, 3); } }
                V hs = Sd.RotY(p - V3(-.10f, .35f, .12f), .5f); h.Add(Sd.Box(hs, V3(0, .03f, 0), V3(.065f, .045f, .05f), .004f), 4); h.Add(Math.Max(Math.Abs(hs.Z) - .06f, Math.Abs(hs.X) * .75f + (hs.Y - .135f) * .8f) * .8f + (hs.Y < .07f ? .07f - hs.Y : 0), 2); h.Add(Sd.Box(hs, V3(.025f, .035f, .05f), V3(.014f, .016f, .006f), .002f), 5); for (int i = 0; i < 34; i++) { float y = 1 - (i + .5f) / 17f, an = i * 2.4f, q = MathF.Sqrt(1 - y * y), l = .36f * MathF.Cbrt(Hash(i, 1, 1, n0)); V o = V3(0, .62f, 0) + V3(q * MathF.Cos(an), y, q * MathF.Sin(an)) * l; if (o.Y > .45f) h.Add((p - o).Length() - .0105f, 2); } return h;
            });
            case "sleigh": return S(name, V3(-.90f, 0, -.38f), V3(.98f, 1.0f, .38f), "vessel hollow open seat", new[] { main, gold, pale }, p => { V q = V3(p.X, p.Y, Math.Abs(p.Z)); var h = new D(Sd.Chain(q, new[] { V3(-.80f, .03f, .28f), V3(.55f, .03f, .28f), V3(.80f, .12f, .28f), V3(.90f, .30f, .28f), V3(.80f, .42f, .28f) }, new[] { .024f, .024f, .024f, .022f, .020f }), 1); foreach (float x in new[] { -.45f, .25f }) h.Add(Sd.Rod(q, V3(x, .03f, .28f), V3(x, .28f, .24f), .018f, .018f), 1); float top = p.X < -.35f ? Mix(.95f, .62f, Sm(-.75f, -.35f, p.X)) : Mix(.44f, .72f, Sm(.15f, .68f, p.X)); if (p.X >= -.35f && p.X < .15f) top = Mix(.62f, .44f, Sm(-.35f, -.10f, p.X)); float ends = Math.Max(p.X - .60f - .10f * Sm(.3f, .7f, p.Y), -p.X - .62f - .13f * Sm(.3f, .95f, p.Y)), bd = Math.Max(Math.Max(Math.Abs(p.Z) - .30f, p.Y - top), Math.Max(ends, .24f - p.Y)); float inn = Math.Max(Math.Max(Math.Abs(p.Z) - .265f, .32f - p.Y), ends + .035f); var bdy = Math.Max(bd, -inn) * .8f; h.Add(bdy, p.Y > top - .035f ? 1 : 0); h.Add(Sd.Box(p, V3(-.42f, .40f, 0), V3(.16f, .07f, .26f), .04f), 2); return h; });
            case "gingerbread": return S(name, V3(-.50f, 0, -.42f), V3(.50f, 1.04f, .46f), "home hollow flat", new[] { new Mat(K.Plain, Hsv(26, .58f, .66f), gloss: .1f), white, new Mat(K.Lamp, c.Lamp, emit: 1), new Mat(K.Plain, red, gloss: .8f), new Mat(K.Plain, green, gloss: .8f), new Mat(K.Plain, c.Gold, gloss: .8f) }, p =>
            {
                V q = V3(Math.Abs(p.X), p.Y, p.Z); var h = new D(Math.Max(Sd.Box(p, V3(0, .35f, 0), V3(.36f, .35f, .30f)), 0)); h.V = Sd.Box(p, V3(0, .27f, 0), V3(.36f, .27f, .30f)); float gab = Math.Max(Math.Abs(p.Z) - .30f, Math.Max(q.X * .73f + (p.Y - .88f) * .68f, .5f - p.Y)); h.Add(gab, 0); V o = Sd.RotZ(q - V3(0, .92f, 0), .75f); float roof = Sd.Box(o, V3(.27f, 0, 0), V3(.29f, .028f, .375f)); h.Add(roof, 1); h.Add(MathF.Max(Sd.Box(o, V3(.27f, .02f, 0), V3(.29f, .02f, .375f)), .012f - .02f * MathF.Sin(p.Z * 50)), 1);
                for (int i = 0; i < 4; i++) for (int k = 0; k < 5; k++) h.Add(Sd.Ball(o, V3(.08f + i * .135f, .045f, (k - 2) * .15f), .030f), 3 + (i + k) % 3); h.Add(Sd.Box(p, V3(0, .16f, .30f), V3(.085f, .16f, .018f), .01f), 3); h.Add(Sd.Ball(p, V3(.05f, .16f, .322f), .012f), 1); h.Add(Sd.Box(q, V3(.23f, .28f, .30f), V3(.060f, .070f, .012f), .004f), 2); float fr = Math.Max(Sd.Box(q, V3(.23f, .28f, .30f), V3(.076f, .086f, .018f), .006f), -Sd.Box(q, V3(.23f, .28f, .30f), V3(.056f, .066f, .05f), .002f)); h.Add(fr, 1); h.Add(Sd.Box(p, V3(.24f, .86f, -.10f), V3(.055f, .14f, .055f)), 0); h.Add(Sd.Box(p, V3(.24f, 1.0f, -.10f), V3(.07f, .025f, .07f), .02f), 1); return h;
            });
            case "christmastree":
            {
                var bs = new (V P, int S)[64]; int layers = 5; float Rad(float y) { float best = .02f; for (int k = 0; k < layers; k++) { float y0 = .13f + k * .155f, hh = .30f - k * .012f, t = (y - y0) / hh; if (t is >= 0 and <= 1) best = Math.Max(best, (.37f - k * .064f) * (1 - t)); } return best; } for (int i = 0; i < 64; i++) { float y = .15f + .70f * MathF.Pow((i + .5f) / 64, 1.15f), an = i * 2.4f; bs[i] = (V3(MathF.Cos(an) * (Rad(y) + .004f), y, MathF.Sin(an) * (Rad(y) + .004f)), 2 + i % 4); }
                return S(name, V3(-.40f, 0, -.40f), V3(.40f, 1.10f, .40f), "alive lit tall branch", new[] { new Mat(K.Leaf, green), wood, new Mat(K.Lamp, V3(1.7f, .28f, .15f), emit: 1), new Mat(K.Lamp, V3(1.7f, 1.1f, .40f), emit: 1), gold, new Mat(K.Plain, red, gloss: .9f), new Mat(K.Lamp, V3(1.7f, 1.25f, .45f), emit: 1) }, p => { float rr = MathF.Sqrt(p.X * p.X + p.Z * p.Z), an = MathF.Atan2(p.Z, p.X), jag = .018f * MathF.Sin(an * 13) + (Fbm(p * 22, 31, 2) - .5f) * .05f; var h = new D(1e9f); for (int k = 0; k < layers; k++) { float y0 = .13f + k * .155f, hh = .30f - k * .012f, R0 = .37f - k * .064f, t = (p.Y - y0) / hh; h.Add(Math.Max((rr + jag * (1 - Cl(t)) - R0 * (1 - t)) * .62f, y0 + .03f * (rr / R0) * -1 - p.Y + .02f), 0); } h.Add(Sd.Drum(p, V3(0, .08f, 0), .055f, .09f), 1); foreach (var (q, s) in bs) { float l = (p - q).Length(); h.Add(l - (s >= 4 ? .024f : .014f), s); } float st = Star2(p.X, p.Y - 1.0f, .085f, .46f); h.Add(Math.Max(st, Math.Abs(p.Z) - Math.Max(.006f, -st * .7f)) * .7f, 6); return h; });
            }
            case "ghost": return S(name, V3(-.42f, 0, -.36f), V3(.42f, 1.04f, .40f), "alive hollow light canopy body", new[] { new Mat(K.Plain, Lin(V3(.97f, .96f, .92f)), gloss: .1f, emit: .30f), coal }, p => { float an = MathF.Atan2(p.Z, p.X), rr = MathF.Sqrt(p.X * p.X + p.Z * p.Z), w = Sd.Turn(p.Y, 0f, .33f, .35f, .25f, .70f, .245f, .86f, .19f, .97f, .08f, 1.0f, .01f) + .030f * MathF.Sin(an * 8) * Sm(.5f, 0, p.Y); float d = Math.Max((rr - w) * .65f, p.Y - 1); d = Math.Max(d, -(p.Y - .04f - .035f * MathF.Sin(an * 8 + 1.6f))); d = Math.Max(d, -Math.Max((rr - w + .03f) * .65f, p.Y - .42f)); V q = V3(Math.Abs(p.X), p.Y, p.Z); d = Melt(d, Sd.Rod(q, V3(.20f, .60f, .05f), V3(.36f, .66f, .18f), .075f, .035f), .06f); var h = new D(d); h.Add(Sd.Egg(q, V3(.075f, .76f, .215f), V3(.034f, .058f, .03f)), 1); h.Add(Sd.Egg(p, V3(0, .62f, .235f), V3(.042f, .062f, .03f)), 1); return h; });
            case "witchhat": return S(name, V3(-.60f, 0, -.60f), V3(.60f, 1.02f, .60f), "hollow roof soft old", new[] { dark, r.P(.6f) ? new Mat(K.Plain, orange, gloss: .4f) : trim, gold }, p => { float bend = .20f * Sm(.35f, 1, p.Y) * (a > .5f ? 1 : -1), y = p.Y - .05f * MathF.Sin(MathF.Atan2(p.Z, p.X) * 2 + b * 6) * Sm(.2f, .6f, MathF.Sqrt(p.X * p.X + p.Z * p.Z)); V q = V3(p.X - bend, p.Y, p.Z); float rr = MathF.Sqrt(q.X * q.X + q.Z * q.Z), r0 = MathF.Sqrt(p.X * p.X + p.Z * p.Z), w = Sd.Turn(p.Y, .02f, .33f, .28f, .25f, .62f, .115f, 1f, .012f) + .014f * MathF.Sin(p.Y * 34); var h = new D(Math.Max((rr - w) * .6f, p.Y - 1)); h.Add(Math.Max((r0 - .57f) * .7f, Math.Abs(y - .04f) - .020f) * .8f, 0); if (h.V < .02f && p.Y is > .08f and < .20f) h.S = 1; h.Add(Math.Max(Sd.Box(p, V3(0, .14f, .31f), V3(.075f, .07f, .025f)), -Sd.Box(p, V3(0, .14f, .31f), V3(.045f, .04f, .06f))), 2); h.Cut(-p.Y); return h; });
            case "skull": return S(name, V3(-.40f, 0, -.44f), V3(.40f, 1.02f, .42f), "hollow old bones round stone cage", new[] { new Mat(K.Stone, Lin(V3(.93f, .89f, .79f)), scale: .5f), new Mat(K.Plain, Lin(V3(.12f, .08f, .06f))) }, p => { V q = V3(Math.Abs(p.X), p.Y, p.Z); float d = Sd.Egg(p, V3(0, .64f, -.04f), V3(.36f, .36f, .39f)); d = Melt(d, Sd.Box(p, V3(0, .36f, .16f), V3(.20f, .14f, .15f), .08f), .08f); d = Melt(d, Sd.Egg(q, V3(.22f, .46f, .20f), V3(.09f, .05f, .10f)), .04f); d = Melt(d, Sd.Box(p, V3(0, .10f, .13f), V3(.17f, .085f, .15f), .06f), .03f); var h = new D(d); float eye = Sd.Egg(q, V3(.145f, .57f, .33f), V3(.095f, .10f, .17f)), nose = Math.Max(Tri2(p.X, p.Y - .37f, .055f, .11f), .1f - p.Z), gap = Math.Max(Sd.Box(p, V3(0, .19f, .25f), V3(.15f, .012f, .12f), .004f), 0 - p.Z); float cut = Math.Min(Math.Min(eye, nose), gap); if (-cut > h.V) { h.V = -cut; h.S = 1; } if (p.Z > .15f && p.Y is > .13f and < .28f) h.V = Math.Max(h.V, -Sd.Box(V3((((p.X % .062f) + .093f) % .062f) - .031f, p.Y, p.Z), V3(0, .205f, .33f), V3(.0035f, .065f, .06f), .001f)); return h; });
        }
        return null;
    }
}

sealed partial class World
{
    public Feast Fest; public int Deal; public string Event = ""; bool White => PlaceName == "snow" || Fest?.Snowy == true || Twist == "snowy"; bool Is(string f) => Fest != null && Fest.Name.StartsWith(f); readonly List<(V P, float S)> firs = new();

    /// <summary>One of the things that belong to this day, dealt in turn so the monitors don't show the same one, or anything at all.</summary>
    string HeroName()
    {
        bool own = r.P(Fest?.Own ?? 0); int m = Things.Names.Length, card = (Day % 4000) * 2 + Deal * 7 + Tries * 11; r.I(m); if (!own || Fest.Things.Length == 0) { var z = new Rnd((ulong)(card / m) + 501); return Things.Names.OrderBy(_ => z.F()).ElementAt(card % m); }
        var q = new Rnd((ulong)(Deal / Fest.Things.Length) + 77); var l = Fest.Things.OrderBy(_ => q.F()).ToArray(); return l[(Deal + Tries * 5) % l.Length];
    }
    void FeastColors()
    {
        if (Fest == null) return; V red = Hsv(r.R(352, 364), r.R(.74f, .86f), r.R(.76f, .90f)), green = Hsv(r.R(132, 158), r.R(.52f, .70f), r.R(.42f, .58f)), cream = Hsv(42, .06f, .98f); bool flip = r.P(.35f); float h = r.R(0, 360);
        if (Is("Christmas")) { C.Main = flip ? green : red; C.Trim = flip ? red : green; C.Pale = cream; }
        else if (Is("Halloween")) { C.Main = Hsv(r.R(18, 28), .86f, .94f); C.Trim = Night || flip ? Hsv(98, .62f, .62f) : Hsv(276, .52f, .58f); C.Dark = Hsv(280, .25f, .13f); C.Carved = true; }
        else if (Is("Valentine")) { C.Main = Hsv(flip ? 338 : 354, flip ? .52f : .78f, .92f); C.Trim = Hsv(346, .30f, .98f); C.Pale = Hsv(350, .08f, .99f); }
        else if (Is("Easter")) { C.Main = Hsv(h, .38f, .96f); C.Trim = Hsv(h + 140, .36f, .92f); C.Pale = Hsv(50, .14f, .99f); }
        else if (Is("Independence")) { C.Main = red; C.Trim = Night ? C.Gold : Hsv(220, .72f, .62f); C.Pale = cream; }
        else if (Is("New Year")) { C.Main = flip ? C.Gold : C.Dark; C.Trim = C.Gold; C.Pale = cream; C.Midnight = true; }
        else if (Is("Thanksgiving")) { C.Main = Hsv(r.R(14, 34), .70f, .86f); C.Trim = Hsv(flip ? 48 : 4, .62f, .70f); }
    }
    V[] FeastLamps() { V red = new(1.7f, .26f, .14f), green = new(.36f, 1.4f, .40f), gold = new(1.65f, 1.15f, .40f), rose = new(1.65f, .50f, .60f), white = new(1.6f, 1.35f, 1.0f), orange = new(1.7f, .72f, .16f); return Is("Christmas") ? new[] { red, gold, green, gold } : Is("Halloween") ? new[] { orange, orange, green } : Is("Valentine") ? new[] { rose, red } : Is("Independence") ? new[] { red, white } : Is("New Year") ? new[] { gold, white } : null; }

    /// <summary>What people do with it on this day, whatever it is.</summary>
    void FeastThen()
    {
        if (Fest == null) return; Own("feast"); float g = Math.Max(.45f, Tall * .035f);
        if (Is("Christmas"))
        {
            foreach (var h in hero) if (Hero.Name is not ("snowglobe" or "star")) h.Cover = Math.Max(h.Cover, .42f);
            if (Count is "one" or "stack" or "built from" or "blocks" && Hero.Name is not ("christmastree" or "snowglobe") && r.P(.8f) && Wind()) Then.Add("wound with lights");
            if (Hero.Name is not ("christmastree" or "star" or "snowglobe" or "snowman" or "candycane") && Count is "one" or "stack" or "heap" or "fruit" && r.P(.7f) && Peak(out var pk)) { float s = Math.Max(Tall * .13f, .5f); Add(Things.Make("star", new Rnd(3), C).Mesh(56), pk - V3(0, s * .10f, 0), s, r.R(0, 6.28f), new[] { new Mat(K.Lamp, V3(1.65f, 1.2f, .42f), emit: 1) }, softly: true); Lights.Add((pk + V3(0, s * .5f, 0), V3(1.6f, 1.1f, .4f), s)); Then.Add("a star on top"); }
            if (Around("present", r.I(10, 34), Math.Max(.5f, Tall * .055f), 1.05f, .55f)) Then.Add("presents left under it"); if (r.P(.45f) && Around("snowman", r.I(2, 5), Math.Max(1.5f, Tall * .05f), 1.3f, .8f, true)) Then.Add("snowmen looking on");
        }
        else if (Is("Halloween")) { if (Around("pumpkin", r.I(14, 44), Math.Max(.55f, Tall * .048f), 1.08f, .8f, r.P(.5f))) Then.Add("pumpkins lit around it"); Bats(); }
        else if (Is("Thanksgiving")) { if (Around("pumpkin", r.I(16, 50), Math.Max(.5f, Tall * .045f), 1.05f, .6f)) Then.Add("pumpkins piled around it"); }
        else if (Is("Easter")) { if (Around("egg", r.I(26, 70), Math.Max(.35f, Tall * .035f), 1.05f, 1.2f)) Then.Add("painted eggs hidden around it"); Flowers(V3(Mid.X, 0, Mid.Z), Rad * 2.4f, 1500, Math.Max(.4f, U * .010f)); }
        else if (Is("Valentine")) { if (Hearts()) Then.Add("hearts let go around it"); }
        else if (Is("Independence") || Is("New Year")) { if (Crowd()) Then.Add("a crowd waiting for midnight".Replace("waiting for midnight", Is("New") ? "waiting for midnight" : "waiting for the fireworks")); if (Is("Indep") && Count is "one" or "stack" && Pose != "floating" && Strings()) Then.Add("bunting tied to it"); }
    }
    /// <summary>Leaves many small ones of something around the foot of it.</summary>
    bool Around(string what, int n, float s, float from, float width, bool facing = false)
    {
        var kinds = Enumerable.Range(0, 5).Select(_ => Things.Make(what, r, C)).ToArray(); var used = new List<(V P, float S)>(); for (int i = 0; i < n * 14 && used.Count < n; i++)
        {
            float a = r.R(0, 6.28f), q = Rad * from + s * .5f + MathF.Pow(r.F(), 1.8f) * Math.Max(Rad, Tall * .4f) * width, x = Mid.X + MathF.Cos(a) * q, z = Mid.Z + MathF.Sin(a) * q, k = s * r.R(.55f, 1.25f); if (H(x, z) < Sea + .02f || slab > 0 && x * x + z * z > slab * slab * .85f || HS.Meet(V3(x, H(x, z) - k * .2f, z), V.UnitY, 0, k * 1.4f, out _) || used.Any(u => (u.P - V3(x, 0, z)).Length() < (u.S + k) * .46f)) continue;
            used.Add((V3(x, 0, z), k)); var t = kinds[r.I(5)]; float yaw = facing ? MathF.Atan2(MathF.Cos(a), MathF.Sin(a)) + r.R(-.5f, .5f) : r.R(0, 6.28f); Add(t.Mesh(40), V3(x, H(x, z) - k * .03f, z), k / t.Tall, yaw, Night ? t.Mats.Select(Nightly).ToArray() : t.Mats, White ? .5f : 0); if (Night && t.Has("lit") && used.Count % 3 == 0 && Lights.Count < 40) Lights.Add((V3(x + MathF.Sin(yaw) * k * .8f, H(x, z) + k * .5f, z + MathF.Cos(yaw) * k * .8f), V3(1.5f, .66f, .16f), k * .9f));
        }
        return used.Count > n / 4;
    }
    /// <summary>A string of lamps around and around it, following its sides.</summary>
    bool Wind()
    {
        float a = r.R(0, 6.28f), turns = r.R(4.5f, 8), th = Tall * .0022f, bulb = Tall * .0105f; int n = 0, steps = 520; V? last = null; var wire = new Mb(); for (int i = 0; i < steps; i++)
        {
            float t = i / (float)steps, y = Mix(MLo.Y + Tall * .05f, MHi.Y - Tall * .04f, t); a += turns * 6.283f / steps; if (!Side(a, y, out var p, out var nn)) { last = null; continue; } p += nn * bulb * .7f; if (last is { } l) { if ((l - p).Length() < Tall * .09f) wire.Tube(new[] { l, p }, th, 0, 4); } last = p; if (i % 3 != 0) continue; S.All.Add(new Inst(Small.Step, M4.CreateScale(bulb * 1.5f) * M4.CreateFromYawPitchRoll(a, a * 2, 0) * M4.CreateTranslation(p), new[] { new Mat(K.Lamp, LampC(n), emit: 1) }) { Soft = true }); if (n % 11 == 0 && Lights.Count < 26) Lights.Add((p + nn * bulb * 2, LampC(n) * .8f, bulb * 5)); n++;
        }
        if (wire.Count > 0) S.All.Add(new Inst(wire.Done(), M4.Identity, new[] { new Mat(K.Plain, C.Dark) })); return n > 25;
    }
    void Bats() { int n = r.I(20, 60); float s = Math.Max(.4f, Tall * .016f); var m = new[] { new Mat(K.Plain, Lin(V3(.10f, .07f, .09f))) }; for (int i = 0; i < n; i++) { float a = r.R(0, 6.28f), q = r.R(.4f, 1.4f) * Math.Max(Rad, Tall * .5f); V p = V3(Mid.X + MathF.Cos(a) * q, MHi.Y + r.R(-.4f, .45f) * Tall, Mid.Z + MathF.Sin(a) * q); if (!HS.Meet(p, V.UnitX, 0, s * 3, out _)) S.All.Add(new Inst(Small.Bird, M4.CreateScale(s * r.R(.7f, 1.3f)) * M4.CreateRotationZ(r.R(-.6f, .6f)) * M4.CreateRotationY(r.R(0, 6.28f)) * M4.CreateTranslation(p), m)); } }
    bool Hearts() { var hs = Things.Make("heart", new Rnd(4), C); var m = hs.Mesh(48); int n = r.I(14, 60); float s = Math.Max(.45f, Tall * .06f); var b = new Mb(); for (int i = 0; i < n; i++) { float a = r.R(0, 6.28f), q = Rad * 1.1f + r.F() * Tall * .8f; V p = V3(Mid.X + MathF.Cos(a) * q, MLo.Y + Tall * MathF.Pow(r.F(), .8f) * 1.35f + s, Mid.Z + MathF.Sin(a) * q); if (HS.Meet(p, V.UnitX, 0, s * 2, out _)) continue; float k = s * r.R(.6f, 1.2f); Add(m, p, k, r.R(0, 6.28f), new[] { new Mat(K.Plain, r.Of(C.Main, C.Trim, C.Main * .8f), gloss: .8f) }); b.Tube(new[] { p, p - V3(k * .05f, k * .8f, 0), p - V3(-k * .04f, k * 1.7f, 0) }, k * .012f, 0, 4); } S.All.Add(new Inst(b.Done(), M4.Identity, new[] { new Mat(K.Plain, C.Pale) })); return true; }
    /// <summary>Lamps in the nearest of the firs.</summary>
    void LitTrees() { if (!Is("Christmas")) return; int k = 0; foreach (var (p, s) in firs.OrderBy(f => (f.P - Mid).LengthSquared()).Take(26)) { for (int i = 0; i < 20; i++) { float t = (i + .5f) / 20, y = 1.7f + t * 7.2f, a = i * 2.4f, q = Mix(1.75f, .22f, t); S.All.Add(new Inst(Small.Step, M4.CreateScale(.17f * s) * M4.CreateTranslation(p + V3(MathF.Cos(a) * q, y, MathF.Sin(a) * q) * s), new[] { new Mat(K.Lamp, LampC(k++), emit: 1) }) { Soft = true }); } } }

    // ---------------- up in the sky, once it's known where that is in the picture ----------------

    V Toward(float sx, float sy) { float k = MathF.Tan(Fov * .5f); return Norm(Fwd + Right * (sx * k * Aspect) + Up * (sy * k)); }
    /// <summary>Somewhere this wide and high (as parts of half the picture) with nothing but sky.</summary>
    bool Empty(float w, float h, out float sx, out float sy) { sx = sy = 0; for (int i = 0; i < 400; i++) { sx = r.R(-1 + w, 1 - w); sy = r.R(-1 + h, 1 - h); bool ok = true; for (int y = -1; y <= 1 && ok; y++) for (int x = -2; x <= 2 && ok; x++) if (Toward(sx + x * w * .5f, sy + y * h) is var d && (d.Y < .02f || S.Meet(Eye, d, U * 1e-4f, 1e7f, out _))) ok = false; if (ok) return true; } return false; }
    /// <summary>False if this day has something in the sky and there's no room for it in this view.</summary>
    bool SkyEvent()
    {
        if (!Night || Fest == null || Fest.Sky == "" || Fest.Sky is "sleigh" or "witch" && !HasSun) return true; Own("sky"); float dist = (Mid - Eye).Length() * 1.1f, tk = MathF.Tan(Fov * .5f), slim = Math.Min(1, Aspect); bool ok = Fest.Sky switch { "fireworks" => Fireworks(dist, tk, slim), "meteors" => Meteors(dist, tk), "witch" => Witch(dist, tk, slim), _ => Sleigh(dist, tk, slim) }; if (ok) S.Build(); return ok;
    }
    bool Fireworks(float dist, float tk, float slim)
    {
        V[] cs = { new(1.7f, .34f, .20f), new(1.7f, 1.12f, .34f), new(1.6f, 1.4f, 1.05f), new(.50f, 1.5f, .48f), new(1.7f, .55f, .66f) }; int n = r.I(4, 8), got = 0; for (int i = 0; i < n; i++)
        {
            float big = r.R(.15f, .34f) * slim * (got == 0 ? 1.25f : 1); if (!Empty(big * .7f / Aspect, big * .7f, out var sx, out var sy)) continue; V c = Eye + Toward(sx, sy) * dist; float R = big * tk * dist; int rays = r.I(46, 90); float droop = r.R(.10f, .5f), open = r.R(.25f, .7f); var b = new Mb(); for (int k = 0; k < rays; k++) { float y = 1 - (k + .5f) * 2 / rays, a = k * 2.4f, q = MathF.Sqrt(1 - y * y); V d = V3(q * MathF.Cos(a), y, q * MathF.Sin(a)) * r.R(.88f, 1.05f); V P(float t) => c + d * (R * t) - V3(0, R * droop * t * t, 0); for (int j = 0; j < 4; j++) { float t0 = Mix(open, 1, j / 4f), t1 = Mix(open, 1, (j + 1) / 4f); b.Tube(new[] { P(t0), P(t1) }, R * (.0045f + .0022f * j), j < 2 ? 0 : 1, 3); } b.Blob(P(1.01f), new V(R * .017f), 1, 0, 2); }
            V col = cs[r.I(5)], tip = r.P(.4f) ? cs[r.I(5)] : col; S.All.Add(new Inst(b.Done(), M4.Identity, new[] { new Mat(K.Lamp, col * .45f, emit: 1), new Mat(K.Lamp, col * .85f, emit: 1), new Mat(K.Lamp, tip, emit: 1) }) { Soft = true }); if (got < 4) Lights.Insert(0, (c, col * .8f, R * 1.6f)); got++;
        }
        if (got < 2) return false; Event = "fireworks"; return true;
    }
    bool Meteors(float dist, float tk)
    {
        float rx = r.R(-.6f, .6f), ry = r.R(1.0f, 1.7f); var b = new Mb(); int got = 0; for (int i = 0; i < 26 && got < 13; i++) { if (!Empty(.05f, .05f, out var sx, out var sy)) continue; float dx = sx - rx, dy = sy - ry, l = MathF.Sqrt(dx * dx + dy * dy), len = r.R(.06f, .30f); dx /= l; dy /= l; V head = Eye + Toward(sx, sy) * dist, tail = Eye + Toward(sx - dx * len, sy - dy * len) * dist, side = Norm(V.Cross(head - tail, Fwd)) * (tk * dist * r.R(.0016f, .0034f)); if (S.Meet(Eye, Norm(tail - Eye), U * 1e-4f, 1e7f, out _)) continue; b.Tri(head + side, head - side, tail, 0); b.Blob(head, new V(side.Length() * 1.3f), 1, 0, 1); got++; }
        if (got < 4) return false; S.All.Add(new Inst(b.Done(), M4.Identity, new[] { new Mat(K.Lamp, V3(1.0f, .82f, .56f), emit: .9f), new Mat(K.Lamp, V3(1.7f, 1.5f, 1.15f), emit: 1) }) { Soft = true }); Event = "a meteor shower"; return true;
    }
    bool Witch(float dist, float tk, float slim)
    {
        float w = .16f * slim; if (!Empty(w / Aspect, w, out var sx, out var sy)) return false; V c = Eye + Toward(sx, sy) * dist; float s = w * tk * dist / 1.6f; float dir = r.P(.5f) ? 1 : -1; var b = new Mb(); b.Tube(new[] { V3(-1.2f, -.05f, 0), V3(1.35f, .10f, 0) }, .045f, 0, 6); b.Blob(V3(-1.45f, -.06f, 0), V3(.42f, .17f, .15f), 3, .4f, 1); b.Blob(V3(.05f, .42f, 0), V3(.24f, .42f, .2f), 2, .1f, 2); b.Blob(V3(-.35f, .30f, 0), V3(.62f, .20f, .10f), 5, .5f, 2); b.Tube(new[] { V3(.10f, .62f, .12f), V3(.55f, .20f, .1f) }, .06f, 2, 6); b.Tube(new[] { V3(0, .12f, .1f), V3(.45f, -.05f, .12f), V3(.35f, -.42f, .12f) }, .06f, 0, 6); b.Blob(V3(.20f, .92f, 0), V3(.15f, .16f, .14f), 1, 0, 3); b.Cone(V3(.18f, 1.02f, 0), .34f, .30f, .03f, 14, 2).Cone(V3(.18f, 1.04f, 0), .17f, .01f, .52f, 10, 2);
        V x = Right * dir + Up * .12f, y = Up - Right * (dir * .12f), z = V.Cross(x, y); var t = new M4(x.X * s, x.Y * s, x.Z * s, 0, y.X * s, y.Y * s, y.Z * s, 0, z.X * s, z.Y * s, z.Z * s, 0, c.X, c.Y - 0, c.Z, 1); S.All.Add(new Inst(b.Done(), t, new[] { new Mat(K.Wood, C.Wood * .5f), new Mat(K.Wood, Hsv(36, .6f, .7f)), new Mat(K.Plain, Lin(V3(.16f, .09f, .13f))), new Mat(K.Plain, Hsv(95, .5f, .6f)) })); Lights.Insert(0, (c + (-Fwd * 2.2f + Up * .8f) * s, V3(1.5f, .75f, .25f), s * 1.6f)); Event = "a witch"; return true;
    }
    bool Sleigh(float dist, float tk, float slim)
    {
        float w = .34f * slim; if (!Empty(w / Aspect * (Aspect < 1 ? .9f : 1), w * .22f, out var sx, out var sy)) { w *= .6f; if (!Empty(w / Aspect, w * .22f, out sx, out sy)) return false; }
        V c = Eye + Toward(sx, sy) * dist; float dir = r.P(.5f) ? 1 : -1, s = w * tk * dist / 7.4f; V f = Norm(V3(Right.X, 0, Right.Z)) * dir; float yaw = MathF.Atan2(f.X, f.Z), pitch = .20f; V go = Norm(f + V3(0, pitch, 0)), up = V.UnitY; V At(float x, float y, float z) => c + go * (x * s) + up * (y * s) + V.Cross(go, up) * (z * s); var sl = Things.Make("sleigh", new Rnd(9), new Pal { Main = Hsv(358, .82f, .82f), Pale = C.Pale, Trim = C.Trim, Dark = C.Dark, Wood = C.Wood, Stone = C.Stone });
        void Put(Mesh m, V p, float k, float y0, Mat[] mt, bool x) => S.All.Add(new Inst(m, M4.CreateScale(k * s) * (x ? M4.CreateRotationZ(MathF.Atan(pitch)) * M4.CreateRotationY(yaw - Pi / 2) : M4.CreateRotationX(-MathF.Atan(pitch)) * M4.CreateRotationY(yaw)) * M4.CreateTranslation(p), mt) { Soft = true });
        Put(sl.Mesh(70), At(-5.4f, -.6f, 0), 1.75f, 0, sl.Mats, true); var (pm, pc) = Small.Model("man", "sit"); Put(pm, At(-5.9f, .10f, 0), 1.15f, 0, pc.Select((q, i) => new Mat(K.Plain, i is 1 or 2 or 3 ? Hsv(358, .82f, .80f) : i == 4 ? Lin(V3(.96f, .95f, .92f)) : q.C)).ToArray(), false); var bag = new Mb().Blob(default, V3(.62f, .72f, .5f), 4, .3f, 0).Done(); Put(bag, At(-6.5f, .75f, 0), 1, 0, new[] { new Mat(K.Plain, Hsv(28, .5f, .5f)) }, false);
        var (dm, dc) = Small.Model("stag", "run"); var rein = new Mb(); for (int i = 0; i < 4; i++) foreach (float z in new[] { -.55f, .55f }) { V p = At(-2.2f + i * 2.45f, -.55f + .10f * MathF.Sin(i * 2 + z), z); Put(dm, p, 1, 0, dc, false); } foreach (float z in new[] { -.30f, .30f }) rein.Tube(new[] { At(-4.3f, .35f, z), At(-1, .45f, z), At(5.6f, .60f, z) }, s * .025f, 0, 4); S.All.Add(new Inst(rein.Done(), M4.Identity, new[] { new Mat(K.Plain, C.Gold) }) { Soft = true });
        Add(new Mb().Blob(default, V.One, 1, 0, 0).Done(), At(6.55f, 1.05f, 0), s * .16f, 0, new[] { new Mat(K.Lamp, V3(1.8f, .22f, .12f), emit: 1) }, softly: true);   // the one in front
        for (int i = 0; i < 90; i++) { float t = MathF.Pow(r.F(), 1.4f); Add(Small.Step, At(-7.3f - t * 9, -.4f - t * t * 2.2f + r.R(-.5f, .5f) * (.4f + t), r.R(-.6f, .6f)), s * r.R(.03f, .10f) * (1 - t * .6f), r.R(0, 6), new[] { new Mat(K.Lamp, V3(1.6f, 1.15f, .45f) * (1 - t * .5f), emit: 1) }, softly: true); }
        for (int i = 0; i < 3; i++) Lights.Insert(0, (At(-5 + i * 4.5f, 2.2f, 0) - Fwd * (s * 3.4f), V3(1.5f, 1.05f, .55f), s * 2.6f)); Event = "someone's running late"; return true;
    }

    // ---------------- falling snow ----------------

    /// <summary>Snow between here and there: a few layers of flakes, nearer ones larger and softer.</summary>
    V Snowfall(V c, V d, float t)
    {
        float f = V.Dot(d, Fwd); if (f < .05f) return c; float u = V.Dot(d, Right) / f, v = V.Dot(d, Up) / f, dist = (Mid - Eye).Length(), k = MathF.Tan(Fov * .5f); V lit = E.Mid * .55f + E.SunC * .42f + E.Hor * .3f; for (int l = 0; l < 6; l++)
        {
            float D = dist * (.06f + .17f * l * l * .3f + .05f * l); if (D > t) break; float cell = k * .30f / (1 + l * .85f), x = u / cell + l * 17.3f + v / cell * .18f, y = v / cell + l * 5.1f; int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y); if (Hash(ix, iy, l, Seed) > .62f) continue; float rad = .045f + .05f * Hash(ix, iy, l, Seed + 3), cx = .15f + .7f * Hash(ix, iy, l, Seed + 1), cy = .15f + .7f * Hash(ix, iy, l, Seed + 2), dx = x - ix - cx, dy = y - iy - cy, q = MathF.Sqrt(dx * dx + dy * dy); float a = Sm(rad, rad * (l < 2 ? .1f : .5f), q) * (l == 0 ? .45f : .85f); if (a > 0) c = Mix(c, lit, a);
        }
        return c;
    }
}
