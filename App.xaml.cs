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
    DispatcherTimer? rescanTimer, saveTimer;
    DateTime flyoutHidden;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Draw with the CPU: a panel this small doesn't need the graphics card, and its driver costs about 30 MB.
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        DispatcherUnhandledException += (_, a) => { Log.Write("UI: " + a.Exception); a.Handled = true; };

        // --screenshot <png> [seconds]: render the panel off-screen and exit (used for testing).
        var quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Brightness.Quit");
        if (e.Args.Contains("--quit")) { quit.Set(); Shutdown(); return; }
        if (e.Args.Length >= 5 && e.Args[0] == "--online-samples") { WallpaperMaker.OnlineSamples(e.Args[1], int.Parse(e.Args[2]), int.Parse(e.Args[3]), int.Parse(e.Args[4])); Shutdown(); return; }
        if (e.Args.Length >= 5 && e.Args[0] == "--scenes") { WallpaperMaker.Samples(e.Args[1], int.Parse(e.Args[2]), int.Parse(e.Args[3]), e.Args.Skip(4)); Shutdown(); return; }
        if (e.Args.Length >= 5 && e.Args[0] == "--samples") { WallpaperMaker.Samples(e.Args[1], int.Parse(e.Args[2]), int.Parse(e.Args[3]), int.Parse(e.Args[4])); Shutdown(); return; }
        string? shot = e.Args.Length >= 2 && e.Args[0] == "--screenshot" ? e.Args[1] : null;
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Brightness.Show");
        if (shot == null)
        {
            mutex = new Mutex(true, @"Local\Brightness.Instance", out bool first);
            if (!first) { show.Set(); Shutdown(); return; }   // already running: just open it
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
        if (shot == null) Dimmer.RecoverGamma();
        flyout = new Flyout(this);
        flyout.IsVisibleChanged += (_, _) => { if (!flyout.IsVisible) flyoutHidden = DateTime.UtcNow; };
        Rescan();

        if (shot != null)
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(e.Args.Length > 2 ? int.Parse(e.Args[2]) : 3) };
            t.Tick += (_, _) => { t.Stop(); flyout.SavePng(shot); Shutdown(); };
            t.Start();
            return;
        }

        new Thread(() => { quit.WaitOne(); Dispatcher.BeginInvoke(() => Shutdown()); }) { IsBackground = true }.Start();
        new Thread(() => { while (show.WaitOne()) Dispatcher.BeginInvoke(() => flyout.ShowFlyout()); }) { IsBackground = true }.Start();
        SystemEvents.PowerModeChanged += (_, a) => { if (a.Mode == PowerModes.Resume) QueueRescan(); };
        SystemEvents.SessionSwitch += (_, a) => { if (a.Reason == SessionSwitchReason.SessionUnlock) QueueRescan(); };
        MigrateStartup();
        BuildTray();
        Theme.Repair();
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
        foreach (var f in found)
        {
            if (Workers.TryGetValue(f.Key, out var w)) { w.Refresh(true, restore); continue; }
            var nw = new MonitorWorker(f.Key, f.Name, Settings.LastValues.TryGetValue(f.Key, out var last) ? last : MonitorWorker.Unknown,
                !Settings.NoSave && Settings.ContrastBackup.TryGetValue(f.Key, out var cb) ? cb : null,
                Settings.LastPicture.TryGetValue(f.Key, out var lp) ? lp.ToDictionary(x => Convert.ToByte(x.Key, 16), x => x.Value) : null,
                Settings.Answered.Contains(f.Key));
            nw.Answered += m => Dispatcher.BeginInvoke(() => { if (!Settings.Answered.Contains(m.Key)) { Settings.Answered.Add(m.Key); QueueSave(); } });
            nw.ControlChanged += m => Dispatcher.BeginInvoke(() => { Dimmer.Apply(m); Night.Update(force: true); flyout.Rebuild(); });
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
        foreach (var w in Workers.Values) if (found.All(f => f.Key != w.Key)) w.Refresh(false);
        flyout.Rebuild();
        Dimmer.ReapplyAll();
        Night.Update(force: true);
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
            if (StartsWithWindows()) File.Delete(StartupLink);
            else MakeStartupLink();
        };
        menu.Items.Add(startup);
        var inMenu = new WF.ToolStripMenuItem("Show in Start menu") { Checked = InStartMenu() };
        inMenu.Click += (_, _) =>
        {
            if (InStartMenu()) File.Delete(MenuLink);
            else MakeMenuLink();
        };
        menu.Items.Add(inMenu);
        menu.Items.Add("Open log folder", null, (_, _) => System.Diagnostics.Process.Start("explorer.exe", Settings.Dir));
        if (About.ProjectUrl != "") menu.Items.Add("Website and updates", null, (_, _) => About.Open(About.ProjectUrl));
        if (About.SupportUrl != "") menu.Items.Add("Support this app", null, (_, _) => About.Open(About.SupportUrl));
        menu.Items.Add(new WF.ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => { tray!.Visible = false; Shutdown(); });
        menu.Opening += (_, _) => { startup.Checked = StartsWithWindows(); inMenu.Checked = InStartMenu(); };

        tray = new WF.NotifyIcon { Text = About.Name, ContextMenuStrip = menu };
        UpdateTrayIcon();
        tray.Visible = true;
        trayTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        trayTimer.Tick += (_, _) => UpdateTrayIcon();
        trayTimer.Start();
        tray.MouseClick += (_, a) =>
        {
            // Clicking the icon while open first deactivates (hides) the flyout; don't reopen it.
            if (a.Button == WF.MouseButtons.Left && DateTime.UtcNow - flyoutHidden > TimeSpan.FromMilliseconds(300)) flyout.ShowFlyout();
        };
    }

    // Windows never ran the old Run-key entry at login, so startup uses a Startup-folder shortcut.
    static string StartupLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Brightness.lnk");
    internal static readonly bool FakeNewPc = Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_NO_LOCATION") == "1";   // for testing
    internal static bool StartsWithWindows() => File.Exists(StartupLink);

    internal static void MakeStartupLink() => MakeLink(StartupLink, "--background");

    // A single-file app has no installer, so Windows search only finds it once it has a Start menu shortcut.
    static string MenuLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), About.Name + ".lnk");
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
        catch (Exception ex) { Log.Write("shortcut: " + ex.Message); }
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
        catch (Exception ex) { Log.Write("shortcut: " + ex.Message); }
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

    protected override void OnExit(ExitEventArgs e)
    {
        if (tray != null)
        {
            // Worker threads save through the dispatcher, so keep it pumping while contrast goes back.
            var done = new DispatcherFrame();
            Night.Release();   // the user's own colors go back, like dimming does
            Dimmer.BeginRelease(() => done.Continue = false);
            Dispatcher.PushFrame(done);
            Settings.Save();
            tray.Dispose();
        }
        base.OnExit(e);
    }
}
