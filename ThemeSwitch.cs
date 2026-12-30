using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Brightness;

/// <summary>Light theme by day, dark at night: Windows light/dark mode, accent color, wallpaper and mouse pointer.
/// Each piece is set on its own (no .theme file), only when it isn't already right, and read back a few seconds
/// later; anything that didn't take is set again. On wake only the pieces that are wrong get fixed.</summary>
sealed class ThemeSwitch
{
    readonly App app;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(30) };
    readonly object gate = new();
    bool busy; (bool Dark, bool Force)? pending;
    bool? applied;
    DateTime holdUntil;
    readonly Dictionary<DateTime, (DateTime Light, DateTime Dark)?> times = new();

    /// <summary>Set by the "Light" and "Dark" buttons: true = dark. Lasts until the next scheduled switch.</summary>
    public bool? Hold { get; private set; }
    public DateTime HoldUntil => holdUntil;
    public string Result { get; private set; } = "";
    /// <summary>The last switch left something undone, so Result is worth showing.</summary>
    public bool Failed { get; private set; }
    public event Action? Changed;

    const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    const string AccentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
    const string DwmKey = @"Software\Microsoft\Windows\DWM";
    const string CursorKey = @"Control Panel\Cursors";
    static readonly string[] CursorNames = { "Arrow", "Help", "AppStarting", "Wait", "Crosshair", "IBeam", "NWPen", "No", "SizeNS", "SizeWE", "SizeNWSE", "SizeNESW", "SizeAll", "UpArrow", "Hand", "Pin", "Person" };
    public const string DefaultPointer = "Windows Default";
    static readonly string DefaultPointerFiles = string.Join(",", new[] { "aero_arrow.cur", "aero_helpsel.cur", "aero_working.ani", "aero_busy.ani", "", "", "aero_pen.cur", "aero_unavail.cur",
        "aero_ns.cur", "aero_ew.cur", "aero_nwse.cur", "aero_nesw.cur", "aero_move.cur", "aero_up.cur", "aero_link.cur", "aero_pin.cur", "aero_person.cur" }
        .Select(f => f == "" ? "" : @"%SystemRoot%\cursors\" + f));
    public static readonly string AdmConfig = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AutoDarkMode", "config.yaml");

    public ThemeSwitch(App app)
    {
        this.app = app;
        timer.Tick += (_, _) => Tick();
        timer.Start();
        ImportAdm();
    }

    Settings S => app.Settings;

    // ---- schedule ----

    /// <summary>When light and dark start on a given day (sunrise/sunset plus the offsets).</summary>
    public (DateTime Light, DateTime Dark)? Times(DateTime day)
    {
        if (S.Latitude is not double lat || S.Longitude is not double lon) return null;
        var d0 = day.Date;
        if (!times.TryGetValue(d0, out var t))
        {
            if (times.Count > 8) times.Clear();
            DateTime? rise = null, set = null;
            double prev = NightColor.SunElevation(d0.ToUniversalTime(), lat, lon);
            for (int m = 1; m <= 1440; m++)
            {
                double e = NightColor.SunElevation(d0.AddMinutes(m).ToUniversalTime(), lat, lon);
                if (rise == null && prev < -0.833 && e >= -0.833) rise = d0.AddMinutes(m);
                if (prev >= -0.833 && e < -0.833) set = d0.AddMinutes(m);
                prev = e;
            }
            t = rise is DateTime r && set is DateTime s ? (r, s) : null;
            times[d0] = t;
        }
        return t is { } v ? (v.Light.AddMinutes(S.LightOffsetMin), v.Dark.AddMinutes(S.DarkOffsetMin)) : null;
    }

    public bool? ScheduledDark(DateTime now) => Times(now) is { } t ? !(now >= t.Light && now < t.Dark) : null;

    public DateTime? NextSwitch(DateTime now)
    {
        if (Times(now) is not { } t) return null;
        if (now < t.Light) return t.Light;
        if (now < t.Dark) return t.Dark;
        return Times(now.AddDays(1))?.Light;
    }

    public bool? WantDark => Hold ?? ActivePreset?.Dark ?? ScheduledDark(DateTime.Now);

    // ---- presets ----

    /// <summary>The preset that's on, if it sets the theme. It works with the day/night theme off too.</summary>
    Preset? ActivePreset => S.ActivePreset == null ? null : S.Presets.FirstOrDefault(p => p.Name == S.ActivePreset && p.Dark != null);
    string? backAccent; bool? backTaskbar, backDark;   // to put back once, when a preset is switched off

    /// <summary>Notes the current mode and accent color, to put back later.</summary>
    public static void Remember(Preset back)
    {
        using var k = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        back.Dark = k?.GetValue("AppsUseLightTheme") is 0;
        back.DarkTaskbar = k?.GetValue("SystemUsesLightTheme") is 0;
        using var a = Registry.CurrentUser.OpenSubKey(AccentKey);
        back.Accent = a?.GetValue("AccentColorMenu") is int m ? $"#{Abgr((uint)m) & 0xFFFFFF:X6}" : null;
    }

    public void StartPreset() { Hold = null; backAccent = null; backTaskbar = null; backDark = null; Repair(); Changed?.Invoke(); }

    /// <summary>Back to the schedule, or to how Windows looked before if there isn't one.</summary>
    public void EndPreset(Preset back)
    {
        Hold = null;
        backAccent = S.ThemeOn && S.ThemeAccent ? null : back.Accent;
        if (S.ThemeOn && WantDark is bool d)
        {
            if (!S.ThemeMode && back.Dark is bool mode) { backDark = mode; backTaskbar = back.DarkTaskbar; }   // the schedule leaves the mode alone, so the preset's has to be undone here
            Run(d, false);
        }
        else if (back.Dark is bool was) { backTaskbar = back.DarkTaskbar; Run(was, false); applied = null; }
        Changed?.Invoke();
    }

    void Tick()
    {
        if (Hold != null && DateTime.Now >= holdUntil) { Hold = null; Changed?.Invoke(); }
        if (S.ThemeOn && WantDark is bool d && d != applied) Run(d, false);
        else if (S.ThemeOn && S.ThemeWallpaper && S.WallDaily && S.WallOnline && WallpaperMaker.RetryDue && !busy) Repair();   // a download failed earlier (no network yet after wake)
    }

    /// <summary>After wake, unlock or start: fix whatever isn't right.</summary>
    public void Repair() { if ((S.ThemeOn || ActivePreset != null) && WantDark is bool d) Run(d, false); }

    /// <summary>Sets every piece again, even ones that read back as right ("Reapply").</summary>
    public void Force() { if (WantDark is bool d) Run(d, true); }

    /// <summary>null = back to the schedule.</summary>
    public void SetHold(bool? dark)
    {
        Hold = dark;
        holdUntil = NextSwitch(DateTime.Now) ?? DateTime.Now.AddHours(12);
        if (S.ThemeOn && WantDark is bool d) Run(d, false);
        Changed?.Invoke();
    }

    public void Off() { applied = null; Changed?.Invoke(); }

    // ---- applying ----

    sealed record Part(string Name, Func<bool> Ok, Action Set);

    List<Part> Parts(bool dark)
    {
        // Wallpaper first: setting it makes Windows re-save the theme, which can put an old window-frame color back.
        var parts = new List<Part>();
        if (!S.ThemeOn) { }   // only a preset's mode and accent color
        else if (S.ThemeWallpaper && S.WallDaily)
        {
            // Today's pair, one picture per monitor (made the first time it's needed).
            var date = WallpaperMaker.PictureDate(dark, DateTime.Now); WallpaperMaker.South = S.Latitude < 0;
            int rr = Reroll(date);
            Dictionary<string, string>? map = null;
            Exception? cant = null;   // making them failed: say so again rather than paint for minutes at every check
            Dictionary<string, string> Map()
            {
                if (map != null) return map;
                if (cant != null) throw new InvalidOperationException("the pictures couldn't be made", cant);
                var mons = WallpaperMaker.Monitors();
                try { return map = WallpaperMaker.Ensure(date, dark, rr, mons, S.WallOnline); }
                catch (Exception ex) { cant = ex; throw; }
            }
            parts.Add(new("wallpaper", () => IsWallpapers(Map()), () => SetWallpapers(Map())));
        }
        else
        {
            var wall = dark ? S.WallNight : S.WallDay;
            if (S.ThemeWallpaper && !string.IsNullOrWhiteSpace(wall) && File.Exists(wall))
                parts.Add(new("wallpaper", () => IsWallpaper(wall), () => SetWallpaper(wall)));
        }
        bool? mode = ActivePreset != null ? dark : backDark ?? (!S.ThemeOn || S.ThemeMode ? dark : null);
        if (mode is bool m)
        {
            bool taskbar = backTaskbar ?? m;
            parts.Add(new("light/dark mode", () => IsMode(m, taskbar), () => SetMode(m, taskbar)));
        }
        var accent = ActivePreset?.Accent ?? backAccent ?? (S.ThemeOn && S.ThemeAccent ? dark ? S.AccentNight : S.AccentDay : null);
        if (ParseHex(accent) is uint rgb)
            parts.Add(new("accent color", () => IsAccent(rgb), () => SetAccent(rgb)));
        var pointer = dark ? S.PointerNight : S.PointerDay;
        if (S.ThemeOn && S.ThemePointer && PointerFiles(pointer) is string files)
            parts.Add(new("mouse pointer", () => IsPointer(pointer, files), () => SetPointer(pointer, files)));
        return parts;
    }

    void Run(bool dark, bool force)
    {
        if (S.NoSave) return;   // screenshot runs never touch the theme
        applied = dark;
        lock (gate)
        {
            if (busy) { pending = (dark, force || (pending?.Force ?? false)); Monitor.PulseAll(gate); return; }   // cuts the checks of the one before short
            busy = true;
        }
        var th = new Thread(() => WorkAll(dark, force)) { IsBackground = true, Name = "theme" };
        th.SetApartmentState(ApartmentState.STA);   // the wallpaper interface is a COM object
        th.Start();
    }

    /// <summary>Waits, but not once a newer switch is asked for. True if one is.</summary>
    bool Superseded(int ms = 0)
    {
        lock (gate)
        {
            if (pending == null && ms > 0) Monitor.Wait(gate, ms);
            return pending != null;
        }
    }

    void WorkAll(bool dark, bool force)
    {
        bool recheck = false;   // the one before was cut short: keep an eye on what it set
        while (true)
        {
            Work(dark, force, recheck);
            bool more;
            lock (gate)
            {
                more = pending != null;
                if (pending is var (d, f)) { dark = d; force = f; pending = null; }
                else { busy = false; backAccent = null; backTaskbar = null; backDark = null; }
            }
            app.Dispatcher.BeginInvoke(() => Changed?.Invoke());
            if (!more) return;
            recheck = true;
        }
    }

    void Work(bool dark, bool force, bool recheck)
    {
        try
        {
            var parts = Parts(dark);
            var set = new List<string>();
            var failed = new List<string>();
            // Set what's wrong, then read back: soon, for a piece that didn't take at all, and again over the next
            // seconds, since Windows sometimes undoes one a little later. Three clean checks in a row finish it.
            // A newer switch doesn't wait for any of this.
            int clean = 0;
            for (int attempt = 0; attempt < 6 && clean < 3; attempt++)
            {
                var wrong = parts.Where(p => (force && attempt == 0) || !Safe(p.Ok)).ToList();
                if (wrong.Count == 0)
                {
                    if (set.Count == 0 && !recheck) break;
                    if (++clean < 3 && Superseded(clean == 1 ? 3000 : 5000)) return;
                    continue;
                }
                clean = 0;
                if (attempt == 5) { failed = wrong.Select(p => p.Name).ToList(); break; }
                foreach (var p in wrong)
                {
                    if ((!force || attempt > 0) && Superseded()) return;   // "Reapply" gets its full first pass
                    try { p.Set(); } catch (Exception ex) { Log.Error($"theme: {p.Name}", ex); }
                    if (attempt == 0) set.Add(p.Name);
                    else Log.Write($"theme: {p.Name} didn't stick, setting it again");
                }
                if (Superseded(attempt == 0 ? 700 : 3000)) return;   // give Explorer and DWM time, then read back
            }
            if (failed.Count == 0 && parts.Any(p => !Safe(p.Ok))) failed = parts.Where(p => !Safe(p.Ok)).Select(p => p.Name).ToList();
            string mode = dark ? "Dark" : "Light";
            if (failed.Count > 0) Log.Write($"theme: {mode}: couldn't set {string.Join(", ", failed)}");
            else if (set.Count > 0) Log.Write($"theme: {mode}: set {string.Join(", ", set)}");
            Failed = failed.Count > 0;
            Result = failed.Count > 0 ? $"Couldn't set {string.Join(", ", failed)}. Try Reapply below."
                   : set.Count > 0 ? $"{mode} at {DateTime.Now:t}: set {string.Join(", ", set)}."
                   : $"{mode}: everything already matches.";
        }
        catch (Exception ex) { Log.Error("theme", ex); Failed = true; Result = "Error: " + ex.Message; }
    }

    static bool Safe(Func<bool> f) { try { return f(); } catch { return false; } }

    // Light/dark mode: the two Personalize values, then the same notice Settings sends.
    static bool IsMode(bool dark, bool taskbar)
    {
        using var k = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return k?.GetValue("AppsUseLightTheme") is int a && a == (dark ? 0 : 1) && k.GetValue("SystemUsesLightTheme") is int s && s == (taskbar ? 0 : 1);
    }

    static void SetMode(bool dark, bool taskbar)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(PersonalizeKey))
        {
            k.SetValue("SystemUsesLightTheme", taskbar ? 0 : 1, RegistryValueKind.DWord);
            k.SetValue("AppsUseLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
        }
        Broadcast("ImmersiveColorSet");
    }

    // Accent: through the function the Settings app uses, so Windows works out the shades, Start color
    // and window-frame color itself (writing the registry alone leaves the frame color behind).
    static bool IsAccent(uint rgb)
    {
        uint abgr = Abgr(rgb);
        using var a = Registry.CurrentUser.OpenSubKey(AccentKey);
        using var d = Registry.CurrentUser.OpenSubKey(DwmKey);
        return a?.GetValue("AccentColorMenu") is int m && (uint)m == abgr
            && d?.GetValue("ColorizationColor") is int c && ((uint)c & 0xFFFFFF) == rgb;
    }

    static void SetAccent(uint rgb)
    {
        // Windows skips the call (and still reports success) when it thinks this color is already set, even if
        // the window-frame half was put back to the old one. So move a shade away first, then set the real one.
        using (var a = Registry.CurrentUser.OpenSubKey(AccentKey))
            if (a?.GetValue("AccentColorMenu") is int m && (uint)m == Abgr(rgb)) { Send(rgb ^ 0x101010); Thread.Sleep(100); }
        Send(rgb);

        static void Send(uint c)
        {
            var p = new ColorPref { Start = Abgr(c), Accent = Abgr(c) };
            int hr = SetUserColorPreference(ref p, true);
            if (hr != 0) throw new COMException("SetUserColorPreference", hr);
        }
    }

    static uint Abgr(uint rgb) => 0xFF000000 | ((rgb & 0xFF) << 16) | (rgb & 0xFF00) | ((rgb >> 16) & 0xFF);

    public static uint? ParseHex(string? hex)
    {
        var h = (hex ?? "").Trim().TrimStart('#');
        if (h.Length == 8) h = h[2..];
        return h.Length == 6 && uint.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out var v) ? v : null;
    }

    // Wallpaper: on every monitor, set through Windows' own wallpaper interface.
    static bool IsWallpaper(string path)
    {
        var dw = (WallpaperMaker.IDesktopWallpaper)new WallpaperMaker.DesktopWallpaperClass();
        try
        {
            if (dw.GetPosition() != 4) return false;
            uint n = dw.GetMonitorDevicePathCount();
            for (uint i = 0; i < n; i++)
            {
                var id = dw.GetMonitorDevicePathAt(i);
                if (!string.Equals(dw.GetWallpaper(id), path, StringComparison.OrdinalIgnoreCase)) return false;
            }
            return true;
        }
        finally { Marshal.ReleaseComObject(dw); }
    }

    static void SetWallpaper(string path)
    {
        var dw = (WallpaperMaker.IDesktopWallpaper)new WallpaperMaker.DesktopWallpaperClass();
        try { dw.SetPosition(4); dw.SetWallpaper(null, path); }   // 4 = Fill
        finally { Marshal.ReleaseComObject(dw); }
    }

    public int Reroll(DateTime date) => S.WallRerollDate == date.ToString("yyyy-MM-dd") ? S.WallReroll : 0;

    /// <summary>"New pair": gets a different day and night picture for today and puts the right one up.</summary>
    public void NewPair()
    {
        var date = WallpaperMaker.PictureDate(WantDark == true, DateTime.Now);
        S.WallReroll = Reroll(date) + 1; S.WallRerollDate = date.ToString("yyyy-MM-dd"); S.Save();
        Repair();
    }

    /// <summary>Dates of the day and night pictures to show next: today's day, and tonight's night
    /// (or the current one, while it's still night after midnight).</summary>
    public (DateTime Day, DateTime Night) PreviewDates()
    {
        var now = DateTime.Now;
        return (now.Date, now.Hour < 12 && WantDark == true ? now.Date.AddDays(-1) : now.Date);
    }

    DateTime paintFailed;
    /// <summary>The pictures couldn't be saved a moment ago (disk full, or Windows guards the Pictures folder). Without
    /// this the panel would paint them again and again, since it asks for any that are missing each time it's drawn.</summary>
    public bool PaintFailed => DateTime.Now - paintFailed < TimeSpan.FromMinutes(10);
    /// <summary>The user asked for pictures: try again now.</summary>
    public void ForgetPaintFailure() => paintFailed = default;

    /// <summary>Gets today's day or night pictures in the background (for the panel's previews). Done is always called
    /// afterwards, unless this returns false.</summary>
    public bool MakePair(bool dark, Action done)
    {
        if (!S.ThemeWallpaper || !S.WallDaily || S.NoSave && Environment.GetEnvironmentVariable("BRIGHTNESS_PICTURES") == null) return false;
        WallpaperMaker.South = S.Latitude < 0;
        var (dd, nd) = PreviewDates(); var date = dark ? nd : dd; int rr = Reroll(date); bool online = S.WallOnline;
        var th = new Thread(() =>
        {
            bool ok = false;
            try
            {
                var mons = WallpaperMaker.Monitors();
                if (mons.Count > 0) { WallpaperMaker.Ensure(date, dark, rr, mons, online); ok = true; }
            }
            catch (Exception ex) { Log.Error("wallpaper", ex); }
            app.Dispatcher.BeginInvoke(() => { paintFailed = ok ? default : DateTime.Now; Changed?.Invoke(); done(); });
        }) { IsBackground = true, Name = "wallpaper" };
        th.SetApartmentState(ApartmentState.STA);   // its own thread: Windows refuses the wallpaper interface to the panel's at times
        th.Start();
        return true;
    }

    // When each painted picture was last put up. A picture repainted under the same name after that
    // isn't really up yet: Windows keeps showing its cached copy of the old one.
    static readonly Dictionary<string, DateTime> setAt = new(StringComparer.OrdinalIgnoreCase);

    static bool IsWallpapers(Dictionary<string, string> map)
    {
        var dw = (WallpaperMaker.IDesktopWallpaper)new WallpaperMaker.DesktopWallpaperClass();
        try
        {
            return dw.GetPosition() == 4 && map.All(m => string.Equals(dw.GetWallpaper(m.Key), m.Value, StringComparison.OrdinalIgnoreCase)
                && setAt.TryGetValue(m.Value, out var t) && t >= File.GetLastWriteTime(m.Value));
        }
        finally { Marshal.ReleaseComObject(dw); }
    }

    static void SetWallpapers(Dictionary<string, string> map)
    {
        var dw = (WallpaperMaker.IDesktopWallpaper)new WallpaperMaker.DesktopWallpaperClass();
        try { dw.SetPosition(4); foreach (var (id, f) in map) { dw.SetWallpaper(id, f); setAt[f] = DateTime.Now; } }
        finally { Marshal.ReleaseComObject(dw); }
    }

    // Mouse pointer: a pointer scheme's files into Control Panel\Cursors, then reload.
    public static List<string> PointerSchemes()
    {
        var list = new List<string> { DefaultPointer };
        foreach (var (root, path) in new[] { (Registry.CurrentUser, CursorKey + @"\Schemes"), (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Schemes") })
        {
            using var k = root.OpenSubKey(path);
            if (k != null) list.AddRange(k.GetValueNames().Where(n => n != "" && !list.Contains(n)));
        }
        return list;
    }

    static string? PointerFiles(string name)
    {
        if (name == DefaultPointer) return DefaultPointerFiles;
        foreach (var (root, path) in new[] { (Registry.CurrentUser, CursorKey + @"\Schemes"), (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Control Panel\Cursors\Schemes") })
        {
            using var k = root.OpenSubKey(path);
            if (k?.GetValue(name) is string v) return v;
        }
        return null;
    }

    static bool IsPointer(string name, string files)
    {
        using var k = Registry.CurrentUser.OpenSubKey(CursorKey);
        var arrow = files.Split(',')[0];
        return k?.GetValue("") as string == name
            && string.Equals(Environment.ExpandEnvironmentVariables(k.GetValue("Arrow") as string ?? ""), Environment.ExpandEnvironmentVariables(arrow), StringComparison.OrdinalIgnoreCase);
    }

    static void SetPointer(string name, string files)
    {
        var f = files.Split(',');
        using (var k = Registry.CurrentUser.CreateSubKey(CursorKey))
        {
            k.SetValue("", name);
            k.SetValue("Scheme Source", 2, RegistryValueKind.DWord);   // a Windows scheme
            for (int i = 0; i < CursorNames.Length; i++) k.SetValue(CursorNames[i], i < f.Length ? f[i] : "", RegistryValueKind.ExpandString);
        }
        if (!SystemParametersInfo(0x57, 0, IntPtr.Zero, 0x2)) throw new InvalidOperationException("pointer reload failed");   // SPI_SETCURSORS, tell other apps
    }

    static void Broadcast(string what) => SendMessageTimeout((IntPtr)0xFFFF, 0x1A, IntPtr.Zero, what, 0x2, 3000, out _);

    // ---- Auto Dark Mode ----

    /// <summary>One-time copy of colors, pointer and offsets from Auto Dark Mode.</summary>
    void ImportAdm()
    {
        if (S.ThemeImported) return;
        S.ThemeImported = true;
        try
        {
            if (File.Exists(AdmConfig))
            {
                var y = File.ReadAllText(AdmConfig);
                string? Get(string pattern) => Regex.Match(y, pattern, RegexOptions.Multiline) is { Success: true } m ? m.Groups[1].Value.Trim().Trim('\'', '"') : null;
                if (ParseHex(Get(@"^\s*LightHex:\s*(.+)$")) is uint l) S.AccentDay = $"#{l:X6}";
                if (ParseHex(Get(@"^\s*DarkHex:\s*(.+)$")) is uint d) S.AccentNight = $"#{d:X6}";
                if (Get(@"^\s*CursorsDark:\s*(.+)$") is string cd) S.PointerNight = cd;
                if (Get(@"^\s*CursorsLight:\s*(.+)$") is string cl) S.PointerDay = cl;
                if (int.TryParse(Get(@"^\s*SunsetOffsetMin:\s*(-?\d+)"), out var so)) S.DarkOffsetMin = so;
                if (int.TryParse(Get(@"^\s*SunriseOffsetMin:\s*(-?\d+)"), out var ro)) S.LightOffsetMin = ro;
                Log.Write($"theme: imported from Auto Dark Mode: accent {S.AccentDay}/{S.AccentNight}, pointer {S.PointerDay}/{S.PointerNight}, offsets +{S.LightOffsetMin}/+{S.DarkOffsetMin} min");
            }
        }
        catch (Exception ex) { Log.Error("theme: Auto Dark Mode import", ex); }
        S.Save();
    }

    /// <summary>True when Auto Dark Mode is running with its own automatic switching on.</summary>
    public static bool AdmSwitching()
    {
        try
        {
            return System.Diagnostics.Process.GetProcessesByName("AutoDarkModeSvc").Length > 0 && File.Exists(AdmConfig)
                && Regex.IsMatch(File.ReadAllText(AdmConfig), @"^AutoThemeSwitchingEnabled:\s*true", RegexOptions.Multiline);
        }
        catch { return false; }
    }

    /// <summary>Turns off Auto Dark Mode's automatic switching (it watches its config file). Everything else stays.</summary>
    public static void StopAdmSwitching()
    {
        var y = File.ReadAllText(AdmConfig);
        File.WriteAllText(AdmConfig, Regex.Replace(y, @"^AutoThemeSwitchingEnabled:\s*true", "AutoThemeSwitchingEnabled: false", RegexOptions.Multiline));
        Log.Write("theme: turned off Auto Dark Mode's automatic switching");
    }

    // ---- interop ----

    [StructLayout(LayoutKind.Sequential)] struct ColorPref { public uint Start, Accent; }
    [DllImport("uxtheme.dll", EntryPoint = "#122")] static extern int SetUserColorPreference(ref ColorPref p, bool commit);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32", SetLastError = true)] static extern bool SystemParametersInfo(uint action, uint param, IntPtr p, uint flags);

}
