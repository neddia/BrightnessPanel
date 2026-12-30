#nullable disable
using V = System.Numerics.Vector3; using M4 = System.Numerics.Matrix4x4; using static Brightness.Worlds.Fn;
namespace Brightness.Worlds;

/// <summary>The land, the light and the camera.</summary>
sealed partial class World
{
    public string Place, Weather, View; readonly List<Func<float, float, float, float>> edits = new(); Func<float, float, float> shape; public float Sea = -1e9f; bool soft; float ringStep; V ringAt; int gseed; List<V> path; float pathW; V patchAt; float patchR; float slab;   // slab: the whole place is only this wide
    float[] mask; float maskR; const int MN = 700;
    public float H(float x, float z) { float h = shape(x, z); foreach (var e in edits) h = e(x, z, h); return h; }
    V HN(float x, float z, float e) => Norm(V3(H(x - e, z) - H(x + e, z), 2 * e, H(x, z - e) - H(x, z + e)));

    public static readonly string[] places = "meadow dunes mirror islands snow valley terraces clouds forest fields canyon beach moor".Split(' ');
    void MakePlace(string name)
    {
        Place = name; var keep = r; r = new Rnd(Key(PlaceSeed, "land")); gseed = r.I(100000); int s = gseed; float L = U * r.R(1.6f, 4.5f), a = U * r.R(.10f, .42f), flat = U * .75f; float ang = r.R(0, 6.28f), cs = MathF.Cos(ang), sn = MathF.Sin(ang);
        float near(float x, float z) => Sm(flat, flat * 3.4f, MathF.Sqrt(x * x + z * z));   // level enough to stand on in the middle
        switch (name)
        {
            case "meadow": case "forest": case "moor": shape = (x, z) => (Fbm(x / L, z / L, s, 5) - .5f) * 2 * a * near(x, z) + (Fbm(x / L / 9, z / L / 9, s + 3, 4) - .5f) * U * 5 * Sm(U * 5, U * 26, MathF.Sqrt(x * x + z * z)); break;
            case "dunes": shape = (x, z) => { float u = (x * cs + z * sn) / L, w = (-x * sn + z * cs) / L; u += Fbm(u * .5f, w * .35f, s, 3) * 2.2f; float t = u - MathF.Floor(u), q = t < .72f ? MathF.Pow(t / .72f, 1.4f) : 1 - Sm(.72f, 1, t); return (q * (.35f + 1.1f * Fbm(u * .4f, w * .5f, s + 4, 2)) - .25f) * a * 1.5f * (.12f + .88f * near(x, z)); }; break;
            case "mirror": shape = (x, z) => -.03f * U + (Fbm(x / L, z / L, s, 3) - .5f) * .012f * U + Math.Max(0, Ridge(x / U / 16, z / U / 16, s + 5, 5) - .45f) * U * 7 * Sm(U * 28, U * 60, MathF.Sqrt(x * x + z * z)); Sea = 0; break;
            case "islands": { float iso = U * r.R(1.1f, 1.7f); shape = (x, z) => { float d = MathF.Sqrt(x * x + z * z), n = Fbm(x / L * .8f, z / L * .8f, s, 5) - .5f, main = Sm(iso * 1.9f, iso * .8f, d + n * iso) * .34f - .24f, other = (Ridge(x / U / 7, z / U / 7, s + 9, 5) - .62f) * 4.5f * Sm(iso * 2.4f, iso * 5, d) - .3f; return Math.Max(main, other) * U; }; Sea = 0; break; }
            case "snow": shape = (x, z) => (Fbm(x / L, z / L, s, 4) - .5f) * a * 1.3f * near(x, z) + Math.Max(0, Ridge(x / U / 18, z / U / 18, s + 5, 6) - .35f) * U * 14 * Sm(U * 14, U * 45, MathF.Sqrt(x * x + z * z)); break;
            case "valley": shape = (x, z) => { float side = Math.Abs(x * cs + z * sn), rise = Sm(U * 2.2f, U * 15, side); return (Fbm(x / L, z / L, s, 5) - .5f) * a * near(x, z) + rise * U * (4.5f + 9 * Ridge(x / U / 9, z / U / 9, s + 5, 6)); }; break;
            case "terraces": shape = (x, z) => { float d = MathF.Sqrt(x * x + z * z), h = Fbm(x / U / 5.5f, z / U / 5.5f, s, 4) * U * 5.5f * (.25f + .75f * Sm(U * .8f, U * 6, d)), st = U * .26f, q = h / st, f = q - MathF.Floor(q); float c0 = Fbm(0, 0, s, 4) * U * 5.5f * .25f; return (MathF.Floor(q) + Sm(.80f, 1, f)) * st - MathF.Floor(c0 / st) * st; }; break;
            case "clouds": soft = true; shape = (x, z) => { float n = 0, am = .5f, f = 1 / L; for (int i = 0; i < 5; i++) { float q = Math.Abs(2 * Noise(V3(x * f, i * 3.7f, z * f), s + i) - 1); n += am * (1 - q * q); am *= .48f; f *= 2.05f; } return (n - .62f) * U * .85f * (.35f + .65f * near(x, z)) + (Fbm(x / U / 22, z / U / 22, s + 7, 3) - .5f) * U * 4 * Sm(U * 6, U * 26, MathF.Sqrt(x * x + z * z)); }; break;
            case "fields": shape = (x, z) => (Fbm(x / U / 6, z / U / 6, s, 3) - .5f) * U * .8f * near(x, z) + (Fbm(x / U / 28, z / U / 28, s + 3, 4) - .5f) * U * 7 * Sm(U * 5, U * 30, MathF.Sqrt(x * x + z * z)); break;
            case "canyon": shape = (x, z) => { float d = MathF.Sqrt(x * x + z * z), n = Fbm(x / U / 7, z / U / 7, s, 5), m = Sm(.50f, .54f, n) + .55f * Sm(.57f, .60f, n) + .4f * Sm(.64f, .66f, n); return m * U * 2.6f * Sm(U * 1.6f, U * 4.2f, d) + (Fbm(x / U * 2, z / U * 2, s + 2, 4) - .5f) * U * .10f * near(x, z); }; break;
            case "beach": shape = (x, z) => { float q = x * cs + z * sn; return (q * .055f + (Fbm(x / L, z / L, s, 4) - .5f) * U * .30f * near(x, z) + U * .04f) + Math.Max(0, q - U * 3) * .16f * Fbm(x / U / 4, z / U / 4, s + 3, 4) * 2; }; Sea = 0; break;
        }
        r = keep; if (Twist == "flooded") Sea = U * .014f;
    }
    Env MakeEnv(bool night, string w, bool here)
    {
        var keep = r; r = new Rnd(Key(PlaceSeed, night ? "night" : "day")); var e = new Env { Night = night, Seed = gseed + (night ? 5 : 0), Disc = HasSun }; float az = r.R(0, 6.28f), el = r.R(.36f, 1.1f), fog = r.R(.0010f, .0032f) / U; float hue = r.R(190, 226), h2 = hue + r.R(-14, 12);
        if (!night)
        {
            e.Top = Hsv(hue, r.R(.45f, .72f), r.R(.70f, .90f)); e.Mid = Hsv(h2, r.R(.24f, .42f), r.R(.88f, .97f)); float k = r.F(); e.Hor = k < .5f ? Hsv(h2, r.R(.05f, .15f), 1) : k < .78f ? Hsv(12, r.R(.08f, .20f), 1) : Hsv(44, r.R(.10f, .22f), 1); e.Glow = V3(1, .95f, .84f); e.SunC = V3(1.50f, 1.33f, 1.08f); e.CloudC = new V(1.02f); e.CloudS = Hsv(h2 + 4, .20f, .84f); e.Clouds = r.I(4); e.Cover = r.R(.47f, .58f);
            LightMood(e, ref fog); switch (w) { case "fog": fog = r.R(.014f, .040f) / U; e.SunC *= .7f; e.Soft = .25f; e.Clouds = 0; e.Mid = Mix(e.Mid, e.Hor, .5f); break; case "lowsun": el = r.R(.12f, .26f); e.SunC = V3(1.85f, 1.26f, .74f); e.Hor = Hsv(r.R(14, 38), r.R(.18f, .34f), 1); break; case "overcast": e.SunC *= .5f; e.Soft = .5f; e.Clouds = 2; e.Cover = .36f; e.Mid *= 1.1f; e.CloudC = new V(.88f); break; case "clear": e.Clouds = 0; break; }
            e.WaterC = Hsv(hue - r.R(0, 22), r.R(.50f, .75f), r.R(.42f, .66f));
        }
        else
        {
            // wine, crimson, ember, amber, emerald, sea green, rose, plum, moss, charcoal; the horizon may be another
            var (h, s) = r.Of((346f, .66f), (358f, .74f), (12f, .76f), (24f, .74f), (146f, .58f), (158f, .55f), (332f, .52f), (322f, .48f), (118f, .42f), (30f, .10f)); if (Is("Christmas")) (h, s) = r.Of((346f, .62f), (4f, .74f), (145f, .55f), (150f, .45f), (30f, .10f)); else if (Is("Halloween")) (h, s) = r.Of((14f, .72f), (24f, .74f), (118f, .45f), (346f, .60f)); else if (Is("Valentine")) (h, s) = r.Of((346f, .62f), (334f, .50f), (352f, .55f)); h += r.R(-4, 4); float hz = r.P(.45f) ? h + 6 : h is > 60 and < 200 ? r.Of(28f, 14f, 350f) : r.Of(20f, 336f, 350f, 142f), hs = Math.Max(s, r.R(.45f, .7f));
            e.Top = Hsv(h - 4, s * .8f, r.R(.05f, .09f)); e.Mid = Hsv(h, s, r.R(.13f, .20f)); e.Hor = Hsv(hz, hs, r.R(.28f, .46f)); e.Glow = Hsv(hz, hs * .8f, .9f); var (mh, ms) = r.Of((36f, .10f), (34f, .24f), (22f, .34f), (350f, .28f), (330f, .18f)); e.SunC = Hsv(mh, ms, 1) * r.R(.62f, .95f); e.CloudC = Hsv(h + 8, s * .7f, .46f); e.CloudS = Hsv(h, s * .7f, .16f); e.Clouds = r.P(.45f) ? 1 + r.I(3) : 0; e.Cover = r.R(.50f, .60f); e.Stars = e.Clouds > 1 ? .5f : 1; e.Band = r.P(.5f) ? r.R(.5f, 1.2f) : 0; e.SunR = r.P(.12f) ? r.R(.12f, .22f) : r.R(.018f, .04f); e.MoonP = MoonPhase; e.WaterC = Hsv(h, .5f, .14f); LightMood(e, ref fog); if (w == "fog") { fog = r.R(.05f, .10f) / U; e.Clouds = 0; } else if (w == "lowsun") el = r.R(.12f, .3f) + (White ? .25f : 0); else if (w == "overcast") { e.SunC *= .35f; e.Stars = 0; }
        }
        e.Sun = Norm(V3(MathF.Cos(az), MathF.Tan(el), MathF.Sin(az))); e.CloudScale = r.R(.6f, 1.3f); e.Fog = fog; e.FogH = U * (w == "fog" ? r.R(1.5f, 6) : 60);
        // the ground's own colors
        r = new Rnd(Key(PlaceSeed, "ground"));
        var q = Place switch
        {
            "meadow" => r.I(5) switch { 0 => (Hsv(96, .50f, .62f), Hsv(130, .42f, .50f)), 1 => (Hsv(44, .50f, .84f), Hsv(34, .52f, .70f)), 2 => (Hsv(262, .30f, .78f), Hsv(150, .30f, .56f)), 3 => (Hsv(165, .32f, .66f), Hsv(185, .36f, .52f)), _ => (Hsv(78, .46f, .74f), Hsv(104, .44f, .56f)) },
            "moor" => r.P(.5f) ? (Hsv(330, .32f, .60f), Hsv(28, .34f, .46f)) : (Hsv(24, .55f, .66f), Hsv(48, .40f, .54f)), "forest" => (Hsv(130, .36f, .42f), Hsv(100, .36f, .46f)), "dunes" => r.I(4) switch { 0 => (Hsv(38, .30f, .96f), Hsv(28, .40f, .86f)), 1 => (Hsv(14, .46f, .86f), Hsv(10, .52f, .72f)), 2 => (Hsv(210, .06f, .98f), Hsv(210, .14f, .90f)), _ => (Hsv(200, .10f, .30f), Hsv(210, .12f, .24f)) },
            "mirror" => r.P(.4f) ? (Hsv(350, .20f, .98f), Hsv(345, .26f, .92f)) : (Hsv(200, .05f, .98f), Hsv(200, .10f, .92f)), "snow" => (Hsv(210, .03f, .98f), Hsv(212, .09f, .95f)), "clouds" => (Hsv(210, .02f, 1), Hsv(212, .07f, .97f)), "terraces" => r.P(.6f) ? (Hsv(92, .50f, .70f), Hsv(140, .40f, .56f)) : (Hsv(46, .52f, .86f), Hsv(80, .42f, .66f)),
            "canyon" => r.P(.6f) ? (Hsv(18, .50f, .84f), Hsv(30, .34f, .92f)) : (Hsv(215, .16f, .82f), Hsv(30, .12f, .92f)), "beach" => (Hsv(40, .22f, .97f), Hsv(34, .28f, .90f)), "fields" => (Hsv(r.R(60, 110), .46f, .72f), Hsv(r.Of(44f, 280f, 20f, 160f), .44f, .82f)), "islands" => (Hsv(110, .40f, .60f), Hsv(150, .36f, .52f)), _ => (Hsv(112, .38f, .56f), Hsv(90, .36f, .64f))
        };
        if (White) q = (Hsv(210, .03f, .98f), Hsv(212, .09f, .95f)); else if (Is("Thanksgiving") || Twist == "autumn") q = (Hsv(r.R(30, 46), .52f, .80f), Hsv(r.R(16, 28), .52f, .66f));
        e.G1 = q.Item1; e.G2 = q.Item2; e.G3 = Place is "canyon" ? e.G1 * .8f : Place is "dunes" ? e.G2 : Place is "snow" or "valley" ? Hsv(215, .14f, .52f) : Place == "clouds" ? e.G2 : Hsv(r.R(20, 215), .08f, .60f); e.CoverC = White || Place == "clouds" ? Hsv(210, .03f, .98f) : Place is "dunes" or "beach" or "canyon" ? e.G1 : Place == "mirror" ? e.G1 : e.G1 * .85f;
        if (night && (White || Place == "clouds")) { e.SunC = Mix(e.SunC, new V(Lum(e.SunC)) * V3(1.06f, 1, .88f), .38f) * .78f; e.G1 *= .8f; e.G2 *= .7f; }
        if (night) { float wk = r.R(.05f, .30f) * (White ? .2f : 1); e.G1 = Dusk(e.G1, wk); e.G2 = Dusk(e.G2, wk); e.G3 = Dusk(e.G3, .4f); e.CoverC = Dusk(e.CoverC, wk); } r = keep; return e;
    }
    /// <summary>The most blue a color may have at night: never the strongest part of it. Leaves reds, roses, golds and greens.</summary>
    public static float Calm(V c) => Math.Max(Math.Min(c.Y * .85f, c.X * .9f), Math.Max(c.Y, c.X) * .45f);
    /// <summary>A color for the night: blues turn green and violets turn rose, as strong as they were.</summary>
    public static V Dusk(V c, float warm = .08f) {
        if (c.Z > Calm(c)) { float hi = Math.Max(c.X, Math.Max(c.Y, c.Z)), lo = Math.Min(c.X, Math.Min(c.Y, c.Z)); V turned = c.Y >= c.X ? new V(c.X, c.Z, c.Y * .8f) : new V(c.Z, c.Y, c.X * .5f); c = Mix(V3(hi, hi * .95f, hi * .84f), turned, Sm(.25f, .55f, (hi - lo) / Math.Max(hi, 1e-4f))); }   // whites turn cream, not green
        return Warm(c, warm);
    }
    public static V Warm(V c, float k) => Mix(c, V3(1, .70f, .42f) * Lum(c), k);
    V GroundColor(V p, V n, Env e)
    {
        float x = p.X, z = p.Z, k = 1 / U; float a = Fbm(x * k * 1.3f, z * k * 1.3f, gseed + 20, 4), b = Fbm(x * k * 9, z * k * 9, gseed + 21, 4); V c;
        if (Place == "fields")
        {   // patchwork, each strip ploughed its own way
            float rx = x * .82f + z * .57f, rz = -x * .57f + z * .82f; float cw = U * 1.7f; int iz = (int)MathF.Floor(rz / cw + .35f * Fbm(rx * k * .3f, 1, gseed, 2)); float off = Hash(iz, 3, 1, gseed) * 9; int ix = (int)MathF.Floor(rx / (cw * (1.2f + Hash(iz, 1, 1, gseed))) + off); float h = Hash(ix, iz, 5, gseed), h2 = Hash(ix, iz, 6, gseed); c = h < .34f ? e.G1 : h < .60f ? e.G2 : h < .82f ? Mix(e.G1, e.G2, .5f) : e.G1 * .6f; float fur = MathF.Sin((h2 < .5f ? rx : rz) * k * 62); c *= .90f + .13f * fur * Cl(1 - (p - Eye).Length() * k * .06f);
        }
        else if (Place is "canyon" or "terraces" && n.Y < .82f || Place == "canyon") { float yy = p.Y * k + (a - .5f) * .25f, s = Cl((Fbm(yy * 5, 3.3f, gseed + 31, 4) - .5f) * 3.2f + .5f); c = Mix(e.G1, e.G2, Place == "canyon" ? s * (n.Y < .85f ? .9f : .35f) : 0) * (.8f + .4f * b); if (Place == "terraces") c = Mix(Hsv(28, .32f, .52f), c, .3f) * (E.Night && e == E ? .5f : 1); }
        else { c = Mix(e.G1, e.G2, Sm(.35f, .65f, a)) * (.82f + .36f * b); if (Place is not ("dunes" or "clouds" or "mirror" or "beach")) c = Mix(e.G3 * (.6f + .8f * b), c, Sm(Place is "snow" or "valley" ? .62f : .66f, Place is "snow" or "valley" ? .80f : .84f, n.Y + (b - .5f) * .16f)); }
        if (Place == "valley" && p.Y > U * 5) c = Mix(c, e.Night ? Warm(new V(.9f), .8f) : new V(.93f), Sm(U * 5, U * 7.5f, p.Y + a * U * 3) * Sm(.55f, .75f, n.Y));
        if (Place is "islands" or "beach" && p.Y < U * .05f) c = Mix(e.Night ? Warm(Hsv(40, .2f, .9f), .7f) : Hsv(40, .20f, .95f), c, Sm(U * .02f, U * .05f, p.Y + (b - .5f) * U * .03f)) * (p.Y < U * .004f ? .8f : 1);
        if (ringStep > 0) { float d = MathF.Sqrt((x - ringAt.X) * (x - ringAt.X) + (z - ringAt.Z) * (z - ringAt.Z)), g = MathF.Sin(d / ringStep * 6.283f) * .5f + .5f; float w = Sm(U * 9, U * 5, d); c = Mix(c, Mix(e.G2 * .62f, e.G1 * 1.12f, Sm(.3f, .7f, g)), w * .85f); }
        if (patchR > 0) { float d = MathF.Sqrt((x - patchAt.X) * (x - patchAt.X) + (z - patchAt.Z) * (z - patchAt.Z)); c = Mix(c, (e.Night ? Dusk(Hsv(110, .5f, .5f)) : Hsv(112, .5f, .56f)) * (.7f + .6f * b), Sm(patchR, patchR * .8f, d + (a - .5f) * patchR * .5f)); }
        if (mask != null) { float mx = (x / maskR * .5f + .5f) * MN, mz = (z / maskR * .5f + .5f) * MN; int i = (int)mx, j = (int)mz; if (i >= 0 && j >= 0 && i < MN - 1 && j < MN - 1) { float fx = mx - i, fz = mz - j, m = Mix(Mix(mask[j * MN + i], mask[j * MN + i + 1], fx), Mix(mask[(j + 1) * MN + i], mask[(j + 1) * MN + i + 1], fx), fz); if (m > 0) c = Mix(c, (Place is "snow" or "clouds" or "mirror" ? e.G2 * .72f : Mix(e.G2, e.Night ? V3(.42f, .28f, .17f) : Hsv(34, .30f, .82f), .75f)) * (.85f + .3f * b), m); } }
        return c;
    }
    V GroundBump(V p, V n, float t)
    {
        float k = 1 / U, far = Cl(1.4f - t * k * .05f); if (far <= 0) return n; string on = White && Place != "clouds" ? "snow" : Place; float f = on switch { "dunes" => 0, "clouds" => 3, "snow" => 9, _ => 22 }, amp = on switch { "clouds" => .22f, "snow" => .10f, "mirror" => .05f, _ => .34f } * far; V q = p * k;
        if (Place is "dunes" or "beach" && p.Y > 0) { float w = Fbm(q.X * 2, q.Z * 2, 91, 3) * 3; float g = MathF.Cos((q.X * .8f + q.Z * .6f) * 44 + w * 5) * .13f * far; return Norm(n + V3(g * .8f, 0, g * .6f)); }
        float a = Fbm(q.X * f, q.Z * f, 92, 4), b = Fbm(q.X * f + .22f, q.Z * f, 92, 4), c = Fbm(q.X * f, q.Z * f + .22f, 92, 4); return Norm(n + V3(a - b, 0, a - c) * (amp * 9));
    }
    void PaintPath()
    {
        if (path == null) return; maskR = path.Max(q => Math.Max(Math.Abs(q.X), Math.Abs(q.Z))) + pathW * 3; maskR = Math.Min(maskR, U * 16); mask = new float[MN * MN]; var pts = path;
        Parallel.For(0, MN, Crew.Options, j => { for (int i = 0; i < MN; i++) { float x = (i / (float)MN * 2 - 1) * maskR, z = (j / (float)MN * 2 - 1) * maskR, d = 1e9f; for (int k = 0; k < pts.Count - 1; k++) { float ax = pts[k].X, az = pts[k].Z, bx = pts[k + 1].X - ax, bz = pts[k + 1].Z - az, t = Cl(((x - ax) * bx + (z - az) * bz) / (bx * bx + bz * bz + 1e-9f)), ex = x - ax - bx * t, ez = z - az - bz * t; d = Math.Min(d, ex * ex + ez * ez); } mask[j * MN + i] = Sm(pathW, pathW * .55f, MathF.Sqrt(d) + (Fbm(x / pathW * .5f, z / pathW * .5f, 5, 2) - .5f) * pathW * .5f); } });
    }
    void BuildLand()
    {
        var ground = new[] { new Mat(K.Ground, E.G1), new Mat(K.Stone, E.G3, scale: 1 / U * .6f) }; Mesh m; const int NR = 330, NA = 420; float R = slab > 0 ? slab : U * 160;
        {   // rings around the middle: fine near by, coarse far off
            var p = new V[(NR + 1) * NA + 1]; var n = new V[p.Length]; float k = slab > 0 ? 1.2f : 7.2f; float Rad(int i) => R * MathF.Sinh(k * i / NR) / MathF.Sinh(k); Parallel.For(0, NR + 1, Crew.Options, i => { float rr = Rad(i), e = Math.Max(U * .004f, rr * .006f); for (int j = 0; j < NA; j++) { float a = j * 2 * Pi / NA, x = MathF.Cos(a) * rr, z = MathF.Sin(a) * rr; p[i * NA + j] = V3(x, H(x, z), z); n[i * NA + j] = HN(x, z, e); } }); p[^1] = V3(0, H(0, 0), 0); n[^1] = V.UnitY;
            var t = new int[NR * NA * 6]; Parallel.For(0, NR, Crew.Options, i => { for (int j = 0; j < NA; j++) { int q = (i * NA + j) * 6, a = i * NA + j, b = i * NA + (j + 1) % NA, c = a + NA, d = b + NA; t[q] = a; t[q + 1] = b; t[q + 2] = c; t[q + 3] = b; t[q + 4] = d; t[q + 5] = c; } }); m = new Mesh(p, n, t, new byte[t.Length / 3]);
        }
        S.All.Add(new Inst(m, M4.Identity, ground) { Seed = 1 });
        if (slab > 0) { var b = new Mb(); const int A = 96, J = 9; V P(int i, int j) { float a = i * 2 * Pi / A, t = j / (float)J, rr = R * (1 - MathF.Pow(t, 1.6f)) * (j == 0 ? 1 : .86f + .3f * Hash(i % A, j, 8, gseed)); float x = MathF.Cos(a) * rr, z = MathF.Sin(a) * rr; return j == 0 ? V3(MathF.Cos(a) * R, H(MathF.Cos(a) * R, MathF.Sin(a) * R), MathF.Sin(a) * R) : V3(x, -U * .15f - t * R * .95f * (.8f + .4f * Hash(i % A / 3, j, 9, gseed)), z); } for (int i = 0; i < A; i++) for (int j = 0; j < J; j++) b.Quad(P(i, j), P(i + 1, j), P(i + 1, j + 1), P(i, j + 1), 1); S.All.Add(new Inst(b.Done(), M4.Identity, ground)); }
        if (Sea > -1e8f) S.All.Add(new Inst(new Mb().Disc(V3(0, Sea, 0), slab > 0 ? slab : U * 900, 90, 0).Done(), M4.Identity, new[] { new Mat(K.Water, E.WaterC, scale: Place == "mirror" ? .10f : 1) }));
    }
}
