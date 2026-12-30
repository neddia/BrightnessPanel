namespace Brightness;

/// <summary>Puts a Saga on the land. Nothing here knows a story by name: everyone is placed by what they are doing to whom, then
/// come their belongings and what has happened before, and at last the scene is measured and framed. It is laid out in meters
/// around its middle (x right, z away), all of it one Solid.</summary>
sealed partial class Painter
{
    readonly Saga? plot; double plotScale, plotPitch, plotUnit, plotHeight, plotMid, plotRoom; int plotDir = 1; bool flat;   // pixels to a meter; how far we look down on it; world units to a meter; its middle; on a ledge of its own
    bool OnWater => plot is { Day.Afloat: true } && style != "Sea of clouds"; Saga.World Now => dark ? plot!.Night : plot!.Day;

    readonly List<Part> cast = new(); readonly List<(V3 A, V3 B, double R, C Col)> rods = new(); readonly List<(V3 At, double Size, bool Fire)> flames = new(); readonly List<(double X, double Z, bool Left, double Dir)> prints = new(); readonly List<(V3 At, double Size)> smoke = new();
    readonly List<(double X, double Z, double Half)> taken = new(); readonly HashSet<int> placed = new(); C cloth; V3? bob; string away = "";

    // ---- laying it out ----

    /// <summary>How high the land is there, in meters above the middle.</summary>
    double? deck;
    double Rise(double x, double z) => deck ?? (flat || OnWater || style == "Sea of clouds" ? 0 : Math.Clamp((Height((spot!.Value.X - W / 2.0) / F * spot.Value.Z + x * plotUnit, spot.Value.Z + z * plotUnit, 7) - plotHeight) / plotUnit, -3.5, 2.5));
    static double Toward(double x, double z, double tx, double tz) => Math.Atan2(tx - x, z - tz);
    Part Add(string model, double x, double z, double yaw = 0, string pose = "", double y = 0, double size = 1, double tip = 0, double roll = 0, C? cloth = null)
    {
        x -= plotMid; double up = Rise(x * plotDir, z); if (deck == null && !OnWater && model is "pickup" or "wreckcar" or "rocket" or "boat" or "tent") for (int i = 0; i < 8; i++) up = Math.Min(up, Rise(x * plotDir + Math.Cos(i * .785) * 1.5, z + Math.Sin(i * .785) * 1.2) + .12);   // big ones rest on the lowest ground under them
        var p = new Part(model, x * plotDir, z, yaw * plotDir, pose, y + up, size, tip, roll * plotDir, cloth); cast.Add(p); return p;
    }
    V3 In3(double x, double y, double z) => new((x - plotMid) * plotDir, y + Rise((x - plotMid) * plotDir, z), z);
    void Fire(double x, double z) { Add("fire", x, z); taken.Add((x, z, .5)); if (dark) flames.Add((In3(x, .30, z), 1, true)); }
    void LanternAt(double x, double z, double y = 0) { Add("lantern", x, z, .3, y: y); if (dark) flames.Add((In3(x, y + .24, z), 1, false)); }
    /// <summary>One held in the hand of a person.</summary>
    void LanternIn(Part who) { var h = who.Hand; cast.Add(new("lantern", h.X, h.Z, .3, "", h.Y - .44)); if (dark) flames.Add((new(h.X, h.Y - .22, h.Z), 1, false)); }
    /// <summary>Footsteps from one place to another.</summary>
    void Steps(double x0, double z0, double x1, double z1_, double bend = .6)
    {
        double len = Math.Sqrt((x1 - x0) * (x1 - x0) + (z1_ - z0) * (z1_ - z0)); int n = (int)(len / .42);
        (double X, double Z) On(double t) => (Mix(x0, x1, t), Mix(z0, z1_, t) + Math.Sin(t * Math.PI) * bend);
        for (int i = 0; i < n; i++) { var a = On(i / (double)n); var b = On((i + 1.0) / n); prints.Add(((a.X - plotMid) * plotDir, a.Z, i % 2 == 0, Math.Atan2(b.Z - a.Z, (b.X - a.X) * plotDir))); }
    }

    /// <summary>Half its length, nose to middle.</summary>
    static double Half(string who) => who switch { "fox" => .85, "dog" => .55, "wolf" => 1.0, "stag" => 1.15, "deer" => 1.0, "horse" => 1.4, "cow" => 1.25, "sheep" => .75, "llama" => .8, "trex" => 3.4, "triceratops" => 2.9, "shark" => 1.6, _ => .45 };
    /// <summary>The nearest thing to it that this model can do.</summary>
    static string Can(string who, string pose)
    {
        var p = models.Value[who].Poses; foreach (var q in new[] { pose, pose switch { "run" => "walk", "walk" => "run", "eat" => "reach", "alert" or "gaze" => "stand", "floor" or "sit" or "kneel" or "hold" or "wave" or "point" => "alert", _ => "stand" }, "stand" }) if (p.ContainsKey(q)) return q; return p.Keys.First();
    }
    /// <summary>One of them, doing something. A herd comes along behind its first.</summary>
    Part Put(int i, double x, double z, double yaw, string pose, double y = 0)
    {
        var b = Now.All[i]; placed.Add(i); double h = pose == "lie" ? .95 : Half(b.Model); taken.Add((x, z, h));
        if (!b.Alive)
        {
            var can = models.Value[b.Model].Poses.ContainsKey("dead"); return can ? Add(b.Model, x, z, yaw, "dead", y) : Add(b.Model, x, z, yaw, "stand", y + .22, roll: 1.45);
        }
        if (b.Count > 1) { var r = new Random(plot!.Seed ^ i); int side = Math.Sin(yaw) > 0 ? -1 : 1; for (int j = 1; j < b.Count; j++) { double hx = x + side * j * (h * 1.5 + .2), hz = z + (j % 2 == 0 ? .5 : 1.5) + R(r, -.2, .2); Add(b.Model, hx, hz, yaw + R(r, -.35, .35), Can(b.Model, j % 2 == 0 ? pose : "stand"), size: R(r, .86, 1)); taken.Add((hx, hz, h)); } }
        return Add(b.Model, x, z, yaw, Can(b.Model, pose), y, cloth: b.Person ? cloth : null);
    }
    /// <summary>Two of them, left and right of a point, with so much room between their noses. Turned: how b stands to a (1 facing, -1 with its back to it).</summary>
    (Part A, Part B) Two(int a, string pa, int b, string pb, double gap, int turned = 1, double at = 0, double z = -.3)
    {
        var all = Now.All; double ha = pa == "lie" ? .95 : Half(all[a].Model), hb = pb == "lie" ? .95 : Half(all[b].Model), whole = 2 * ha + gap + 2 * hb, x0 = at - whole / 2;
        return (Put(a, x0 + ha, z, 1.32, pa), Put(b, x0 + 2 * ha + gap + hb, z - .1, pb == "lie" ? 1.35 : -1.32 * turned, pb));
    }
    /// <summary>Somebody by the fire, on the side of an angle (0 right, a quarter turn away from us).</summary>
    void By(int i, double fx, double fz, double angle)
    {
        var b = Now.All[i]; double d = 1.25 + Half(b.Model) * (b.Sits ? .4 : 1), x = fx + Math.Cos(angle) * d, z = fz + Math.Sin(angle) * d; Put(i, x, z, Toward(x, z, fx, fz), b.Sits ? "floor" : "alert");
    }
    /// <summary>Somewhere further out where nobody stands yet.</summary>
    double Free(double x, double z, double half) { int s = x < 0 ? -1 : 1; for (int i = 0; i < 60 && taken.Any(t => Math.Abs(t.X - x) < t.Half + half + .15 && Math.Abs(t.Z - z) < 1.3); i++) x += s * .3; return x; }
    void Grave(double x, double z) { Add("marker", x, z, .25, roll: .04); var soil = style is "Dunes" ? C.Lerp(sandShade, sandLit, .6) : C.Lerp(new(.40, .31, .23), rockShade, .35); var foot = In3(x, 0, z - .75); for (int i = -3; i <= 3; i++) { double q = Math.Sqrt(1 - i * i / 14.0); rods.Add((foot + new V3((.1 + i * .10) * plotDir, .13 * q - .07, .55 * q), foot + new V3((.2 + i * .10) * plotDir, .13 * q - .07, -.55 * q), .11, soil)); } taken.Add((x, z, .7)); }

    void Compose()
    {
        cast.Clear(); rods.Clear(); flames.Clear(); prints.Clear(); smoke.Clear(); taken.Clear(); placed.Clear(); bob = null; away = "";
        var w = Now; var r = new Random(plot!.Seed ^ 77); C[] bright = { new(.88, .30, .22), new(.95, .66, .20), new(.20, .52, .60), new(.92, .90, .84), new(.36, .48, .30), new(.80, .40, .52) }; int ci = r.Next(bright.Length); cloth = bright[ci];
        if (w.Afloat) { InBoat(w, r); return; }
        var (verb, a, b) = w.Log[^1]; var A = w.All[a]; var B = b >= 0 ? w.All[b] : null; double ha = Half(A.Model), hb = B == null ? 0 : Half(B.Model); var sofa = bright[(ci + 3) % bright.Length];
        bool hearth = verb is "sit" or "feed" or "guard" or "rest" or "home" or "come" or "mend" or "return", camp = w.Tent || w.Did("rest") || hearth, held = false; double fx = -2.5, fz = -1.5;

        // what they came with
        if (w.Ride != "" && !w.RideGone)
        {
            bool rocket = w.Ride == "rocket", about = verb is "strand" or "call" or "mend"; double rx = about ? rocket ? 2.6 : 2.2 : 3.6 + (rocket ? .8 : 0), rz = about ? rocket ? 2.4 : 1.4 : 2.6; bool hurt = w.Broken;
            if (w.Ride == "boat") Add("boat", rx, rz, -1.0, y: -.08, size: 1.1, roll: .14); else Add(w.Ride, rx, rz, rocket ? .4 : -1.1, y: rocket ? hurt ? -.5 : -.1 : hurt ? -.08 : 0, tip: rocket || !hurt ? 0 : .06, roll: hurt ? rocket ? -.20 : .05 : 0);
            taken.Add((rx, rz, rocket ? 1.4 : 2.2)); if (hurt && !dark && w.Ride != "boat") smoke.Add((In3(rocket ? rx : rx - 1.9, rocket ? .6 : 1.2, rz - .7), rocket ? 1.5 : 1));
        }
        if (w.Tent) { Add("tent", -3.7, 2.3, .55); taken.Add((-3.7, 2.3, 1.3)); }
        if (w.Scope && verb is not ("gaze" or "show")) Add("telescope", 1.1, 2.0, 2.5);
        if (!w.Spilled) { Add("pack", -2.0, 1.1, .4); if (w.Ride != "") Add("suitcase", -1.3, 1.2, .5); }

        // the last thing that happened
        switch (verb)
        {
            case "strand": Put(a, -.6, -.4, 2.0, "stand"); Steps(-6, -1.4, -.8, -.4); break;
            case "call": Put(a, -.9, -.8, -.3, "wave"); break;
            case "mend": Put(a, w.Ride == "rocket" ? .5 : -.1, w.Ride == "rocket" ? -.2 : .3, 1.7, "reach"); if (dark) LanternAt(.2, -.4); break;
            case "watch": { bool lies = B!.Asleep; Put(b, -1.2, -.6, lies ? 1.35 : -.6, lies ? "lie" : "floor"); double x = 2.6 + ha; Put(a, x, 1.0, Toward(x, 1.0, -1.2, -.6), "alert"); Steps(9, 2.2, x, 1.0, .3); break; }
            case "come": case "return": { var (pa, pb) = Two(a, A.Hunter ? "alert" : "walk", b, "hold", verb == "come" ? 1.5 : .5); Steps(-8, .6, -2 - ha, -.2); break; }
            case "leave":
            {
                Put(b, -1.4, -.5, 1.9, B!.Sits ? "stand" : "alert"); bool rides = w.RideGone && w.Ride != "boat"; if (rides) { placed.Add(a); away = w.Ride; if (w.Ride == "rocket") { Add("rocket", 3.4, 2.4, .4, y: 4.6); smoke.Add((In3(3.4, 1.4, 2.4), 1.6)); flames.Add((In3(3.4, 4.5, 2.4), 1, true)); } else { Add(w.Ride, 5.2, 3.0, 2.25, size: .94); Steps(-.2, .2, 3.4, 2.0, .1); } } else { Put(a, 2.8, 1.8, 2.5, "walk"); Steps(-.8, -.4, 2.7, 1.7, -.2); if (dark) LanternIn(cast[^1]); }
                break;
            }
            case "wait": Put(a, -.2, -.5, 1.5, A.Odd ? "floor" : "alert"); Steps(.2, -.3, 7.5, 1.6, .5); fx = -2.2; break;
            case "stray": case "search": { int who = verb == "stray" ? b : a, other = verb == "stray" ? a : b; bool lies = w.All[who].Asleep; var p = Put(who, -.4, -.3, lies ? 1.35 : 2.2, lies ? "lie" : verb == "search" ? "wave" : "hold"); if (!lies && dark) { LanternIn(p); held = true; } placed.Add(other); away = "far " + w.All[other].Model; Steps(.4, .2, 6.5, 2.4, -.5); break; }
            case "found": Two(a, "kneel", b, B!.Sits ? "cheer" : "alert", .12); break;
            case "steal": { double x = .9 + ha; Put(a, x, -.6, -1.32, "eat"); Put(b, -1.7, -.7, 1.35, "lie"); Add("pack", .35, -.75, .2, tip: 1.35, y: .22); Add("suitcase", .5, .1, .9); Steps(8, .4, x + ha, -.5, .3); if (A.Giant) hearth = false; break; }
            case "chase": { Two(a, "run", b, "run", 1.1, -1); Steps(-7, -.4, 3 + 2 * hb, -.3, .1); Add("suitcase", -2.6 - ha, .7, .8, roll: .3); break; }
            case "feed": Two(a, B!.Small ? "kneel" : "hold", b, B.Sits ? "floor" : "eat", B.Giant ? -.9 : .10); break;
            case "follow": Two(a, "walk", b, "walk", .7, -1); Steps(-8, -.4, 1.5, -.3, .1); break;
            case "rest": Put(a, .2, -.5, 1.35, "lie"); break;
            case "guard": { double x = .9 + ha * .6; Put(b, -.9, -.8, 1.35, "lie"); Put(a, x, .35, .7, A.Odd ? "floor" : "alert"); break; }
            case "stalk": { bool lies = B!.Asleep; Two(a, "walk", b, lies ? "lie" : B.Person ? "stand" : "eat", A.Giant ? .8 : 2.0, -1); Steps(-9, .5, -2 - ha, -.2, .2); break; }
            case "defend": { Two(a, A.Person ? "point" : "alert", b, B!.Hunter && !B.Giant ? "alert" : "stand", 1.4); var ward = w.Log.Last(l => l.Verb == "stalk" && l.A == b).B; if (ward != a && w.Seen(ward) && !placed.Contains(ward)) { double x = -(1.4 / 2 + hb + ha * 2) - Half(w.All[ward].Model) - .5; Put(ward, x, .5, 1.3, w.All[ward].Asleep ? "lie" : "stand"); } break; }
            case "kill": case "scavenge": { Put(a, -ha * .9, -.1, 1.32, "eat"); if (B!.Bones) Bones(b, hb * .5 + .3); else Put(b, hb * .5 + .35, -.5, -.9, "dead"); break; }
            case "die": Put(a, 0, -.4, .9, "dead"); break;
            case "find": case "mourn": case "bury":
            {
                if (B!.Grave) { Grave(.9, .2); placed.Add(b); } else Put(b, .5 + hb * .7, -.35, -.9, "dead"); double x = B.Grave ? -.35 - ha * .7 : -.35 - ha; var p = Put(a, x, -.3, 1.32, A.Sits ? verb == "find" ? "stand" : verb == "bury" ? "hold" : "kneel" : "eat"); if (dark && verb == "find") { LanternIn(p); held = true; } else if (dark) LanternAt(B.Grave ? 1.6 : -.1, -.75);
                if (verb == "bury") rods.Add((In3(1.75, 0, .5), In3(1.95, 1.25, .75), .03, new(.55, .40, .25))); break;
            }
            case "sit": case "home" when !w.Chairs || Half(A.Model) > 1.01: { hearth = true; fx = 0; fz = -.6; Fire(fx, fz); if (b >= 0) By(b, fx, fz, 2.85); By(a, fx, fz, .15); held = true; break; }
            case "save": case "seat": case "home":
            {
                string seat = r.Next(3) == 0 || verb == "home" && !A.Sits ? "armchair" : "chair"; double look = 2.35, ax = .68, az = -.66, lift = seat == "chair" ? -.02 : 0, on = seat == "chair" ? .02 : .10; Add(seat, -ax, -az, look, cloth: sofa); Add(seat, ax, az, look, cloth: sofa); LanternAt(-.35, -.55); taken.Add((0, 0, 1.5)); held = true;
                void In(int i, int side) { var q = w.All[i]; if (q.Sits) Put(i, side * ax + .71 * on, side * az + .70 * on, look, "sit", q.Odd ? .20 : lift); else Put(i, side * ax + .05, side * az + .05, .75, "alert", .40); }
                if (verb == "seat") { In(b, -1); In(a, 1); } else In(a, verb == "home" ? 1 : -1); break;
            }
            case "gaze": case "show": { Add("telescope", .3, 0, 2.5); if (verb == "gaze") Put(a, -.45, -.35, 2.45, "point"); else { double x = .3 + hb * .75, z = -.45 - hb * .35; Put(b, x, z, Toward(x, z, .2, .1), B!.Sits ? "hold" : "alert"); LanternIn(Put(a, -1.15, -.55, .9, "hold")); held = true; } break; }
        }

        // the fire, and light to see it by
        if (verb is not ("sit" or "save" or "seat" or "home") && camp) { for (int i = 0; i < 20 && taken.Any(t => Math.Abs(t.X - fx) < Math.Min(t.Half, 2.4) + 1.0 && Math.Abs(t.Z - fz) < 1.5); i++) fx -= .3; Fire(fx, fz); }
        else if (dark && !held && flames.Count == 0) { var who = Enumerable.Range(0, w.All.Length).FirstOrDefault(i => w.All[i].Person && w.All[i].Up && placed.Contains(i), -1); if (who < 0 || true) LanternAt(-.2, -1.25); }

        // everyone else, and what became of them
        for (int i = 0; i < w.All.Length; i++)
        {
            var q = w.All[i]; if (placed.Contains(i) || !w.Seen(i) || q.Model == "shark") continue; double h = Half(q.Model);
            if (q.Grave) Grave(Free(3.0, .8, .7), .8); else if (q.Bones) Bones(i, Free(2.4, -.2, .8)); else if (!q.Alive) Put(i, Free(1.8 + h, .4, h), .4, -.9, "dead");
            else if (q.Asleep) Put(i, Free(-2.0, .5, .95), .5, 1.35, "lie"); else if (q.Where == 1) { double x = Free(3.4 + h, 1.9, h); Put(i, x, 1.9, Toward(x, 1.9, 0, 0), "alert"); }
            else { int s = i % 2 == 0 ? -1 : 1; double x = Free(s * (1.6 + h), .7, h + (q.Count - 1) * h), z = .7; Put(i, x, z, Toward(x, z, 0, -.4), q.Person ? "stand" : "alert"); }
        }
    }
    void Bones(int i, double x) { placed.Add(i); double k = Math.Clamp(Half(Now.All[i].Model), .6, 1.6); Add("ribs", x, -.4, 1.2, y: .1, size: k, tip: 1.3); Add("bone", x + .7 * k, -.8, .6, size: k); Add("bone", x - .3 * k, -1.0, 2.1, size: k); Add("bone", x + .5 * k, .2, 1.4, size: k); taken.Add((x, -.4, k)); }

    /// <summary>The same on the water, where there's only a boat to be in.</summary>
    void InBoat(Saga.World w, Random r)
    {
        var (verb, a, b) = w.Log[^1]; int me = Array.FindIndex(w.All, q => q.Person), pal = Array.FindIndex(w.All, q => !q.Person && q.Model != "shark"), fin = Array.FindIndex(w.All, q => q.Model == "shark"); var P = w.All[me]; var Q = w.All[pal]; bool here = Q.Where != 2;
        double yaw = -1.15 + R(r, -.09, .09), c = Math.Cos(yaw), s = Math.Sin(yaw), sink = -.26, heavy = here && Q.Model is "horse" or "cow" or "stag" ? 1 : .3; (double X, double Z) In(double along, double side = 0) => (s * along + c * side, -c * along + s * side);
        Add("boat", 0, 0, yaw, y: sink, size: 1.12, tip: .055 * heavy); deck = cast[^1].Y - sink; double d0 = deck.Value; bool swap = verb == "oars" || w.Did("oars") && P.Asleep; double low = Q.Model switch { "dog" or "fox" => .52, "robot" => .85, "frog" => .55, "sheep" or "wolf" => .36, _ => .16 }, small = Q.Model is "horse" or "cow" or "stag" ? .82 : 1;
        var (hx, hz) = In(swap ? .55 : -.75); var (gx, gz) = In(swap ? -.65 : .75); Part? rower = null; void Q_(Part p) { cast[^1] = p with { Size = small }; }
        if (P.Asleep) { var (lx_, lz_) = In(swap ? .55 : -.55); Put(me, lx_, lz_, yaw + Math.PI, "lie", sink + .42); } else rower = Put(me, hx, hz, yaw, verb is "mourn" or "sea" or "find" ? "sit" : "reach", sink + .10);
        if (here) { bool sits = Q.Sits && Q.Alive; Put(pal, gx, gz, swap && !sits ? yaw : sits ? yaw + (swap ? 0 : Math.PI) : verb is "steal" ? yaw + Math.PI : yaw, !Q.Alive ? "dead" : swap && sits ? "reach" : sits ? "sit" : verb is "steal" or "feed" ? "eat" : "alert", sink + (Q.Alive ? low : .42)); Q_(cast[^1]); if (swap) rower = cast[^1]; }
        if (w.Spilled || verb == "steal") { var (px_, pz_) = In(.1, .1); Add("pack", px_, pz_, .4, y: sink + .5, tip: 1.2, size: .8); }
        bool fishing = verb == "fish"; if (rower != null && !fishing && verb is not ("mourn" or "sea" or "find")) foreach (int sd in new[] { -1, 1 }) { double at = swap ? -.24 : -.24; var (ox, oz) = In(at, sd * .22); var (px_, pz_) = In(at + .2, sd * 2.0); var (qx, qz) = In(at + .22, sd * 2.25); double hy = Q.Sits || !swap ? rower.Hand.Y : d0 + sink + .95; rods.Add((new((ox - plotMid) * plotDir, hy, oz), new((px_ - plotMid) * plotDir, d0 - .12, pz_), .032, new(.66, .46, .28))); rods.Add((new((px_ - plotMid) * plotDir, d0 - .05, pz_), new((qx - plotMid) * plotDir, d0 - .25, qz), .085, new(.72, .50, .30))); }
        if (dark)
        {
            var (lx_, lz_) = In(1.95); double X(double v) => (v - plotMid) * plotDir; rods.Add((new(X(lx_), d0 + sink + .5, lz_), new(X(lx_), d0 + sink + 1.75, lz_), .025, new(.45, .30, .18))); LanternAt(lx_, lz_, sink + 1.75);
            if (fishing && rower != null) { var h = rower.Hand; var (tx, tz) = In(-1.3, 1.9); V3 tipAt = new(X(tx), 2.1, tz); rods.Add((h, tipAt, .018, new(.60, .42, .25))); rods.Add((tipAt, new(tipAt.X * 1.12, -.1, tipAt.Z - .1), .006, new(.8, .7, .55))); bob = new(tipAt.X * 1.12, 0, tipAt.Z - .1); }
            if (Q.Grave) for (int i = 0; i < 9; i++) { double q = 1.9 + i * .62, sd = Math.Sin(i * 2.4) * .55 + .3; var (fx, fz) = In(q, sd); flames.Add((new(X(fx), .06, fz), .45, false)); }   // little lights, drifting off
        }
        deck = null; if (fin >= 0 && w.All[fin] is { } sh && w.Seen(fin) && (sh.Where == 0 || sh.Doing is "watch" or "flee")) { bool flee = sh.Doing == "flee"; Put(fin, -3.7, -1.1, flee ? -1.4 : 1.35, "", -.80); }
    }

    // ---- where ----

    /// <summary>Measures the scene, the same for day and night, then finds a good flat place in front for it, before the trees go up.</summary>
    void PlotSite()
    {
        if (plot == null) return; double u = Math.Min(H, W * 1.15); plotDir = new Random(plot.Seed).Next(2) * 2 - 1; bool was = dark; double l = 0, h = 0; deck = 0; plotMid = 0; plotUnit = 1;
        foreach (bool d in new[] { false, true }) { dark = d; Compose(); deck = 0; if (!ground && away.StartsWith("far ")) h = Math.Max(h, 3.8 + 2 * Half(away[4..])); foreach (var p in cast) { double k = p.Model switch { "pickup" or "wreckcar" => 2.2, "tent" => 1.4, "boat" => 2, "rocket" => 1.4, "pack" or "lantern" or "suitcase" or "bone" => .3, _ => p.Pose == "lie" ? .9 : Half(p.Model) * Math.Max(.5, Math.Abs(Math.Sin(p.Yaw))) }; double x = p.X * plotDir; l = Math.Min(l, x - k); h = Math.Max(h, x + k); } }
        dark = was; deck = null; double span = h - l; plotMid = plot.Day.Afloat ? 0 : (l + h) / 2; plotScale = plot.Day.Afloat ? u * .084 : Math.Min(u * Math.Clamp(.80 / span, .054, .098), W * .90 / span); double wide = Math.Min(6.5, span / 2); plotRoom = (wide + 1.6) * plotScale;
        if (OnWater) return; if (!ground) { Shelf(); return; }
        var r = new Random(plot.Seed); double best = 1e9; (double, double, double)? at = null; double edge = Math.Min(.46, span / 2 * plotScale / W + .06);
        for (int i = 0; i < 9000; i++)
        {
            int x = (int)(R(r, Math.Max(edge, portrait ? .40 : .24), Math.Min(1 - edge, portrait ? .60 : .76)) * W), y = (int)(R(r, .70, .88) * H); double z = z1[y * W + x]; if (z <= 0 || z > 6) continue; double wx = (x + .5 - W / 2.0) / F * z, g0 = Height(wx, z, 7), w = plotScale * z / F; if (g0 <= waterLevel + .02) continue;
            double q = Math.Abs(y / (double)H - .80) * 1.2 + (portrait ? 0 : Math.Abs(Math.Abs(x / (double)W - .5) - .15)); for (int j = 0; j < 16 && q < best; j++) { double a = j * .785, far = j < 8 ? 1 : .5, g = Height(wx + Math.Cos(a) * wide * far * w, z + Math.Sin(a) * Math.Min(3, wide * .6) * far * w, 7); q += Math.Abs(g - g0) / w * .16 + (g <= waterLevel + .01 ? 3 : 0); }
            for (int j = -3; j <= 3 && q < best; j++) for (int d = 0; d < 2; d++)
            {   // nothing in front of it: a crest, a ledge
                double px_ = wx + j * wide * .33 * w, pz = z + d * 1.2 * w, g = Height(px_, pz, 7); var (sx, sy) = Seen(px_, g + .35 * w, pz); int k = Math.Clamp((int)sy, 0, H - 1) * W + Math.Clamp((int)sx, 0, W - 1); if (z1[k] > 0 && z1[k] < pz - 1.5 * w) q += j == 0 ? 2 : .8;
            }
            if (q < best) { best = q; at = (x, y, z); }
        }
        if (at is not var (ax, ay, az) || best > 2.4) { Shelf(); return; }   // nowhere here to stand
        spot = at; plotUnit = plotScale * az / F; plotHeight = Height((ax - W / 2.0) / F * az, az, 7); plotPitch = Math.Clamp(Math.Atan2(camH - plotHeight, az), .10, .42);
    }
    void Shelf() { flat = true; var r = new Random(plot!.Seed ^ 31); double edge = Math.Min(.48, plotRoom / W); spot = (W * Math.Clamp(R(r, .30, .70), edge, 1 - edge), H * (portrait ? .87 : .86), .3); plotUnit = plotScale * .3 / F; plotPitch = .21; }

    /// <summary>Somewhere to stand, in front of a place that has nowhere: a rise, a cloud, a sheet of paper, the waterfront.</summary>
    void Ledge()
    {
        var (cx, cy, cz) = spot!.Value; double u = H / 1440.0, back = plotScale * 1.15; bool paved = style == "City", paper = style == "Paper cut", soft = style is "Clouds" or "Sea of clouds", silk = style == "Silk"; var under = (byte[])px.Clone();
        C lit = paved ? C.Lerp(rockLit, mist, .15) : paper ? dark ? C.Lerp(horizon, ink, .55) : C.Lerp(water, horizon, .45) : soft ? cloud : silk ? C.Lerp(fields[0], fields[1], .35) : style == "Dunes" ? C.Lerp(sandShade, sandLit, .85) : winter > .7 && style != "Islands" ? C.Lerp(snowShade, snowLit, .8) : C.Lerp(veg, dark ? sandLit : new C(.80, .90, .72), dark ? .38 : .30); if (dark) lit *= .55; C dim = soft ? cloudShade : lit * (dark ? .30 : .62);
        var tops = new double[W]; for (int x = 0; x < W; x++) { double q = (x - cx) / Math.Max(plotRoom, W * .30); tops[x] = cy - back + (paved ? 0 : H * .055 * Math.Pow(Math.Max(0, Math.Abs(q) - .55), 1.6) + (Fbm(x / (double)H * (paper ? 2 : 5), 3.7, ns + 301, soft ? 5 : 3) - .5) * H * (soft ? .035 : .014)); }
        Parallel.For(0, H, y =>
        {
            var r = new Random(ns ^ y * 6151); for (int x = 0; x < W; x++)
            {
                double e = y + .5 - tops[x]; if (e < -H * .03) continue; double t = Math.Clamp(e / (H - cy + back), 0, 1), v = x / (double)H, h = y / (double)H / Math.Max(.1, .25 + t); int i = (y * W + x) * 4; var was_ = new C(under[i + 2] / 255.0, under[i + 1] / 255.0, under[i] / 255.0); C c; double a = Math.Clamp(e + .5, 0, 1);
                if (paved)
                {   // slabs, smaller farther off, and a curb
                    double d = 1 / (.32 + t), row = d * 9, col = (x - W / 2.0) / H * d * 7; double joint = Math.Min(Math.Abs(row - Math.Round(row)), Math.Abs(col + (Math.Floor(row + .5) % 2) * .5 - Math.Round(col + (Math.Floor(row + .5) % 2) * .5))); c = lit * (.80 + .16 * Fbm(v * 60, h * 60, ns + 302, 3) + .10 * Hash((int)Math.Floor(col), (int)Math.Floor(row + .5), ns)) * (1 - .22 * Smooth(.035, .012, joint)); if (e < H * .011) c = C.Lerp(lit, dark ? glow : white, dark ? .12 : .35);
                }
                else if (soft) { double n = Fbm(v * 9, h * 5, ns + 303, 6), n2 = Fbm(v * 9 + Math.Sign(lx) * .12, h * 5 - .10, ns + 303, 6); a = Smooth(-H * .012, H * .012, e + (n - .5) * H * .05); c = C.Lerp(dim, lit, Math.Clamp(.62 + (n - n2) * 3.2 - t * .35, 0, 1)); }
                else if (paper) { c = lit * (1 + (Fbm(x * .35, y * .35, ns + 304, 3) - .5) * .10) + new C(1, dark ? .8 : 1, dark ? .55 : 1) * (Smooth(H * .0022, 0, e) * (dark ? .10 : .30)); if (e < 0) { c = was_ * (1 - (dark ? .5 : .28) * Math.Exp(e / (H * .010))); a = 1; } }
                else if (silk) { double f = Math.Sin((v * 5 + Fbm(v * 2, h * 2, ns + 305, 3) * 5 + h * 3)); c = C.Lerp(dim, lit, .55 + .45 * f) + new C(1, .95, .9) * (Smooth(.86, 1, f) * (dark ? .03 : .10)); }
                else { bool bare_ = winter > .7 || style == "Dunes"; double n = Fbm(v * 5, h * 3, ns + 306, 4), n2 = Fbm(v * 5 + Math.Sign(lx) * .10, h * 3, ns + 306, 4), blade = Fbm(v * 160, h * 40, ns + 307, 2); c = C.Lerp(dim, lit, Math.Clamp((bare_ ? .84 : .68) + (n - n2) * 2.2 + (blade - .5) * (bare_ ? .10 : .45) - t * .12, 0, 1)); if (bare_ && style != "Dunes") c = C.Lerp(c, C.Lerp(veg, dim, .5) * (dark ? 1.2 : 1), Smooth(.60, .72, Fbm(v * 11, h * 7, ns + 308, 5)) * .55); }
                if (a <= 0) continue; Put(x, y, C.Lerp(was_, c, a), r); if (a > .5) { int k = y * W + x; sky[k] = false; if (z1.Length > 0) z1[k] = (float)cz; if (front != null) front[k] = 0; }
            }
        });
    }

    void TellPlot()
    {
        if (plot == null) return; if (plotScale == 0) PlotSite();
        if (OnWater)
        {
            var by = new Random(plot.Seed ^ 77); double x = 0, y = 0, side = plotDir > 0 ? .42 : .58; for (int i = 0; i < 12; i++) { (x, y) = WaterSpot(.36, .60, plotScale * 5, by); if (Math.Abs(x / W - side) < (portrait ? .10 : .22)) break; } x = Math.Clamp(x, W * (side - .24), W * (side + .24)); if (style == "City") { spot = (x, y, 1); plotUnit = plotScale / F; plotPitch = .17; }
            else { double z = (camH - waterLevel) * F / Math.Max(1, y - Yh); spot = (x, y, z); plotUnit = plotScale * z / F; plotHeight = waterLevel; plotPitch = Math.Clamp(Math.Atan2(camH - waterLevel, z), .08, .34); }
        }
        if (spot == null) return; if (flat) Ledge(); Compose(); if (away.StartsWith("far ")) Far_(away[4..]); ShowPlot();
    }

    /// <summary>The one they're looking for: a good way off, but there to be found.</summary>
    void Far_(string who)
    {
        if (z1.Length == 0) { double x = 3.6 + Half(who); Add(who, x, 2.6, -1.0, Can(who, "alert"), size: .8); return; }
        var r = new Random(plot!.Seed ^ 5); (double X, double Y, double Z)? best = null; double score = 1e9; var (sx, _, sz) = spot!.Value;
        for (int i = 0; i < 9000; i++)
        {
            int x = (int)(R(r, .08, .92) * W), y = (int)(R(r, Yh / H, .74) * H); if (Math.Abs(x - sx) < plotScale * 3.2) continue; double z = z1[y * W + x]; if (z < sz * 1.25 || z > sz * 5 || front != null && front[y * W + x] > 0) continue; double wx = (x + .5 - W / 2.0) / F * z, h = Height(wx, z, 7); if (h <= waterLevel + .02) continue;
            int up = Math.Max(0, y - (int)(plotScale * .6)); double q = Math.Abs(Height(wx - .06, z, 6) - Height(wx + .06, z, 6)) * 4 + Math.Abs(z / sz - 1.9) * .4 + (sky[up * W + x] ? 0 : z1[up * W + x] > z * 1.4 ? .1 : .4) + (Math.Sign(x - sx) == plotDir ? 0 : .5); if (q < score) { score = q; best = (x, y, z); }
        }
        if (best is not var (fx, fy, fz)) { Add(who, 4.2 + Half(who), 2.6, -1.0, Can(who, "alert"), size: .85); return; } var t = new Solid(new[] { new Part(who, 0, 0, fx < sx ? .7 : -.7, Can(who, "alert")) }, Tone, 0); double s = plotScale * Math.Max(.62, sz / fz);
        Sculpt(fx, fy, s, t.Lo, t.Hi, _ => default, (_, _, _) => default, pitch: .08, haze: FogAt(fz, .1) * .6, hidden: Behind(fz, .1), ground: true, solid: t);
    }

    /// <summary>Colors other people picked, brought into this picture's light.</summary>
    C Tone(C c) => dark ? new C(c.R * 1.1 + .05, c.G * .98 + .035, c.B * .70 + .02) : C.Lerp(new(c.R * 1.22 + .05, c.G * 1.22 + .05, c.B * 1.22 + .05), mist, .06);

    void ShowPlot()
    {
        var (x, y, z) = spot!.Value; double spread = plot!.Day.Afloat ? 1 : Math.Max(1, plotRoom / plotScale / 3); bool floats = OnWater || style is "Sea of clouds" or "Clouds"; double s = plotScale; var body = new Solid(cast, Tone, dark ? .95 : 0, rods);
        (double X, double Y) On(V3 p) => (x + p.X * s, y - (p.Y * Math.Cos(plotPitch) + p.Z * Math.Sin(plotPitch)) * s);
        double Print = dark ? .45 : .34; foreach (var (px_, pz_, left, dir) in floats ? new() : prints)
        {
            double off = left ? .11 : -.11, qx = px_ - Math.Sin(dir) * off, qz = pz_ + Math.Cos(dir) * off; var (cx, cy) = On(new(qx, Rise(qx, qz), qz)); double a = s * .15, b = Math.Max(1, s * .065 * (.5 + Math.Sin(plotPitch)));
            for (int j = (int)(cy - b * 2); j <= cy + b * 2; j++) for (int i = (int)(cx - a * 2); i <= cx + a * 2; i++) { if (i < 0 || j < 0 || i >= W || j >= H) continue; int k = j * W + i; if (sky[k] || front != null && front[k] > 0 || z1.Length > 0 && Math.Abs(z1[k] - z) > z * .5) continue; double e = Math.Pow((i - cx) / a, 2) + Math.Pow((j - cy) / b, 2), f = Smooth(1.3, .5, e); if (f > 0) Set(k, At(i, j) * (1 - Print * f)); }
        }
        var lights = flames.Select(f => (f.At + new V3(0, f.Fire ? .25 : 0, 0), f.Fire ? new C(2.5, 1.25, .46) : new C(2.3, 1.28, .54), (f.Fire ? 2.3 : 1.5) * f.Size)).ToArray(); V3 lo = body.Lo - new V3(.01, 0, .01), hi = body.Hi + new V3(.01, .01, .01); if (floats) lo = new(lo.X, 0, lo.Z);
        foreach (var f in flames) { var (fx, fy) = On(f.At); Splat(fx, fy, s * f.Size * (f.Fire ? 1.9 : 1.0), new(1, .50, .16), .16); }
        void Do() => Sculpt(x, y, s, lo, hi, _ => default, (_, _, _) => default, pitch: plotPitch, haze: flat ? 0 : Math.Min(.25, FogAt(z, .1) * .8), hidden: OnWater || flat ? null : Behind(z, plotUnit * 4), ground: !floats, lights: lights.Length > 0 ? lights : null, solid: body);
        if (OnWater) { Afloat(y, s * 2.3, Do); Ripples(x, y, s); } else Do();
        if (style is "Sea of clouds" or "Clouds") { var r = new Random(plot!.Seed); for (int i = 0; i < 90 * spread; i++) { double q = R(r, -2.6, 2.6) * spread, e = Math.Sqrt(Math.Max(0, 1 - q * q / 7 / spread / spread)); Splat(x + q * s, y + s * (.10 + .55 * e * r.NextDouble()), s * R(r, .10, .26), dark ? C.Lerp(cloudShade, cloud, .5) : C.Lerp(cloudShade, cloud, r.NextDouble()), .06); } }
        foreach (var f in flames)
        {
            var (fx, fy) = On(f.At); if (f.Fire) Flames(fx, fy + s * .12, s * .72); else { Splat(fx, fy, s * .16 * f.Size, new(1, .82, .46), .55); Splat(fx, fy, s * .6 * f.Size, new(1, .58, .22), .30); }
            if (OnWater) for (int i = 1; i < 26; i++) { double yy = 2 * y - fy + (i - 6) * s * .10; if (yy > y + s * .2) Splat(fx + Math.Sin(i * 2.3 + yy) * s * .05, yy, s * (.05 + .03 * (i % 3)), new(1, .62, .24), .30 * (1 - i / 26.0)); }
        }
        foreach (var (at, size) in smoke) { var r = new Random(plot!.Seed ^ 9); var (fx, fy) = On(at); for (int i = 0; i < 70; i++) { double q = i / 70.0; Splat(fx + (Math.Sin(q * 5 + 1) * .35 + q * 1.2 * Math.Sign(lx) * -1 + R(r, -.10, .10)) * s * size, fy - q * 3.6 * s * size, s * size * (.09 + .34 * q), C.Lerp(new(.42, .43, .47), cloud, q), .15 * (1 - q)); } }
        if (bob is { } b0)
        {   // something down there likes the light
            var (bx, by) = On(b0); var r = new Random(plot!.Seed ^ 13); for (int i = 0; i < 26; i++) { double a = r.NextDouble() * 6.283, d = .25 + 1.5 * Math.Sqrt(r.NextDouble()), fx = bx + Math.Cos(a) * d * s, fy = by + Math.Sin(a) * d * s * .34; if (fy < y - s * .5) continue; Splat(fx, fy, s * .035, new(1, .84, .42), .9); Splat(fx, fy, s * .16, new(1, .58, .18), .22); }
            Splat(bx, by, s * .9, new(1, .55, .18), .20);
        }
    }

    void Ripples(double x, double y, double s) => Draw(g => { for (int i = 0; i < 3; i++) { using var pen = new System.Drawing.Pen(Col(Pick(white, snowLit), .26 - .07 * i), (float)(H * .0012)); float rx = (float)(s * (2.3 + .55 * i)), ry = rx * (float)Math.Sin(plotPitch) * .55f; g.DrawEllipse(pen, (float)x - rx, (float)(y + s * .05) - ry, rx * 2, ry * 2); } });
}
