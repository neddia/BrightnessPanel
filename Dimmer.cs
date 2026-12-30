using System.Runtime.InteropServices;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace Brightness;

enum DimMethod { Auto, Contrast, Gamma, Overlay }

/// <summary>Dimming below 0% backlight. Lives on the UI thread.
/// Auto = monitor contrast first, overlay for the rest. It never touches the gamma ramp,
/// because f.lux owns that. Monitor RGB gains are deliberately unused: writing them
/// switches the MSI to another color preset.</summary>
sealed class Dimmer
{
    sealed class Screen
    {
        public MonitorWorker Worker = null!;
        public Overlay? Overlay;
        public ushort[]? GammaBase, GammaWritten;
        public readonly List<ushort[]> Recent = new();   // the last few tables written, in case a read-back lags behind
        public double GammaFactor = 1;
        public double[] Night = { 1, 1, 1 };   // night color through the graphics card (signal multipliers)
        public ushort[]? Refused;                          // the table Windows wouldn't take as asked (a milder one is up)
        public bool Active => GammaFactor < 1 || Night.Any(x => x < 1);
    }

    readonly App app;
    readonly Dictionary<string, Screen> screens = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(1) };

    /// <summary>True when Windows refused the last graphics-card color change (usually its range limit).</summary>
    public bool GammaRefused { get; private set; }
    public event Action? GammaRefusedChanged;
    void Refused(bool r) { if (r == GammaRefused) return; GammaRefused = r; GammaRefusedChanged?.Invoke(); }

    public Dimmer(App app)
    {
        if (Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_GAMMA_REFUSE") == "1") GammaRefused = true;   // for testing
        this.app = app;
        timer.Tick += (_, _) => Tick();
    }

    DimMethod Method => app.Settings.Method;

    /// <summary>Brings the screen in line with the worker's value; below 0 means extra dimming.</summary>
    /// <param name="recheck">Also check the graphics card's table right now. That waits while a monitor is being
    /// talked to (about 0.1 s), so sliders and opening the panel leave it to the timer.</param>
    public void Apply(MonitorWorker w, bool recheck = false)
    {
        if (!screens.TryGetValue(w.Key, out var s)) screens[w.Key] = s = new Screen { Worker = w };
        double d = w.State == MonState.Missing ? 0 : Math.Clamp(-w.Value, 0, 100) / 100.0;
        if (w.Value == MonitorWorker.Unknown) d = 0;   // never read yet

        double contrast = 1, gamma = 1, alpha = 0;
        if (w.Software && w.State != MonState.Missing && w.Value != MonitorWorker.Unknown)
        {
            // The whole range is done on the picture: 0% leaves a quarter of the light, below that goes on down.
            double dark = w.Value >= 0 ? .75 * (1 - w.Value / 100.0) : .75 + .2 * d;
            if (Method == DimMethod.Gamma) gamma = 1 - dark; else alpha = dark;
        }
        else if (w.NoContrast && Method is DimMethod.Auto or DimMethod.Contrast) alpha = .9 * d;
        else switch (Method)
        {
            case DimMethod.Contrast: contrast = 1 - .9 * d; break;
            case DimMethod.Gamma: gamma = 1 - .9 * d; break;
            case DimMethod.Overlay: alpha = .9 * d; break;
            default:
                const double turn = -ControlInfo.AutoOverlayFrom / 100.0;   // marked on the slider
                contrast = 1 - .8 * Math.Min(1, d / turn);
                alpha = d > turn ? .85 * (d - turn) / (1 - turn) : 0;
                break;
        }
        w.SetContrast(contrast);
        SetOverlay(s, alpha);
        if (recheck || gamma != s.GammaFactor || s.Active != (s.GammaWritten != null)) SetGamma(s, gamma);
        timer.IsEnabled = screens.Values.Any(x => x.Overlay != null || x.GammaBase != null);
    }

    void SetOverlay(Screen s, double alpha)
    {
        var f = alpha > 0 ? Ddc.Enumerate().FirstOrDefault(x => x.Key == s.Worker.Key) : null;
        if (f == null) { s.Overlay?.Dispose(); s.Overlay = null; return; }
        s.Overlay ??= new Overlay();
        s.Overlay.Cover(f.Bounds, alpha);
    }

    /// <summary>Night color for a monitor set to use the graphics card; 1/1/1 removes it.</summary>
    public void SetNight(MonitorWorker w, double r, double g, double b)
    {
        if (!screens.TryGetValue(w.Key, out var s)) screens[w.Key] = s = new Screen { Worker = w };
        if (s.Night[0] == r && s.Night[1] == g && s.Night[2] == b && (s.GammaBase != null || !s.Active)) return;
        s.Night = new[] { r, g, b };
        SetGamma(s, s.GammaFactor);
        timer.IsEnabled = screens.Values.Any(x => x.Overlay != null || x.GammaBase != null);
    }

    void SetGamma(Screen s, double factor)
    {
        bool active = factor < 1 || s.Night.Any(x => x < 1);
        if (!active && s.GammaBase == null) { s.GammaFactor = factor; return; }
        var f = Ddc.Enumerate().FirstOrDefault(x => x.Key == s.Worker.Key);
        if (f == null) return;
        var now = Gamma.Get(f.Device);
        if (now == null) return;
        // A table we didn't write (Windows reset it, or a color calibration loaded) becomes the base to scale,
        // but only if it's close to neutral: a tinted one is left over from night color, and building on it
        // would stack the tint (that's how the screens got stuck very red).
        bool ours = s.GammaWritten != null && now.SequenceEqual(s.GammaWritten) || s.Recent.Any(r => r.SequenceEqual(now));
        if (!ours || s.GammaBase == null)
        {
            var b = Gamma.Neutral(now) ? now : Gamma.Identity();
            if (s.GammaBase == null || !b.SequenceEqual(s.GammaBase))
                Log.Write($"{s.Worker.Key}: gamma base {(ReferenceEquals(b, now) ? "taken from the screen" : "reset to normal (the screen's table was tinted)")}");
            s.GammaBase = b;
        }
        s.GammaFactor = factor;
        if (!active)
        {
            if (Gamma.Set(f.Device, s.GammaBase!))
            {
                Refused(false);
                s.GammaBase = s.GammaWritten = null;
                app.Settings.Gamma.Remove(s.Worker.Key); app.Settings.Save();
            }
            return;
        }
        var night = s.Night;
        var ramp = s.GammaBase!.Select((v, i) => (ushort)(v * factor * night[i / 256])).ToArray();
        if (s.GammaWritten != null && now.SequenceEqual(ramp)) return;
        if (s.Refused != null && s.GammaWritten != null && s.Refused.SequenceEqual(ramp) && now.SequenceEqual(s.GammaWritten)) return;   // already as far as Windows allows
        if (Gamma.Set(f.Device, ramp)) { s.Refused = null; Refused(false); }
        else
        {
            if (!GammaRefused) Log.Write($"{s.Worker.Key}: gamma write refused (range limit {(Gamma.FullRange ? "already lifted" : "in place")})");
            Refused(true);
            // Already at the limit from an earlier try: stay there (searching again on every small step would flicker).
            if (s.Refused != null && s.GammaWritten != null && now.SequenceEqual(s.GammaWritten)) { s.Refused = ramp; return; }
            // Go as far towards it as Windows allows, so night color is milder instead of missing.
            var full = ramp; double lo = 0, hi = 1; ushort[]? best = null;
            for (int i = 0; i < 6; i++)
            {
                double t = (lo + hi) / 2;
                var part = s.GammaBase!.Select((v, j) => (ushort)(v + (full[j] - v) * t)).ToArray();
                if (Gamma.Set(f.Device, part)) { best = part; lo = t; } else hi = t;
            }
            if (best == null) return;
            s.Refused = full; ramp = best;
        }
        s.GammaWritten = Gamma.Get(f.Device) ?? ramp;
        s.Recent.Add(ramp); s.Recent.Add(s.GammaWritten);
        if (s.Recent.Count > 16) s.Recent.RemoveRange(0, s.Recent.Count - 16);
        // Saved so a crash can be undone at next launch.
        app.Settings.Gamma[s.Worker.Key] = new GammaBackup { Base = s.GammaBase!, Written = s.GammaWritten };
        app.QueueSave();
    }

    /// <summary>Puts back what a crash or forced kill left behind.</summary>
    public void RecoverGamma()
    {
        foreach (var (key, b) in app.Settings.Gamma.ToList())
        {
            var f = Ddc.Enumerate().FirstOrDefault(x => x.Key == key);
            if (f == null) continue;
            if (Gamma.Get(f.Device) is { } now && (now.SequenceEqual(b.Written) || !Gamma.Neutral(now)))
            {
                Gamma.Set(f.Device, Gamma.Neutral(b.Base) ? b.Base : Gamma.Identity());
                Log.Write($"{key}: recovered gamma");
            }
            app.Settings.Gamma.Remove(key); app.Settings.Save();
        }
    }

    void Tick()
    {
        foreach (var s in screens.Values)
            s.Overlay?.StayOnTop();
        CheckGamma();
    }

    bool checking;
    /// <summary>Follows f.lux, or puts back what Windows reset. The reading is done on another thread, since it waits
    /// while a monitor is being talked to and would make the panel stutter.</summary>
    void CheckGamma()
    {
        var active = screens.Values.Where(s => s.GammaBase != null && s.Active).ToList();
        if (checking || active.Count == 0) return;
        checking = true;
        var keys = active.Select(s => s.Worker.Key).ToList();
        Task.Run(() =>
        {
            var tables = new Dictionary<string, ushort[]>();
            try { foreach (var f in Ddc.Enumerate()) if (keys.Contains(f.Key) && Gamma.Get(f.Device) is { } t) tables[f.Key] = t; }
            catch (Exception ex) { Log.Error("gamma check", ex); }
            app.Dispatcher.BeginInvoke(() =>
            {
                checking = false;
                if (!timer.IsEnabled) return;   // quitting: the colors are being put back
                foreach (var s in active)
                    if (s.GammaBase != null && s.Active && tables.TryGetValue(s.Worker.Key, out var now) && (s.GammaWritten == null || !now.SequenceEqual(s.GammaWritten)))
                        SetGamma(s, s.GammaFactor);
            });
        });
    }

    /// <summary>Displays changed: re-place overlays and re-apply everything that is dimmed.</summary>
    public void ReapplyAll(bool recheck = false) { foreach (var w in app.Workers.Values) Apply(w, recheck); }

    /// <summary>Undoes all extra dimming, then calls back (within about 4 s even if a monitor is silent).</summary>
    public void BeginRelease(Action done)
    {
        timer.Stop();
        foreach (var s in screens.Values)
        {
            SetOverlay(s, 0);
            s.Night = new double[] { 1, 1, 1 };
            SetGamma(s, 1);
            s.Worker.SetContrast(1);
        }
        var ws = screens.Values.Select(s => s.Worker).ToList();
        var all = app.Workers.Values.ToList();
        var d = app.Dispatcher;
        new Thread(() =>
        {
            foreach (var w in ws) if (!w.WaitContrastRestored(4000 / ws.Count)) Log.Write($"{w.Key}: contrast not confirmed at exit; will retry at next launch");
            foreach (var w in all) if (!w.WaitPictureIdle(2000)) Log.Write($"{w.Key}: colors not confirmed at exit; restored at next launch");
            d.BeginInvoke(done);
        }) { IsBackground = true }.Start();
    }
}

/// <summary>Click-through black layer. Hidden from screenshots and recordings.</summary>
sealed class Overlay : WF.Form
{
    System.Drawing.Rectangle bounds;

    public Overlay()
    {
        FormBorderStyle = WF.FormBorderStyle.None;
        ShowInTaskbar = false;
        AutoScaleMode = WF.AutoScaleMode.None;
        StartPosition = WF.FormStartPosition.Manual;
        BackColor = System.Drawing.Color.Black;
        Text = "Brightness overlay";
    }

    protected override bool ShowWithoutActivation => true;
    protected override WF.CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80000 | 0x20 | 0x8 | 0x80 | 0x8000000; // layered, click-through, topmost, tool window, no activate
            return p;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        SetWindowDisplayAffinity(Handle, 0x11);        // exclude from capture
        SetProp(Handle, "NonRudeHWND", new IntPtr(1)); // not a full-screen app: keep the taskbar and notifications normal
    }

    public void Cover(System.Drawing.Rectangle r, double alpha)
    {
        bounds = r;
        Opacity = Math.Clamp(alpha, 0, .95);
        if (!Visible) Show();
        StayOnTop();
    }

    public void StayOnTop()
    {
        if (IsHandleCreated) SetWindowPos(Handle, new IntPtr(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x10 | 0x200);
    }

    [DllImport("user32")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "SetPropW")] static extern bool SetProp(IntPtr h, string n, IntPtr v);
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
}

static class Gamma
{
    /// <summary>The normal table: no change to any color.</summary>
    public static ushort[] Identity() => Enumerable.Range(0, 768).Select(i => (ushort)(i % 256 * 257)).ToArray();

    /// <summary>True if red, green and blue are close to each other (normal, or a color calibration);
    /// false for a tint such as night color.</summary>
    public static bool Neutral(ushort[] r)
    {
        foreach (int i in new[] { 128, 192, 255 })
        {
            double R = r[i], G = r[256 + i], B = r[512 + i], hi = Math.Max(R, Math.Max(G, B)), lo = Math.Min(R, Math.Min(G, B));
            if (hi <= 0 || lo / hi < .85) return false;
        }
        return true;
    }

    public static ushort[]? Get(string device)
    {
        var dc = CreateDC(device, device, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return null;
        try { var r = new ushort[768]; return GetDeviceGammaRamp(dc, r) ? r : null; }
        finally { DeleteDC(dc); }
    }

    /// <summary>Windows only accepts color tables close to normal unless this is 256 (f.lux sets it too).</summary>
    public static bool FullRange => Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_LIMITED") != "1" && Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ICM", "GdiIcmGammaRange", 0) is int v && v >= 256;

    /// <summary>Lifts the limit (asks for admin approval). False if cancelled or it failed.</summary>
    public static bool AllowFullRange()
    {
        try
        {
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("reg.exe",
                @"add ""HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ICM"" /v GdiIcmGammaRange /t REG_DWORD /d 256 /f")
            { Verb = "runas", UseShellExecute = true, WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden });
            p?.WaitForExit(15000);
            Log.Write($"gamma: full range {(FullRange ? "allowed" : "not set")}");
            return FullRange;
        }
        catch (Exception ex) { Log.Write("gamma: full range: " + ex.Message); return false; }   // cancelled at the admin prompt
    }

    static readonly bool fakeRefuse = Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_GAMMA_REFUSE") == "1";   // for testing

    static readonly bool fakeLimited = Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_LIMITED") == "1";

    public static bool Set(string device, ushort[] ramp)
    {
        if (fakeRefuse) return false;
        if (fakeLimited && ramp.Select((v, i) => Math.Abs(v - i % 256 * 257)).Max() > 0x4000) return false;   // about what Windows does by default
        var dc = CreateDC(device, device, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return false;
        try { return SetDeviceGammaRamp(dc, ramp); }
        finally { DeleteDC(dc); }
    }

    [DllImport("gdi32", CharSet = CharSet.Unicode, EntryPoint = "CreateDCW")] static extern IntPtr CreateDC(string d, string n, string? o, IntPtr p);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr d);
    [DllImport("gdi32")] static extern bool GetDeviceGammaRamp(IntPtr dc, [Out] ushort[] r);
    [DllImport("gdi32")] static extern bool SetDeviceGammaRamp(IntPtr dc, ushort[] r);
}
