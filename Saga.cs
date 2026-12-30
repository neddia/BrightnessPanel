namespace Brightness;

/// <summary>Makes up stories. Nobody wrote them: a few people and animals with needs and ties are put in a place, and Deeds
/// says what each can do to another, when, and what comes of it. Hundreds of such days are played out and Worth picks the one
/// that makes the best story: things follow from each other, something changes, and it can be seen. The day picture shows it
/// halfway, the night picture how it ended. All of it follows from the place's seed. PainterSaga stages it.</summary>
sealed class Saga
{
    /// <summary>Someone in the story. Where: 0 here, 1 a way off, 2 gone. Doing: what they were last up to, and with whom.</summary>
    public sealed class Body
    {
        public string Model = ""; public int Count = 1, Where, On = -1, LeftAt = -1; public bool Alive = true, Asleep, Hungry, Bones, Grave, Old, Hurt, Known; public string Doing = "";
        public bool Person => Model is "ranger" or "scout" or "man" or "woman" or "astronaut"; public bool Odd => Model is "frog" or "robot"; public bool Sits => Person || Odd;
        public bool Hunter => Model is "wolf" or "fox" or "trex" or "shark"; public bool Giant => Model is "trex" or "triceratops"; public bool Small => Model is "fox" or "dog" or "sheep";
        public bool Up => Alive && !Asleep && Where == 0; public Body Copy() => (Body)MemberwiseClone();
    }

    /// <summary>How things stand at one moment.</summary>
    public sealed class World
    {
        public Body[] All = Array.Empty<Body>(); public int[,] Tie = new int[0, 0]; public string Style = "", Ride = ""; public bool Afloat, Night, Broken, RideGone, Food = true, Spilled, Tent, Scope, Chairs; public List<(string Verb, int A, int B)> Log = new();
        public World Copy() { var w = (World)MemberwiseClone(); w.All = All.Select(b => b.Copy()).ToArray(); w.Tie = (int[,])Tie.Clone(); w.Log = new(Log); return w; }
        /// <summary>To be seen in the picture: there, or just now on the way out.</summary>
        public bool Seen(int i) => All[i] is var b && !(b.Where == 2 && b.LeftAt != Log.Count) && (b.Where != 1 || b.Doing is "watch" or "stray" or "flee");
        public bool Did(string verb, int a = -1, int b = -1) => Log.Any(l => l.Verb == verb && (a < 0 || l.A == a) && (b < 0 || l.B == b));
        /// <summary>How well things are going for everyone.</summary>
        public double Fortune { get { double f = 0; for (int i = 0; i < All.Length; i++) { if (!All[i].Alive) f -= 2; if (All[i].Hungry && All[i].Alive) f -= .4; for (int j = 0; j < All.Length; j++) if (i != j && All[i].Alive) f += Tie[i, j] > 0 ? All[j].Alive && All[j].Where == 0 ? .7 * Math.Min(2, Tie[i, j]) : -1.0 : 0; } return f - (Broken ? 1.2 : 0) - (Spilled ? .6 : 0); } }
    }

    /// <summary>Something one can do, alone or to another. Mood: t tender, s sad, d danger, f funny, e eerie, n neither. Since: what it follows from. Text: what the panel calls it ({a} and {b}: who).</summary>
    sealed record Deed(string Verb, char Mood, double Often, string Since, bool Alone, Func<World, int, int, bool> Can, Action<World, int, int> Do, string Text, bool Boat = false, bool Land = true);

    static void Bond(World w, int a, int b, int n) { w.Tie[a, b] = Math.Clamp(w.Tie[a, b] + n, -2, 3); w.Tie[b, a] = Math.Clamp(w.Tie[b, a] + n, -2, 3); }
    static void Off(World w, int i) { w.All[i].Where = 2; w.All[i].LeftAt = w.Log.Count + 1; }
    static bool Trusts(World w, int a, int b) => w.Tie[a, b] > 0;
    static bool AnyoneUp(World w) => w.All.Any(b => b.Person && b.Up);
    static bool Dead(World w, int b) => !w.All[b].Alive && w.All[b].Where == 0;

    static readonly Deed[] deeds =
    {
        // trouble with the way home
        new("strand", 'n', 1.2, "", true, (w, a, _) => w.All[a] is { Person: true, Up: true } && w.Ride != "" && !w.Broken && !w.RideGone && !w.Did("mend"), (w, a, _) => w.Broken = true, "{ride}"),
        new("call", 'n', .7, "strand", true, (w, a, _) => w.All[a] is { Person: true, Up: true } && w.Broken && !w.Night, (w, a, _) => { }, "{a} calling for help"),
        new("mend", 'f', .8, "strand call feed", true, (w, a, _) => w.All[a] is { Sits: true, Up: true } && w.Broken, (w, a, _) => w.Broken = false, "{a} fixing the {way}"),
        // coming and going
        new("watch", 'e', 1, "strand rest feed", false, (w, a, b) => w.All[a] is { Alive: true, Where: 1, Person: false } && w.All[b].Person && w.All[b].Where == 0, (w, a, b) => { }, "{a} watching {b}"),
        new("come", 'n', 1.2, "watch strand call", false, (w, a, b) => w.All[a] is { Alive: true, Where: 1 } && w.All[b].Up && w.All[b].Sits, (w, a, b) => { w.All[a].Where = 0; Bond(w, a, b, w.All[a].Hunter && w.All[a].Hungry ? 0 : 1); }, "{a} coming up to {b}", true),
        new("leave", 's', .55, "mend kill bury chase", false, (w, a, b) => w.All[a] is { Person: true, Up: true } && !w.Broken && w.All[b].Up && !w.All[b].Hunter, (w, a, b) => { Off(w, a); if (w.Ride != "" && w.Did("mend")) w.RideGone = true; }, "{a} leaving {b} behind"),
        new("wait", 's', 1.6, "leave stray", false, (w, a, b) => w.All[a].Up && !w.All[a].Person && w.All[b].Where == 2 && w.All[b].Alive && Trusts(w, a, b) && w.All[b].LeftAt < w.Log.Count + 1, (w, a, b) => { }, "{a} still waiting for {b}"),
        new("return", 't', 1.3, "leave wait", false, (w, a, b) => w.All[a] is { Alive: true, Where: 2 } && w.All[a].LeftAt >= 0 && Trusts(w, a, b) && w.All[b].Up, (w, a, b) => { w.All[a].Where = 0; w.RideGone = false; Bond(w, a, b, 1); }, "{a} back with {b}"),
        new("stray", 'e', .7, "stalk call", false, (w, a, b) => w.All[a] is { Up: true, Sits: false, Giant: false } && w.All[b].Person && w.All[b].Where == 0 && Trusts(w, a, b), (w, a, b) => { w.All[a].Where = 1; }, "{a} straying from {b}"),
        new("search", 'n', 2, "stray", false, (w, a, b) => w.All[a] is { Person: true, Up: true } && w.All[b] is { Where: 1, Alive: true } && Trusts(w, a, b) && w.Did("stray", b), (w, a, b) => { w.All[b].Doing = "stray"; }, "{a} looking for {b}"),
        new("found", 't', 1.8, "search", false, (w, a, b) => w.All[a] is { Person: true, Up: true } && w.All[b] is { Where: 1, Alive: true } && w.Did("search", a, b), (w, a, b) => { w.All[b].Where = 0; Bond(w, a, b, 1); }, "{a} and {b}, together again"),
        // food
        new("steal", 'f', 1.1, "watch rest come", false, (w, a, b) => w.All[a] is { Alive: true, Asleep: false, Person: false, Hungry: true, Count: 1 } && w.All[a].Where < 2 && w.Food && !w.Spilled && w.All[b].Person && w.All[b].Where == 0 && w.All[b].Asleep, (w, a, b) => { w.All[a].Where = 0; w.All[a].Hungry = false; w.Spilled = true; Bond(w, a, b, 0); }, "{a} in the supplies while {b} sleeps", true),
        new("chase", 'f', 1, "steal", false, (w, a, b) => w.All[a] is { Person: true, Up: true } && w.All[b].Up && w.Did("steal", b) && !w.All[b].Giant, (w, a, b) => { Off(w, b); w.All[b].Doing = "flee"; Bond(w, a, b, -1); }, "{a} chasing {b}"),
        new("feed", 't', 1.1, "come steal watch stalk", false, (w, a, b) => w.All[a] is { Person: true, Up: true } && w.All[b] is { Up: true, Person: false, Hungry: true } && w.Food, (w, a, b) => { w.All[b].Hungry = false; Bond(w, b, a, 2); }, "{a} feeding {b}", true),
        new("follow", 't', .9, "feed defend", false, (w, a, b) => w.All[a] is { Up: true, Person: false } && w.All[b] is { Person: true, Up: true } && Trusts(w, a, b) && !w.Night, (w, a, b) => { }, "{a} following {b}"),
        // sleep
        new("rest", 'n', .9, "strand call", true, (w, a, _) => w.All[a] is { Person: true, Up: true }, (w, a, _) => w.All[a].Asleep = true, "{a} asleep", true),
        new("guard", 't', 1.3, "rest feed defend stalk", false, (w, a, b) => w.All[a] is { Up: true, Person: false } && w.All[b].Asleep && Trusts(w, a, b), (w, a, b) => { }, "{a} keeping watch over {b}", true),
        // danger
        new("stalk", 'd', 1, "watch come", false, (w, a, b) => w.All[a] is { Alive: true, Asleep: false, Hunter: true, Hungry: true } && w.All[a].Where < 2 && w.Tie[a, b] <= 0 && w.All[b].Alive && w.All[b].Where == 0 && !w.All[b].Giant && !w.All[b].Hunter && (w.All[a].Model != "fox" || w.All[b].Model == "sheep"), (w, a, b) => { w.All[a].Where = 0; }, "{a} closing in on {b}", true),
        new("defend", 't', 1.5, "stalk", false, (w, a, b) => w.All[a].Up && w.All[b].Up && w.All[b].Hunter && w.Log.Any(l => l.Verb == "stalk" && l.A == b && (l.B == a || Trusts(w, a, l.B) || w.All[a].Person)), (w, a, b) => { foreach (var l in w.Log.Where(l => l.Verb == "stalk" && l.A == b && l.B != a).ToList()) Bond(w, a, l.B, 2); if (!w.All[a].Person && !w.All[a].Giant && w.All[b].Model != "fox") w.All[a].Hurt = true; Off(w, b); w.All[b].Doing = "flee"; }, "{a} standing up to {b}", true),
        new("kill", 'd', 1.2, "stalk", false, (w, a, b) => w.All[a].Up && w.All[a].Hunter && w.All[b] is { Alive: true, Person: false, Odd: false, Count: 1 } && w.All[b].Where == 0 && w.Did("stalk", a, b), (w, a, b) => { w.All[b].Alive = false; w.All[b].Known = AnyoneUp(w); w.All[a].Hungry = false; }, "{a} with a dead {bn}"),
        // death
        new("die", 's', 1.1, "defend wait guard feed oars fish row", true, (w, a, _) => w.All[a] is { Up: true, Person: false, Odd: false, Count: 1 } && (w.All[a].Old || w.All[a].Hurt), (w, a, _) => { w.All[a].Alive = false; w.All[a].Known = AnyoneUp(w); }, "{a} at its end", true),
        new("find", 's', 1.5, "die kill", false, (w, a, b) => w.All[a].Up && w.All[a].Sits && w.All[a].Person && Dead(w, b) && !w.All[b].Known && !w.All[b].Grave, (w, a, b) => { w.All[b].Known = true; w.Tie[a, b] = Math.Max(1, w.Tie[a, b]); }, "{a} finding {b} dead", true),
        new("mourn", 's', 1.6, "die kill find bury", false, (w, a, b) => w.All[a].Up && Dead(w, b) && !w.All[b].Bones && (w.All[b].Known || !w.All[a].Person) && !w.All[a].Hunter | Trusts(w, a, b) && (Trusts(w, a, b) || w.All[a].Model == w.All[b].Model), (w, a, b) => { }, "{a} mourning {b}", true),
        new("bury", 's', 1.4, "find mourn", false, (w, a, b) => w.All[a].Up && w.All[a].Sits && Dead(w, b) && !w.All[b].Giant && !w.All[b].Grave && w.All[b].Known && Trusts(w, a, b), (w, a, b) => { w.All[b].Grave = true; }, "{a} burying {b}"),
        new("scavenge", 'e', .9, "die kill", false, (w, a, b) => w.All[a] is { Alive: true, Asleep: false, Hunter: true, Hungry: true } && w.All[a].Where < 2 && Dead(w, b) && !w.All[b].Grave && !w.All[b].Bones && !w.All.Any(p => p.Person && p.Up), (w, a, b) => { w.All[a].Where = 0; w.All[a].Hungry = false; w.All[b].Bones = true; }, "{a} picking the bones of {b}"),
        // company
        new("sit", 't', .8, "feed defend come found return bury", false, (w, a, b) => w.Night && w.All[a].Up && w.All[b].Up && w.All[b].Person && w.Tie[b, a] > 0 && !w.All[a].Person && !w.All[a].Hungry, (w, a, b) => { Bond(w, a, b, 1); }, "{a} by the fire with {b}"),
        new("save", 's', .8, "leave bury find", true, (w, a, _) => w.Chairs && w.All[a] is { Person: true, Up: true }, (w, a, _) => { }, "{a} next to an empty chair"),
        new("seat", 'f', 1.6, "save", false, (w, a, b) => w.All[a].Alive && w.All[a].Where < 2 && w.All[a].Sits && w.Did("save", b) && w.All[b].Up, (w, a, b) => { w.All[a].Where = 0; Bond(w, a, b, 1); }, "{a} in the empty chair, next to {b}"),
        new("home", 'f', 1.3, "leave steal kill rest", true, (w, a, _) => w.All[a] is { Alive: true, Person: false, Giant: false, Count: 1 } && w.All[a].Where < 2 && w.All[a].Model != "shark" && w.Chairs && !AnyoneUp(w), (w, a, _) => { w.All[a].Where = 0; }, "{a} making itself at home"),
        new("gaze", 'n', .8, "", true, (w, a, _) => w.Scope && w.All[a].Up && w.All[a].Sits, (w, a, _) => { }, "{a} at a telescope"),
        new("show", 't', 1.5, "gaze feed come", false, (w, a, b) => w.Scope && w.Night && w.All[a].Up && w.All[a].Sits && w.All[b] is { Up: true, Person: false } && Trusts(w, b, a), (w, a, b) => { Bond(w, a, b, 1); }, "{a} showing {b} the stars"),
        // on the water
        new("row", 'n', 1.2, "", false, (w, a, b) => w.All[a] is { Person: true, Up: true } && w.All[b] is { Up: true } && w.All[b].Model != "shark" && !w.Night, (w, a, b) => { }, "{a} rowing {b} across", true, false),
        new("oars", 'f', 1.7, "rest guard", false, (w, a, b) => w.All[a] is { Up: true, Person: false } && w.All[a].Model != "shark" && w.All[b].Asleep, (w, a, b) => { Bond(w, a, b, 1); }, "{a} taking over the rowing from {b}", true, false),
        new("fish", 'n', 1, "row feed", false, (w, a, b) => w.All[a] is { Person: true, Up: true } && w.All[b] is { Up: true } && w.All[b].Model != "shark" && w.Night, (w, a, b) => { w.Food = true; }, "{a} night fishing with {b}", true, false),
        new("sea", 's', 1.6, "die mourn find", false, (w, a, b) => w.All[a].Up && w.All[a].Sits && Dead(w, b) && w.All[b].Known && Trusts(w, a, b), (w, a, b) => { w.All[b].Where = 2; w.All[b].Grave = true; }, "{a} after giving {b} to the water", true, false),
    };

    // ---- who's there ----

    static string[] Locals(string style) => style switch
    {
        "Mountains" => new[] { "fox", "wolf", "stag", "deer", "dog", "sheep", "robot", "frog", "llama", "horse" }, "Lake" => new[] { "dog", "fox", "stag", "deer", "wolf", "horse", "sheep", "frog", "robot" }, "Misty ridges" => new[] { "wolf", "wolf", "stag", "deer", "fox", "dog", "horse", "triceratops" },
        "Canyon" => new[] { "horse", "wolf", "fox", "cow", "llama", "triceratops", "trex", "dog", "frog" }, "Dunes" => new[] { "llama", "fox", "horse", "robot", "frog", "trex", "dog", "wolf" }, "Islands" => new[] { "dog", "llama", "cow", "sheep", "robot", "frog", "trex", "fox" },
        "Far world" => new[] { "frog", "frog", "robot", "robot", "cow", "dog", "trex", "sheep" }, "City" => new[] { "dog", "dog", "fox", "robot", "robot", "frog", "horse", "deer" }, _ => new[] { "sheep", "fox", "dog", "robot", "frog", "llama", "stag", "wolf", "horse", "cow" }
    };
    static bool Water(string style) => style is "Lake" or "Islands" or "City" or "Sea of clouds";

    static World Start(string style, Random r, bool afloat)
    {
        var w = new World { Style = style, Afloat = afloat }; var cast = new List<Body>(); var locals = Locals(style); string[] people = { "ranger", "scout", "man", "woman" }; bool space = style == "Far world";
        cast.Add(new() { Model = space ? "astronaut" : people[r.Next(4)] });
        int others = 1 + (r.NextDouble() < .65 ? 1 : 0) + (!afloat && r.NextDouble() < .2 ? 1 : 0); if (afloat) others = 1;
        for (int i = 0; i < others; i++) { var m = locals[r.Next(locals.Length)]; if (cast.Any(c => c.Model == m)) continue; if (afloat && m is "trex" or "triceratops") m = "dog"; cast.Add(new() { Model = m, Where = afloat ? 0 : 1, Hungry = r.NextDouble() < .65, Old = r.NextDouble() < (afloat ? .12 : .28) && m is not ("robot" or "frog" or "trex" or "triceratops"), Count = !afloat && m is "sheep" or "llama" or "cow" or "deer" && !afloat && r.NextDouble() < .45 ? 3 + r.Next(2) : 1 }); }
        if (afloat && style != "Sea of clouds" && r.NextDouble() < .45) cast.Add(new() { Model = "shark", Where = 1, Hungry = true });
        foreach (var c in cast) if (c.Count > 1) c.Old = false;
        w.All = cast.ToArray(); w.Tie = new int[cast.Count, cast.Count];
        if (cast.Count > 1 && !cast[1].Giant && (afloat || r.NextDouble() < .5)) { cast[1].Where = 0; Bond(w, 0, 1, 1 + r.Next(2)); }   // some have known each other for years
        w.Ride = afloat ? "" : style switch { "Far world" => "rocket", "Canyon" or "Mountains" or "Misty ridges" => r.NextDouble() < .55 ? "pickup" : "", "Dunes" => r.NextDouble() < .6 ? "wreckcar" : "", "City" => r.NextDouble() < .5 ? "pickup" : "", "Lake" or "Islands" => "boat", _ => r.NextDouble() < .5 ? "rocket" : "" };
        if (!afloat) { w.Tent = r.NextDouble() < .55; w.Scope = r.NextDouble() < .3; w.Chairs = r.NextDouble() < .4; }
        return w;
    }

    // ---- playing it out ----

    static void Step(World w, Random r, double[] taste)
    {
        double total = 0; var can = new List<(Deed D, int A, int B, double W)>();
        foreach (var d in deeds)
        {
            double like = taste[Array.IndexOf(deeds, d)];
            if (w.Afloat ? !d.Boat : !d.Land) continue; if (w.Log.Count(l => l.Verb == d.Verb) > 0) continue;
            for (int a = 0; a < w.All.Length; a++) for (int b = d.Alone ? -1 : 0; b < (d.Alone ? 0 : w.All.Length); b++)
            {
                if (a == b || !d.Can(w, a, b)) continue; double q = like * d.Often * (Follows(d, w, a, b, w.Log.Count) ? 4 : 1); can.Add((d, a, b, q)); total += q;
            }
        }
        if (can.Count == 0) return; double at = r.NextDouble() * total; var it = can[^1]; foreach (var c in can) { at -= c.W; if (at <= 0) { it = c; break; } }
        w.All[it.A].Doing = it.D.Verb; w.All[it.A].On = it.B; if (it.B >= 0 && w.All[it.B] is { Alive: true, Asleep: false } o) { o.Doing = "with " + it.D.Verb; o.On = it.A; }
        it.D.Do(w, it.A, it.B); w.Log.Add((it.D.Verb, it.A, it.B)); foreach (var b in w.All) if (b.Where == 2 && b.LeftAt < 0) b.LeftAt = w.Log.Count;
    }
    /// <summary>Whether it comes from something that happened to one of the same.</summary>
    static bool Follows(Deed d, World w, int a, int b, int upTo) { for (int i = 0; i < upTo; i++) { var l = w.Log[i]; if (d.Since.Split(' ').Contains(l.Verb) && (l.A == a || l.B == a || b >= 0 && (l.A == b || l.B == b))) return true; } return false; }
    static bool Causes((string Verb, int A, int B) c, (string Verb, int A, int B) e) => Of(e.Verb).Since.Split(' ').Contains(c.Verb) && (c.A == e.A || c.A == e.B || c.B >= 0 && (c.B == e.A || c.B == e.B));
    static Deed Of(string verb) => deeds.First(d => d.Verb == verb);

    /// <summary>How good a story it is.</summary>
    static double Worth(World day, World night, char mood)
    {
        if (day.Log.Count < 2 || night.Log.Count < day.Log.Count + 2) return -99; var L = night.Log; var end = L[^1]; var half = day.Log[^1]; double s = 0;
        for (int i = 1; i < L.Count; i++) s += Follows(Of(L[i].Verb), night, L[i].A, L[i].B, i) ? .9 : -.9;   // one thing leads to another
        s += 1.1 * Math.Min(3, Math.Abs(night.Fortune - day.Fortune));   // things change
        for (int i = 0; i < L.Count; i++) if (Of(L[i].Verb).Mood == mood) s += i == L.Count - 1 || i == day.Log.Count - 1 ? 2.2 : .5;   // today's kind of story
        bool same = half.A == end.A || half.A == end.B || half.B >= 0 && (half.B == end.A || half.B == end.B); s += same ? 1 : -4;   // about the same ones
        var animals = new[] { half.A, half.B }.Where(i => i >= 0 && !night.All[i].Person).ToList(); if (animals.Count > 0 && !animals.Contains(end.A) && !animals.Contains(end.B)) s -= 4;
        var from = new HashSet<int> { L.Count - 1 }; for (int i = L.Count - 1; i > day.Log.Count - 1; i--) if (from.Contains(i)) for (int j = i - 1; j >= 0; j--) if (Causes(L[j], L[i])) from.Add(j); s += from.Contains(day.Log.Count - 1) ? 2.5 : -2;   // the ending comes from what the day showed
        if (end.Verb is "sit" or "mend") s -= 1.2; if (end.Verb == "die") s -= 1; if (mood is not ('s' or 'd') && L.Any(l => l.Verb is "die" or "kill")) s -= 3.5; if (day.Afloat && mood != 's' && L.Any(l => l.Verb == "die")) s -= 7;   // death has its days
        if (Of(end.Verb).Alone) s -= .8; if (Of(half.Verb).Alone) s -= .5; if (Of(end.Verb).Mood == 'n') s -= 1; if (end.Verb is "come" or "watch" or "rest" or "stray" or "stalk" or "search" or "strand") s -= 2.5;   // that's no ending
        if (Follows(Of(end.Verb), night, end.A, end.B, L.Count - 1)) s += 1; s -= Math.Max(0, night.All.Where((_, i) => night.Seen(i)).Sum(b => b.Count > 1 ? 2 : 1) - 4) * .6;
        foreach (var w in new[] { day, night }) if (!Enumerable.Range(0, w.All.Length).Any(i => w.Seen(i) && w.All[i].Alive)) s -= 9;
        return s;
    }

    public readonly World Day, Night; public readonly int Seed; public readonly double Score;
    Saga(World d, World n, int seed, double score) { Day = d; Night = n; Seed = seed; Score = score; }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, int, int), Saga> told = new();
    /// <summary>turn: counts up from one day to the next. Each day deals another mood, so that stories differ even when chance doesn't.</summary>
    public static Saga Tell(string style, int place, int turn) => told.GetOrAdd((style, place, ((turn % 5) + 5) % 5), k =>
    {
        char mood = "tsfde"[k.Item3]; Saga? best = null; var r = new Random(place ^ 0x5A6A); bool afloat = Water(style) && r.NextDouble() < .45;
        var taste = deeds.Select(_ => Math.Exp((r.NextDouble() - .5) * 2.4)).ToArray(); int fond = r.Next(deeds.Length);   // every place has things that tend to happen there
        for (int i = 0; i < 500; i++)
        {
            var w = Start(style, r, afloat); int n = 2 + r.Next(3), m = 2 + r.Next(3); for (int j = 0; j < n; j++) Step(w, r, taste); var day = w.Copy();
            w.Night = true; foreach (var b in w.All) { b.Asleep = false; if (b.Doing != "stray") b.Doing = ""; } for (int j = 0; j < m; j++) Step(w, r, taste);
            double s = Worth(day, w, mood) + (w.Log.Any(l => l.Verb == deeds[fond].Verb) ? 1 : 0) + (w.Log[^1].Verb == deeds[fond].Verb ? 1.5 : 0) + r.NextDouble() * .8; if (best == null || s > best.Score) best = new(day, w, place, s);
        }
        return best!;
    });

    // ---- in words ----

    static string Kind(string m) => m switch { "trex" => "T. rex", "frog" => "space frog", _ => m };
    static string Herd(string m) => m is "sheep" or "deer" ? m : Kind(m) + "s";
    static string Say(World w, int i, HashSet<int> known) { var b = w.All[i]; if (b.Count > 1) return (known.Add(i) ? "some " : "the ") + Herd(b.Model); var k = (b.Old ? "old " : "") + Kind(b.Model); return (known.Add(i) ? "aeiou".Contains(k[0]) ? "an " : "a " : "the ") + k; }
    static string Text(World w, HashSet<int> known)
    {
        var (verb, a, b) = w.Log[^1]; var t = Of(verb).Text; if (verb is "mourn" && w.All[b].Grave) t = "{a} at {b}'s grave";
        t = t.Replace("{ride}", w.Ride switch { "rocket" => "a bad landing", "boat" => "{a} washed ashore", _ => "{a} and a breakdown" }).Replace("{way}", w.Ride switch { "rocket" => "rocket", "boat" => "boat", "wreckcar" => "car", _ => "truck" });
        if (t.Contains("{an}")) t = t.Replace("{an}", Kind(w.All[a].Model)); if (t.Contains("{a}")) t = t.Replace("{a}", Say(w, a, known)); if (t.Contains("{bn}")) t = t.Replace("{bn}", Kind(w.All[b].Model)); if (t.Contains("{b}")) t = t.Replace("{b}", Say(w, b, known));
        if (w.All[a].Count > 1) t = t.Replace("itself", "themselves"); return t;
    }
    public string Text(bool night) { var known = new HashSet<int>(); var d = Text(Day, known); return night ? Text(Night, known) : d; }
    /// <summary>For testing: everything that happened, the day's part first.</summary>
    public string Log => string.Join(", ", Night.Log.Select((l, i) => $"{(i == Day.Log.Count ? "| " : "")}{Night.All[l.A].Model} {l.Verb}{(l.B >= 0 ? " " + Night.All[l.B].Model : "")}"));

    public static void Dump(string file, int n)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew(); var o = new List<string>(); var ends = new Dictionary<string, int>(); var pairs = new HashSet<string>(); string[] all = { "Mountains", "Lake", "Canyon", "Dunes", "Far world", "City", "Islands", "Sea of clouds", "Misty ridges", "Clouds" };
        for (int i = 0; i < n; i++) { var s = Tell(all[i % all.Length], i * 7919 + 13, i / all.Length + i); o.Add($"{all[i % all.Length]} [{"tsfde"[(i / all.Length + i) % 5]} {s.Score:0.0}{(s.Day.Afloat ? " boat" : "")}]: {s.Text(false)}  ->  {s.Text(true)}\n      ({s.Log})"); var k = s.Day.Log[^1].Verb + " -> " + s.Night.Log[^1].Verb; ends[k] = ends.GetValueOrDefault(k) + 1; pairs.Add(s.Log); }
        o.Insert(0, $"{n} stories in {sw.ElapsedMilliseconds} ms, {pairs.Count} different, {ends.Count} kinds of day and night: {string.Join("; ", ends.OrderByDescending(e => e.Value).Take(40).Select(e => $"{e.Key} {e.Value}"))}"); System.IO.File.WriteAllLines(file, o);
    }
}
