using System.IO;
using System.Text.Json;

namespace Brightness;

sealed class Preset
{
    public string Name { get; set; } = "";
    public Dictionary<string, int> Values { get; set; } = new();
    /// <summary>Per monitor: VCP code (hex) to value. Older presets have none and only set brightness.</summary>
    public Dictionary<string, Dictionary<string, int>> Picture { get; set; } = new();
    /// <summary>One brightness for every monitor, whichever are connected; used instead of Values.</summary>
    public int? All { get; set; }
    /// <summary>Windows dark (true) or light (false) mode and accent color; null leaves them alone.</summary>
    public bool? Dark { get; set; }
    public string? Accent { get; set; }
    /// <summary>Only in PresetBack: the taskbar's mode, which can differ from the apps'.</summary>
    public bool? DarkTaskbar { get; set; }
}

sealed class GammaBackup
{
    public ushort[] Base { get; set; } = Array.Empty<ushort>();
    public ushort[] Written { get; set; } = Array.Empty<ushort>();
}

/// <summary>How a monitor was the first time the app saw it. VCP code (hex) to value; brightness ("10") in percent.</summary>
sealed class MonitorOriginal
{
    public DateTime Saved { get; set; }
    public Dictionary<string, int> Values { get; set; } = new();
}

/// <summary>What the app found out about a monitor by itself.</summary>
sealed class MonitorLearned
{
    /// <summary>The monitor's own list of what it supports.</summary>
    public string? Capabilities { get; set; }
    /// <summary>Red, green and blue only work in its custom color preset.</summary>
    public bool ColorLocked { get; set; }
    /// <summary>Color presets that read back as another number than was written.</summary>
    public Dictionary<string, int> PresetReads { get; set; } = new();
}

sealed class Settings
{
    public Dictionary<string, MonitorLearned> Monitors { get; set; } = new();
    public Dictionary<string, MonitorOriginal> Originals { get; set; } = new();
    public List<Preset> Presets { get; set; } = new();
    /// <summary>The preset that's switched on, if any. It holds until it's switched off.</summary>
    public string? ActivePreset { get; set; }
    /// <summary>How the monitors were before it, to put back when it's switched off.</summary>
    public Preset? PresetBack { get; set; }
    public Dictionary<string, int> LastValues { get; set; } = new();
    public DimMethod Method { get; set; } = DimMethod.Auto;
    public Dictionary<string, int> ContrastBackup { get; set; } = new();
    public Dictionary<string, GammaBackup> Gamma { get; set; } = new();
    public bool PictureOpen { get; set; }
    public Dictionary<string, Dictionary<string, int>> LastPicture { get; set; } = new();
    public bool NightOn { get; set; }
    public bool NightOpen { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    /// <summary>The ZIP code the location came from; empty if it came from Windows or an older version.</summary>
    public string Zip { get; set; } = "";
    /// <summary>The nearby ZIP used in its place, if it isn't in the list.</summary>
    public string ZipNear { get; set; } = "";
    public int EveningK { get; set; } = 3400;
    public int LateK { get; set; } = 2700;
    public int BedtimeMin { get; set; } = 22 * 60;
    public int WakeMin { get; set; } = 6 * 60;
    /// <summary>Monitors whose night color uses their own RGB levels. Everything else goes through the graphics
    /// card, which works on any screen; RGB levels differ a lot between models and some can't be put back exactly.</summary>
    public List<string> NightMonitor { get; set; } = new();
    /// <summary>Older versions listed the graphics-card ones instead; turned into NightMonitor when loaded.</summary>
    public List<string>? NightGpu { get; set; }
    public bool NightOnGpu(string key) => !NightMonitor.Contains(key);
    /// <summary>Monitors that have replied to a command at least once. Others get software dimming if they stay silent.</summary>
    public List<string> Answered { get; set; } = new();
    /// <summary>The "start with Windows?" question was answered.</summary>
    public bool StartAsked { get; set; }
    /// <summary>The "add to the Start menu?" question was answered.</summary>
    public bool MenuAsked { get; set; }
    /// <summary>Which version of these settings the file was last brought up to.</summary>
    public int SettingsVersion { get; set; }
    /// <summary>Look for a new version when the app starts and once a day.</summary>
    public bool UpdateCheck { get; set; } = true;
    public bool AutoOn { get; set; }
    public bool AutoOpen { get; set; }
    /// <summary>Old setting (sun height for full Day), no longer used.</summary>
    public double AutoCurve { get; set; } = 20;
    /// <summary>Day is reached when the sun is this part of the way (0.1..1) from dusk to today's highest point.</summary>
    public double AutoFullFrac { get; set; } = .6;
    /// <summary>Late brightness per monitor, from AutoLateFrom to AutoLateTo (default: night color's bedtime and wake time).</summary>
    public Dictionary<string, int> AutoLate { get; set; } = new();
    public int? AutoLateFrom { get; set; }
    public int? AutoLateTo { get; set; }
    public Dictionary<string, int> AutoDay { get; set; } = new();
    /// <summary>Evening brightness per monitor (after dusk); named Night in older versions.</summary>
    public Dictionary<string, int> AutoNight { get; set; } = new();
    public bool ThemeOn { get; set; }
    public bool ThemeOpen { get; set; }
    public bool ThemeImported { get; set; }
    /// <summary>Switch Windows between light and dark mode. Off = the theme only does the pieces below.</summary>
    public bool ThemeMode { get; set; } = true;
    public bool ThemeAccent { get; set; } = true;
    public bool ThemeWallpaper { get; set; } = true;
    public bool ThemePointer { get; set; }
    public string AccentDay { get; set; } = "#0078D4";
    public string AccentNight { get; set; } = "#E81123";
    /// <summary>Get a new day and night wallpaper every day instead of using WallDay/WallNight.</summary>
    public bool WallDaily { get; set; } = true;
    /// <summary>With WallDaily: photos and paintings from online instead of ones generated here.</summary>
    public bool WallOnline { get; set; } = true;
    public int WallReroll { get; set; }
    public string WallRerollDate { get; set; } = "";
    public string WallDay { get; set; } = "";
    public string WallNight { get; set; } = "";
    public string PointerDay { get; set; } = ThemeSwitch.DefaultPointer;
    public string PointerNight { get; set; } = "Windows Inverted";
    /// <summary>Minutes after sunrise that light starts, and after sunset that dark starts.</summary>
    public int LightOffsetMin { get; set; }
    public int DarkOffsetMin { get; set; } = 15;
    internal bool NoSave;
    static readonly object saveGate = new();

    // BRIGHTNESS_DIR is for testing (acting as a new PC).
    public static readonly string Dir = Environment.GetEnvironmentVariable("BRIGHTNESS_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Brightness");
    static string FilePath => Path.Combine(Dir, "settings.json");

    public static Settings Load()
    {
        Settings s = new();
        if (!File.Exists(FilePath))   // something to start from
            s.Presets.AddRange(new[] { new Preset { Name = "Bright", All = 100, Dark = false, Accent = "#0078D4" }, new Preset { Name = "Dark", All = 20, Dark = true, Accent = "#E81123" } });
        try { if (File.Exists(FilePath)) s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex)
        {
            Log.Error("settings: unreadable, starting over (kept as settings.bad.json)", ex);
            try { File.Copy(FilePath, Path.Combine(Dir, "settings.bad.json"), true); } catch { }
        }
        s.FillGaps();
        if (s.SettingsVersion < 2)
        {
            // Night used to start out blue, like day. Red now, unless the colors were changed or are in use.
            if (!(s.ThemeOn && s.ThemeAccent) && s.AccentDay == "#0078D4" && s.AccentNight == "#0078D4") s.AccentNight = "#E81123";
            s.SettingsVersion = 2;
        }
        if (s.NightGpu is { } gpu)
        {
            s.NightMonitor = s.LastValues.Keys.Where(k => !gpu.Contains(k)).ToList();
            s.Answered = s.LastPicture.Where(p => p.Value.Count > 0).Select(p => p.Key).ToList();
            s.NightGpu = null; s.StartAsked = true; s.Save();
        }
        if (s.ActivePreset != null && s.Presets.All(p => p.Name != s.ActivePreset)) { s.ActivePreset = null; s.PresetBack = null; }
        return s;
    }

    /// <summary>A damaged or hand-edited file can have null where a list belongs: those start empty.</summary>
    void FillGaps()
    {
        Presets ??= new(); LastValues ??= new(); ContrastBackup ??= new(); Gamma ??= new(); LastPicture ??= new(); NightMonitor ??= new();
        Answered ??= new(); AutoLate ??= new(); AutoDay ??= new(); AutoNight ??= new();
        Originals ??= new(); Monitors ??= new();
        foreach (var k in Monitors.Where(o => o.Value?.PresetReads == null).Select(o => o.Key).ToList()) Monitors.Remove(k);
        foreach (var k in Originals.Where(o => o.Value?.Values == null).Select(o => o.Key).ToList()) Originals.Remove(k);
        Presets.RemoveAll(p => p == null);
        foreach (var p in Presets) { p.Name ??= ""; p.Values ??= new(); p.Picture ??= new(); }
    }

    public void Save()
    {
        if (NoSave) return;
        try
        {
            Directory.CreateDirectory(Dir);
            lock (saveGate)
            {
                File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(FilePath + ".tmp", FilePath, true);
            }
        }
        catch (Exception ex) { Log.Error("settings", ex); }
    }

}

static class Log
{
    static readonly object gate = new();
    public static void Write(string msg)
    {
        try
        {
            lock (gate)
            {
                Directory.CreateDirectory(Settings.Dir);
                var f = Path.Combine(Settings.Dir, "log.txt");
                if (File.Exists(f) && new FileInfo(f).Length > 256 * 1024) File.Move(f, f + ".old", true);
                File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {msg}{Environment.NewLine}");
            }
        }
        catch { /* logging must never break the app */ }
    }

    static readonly Dictionary<string, (DateTime Written, int Skipped)> errors = new();

    /// <summary>An unexpected error, with where it happened. One that keeps coming back is written once an hour with
    /// a count, so it can't push everything else out of the log.</summary>
    public static void Error(string what, Exception ex)
    {
        var key = $"{what}|{ex.GetType()}|{ex.StackTrace?.Split('\n')[0]}";
        int skipped;
        lock (errors)
        {
            if (errors.TryGetValue(key, out var e) && DateTime.UtcNow - e.Written < TimeSpan.FromHours(1)) { errors[key] = (e.Written, e.Skipped + 1); return; }
            skipped = e.Skipped;
            if (errors.Count >= 200) errors.Clear();
            errors[key] = (DateTime.UtcNow, 0);
        }
        Write($"{what}: {(skipped > 0 ? $"({skipped} more like this since last written) " : "")}{ex}");
    }
}

/// <summary>Names that copies of the app find each other by. A test copy with its own BRIGHTNESS_DIR gets its own.</summary>
static class Instance
{
    static readonly string tag = Environment.GetEnvironmentVariable("BRIGHTNESS_DIR") is { Length: > 0 } d
        ? "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(d.ToLowerInvariant())))[..8] : "";
    public static string Name(string what) => $@"Local\Brightness.{what}{tag}";
}

/// <summary>Writes down when the app starts and closes and why, and how much memory it uses, so the log can tell a
/// crash from a normal exit.</summary>
static class RunRecord
{
    // There while the app runs. Still there at the next start = it crashed, was ended by force, or the power went.
    static string Marker => Path.Combine(Settings.Dir, "running.txt");

    public static void WatchForCrashes()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log.Write("crash: " + a.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("background task", a.Exception); a.SetObserved(); };
    }

    public static void Begin(string[] args)
    {
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            if (File.Exists(Marker)) Log.Write($"the last run didn't close normally (crashed, ended by force or power lost); it was {File.ReadAllText(Marker).Trim()}");
            File.WriteAllText(Marker, $"process {Environment.ProcessId}, started {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        }
        catch (Exception ex) { Log.Error("run record", ex); }
        string built = "";
        try { if (Environment.ProcessPath is { } exe) built = $", file from {File.GetLastWriteTime(exe):yyyy-MM-dd HH:mm}"; } catch { }
        Log.Write($"started: version {About.Version}{built}, process {Environment.ProcessId}, options [{string.Join(" ", args)}], {Environment.OSVersion.VersionString}, .NET {Environment.Version}");
    }

    public static void End(string why, TimeSpan up)
    {
        Log.Write($"closed: {why}, after {Span(up)}");
        try { File.Delete(Marker); } catch (Exception ex) { Log.Error("run record", ex); }
    }

    public static void Health(TimeSpan up)
    {
        try
        {
            using var p = System.Diagnostics.Process.GetCurrentProcess();
            Log.Write($"health: up {Span(up)}, memory {p.PrivateMemorySize64 >> 20} MB ({GC.GetTotalMemory(false) >> 20} MB of it .NET objects), {p.HandleCount} handles, {GetGuiResources(p.Handle, 0)} GDI, {GetGuiResources(p.Handle, 1)} USER, {p.Threads.Count} threads");
        }
        catch (Exception ex) { Log.Error("health", ex); }
    }

    static string Span(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{t.Minutes} min {t.Seconds} s";

    /// <summary>For testing: BRIGHTNESS_FAKE_CRASH=start fails while starting, =thread crashes on a background thread.</summary>
    public static void FakeCrash()
    {
        var how = Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_CRASH");
        if (how == "start") throw new InvalidOperationException("test: failing while starting");
        if (how == "thread") { var t = new Thread(() => throw new InvalidOperationException("test: crash on a background thread")); t.Start(); t.Join(); }
    }

    [System.Runtime.InteropServices.DllImport("user32")] static extern uint GetGuiResources(IntPtr process, uint kind);
}
