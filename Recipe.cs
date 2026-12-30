namespace Brightness;

/// <summary>What a generated wallpaper is of: the kind of scene, and the thing to spot in it. All of it follows from the
/// date (and "New pair" count), so the panel can name a picture without painting it.
/// Scenes are dealt like cards: all of them come up before any repeats. The day and night pictures are of the same
/// place, and so are those of all monitors, but each monitor has its own thing to spot. What's in it is drawn by rarity, and some dates have their own (Christmas Eve, Halloween, meteor showers).</summary>
sealed record Recipe(string Style, int PlaceSeed, int MoodSeed, Recipe.Find? Spot)
{
    /// <summary>0: this monitor has the sun or moon. Otherwise which side it's on: -1 a monitor to the left has it, 1 to the right.</summary>
    public int SunSide { get; init; }
    /// <summary>This monitor has the place's one-off sights: the ringed planet, the Milky Way, the bridge.</summary>
    public bool Wonder { get; init; } = true;
    /// <summary>One of the monitors has something that needs a full moon.</summary>
    public bool FullMoon { get; init; }

    /// <summary>A story: one idea the whole picture serves. Tale: an event that fills it. Thing and Stage: something strange, and how it's put there.</summary>
    public string Tale { get; init; } = "";
    public string Thing { get; init; } = "";
    public string Stage { get; init; } = "";
    /// <summary>Or a story about someone, which starts by day and ends at night.</summary>
    public Saga? Plot { get; init; }

    static bool NeedsMoon(Find? f) => f?.Id is "bloodmoon" or "sleigh" or "witch" or "moon";
    /// <summary>Things too alike to have on two monitors at once.</summary>
    static string Kin(string id) => id switch { "balloons" or "heart" => "balloon", "meteors" => "shootingstar", "sleigh" or "witch" or "moon" => "bloodmoon", "storm" => "lighthouse", "campfire" => "cabin", _ => id };

    public static readonly string[] Styles = { "Mountains", "Islands", "Canyon", "Misty ridges", "City", "Silk", "Lake", "Dunes", "Sea of clouds", "Clouds", "Far world", "Paper cut" };

    /// <summary>Rarity 0 common, 1 uncommon, 2 rare, 3 legendary. Needs: sky, water, ground (somewhere to stand), far (hills to stand behind).</summary>
    public sealed record Find(string Id, string Text, int Rarity, bool Day, bool Night, string Needs);

    static readonly string[] rarities = { "", "", "rare", "legendary" };
    static readonly double[] odds = { .52, .33, .125, .025 };

    static readonly Find[] finds =
    {
        new("birds", "a flock of birds", 0, true, false, "sky"),
        new("balloon", "a hot-air balloon", 0, true, false, "sky"),
        new("contrail", "a jet passing over", 0, true, false, "sky"),
        new("sailboat", "a sailboat", 0, true, true, "water"),
        new("cabin", "a cabin", 0, true, true, "ground"),
        new("campfire", "a campfire", 0, false, true, "ground"),
        new("shootingstar", "a shooting star", 0, false, true, "sky"),
        new("constellation", "a new constellation", 0, false, true, "sky"),
        new("balloons", "a balloon festival", 1, true, false, "sky"),
        new("kite", "a runaway kite", 1, true, false, "sky"),
        new("paperplane", "a paper plane", 1, true, false, "sky"),
        new("airship", "an airship", 1, true, true, "sky"),
        new("lanterns", "paper lanterns", 1, false, true, "sky"),
        new("lighthouse", "a lighthouse", 1, true, true, "water"),
        new("fireflies", "fireflies", 1, false, true, "ground"),
        new("rainbow", "a rainbow", 2, true, false, "sky"),
        new("whale", "a whale", 2, true, true, "water"),
        new("skyisland", "a floating island", 2, true, true, "sky"),
        new("aurora", "a red aurora", 2, false, true, "sky"),
        new("comet", "a comet", 2, false, true, "sky"),
        new("bloodmoon", "a blood moon", 2, false, true, "sky"),
        new("ufo", "a visitor", 2, false, true, "ground"),
        new("dragon", "a dragon", 3, true, true, "sky"),
        new("serpent", "a sea serpent", 3, true, true, "water"),
        new("giant", "a giant", 3, true, true, "far"),
    };

    static readonly Find meteors = new("meteors", "a meteor shower", 2, false, true, "sky"),
        sleigh = new("sleigh", "someone's running late", 3, false, true, "sky"), witch = new("witch", "a witch", 3, false, true, "sky"),
        fireworks = new("fireworks", "fireworks", 2, false, true, "sky"), heart = new("heart", "a heart-shaped balloon", 2, true, false, "sky");

    static Find? Special(DateTime d, bool dark) => (d.Month, d.Day, dark) switch
    {
        (12, 24, true) => sleigh,
        (10, 31, true) => witch,
        (12, 31, true) or (1, 1, true) or (7, 4, true) => fireworks,
        (2, 14, false) => heart,
        // nights the real showers peak
        (1, 3, true) or (4, 22, true) or (5, 5, true) or (8, 11, true) or (8, 12, true) or (8, 13, true) or (10, 21, true) or (11, 17, true) or (12, 13, true) or (12, 14, true) => meteors,
        _ => null
    };

    static bool Has(string style, string needs) => needs switch
    {
        "sky" => style is not ("Silk" or "Paper cut"),
        "water" => style is "Lake" or "Islands" or "City",
        "ground" => style is "Mountains" or "Lake" or "Dunes" or "Canyon" or "Far world",
        "far" => style is "Mountains" or "Lake" or "Dunes" or "Canyon" or "Far world" or "Misty ridges" or "Sea of clouds",
        _ => false
    };

    static int Day(DateTime d) => (int)(d.Date.Ticks / TimeSpan.TicksPerDay);
    static int Mix(int a, int b) { unchecked { uint h = (uint)a * 2654435761u ^ (uint)b * 1597334677u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (int)(h & 0x7FFFFFFF); } }

    static int[] Shuffled(int seed, int n)
    {
        var r = new Random(seed); var p = Enumerable.Range(0, n).ToArray();
        for (int i = n - 1; i > 0; i--) { int j = r.Next(i + 1); (p[i], p[j]) = (p[j], p[i]); }
        return p;
    }

    /// <summary>The first and second half of Styles are shuffled apart, so at least a week goes by before a scene returns.</summary>
    static int[] Deck(int cycle) { int h = Styles.Length / 2; return Shuffled(Mix(cycle, 77), h).Concat(Shuffled(Mix(cycle, 78), h).Select(i => i + h)).ToArray(); }

    static string StyleFor(DateTime date, int reroll)
    {
        int n = Styles.Length, d = Day(date), cycle = d / n;
        var deck = Deck(cycle);
        int today = deck[d % n];
        if (reroll == 0) return Styles[today];
        // "New pair" deals through all the other scenes before repeating
        var rest = Shuffled(Mix(d, 1000 + (reroll - 1) / (n - 1)), n).Where(i => i != today).ToArray();
        return Styles[rest[(reroll - 1) % (n - 1)]];
    }

    static Find? Draw(DateTime date, bool dark, int reroll, string style, int attempt)
    {
        var r = new Random(Mix(Mix(Day(date), dark ? 5 : 3), reroll * 64 + attempt));
        double roll = r.NextDouble(); int want = 0;
        while (want < 3 && roll > odds[want]) roll -= odds[want++];
        for (; want >= 0; want--)
        {
            var c = finds.Where(f => f.Rarity == want && (dark ? f.Night : f.Day) && Has(style, f.Needs)).ToArray();
            if (c.Length > 0) return c[r.Next(c.Length)];
        }
        return null;
    }

    // ---- stories ----

    /// <summary>The strange things: one of them, many of them, and the ways they can be staged.</summary>
    static readonly (string Id, string One, string Many, string Stages)[] things =
    {
        ("obelisk", "an obelisk", "obelisks", "colossus avenue circle scatter close drowned"),
        ("jelly", "a sky jellyfish", "sky jellyfish", "adrift hover"),
        ("door", "a door to somewhere", "doors to somewhere", "close scatter hover drowned"),
        ("head", "a stone head", "stone heads", "colossus scatter close drowned avenue"),
        ("umbrella", "an umbrella", "umbrellas", "adrift"),
        ("ring", "a gate of stone", "gates of stone", "colossus avenue close hover drowned"),
        ("chess", "a giant chess piece", "a forgotten chess game", "scatter colossus drowned"),
        ("orb", "a mirror ball", "mirror balls", "hover scatter adrift close"),
        ("bones", "old bones", "old bones", "close colossus"),
        ("lamp", "a street lamp", "street lamps", "avenue drowned scatter"),
        ("hand", "a stone hand", "stone hands", "colossus close drowned scatter"),
        ("teacup", "an enormous teacup", "teacups", "colossus close adrift"),
        ("monolith", "a monolith", "monoliths", "hover close circle colossus drowned"),
        ("stairs", "stairs to nowhere", "stairs to nowhere", "close colossus drowned"),
        ("watch", "a lost watch", "lost watches", "close colossus adrift"),
        ("column", "a lone column", "fallen columns", "avenue circle scatter drowned"),
        ("chair", "an enormous chair", "chairs", "colossus close adrift"),
        ("cube", "a cube coming apart", "cubes coming apart", "hover close"),
    };
    static bool Stands(string style, string stage) => stage switch
    {
        "drowned" => style is "Lake" or "Islands",
        "adrift" => style is not ("Silk" or "Paper cut"),
        "hover" => style is not ("Silk" or "Paper cut" or "City"),
        "colossus" => style is "Mountains" or "Lake" or "Dunes" or "Canyon" or "Far world" or "Sea of clouds",
        "circle" => style is "Mountains" or "Dunes" or "Far world",
        "avenue" or "scatter" or "close" => style is "Mountains" or "Dunes" or "Canyon" or "Far world",
        _ => false
    };

    sealed record Story(string Tale, string Thing, string Stage, string Text);

    /// <summary>The story of the picture, if it has one. Most often it's about someone, and goes on from day to night. Otherwise strange things, which stand there day and night, or events, which come and go.</summary>
    static Story? StoryFor(DateTime date, bool dark, int reroll, string style)
    {
        if (style is "Silk" or "Paper cut") return null; int place = Mix(Day(date), 100 + reroll); var r = new Random(Mix(place, 501)); string tale = "", thing = "", stage = "", text = "";
        if (new Random(Mix(place, 507)).NextDouble() < .88) return null;   // now and then, instead of someone's
        // dealt in turn, so the same thing doesn't come back soon
        (string Id, string One, string Many, string Stages) Next(Func<string, bool> fits) { int n = things.Length, at = Day(date) * 7 + reroll; for (int i = 0; i < n; i++) { var t = things[(at + i) % n]; if (t.Stages.Split(' ').Any(fits)) return t; } return things[0]; }
        if (r.NextDouble() < .28)
        {
            var t = Next(s => Stands(style, s)); var ways = t.Stages.Split(' ').Where(s => Stands(style, s)).ToArray(); if (ways.Length > 0) { thing = t.Id; stage = ways[r.Next(ways.Length)]; text = stage switch { "avenue" => $"an avenue of {t.Many}", "circle" => $"a ring of {t.Many}", "scatter" or "adrift" => t.Many, _ => t.One }; }
        }
        var e = new Random(Mix(place, dark ? 503 : 502));
        if (thing == "" && e.NextDouble() < .30)
        {
            var l = new List<(string Id, string Text)>(); bool open = Has(style, "ground") || style == "Sea of clouds";
            if (!dark && open) l.Add(("balloons", "hundreds of balloons")); if (style == "Sea of clouds") { l.Add(("whale", "a whale in the clouds")); l.Add(("whale", "a whale in the clouds")); } if (!dark && style == "Islands") { l.Add(("top", "seen from above")); l.Add(("top", "seen from above")); }
            if (dark && style is "Islands" or "Lake" && dark) l.Add(("storm", "a lighthouse in a storm")); if (dark && style is "Lake" or "Mountains" && dark) l.Add(("lanterns", "a sky full of lanterns")); if (dark && open && style is not ("Sea of clouds" or "Canyon")) l.Add(("moon", ""));
            if (l.Count > 0) { (tale, text) = l[e.Next(l.Count)]; if (tale == "moon") { if (e.NextDouble() < .35) text = "home under the moon"; else { var t = Next(s => s is "close" or "colossus"); thing = t.Id; stage = "hill"; text = $"{t.One} under the moon"; } } }
        }
        return tale + thing == "" ? null : new(tale, thing, stage, text);
    }

    /// <summary>What each of the monitors shows (left to right): the same place, but never the same thing to spot.</summary>
    static (Find?[] Spots, Story? Story, int At, Saga?[] Sagas) Spots(DateTime date, bool dark, int reroll, string style, int monitors)
    {
        var story = StoryFor(date, dark, reroll, style); if (Special(date, dark) is Find sp && Has(style, sp.Needs)) story = null;
        bool odd = StoryFor(date, false, reroll, style) != null || StoryFor(date, true, reroll, style) != null;   // a day for strange things and events, on one of the monitors
        var l = new Find?[monitors]; var sagas = new Saga?[monitors]; var used = new HashSet<string>(); int first = Mix(Mix(Day(date), 100 + reroll), 11) % monitors;   // a story ends on the monitor it started on
        for (int k = 0; k < monitors; k++)
        {
            Find? f = null;
            if (k == 0)
            {
                f = story is { } y && y.Text != "" ? new(y.Tale != "" ? y.Tale : y.Thing, y.Text, 0, true, true, "") : First(date, dark, reroll, style);
            }
            else for (int a = 10 * k; a < 10 * k + 12 && f == null; a++) if (Draw(date, dark, reroll + 5000 * k, style, a) is Find g && !used.Contains(Kin(g.Id))) f = g;   // or nothing, if all that fits is taken
            // almost every picture is about someone; what's up in the sky may come on top
            int m = (first + k) % monitors, place = Mix(Mix(Day(date), 100 + reroll), 900 + m); if (k > 0 || !odd)
            {
                var s = sagas[m] = Saga.Tell(style, place, Day(date) + reroll + m * 2); bool both = f is { Needs: "sky" }; f = both ? f! with { Text = s.Text(dark) + " · " + f.Text } : new("saga" + m, s.Text(dark), 0, true, true, "");
            }
            if (f != null) used.Add(Kin(f.Id));
            l[m] = f;
        }
        return (l, story, first, sagas);
    }

    static Find? First(DateTime date, bool dark, int reroll, string style)
    {
        var spot = Special(date, dark) is Find s && Has(style, s.Needs) ? s : null;
        if (spot == null)
        {
            // not something from the last few days, or from the last few new pairs
            var recent = new HashSet<string>();
            for (int k = 1; k <= 5; k++)
                if ((reroll >= k ? Draw(date, dark, reroll - k, StyleFor(date, reroll - k), 0) : Draw(date.AddDays(reroll - k), dark, 0, StyleFor(date.AddDays(reroll - k), 0), 0)) is Find f) recent.Add(f.Id);
            for (int a = 0; a < 6; a++) { spot = Draw(date, dark, reroll, style, a); if (spot == null || !recent.Contains(spot.Id)) break; }
        }
        return spot;
    }

    public static Recipe For(DateTime date, bool dark, int reroll, int monitor, int monitors)
    {
        monitors = Math.Max(1, monitors); var style = StyleFor(date, reroll); var (spots, story, at, sagas) = Spots(date, dark, reroll, style, monitors);
        int place = Mix(Day(date), 100 + reroll), mood = Mix(place, dark ? 2 : 1), sun = Array.FindIndex(spots, NeedsMoon); bool full = sun >= 0; var here = monitor == at ? story : null; if (!full) sun = Mix(mood, 8) % monitors;
        return new(style, place, mood, spots[monitor]) { SunSide = Math.Sign(sun - monitor), Wonder = monitor == (sun + 1) % monitors, FullMoon = full, Tale = here?.Tale ?? "", Thing = here?.Thing ?? "", Stage = here?.Stage ?? "", Plot = sagas[monitor] };
    }

    /// <summary>"Lake · a whale (rare) · a cabin"</summary>
    public static string Caption(DateTime date, bool dark, int reroll, int monitors)
    {
        var style = StyleFor(date, reroll);
        return string.Join(" · ", Spots(date, dark, reroll, style, Math.Max(1, monitors)).Spots.OfType<Find>().Select(Name).Prepend(style));
    }
    static string Name(Find f) => f.Text + (rarities[f.Rarity] is { Length: > 0 } q ? $" ({q})" : "");
    /// <summary>What this one picture shows.</summary>
    public string Title => Spot == null ? Style : $"{Style} · {Name(Spot)}";

    /// <summary>For testing: a chosen scene and find.</summary>
    public static Recipe Test(string style, string find, int seed, bool dark) =>
        new(style, seed, Mix(seed, dark ? 2 : 1), finds.Concat(new[] { meteors, sleigh, witch, fireworks, heart }).FirstOrDefault(f => f.Id == find)) { FullMoon = find is "bloodmoon" or "sleigh" or "witch" };
    /// <summary>For testing: a chosen story, "tale/thing/stage", or "plot/mood", a number from 0.</summary>
    public static Recipe TestStory(string style, string story, int seed, bool dark) { var p = story.Split('/'); if (p[0] == "plot") return new(style, seed, Mix(seed, dark ? 2 : 1), null) { Plot = Saga.Tell(style, seed, int.Parse(p[1])) }; return new(style, seed, Mix(seed, dark ? 2 : 1), null) { Tale = p[0], Thing = p[1], Stage = p[2] }; }
}
