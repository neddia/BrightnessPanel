using System.IO;
using System.IO.Compression;

namespace Brightness;

/// <summary>Models made by others (all public domain, see README): people, animals and their belongings, in meters.
/// models.bin holds them with their skeletons and a few poses each; tools/models packs it. Several of them put together make
/// one Solid, which Sculpt lights like every other model, so they shade and stand in front of each other.</summary>
sealed partial class Painter
{
    sealed class Model
    {
        public V3[] At = Array.Empty<V3>(); public ushort[] Tri = Array.Empty<ushort>(); public byte[] Col = Array.Empty<byte>(); public (C Col, int Kind)[] Paints = Array.Empty<(C, int)>();   // kind 1: shines, 2: cloth, may get another color
        public byte[] Joint = Array.Empty<byte>(), Weight = Array.Empty<byte>(); public readonly Dictionary<string, Pose> Poses = new();
    }
    /// <summary>Hand: where the right hand is. Hip: how high the hip joints are.</summary>
    sealed record Pose(V3 Hand, double Hip, float[] Joints);

    static readonly Lazy<Dictionary<string, Model>> models = new(() =>
    {
        using var raw = typeof(Painter).Assembly.GetManifestResourceStream("models.bin")!; using var r = new BinaryReader(new BufferedStream(new DeflateStream(raw, CompressionMode.Decompress))); var all = new Dictionary<string, Model>();
        int[] Row(int n) { var a = r.ReadBytes(n); var b = r.ReadBytes(n); var v = new int[n]; int sum = 0; for (int i = 0; i < n; i++) v[i] = sum += (short)(a[i] | b[i] << 8); return v; }   // stored as differences
        for (int left = r.ReadByte(); left > 0; left--)
        {
            var m = new Model(); all[r.ReadString()] = m; int nv = r.ReadUInt16(), nt = r.ReadUInt16(), nc = r.ReadByte(), nj = r.ReadByte(), np = r.ReadByte(); V3 mid_ = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); double k = r.ReadSingle();
            m.Paints = new (C, int)[nc]; for (int i = 0; i < nc; i++) m.Paints[i] = (new(r.ReadByte() / 255.0, r.ReadByte() / 255.0, r.ReadByte() / 255.0), r.ReadByte()); m.Col = r.ReadBytes(nt);
            int[] x = Row(nv), y = Row(nv), z = Row(nv); m.At = new V3[nv]; for (int i = 0; i < nv; i++) m.At[i] = mid_ + new V3((short)x[i], (short)y[i], (short)z[i]) * k;
            int[] a = Row(nt), b = Row(nt), c = Row(nt); m.Tri = new ushort[nt * 3]; for (int i = 0; i < nt; i++) { m.Tri[i * 3] = (ushort)a[i]; m.Tri[i * 3 + 1] = (ushort)b[i]; m.Tri[i * 3 + 2] = (ushort)c[i]; }
            if (nj > 0) { m.Joint = r.ReadBytes(nv * 4); m.Weight = r.ReadBytes(nv * 4); }
            for (int i = 0; i < np; i++) { var name = r.ReadString(); V3 hand = new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); double hip = r.ReadSingle(); var j = new float[nj * 12]; for (int q = 0; q < j.Length; q++) j[q] = r.ReadSingle(); m.Poses[name] = new(hand, hip, j); }
        }
        return all;
    });

    /// <summary>One model in a scene. Yaw 0 looks at the viewer, a quarter turn looks right. Tip: nose down. Cloth: its own color for clothes.</summary>
    sealed record Part(string Model, double X, double Z, double Yaw = 0, string Pose = "", double Y = 0, double Size = 1, double Tip = 0, double Roll = 0, C? Cloth = null)
    {
        public V3 Place(V3 p)
        {
            p *= Size; double c = Math.Cos(Tip), s = Math.Sin(Tip); p = new V3(p.X, p.Y * c + p.Z * s, p.Z * c - p.Y * s).Roll(Roll).Yaw(Yaw); return new(p.X + X, p.Y + Y, p.Z + Z);
        }
        public Pose Stance => models.Value[Model].Poses[Pose];
        /// <summary>Where its right hand is in the scene.</summary>
        public V3 Hand => Place(Stance.Hand);
    }

    /// <summary>Triangles, sorted into boxes within boxes so a line of sight only has to look at a few of them.</summary>
    sealed class Solid
    {
        readonly V3[] a, e1, e2; readonly V3[] normal; readonly Skin[] skin; readonly int[] order; readonly List<(V3 Lo, V3 Hi, int Left, int From, int Count)> boxes = new();
        public V3 Lo => boxes[0].Lo; public V3 Hi => boxes[0].Hi;

        /// <summary>thin: rods (a fishing rod, a rope) as (from, to, thickness, color).</summary>
        public Solid(IEnumerable<Part> parts, Func<C, C> tone, double lamp, IEnumerable<(V3 A, V3 B, double R, C Col)>? thin = null)
        {
            var pa = new List<V3>(); var pb = new List<V3>(); var pc = new List<V3>(); var sk = new List<Skin>();
            foreach (var part in parts)
            {
                var m = models.Value[part.Model]; var pose = part.Stance; var v = new V3[m.At.Length]; int n = v.Length;
                for (int i = 0; i < n; i++)
                {
                    var p = m.At[i]; if (pose.Joints.Length > 0)
                    {
                        double x = 0, y = 0, z = 0, sum = 0; for (int q = 0; q < 4; q++)
                        {
                            double w = m.Weight[q * n + i]; if (w == 0) continue; sum += w; int o = m.Joint[q * n + i] * 12; var j = pose.Joints;
                            x += w * (j[o] * p.X + j[o + 1] * p.Y + j[o + 2] * p.Z + j[o + 3]); y += w * (j[o + 4] * p.X + j[o + 5] * p.Y + j[o + 6] * p.Z + j[o + 7]); z += w * (j[o + 8] * p.X + j[o + 9] * p.Y + j[o + 10] * p.Z + j[o + 11]);
                        }
                        if (sum > 0) p = new V3(x, y, z) * (1 / sum);
                    }
                    v[i] = part.Place(p);
                }
                var paints = m.Paints.Select(q => q.Kind == 1 && lamp > 0 ? new Skin(new C(1, .74, .36), 0, lamp) : new Skin(tone(q.Kind == 2 && part.Cloth is { } cl ? cl * (.55 + .6 * Math.Max(q.Col.R, Math.Max(q.Col.G, q.Col.B))) : q.Col), .06)).ToArray();
                for (int i = 0; i < m.Col.Length; i++) { pa.Add(v[m.Tri[i * 3]]); pb.Add(v[m.Tri[i * 3 + 1]]); pc.Add(v[m.Tri[i * 3 + 2]]); sk.Add(paints[m.Col[i]]); }
            }
            if (thin != null) foreach (var (f, t, r, col) in thin)
            {
                V3 d = (t - f).Unit, u = d.Cross(Math.Abs(d.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)).Unit, w = d.Cross(u); var s = new Skin(col);
                for (int i = 0; i < 4; i++) { V3 o = (u * Math.Cos(i * 1.571) + w * Math.Sin(i * 1.571)) * r, q = (u * Math.Cos((i + 1) * 1.571) + w * Math.Sin((i + 1) * 1.571)) * r; pa.Add(f + o); pb.Add(t + o); pc.Add(t + q); sk.Add(s); pa.Add(f + o); pb.Add(t + q); pc.Add(f + q); sk.Add(s); }
            }
            int c = pa.Count; a = pa.ToArray(); e1 = new V3[c]; e2 = new V3[c]; normal = new V3[c]; skin = sk.ToArray(); order = Enumerable.Range(0, c).ToArray(); var mid_ = new V3[c];
            for (int i = 0; i < c; i++) { e1[i] = pb[i] - a[i]; e2[i] = pc[i] - a[i]; normal[i] = e1[i].Cross(e2[i]).Unit; mid_[i] = (a[i] + pb[i] + pc[i]) * (1 / 3.0); }
            static double On(V3 p, int k) => k == 0 ? p.X : k == 1 ? p.Y : p.Z;
            void Fill(int at, int from, int count)
            {
                V3 lo = new(1e9, 1e9, 1e9), hi = new(-1e9, -1e9, -1e9); for (int i = from; i < from + count; i++) foreach (var p in new[] { a[order[i]], pb[order[i]], pc[order[i]] }) { lo = new(Math.Min(lo.X, p.X), Math.Min(lo.Y, p.Y), Math.Min(lo.Z, p.Z)); hi = new(Math.Max(hi.X, p.X), Math.Max(hi.Y, p.Y), Math.Max(hi.Z, p.Z)); }
                if (count <= 4) { boxes[at] = (lo, hi, -1, from, count); return; }
                var d = hi - lo; int k = d.X > d.Y && d.X > d.Z ? 0 : d.Y > d.Z ? 1 : 2; Array.Sort(order, from, count, Comparer<int>.Create((i, j) => { int q = On(mid_[i], k).CompareTo(On(mid_[j], k)); return q != 0 ? q : i.CompareTo(j); }));
                int left = boxes.Count; boxes.Add(default); boxes.Add(default); boxes[at] = (lo, hi, left, 0, 0); Fill(left, from, count / 2); Fill(left + 1, from + count / 2, count - count / 2);
            }
            boxes.Add(default); Fill(0, 0, c);
        }

        /// <summary>The first triangle met between near and far; any: whether there is one at all is enough.</summary>
        public bool Meet(V3 o, V3 d, double near, double far, out double t, out int tri, bool any = false)
        {
            t = far; tri = -1; double ix = 1 / d.X, iy = 1 / d.Y, iz = 1 / d.Z; Span<int> todo = stackalloc int[64]; int n = 0; todo[n++] = 0; var all = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(boxes);
            while (n > 0)
            {
                ref var b = ref all[todo[--n]]; double x0 = (b.Lo.X - o.X) * ix, x1 = (b.Hi.X - o.X) * ix, y0 = (b.Lo.Y - o.Y) * iy, y1 = (b.Hi.Y - o.Y) * iy, z0 = (b.Lo.Z - o.Z) * iz, z1 = (b.Hi.Z - o.Z) * iz;
                double en = Math.Max(Math.Max(Math.Min(x0, x1), Math.Min(y0, y1)), Math.Max(Math.Min(z0, z1), near)), ex = Math.Min(Math.Min(Math.Max(x0, x1), Math.Max(y0, y1)), Math.Min(Math.Max(z0, z1), t)); if (en > ex) continue;
                if (b.Left >= 0) { todo[n++] = b.Left; todo[n++] = b.Left + 1; continue; }
                for (int i = b.From; i < b.From + b.Count; i++)
                {
                    int k = order[i]; V3 h = d.Cross(e2[k]); double det = e1[k].Dot(h); if (Math.Abs(det) < 1e-14) continue; double f = 1 / det; V3 s = o - a[k]; double u = f * s.Dot(h); if (u < 0 || u > 1) continue; V3 q = s.Cross(e1[k]); double v = f * d.Dot(q); if (v < 0 || u + v > 1) continue;
                    double tt = f * e2[k].Dot(q); if (tt > near && tt < t) { t = tt; tri = k; if (any) return true; }
                }
            }
            return tri >= 0;
        }
        public V3 Normal(int tri) => normal[tri];
        public Skin Skin(int tri) => skin[tri];

        static readonly V3[] around = Enumerable.Range(0, 7).Select(i => { double z = 1 - (i + .5) / 7 * .92, r = Math.Sqrt(1 - z * z), an = i * 2.39996; return new V3(r * Math.Cos(an), r * Math.Sin(an), z); }).ToArray();
        /// <summary>How open it is around a point, 0..1.</summary>
        public double Open(V3 p, V3 n, double reach)
        {
            V3 u = n.Cross(Math.Abs(n.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)).Unit, w = n.Cross(u); double sum = 0; foreach (var q in around) sum += Meet(p, u * q.X + w * q.Y + n * q.Z, .004, reach, out double t, out _) ? t / reach : 1; return sum / around.Length;
        }
        /// <summary>How much of a light as wide as spread gets here, 0..1.</summary>
        public double Lit(V3 p, V3 to, double far, double spread)
        {
            V3 u = to.Cross(Math.Abs(to.Y) < .9 ? new V3(0, 1, 0) : new V3(1, 0, 0)).Unit, w = to.Cross(u); int free = 0;
            for (int i = 0; i < 4; i++) { var d = to + u * (spread * ((i & 1) - .5)) + w * (spread * ((i >> 1) - .5)); if (!Meet(p, d, .004, far, out _, out _, true)) free++; } return free / 4.0;
        }
    }
}
