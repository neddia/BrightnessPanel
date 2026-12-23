namespace Brightness;

/// <summary>What a generated wallpaper is of: the kind of scene, and the thing to spot in it. All of it follows from the
/// date (and "New pair" count), so the panel can name a picture without painting it.
/// Scenes are dealt like cards: all of them come up before any repeats. The day and night pictures are of the same
/// place. What's in it is drawn by rarity, and some dates have their own (Christmas Eve, Halloween, meteor showers).</summary>
sealed record Recipe(string Style, int PlaceSeed, int MoodSeed, Recipe.Find? Spot)
{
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

    public static Recipe For(DateTime date, bool dark, int reroll)
    {
        var style = StyleFor(date, reroll);
        var spot = Special(date, dark) is Find s && Has(style, s.Needs) ? s : null;
        if (spot == null)
        {
            // not something from the last few days, or from the last few new pairs
            var recent = new HashSet<string>();
            for (int k = 1; k <= 5; k++)
                if ((reroll >= k ? Draw(date, dark, reroll - k, StyleFor(date, reroll - k), 0) : Draw(date.AddDays(reroll - k), dark, 0, StyleFor(date.AddDays(reroll - k), 0), 0)) is Find f) recent.Add(f.Id);
            for (int a = 0; a < 6; a++) { spot = Draw(date, dark, reroll, style, a); if (spot == null || !recent.Contains(spot.Id)) break; }
        }
        int place = Mix(Day(date), 100 + reroll);
        return new(style, place, Mix(place, dark ? 2 : 1), spot);
    }

    /// <summary>"Lake · a whale (rare)"</summary>
    public string Caption => Spot == null ? Style : $"{Style} · {Spot.Text}{(rarities[Spot.Rarity] is { Length: > 0 } q ? $" ({q})" : "")}";

    /// <summary>For testing: a chosen scene and find.</summary>
    public static Recipe Test(string style, string find, int seed, bool dark) =>
        new(style, seed, Mix(seed, dark ? 2 : 1), finds.Concat(new[] { meteors, sleigh, witch, fireworks, heart }).FirstOrDefault(f => f.Id == find));
}
