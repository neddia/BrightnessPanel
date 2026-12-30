namespace Brightness.Worlds;

/// <summary>What there is to see on a day, on each monitor. All of it follows from the date (and the "New pair" count).
/// All monitors are in the same kind of place, in the same colors and light, and each has its own strange thing in it. The day and night pictures show the same thing from the same spot.
/// Places are dealt like cards: at least six days go by before one returns, and "New pair" goes through all the others first. The rest is up to the rules in World, to those in More for what's going on, and on holidays to those in Holiday.</summary>
static class Daily
{
    static int Day(DateTime d) => (int)(d.Date.Ticks / TimeSpan.TicksPerDay);
    static int Mix(int a, int b) { unchecked { uint h = (uint)a * 2654435761u ^ (uint)b * 1597334677u; h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; return (int)(h & 0x7FFFFFFF); } }
    static int[] Shuffled(int seed, int n) { var r = new Random(seed); var p = Enumerable.Range(0, n).ToArray(); for (int i = n - 1; i > 0; i--) { int j = r.Next(i + 1); (p[i], p[j]) = (p[j], p[i]); } return p; }

    static string PlaceFor(DateTime date, int reroll)
    {
        if (Feast.On(date) is { } f) { int m = f.Places.Length; return f.Places[Shuffled(Mix(Day(date), 40 + reroll / m), m)[reroll % m]]; }
        int n = World.places.Length, half = n / 2, d = Day(date), cycle = d / n; var deck = Shuffled(Mix(cycle, 77), half).Concat(Shuffled(Mix(cycle, 78), n - half).Select(i => i + half)).ToArray(); int today = deck[d % n]; if (reroll == 0) return World.places[today];
        var rest = Shuffled(Mix(d, 1000 + (reroll - 1) / (n - 1)), n).Where(i => i != today).ToArray(); return World.places[rest[(reroll - 1) % (n - 1)]];
    }
    static string Called(string place) => place switch { "mirror" => "Salt flat", "clouds" => "Sea of clouds", "valley" => "Mountain valley", _ => char.ToUpper(place[0]) + place[1..] };

    /// <summary>Paints it, and says what it is: "Dunes · duck, as big as a tower, floating".</summary>
    public static (byte[] Pixels, string Title) Paint(DateTime date, bool dark, int reroll, int monitor, int monitors, int w, int h, bool south)
    {
        try
        {
        monitors = Math.Max(1, monitors); int seed = Mix(Day(date), 100 + reroll); var place = PlaceFor(date, reroll);
        double moon = ((date.Date.AddHours(22).ToUniversalTime() - new DateTime(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc)).TotalDays / 29.530588853) % 1; if (south) moon = 1 - moon;   // the real one
        // one sky has one sun: only one of the monitors is turned toward it
        var world = World.Make((ulong)seed, place, (ulong)Mix(seed, 900 + monitor), dark, monitor == Mix(seed, 8) % monitors, (float)moon, w / (float)h, Feast.On(date), reroll * monitors + monitor, Day(date));
        var px = world.Paint(w, h); return (px, $"{(world.Twist == "" ? Called(place) : char.ToUpper(world.Twist[0]) + world.Twist[1..] + " " + Called(place).ToLower())} · {world.Title}");
        }
        finally { Small.Forget(); }   // also when painting fails, so the models don't stay in memory
    }
}
