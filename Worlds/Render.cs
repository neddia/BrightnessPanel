#nullable disable
using V = System.Numerics.Vector3; using M4 = System.Numerics.Matrix4x4; using static Brightness.Worlds.Fn;
namespace Brightness.Worlds;

/// <summary>Light and air.</summary>
sealed class Env
{
    public bool Night; public V Top, Mid, Hor, Glow, Sun, SunC, CloudC, CloudS, G1, G2, G3, CoverC, WaterC; public float Fog, FogH = 1e9f, Cover = .5f, CloudScale = 1, SunR = .02f, MoonP = .5f, Stars, Soft = .02f; public int Clouds, Seed; public float Band, Aurora, Bow, Hard = .3f, Around = .8f; public V AuroraC, AuroraD; public bool Disc = true;
    public V Sky(V d, bool full, bool disc = true)
    {
        float y = Math.Max(0, d.Y), v = MathF.Pow(y, .55f); V c = v < .45f ? Mix(Hor, Mid, Sm(0, .45f, v)) : Mix(Mid, Top, Sm(.45f, 1, v)); float s = Math.Max(0, V.Dot(d, Sun)), a = MathF.Acos(Math.Min(1, s));
        c += Glow * ((Night ? .10f : .22f) * MathF.Exp(-a * 7) + (Night ? .03f : .12f) * MathF.Exp(-a * 2)); if (!full) return c;
        if (Night)
        {
            if (Band > 0) { V b = Norm(new V(.35f, .55f, -.4f)); float q = V.Dot(d, b); c += Glow * (.16f * Band * MathF.Exp(-q * q * 14) * Fbm(d * 7, Seed + 5, 5)); }
            V g = d * 190; int x = (int)MathF.Floor(g.X), yy = (int)MathF.Floor(g.Y), z = (int)MathF.Floor(g.Z); float h = Hash(x, yy, z, Seed); if (h > .985f && d.Y > 0) { V w = new V(x + .5f, yy + .5f, z + .5f) - g; c += new V(1, .86f, .66f) * (Stars * Sm(.42f, .05f, w.Length()) * MathF.Pow((h - .985f) / .015f, 3) * 2.2f * Sm(0, .12f, d.Y)); }
        }
        if (Aurora > 0 && d.Y > .02f)
        {   // curtains, seen from below
            float k = 1 / (d.Y + .12f); V p = new(d.X * k, 0, d.Z * k); for (int i = 0; i < 2; i++) { float an = Seed * .7f + i * .5f, s1 = p.X * MathF.Cos(an) + p.Z * MathF.Sin(an), l = p.Z * MathF.Cos(an) - p.X * MathF.Sin(an), w = (Fbm(l * .55f, i * 7, Seed + 21, 3) - .5f) * 3.4f + (Fbm(l * 2.6f, i * 9, Seed + 22, 2) - .5f) * .5f, f = s1 - w - .6f - i * 1.5f; if (f < -.05f || f > 1.4f) continue; float ray = .25f + 1.5f * MathF.Pow(Fbm(l * 11, i * 5, Seed + 23, 3), 2), g = MathF.Exp(-Math.Max(0, f) * 3.6f) * Sm(-.05f, .03f, f) * ray * Sm(.03f, .14f, d.Y) * Sm(.95f, .5f, d.Y) * Sm(4.6f, 2.4f, Math.Abs(l)); c += Mix(AuroraC, AuroraD, Cl(f * 1.3f)) * (g * Aurora * .50f); }
        }
        if (Bow > 0 && Sun.Y < .75f) { float q = MathF.Acos(Cl(-s0(d), -1, 1)); float s0(V v) => V.Dot(v, Sun); float t = (q - .685f) / .055f; if (t is > 0 and < 1) c = Mix(c, Fn.Hsv(265 * (1 - t), .75f, 1), .34f * Bow * Sm(0, .25f, t) * Sm(1, .75f, t) * Sm(0, .1f, d.Y)); }
        if (disc && Disc && a < SunR)
        {
            if (!Night) c = new V(1.6f, 1.55f, 1.4f); else { Basis(Sun, out var u, out var w); float mx = V.Dot(d, u) / SunR, my = V.Dot(d, w) / SunR, mz = MathF.Sqrt(Math.Max(0, 1 - mx * mx - my * my)), lit = Sm(-.05f, .2f, mx * MathF.Sin(MoonP * 6.283f) - mz * MathF.Cos(MoonP * 6.283f)); c = Mix(Mix(Hor, Mid, .5f), new V(1, .82f, .58f) * (.75f + .4f * Fbm(new V(mx, my, mz) * 2.2f, Seed + 3, 4)) * (1 - .3f * Sm(.5f, .62f, Fbm(new V(mx, my, 3) * 1.6f, 77, 3))), lit); }
        }
        if (Clouds > 0 && d.Y > .01f)
        {
            float k = CloudScale / (d.Y + .09f); V p = new(d.X * k, Seed % 91, d.Z * k); float n, soft;
            if (Clouds == 1) { float w = Fbm(p * .5f, Seed, 2); n = Fbm(new V(p.X * .5f + w * 2, p.Y, p.Z * 2 + w), Seed + 9, 6); soft = .32f; } else if (Clouds == 2) { n = Fbm(p * .9f, Seed + 9, 7); soft = .14f; } else { n = .6f * Fbm(p * .6f, Seed + 9, 3) + .4f * Fbm(new V(p.X * 4, p.Y, p.Z * 6), Seed + 11, 3); soft = .14f; }
            float dn = Sm(Cover, Cover + soft, n) * Sm(.01f, .12f, d.Y) * (Clouds == 1 ? .7f : .95f); if (dn > 0) { float n2 = Clouds == 2 ? Fbm((p + new V(Sun.X, 0, Sun.Z) * .28f) * .9f, Seed + 9, 4) : n - .05f; c = Mix(c, Mix(CloudS, CloudC, Cl(.55f + (n - n2) * 4)) + Glow * (Night ? .1f : .15f) * MathF.Exp(-a * 5), dn); }
        }
        return c;
    }
    public V Haze(V d) { V f = Norm(new V(d.X, .02f, d.Z)); return Mix(Sky(f, false), Hor, .3f); }
}
sealed partial class World
{
    public Scene S = new(); public Env E, Other; public List<(V C, float R, V Col, float D, int Seed)> Puffs = new(); public List<(V P, V C, float R)> Lights = new(); public int Seed; public float U = 1;   // U: about how big things are here
    // ---- what a point is made of ----
    V Base(in Hit h, V p, V n, Env e, out Mat m, out V q)
    {
        m = h.I.Mats[Math.Min(h.I.M.S[h.Tri], h.I.Mats.Length - 1)]; q = V.Transform(p, h.I.Back); V c = m.C; float k = m.Scale;
        switch (m.Kind)
        {
            case K.Ground: c = GroundColor(p, n, e); break;
            case K.Stone: c *= .62f + .7f * Fbm(q * 7 * k, 41, 5); c *= 1 - .4f * Sm(.03f, 0, Math.Abs(Fbm(q * 3 * k, 43, 4) - .5f)); break;
            case K.Wood: c *= .65f + .6f * Fbm(new V(q.X * 26 * k, q.Y * 3 * k, q.Z * 26 * k), 44, 4); break;
            case K.Stripe: c = Mix(m.C, m.D, Sm(-.12f, .12f, MathF.Sin((q.Y * 26 + q.X * 3) * k))); break;
            case K.Check: { V g = q * (9 * k); c = ((int)MathF.Floor(g.X) + (int)MathF.Floor(g.Y) + (int)MathF.Floor(g.Z) & 1) == 0 ? m.C : m.D; break; }
            case K.Willow: { float a = Math.Abs(Fbm(q * 5.5f * k, 45, 3) - .5f), b = Fbm(q * 17 * k, 46, 3); c = Mix(m.C, m.D, Math.Max(Sm(.028f, .016f, a), Sm(.60f, .66f, b) * Sm(.14f, .06f, a))); if (Math.Abs(q.Y - .06f) < .012f || Math.Abs(q.Y - .90f) < .012f) c = m.D; break; }
            case K.Moss: { float f = Fbm(q * 34 * k, 47, 4); c *= .45f + 1.05f * f; if (Fbm(q * 60 * k, 48, 2) > .68f) c = Mix(c, m.D, .75f); break; }
            case K.Leaf: c *= .6f + .8f * Fbm(q * 9 * k, 49, 3); break;
            case K.Knit: { float r = q.Y * 46 * k, a = MathF.Atan2(q.X, q.Z) * 22; float w = MathF.Sin(r + Math.Abs(MathF.Sin(a)) * 2.4f); bool band = ((int)MathF.Floor(q.Y * 7 * k) & 1) == 0; c = (band ? m.C : m.D) * (.72f + .30f * w); break; }
            case K.Marble: { float v = MathF.Sin(q.Y * 9 * k + 9 * Fbm(q * 3 * k, 50, 5)); c = Mix(m.C, m.D, MathF.Pow(1 - Math.Abs(v), 5) * .8f); break; }
            case K.Tile: { V g = q * (22 * k); float jx = Math.Abs(g.X + g.Z - MathF.Round(g.X + g.Z)), jy = Math.Abs(g.Y - MathF.Round(g.Y)); c *= .85f + .3f * Hash((int)MathF.Round(g.X + g.Z), (int)MathF.Round(g.Y), 3); if (jx < .06f || jy < .06f) c *= .55f; break; }
            case K.Rust: c = Mix(m.C, new V(.24f, .09f, .035f), Sm(.42f, .62f, Fbm(q * 6 * k, 51, 5))); break;
            case K.Paper: c *= .93f + .12f * Fbm(q * 40 * k, 52, 2); break;
        }
        if (h.I.Cover > 0 && m.Kind is not (K.Portal or K.Lamp or K.Water or K.Ground or K.Glass) && m.Emit < .5f) { float w = p.X * .37f / Math.Max(.5f, h.I.Size) * 4; float a = Sm(.42f, .62f, n.Y + (Fbm(p * (5 / Math.Max(.4f, h.I.Size)), 53, 4) - .5f) * .7f - (1 - h.I.Cover) * .8f); if (a > 0) { c = Mix(c, e.CoverC * (.85f + .3f * Fbm(p * (30 / Math.Max(.4f, h.I.Size)), 54, 3)), a); m.Gloss *= 1 - a; } }
        return c;
    }
    V Light(V p, V n, Env e, Rnd r, bool indirect)
    {
        V sum = default; V sd = Norm(e.Sun + r.Ball() * e.Soft); float nl = V.Dot(n, sd), eps = U * 2e-4f; V o = p + n * eps; if (nl > 0 && !S.Meet(o, sd, eps, 1e6f, out _, true)) sum += e.SunC * nl * CloudShade(p, e); V sun = e.Soft > .1f ? default : sum;
        if (indirect) { V d = Norm(n + Norm(r.Ball()) * .999f); if (S.Meet(o, d, eps, U * 60, out var h)) { V b = h.I.Mats[Math.Min(h.I.M.S[h.Tri], h.I.Mats.Length - 1)] is { } m && m.Kind == K.Ground ? GroundColor(o + d * h.T, V.UnitY, e) : m.C; sum += b * (e.Mid * .26f + e.SunC * .11f) + V.Min(m.C * (m.Emit * .8f), new V(1.2f)); } else sum += e.Sky(d, false) * e.Around; }
        if (Lights.Count > 0)
        {   // one of the nearer lamps, picked by how much it does
            float tot = 0; Span<float> w = stackalloc float[Math.Min(Lights.Count, 64)]; for (int i = 0; i < w.Length; i++) { var l = Lights[i]; float d2 = (l.P - p).LengthSquared(); w[i] = l.R * l.R / (l.R * l.R * .15f + d2) * Lum(l.C); if (d2 > l.R * l.R * 60) w[i] = 0; tot += w[i]; }
            if (tot > 1e-5f) { float at = r.F() * tot; int k = 0; for (; k < w.Length - 1; k++) if ((at -= w[k]) <= 0) break; if (w[k] > 0) { var l = Lights[k]; V d = l.P + r.Ball() * l.R * .05f - p; float len = d.Length(); d /= len; float nd = V.Dot(n, d) * .85f + .15f; if (nd > 0 && !S.Meet(o, d, eps, len - l.R * .16f, out _, true)) sum += V.Min(l.C * (nd * l.R * l.R / (l.R * l.R * .15f + len * len) * tot / w[k]), new V(5)); } }
        }
        r.Lit = sum - sun; return sum;
    }
    float CloudShade(V p, Env e) => e.Night || e.Clouds < 2 ? 1 : 1 - .5f * Sm(.5f, .62f, Fbm(p.X / U * .09f + 7, p.Z / U * .09f, Seed + 61, 3));
    public V Trace(V o, V d, Env e, Rnd r, int depth, bool primary)
    {
        float near = U * 1e-4f; bool hit = S.Meet(o, d, near, 1e7f, out var h); float t = hit ? h.T : 1e7f; V c; bool note = depth == 0; if (note) { r.A = r.L = default; r.N = V.UnitY; r.Z = t; } V al = default, lt = default, nt = V.UnitY;
        if (!hit) c = e.Sky(d, true, true);
        else
        {
            V p = o + d * t, n = Scene.Normal(h); V b = Base(h, p, n, e, out var m, out var q); if (m.Kind != K.Water && V.Dot(n, d) > 0) n = -n;
            if (m.Kind == K.Portal)
            {   // the same place at another time
                if (depth > 3) c = Other.Hor; else c = Trace(p + d * (U * .01f), d, e == E ? Other : E, r, depth + 1, primary) * 1.15f + m.C * .05f;
            }
            else if (m.Kind == K.Water)
            {
                float far = t / U, k = 7 / U, amp = .05f / (1 + far * .25f) * m.Scale; V w = p * k; float n0 = Fbm(w, 70, 3), nx = Fbm(w + new V(.12f, 0, 0), 70, 3), nz = Fbm(w + new V(0, 0, .12f), 70, 3); n = Norm(new V(-(nx - n0) * amp * 12, 1, -(nz - n0) * amp * 12)); V rd = V.Reflect(d, n); if (rd.Y < .002f) rd.Y = .002f;
                float fr = .03f + .97f * MathF.Pow(1 - Math.Max(0, -V.Dot(d, n)), 5); V refl = depth < 3 ? Trace(p + n * near * 3, Norm(rd), e, r, depth + 1, false) : e.Sky(rd, false); V deep = m.C * (Lum(e.Mid) * 1.2f + Lum(e.SunC) * .45f);
                if (depth < 2 && S.Meet(p, d, near * 4, 1e7f, out var hb)) { V pb = p + d * hb.T; float a = MathF.Exp(-hb.T / U * 5f); V nb = Scene.Normal(hb); deep = Mix(deep, Base(hb, pb, nb, e, out _, out _) * (e.Mid * .6f + e.SunC * .45f) * (V.One * .5f + m.C), a * .85f); float foam = Sm(.035f, 0, hb.T / U * -d.Y) * .5f; deep = Mix(deep, Lin(new V(.95f)) * (e.Mid * .7f + e.SunC * .5f), foam); }
                c = Mix(deep, refl, Math.Min(.92f, fr + .06f));
            }
            else if (m.Kind == K.Glass && depth < 6)
            {
                float fr = .06f + .94f * MathF.Pow(1 - Math.Abs(V.Dot(d, n)), 4); V refl = depth < 2 ? Trace(p + n * near * 3, V.Reflect(d, n), e, r, depth + 2, false) : e.Sky(V.Reflect(d, n), false); c = Mix(Trace(p + d * near * 8, d, e, r, depth + 1, primary) * Mix(V.One, m.C, .30f) + m.C * (Lum(e.Mid) * .05f), refl, Math.Min(.85f, fr)); V hv = Norm(e.Sun - d); c += e.SunC * MathF.Pow(Math.Max(0, V.Dot(n, hv)), 300) * 3;
            }
            else
            {
                if (m.Kind == K.Ground) n = GroundBump(p, n, t);
                V li = Light(p, n, e, r, depth < 3); c = b * li; al = b; lt = r.Lit; nt = n; if (m.Kind is K.Leaf or K.Paper or K.Moss) c += b * e.SunC * (.18f * Math.Max(0, -V.Dot(n, e.Sun) * .5f + .5f));
                if (m.Kind is K.Metal or K.Mirror && depth < 3) { V rf = V.Reflect(d, Norm(n + r.Ball() * (m.Kind == K.Mirror ? 0 : .06f))); V rc = Trace(p + n * near * 3, rf, e, r, depth + 2, false); c = Mix(c, rc * Mix(m.C, V.One, .25f) * 1.25f, m.Kind == K.Mirror ? .92f : .72f); al *= m.Kind == K.Mirror ? .08f : .28f; }
                else if (m.Gloss > .3f && depth < 2) { float fr = .035f + .6f * MathF.Pow(1 - Math.Max(0, -V.Dot(d, n)), 5); if (fr > .02f) c = Mix(c, Trace(p + n * near * 3, V.Reflect(d, n), e, r, depth + 2, false), fr * m.Gloss); al *= 1 - fr * m.Gloss; V hv = Norm(e.Sun - d); c += e.SunC * (MathF.Pow(Math.Max(0, V.Dot(n, hv)), 90) * m.Gloss * .8f); }
                if (m.Emit > 0) { float fc = h.I.Hero ? .42f + .68f * MathF.Pow(Math.Abs(V.Dot(d, n)), .8f) - .10f * Sm(.8f, 1, MathF.Sin(q.Y * 60)) : 1; c = Mix(c, m.C * (m.Emit * fc), Cl(m.Emit * (e.Night ? 1 : .55f))); al *= 1 - Cl(m.Emit * (e.Night ? 1 : .55f)); } 
            }
            float hgt = Math.Max(0, (o.Y + p.Y) * .5f); float f = 1 - MathF.Exp(-t * e.Fog * MathF.Exp(-hgt / e.FogH)); c = Mix(c, e.Haze(d), f); al *= 1 - f;
        }
        if (Puffs.Count > 0 && depth < 2) foreach (var (pc, pr, col, den, sd) in Puffs)
        {   // soft balls of cloud
            V oc = pc - o; float b = V.Dot(oc, d); if (b < 0 && oc.LengthSquared() > pr * pr) continue; float d2 = oc.LengthSquared() - b * b; if (d2 > pr * pr) continue; float half = MathF.Sqrt(pr * pr - d2), t0 = Math.Max(0, b - half), t1 = Math.Min(t, b + half); if (t1 <= t0) continue;
            const int N = 7; float st = (t1 - t0) / N, od = 0, lit = 0, wsum = 0, jit = r.F(); for (int i = 0; i < N; i++) { V m = o + d * (t0 + (i + jit) * st) - pc; float l = m.Length() / pr; V w = (m + pc) / (pr * .62f); float nz = Fbm(w, 71, 5), dn = Sm(.0f, .30f, 1 - l - (1 - nz) * .95f + .12f); if (dn <= 0) continue; float tr = MathF.Exp(-od); od += dn * st / pr * den * 4.5f; float k = tr * dn; lit += k * Cl(.5f + .5f * V.Dot(m / pr, e.Sun) + (nz - .5f) * .8f + m.Y / pr * .2f); wsum += k; } if (wsum <= 0) continue;
            float a = 1 - MathF.Exp(-od); lit /= wsum; V cc = col * (e.Mid * .55f + e.SunC * (.10f + .62f * lit) + e.Hor * .25f); float f = 1 - MathF.Exp(-b * e.Fog); c = Mix(c, Mix(cc, e.Haze(d), f), a); al *= 1 - a;
        }
        if (note) { r.A = al; r.L = lt; r.N = nt; r.Z = t; } return c;
    }
    // ---- a whole picture ----
    public V Eye, Fwd, Right, Up; public float Fov = .7f, Roll;
    public void Look(V eye, V at, float fov, V? up = null) { Eye = eye; Fwd = Norm(at - eye); V u = up ?? V.UnitY; if (Math.Abs(V.Dot(u, Fwd)) > .995f) u = -V.UnitZ; Right = Norm(V.Cross(Fwd, u)); Up = V.Cross(Right, Fwd); Fov = fov; }
    public V Ray(float x, float y, int w, int h) { float k = MathF.Tan(Fov * .5f), a = w / (float)h; return Norm(Fwd + Right * ((x / w * 2 - 1) * k * a) + Up * ((1 - y / h * 2) * k)); }
    /// <summary>Blue, green, red and an empty byte for each pixel. Few rays for each, so the light that came by way of other things, which is the grainy part, is smoothed over its neighbors on the same surface; everything else stays sharp.</summary>
    public byte[] Paint(int w, int h, int g = 2)
    {
        var col = new V[w * h]; var alb = new V[w * h]; var lit = new V[w * h]; var nrm = new V[w * h]; var dep = new float[w * h];
        Parallel.For(0, h, Crew.Options, y =>
        {
            var r = new Rnd((ulong)(y * 7919 + Seed)); for (int x = 0; x < w; x++)
            {
                V c = default, a = default, l = default, n = default; float z = 1e9f; for (int s = 0; s < g * g; s++) { V d = Ray(x + (s % g + r.F()) / g, y + (s / g + r.F()) / g, w, h), q = Trace(Eye, d, E, r, 0, true); if (InAir != "") q = Drifting(q, d, r.Z); c += V.Min(q, new V(3)); a += r.A; l += V.Min(r.L, new V(6)); n += r.N; z = Math.Min(z, r.Z); }
                int i = y * w + x; float k = 1f / (g * g); col[i] = c * k; alb[i] = a * k; lit[i] = l * k; nrm[i] = Norm(n); dep[i] = z;
            }
        });
        var from = lit; var to = new V[w * h]; float px1 = 2 * MathF.Tan(Fov * .5f) / h; float[] ker = { .0625f, .25f, .375f, .25f, .0625f };
        for (int step = 1; step <= 8; step *= 2)
        {
            var src = from; var dst = to; int st = step; Parallel.For(0, h, Crew.Options, y =>
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x; if (alb[i].X + alb[i].Y + alb[i].Z < 1e-4f) { dst[i] = src[i]; continue; } V n = nrm[i], sum = default; float z = dep[i], tol = z * px1 * st * 6 + z * .002f, ws = 0;
                    for (int dy = -2; dy <= 2; dy++) { int yy = y + dy * st; if (yy < 0 || yy >= h) continue; for (int dx = -2; dx <= 2; dx++) { int xx = x + dx * st; if (xx < 0 || xx >= w) continue; int j = yy * w + xx; if (alb[j].X + alb[j].Y + alb[j].Z < 1e-4f) continue; float dn = V.Dot(n, nrm[j]); if (dn < .5f) continue; dn *= dn; dn *= dn; dn *= dn; float dz = Math.Abs(dep[j] - z) / tol; if (dz > 3) continue; float k = ker[dy + 2] * ker[dx + 2] * dn / (1 + dz * dz); sum += src[j] * k; ws += k; } }
                    dst[i] = ws > 0 ? sum / ws : src[i];
                }
            }); (from, to) = (dst, src == lit ? new V[w * h] : src);
        }
        double sum = 0; int cnt = 0; for (int i = 0; i < col.Length; i += 37) { sum += Math.Log(.004 + Lum(V.Min(V.Max(default, col[i]), V.One))); cnt++; } float mean = (float)Math.Exp(sum / cnt), gain = E.Night ? Cl(MathF.Pow(.085f / mean, .30f), .85f, 1.2f) : Cl(MathF.Pow(.34f / mean, .45f), .86f, 1.5f);   // a murky one a little lighter, a glaring one a little darker
        var px = new byte[w * h * 4]; Parallel.For(0, h, Crew.Options, y => { var r = new Rnd((ulong)(y * 31 + 7)); for (int x = 0; x < w; x++) { int i = y * w + x; V c = V.Max(default, col[i] + alb[i] * (from[i] - lit[i])); c = Grade(c * gain, x / (float)w - .5f, y / (float)h - .5f); float d = r.F() - .5f; px[i * 4] = B(c.Z, d); px[i * 4 + 1] = B(c.Y, d); px[i * 4 + 2] = B(c.X, d); } });
        return px; static byte B(float v, float d) => (byte)Cl(MathF.Pow(Cl(v), 1 / 2.2f) * 255 + d + .5f, 0, 255);
    }
    V Grade(V c, float x, float y)
    {
        c *= E.Night ? 1.75f : 1.10f; float l = Math.Max(c.X, Math.Max(c.Y, c.Z)); if (l > .6f) { float k = .6f + .4f * (1 - MathF.Exp(-(l - .6f) / .4f)); c = Mix(c * (k / l), new V(k), Sm(1.2f, 5, l) * .45f); }
        c = V.Max(default, Mix(new V(Lum(c)), c, 1.10f)); c = new V(Bend(c.X, E.Hard), Bend(c.Y, E.Hard), Bend(c.Z, E.Hard)); if (E.Night) c.Z = Math.Min(c.Z, Calm(c)); return c * (1 - .35f * (x * x + y * y));
        static float Bend(float v, float k) { float g = MathF.Pow(Cl(v), 1 / 2.2f); return MathF.Pow(Mix(g, g * g * (3 - 2 * g), k), 2.2f); }   // darker darks, lighter lights
    }
}
