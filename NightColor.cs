using System.Windows.Threading;
using Microsoft.Win32;

namespace Brightness;

/// <summary>Warms the screens after sunset by lowering the monitors' own green and blue, like f.lux does
/// with the graphics card. Day 6500K; after sunset the evening temperature; from bedtime to wake time the
/// late temperature. Sun times are calculated locally from the saved location.</summary>
sealed class NightColor
{
    public const int Day = 6500, MinK = 1900;
    readonly App app;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(30) };
    int previewK; DateTime previewUntil;
    public int CurrentK { get; private set; } = Day;
    public event Action? Changed;

    public NightColor(App app)
    {
        this.app = app;
        timer.Tick += (_, _) => Update();
        timer.Start();
        ImportFlux();
    }

    Settings S => app.Settings;

    /// <summary>One-time copy of location, temperatures and wake time from f.lux.</summary>
    void ImportFlux()
    {
        if (S.NightImported) return;
        S.NightImported = true;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Michael Herf\flux\Preferences");
            if (k != null)
            {
                // Stored as hundredths of a degree in a 32-bit field: negative longitudes wrap around.
                if (k.GetValue("Latitude") is int lat) S.Latitude = lat / 100.0;
                if (k.GetValue("Longitude") is int lon) S.Longitude = lon / 100.0;
                if (k.GetValue("Indoor") is int ev && ev >= MinK && ev <= Day) S.EveningK = ev;
                if (k.GetValue("Late") is int late && late >= MinK && late <= Day) S.LateK = late;
                if (k.GetValue("waketime") is int wake && wake is >= 0 and < 1440) S.WakeMin = wake;
                Log.Write($"night: imported from f.lux: {S.Latitude}, {S.Longitude}, {S.EveningK}K/{S.LateK}K, wake {S.WakeMin / 60}:{S.WakeMin % 60:00}");
            }
        }
        catch (Exception ex) { Log.Write("night: f.lux import: " + ex.Message); }
        S.Save();
    }

    /// <summary>Shows a temperature for a few seconds while its slider moves, then goes back to the schedule.</summary>
    public void Preview(int k) { previewK = k; previewUntil = DateTime.UtcNow.AddSeconds(5); Update(); }

    // Big jumps (app start, switching on or off, a new location) glide over a few seconds instead of
    // snapping; the slow change through sunset already moves in small steps.
    readonly DispatcherTimer glide = new() { Interval = TimeSpan.FromMilliseconds(60) };
    double glideFrom, glideTo; DateTime glideStart;
    const double GlideSeconds = 4;

    public void Update(bool force = false)
    {
        bool preview = DateTime.UtcNow < previewUntil;
        int k = !S.NightOn ? Day : preview ? previewK : TargetK(DateTime.Now);
        timer.Interval = TimeSpan.FromSeconds(preview ? 1 : 30);
        if (glide.IsEnabled)
        {
            if (!preview && Math.Abs(k - glideTo) < 10) return;   // already on its way there
            glide.Stop();
        }
        if (!force && Math.Abs(k - CurrentK) < 10) return;
        if (!preview && Math.Abs(1e6 / k - 1e6 / CurrentK) > 25)   // more than a small step (in mired)
        {
            glideFrom = CurrentK; glideTo = k; glideStart = DateTime.UtcNow;
            if (glide.Tag == null) { glide.Tag = true; glide.Tick += (_, _) => GlideStep(); }
            glide.Start();
            return;
        }
        Apply(k);
    }

    void GlideStep()
    {
        double t = Math.Min(1, (DateTime.UtcNow - glideStart).TotalSeconds / GlideSeconds);
        double e = Smooth(t);
        Apply((int)Math.Round(Mix(glideFrom, glideTo, e) / 10) * 10);
        if (t >= 1) glide.Stop();
    }

    void Apply(int k)
    {
        CurrentK = k;
        var (r, g, b) = Multipliers(k);
        var (sr, sg, sb) = SignalMultipliers(k);
        foreach (var w in app.Workers.Values)
        {
            if (S.NightOnGpu(w.Key) || w.Software || Ddc.IsLaptop(w.Key)) { w.SetTint(1, 1, 1); app.Dimmer.SetNight(w, sr, sg, sb); }
            else { app.Dimmer.SetNight(w, 1, 1, 1); w.SetTint(r, g, b); }
        }
        Changed?.Invoke();
    }

    /// <summary>Puts the user's own colors back (on quit or when switched off).</summary>
    public void Release()
    {
        glide.Stop();
        foreach (var w in app.Workers.Values) { w.SetTint(1, 1, 1); app.Dimmer.SetNight(w, 1, 1, 1); }
        CurrentK = Day;
    }

    public int TargetK(DateTime local)
    {
        if (S.Latitude is not double lat || S.Longitude is not double lon) return Day;
        double el = SunElevation(local.ToUniversalTime(), lat, lon);
        // Fade from the sun at 3° above the horizon to 6° below (end of civil twilight), about 40–60 minutes.
        double sun = Smooth(Math.Clamp((3 - el) / 9, 0, 1));
        double k = Mix(Day, S.EveningK, sun);

        int m = local.Hour * 60 + local.Minute, len = (S.WakeMin - S.BedtimeMin + 1440) % 1440, since = (m - S.BedtimeMin + 1440) % 1440;
        if (len > 0 && since < len)
        {
            double late = Smooth(Math.Clamp(Math.Min(since, len - since) / 30.0, 0, 1));   // 30 min in and out
            k = Mix(k, Math.Min(S.LateK, k), late);
        }
        return (int)Math.Round(k / 10) * 10;
    }

    static double Smooth(double x) => x * x * (3 - 2 * x);
    /// <summary>Blends in mired (1/K), which matches how the change looks.</summary>
    static double Mix(double a, double b, double t) => 1 / (1 / a + (1 / b - 1 / a) * t);

    /// <summary>Red/green/blue multipliers on light output for a color temperature, with 6500K as 1/1/1.
    /// The blackbody table (like f.lux's) is in signal values; f.lux scales the signal, which the screen's
    /// 2.2 gamma turns into a much bigger cut in light. Monitor RGB levels act on light, so raise to 2.2
    /// to look the same as f.lux at the same temperature.</summary>
    public static (double R, double G, double B) Multipliers(int k)
    {
        var (r, g, b) = SignalMultipliers(k);
        return (Math.Pow(r, 2.2), Math.Pow(g, 2.2), Math.Pow(b, 2.2));
    }

    /// <summary>Multipliers on the signal, for the graphics card's gamma table (what f.lux does).</summary>
    public static (double R, double G, double B) SignalMultipliers(int k)
    {
        var (r, g, b) = Rgb(k); var (r0, g0, b0) = Rgb(Day);
        return (Math.Min(1, r / r0), Math.Min(1, g / g0), Math.Min(1, b / b0));
    }

    /// <summary>Blackbody color approximation (Tanner Helland), 0–255.</summary>
    static (double, double, double) Rgb(int kelvin)
    {
        double t = kelvin / 100.0;
        double r = t <= 66 ? 255 : 329.698727446 * Math.Pow(t - 60, -0.1332047592);
        double g = t <= 66 ? 99.4708025861 * Math.Log(t) - 161.1195681661 : 288.1221695283 * Math.Pow(t - 60, -0.0755148492);
        double b = t >= 66 ? 255 : t <= 19 ? 0 : 138.5177312231 * Math.Log(t - 10) - 305.0447927307;
        return (Math.Clamp(r, 0, 255), Math.Clamp(g, 0, 255), Math.Clamp(b, 0, 255));
    }

    /// <summary>Sun's height above the horizon in degrees (low-precision solar position, ~0.1°).</summary>
    public static double SunElevation(DateTime utc, double lat, double lon)
    {
        double n = utc.ToOADate() + 2415018.5 - 2451545.0;   // days since J2000
        double rad = Math.PI / 180;
        double L = (280.460 + 0.9856474 * n) % 360;
        double g = ((357.528 + 0.9856003 * n) % 360) * rad;
        double lambda = (L + 1.915 * Math.Sin(g) + 0.020 * Math.Sin(2 * g)) * rad;
        double eps = (23.439 - 0.0000004 * n) * rad;
        double ra = Math.Atan2(Math.Cos(eps) * Math.Sin(lambda), Math.Cos(lambda));
        double dec = Math.Asin(Math.Sin(eps) * Math.Sin(lambda));
        double gmst = (18.697374558 + 24.06570982441908 * n) % 24;
        double ha = (gmst * 15 + lon) * rad - ra;
        return Math.Asin(Math.Sin(lat * rad) * Math.Sin(dec) + Math.Cos(lat * rad) * Math.Cos(dec) * Math.Cos(ha)) / rad;
    }

    /// <summary>Next time today/tomorrow the sun crosses the horizon going down (sunset) or up (sunrise).</summary>
    public DateTime? Next(bool sunset)
    {
        if (S.Latitude is not double lat || S.Longitude is not double lon) return null;
        var t = DateTime.Now; double prev = SunElevation(t.ToUniversalTime(), lat, lon);
        for (int i = 0; i < 24 * 30; i++)
        {
            t = t.AddMinutes(2);
            double e = SunElevation(t.ToUniversalTime(), lat, lon);
            if (sunset ? prev > -0.83 && e <= -0.83 : prev < -0.83 && e >= -0.83) return t;
            prev = e;
        }
        return null;
    }

    public static bool FluxRunning => System.Diagnostics.Process.GetProcessesByName("flux").Length > 0;
}
