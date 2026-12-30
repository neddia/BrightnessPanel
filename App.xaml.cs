using System.IO;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

namespace Brightness;

public partial class App : Application
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    Mutex? mutex;
    WF.NotifyIcon? tray;
    internal Settings Settings = null!;
    internal readonly Dictionary<string, MonitorWorker> Workers = new();
    Flyout flyout = null!;
    internal Dimmer Dimmer = null!;
    internal NightColor Night = null!;
    internal AutoBrightness Auto = null!;
    internal ThemeSwitch Theme = null!;
    internal Updater Updater = null!;
    DispatcherTimer? rescanTimer, saveTimer;

    bool live;                       // this copy runs the monitors (not a test run, nor one that only passes a message on)
    string? startError;              // why it couldn't start
    string closing = "reason unknown";
    readonly System.Diagnostics.Stopwatch uptime = System.Diagnostics.Stopwatch.StartNew();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try { Start(e); }
        catch (Exception ex)
        {
            // Half started, it would be running with no icon or window, and keep new copies from opening. So close;
            // OnExit undoes what was already set and tells the user.
            Log.Write("start failed: " + ex);
            startError = ex.Message; closing = "it couldn't start";
            Shutdown(1);
        }
    }

    void Start(StartupEventArgs e)
    {
        // Draw with the CPU: a panel this small doesn't need the graphics card, and its driver costs about 30 MB.
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        DispatcherUnhandledException += (_, a) => { Log.Error("UI", a.Exception); a.Handled = true; };
        WF.Application.ThreadException += (_, a) => Log.Error("UI (tray or overlay)", a.Exception);   // otherwise Windows Forms shows its own error window

        // --screenshot <png> [seconds]: render the panel off-screen and exit (used for testing).
        var quit = new EventWaitHandle(false, EventResetMode.AutoReset, Instance.Name("Quit"));
        if (e.Args.Contains("--quit")) { quit.Set(); Shutdown(); return; }
        if (e.Args.Length >= 5 && e.Args[0] == "--online-samples") { WallpaperMaker.OnlineSamples(e.Args[1], int.Parse(e.Args[2]), int.Parse(e.Args[3]), int.Parse(e.Args[4])); Shutdown(); return; }
        if (e.Args.Length >= 4 && e.Args[0] == "--daily") { { int i = 0; WallpaperMaker.Ensure(DateTime.Parse(e.Args[1]), e.Args[2] == "night", 0, e.Args[3].Split(',').Select(x => x.Split('x')).Select(x => new WallpaperMaker.Mon("test" + i++, i, 0, int.Parse(x[0]), int.Parse(x[1]))).ToList(), e.Args.Contains("online")); if (e.Args.Contains("wait")) Thread.Sleep(20000); } Shutdown(); return; }
        if (e.Args.Length >= 5 && e.Args[0] == "--pairs") { WallpaperMaker.Pairs(e.Args[1], DateTime.Parse(e.Args[2]), int.Parse(e.Args[3]), int.Parse(e.Args[4])); Shutdown(); return; }
        if (e.Args.Length >= 5 && e.Args[0] == "--samples") { WallpaperMaker.Samples(e.Args[1], int.Parse(e.Args[2]), int.Parse(e.Args[3]), int.Parse(e.Args[4])); Shutdown(); return; }
        string? shot = e.Args.Length >= 2 && e.Args[0] == "--screenshot" ? e.Args[1] : null;
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, Instance.Name("Show"));
        if (shot == null)
        {
            mutex = new Mutex(true, Instance.Name("Instance"), out bool first);
            if (!first)   // already running: just open it
            {
                AllowSetForegroundWindow(-1);   // Windows gave the click's focus to this copy: let the running one take it
                show.Set(); Shutdown(); return;
            }
            live = true;
            RunRecord.Begin(e.Args);
            RunRecord.FakeCrash();
        }

        Settings = Settings.Load();
        Settings.NoSave = shot != null;
        if (shot != null && Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_NO_LOCATION") == "1") Settings.Latitude = Settings.Longitude = null;   // for testing
        Dimmer = new Dimmer(this);
        Night = new NightColor(this);
        // A location from an older version or f.lux: show it as a ZIP too.
        if (Settings.Zip == "" && Settings.Latitude is double la && Settings.Longitude is double lo && ZipCodes.Nearest(la, lo) is { Length: > 0 } zip) { Settings.Zip = zip; Settings.Save(); }
        Auto = new AutoBrightness(this);
        Theme = new ThemeSwitch(this);
        Updater = new Updater(this);
        if (shot == null) Dimmer.RecoverGamma();
        flyout = new Flyout(this) { InSettings = shot != null && e.Args.Contains("settings") };
        Rescan();

        if (shot != null)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(e.Args.Length > 2 ? int.Parse(e.Args[2]) : 3) };
            t.Tick += (_, _) => { t.Stop(); flyout.SavePng(shot); Shutdown(); };
            t.Start();
            if (Updater.Testing) _ = Updater.Check(asked: true);
            return;
        }

        new Thread(() => { quit.WaitOne(); Dispatcher.BeginInvoke(() => { closing = "asked to with --quit"; Shutdown(); }); }) { IsBackground = true }.Start();
        new Thread(() => { while (show.WaitOne()) Dispatcher.BeginInvoke(() => flyout.ShowFlyout()); }) { IsBackground = true }.Start();
        SystemEvents.PowerModeChanged += (_, a) => { if (a.Mode == PowerModes.Resume) QueueRescan(); };
        SystemEvents.SessionSwitch += (_, a) => { if (a.Reason == SessionSwitchReason.SessionUnlock) QueueRescan(); };
        MigrateStartup();
        BuildTray();
        Theme.Repair();
        Updater.Started(e.Args);
        if (!e.Args.Contains("--background")) flyout.ShowFlyout();
    }

    /// <summary>Wake events arrive in bursts; collapse them into one rescan.</summary>
    internal void QueueRescan() => Dispatcher.BeginInvoke(() =>
    {
        if (rescanTimer == null)
        {
            rescanTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
            rescanTimer.Tick += (_, _) => { rescanTimer.Stop(); Rescan(restore: true); Theme.Repair(); };
        }
        rescanTimer.Stop(); rescanTimer.Start();
    });

    /// <param name="restore">After wake or reconnect: monitors that reset themselves get the last values back.</param>
    internal void Rescan(bool restore = false)
    {
        var found = Ddc.Enumerate();
        bool changed = restore;   // a monitor is new, came back or left
        foreach (var f in found)
        {
            if (Workers.TryGetValue(f.Key, out var w)) { changed |= w.State == MonState.Missing; w.Refresh(true, restore); continue; }
            changed = true;
            var nw = new MonitorWorker(f.Key, f.Name, Settings.LastValues.TryGetValue(f.Key, out var last) ? last : MonitorWorker.Unknown,
                !Settings.NoSave && Settings.ContrastBackup.TryGetValue(f.Key, out var cb) ? cb : null,
                Settings.LastPicture.TryGetValue(f.Key, out var lp) ? lp.ToDictionary(x => Convert.ToByte(x.Key, 16), x => x.Value) : null,
                Settings.Answered.Contains(f.Key),
                Settings.Originals.TryGetValue(f.Key, out var first1) ? first1.Values.ToDictionary(x => Convert.ToByte(x.Key, 16), x => x.Value) : null,
                Settings.Monitors.GetValueOrDefault(f.Key));
            nw.Learned += m => Dispatcher.BeginInvoke(() => { Settings.Monitors[m.Key] = m.Knowledge; Settings.Save(); flyout.Refresh(); });
            nw.OriginalRead += m => Dispatcher.BeginInvoke(() =>
            {
                if (!Settings.Originals.TryGetValue(m.Key, out var o)) Settings.Originals[m.Key] = o = new() { Saved = DateTime.Now };
                o.Values = m.Original.ToDictionary(x => x.Key.ToString("X2"), x => x.Value);   // it started from the saved ones, so nothing is lost
                Settings.Save();
                Log.Write($"{m.Key}: original settings noted: " + string.Join(" ", o.Values.Select(x => $"{x.Key}={x.Value}")));
                flyout.UpdateRow(m);
            });
            nw.Answered += m => Dispatcher.BeginInvoke(() => { if (!Settings.Answered.Contains(m.Key)) { Settings.Answered.Add(m.Key); QueueSave(); } });
            nw.ControlChanged += m => Dispatcher.BeginInvoke(() => { Dimmer.Apply(m); Night.Update(force: true); flyout.Refresh(); });
            nw.ContrastBaseChanged += (m, v) => Dispatcher.Invoke(() =>
            {
                if (v is int x) Settings.ContrastBackup[m.Key] = x; else Settings.ContrastBackup.Remove(m.Key);
                Settings.Save();
            });
            nw.Changed += m => Dispatcher.BeginInvoke(() => { flyout.UpdateRow(m); QueueSave(); });
            Workers[f.Key] = nw;
            nw.Start();
            nw.ReadPicture();   // needed for saving presets, even with the section closed
        }
        foreach (var w in Workers.Values) if (found.All(f => f.Key != w.Key)) { changed |= w.State != MonState.Missing; w.Refresh(false); }
        flyout.Refresh();
        // Setting colors waits while the monitors are being read, so just opening the panel leaves it to the timers.
        Dimmer.ReapplyAll(recheck: changed);
        if (changed) Night.Update(force: true);
        Auto.Update();
    }

    /// <summary>Brightness change from automation (follows the same path as the sliders).</summary>
    internal void SetLevel(MonitorWorker w, int v) => flyout.SetLevel(w, v);

    internal void QueueSave()
    {
        if (saveTimer == null)
        {
            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            saveTimer.Tick += (_, _) =>
            {
                saveTimer.Stop();
                foreach (var w in Workers.Values) if (w.Value >= -100) Settings.LastValues[w.Key] = Math.Max(0, w.Value);
                foreach (var w in Workers.Values)
                    if (w.PictureWant() is { Count: > 0 } pw) Settings.LastPicture[w.Key] = pw.ToDictionary(x => x.Key.ToString("X2"), x => x.Value);
                Settings.Save();
            };
        }
        saveTimer.Stop(); saveTimer.Start();
    }

    void BuildTray()
    {
        var menu = new WF.ContextMenuStrip();
        menu.Items.Add("Open", null, (_, _) => flyout.ShowFlyout());
        var startup = new WF.ToolStripMenuItem("Start with Windows") { Checked = StartsWithWindows() };
        startup.Click += (_, _) =>
        {
            SetStartup(!StartsWithWindows());
        };
        menu.Items.Add(startup);
        var inMenu = new WF.ToolStripMenuItem("Show in Start menu") { Checked = InStartMenu() };
        inMenu.Click += (_, _) =>
        {
            SetInStartMenu(!InStartMenu());
        };
        menu.Items.Add(inMenu);
        menu.Items.Add("Settings", null, (_, _) => flyout.ShowSettings());
        menu.Items.Add("Open log folder", null, (_, _) => OpenLogs());
        var update = new WF.ToolStripMenuItem("Check for updates");
        update.Click += (_, _) =>
        {
            if (Updater.NewVersion == null) _ = Updater.Check(asked: true); else Updater.Offer();
            flyout.ShowFlyout();
        };
        var autoUpdate = new WF.ToolStripMenuItem("Check for updates every day");
        autoUpdate.Click += (_, _) => { Settings.UpdateCheck = !Settings.UpdateCheck; Settings.Save(); };
        if (About.ProjectUrl != "")
        {
            menu.Items.Add(update);
            menu.Items.Add(autoUpdate);
            menu.Items.Add("Website", null, (_, _) => About.Open(About.ProjectUrl));
        }
        if (About.SupportUrl != "") menu.Items.Add("Support this app", null, (_, _) => About.Open(About.SupportUrl));
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => Quit("Quit in the tray menu"));
        menu.Opening += (_, _) => { startup.Checked = StartsWithWindows(); inMenu.Checked = InStartMenu(); autoUpdate.Checked = Settings.UpdateCheck; update.Text = Updater.NewVersion is { } v ? $"Update to {v}…" : "Check for updates"; };

        tray = new WF.NotifyIcon { Text = About.Name, ContextMenuStrip = menu };
        UpdateTrayIcon();
        tray.Visible = true;
        trayTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        trayTimer.Tick += (_, _) =>
        {
            if (uptime.Elapsed >= nextHealth) { nextHealth = uptime.Elapsed + TimeSpan.FromHours(1); RunRecord.Health(uptime.Elapsed); }
            UpdateTrayIcon();
            Updater.Tick();
        };
        trayTimer.Start();
        // Every press opens or closes the panel, however quickly they follow each other. (MouseClick won't do: it skips
        // every second one of quick clicks, as part of a double-click.)
        bool closed = false;
        tray.MouseDown += (_, a) => { if (a.Button == WF.MouseButtons.Left) closed = flyout.CloseByIcon(); };
        tray.MouseUp += (_, a) => { if (a.Button == WF.MouseButtons.Left && !closed) flyout.ShowFlyout(); closed = false; };
    }

    internal void Quit(string how) { if (tray != null) tray.Visible = false; closing = how; Shutdown(); }
    internal static void OpenLogs() => System.Diagnostics.Process.Start("explorer.exe", Settings.Dir);

    internal static void SetStartup(bool on) { if (on) MakeStartupLink(); else File.Delete(StartupLink); }
    internal static void SetInStartMenu(bool on) { if (on) MakeMenuLink(); else File.Delete(MenuLink); }

    /// <summary>The new version is waiting for this one to close.</summary>
    internal void CloseForUpdate(string version) { closing = $"updating to {version}"; Shutdown(); }

    // Windows never ran the old Run-key entry at login, so startup uses a Startup-folder shortcut.
    // A test copy with its own BRIGHTNESS_DIR keeps its shortcuts there too, away from the real ones.
    static string LinkFolder(Environment.SpecialFolder f) => Environment.GetEnvironmentVariable("BRIGHTNESS_DIR") is { Length: > 0 } ? Settings.Dir : Environment.GetFolderPath(f);
    static string StartupLink => Path.Combine(LinkFolder(Environment.SpecialFolder.Startup), "Brightness.lnk");
    internal static readonly bool FakeNewPc = Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_NO_LOCATION") == "1";   // for testing
    internal static bool StartsWithWindows() => File.Exists(StartupLink);

    internal static bool Windows11 => Environment.OSVersion.Version.Build >= 22000;

    internal static void MakeStartupLink() => MakeLink(StartupLink, "--background");

    // A single-file app has no installer, so Windows search only finds it once it has a Start menu shortcut.
    static string MenuLink => Path.Combine(LinkFolder(Environment.SpecialFolder.Programs), About.Name + ".lnk");
    internal static bool InStartMenu() => File.Exists(MenuLink);
    internal static void MakeMenuLink() => MakeLink(MenuLink, "");

    static void MakeLink(string path, string args)
    {
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic link = shell.CreateShortcut(path);
            link.TargetPath = Environment.ProcessPath;
            link.Arguments = args;
            link.WorkingDirectory = Path.GetDirectoryName(Environment.ProcessPath);
            link.Description = About.Name;
            link.Save();
        }
        catch (Exception ex) { Log.Error("shortcut", ex); }
    }

    /// <summary>The app was moved or renamed: point a shortcut at where it is now.</summary>
    static void RepairLink(string path, string args)
    {
        if (!File.Exists(path)) return;
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            string target = shell.CreateShortcut(path).TargetPath;
            if (!File.Exists(target)) { MakeLink(path, args); Log.Write("shortcut updated: " + Path.GetFileName(path)); }
        }
        catch (Exception ex) { Log.Error("shortcut", ex); }
    }

    /// <summary>Moves an old Run-key entry over to the shortcut.</summary>
    static void MigrateStartup()
    {
        RepairLink(StartupLink, "--background");
        RepairLink(MenuLink, "");
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, true);
        if (k?.GetValue("Brightness") == null) return;
        k.DeleteValue("Brightness", false);
        if (!StartsWithWindows()) MakeStartupLink();
        Log.Write("startup: moved from Run key to Startup folder shortcut");
    }

    TimeSpan nextHealth = TimeSpan.FromMinutes(5);   // then every hour: shows memory growing over days
    bool? trayDay;
    DispatcherTimer? trayTimer;

    /// <summary>Tray sun: blue while the sun is up, red after sunset. Both show on light and dark taskbars.</summary>
    internal void UpdateTrayIcon()
    {
        if (tray == null) return;
        bool day = Settings.Latitude is not double lat || Settings.Longitude is not double lon
            || NightColor.SunElevation(DateTime.UtcNow, lat, lon) > -0.833;
        if (day == trayDay) return;
        trayDay = day;
        var old = tray.Icon;
        tray.Icon = SunIcon(day ? System.Drawing.Color.FromArgb(0x3E, 0x8E, 0xF7) : System.Drawing.Color.FromArgb(0xEF, 0x4B, 0x4B));
        tray.Text = day ? About.Name : About.Name + " (night)";
        if (old != null) { DestroyIcon(old.Handle); old.Dispose(); }
    }

    static System.Drawing.Icon SunIcon(System.Drawing.Color c)
    {
        using var bmp = new System.Drawing.Bitmap(32, 32);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        using (var pen = new System.Drawing.Pen(c, 3) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
        using (var br = new System.Drawing.SolidBrush(c))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(br, 9, 9, 14, 14);
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                g.DrawLine(pen, (float)(16 + 11 * Math.Cos(a)), (float)(16 + 11 * Math.Sin(a)), (float)(16 + 14 * Math.Cos(a)), (float)(16 + 14 * Math.Sin(a)));
            }
        }
        return System.Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    [System.Runtime.InteropServices.DllImport("user32")] static extern bool DestroyIcon(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32")] internal static extern bool AllowSetForegroundWindow(int pid);

    protected override void OnExit(ExitEventArgs e)
    {
        if (live && Dimmer != null && Night != null)
        try
        {
            // Worker threads save through the dispatcher, so keep it pumping while contrast goes back.
            var done = new DispatcherFrame();
            Night.Release();   // the user's own colors go back, like dimming does
            Dimmer.BeginRelease(() => done.Continue = false);
            Dispatcher.PushFrame(done);
            Settings.Save();
        }
        catch (Exception ex) { Log.Error("closing", ex); }
        tray?.Dispose();
        base.OnExit(e);
        if (!live) return;
        RunRecord.End(closing, uptime.Elapsed);
        mutex?.Dispose();   // so it can be opened again while the message below is up
        if (startError != null) MessageBox(IntPtr.Zero, $"{About.Name} couldn't start.\n\n{startError}\n\nThe details are in log.txt in this folder:\n{Settings.Dir}", About.Name, 0x10010);   // error icon, comes to the front
    }

    /// <summary>Windows is signing out or shutting down, or an update needs the app closed.</summary>
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        closing = $"Windows asked it to ({e.ReasonSessionEnding})";
        Log.Write("closing: " + closing);   // now, since Windows may not wait for the rest
        base.OnSessionEnding(e);
    }

    [System.Runtime.InteropServices.DllImport("user32", CharSet = System.Runtime.InteropServices.CharSet.Unicode, EntryPoint = "MessageBoxW")] static extern int MessageBox(IntPtr owner, string text, string title, uint type);
}
