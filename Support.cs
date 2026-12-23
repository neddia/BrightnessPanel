using System.IO;
using System.Text.Json;

namespace Brightness;

sealed class Preset
{
    public string Name { get; set; } = "";
    public Dictionary<string, int> Values { get; set; } = new();
    /// <summary>Per monitor: VCP code (hex) to value. Older presets have none and only set brightness.</summary>
    public Dictionary<string, Dictionary<string, int>> Picture { get; set; } = new();
}

sealed class GammaBackup
{
    public ushort[] Base { get; set; } = Array.Empty<ushort>();
    public ushort[] Written { get; set; } = Array.Empty<ushort>();
}

sealed class Settings
{
    public List<Preset> Presets { get; set; } = new();
    public Dictionary<string, int> LastValues { get; set; } = new();
    public bool ImportedPowerToys { get; set; }
    public DimMethod Method { get; set; } = DimMethod.Auto;
    public Dictionary<string, int> ContrastBackup { get; set; } = new();
    public Dictionary<string, GammaBackup> Gamma { get; set; } = new();
    public bool PictureOpen { get; set; }
    public Dictionary<string, Dictionary<string, int>> LastPicture { get; set; } = new();
    public bool NightOn { get; set; }
    public bool NightImported { get; set; }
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
    public bool ThemeAccent { get; set; }
    public bool ThemeWallpaper { get; set; } = true;
    public bool ThemePointer { get; set; }
    public string AccentDay { get; set; } = "#0078D4";
    public string AccentNight { get; set; } = "#E81123";
    /// <summary>Paint a new day and night wallpaper every day instead of using WallDay/WallNight.</summary>
    public bool WallDaily { get; set; } = true;
    /// <summary>With WallDaily: photos and paintings from online instead of painting them here.</summary>
    public bool WallOnline { get; set; }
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
        try { if (File.Exists(FilePath)) s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception ex) { Log.Write("settings: " + ex.Message); }
        if (s.NightGpu is { } gpu)
        {
            s.NightMonitor = s.LastValues.Keys.Where(k => !gpu.Contains(k)).ToList();
            s.Answered = s.LastPicture.Where(p => p.Value.Count > 0).Select(p => p.Key).ToList();
            s.NightGpu = null; s.StartAsked = true; s.Save();
        }
        if (!s.ImportedPowerToys) { s.ImportPowerToys(); s.ImportedPowerToys = true; s.Save(); }
        return s;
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
        catch (Exception ex) { Log.Write("settings: " + ex.Message); }
    }

    /// <summary>One-time, read-only copy of brightness profiles made in PowerToys Power Display.</summary>
    void ImportPowerToys()
    {
        try
        {
            var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\PowerToys\PowerDisplay\profiles.json");
            if (!File.Exists(f)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(f));
            foreach (var p in doc.RootElement.GetProperty("profiles").EnumerateArray())
            {
                var preset = new Preset { Name = p.GetProperty("name").GetString() ?? "Preset" };
                foreach (var m in p.GetProperty("monitorSettings").EnumerateArray())
                {
                    var id = m.GetProperty("monitorId").GetString()?.Split('#');
                    if (id is { Length: >= 2 } && m.GetProperty("brightness").ValueKind == JsonValueKind.Number)
                        preset.Values[id[1]] = m.GetProperty("brightness").GetInt32();
                }
                if (preset.Values.Count > 0) Presets.Add(preset);
            }
        }
        catch (Exception ex) { Log.Write("import: " + ex.Message); }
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
}
