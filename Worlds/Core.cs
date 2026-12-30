#nullable disable
using V = System.Numerics.Vector3; using M4 = System.Numerics.Matrix4x4; using static Brightness.Worlds.Fn;
using System.Runtime.CompilerServices;
namespace Brightness.Worlds;

/// <summary>Numbers and noise everything else is made with.</summary>
static class Fn
{
    public const float Pi = MathF.PI;
    public static float Sm(float a, float b, float x) { x = Math.Clamp((x - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }
    public static float Mix(float a, float b, float t) => a + (b - a) * t;
    public static V Mix(V a, V b, float t) => a + (b - a) * t;
    public static float Cl(float x, float a = 0, float b = 1) => x < a ? a : x > b ? b : x;
    public static V V3(float x, float y, float z) => new(x, y, z);
    public static float Melt(float a, float b, float k) { float h = Math.Max(k - Math.Abs(a - b), 0) / k; return Math.Min(a, b) - h * h * k * .25f; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float Hash(int x, int y, int z, int s = 0) { uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177 + s * 974711); h = (h ^ (h >> 13)) * 1274126177; h ^= h >> 16; return (h & 0xffffff) / 16777216f; }
    public static float Noise(V p, int s = 0)
    {
        int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y), z = (int)MathF.Floor(p.Z); float u = p.X - x, v = p.Y - y, w = p.Z - z; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); w = w * w * (3 - 2 * w);
        return Mix(Mix(Mix(Hash(x, y, z, s), Hash(x + 1, y, z, s), u), Mix(Hash(x, y + 1, z, s), Hash(x + 1, y + 1, z, s), u), v), Mix(Mix(Hash(x, y, z + 1, s), Hash(x + 1, y, z + 1, s), u), Mix(Hash(x, y + 1, z + 1, s), Hash(x + 1, y + 1, z + 1, s), u), v), w);
    }
    public static float Fbm(V p, int s, int oct) { float a = .5f, r = 0, n = 0; for (int i = 0; i < oct; i++) { r += a * Noise(p, s + i * 17); n += a; a *= .5f; p = p * 2.03f + new V(3.1f, 1.7f, 5.3f); } return r / n; }
    public static float Fbm(float x, float z, int s, int oct) => Fbm(new V(x, .37f, z), s, oct);
    public static float Ridge(float x, float z, int s, int oct) { float a = .5f, r = 0, n = 0, w = 1; for (int i = 0; i < oct; i++) { float q = 1 - Math.Abs(2 * Noise(new V(x, .5f, z), s + i * 13) - 1); q *= q; r += a * q * w; w = Cl(q * 1.6f); n += a; a *= .5f; x = x * 2.1f + 1.3f; z = z * 2.1f + 4.7f; } return r / n; }
    public static V Hsv(float h, float s, float v) { h = ((h % 360) + 360) % 360 / 60; float f(float n) { float k = (n + h) % 6; return v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)); } return Lin(new V(f(5), f(3), f(1))); }
    public static V Lin(V c) => new(MathF.Pow(c.X, 2.2f), MathF.Pow(c.Y, 2.2f), MathF.Pow(c.Z, 2.2f));
    public static float Lum(V c) => c.X * .3f + c.Y * .59f + c.Z * .11f;
    public static V Norm(V v) { float l = v.Length(); return l > 1e-12f ? v / l : V.UnitY; }
    public static void Basis(V n, out V u, out V w) { u = Norm(V.Cross(n, Math.Abs(n.Y) < .9f ? V.UnitY : V.UnitX)); w = V.Cross(n, u); }
}
/// <summary>A generator that can be split, so one choice more here doesn't change everything there.</summary>
sealed class Rnd
{
    public V Lit, A, L, N; public float Z;   // what the painter notes down about a point, to smooth its light afterwards
    ulong s; public Rnd(ulong seed) { s = seed * 0x9E3779B97F4A7C15UL + 0x1234567; for (int i = 0; i < 4; i++) Next(); }
    ulong Next() { s ^= s >> 12; s ^= s << 25; s ^= s >> 27; return s * 2685821657736338717UL; }
    public float F() => (Next() >> 40) / 16777216f; public float R(float a, float b) => a + F() * (b - a); public int I(int n) => (int)(F() * n) % Math.Max(1, n); public int I(int a, int b) => a + I(b - a + 1); public bool P(float p) => F() < p;
    /// <summary>Evenly over orders of magnitude.</summary>
    public float Lg(float a, float b) => MathF.Exp(R(MathF.Log(a), MathF.Log(b)));
    public T Of<T>(params T[] a) => a[I(a.Length)]; public Rnd Split(int k) => new(Next() ^ (ulong)k * 7919);
    public V Ball() { while (true) { var v = new V(R(-1, 1), R(-1, 1), R(-1, 1)); if (v.LengthSquared() <= 1) return v; } }
    public T Weigh<T>(IReadOnlyList<(T V, float W)> l) { float sum = l.Sum(q => q.W), at = F() * sum; foreach (var q in l) if ((at -= q.W) <= 0) return q.V; return l[^1].V; }
}
enum K { Plain, Stone, Wood, Stripe, Check, Willow, Moss, Glass, Metal, Mirror, Paper, Water, Ground, Leaf, Portal, Lamp, Knit, Marble, Tile, Rust }
/// <summary>What something is made of.</summary>
struct Mat { public K Kind; public V C, D; public float Gloss, Emit, Scale; public Mat(K k, V c, V d = default, float gloss = .1f, float emit = 0, float scale = 1) { Kind = k; C = c; D = d; Gloss = gloss; Emit = emit; Scale = scale; } }

struct Node { public V Lo, Hi; public int A, N; }
sealed class Mesh
{
    public V[] P, Nm; public int[] T; public byte[] S; public Node[] B; public V Lo, Hi;
    public Mesh(V[] p, V[] n, int[] t, byte[] s) { P = p; Nm = n; T = t; S = s; Build(); }
    void Build()
    {
        int n = T.Length / 3; var lo = new V[n]; var hi = new V[n]; var c = new V[n]; var o = new int[n];
        for (int i = 0; i < n; i++) { V a = P[T[i * 3]], b = P[T[i * 3 + 1]], d = P[T[i * 3 + 2]]; lo[i] = V.Min(a, V.Min(b, d)); hi[i] = V.Max(a, V.Max(b, d)); c[i] = (lo[i] + hi[i]) * .5f; o[i] = i; }
        B = Bvh.Make(lo, hi, c, o, 4); var t2 = new int[T.Length]; var s2 = new byte[n]; for (int i = 0; i < n; i++) { for (int k = 0; k < 3; k++) t2[i * 3 + k] = T[o[i] * 3 + k]; s2[i] = S[o[i]]; } T = t2; S = s2; if (n > 0) { Lo = B[0].Lo; Hi = B[0].Hi; }
    }
    public bool Meet(V o, V d, float near, ref float far, ref int tri, ref float bu, ref float bv, bool any)
    {
        if (B.Length == 0) return false; V inv = new(1 / d.X, 1 / d.Y, 1 / d.Z); Span<int> st = stackalloc int[64]; int sp = 0; st[sp++] = 0; bool hit = false; ref Node b0 = ref System.Runtime.InteropServices.MemoryMarshal.GetArrayDataReference(B);
        while (sp > 0)
        {
            ref Node nd = ref Unsafe.Add(ref b0, st[--sp]); if (!Bvh.In(nd, o, inv, near, far, out _)) continue;
            if (nd.N == 0) { ref Node l = ref Unsafe.Add(ref b0, nd.A); ref Node r = ref Unsafe.Add(ref b0, nd.A + 1); bool hl = Bvh.In(l, o, inv, near, far, out float tl), hr = Bvh.In(r, o, inv, near, far, out float tr); if (hl && hr) { if (tl < tr) { st[sp++] = nd.A + 1; st[sp++] = nd.A; } else { st[sp++] = nd.A; st[sp++] = nd.A + 1; } } else if (hl) st[sp++] = nd.A; else if (hr) st[sp++] = nd.A + 1; continue; }
            for (int i = nd.A; i < nd.A + nd.N; i++)
            {
                V a = P[T[i * 3]], e1 = P[T[i * 3 + 1]] - a, e2 = P[T[i * 3 + 2]] - a, h = V.Cross(d, e2); float det = V.Dot(e1, h); if (Math.Abs(det) < 1e-20f) continue; float f = 1 / det; V s = o - a; float u = f * V.Dot(s, h); if (u < -1e-5f || u > 1.00001f) continue; V q = V.Cross(s, e1); float v = f * V.Dot(d, q); if (v < -1e-5f || u + v > 1.00001f) continue; float t = f * V.Dot(e2, q);
                if (t > near && t < far) { far = t; tri = i; bu = u; bv = v; hit = true; if (any) return true; }
            }
        }
        return hit;
    }
}
static class Bvh
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool In(in Node b, V o, V inv, float near, float far, out float t) { V a = (b.Lo - o) * inv, c = (b.Hi - o) * inv, l = V.Min(a, c), h = V.Max(a, c); t = Math.Max(Math.Max(l.X, l.Y), Math.Max(l.Z, near)); return t <= Math.Min(Math.Min(h.X, h.Y), Math.Min(h.Z, far)) * 1.00001f; }
    static float On(V v, int k) => k == 0 ? v.X : k == 1 ? v.Y : v.Z;
    public static Node[] Make(V[] lo, V[] hi, V[] c, int[] o, int leaf)
    {
        int n = o.Length; if (n == 0) return Array.Empty<Node>(); var l = new Node[2 * n]; int used = 1;
        void Fill(int at, int from, int count)
        {
            V a = new(1e30f), b = new(-1e30f), ca = a, cb = b; for (int i = from; i < from + count; i++) { int q = o[i]; a = V.Min(a, lo[q]); b = V.Max(b, hi[q]); ca = V.Min(ca, c[q]); cb = V.Max(cb, c[q]); }
            l[at].Lo = a; l[at].Hi = b; if (count <= leaf) { l[at].A = from; l[at].N = count; return; }
            V e = cb - ca; int k = e.X > e.Y && e.X > e.Z ? 0 : e.Y > e.Z ? 1 : 2; float c0 = On(ca, k), w = On(e, k); int mid = from + count / 2;
            if (w > 1e-9f)
            {   // twelve bins, the cheapest cut
                const int Q = 12; Span<int> num = stackalloc int[Q]; var bl = new V[Q]; var bh = new V[Q]; for (int i = 0; i < Q; i++) { num[i] = 0; bl[i] = new(1e30f); bh[i] = new(-1e30f); }
                for (int i = from; i < from + count; i++) { int q = o[i], z = Math.Min(Q - 1, (int)((On(c[q], k) - c0) / w * Q)); num[z]++; bl[z] = V.Min(bl[z], lo[q]); bh[z] = V.Max(bh[z], hi[q]); }
                static float Area(V x, V y) { V d = y - x; return d.X < 0 ? 0 : d.X * d.Y + d.Y * d.Z + d.Z * d.X; }
                float best = 1e30f; int cut = -1; for (int z = 1; z < Q; z++) { V x0 = new(1e30f), y0 = new(-1e30f), x1 = x0, y1 = y0; int nl = 0, nr = 0; for (int i = 0; i < z; i++) { nl += num[i]; x0 = V.Min(x0, bl[i]); y0 = V.Max(y0, bh[i]); } for (int i = z; i < Q; i++) { nr += num[i]; x1 = V.Min(x1, bl[i]); y1 = V.Max(y1, bh[i]); } if (nl == 0 || nr == 0) continue; float cost = nl * Area(x0, y0) + nr * Area(x1, y1); if (cost < best) { best = cost; cut = z; } }
                if (cut > 0) { int i = from, j = from + count - 1; while (i <= j) { if (Math.Min(Q - 1, (int)((On(c[o[i]], k) - c0) / w * Q)) < cut) i++; else (o[i], o[j]) = (o[j--], o[i]); } mid = i; }
            }
            int left = used; used += 2; l[at].A = left; l[at].N = 0; Fill(left, from, mid - from); Fill(left + 1, mid, count - (mid - from));
        }
        Fill(0, 0, n); Array.Resize(ref l, used); return l;
    }
}
sealed class Inst
{
    public Mesh M; public M4 To, Back, NBack; public Mat[] Mats; public bool Hero, Soft; public float Cover, Size; public V Lo, Hi; public int Seed;
    public Inst(Mesh m, M4 to, Mat[] mats) { M = m; To = to; Mats = mats; M4.Invert(to, out Back); NBack = M4.Transpose(Back); Lo = new(1e30f); Hi = new(-1e30f); for (int i = 0; i < 8; i++) { var p = V.Transform(new V((i & 1) == 0 ? m.Lo.X : m.Hi.X, (i & 2) == 0 ? m.Lo.Y : m.Hi.Y, (i & 4) == 0 ? m.Lo.Z : m.Hi.Z), to); Lo = V.Min(Lo, p); Hi = V.Max(Hi, p); } Size = V.TransformNormal(V.UnitY, to).Length(); }
}
struct Hit { public float T, U, W; public int Tri; public Inst I; }
/// <summary>Everything there is, so that everything can shade, mirror and stand on everything.</summary>
sealed class Scene
{
    public readonly List<Inst> All = new(); Inst[] order; Node[] B;
    public void Build() { int n = All.Count; var lo = All.Select(i => i.Lo).ToArray(); var hi = All.Select(i => i.Hi).ToArray(); var c = lo.Zip(hi, (a, b) => (a + b) * .5f).ToArray(); var o = Enumerable.Range(0, n).ToArray(); B = Bvh.Make(lo, hi, c, o, 1); order = o.Select(i => All[i]).ToArray(); }
    public bool Meet(V o, V d, float near, float far, out Hit h, bool any = false)
    {
        h = default; h.T = far; if (B.Length == 0) return false; V inv = new(1 / d.X, 1 / d.Y, 1 / d.Z); Span<int> st = stackalloc int[64]; int sp = 0; st[sp++] = 0; bool hit = false;
        while (sp > 0)
        {
            ref Node nd = ref B[st[--sp]]; if (!Bvh.In(nd, o, inv, near, h.T, out _)) continue;
            if (nd.N == 0) { bool hl = Bvh.In(B[nd.A], o, inv, near, h.T, out float tl), hr = Bvh.In(B[nd.A + 1], o, inv, near, h.T, out float tr); if (hl && hr) { if (tl < tr) { st[sp++] = nd.A + 1; st[sp++] = nd.A; } else { st[sp++] = nd.A; st[sp++] = nd.A + 1; } } else if (hl) st[sp++] = nd.A; else if (hr) st[sp++] = nd.A + 1; continue; }
            for (int i = nd.A; i < nd.A + nd.N; i++) { var it = order[i]; if (any && it.Soft) continue; if (it.M.Meet(V.Transform(o, it.Back), V.TransformNormal(d, it.Back), near, ref h.T, ref h.Tri, ref h.U, ref h.W, any)) { h.I = it; hit = true; if (any) return true; } }
        }
        return hit;
    }
    public static V Normal(in Hit h) { var m = h.I.M; int i = h.Tri * 3; var n = m.Nm[m.T[i]] * (1 - h.U - h.W) + m.Nm[m.T[i + 1]] * h.U + m.Nm[m.T[i + 2]] * h.W; return Norm(V.TransformNormal(n, h.I.NBack)); }
}
