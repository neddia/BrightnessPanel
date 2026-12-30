using System.Windows.Threading;

namespace Brightness;

/// <summary>Moves each monitor's brightness through the day like night color does with warmth: Day while the
/// sun is up, Evening after dusk, Late from bedtime to wake time. Between Evening and Day it follows the sun
/// in a smooth S-shaped curve: Evening until 6° below the horizon (end of twilight), Day once the sun is a set
/// part of the way to today's highest point, so Day is always reached. Late eases in and out over 30 minutes
/// and only ever dims. Changing brightness by hand pauses it until the next sunrise or sunset; a preset
/// pauses it for as long as the preset is on.</summary>
sealed class AutoBrightness
{
    public const double Dusk = -6;
    readonly App app;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(30) };
    public DateTime? PausedUntil { get; private set; }
    public bool Applying { get; private set; }
    public event Action? Changed;

    public AutoBrightness(App app)
    {
        this.app = app;
        timer.Tick += (_, _) => Update();
        timer.Start();
    }

    Settings S => app.Settings;
    public bool Paused => S.ActivePreset != null || PausedUntil is { } t && DateTime.Now < t;

    public sealed record SunDay(DateTime Rise, DateTime Noon, DateTime Set, double Peak);
    readonly Dictionary<DateTime, SunDay?> suns = new();

    /// <summary>Sunrise, solar noon (and how high the sun gets) and sunset for a date; null without a location
    /// or if the sun doesn't rise and set that day.</summary>
    public SunDay? Sun(DateTime date)
    {
        if (S.Latitude is not double lat || S.Longitude is not double lon) return null;
        var d0 = date.Date;
        if (suns.TryGetValue(d0, out var v)) return v;
        if (suns.Count > 8) suns.Clear();
        DateTime? rise = null, set = null; DateTime noon = d0; double best = -90;
        double prev = NightColor.SunElevation(d0.ToUniversalTime(), lat, lon);
        for (int m = 1; m <= 1440; m++)
        {
            var t = d0.AddMinutes(m);
            double e = NightColor.SunElevation(t.ToUniversalTime(), lat, lon);
            if (rise == null && prev < -0.833 && e >= -0.833) rise = t;
            if (prev >= -0.833 && e < -0.833) set = t;
            if (e > best) { best = e; noon = t; }
            prev = e;
        }
        return suns[d0] = rise is DateTime r && set is DateTime s && s > r ? new SunDay(r, noon, s, best) : null;
    }

    /// <summary>The sun part of the day: 0 = Evening, 1 = Day, for a local time.</summary>
    public double Level(DateTime local)
    {
        if (S.Latitude is not double lat || S.Longitude is not double lon) return 1;
        double el = NightColor.SunElevation(local.ToUniversalTime(), lat, lon);
        double peak = Sun(local)?.Peak ?? 45;
        double full = Dusk + (Math.Max(peak, 1) - Dusk) * Math.Clamp(S.AutoFullFrac, .1, 1);   // sun height where Day is reached
        double x = Math.Clamp((el - Dusk) / (full - Dusk), 0, 1);
        return 0.5 - 0.5 * Math.Cos(Math.PI * x);
    }

    public int LateFrom => S.AutoLateFrom ?? S.BedtimeMin;
    public int LateTo => S.AutoLateTo ?? S.WakeMin;

    /// <summary>0..1: how far into Late a time is (eases in and out over 30 minutes).</summary>
    public double LateAmount(DateTime local)
    {
        int m = local.Hour * 60 + local.Minute, len = (LateTo - LateFrom + 1440) % 1440, since = (m - LateFrom + 1440) % 1440;
        if (len <= 0 || since >= len) return 0;
        double x = Math.Clamp(Math.Min(since, len - since) / 30.0, 0, 1);
        return x * x * (3 - 2 * x);
    }

    public int DayOf(string key) => S.AutoDay.GetValueOrDefault(key, 80);
    public int EveningOf(string key) => S.AutoNight.GetValueOrDefault(key, 20);
    public int LateOf(string key) => S.AutoLate.TryGetValue(key, out var v) ? v : (int)Math.Round(EveningOf(key) * .6);

    /// <summary>The brightness a monitor should have at a local time.</summary>
    public int Value(string key, DateTime local) => Value(key, Level(local), LateAmount(local));

    /// <summary>The same, for a Level and LateAmount that are already known.</summary>
    public int Value(string key, double level, double l)
    {
        int day = DayOf(key), evening = EveningOf(key), late = LateOf(key);
        double v = evening + (day - evening) * level;
        if (l > 0) v += (Math.Min(late, v) - v) * l;   // Late only ever dims
        return (int)Math.Round(v);
    }

    public void Update(bool force = false)
    {
        if (PausedUntil <= DateTime.Now) PausedUntil = null;   // pause ran out: follow the sun again
        if (!S.AutoOn || Paused || S.Latitude == null) return;
        var now = DateTime.Now;
        Applying = true;
        try
        {
            foreach (var w in app.Workers.Values)
            {
                if (w.State == MonState.Missing || w.Value == MonitorWorker.Unknown) continue;
                int t = Value(w.Key, now);
                if (force || t != w.Value) app.SetLevel(w, t);
            }
        }
        finally { Applying = false; }
        Changed?.Invoke();
    }

    /// <summary>Called for every brightness change; ones made by hand pause following the sun.</summary>
    public void ManualChange()
    {
        if (!S.AutoOn || Applying) return;
        var a = app.Night.Next(true); var b = app.Night.Next(false);
        PausedUntil = a == null ? b : b == null ? a : (a < b ? a : b);
        PausedUntil ??= DateTime.Now.AddHours(3);
        Changed?.Invoke();
    }

    public void Resume() { PausedUntil = null; Update(force: true); }
}
