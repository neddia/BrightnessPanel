using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Brightness;

sealed class Flyout : Window
{
    sealed class Row { public FrameworkElement Root = null!; public Slider Slider = null!; public TextBlock Percent = null!, Status = null!; }

    readonly App app;
    readonly StackPanel body = new() { Margin = new Thickness(12, 12, 12, 2) };
    readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
    /// <summary>Says which preset is on. Above the scroller, so it's in view wherever the panel is scrolled to.</summary>
    readonly Border pin = new() { Margin = new Thickness(12, 12, 12, 8), CornerRadius = new CornerRadius(8), ClipToBounds = true, Visibility = Visibility.Collapsed };
    bool? lightTheme;
    /// <summary>Windows 11 rounds the window's corners when asked. Before that the panel draws its own.</summary>
    readonly bool ownCorners = !App.Windows11;
    readonly Dictionary<string, Row> rows = new();
    readonly Dictionary<(string, byte), (Slider Slider, TextBlock Value)> pics = new();
    readonly Dictionary<string, (Button Button, TextBlock About, TextBlock Locked)> reverts = new();
    readonly Dictionary<string, List<(Button Chip, int Read)>> presetChips = new();
    Row? all;
    bool syncing, naming, settingAll;
    int dragging;

    // Balance between monitors while using "Both": kept until one is changed on its own,
    // so going to 0 and back up restores how they were matched.
    Dictionary<string, int>? balance;
    Dictionary<string, int> expected = new();
    int balanceAt, allValue;

    public Flyout(App app)
    {
        this.app = app;
        Title = About.Name;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true;
        Width = 400; SizeToContent = SizeToContent.Height;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        scroll.Content = body;
        DockPanel.SetDock(pin, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        var inside = new DockPanel { Children = { pin, foot, scroll } };
        if (!ownCorners) Content = inside;
        else
        {
            // Windows 10 has no rounded windows: the window itself is see-through, and this is the panel you see.
            AllowsTransparency = true; Background = Brushes.Transparent;
            var shell = new Border { CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = inside };
            shell.SetResourceReference(Border.BackgroundProperty, "Bg"); shell.SetResourceReference(Border.BorderBrushProperty, "TrackBg");
            Content = shell;
        }
        // As wide as the cards, which make room for the scroll bar.
        scroll.ScrollChanged += (_, _) => pin.Margin = new Thickness(12, 12, 12 + scroll.ActualWidth - scroll.ViewportWidth, 8);
        Deactivated += (_, _) => { if (naming) return; if (IsVisible && OverTaskbar()) taskbarHide = Environment.TickCount64; Hide(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && !naming) Hide(); };
        SizeChanged += (_, _) => Place();
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4);
            HwndSource.FromHwnd(h)!.AddHook(Hook);
            var g = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"); // console display state
            RegisterPowerSettingNotification(h, ref g, 0);
            // Way out if the screens are too dark to read: Ctrl+Alt+Home turns extra dimming off.
            if (!RegisterHotKey(h, 1, 0x1 | 0x2 | 0x4000, 0x24)) Log.Write("hotkey Ctrl+Alt+Home is taken by another app");
        };
        ApplyTheme();
        app.Night.Changed += UpdateNight;
        app.Auto.Changed += UpdateAuto;
        app.Theme.Changed += UpdateTheme;
        app.Updater.Changed += onlyPercent => { if (!onlyPercent) Refresh(); else if (updateText != null) updateText.Text = UpdateTitle(); };
        IsVisibleChanged += (_, _) => { if (!IsVisible) { app.Updater.Seen(); InSettings = false; } };   // opens on the sliders next time
        WallpaperMaker.Progressed += finished =>
        {
            if (finished) wallFinished = true;
            if (Interlocked.Exchange(ref wallQueued, 1) == 1) return;   // downloads report often: one update covers them all
            Dispatcher.BeginInvoke(() =>
            {
                Interlocked.Exchange(ref wallQueued, 0);
                if (wallFinished) { wallFinished = false; FillPreviews(); }
                else foreach (var a in wallLive) a();
            });
        };
        app.Dimmer.GammaRefusedChanged += () => Dispatcher.BeginInvoke(Refresh);
        new WindowInteropHelper(this).EnsureHandle();   // receive display/power messages while hidden
    }

    IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        switch (msg)
        {
            case 0x7E:                                                  // WM_DISPLAYCHANGE
            case 0x219 when w == 7:                                     // WM_DEVICECHANGE: devices changed
            case 0x218 when w == 0x12 || w == 7:                        // WM_POWERBROADCAST: resume
            case 0x218 when w == 0x8013 && Marshal.ReadInt32(l, 20) != 0: // display turned on or dimmed (not off)
                app.QueueRescan(); break;
            case 0x312: DimOff(); break;                                // WM_HOTKEY
            case 0x1A: if (ApplyTheme()) { Refresh(); app.UpdateTrayIcon(); } break;   // WM_SETTINGCHANGE: light/dark switched
        }
        return IntPtr.Zero;
    }

    public void DimOff()
    {
        balance = null;
        foreach (var w in app.Workers.Values.Where(w => w.Value < 0 && w.Value != MonitorWorker.Unknown)) SetWorker(w, 0);
    }

    void SetWorker(MonitorWorker w, int v) { app.Auto.ManualChange(); w.Set(v); app.Dimmer.Apply(w); UpdateRow(w); }

    public void SetLevel(MonitorWorker w, int v) { balance = null; SetWorker(w, v); }

    // Pressing the icon while the panel is open can take the focus away, and so hide it, before the press itself arrives.
    long? taskbarHide;

    /// <summary>The icon was pressed: closes the panel if it's open. True if this press closed it, so it shouldn't open again.</summary>
    public bool CloseByIcon()
    {
        bool justHidden = taskbarHide is long t && Environment.TickCount64 - t < 600;
        taskbarHide = null;   // one press only: the next one opens it again
        if (!IsVisible) return justHidden;
        if (naming) return false;
        Hide();
        return true;
    }

    /// <summary>Whether the mouse is on the taskbar or the hidden icons next to the clock.</summary>
    static bool OverTaskbar()
    {
        if (!GetCursorPos(out var p)) return false;
        var name = new System.Text.StringBuilder(64);
        GetClassName(GetAncestor(WindowFromPoint(p), 2), name, name.Capacity);   // 2 = the outermost window
        return name.ToString() is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland";
    }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [DllImport("user32")] static extern bool GetCursorPos(out POINT p);
    [DllImport("user32")] static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);

    public void ShowFlyout()
    {
        taskbarHide = null;
        app.Rescan();
        foreach (var w in app.Workers.Values) w.ReadPicture();   // pick up changes made with the monitor's buttons
        Show(); Place(); Activate();
        (all ?? rows.Values.FirstOrDefault())?.Slider.Focus();
    }

    void Place()
    {
        var wa = SystemParameters.WorkArea;
        pin.Measure(new Size(Width, double.PositiveInfinity));
        foot.Measure(new Size(Width, double.PositiveInfinity));
        scroll.MaxHeight = wa.Height - 24 - pin.DesiredSize.Height - foot.DesiredSize.Height;
        var at = Corner(TaskbarEdge(), wa, ActualWidth, ActualHeight);
        Left = at.X; Top = at.Y;
    }

    /// <summary>The corner of the screen where the taskbar has its clock: that's the bottom of one on the left or right.</summary>
    static Point Corner(int edge, Rect wa, double w, double h) =>
        new(edge == 0 ? wa.Left + 12 : wa.Right - w - 12, edge == 1 ? wa.Top + 12 : wa.Bottom - h - 12);

    static readonly int? fakeEdge = int.TryParse(Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_TASKBAR"), out var fe) ? fe : null;   // for testing

    /// <summary>Where the main taskbar is: 0 left, 1 top, 2 right, 3 bottom.</summary>
    static int TaskbarEdge()
    {
        if (fakeEdge is int f) return f;
        var d = new APPBARDATA { Size = Marshal.SizeOf<APPBARDATA>() };
        return SHAppBarMessage(5, ref d) != IntPtr.Zero ? (int)d.Edge : 3;   // ABM_GETTASKBARPOS
    }
    [StructLayout(LayoutKind.Sequential)] struct APPBARDATA { public int Size; public IntPtr Window; public uint Callback, Edge; public int L, T, R, B; public IntPtr Param; }
    [DllImport("shell32")] static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);

    void UpdatePin()
    {
        var s = app.Settings;
        pin.Visibility = s.ActivePreset != null ? Visibility.Visible : Visibility.Collapsed;
        pin.Child = null;
        body.Margin = new Thickness(12, s.ActivePreset != null ? 2 : 12, 12, 2);
        if (s.ActivePreset is not { } name) return;
        var tint = new Border { CornerRadius = new CornerRadius(8), Opacity = .2 };
        tint.SetResourceReference(Border.BackgroundProperty, "Accent");
        var star = Icon("\uE735"); star.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        var off = Chip("Turn off"); off.FontSize = 12; off.Padding = new Thickness(10, 3, 10, 3); off.Margin = new Thickness(12, 0, 0, 0); off.VerticalAlignment = VerticalAlignment.Center;
        off.ToolTip = "Switch the preset off and go back to how it was";
        off.Click += (_, _) => { EndPreset(); Rebuild(); };
        DockPanel.SetDock(off, Dock.Right);
        var title = Text($"Preset “{name}” is on", 13, "Fg"); title.FontWeight = FontWeights.SemiBold; title.TextTrimming = TextTrimming.CharacterEllipsis;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title } };
        if (s.AutoOn && s.Latitude != null) words.Children.Add(Text("Auto brightness is paused", 11, "Fg"));
        pin.Child = new Grid { Children = { tint, new DockPanel { Margin = new Thickness(14, 7, 8, 7), Children = { star, off, words } } } };
    }

    bool refreshWaiting;

    /// <summary>Redraws because something changed by itself (a monitor answered, a theme switch), so it mustn't disturb
    /// what the user is doing: a button being pressed gets its click first, and text being typed stays.</summary>
    public void Refresh()
    {
        if (IsVisible && Mouse.LeftButton == MouseButtonState.Pressed)
        {
            if (refreshWaiting) return;
            refreshWaiting = true;
            var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            wait.Tick += (_, _) => { wait.Stop(); refreshWaiting = false; Refresh(); };
            wait.Start();
            return;
        }
        if (FocusManager.GetFocusedElement(this) is not TextBox old) { Rebuild(); return; }
        string name = System.Windows.Automation.AutomationProperties.GetName(old), text = old.Text;
        int start = old.SelectionStart, length = old.SelectionLength;
        bool typing = old.IsKeyboardFocused;
        Rebuild();
        if (name == "" || Inside<TextBox>(body).FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetName(b) == name) is not { } box || box == old) return;
        box.Text = text; box.Select(start, length);
        if (typing && !box.Focus()) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => box.Focus());
    }

    static IEnumerable<T> Inside<T>(DependencyObject o) where T : DependencyObject
    {
        foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>())
        {
            if (c is T t) yield return t;
            foreach (var x in Inside<T>(c)) yield return x;
        }
    }

    public void Rebuild()
    {
        if (dragging > 0 || naming) { foreach (var w in app.Workers.Values) UpdateRow(w); return; }
        body.Children.Clear(); rows.Clear(); pics.Clear(); reverts.Clear(); presetChips.Clear(); nightState = null; nightStatus = null; themeState = null; themeStatus = null; wallPreviews = null; wallLive.Clear(); admRow = null; autoState = null; autoStatus = null; resumeBtn = null; nowDot = null; all = null; updateText = null;
        UpdatePin();
        FillFoot();
        if (InSettings) { SettingsPage(); return; }
        var ws = app.Workers.Values.OrderBy(w => w.Name).ToList();
        var s = app.Settings;

        if (app.Updater.Phase != UpdatePhase.None || app.Updater.Notice != null) body.Children.Add(UpdateCard());
        if (ws.Count > 0 && s.Latitude == null) body.Children.Add(LocationCard());
        if (app.Dimmer.GammaRefused) body.Children.Add(GammaCard());
        if (!s.StartAsked && (App.FakeNewPc || !App.StartsWithWindows())) body.Children.Add(StartCard());
        else if (!s.MenuAsked && (App.FakeNewPc || !App.InStartMenu())) body.Children.Add(MenuCard());

        var main = new StackPanel();
        if (ws.Count == 0) main.Children.Add(Text("No monitors found", 14, "Dim"));
        if (ws.Count > 1)
        {
            all = MakeRow(ws.Count == 2 ? "Both" : "All", SetAll);
            main.Children.Add(all.Root);
            main.Children.Add(new Border { Height = 1, Margin = new Thickness(0, 2, 0, 12), Background = Res("TrackBg"), Opacity = .5 });
        }
        foreach (var w in ws)
        {
            var row = MakeRow(w.Name, v => { balance = null; SetWorker(w, v); }, s.Method == DimMethod.Auto && !w.NoContrast);
            rows[w.Key] = row;
            main.Children.Add(row.Root);
        }
        if (ws.Count > 0)
        {
            if (ws.Any(w => !w.Software))
            {
                var real = Text("0 to 100% is the monitor's real backlight, like its buttons.", 11, "Dim");
                real.TextWrapping = TextWrapping.Wrap; real.Margin = new Thickness(0, 0, 0, 10);
                main.Children.Add(real);
            }
            var methods = new WrapPanel { Margin = new Thickness(0, 0, 0, -6) };
            var label = Text("Below 0:", 12, "Dim"); label.VerticalAlignment = VerticalAlignment.Center; label.Margin = new Thickness(0, 0, 10, 8);
            methods.Children.Add(label);
            foreach (var m in Enum.GetValues<DimMethod>())
            {
                var b = Chip(m.ToString()); b.FontSize = 12; b.Padding = new Thickness(10, 3, 10, 3); b.Margin = new Thickness(0, 0, 6, 8);
                b.ToolTip = m switch
                {
                    DimMethod.Auto => "Monitor contrast first, then a dark overlay. Screens without a contrast control get only the overlay.",
                    DimMethod.Contrast => "Monitor contrast only. Screens without a contrast control get an overlay instead.",
                    DimMethod.Gamma => "Graphics card gamma (shared with f.lux)",
                    _ => "Dark overlay only",
                };
                if (m == s.Method) Selected(b);
                b.Click += (_, _) => { s.Method = m; s.Save(); app.Dimmer.ReapplyAll(); Rebuild(); };
                methods.Children.Add(b);
            }
            main.Children.Add(methods);
            var what = ControlInfo.Method(s.Method);
            if (s.Method == DimMethod.Gamma && HdrState.Screens() is { Count: > 0 } hdr)
                what += $" Windows ignores this while HDR is on ({string.Join(", ", Ddc.Enumerate().Where(f => hdr.Contains(f.Device)).Select(f => f.Name))}), so pick another way.";
            var whatText = Text(what, 11, "Dim"); whatText.TextWrapping = TextWrapping.Wrap; whatText.Margin = new Thickness(0, 4, 0, 0);
            main.Children.Add(whatText);
        }
        body.Children.Add(Card(main, 16));

        if (ws.Count > 0)
        {
            body.Children.Add(Section("\uE790", "Contrast & color", null, s.PictureOpen, "The monitors' own contrast and red/green/blue levels", () =>
            {
                s.PictureOpen = !s.PictureOpen; s.Save();
                if (s.PictureOpen) foreach (var w in ws) w.ReadPicture();
            }, () => PictureSection(ws), out _));
            body.Children.Add(Section("\uE708", "Night color", NightStateText(), s.NightOpen, "Warmer color after sunset", () => { s.NightOpen = !s.NightOpen; s.Save(); },
                () => NightBlock(ws), out nightState, s.NightOn, SetNight));
            body.Children.Add(Section("\uE706", "Auto brightness", AutoStateText(), s.AutoOpen, "Brightness rises and falls with the sun", () => { s.AutoOpen = !s.AutoOpen; s.Save(); },
                () => AutoBlock(ws), out autoState, s.AutoOn, on => SetAuto(on, ws)));
            body.Children.Add(Section("\uE771", "Day/night theme", ThemeStateText(), s.ThemeOpen, "Light theme by day, dark at night: mode, accent color, wallpaper, mouse pointer",
                () => { s.ThemeOpen = !s.ThemeOpen; s.Save(); }, ThemeBlock, out themeState, s.ThemeOn, SetTheme, fade: false));
        }

        var presets = new StackPanel();
        var ph = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        ph.Children.Add(Icon("\uE734")); var pt = Text("Presets", 13, "Fg"); pt.FontWeight = FontWeights.SemiBold; ph.Children.Add(pt);
        presets.Children.Add(ph);
        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, -8) };
        foreach (var p in s.Presets)
        {
            var b = Chip(p.Name);
            b.ToolTip = PresetTip(p);
            if (s.ActivePreset == p.Name)
            {
                Selected(b);
                var check = new TextBlock { Text = "\uE73E", FontSize = 12, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 1, 7, 0) };
                b.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { check, new TextBlock { Text = p.Name, FontWeight = FontWeights.SemiBold } } };
            }
            b.Click += (_, _) => TogglePreset(p);
            var del = new MenuItem { Header = $"Delete “{p.Name}”" };
            del.Click += (_, _) => { if (s.ActivePreset == p.Name) EndPreset(); s.Presets.Remove(p); s.Save(); Rebuild(); };
            b.ContextMenu = new ContextMenu { Items = { del } };
            chips.Children.Add(b);
        }
        var add = Chip("+ Save current"); add.Foreground = Res("Dim"); add.Background = Brushes.Transparent; add.BorderBrush = Res("TrackBg"); add.BorderThickness = new Thickness(1);
        add.Click += (_, _) => NamePreset(chips, add);
        if (ws.Count > 0) chips.Children.Add(add);
        presets.Children.Add(chips);
        body.Children.Add(Card(presets, 14));
        foreach (var w in ws) UpdateRow(w);
    }

    /// <summary>Always in view under the cards, however long they get.</summary>
    readonly DockPanel foot = new() { Margin = new Thickness(12, 4, 12, 10), LastChildFill = false };

    /// <summary>The app's own settings are showing instead of the sliders.</summary>
    internal bool InSettings { get; set; }

    void FillFoot()
    {
        foot.Children.Clear();
        var gear = Chip(InSettings ? "Back" : "Settings"); gear.FontSize = 12; gear.Margin = new Thickness(0); gear.Padding = new Thickness(12, 5, 12, 5);
        var glyph = Icon(InSettings ? "\uE72B" : "\uE713"); glyph.FontSize = 12; glyph.Margin = new Thickness(0, 1, 7, 0);
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        gear.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { glyph, new TextBlock { Text = InSettings ? "Back" : "Settings" } } };
        System.Windows.Automation.AutomationProperties.SetName(gear, InSettings ? "Back" : "Settings");
        gear.ToolTip = InSettings ? "Back to the sliders" : "Startup, updates, location and more";
        gear.Click += (_, _) => Turn(!InSettings);
        DockPanel.SetDock(gear, Dock.Right); foot.Children.Add(gear);
        if (About.SupportUrl == "") return;
        var tip = Chip("\u2665  Support this app"); tip.FontSize = 12; tip.Margin = new Thickness(0); tip.Padding = new Thickness(12, 5, 12, 5);
        tip.ToolTip = "Leave a tip on Ko-fi (opens in your browser)";
        tip.Click += (_, _) => About.Open(About.SupportUrl);
        DockPanel.SetDock(tip, Dock.Left); foot.Children.Add(tip);
    }

    void Turn(bool settings)
    {
        if (animating) return;   // a section is still sliding
        InSettings = settings;
        Rebuild();
        scroll.ScrollToTop();
        foot.Children.OfType<Button>().First().Focus();   // the button just pressed was replaced
    }

    /// <summary>Settings, at the ZIP code.</summary>
    void ShowLocation()
    {
        if (animating) return;
        Turn(true);
        if (Inside<TextBox>(body).FirstOrDefault(b => System.Windows.Automation.AutomationProperties.GetName(b) == "ZIP code") is not { } box) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => { box.BringIntoView(); box.Focus(); box.SelectAll(); });
    }

    public void ShowSettings()
    {
        ShowFlyout();
        if (!InSettings) Turn(true);
    }

    void SettingsPage()
    {
        var s = app.Settings;
        var title = Text("Settings", 16, "Fg"); title.FontWeight = FontWeights.SemiBold; title.Margin = new Thickness(4, 0, 0, 10);
        body.Children.Add(title);

        StackPanel Group(string glyph, string name)
        {
            var p = new StackPanel();
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            head.Children.Add(Icon(glyph));
            var t = Text(name, 13, "Fg"); t.FontWeight = FontWeights.SemiBold; head.Children.Add(t);
            p.Children.Add(head);
            body.Children.Add(Card(p, 14));
            return p;
        }
        // Reads back after each change, so a switch never shows something that didn't happen.
        void Option(StackPanel p, string name, string about, Func<bool> get, Action<bool> set)
        {
            var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5), Background = Brushes.Transparent };
            var sw = new CheckBox { Style = (Style)app.Resources["Switch"], IsChecked = get(), Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(sw, name);
            System.Windows.Automation.AutomationProperties.SetHelpText(sw, about);
            bool reading = false;
            void Flip(object _, RoutedEventArgs e)
            {
                if (reading) return;
                try { set(sw.IsChecked == true); } catch (Exception ex) { Log.Error("settings page", ex); }
                s.Save();
                reading = true; sw.IsChecked = get(); reading = false;
            }
            sw.Checked += Flip; sw.Unchecked += Flip;
            DockPanel.SetDock(sw, Dock.Right); row.Children.Add(sw);
            var sub = Text(about, 11, "Dim"); sub.TextWrapping = TextWrapping.Wrap;
            var words = new StackPanel { Cursor = Cursors.Hand, Background = Brushes.Transparent, Children = { Text(name, 13, "Fg"), sub } };
            words.MouseLeftButtonUp += (_, _) => sw.IsChecked = sw.IsChecked != true;
            row.Children.Add(words);
            p.Children.Add(row);
        }
        Button Small(string label, string tip, Action act)
        {
            var b = Chip(label); b.FontSize = 12; b.Padding = new Thickness(12, 3, 12, 3); b.Margin = new Thickness(0, 0, 6, 6); b.ToolTip = tip;
            b.Click += (_, _) => act();
            return b;
        }

        var windows = Group("\uE7E8", "Windows");
        Option(windows, "Start with Windows", "Night color, auto brightness and the theme only run while the app is open.",
            App.StartsWithWindows, on => { App.SetStartup(on); s.StartAsked = true; });
        Option(windows, "Show in Start menu", "So you can find it by searching in Windows.",
            App.InStartMenu, on => { App.SetInStartMenu(on); s.MenuAsked = true; });
        var trayHint = Text("To keep the icon in view, drag it from the ^ arrow by the clock onto the taskbar. Windows only lets you do that yourself.", 11, "Dim"); trayHint.TextWrapping = TextWrapping.Wrap; trayHint.Margin = new Thickness(0, 6, 0, 6);
        windows.Children.Add(trayHint);


        if (About.ProjectUrl != "")
        {
            var updates = Group("\uE896", "Updates");
            var u = app.Updater;
            updateText = Text(u.Phase != UpdatePhase.None || u.Notice != null ? UpdateTitle() : u.NewVersion != null ? $"Version {u.NewVersion} is out. You have {About.Version}." : $"You're using version {About.Version}", 12, "Fg");
            updateText.TextWrapping = TextWrapping.Wrap; updateText.Margin = new Thickness(0, 0, 0, 8);
            updates.Children.Add(updateText);
            var row = UpdateButtons();
            if (row.Children.Count == 0 && u.NewVersion != null && u.Phase == UpdatePhase.None)   // put away with "Not now"
                row.Children.Add(Small($"Update to {u.NewVersion}", "Downloads it from GitHub, then closes and reopens the app. Your settings stay.", () => _ = u.Install()));
            else if (row.Children.Count == 0 && u.Phase is UpdatePhase.None or UpdatePhase.Latest)
                row.Children.Add(Small("Check for updates", "Asks GitHub for the newest version", () => _ = u.Check(asked: true)));
            if (row.Children.Count > 0) updates.Children.Add(row);
            Option(updates, "Check every day", "Asks GitHub for the newest version. Nothing downloads until you say so.",
                () => s.UpdateCheck, on => s.UpdateCheck = on);
        }

        var place = Group("\uE81D", "Location");
        var hint = Text((s.ZipNear != "" ? $"Not listed, using nearby {s.ZipNear}. " : s.Zip == "" && s.Latitude != null ? "Using this PC's location. " : "") + "Used for sunrise and sunset, and stays on this PC.", 11, "Dim");
        hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 0, 0, 6);
        var box = new TextBox { Text = s.Zip, Width = 80, MaxLength = 10, FontSize = 12, Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(8, 0, 8, 0), Background = Res("ChipBg"), Foreground = Res("Fg"), CaretBrush = Res("Fg"), BorderBrush = Res("TrackBg"), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(box, "ZIP code");
        void SaveZip()
        {
            if (ZipCodes.TryFind(box.Text, out var zip, out var a, out var o, out var near)) { SetLocation(a, o, zip, near); return; }
            box.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D));
            hint.Text = "That isn't a US ZIP code. Type the 5 digits.";
        }
        var save = Small("Save", "Uses this ZIP code from now on", SaveZip); save.Margin = new Thickness(0); save.Visibility = Visibility.Collapsed;
        box.TextChanged += (_, _) => save.Visibility = box.Text.Trim() != s.Zip ? Visibility.Visible : Visibility.Collapsed;
        box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SaveZip(); } };
        var zl = Text("ZIP code", 13, "Fg"); zl.VerticalAlignment = VerticalAlignment.Center;
        place.Children.Add(hint);
        place.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 4), Children = { zl, box, save } });

        var help = Group("\uE897", "Help");
        var key = Text("Screens too dark to read? Press Ctrl + Alt + Home to turn off extra dimming.", 11, "Dim"); key.TextWrapping = TextWrapping.Wrap; key.Margin = new Thickness(0, 0, 0, 8);
        help.Children.Add(key);
        var links = new WrapPanel { Margin = new Thickness(0, 0, 0, -6) };
        if (About.ProjectUrl != "") links.Children.Add(Small("Website", "Opens the project's page in your browser", () => About.Open(About.ProjectUrl)));
        links.Children.Add(Small("Open log folder", "The app's settings and its log, for working out problems", App.OpenLogs));
        links.Children.Add(Small("Quit", "Closes the app. Night color, auto brightness and the theme stop until it's opened again.", () => app.Quit("Quit in the settings")));
        help.Children.Add(links);
    }

    static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    static bool TryLocation(string t, out double lat, out double lon)
    {
        lat = lon = 0;
        var p = t.Split(',', StringSplitOptions.TrimEntries);
        return p.Length == 2 && double.TryParse(p[0], System.Globalization.NumberStyles.Float, Inv, out lat) && double.TryParse(p[1], System.Globalization.NumberStyles.Float, Inv, out lon)
            && Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180;
    }

    void SetLocation(double lat, double lon, string zip = "", string near = "")
    {
        var s = app.Settings;
        s.Latitude = Math.Round(lat, 2); s.Longitude = Math.Round(lon, 2); s.Zip = zip; s.ZipNear = near; s.Save();   // ~1 km is plenty for sun times
        Log.Write("location set");
        app.Night.Update(force: true); app.Auto.Update(); app.Theme.Repair();
        Rebuild();
    }

    /// <summary>Shown until a location is set: sun times drive night color, auto brightness and the theme.</summary>
    FrameworkElement LocationCard()
    {
        var p = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        head.Children.Add(Icon("\uE81D"));
        var ht = Text("What's your ZIP code?", 13, "Fg"); ht.FontWeight = FontWeights.SemiBold; head.Children.Add(ht);
        p.Children.Add(head);
        var why = Text("Night color, auto brightness and the day/night theme follow sunrise and sunset where you are. Your ZIP stays on this PC: it's looked up in a list inside the app.", 12, "Dim");
        why.TextWrapping = TextWrapping.Wrap; why.Margin = new Thickness(0, 0, 0, 8);
        p.Children.Add(why);

        var status = Text("", 12, "Dim"); status.TextWrapping = TextWrapping.Wrap; status.Visibility = Visibility.Collapsed;
        var box = new TextBox { Width = 90, MaxLength = 10, FontSize = 12, Padding = new Thickness(6, 3, 6, 3), Margin = new Thickness(0, 0, 8, 6), Background = Res("ChipBg"), Foreground = Res("Fg"), CaretBrush = Res("Fg"), BorderBrush = Res("TrackBg"), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(box, "Your ZIP code");
        var hint = Text("ZIP code", 11, "Dim"); hint.IsHitTestVisible = false; hint.Margin = new Thickness(8, 0, 0, 6); hint.VerticalAlignment = VerticalAlignment.Center;
        box.TextChanged += (_, _) => hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed;
        void Save()
        {
            if (ZipCodes.TryFind(box.Text, out var zip, out var a, out var o, out var near)) SetLocation(a, o, zip, near);
            else { box.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D)); status.Text = "That isn't a US ZIP code. Type the 5 digits."; status.Visibility = Visibility.Visible; }
        }
        box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Save(); } };
        var save = Chip("Save"); save.FontSize = 12; save.Padding = new Thickness(12, 3, 12, 3); save.Margin = new Thickness(0, 0, 0, 6); save.Click += (_, _) => Save();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { new Grid { Children = { box, hint } }, save } };
        p.Children.Add(row);

        var settingsChip = Chip("Location settings"); settingsChip.FontSize = 12; settingsChip.Padding = new Thickness(10, 3, 10, 3); settingsChip.Margin = new Thickness(0, 0, 6, 6);
        settingsChip.Visibility = Visibility.Collapsed;
        settingsChip.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:privacy-location") { UseShellExecute = true });
        var find = Chip("Use this PC's location"); find.FontSize = 12; find.Padding = new Thickness(10, 3, 10, 3); find.Margin = new Thickness(0, 0, 6, 6);
        find.ToolTip = "Asks Windows, which may look it up online through Microsoft. Location has to be turned on for desktop apps.";
        find.Click += async (_, _) =>
        {
            find.IsEnabled = false; status.Text = "Asking Windows…"; status.Visibility = Visibility.Visible;
            var r = await Task.Run(PcLocation);
            find.IsEnabled = true;
            if (r is var (a, o)) { SetLocation(a, o, ZipCodes.Nearest(a, o)); return; }
            status.Text = "Windows didn't give a location. Location is probably off, or not allowed for desktop apps. Turn it on in Location settings, then try again.";
            settingsChip.Visibility = Visibility.Visible;
        };
        // One thing to fill in; the other way in only shows for people who need it.
        find.Visibility = Visibility.Collapsed;
        var abroad = Chip("Not in the US?"); abroad.FontSize = 11; abroad.Foreground = Res("Dim"); abroad.Background = Brushes.Transparent; abroad.Padding = new Thickness(0, 1, 6, 1); abroad.Margin = new Thickness(0); abroad.HorizontalAlignment = HorizontalAlignment.Left;
        abroad.Click += (_, _) => { abroad.Visibility = Visibility.Collapsed; find.Visibility = Visibility.Visible; };
        p.Children.Add(abroad);
        p.Children.Add(new WrapPanel { Children = { find, settingsChip } });
        p.Children.Add(status);
        return Card(p, 14);
    }

    /// <summary>Windows location through the built-in Windows PowerShell (no extra parts needed); null if off or denied.</summary>
    static (double, double)? PcLocation()
    {
        try
        {
            var psi = new System.Diagnostics.ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -Command \"Add-Type -AssemblyName System.Device; $w=New-Object System.Device.Location.GeoCoordinateWatcher; [void]$w.TryStart($false,[TimeSpan]::FromSeconds(10)); " +
                "for($i=0;$i -lt 20 -and $w.Position.Location.IsUnknown -and $w.Permission -ne 'Denied';$i++){Start-Sleep -Milliseconds 500}; $c=$w.Position.Location; " +
                "if(-not $c.IsUnknown){[string]::Format([Globalization.CultureInfo]::InvariantCulture,'{0},{1}',$c.Latitude,$c.Longitude)}\"")
            { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            using var p = System.Diagnostics.Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit(15000);
            return TryLocation(o, out var a, out var b) ? (a, b) : null;
        }
        catch (Exception ex) { Log.Error("location", ex); return null; }
    }

    /// <summary>Shown on a new PC: everything here only works while the app is running.</summary>
    FrameworkElement StartCard() => AskCard("\uE7E8", "Start with Windows?",
        "Night color, auto brightness and the theme only run while Brightness Panel is open. Put the app where you want to keep it first; you can change this later in Settings.",
        yes => { if (yes) App.MakeStartupLink(); app.Settings.StartAsked = true; });

    /// <summary>Asked after the startup question, so there's only one at a time.</summary>
    FrameworkElement MenuCard() => AskCard("\uE721", "Add to the Start menu?",
        "Then you can find Brightness Panel by searching in Windows. You can change this later in Settings.",
        yes => { if (yes) App.MakeMenuLink(); app.Settings.MenuAsked = true; });

    /// <summary>A yes/no question at the top of the panel.</summary>
    FrameworkElement AskCard(string glyph, string question, string reason, Action<bool> answer)
    {
        var p = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        head.Children.Add(Icon(glyph));
        var ht = Text(question, 13, "Fg"); ht.FontWeight = FontWeights.SemiBold; head.Children.Add(ht);
        p.Children.Add(head);
        var why = Text(reason, 12, "Dim");
        why.TextWrapping = TextWrapping.Wrap; why.Margin = new Thickness(0, 0, 0, 8);
        p.Children.Add(why);
        var row = new WrapPanel();
        foreach (var (label, yes) in new[] { ("Yes", true), ("Not now", false) })
        {
            var b = Chip(label); b.FontSize = 12; b.Padding = new Thickness(12, 3, 12, 3); b.Margin = new Thickness(0, 0, 6, 6);
            if (yes) Selected(b);
            b.Click += (_, _) => { answer(yes); app.Settings.Save(); Rebuild(); };
            row.Children.Add(b);
        }
        p.Children.Add(row);
        return Card(p, 14);
    }

    TextBlock? updateText;

    string UpdateTitle() => app.Updater.Phase switch
    {
        UpdatePhase.Checking => "Checking for updates…",
        UpdatePhase.Latest => $"You have the latest version ({About.Version})",
        UpdatePhase.Available => $"Version {app.Updater.NewVersion} is out",
        UpdatePhase.Downloading => $"Downloading version {app.Updater.NewVersion}… {app.Updater.Percent}%",
        UpdatePhase.Restarting => "Opening the new version…",
        UpdatePhase.Failed => app.Updater.Error,
        _ => app.Updater.Notice ?? "",
    };

    /// <summary>A new version, how getting it is going, or what checking for one came to.</summary>
    FrameworkElement UpdateCard()
    {
        var u = app.Updater;
        var p = new StackPanel();
        var head = new DockPanel();
        head.Children.Add(Icon(u.Phase == UpdatePhase.Failed ? "\uE7BA" : u.Phase is UpdatePhase.Latest or UpdatePhase.None ? "\uE73E" : "\uE896"));
        updateText = Text(UpdateTitle(), 13, "Fg"); updateText.FontWeight = FontWeights.SemiBold; updateText.TextWrapping = TextWrapping.Wrap;
        head.Children.Add(updateText);
        p.Children.Add(head);
        var row = UpdateButtons();
        row.Margin = new Thickness(0, 8, 0, -6);
        if (row.Children.Count > 0) p.Children.Add(row);
        return Card(p, 14);
    }

    /// <summary>What can be done about an update right now; empty if nothing.</summary>
    WrapPanel UpdateButtons()
    {
        var u = app.Updater;
        var row = new WrapPanel();
        void Add(string label, string tip, Action act, bool main = false)
        {
            var b = Chip(label); b.FontSize = 12; b.Padding = new Thickness(12, 3, 12, 3); b.Margin = new Thickness(0, 0, 6, 6); b.ToolTip = tip;
            if (main) Selected(b);
            b.Click += (_, _) => act();
            row.Children.Add(b);
        }
        if (u.Phase is UpdatePhase.Available or UpdatePhase.Failed && u.NewVersion != null)
        {
            Add(u.Phase == UpdatePhase.Failed ? "Try again" : $"Update to {u.NewVersion}", "Downloads it from GitHub, then closes and reopens the app. Your settings stay.", () => _ = u.Install(), main: true);
            Add("What's new", "Opens the release page in your browser", u.OpenPage);
            Add("Not now", "Hides this until the app is next opened. It stays in Settings.", u.NotNow);
        }
        else if (u.Phase == UpdatePhase.Failed)
            Add("Try again", "Checks for updates again", () => _ = u.Check(asked: true), main: true);
        return row;
    }

    /// <summary>Shown when Windows refuses a graphics-card color change.</summary>
    FrameworkElement GammaCard()
    {
        var p = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        head.Children.Add(Icon("\uE7BA"));
        var ht = Text("Windows blocked a color change", 13, "Fg"); ht.FontWeight = FontWeights.SemiBold; head.Children.Add(ht);
        p.Children.Add(head);
        bool full = Gamma.FullRange;
        var msg = Text(full
            ? "Night color through the graphics card (or Gamma dimming) was refused even though the full range is allowed. Sign out and back in if you just allowed it. With HDR on, Windows ignores these changes; use Monitor for night color instead."
            : "Windows only lets apps change the graphics card's colors a little, so night color is milder than you set it (and Gamma dimming less dark). Allowing the full range is a one-time setting for this PC (f.lux uses the same one) and needs admin approval.", 12, "Dim");
        msg.TextWrapping = TextWrapping.Wrap; msg.Margin = new Thickness(0, 0, 0, 8);
        p.Children.Add(msg);
        var status = Text("", 12, "Dim"); status.TextWrapping = TextWrapping.Wrap; status.Visibility = Visibility.Collapsed;
        if (!full)
        {
            var allow = Chip("Allow full range"); allow.FontSize = 12; allow.Padding = new Thickness(12, 3, 12, 3); allow.Margin = new Thickness(0, 0, 0, 6);
            Selected(allow);
            allow.Click += async (_, _) =>
            {
                naming = true;   // keep the panel open behind the admin prompt
                bool ok = await Task.Run(Gamma.AllowFullRange);
                naming = false;
                app.Night.Update(force: true); app.Dimmer.ReapplyAll();
                if (app.Dimmer.GammaRefused)
                {
                    status.Text = ok ? "Allowed. Windows may need you to sign out and back in before it takes effect." : "Not changed (the admin prompt was cancelled or failed).";
                    status.Visibility = Visibility.Visible;
                }
            };
            p.Children.Add(new WrapPanel { Children = { allow } });
        }
        p.Children.Add(status);
        return Card(p, 14);
    }

    /// <summary>Rounded panel that groups one part of the flyout.</summary>
    Border Card(UIElement content, double pad) => new()
    {
        Background = Res("Card"), BorderBrush = Res("CardEdge"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
        Padding = new Thickness(pad, pad - 2, pad, pad - 2), Margin = new Thickness(0, 0, 0, 10), Child = content,
    };

    static TextBlock Icon(string glyph)
    {
        var t = Text(glyph, 14, "Dim");
        t.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 1, 10, 0);
        DockPanel.SetDock(t, Dock.Left);
        return t;
    }

    void Selected(Button b) { b.Tag = "on"; b.SetResourceReference(BackgroundProperty, "Accent"); b.SetResourceReference(ForegroundProperty, "OnAccent"); }

    void SetNight(bool on)
    {
        app.Settings.NightOn = on; app.Settings.Save();
        if (!on) app.Night.Release();
        app.Night.Update(force: true);
    }

    void SetAuto(bool on, List<MonitorWorker> ws)
    {
        var s = app.Settings;
        if (on)
            foreach (var w in ws.Where(w => w.Value != MonitorWorker.Unknown))
            {
                // First time: today's level becomes Day, a third of it Night.
                int day = Math.Max(30, s.PresetBack != null && s.PresetBack.Values.TryGetValue(w.Key, out var usual) ? usual : w.Value);
                s.AutoDay.TryAdd(w.Key, day);
                s.AutoNight.TryAdd(w.Key, (int)Math.Round(day * .35));
            }
        s.AutoOn = on; s.Save();
        if (on) app.Auto.Resume();
    }

    void SetTheme(bool on)
    {
        app.Settings.ThemeOn = on; app.Settings.Save();
        if (on) app.Theme.Repair(); else app.Theme.Off();
    }

    /// <summary>A line of text with a small button after it.</summary>
    StackPanel LineWith(string text, string button, string name, string tip, Action act)
    {
        var t = Text(text, 12, "Dim"); t.VerticalAlignment = VerticalAlignment.Center;
        var b = Chip(button); b.FontSize = 11; b.Padding = new Thickness(8, 2, 8, 2); b.Margin = new Thickness(8, 0, 0, 0); b.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += (_, _) => act();
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { t, b } };
    }

    /// <summary>At the top of a section that's switched off, so its settings don't look like they're doing something.</summary>
    FrameworkElement OffNote(Action turnOn)
    {
        var b = Chip("Turn on"); b.FontSize = 12; b.Padding = new Thickness(12, 3, 12, 3); b.Margin = new Thickness(8, 0, 0, 0); b.VerticalAlignment = VerticalAlignment.Center;
        Selected(b);
        b.Click += (_, _) => turnOn();
        DockPanel.SetDock(b, Dock.Right);
        var t = Text("This is off, so nothing here is in use.", 12, "Fg"); t.TextWrapping = TextWrapping.Wrap; t.VerticalAlignment = VerticalAlignment.Center;
        return new Border { Background = Res("ChipBg"), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 6, 6), Margin = new Thickness(0, 2, 0, 8), Child = new DockPanel { Children = { b, t } } };
    }

    /// <summary>A card with a clickable header (icon, title, state, chevron) that opens and closes its content. One that
    /// can be on or off has a switch next to that, apart from it, so opening a section can't switch it by accident.</summary>
    /// <param name="fade">Fade the content while it's off. False if the content does that itself.</param>
    Border Section(string glyph, string title, string? state, bool open, string tip, Action toggle, Func<FrameworkElement> content, out TextBlock? stateText,
        bool? on = null, Action<bool>? set = null, bool fade = true)
    {
        string switchName = title + ", on or off";
        void Switch(bool to)
        {
            set!(to);
            Rebuild();
            Inside<CheckBox>(body).FirstOrDefault(c => System.Windows.Automation.AutomationProperties.GetName(c) == switchName)?.Focus();   // the one just used was replaced
        }
        var head = new DockPanel { LastChildFill = true };
        // one chevron, turned: pointing right when closed, down when open
        var spin = new RotateTransform(open ? 90 : 0);
        var chevron = Text("\uE76C", 10, "Dim"); chevron.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        chevron.VerticalAlignment = VerticalAlignment.Center; chevron.Margin = new Thickness(10, 1, 0, 0);
        chevron.RenderTransformOrigin = new Point(.5, .5); chevron.RenderTransform = spin;
        DockPanel.SetDock(chevron, Dock.Right); head.Children.Add(chevron);
        stateText = null;
        if (state != null)
        {
            stateText = Text(state, 12, "Dim"); stateText.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(stateText, Dock.Right); head.Children.Add(stateText);
        }
        head.Children.Add(Icon(glyph));
        var t = Text(title, 13, "Fg"); t.FontWeight = FontWeights.SemiBold; t.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(t);
        var btn = Chip(""); btn.Content = head; btn.Background = Brushes.Transparent; btn.Margin = new Thickness(0);
        btn.Padding = new Thickness(12, 9, 12, 9); btn.HorizontalAlignment = HorizontalAlignment.Stretch; btn.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(btn, title);
        FrameworkElement top = btn;
        if (on is bool isOn)
        {
            var sw = new CheckBox { Style = (Style)app.Resources["Switch"], IsChecked = isOn, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
                ToolTip = isOn ? "On. Switch it off; its settings are kept" : "Off. Switch it on" };
            System.Windows.Automation.AutomationProperties.SetName(sw, switchName);
            void Flip(object _, RoutedEventArgs e)
            {
                if (sw.IsChecked == isOn) return;
                if (animating) { sw.IsChecked = isOn; return; }
                Switch(!isOn);
            }
            sw.Checked += Flip; sw.Unchecked += Flip;
            DockPanel.SetDock(sw, Dock.Right);
            top = new DockPanel { Children = { sw, btn } };
        }
        var panel = new StackPanel { Children = { top } };
        Border? holder = null;   // clips the content while it slides open or shut
        Border Holder()
        {
            var c = content();
            if (on == false)
            {
                if (fade) c.Opacity = .5;
                c = new StackPanel { Children = { OffNote(() => Switch(true)), c } };
            }
            c.Margin = new Thickness(12, 0, 12, 8);
            return new Border { ClipToBounds = true, Child = c };
        }
        if (open) { holder = Holder(); panel.Children.Add(holder); }
        bool isOpen = open;
        btn.Click += (_, _) =>
        {
            if (animating) return;
            toggle(); isOpen = !isOpen;
            if (!IsVisible) { Rebuild(); return; }
            if (isOpen) { holder = Holder(); holder.Height = 0; panel.Children.Add(holder); }
            var h = holder!;
            h.Child.Measure(new Size(panel.ActualWidth, double.PositiveInfinity));
            double full = h.Child.DesiredSize.Height;
            Slide(h, isOpen ? 0 : h.ActualHeight, isOpen ? full : 0, spin, isOpen ? 90 : 0, () =>
            {
                if (isOpen) h.Height = double.NaN;
                else { panel.Children.Remove(h); holder = null; }
            });
        };
        var card = Card(panel, 3); card.Padding = new Thickness(3);
        return card;
    }

    bool animating;

    /// <summary>Grows or shrinks a section's content, resizing the panel along with it (anchored by the
    /// taskbar's clock) in one move per frame so it doesn't shake.</summary>
    void Slide(Border h, double from, double to, RotateTransform spin, double angle, Action done)
    {
        animating = true;
        var hwnd = new WindowInteropHelper(this).Handle;
        var dpi = VisualTreeHelper.GetDpi(this);
        var wa = SystemParameters.WorkArea; int edge = TaskbarEdge();
        double chrome = ActualHeight - scroll.ActualHeight;                       // anything around the scroller
        double rest = scroll.ExtentHeight - h.ActualHeight;                      // everything but this section's content
        double startAngle = spin.Angle;
        SizeToContent = SizeToContent.Manual;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        const double ms = 220;
        EventHandler? tick = null;
        tick = (_, _) =>
        {
            double t = Math.Min(1, clock.Elapsed.TotalMilliseconds / ms);
            double e = 1 - Math.Pow(1 - t, 3);                                    // ease out
            double v = from + (to - from) * e;
            h.Height = v;
            spin.Angle = startAngle + (angle - startAngle) * e;
            // the window: as tall as the content wants, up to the screen limit
            double winH = chrome + Math.Min(rest + v, scroll.MaxHeight);
            var at = Corner(edge, wa, ActualWidth, winH);
            int px = (int)Math.Round(at.X * dpi.DpiScaleX), py = (int)Math.Round(at.Y * dpi.DpiScaleY);
            SetWindowPos(hwnd, IntPtr.Zero, px, py, (int)Math.Round(ActualWidth * dpi.DpiScaleX), (int)Math.Round(winH * dpi.DpiScaleY), 0x0004 | 0x0010);   // no z-order, no activate
            if (t >= 1)
            {
                System.Windows.Media.CompositionTarget.Rendering -= tick;
                done();
                SizeToContent = SizeToContent.Height;
                animating = false;
                Place();
            }
        };
        System.Windows.Media.CompositionTarget.Rendering += tick;
    }

    void NamePreset(WrapPanel chips, Button add)
    {
        naming = true;
        chips.Children.Remove(add);
        var box = new TextBox { Width = 150, FontSize = 13, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 8, 8), Background = Res("ChipBg"), Foreground = Res("Fg"), CaretBrush = Res("Fg"), BorderBrush = Res("Accent") };
        bool closed = false;
        void Finish(bool save)
        {
            if (closed) return;
            closed = true; naming = false;
            var name = box.Text.Trim();
            if (save && name != "")
            {
                app.Settings.Presets.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                var preset = new Preset { Name = name, Values = app.Workers.Values.Where(w => w.Value >= -100).ToDictionary(w => w.Key, w => w.Value) };
                foreach (var w in app.Workers.Values)
                    if (w.PictureSnapshot() is { Count: > 0 } snap) preset.Picture[w.Key] = snap.ToDictionary(p => p.Key.ToString("X2"), p => p.Value);
                app.Settings.Presets.Add(preset);
                if (name.Equals(app.Settings.ActivePreset, StringComparison.OrdinalIgnoreCase)) app.Settings.ActivePreset = name;   // still on, new spelling
                app.Settings.Save();
            }
            Rebuild();
            if (!IsActive) Hide();
        }
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Finish(true); }
            else if (e.Key == Key.Escape) { e.Handled = true; Finish(false); }
        };
        box.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(() => Finish(false));
        chips.Children.Add(box);
        box.Focus();
    }

    string PicText(Preset p, string key)
    {
        if (!p.Picture.TryGetValue(key, out var d)) return "";
        var s = "";
        if (d.TryGetValue("14", out var pre) && app.Workers.TryGetValue(key, out var w) && w.ColorPresets?.FirstOrDefault(x => x.Write == pre) is { Name: { } n }) s += $", {n}";
        if (d.TryGetValue("12", out var c)) s += $", contrast {c}";
        if (d.TryGetValue("16", out var r) && d.TryGetValue("18", out var g) && d.TryGetValue("1A", out var b)) s += $", RGB {r}/{g}/{b}";
        return s;
    }

    /// <summary>Presets are switches: on holds until it's switched off, then the monitors go back to how they
    /// were, with brightness back on the schedule if there is one.</summary>
    void TogglePreset(Preset p)
    {
        if (app.Settings.ActivePreset == p.Name) EndPreset(); else StartPreset(p);
        Rebuild();
    }

    void StartPreset(Preset p)
    {
        var s = app.Settings;
        var levels = p.All is int all ? app.Workers.Keys.ToDictionary(k => k, _ => all) : p.Values;
        // Going from one preset to another keeps how things were before the first.
        var back = s.ActivePreset != null && s.PresetBack != null ? s.PresetBack : new Preset();
        PutBack(back, k => !levels.ContainsKey(k), k => !p.Picture.ContainsKey(k));
        foreach (var k in levels.Keys) if (app.Workers.TryGetValue(k, out var w) && w.Value >= -100) back.Values.TryAdd(k, w.Value);
        foreach (var k in p.Picture.Keys)
            if (app.Workers.TryGetValue(k, out var w) && w.PictureChosen() is { Count: > 0 } pic) back.Picture.TryAdd(k, pic.ToDictionary(x => x.Key.ToString("X2"), x => x.Value));
        bool themed = back.Dark != null;
        if (p.Dark != null && !themed) ThemeSwitch.Remember(back);
        s.PresetBack = back; s.ActivePreset = p.Name;
        if (p.Dark != null) app.Theme.StartPreset();
        else if (themed) { app.Theme.EndPreset(back); back.Dark = back.DarkTaskbar = null; back.Accent = null; }
        s.Save();

        balance = null;
        foreach (var (k, v) in levels) if (app.Workers.TryGetValue(k, out var w)) SetWorker(w, v);
        foreach (var (k, pic) in p.Picture)
            if (app.Workers.TryGetValue(k, out var w))
                w.ApplyPicture(pic.ToDictionary(x => Convert.ToByte(x.Key, 16), x => x.Value));
    }

    void EndPreset()
    {
        var s = app.Settings;
        var back = s.PresetBack;
        s.ActivePreset = null; s.PresetBack = null; s.Save();
        bool schedule = s.AutoOn && s.Latitude != null;
        if (back != null) PutBack(back, _ => !schedule, _ => true);
        if (back?.Dark != null) app.Theme.EndPreset(back);
        if (s.AutoOn) app.Auto.Resume();
    }

    string PresetTip(Preset p)
    {
        var lines = p.All is int all ? new List<string> { $"All monitors  {Label(all)}" }
            : p.Values.Select(v => $"{(app.Workers.TryGetValue(v.Key, out var m) ? m.Name : v.Key)}  {Label(v.Value)}{PicText(p, v.Key)}").ToList();
        if (p.Dark is bool d) lines.Add((d ? "Dark" : "Light") + " mode" + (p.Accent is { } a ? $", {(a switch { "#0078D4" => "blue", "#E81123" => "red", _ => a })} accent color" : ""));
        else if (p.Picture.Count == 0) lines.Add("Brightness only");
        lines.Add(app.Settings.ActivePreset == p.Name ? "On. Click to switch it off and go back to how it was" : "Click to switch it on, and again to go back");
        lines.Add("Right-click to delete");
        return string.Join("\n", lines);
    }

    void PutBack(Preset back, Func<string, bool> level, Func<string, bool> picture)
    {
        balance = null;
        foreach (var (k, pic) in back.Picture)
            if (picture(k) && app.Workers.TryGetValue(k, out var w)) w.ApplyPicture(pic.ToDictionary(x => Convert.ToByte(x.Key, 16), x => x.Value), allGains: true);
        foreach (var (k, v) in back.Values)
            if (level(k) && app.Workers.TryGetValue(k, out var w)) SetWorker(w, v);
    }

    List<MonitorWorker> Active => app.Workers.Values.Where(w => w.Value >= -100 && w.State != MonState.Missing).ToList();

    void SetAll(int v)
    {
        var known = Active;
        if (known.Count == 0) return;
        if (balance == null || known.Any(w => !balance.ContainsKey(w.Key)))
        {
            balance = known.ToDictionary(w => w.Key, w => w.Value);
            balanceAt = (int)Math.Round(known.Average(w => w.Value));
        }
        allValue = v;
        settingAll = true;
        // Scale toward 0 or 100 so every monitor reaches both ends but keeps its relative level between.
        foreach (var w in known)
        {
            double b = balance[w.Key];
            double t = v < 0 ? v
                     : balance.Values.Any(x => x < 0) ? b + (v - balanceAt)
                     : v <= balanceAt ? (balanceAt == 0 ? b : b * v / balanceAt)
                                      : b + (100 - b) * (v - balanceAt) / (100.0 - balanceAt);
            expected[w.Key] = Math.Clamp((int)Math.Round(t), -100, 100);
            SetWorker(w, expected[w.Key]);
        }
        settingAll = false;
    }

    void SyncAll()
    {
        if (all == null || settingAll || all.Slider.IsMouseCaptureWithin) return;
        var known = Active;
        if (known.Count == 0) { all.Percent.Text = "–"; return; }
        // Forget the balance if something else (monitor buttons, another app) changed the levels.
        if (balance != null && known.Any(w => !expected.TryGetValue(w.Key, out var x) || Math.Abs(x - w.Value) > 2)) balance = null;
        Put(all, balance != null ? allValue : (int)Math.Round(known.Average(w => w.Value)));
    }

    public void UpdateRow(MonitorWorker w)
    {
        if (!rows.TryGetValue(w.Key, out var r)) return;
        if (w.Value == MonitorWorker.Unknown) r.Percent.Text = "–";
        else if (!r.Slider.IsMouseCaptureWithin) Put(r, w.Value);
        var info = ControlInfo.Describe(app.Settings.Method, w.Value, w.Software, Ddc.IsLaptop(w.Key), w.NoContrast, w.Silent);
        r.Status.Text = w.State switch { MonState.Missing => "Off or disconnected", MonState.Connecting => "Connecting…", _ => info.Short };
        ((FrameworkElement)r.Status.Parent).ToolTip = w.State == MonState.Ready ? info.Tip : null;
        r.Root.Opacity = w.State == MonState.Missing ? .45 : 1;
        r.Slider.IsEnabled = w.State != MonState.Missing;   // while connecting it still works: the value is queued
        SyncAll();

        var pic = w.Picture;
        foreach (var (code, _) in MonitorWorker.PictureCodes)
        {
            if (!pics.TryGetValue((w.Key, code), out var p)) continue;
            if (pic.TryGetValue(code, out var v))
            {
                p.Slider.IsEnabled = w.State != MonState.Missing && !(w.GainsLocked && code != Ddc.Contrast);
                p.Slider.Opacity = p.Slider.IsEnabled ? 1 : .35;
                if (!p.Slider.IsMouseCaptureWithin)
                {
                    syncing = true; p.Slider.Maximum = v.Max; p.Slider.Value = v.Cur; syncing = false;
                    p.Value.Text = w.GainsLocked && code != Ddc.Contrast ? "–" : v.Cur.ToString();
                }
            }
            else { p.Slider.IsEnabled = false; p.Value.Text = w.PictureTried ? "n/a" : "–"; }
            p.Value.ToolTip = p.Value.Text == "n/a" ? "The monitor didn't report this one. Reopen the panel to ask again." : null;
        }
        if (presetChips.TryGetValue(w.Key, out var chipList))
        {
            int? cur = pic.TryGetValue(MonitorWorker.PresetCode, out var pc) ? pc.Cur : null;
            foreach (var (b, read) in chipList)
            {
                bool on = read == cur;
                if (on) Selected(b);
                else { b.Tag = null; b.SetResourceReference(BackgroundProperty, "ChipBg"); b.SetResourceReference(ForegroundProperty, "Fg"); }
            }
        }
        if (reverts.TryGetValue(w.Key, out var rv))
        {
            rv.Locked.Text = w.GainsIgnored ? "This monitor ignored that. Red, green and blue may only work in the User or Custom color mode in its own menu."
                : "This monitor only lets red, green and blue change in Custom.";
            rv.Locked.Visibility = w.GainsLocked ? Visibility.Visible : Visibility.Collapsed;
            bool changed = w.PictureChanged;
            rv.Button.IsEnabled = changed; rv.Button.Opacity = changed ? 1 : .4;
            rv.About.Text = OriginalText(w, changed);
            rv.Button.Visibility = rv.About.Visibility = rv.About.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>What "Restore original" goes back to, and when that was saved.</summary>
    string OriginalText(MonitorWorker w, bool changed)
    {
        if (!app.Settings.Originals.TryGetValue(w.Key, out var o)) return "";
        var parts = new List<string>();
        int? V(byte code) => o.Values.TryGetValue(code.ToString("X2"), out var v) ? v : null;
        if (V(Ddc.Contrast) is int c) parts.Add($"contrast {c}");
        string? preset = V(MonitorWorker.PresetCode) is int p ? w.ColorPresets?.FirstOrDefault(x => x.Read == p).Name : null;
        if (preset != null) parts.Add($"{preset} color");
        else if (w.ColorPresets != null && V(MonitorWorker.PresetCode) != null) parts.Add("color preset not known until you've tried it above");
        if ((preset == null && w.ColorPresets == null || preset == MonitorWorker.CustomPreset) && V(0x16) is int r && V(0x18) is int g && V(0x1A) is int b) parts.Add($"RGB {r}/{g}/{b}");
        if (parts.Count == 0) return "";
        return $"Original: {string.Join(", ", parts)}\nSaved {o.Saved:MMM d, yyyy}{(changed ? "" : ". That's how it is now.")}";
    }

    bool ownLate;   // auto brightness's own Late times were asked for, even if they're still the same
    Button? resumeBtn;
    TextBlock? nightState, autoState;
    TextBlock? autoStatus;
    System.Windows.Shapes.Ellipse? nowDot;
    const double GraphW = 300, GraphH = 64;
    double graphLo;   // brightness at the graph's bottom edge (0, or lower if a level uses extra dimming)
    double GraphY(double v) => (1 - (v - graphLo) / (100 - graphLo)) * GraphH;

    static string ClockText(int minutes) => DateTime.Today.AddMinutes(minutes).ToString("t");

    /// <summary>Reads a time however it's typed: 10:00 PM, 10pm, 22:00, 2200 or 22.</summary>
    static bool TryClock(string text, out int minutes)
    {
        minutes = 0;
        var t = text.Trim();
        if (t.Length is > 0 and <= 4 && t.All(char.IsAsciiDigit))
        {
            int n = int.Parse(t), h = t.Length <= 2 ? n : n / 100, m = t.Length <= 2 ? 0 : n % 100;
            minutes = h * 60 + m;
            return h < 24 && m < 60;
        }
        if (!DateTime.TryParse(t, System.Globalization.CultureInfo.CurrentCulture, System.Globalization.DateTimeStyles.NoCurrentDateDefault, out var d) || d.Date != DateTime.MinValue) return false;
        minutes = d.Hour * 60 + d.Minute;
        return true;
    }

    string AutoStateText()
    {
        var s = app.Settings;
        return !s.AutoOn ? "Off" : app.Auto.Paused ? "Paused" : "On";
    }

    /// <summary>Where the day is, in words.</summary>
    string Phase(DateTime t)
    {
        var a = app.Auto; var keys = app.Workers.Keys.ToList();
        int now = keys.Sum(k => a.Value(k, t)), soon = keys.Sum(k => a.Value(k, t.AddMinutes(5)));
        if (a.LateAmount(t) >= .99) return "Late";
        if (soon > now) return "brightening";
        if (soon < now) return a.LateAmount(t) > 0 ? "going to Late" : "dimming";
        return a.Level(t) >= .995 ? "Day" : "Evening";
    }

    string AutoStatusText()
    {
        var s = app.Settings;
        if (s.Latitude == null) return "Set your location in Settings first.";
        var t = DateTime.Now;
        var now = string.Join(" · ", app.Workers.Values.OrderBy(w => w.Name).Select(w => $"{w.Name} {Label(app.Auto.Value(w.Key, t))}"));
        var line = $"Now {now} ({Phase(t)})";
        if (s.AutoOn && s.ActivePreset is { } name) line += $"\nPaused while the preset “{name}” is on.";
        else if (s.AutoOn && app.Auto.PausedUntil is { } p && app.Auto.Paused) line += $"\nPaused because brightness was changed by hand, until {p:t}.";
        return line;
    }

    public void UpdateAuto()
    {
        if (autoState != null) autoState.Text = AutoStateText();
        if (autoStatus != null) autoStatus.Text = AutoStatusText();
        if (resumeBtn != null) resumeBtn.Visibility = app.Settings.AutoOn && app.Auto.Paused ? Visibility.Visible : Visibility.Collapsed;
        if (nowDot != null)
        {
            var n = DateTime.Now;
            System.Windows.Controls.Canvas.SetLeft(nowDot, (n.Hour * 60 + n.Minute) / 1440.0 * GraphW - 4);
            if (app.Workers.Keys.OrderBy(k => app.Workers[k].Name).FirstOrDefault() is { } k0) System.Windows.Controls.Canvas.SetTop(nowDot, GraphY(app.Auto.Value(k0, n)) - 4);
        }
    }

    FrameworkElement AutoBlock(List<MonitorWorker> ws)
    {
        var s = app.Settings;
        var block = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

        resumeBtn = Chip("Resume"); resumeBtn.FontSize = 12; resumeBtn.Padding = new Thickness(12, 3, 12, 3); resumeBtn.Margin = new Thickness(0, 0, 6, 6);
        resumeBtn.ToolTip = "Follow the sun again now";
        resumeBtn.Click += (_, _) => { if (s.ActivePreset != null) { EndPreset(); Rebuild(); } else app.Auto.Resume(); };
        block.Children.Add(new WrapPanel { Children = { resumeBtn } });

        autoStatus = Text("", 12, "Dim"); autoStatus.TextWrapping = TextWrapping.Wrap; autoStatus.Margin = new Thickness(0, 0, 0, 6);
        block.Children.Add(autoStatus);

        // Today: each monitor's brightness from midnight to midnight.
        var day0 = DateTime.Today;
        var keys = ws.Select(w => w.Key).ToList();
        var vals = keys.ToDictionary(k => k, _ => new double[1441]);
        double[] el = new double[1441], level = new double[1441], late = new double[1441];
        double levelFor = double.NaN;   // the "Day by" setting that level was worked out with
        void Work()
        {
            if (levelFor != s.AutoFullFrac)
            {
                levelFor = s.AutoFullFrac;
                for (int m = 0; m <= 1440; m++) { var t = day0.AddMinutes(m); level[m] = app.Auto.Level(t); late[m] = app.Auto.LateAmount(t); }
            }
            foreach (var k in keys) for (int m = 0; m <= 1440; m++) vals[k][m] = app.Auto.Value(k, level[m], late[m]);
            graphLo = Math.Min(0, keys.Count == 0 ? 0 : keys.Min(k => vals[k].Min()));
        }
        Work();
        for (int m = 0; m <= 1440; m++)
        {
            var t = day0.AddMinutes(m);
            el[m] = s.Latitude is double la && s.Longitude is double lo ? NightColor.SunElevation(t.ToUniversalTime(), la, lo) : 0;
        }
        static double X(int m) => m / 1440.0 * GraphW;
        string Clock(int m) => day0.AddMinutes(m).ToString("t");
        // Sunrise/sunset: the sun's top edge at the horizon (-0.83°, with refraction).
        int? sunUp = null, sunDown = null;
        for (int m = 1; m <= 1440; m++)
        {
            if (sunUp == null && el[m - 1] < -0.833 && el[m] >= -0.833) sunUp = m;
            if (el[m - 1] >= -0.833 && el[m] < -0.833) sunDown = m;
        }

        var canvas = new System.Windows.Controls.Canvas { Width = GraphW, Height = GraphH, Margin = new Thickness(0, 2, 0, 2), HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = false, Background = Brushes.Transparent };
        System.Windows.Shapes.Line VLine(double x, double opacity, bool dashed)
        {
            var l = new System.Windows.Shapes.Line { X1 = x, X2 = x, Y1 = 0, Y2 = GraphH, Stroke = Res(dashed ? "Dim" : "TrackBg"), StrokeThickness = 1, Opacity = opacity, IsHitTestVisible = false };
            if (dashed) l.StrokeDashArray = new DoubleCollection { 3, 3 };
            return l;
        }
        foreach (var y in new[] { 0.0, GraphH }) canvas.Children.Add(new System.Windows.Shapes.Line { X1 = 0, X2 = GraphW, Y1 = y, Y2 = y, Stroke = Res("TrackBg"), StrokeThickness = 1, Opacity = .6, IsHitTestVisible = false });
        foreach (var h in new[] { 6, 12, 18 }) canvas.Children.Add(VLine(X(h * 60), .45, false));
        foreach (var m in new[] { sunUp, sunDown }) if (m is int mm) canvas.Children.Add(VLine(X(mm), .8, true));
        // one line per monitor: orange, a lighter gold, then colors that are easy to tell apart
        var colors = new[] { Color.FromRgb(0xF0, 0x9A, 0x3E), Color.FromRgb(0xF5, 0xC8, 0x6A), Color.FromRgb(0xE0, 0x6C, 0x5A), Color.FromRgb(0x4C, 0x9A, 0xE8), Color.FromRgb(0x4F, 0xB0, 0x7A), Color.FromRgb(0xA9, 0x7B, 0xD6) };
        var lines = new Dictionary<string, System.Windows.Shapes.Polyline>();
        void Curve(string k)
        {
            var points = new PointCollection(361);
            for (int m = 0; m <= 1440; m += 4) points.Add(new Point(X(m), GraphY(vals[k][m])));
            lines[k].Points = points;
        }
        for (int i = keys.Count - 1; i >= 0; i--)
        {
            var line = new System.Windows.Shapes.Polyline { StrokeThickness = 2, Stroke = new SolidColorBrush(colors[i % colors.Length]), IsHitTestVisible = false };
            lines[keys[i]] = line; Curve(keys[i]);
            canvas.Children.Add(line);
        }
        nowDot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = Res("Fg"), IsHitTestVisible = false };
        canvas.Children.Add(nowDot);
        var cursor = VLine(0, .9, false); cursor.Stroke = Res("Fg"); cursor.Visibility = Visibility.Collapsed; canvas.Children.Add(cursor);

        // Sunrise and sunset times above the dashed lines.
        var top = new System.Windows.Controls.Canvas { Width = GraphW, Height = 14, HorizontalAlignment = HorizontalAlignment.Left };
        void Place(System.Windows.Controls.Canvas c, string txt, double x, double w)
        {
            var t = Text(txt, 10, "Dim"); t.Width = w; t.TextAlignment = TextAlignment.Center;
            System.Windows.Controls.Canvas.SetLeft(t, Math.Clamp(x - w / 2, -14, GraphW - w + 14));
            c.Children.Add(t);
        }
        if (sunUp is int r0) Place(top, "sunrise " + Clock(r0), X(r0), 96);
        if (sunDown is int s0) Place(top, "sunset " + Clock(s0), X(s0), 96);

        // Hour labels under the graph.
        var axis = new System.Windows.Controls.Canvas { Width = GraphW, Height = 14, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var (h, txt) in new[] { (0, "12 AM"), (6, "6 AM"), (12, "noon"), (18, "6 PM"), (24, "12 AM") }) Place(axis, txt, X(h * 60), 44);

        // The day in one line: when it brightens and reaches Day, when it's back to Evening, and Late.
        string Summary()
        {
            if (s.Latitude == null) return "";
            var lv = level;
            int up = Array.FindIndex(lv, v => v > .005), full = Array.FindIndex(lv, v => v >= .995);
            int fullEnd = Array.FindLastIndex(lv, v => v >= .995), down = Array.FindLastIndex(lv, v => v > .005);
            string Hm12(int m) => day0.AddMinutes(m).ToString("t");
            var summary = up < 0 ? "The sun stays too low today: Evening all day."
                : $"Brightens {Clock(up)} – {Clock(full)} · Day until {Clock(fullEnd)} · Evening by {Clock(down + 1)}";
            return summary + $" · Late {Hm12(app.Auto.LateFrom)} – {Hm12(app.Auto.LateTo)}";
        }
        string summary = Summary();
        // Two lines tall whatever it says, so hovering doesn't resize the panel (which made the graph jump).
        var info = Text(summary, 11, "Dim"); info.TextWrapping = TextWrapping.Wrap; info.Margin = new Thickness(34, 2, 0, 6); info.Width = GraphW;
        info.Height = 2 * 11 * 1.34; info.TextTrimming = TextTrimming.CharacterEllipsis;
        canvas.MouseMove += (_, e) =>
        {
            int m = (int)Math.Clamp(e.GetPosition(canvas).X / GraphW * 1440, 0, 1440);
            cursor.X1 = cursor.X2 = X(m); cursor.Visibility = Visibility.Visible;
            var t = day0.AddMinutes(m);
            var levels = string.Join(" · ", ws.OrderBy(w => w.Name).Select(w => $"{w.Name} {Label((int)Math.Round(vals[w.Key][m]))}"));
            info.Text = $"{Clock(m)}: {levels} ({Phase(t)})";
            info.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
        };
        canvas.MouseLeave += (_, _) =>
        {
            cursor.Visibility = Visibility.Collapsed;
            info.Text = summary; info.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
        };

        top.Margin = new Thickness(34, 0, 0, 0);
        block.Children.Add(top);
        var graphRow = new StackPanel { Orientation = Orientation.Horizontal };
        var yLabels = new Grid { Width = 34, Height = GraphH };
        var dl = Text("100%", 10, "Dim"); dl.VerticalAlignment = VerticalAlignment.Top; var nl = Text(graphLo < 0 ? Label((int)graphLo) : "0", 10, "Dim"); nl.VerticalAlignment = VerticalAlignment.Bottom;
        yLabels.Children.Add(dl); yLabels.Children.Add(nl);
        graphRow.Children.Add(yLabels); graphRow.Children.Add(canvas);
        block.Children.Add(graphRow);
        axis.Margin = new Thickness(34, 0, 0, 0);
        block.Children.Add(axis);
        block.Children.Add(info);

        // A slider moved: the lines, the dot and the times follow it, once per frame however fast it goes.
        bool drawing = false;
        void Redraw()
        {
            if (drawing) return;
            drawing = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () =>
            {
                drawing = false;
                Work();
                foreach (var k in keys) Curve(k);
                nl.Text = graphLo < 0 ? Label((int)graphLo) : "0";
                info.Text = summary = Summary();
                UpdateAuto();
            });
        }

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
        int row = 0;
        Slider Row(string name, string tip, double min, double max, double val, Func<double, string> show, Action<double> set)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            var label = Text(name, 13, "Fg"); label.VerticalAlignment = VerticalAlignment.Center; label.ToolTip = tip;
            var value = Text(show(val), 13, "Fg"); value.VerticalAlignment = VerticalAlignment.Center; value.TextAlignment = TextAlignment.Right;
            var sl = new Slider { Height = 26, Minimum = min, Maximum = max, Value = val };
            System.Windows.Automation.AutomationProperties.SetName(sl, "Auto " + name);
            sl.ValueChanged += (_, e) => { value.Text = show(e.NewValue); set(e.NewValue); s.Save(); if (s.AutoOn) app.Auto.Resume(); Redraw(); };
            sl.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => Rebuild()));   // a Late that wasn't set follows Evening, so its slider may have to move
            Grid.SetRow(label, row); Grid.SetRow(sl, row); Grid.SetRow(value, row);
            Grid.SetColumn(sl, 1); Grid.SetColumn(value, 2);
            grid.Children.Add(label); grid.Children.Add(sl); grid.Children.Add(value);
            row++;
            return sl;
        }
        void Heading(string text)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            var h = Text(text, 12, "Dim"); h.FontWeight = FontWeights.SemiBold; h.Margin = new Thickness(0, 4, 0, 0);
            Grid.SetRow(h, row); Grid.SetColumnSpan(h, 3); grid.Children.Add(h); row++;
        }
        foreach (var w in ws)
        {
            Heading(w.Name);
            Row("Day", "Brightness with the sun up", 0, 100, app.Auto.DayOf(w.Key), v => Label((int)v), v => s.AutoDay[w.Key] = (int)v);
            Row("Evening", "Brightness after dusk; below 0 uses extra dimming", -100, 100, app.Auto.EveningOf(w.Key), v => Label((int)v), v => s.AutoNight[w.Key] = (int)v);
            Row("Late", "Brightness from the Late time until morning (never brighter than Evening)", -100, 100, app.Auto.LateOf(w.Key), v => Label((int)v), v => s.AutoLate[w.Key] = (int)v);
        }
        Heading("Timing");
        // How long the sun-following part takes: Day is reached at this time today.
        string DayBy(double f)
        {
            var old = s.AutoFullFrac; s.AutoFullFrac = f;
            var t = Enumerable.Range(0, 1441).Select(m => day0.AddMinutes(m)).FirstOrDefault(x => app.Auto.Level(x) >= .995);
            s.AutoFullFrac = old;
            return t == default ? "—" : Math.Abs(f - 1) < .001 ? "noon" : t.ToString("t");
        }
        var curve = Row("Day by", "How gradual the change with the sun is: Day is reached at this time (today). All the way right is the most gradual: it peaks at noon.",
            10, 100, s.AutoFullFrac * 100, v => DayBy(Math.Round(v / 5) * 5 / 100), v => s.AutoFullFrac = Math.Round(v / 5) * 5 / 100);
        curve.TickFrequency = 5; curve.IsSnapToTickEnabled = true;
        block.Children.Add(grid);

        TextBox Box(int minutes, string name, Action<int> set)
        {
            var box = new TextBox { Text = ClockText(minutes), Width = 70, FontSize = 12, Padding = new Thickness(5, 2, 5, 2), Margin = new Thickness(6, 0, 6, 0), Background = Res("ChipBg"), Foreground = Res("Fg"), CaretBrush = Res("Fg"), BorderBrush = Res("TrackBg"), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            void Commit()
            {
                if (TryClock(box.Text, out int at))
                {
                    if (at == minutes) { box.Text = ClockText(minutes); box.BorderBrush = Res("TrackBg"); return; }
                    minutes = at; box.Text = ClockText(at); box.BorderBrush = Res("TrackBg");
                    set(at); s.Save(); if (s.AutoOn) app.Auto.Resume();
                    Dispatcher.BeginInvoke(Refresh);   // it may have been clicking something else that ended the typing: that goes first
                }
                else box.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D));
            }
            box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Commit(); } };
            box.LostKeyboardFocus += (_, _) => Commit();
            return box;
        }
        // A row like the ones above it.
        grid.RowDefinitions.Add(new RowDefinition());
        var lateName = Text("Late", 13, "Fg"); lateName.VerticalAlignment = VerticalAlignment.Center; lateName.ToolTip = "When the Late brightness is used";
        FrameworkElement times;
        bool same = app.Auto.LateFrom == s.BedtimeMin && app.Auto.LateTo == s.WakeMin;
        if (same && !ownLate) s.AutoLateFrom = s.AutoLateTo = null;   // so it follows when those times change
        if (same && !ownLate)
            times = LineWith($"{ClockText(s.BedtimeMin)} to {ClockText(s.WakeMin)}, like night color", "Change", "Change Late for auto brightness", "Use other times for brightness than for night color", () => { ownLate = true; Rebuild(); });
        else
        {
            var boxes = new WrapPanel { Margin = new Thickness(-6, 0, 0, 0) };
            boxes.Children.Add(Box(app.Auto.LateFrom, "Late from", v => { s.AutoLateTo = app.Auto.LateTo; s.AutoLateFrom = v; }));
            boxes.Children.Add(Text("to", 12, "Dim"));
            boxes.Children.Add(Box(app.Auto.LateTo, "Late until", v => { s.AutoLateFrom = app.Auto.LateFrom; s.AutoLateTo = v; }));
            foreach (var c in boxes.Children.OfType<TextBlock>()) c.VerticalAlignment = VerticalAlignment.Center;
            var follow = Chip("Like night color"); follow.FontSize = 11; follow.Padding = new Thickness(8, 2, 8, 2); follow.Margin = new Thickness(0, 0, 0, 0); follow.VerticalAlignment = VerticalAlignment.Center;
            follow.ToolTip = $"Go back to the times under Night color: {ClockText(s.BedtimeMin)} to {ClockText(s.WakeMin)}";
            follow.Click += (_, _) => { ownLate = false; s.AutoLateFrom = s.AutoLateTo = null; s.Save(); if (s.AutoOn) app.Auto.Resume(); Rebuild(); };
            boxes.Children.Add(follow);
            times = boxes;
        }
        times.Margin = new Thickness(times.Margin.Left, 5, 0, 0);
        Grid.SetRow(lateName, row); Grid.SetRow(times, row); Grid.SetColumn(times, 1); Grid.SetColumnSpan(times, 2);
        grid.Children.Add(lateName); grid.Children.Add(times); row++;

        var hint = Text("Changing brightness by hand pauses this until the next sunrise or sunset.", 11, "Dim");
        hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(0, 8, 0, 0);
        block.Children.Add(hint);
        UpdateAuto();
        return block;
    }

    TextBlock? themeState, themeStatus;
    FrameworkElement? admRow;
    bool? shownHold;   // what the Follow the sun, Light and Dark buttons show

    Preset? PresetTheme => app.Settings.ActivePreset is { } n ? app.Settings.Presets.FirstOrDefault(p => p.Name == n && p.Dark != null) : null;

    string ThemeStateText()
    {
        var t = app.Theme;
        if (PresetTheme is { } p && t.Hold == null) return (p.Dark == true ? "Dark" : "Light") + " (preset)";
        if (!app.Settings.ThemeOn) return "Off";
        if (t.WantDark is not bool d) return "No location";
        return (d ? "Dark" : "Light") + (t.Hold != null ? " (held)" : "");
    }

    string ThemeStatusText()
    {
        var t = app.Theme; var s = app.Settings;
        var lines = new List<string>();
        if (t.Times(DateTime.Now) == null) lines.Add("Set your location in Settings first.");
        if (PresetTheme is { } pt && t.Hold == null) lines.Add($"Held {(pt.Dark == true ? "dark" : "light")} while the preset “{pt.Name}” is on.");
        if (t.Hold is bool h) lines.Add($"Stays {(h ? "dark" : "light")} until {t.HoldUntil:t}, then follows the sun again.");
        if (s.ThemeOn && t.Failed) lines.Add(t.Result);
        return string.Join("\n", lines);
    }

    public void UpdateTheme()
    {
        if (themeState != null) themeState.Text = ThemeStateText();
        if (themeStatus != null)
        {
            themeStatus.Text = ThemeStatusText();
            themeStatus.Visibility = themeStatus.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            if (shownHold != app.Theme.Hold) { shownHold = app.Theme.Hold; Refresh(); }   // it ran out: another button is the one that's on
        }
        if (admRow != null) admRow.Visibility = app.Settings.ThemeOn && ThemeSwitch.AdmSwitching() ? Visibility.Visible : Visibility.Collapsed;
    }

    // Reading a full-size wallpaper takes a while, and the panel is redrawn every time it opens.
    readonly Dictionary<string, (DateTime Written, BitmapImage Image)> thumbCache = new();
    BitmapImage SmallPicture(string file)
    {
        var written = File.GetLastWriteTimeUtc(file);
        if (thumbCache.TryGetValue(file, out var c) && c.Written == written) return c.Image;
        var bi = new BitmapImage(); bi.BeginInit(); bi.UriSource = new Uri(file); bi.DecodePixelWidth = 248; bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.CreateOptions = BitmapCreateOptions.IgnoreImageCache; bi.EndInit(); bi.Freeze();
        if (thumbCache.Count >= 16) thumbCache.Clear();
        thumbCache[file] = (written, bi);
        return bi;
    }

    // ---- wallpaper previews ----

    StackPanel? wallPreviews;
    readonly List<Action> wallLive = new();              // redraw the progress of what's being made
    readonly HashSet<string> wallBusy = new(), wallAsked = new();   // pairs being made for the panel; pairs asked for with "Preview"
    readonly Dictionary<string, long> wallTried = new(); // when a pair was last made for the panel, so one that stays missing isn't asked for non-stop
    int wallQueued; volatile bool wallFinished;

    /// <summary>Today's day and night pictures, one for each monitor in its shape. The pair on screen now is made if it's
    /// missing. The other one costs a download or several seconds of all cores and may never be looked at, so it's only
    /// made when its time comes, or when asked for here.</summary>
    void FillPreviews()
    {
        if (wallPreviews is not { } panel) return;
        panel.Children.Clear(); wallLive.Clear();
        var s = app.Settings; var t = app.Theme;
        var (dd, nd) = t.PreviewDates(); var mons = WallpaperMaker.Screens();
        foreach (var (dark, date, name) in new[] { (false, dd, "Day"), (true, nd, "Night") })
        {
            int rr = t.Reroll(date); bool now = dark == (t.WantDark == true);
            string slot = $"{date:yyyy-MM-dd}|{dark}|{rr}|{s.WallOnline}|{string.Join(",", mons.Select(m => $"{m.W}x{m.H}"))}";
            var files = mons.Select((m, i) => WallpaperMaker.Picture(date, dark, rr, i, m, s.WallOnline)).ToList();
            bool missing = files.Contains(null), may = s.ThemeWallpaper && !t.PaintFailed && (s.ThemeOn || !s.WallOnline);   // nothing is downloaded until the day/night theme is on
            if (missing && may && (now || wallAsked.Contains(slot)) && !wallBusy.Contains(slot) && !(wallTried.TryGetValue(slot, out var at) && Environment.TickCount64 - at < 60000))
            {
                wallBusy.Add(slot);
                if (wallTried.Count > 20) wallTried.Clear();
                if (!t.MakePair(dark, () => { wallBusy.Remove(slot); wallTried[slot] = Environment.TickCount64; FillPreviews(); })) wallBusy.Remove(slot);
            }
            (string Doing, double? Part)? Doing(int i) => files[i] != null ? null : WallpaperMaker.Working(date, dark, rr, i, mons[i]) ?? (wallBusy.Contains(slot) ? ("starting", null) : null);
            bool making = Enumerable.Range(0, mons.Count).Any(i => Doing(i) != null);

            var tiles = new WrapPanel();
            for (int k = 0; k < mons.Count; k++)
            {
                int i = k; var f = files[i];
                var tile = new Border { Height = 72, Width = Math.Clamp(Math.Round(72.0 * mons[i].W / mons[i].H), 30, 200), CornerRadius = new CornerRadius(6), Background = Res("ChipBg"), Margin = new Thickness(0, 0, 6, 4) };
                System.Windows.Automation.AutomationProperties.SetName(tile, $"{name} picture for screen {i + 1}");
                if (f != null)
                    try
                    {
                        tile.Background = new ImageBrush(SmallPicture(f)) { Stretch = Stretch.UniformToFill };
                        var credit = WallpaperMaker.IsOnline(f) ? OnlineWallpaper.CreditFor(f) : null;
                        tile.ToolTip = (credit != null ? $"{credit.Title}\n{credit.By}" : WallpaperMaker.Caption(new[] { f })) + "\nClick to open it";
                        tile.Cursor = Cursors.Hand;
                        tile.MouseLeftButtonUp += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(f) { UseShellExecute = true });
                    }
                    catch (Exception ex) { Log.Error("wallpaper preview", ex); }
                else if (Doing(i) != null)
                {
                    double length = tile.Width - 12;
                    var slide = new TranslateTransform();
                    var fill = new Border { CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, RenderTransform = slide };
                    fill.SetResourceReference(Border.BackgroundProperty, "Accent");
                    var bar = new Border { Height = 4, Width = length, CornerRadius = new CornerRadius(2), Background = Res("TrackBg"), VerticalAlignment = VerticalAlignment.Center, Child = fill };
                    bool? sliding = null;
                    void Show()
                    {
                        // Fills up when it's known how far it is, otherwise a piece slides back and forth.
                        var p = Doing(i)?.Part; fill.Width = length * (p ?? .35);
                        if (sliding == (p == null)) return;
                        sliding = p == null;
                        slide.BeginAnimation(TranslateTransform.XProperty, p != null ? null : new System.Windows.Media.Animation.DoubleAnimation(0, length * .65, TimeSpan.FromSeconds(.9))
                            { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut } });
                    }
                    Show(); wallLive.Add(Show);
                    tile.Child = bar;
                }
                tiles.Children.Add(tile);
            }

            var words = new StackPanel();
            TextBlock Line(string text) { var x = Text(text, 11, "Dim"); x.TextWrapping = TextWrapping.Wrap; words.Children.Add(x); return x; }
            if (making)
            {
                var line = Line("");
                void Show()
                {
                    var parts = Enumerable.Range(0, mons.Count).Where(i => Doing(i) != null).Select(i => { var d = Doing(i)!.Value; return (mons.Count > 1 ? $"Screen {i + 1}: " : "") + d.Doing + (d.Part is double p ? $" {p * 100:0}%" : "…"); }).ToList();
                    line.Text = string.Join("\n", parts);
                }
                Show(); wallLive.Add(Show);
            }
            else if (missing)
            {
                bool other = may && !now && !wallAsked.Contains(slot);
                Line(!s.ThemeWallpaper ? "Off" : t.PaintFailed ? "Couldn't make it. Check the folder, or try New pair." : !may ? "Downloaded once you use them." : other ? $"Only {(s.WallOnline ? "downloaded" : "painted")} when it's needed." : "Not there yet. Open the panel again in a minute to retry.");
                if (other)
                {
                    var b = Chip("Preview"); b.FontSize = 12; b.Padding = new Thickness(10, 3, 10, 3); b.Margin = new Thickness(0, 4, 0, 2); b.HorizontalAlignment = HorizontalAlignment.Left;
                    b.ToolTip = $"{(s.WallOnline ? "Download" : "Paint")} the {name.ToLower()} pictures now";
                    b.Click += (_, _) => { if (wallAsked.Count > 20) wallAsked.Clear(); Crew.Hurry(); wallAsked.Add(slot); t.ForgetPaintFailure(); FillPreviews(); };
                    words.Children.Add(b);
                }
            }
            var have = files.Where(f => f != null).Select(f => f!).ToList();
            if (!s.WallOnline && have.Count > 0) Line(WallpaperMaker.Caption(have));   // names what's in them
            else foreach (var f in have)
            {
                var credit = WallpaperMaker.IsOnline(f) ? OnlineWallpaper.CreditFor(f) : null;
                var x = Line(credit != null ? credit.Title : WallpaperMaker.IsOnline(f) ? "Photo" : "Generated for now");
                x.TextWrapping = TextWrapping.NoWrap; x.TextTrimming = TextTrimming.CharacterEllipsis; x.HorizontalAlignment = HorizontalAlignment.Left;
                if (credit == null) { if (!WallpaperMaker.IsOnline(f)) x.ToolTip = "No picture could be had for this screen, so one was generated on this PC instead."; continue; }
                x.ToolTip = $"{credit.Title}\n{credit.By}" + (credit.Page != "" ? "\nClick to open its page" : "");
                if (credit.Page == "") continue;
                x.Cursor = Cursors.Hand; x.TextDecorations = TextDecorations.Underline;
                x.MouseLeftButtonUp += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(credit.Page) { UseShellExecute = true });
            }

            var head = Text(name + (now && s.ThemeOn && s.ThemeWallpaper ? " · on screen now" : ""), 12, "Fg"); head.Margin = new Thickness(0, 0, 0, 4);
            panel.Children.Add(new StackPanel { Margin = new Thickness(0, 0, 0, 10), Children = { head, tiles, words } });
        }
    }

    /// <summary>Accent colors from Windows' own list, eight to a row.</summary>
    static readonly uint[] Palette =
    {
        0xFFB900, 0xFF8C00, 0xF7630C, 0xCA5010, 0xDA3B01, 0xEF6950, 0xD13438, 0xFF4343,
        0xE74856, 0xE81123, 0xEA005E, 0xC30052, 0xE3008C, 0xBF0077, 0xC239B3, 0x9A0089,
        0x0078D4, 0x0063B1, 0x8E8CD8, 0x6B69D6, 0x8764B8, 0x744DA9, 0xB146C2, 0x881798,
        0x0099BC, 0x2D7D9A, 0x00B7C3, 0x038387, 0x00B294, 0x018574, 0x00CC6A, 0x107C10,
    };

    FrameworkElement ThemeBlock()
    {
        var s = app.Settings; var t = app.Theme;
        var block = new StackPanel();
        Button SmallChip(string text, bool on, string? tip, Action click)
        {
            var b = Chip(text); b.FontSize = 12; b.Padding = new Thickness(10, 3, 10, 3); b.Margin = new Thickness(0, 0, 6, 6); b.ToolTip = tip;
            if (on) Selected(b);
            b.Click += (_, _) => { click(); Rebuild(); };
            return b;
        }
        void Save() { s.Save(); if (s.ThemeOn) t.Repair(); }

        if (s.ThemeOn)
        {
            var acts = new WrapPanel();
            shownHold = t.Hold;
            acts.Children.Add(SmallChip("Follow the sun", t.Hold == null, "Light by day, dark at night", () => t.SetHold(null)));
            acts.Children.Add(SmallChip("Light", t.Hold == false, "Light now, until the next switch", () => t.SetHold(false)));
            acts.Children.Add(SmallChip("Dark", t.Hold == true, "Dark now, until the next switch", () => t.SetHold(true)));
            block.Children.Add(acts);
        }
        themeStatus = Text(ThemeStatusText(), 12, "Dim"); themeStatus.TextWrapping = TextWrapping.Wrap; themeStatus.Margin = new Thickness(0, 0, 0, 6);
        block.Children.Add(themeStatus);

        var adm = new StackPanel { Margin = new Thickness(0, 0, 0, 6) };
        var admText = Text("Auto Dark Mode is also switching the theme, so the two will fight. Its other settings stay as they are.", 12, "Fg"); admText.TextWrapping = TextWrapping.Wrap; admText.Margin = new Thickness(0, 0, 0, 4);
        adm.Children.Add(admText);
        adm.Children.Add(new WrapPanel { Children = { SmallChip("Turn off Auto Dark Mode's switching", false, "Sets its automatic theme switching to off. It stays installed; turn it back on in its own window.", () =>
        {
            try { ThemeSwitch.StopAdmSwitching(); } catch (Exception ex) { Log.Error("theme", ex); }
        }) } });
        admRow = adm;
        block.Children.Add(adm);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(124) });
        int row = 0;
        bool sectionOn = true;   // the rows under a switch that's off are dimmed and can't be clicked
        bool faded = !s.ThemeOn;  // not in use, but can be set up already
        void Add(UIElement label, UIElement content, UIElement? right = null)
        {
            if (!sectionOn) foreach (var x in new[] { label, content, right }) if (x != null) { x.Opacity = .4; x.IsEnabled = false; }
            if (sectionOn && faded) foreach (var x in new[] { label, content, right }) if (x != null) x.Opacity = .5;
            grid.RowDefinitions.Add(new RowDefinition());
            Grid.SetRow(label, row); grid.Children.Add(label);
            Grid.SetRow(content, row); Grid.SetColumn(content, 1); if (right == null) Grid.SetColumnSpan(content, 2); grid.Children.Add(content);
            if (right != null) { Grid.SetRow(right, row); Grid.SetColumn(right, 2); grid.Children.Add(right); }
            row++;
        }
        TextBlock L(string text, bool head = false)
        {
            var x = Text(text, head ? 12 : 13, head ? "Dim" : "Fg"); x.VerticalAlignment = VerticalAlignment.Center;
            if (head) { x.FontWeight = FontWeights.SemiBold; x.Margin = new Thickness(0, 8, 0, 2); }
            return x;
        }
        void Head(string text, bool on, Action<bool> set)
        {
            var h = L(text, true);
            var tg = new CheckBox { Style = (Style)app.Resources["Switch"], IsChecked = on, ToolTip = on ? $"On: changes with day and night. Turn off to leave your {text.ToLower()} alone." : $"Off: your {text.ToLower()} is left alone",
                Margin = new Thickness(0, 8, 0, 2), HorizontalAlignment = HorizontalAlignment.Right };
            System.Windows.Automation.AutomationProperties.SetName(tg, text);
            void Flip(object _, RoutedEventArgs e) { set(!on); Save(); Rebuild(); }   // not Click: screen readers flip it without one
            if (on) tg.Unchecked += Flip; else tg.Checked += Flip;
            sectionOn = true;
            Add(h, new Border(), tg);
            sectionOn = on;
            Grid.SetColumnSpan(h, 2);
        }
        void Offset(string name, string after, int val, Action<int> set)
        {
            var clock = Text("", 13, "Fg"); clock.TextAlignment = TextAlignment.Right;
            var than = Text("", 10, "Dim"); than.TextAlignment = TextAlignment.Right;
            var value = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 2), Children = { clock, than } };
            void Show(int v)   // today's time, and how it follows from the sun
            {
                clock.Text = t.Times(DateTime.Now) is { } at ? $"{(after == "sunset" ? at.Dark : at.Light):t}" : "";
                than.Text = v == 0 ? $"at {after}" : $"{Math.Abs(v)} min {(v > 0 ? "after" : "before")} {after}";
            }
            Show(val);
            var sl = new Slider { Height = 26, Minimum = -60, Maximum = 120, TickFrequency = 5, SmallChange = 5, LargeChange = 15, Value = val };
            System.Windows.Automation.AutomationProperties.SetName(sl, "Theme " + name);
            sl.ValueChanged += (_, e) => { int v = (int)e.NewValue; set(v); Show(v); s.Save(); };
            sl.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { if (s.ThemeOn) t.Repair(); UpdateTheme(); }));
            Add(L(name), sl, value);
        }
        Offset("Light", "sunrise", s.LightOffsetMin, v => s.LightOffsetMin = v);
        Offset("Dark", "sunset", s.DarkOffsetMin, v => s.DarkOffsetMin = v);

        Head("Light/dark mode", s.ThemeMode, v => s.ThemeMode = v);
        Head("Accent color", s.ThemeAccent, v => s.ThemeAccent = v);
        UIElement Hex(string name, Func<string> get, Action<string> set)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 0, 2) };
            var sw = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), BorderBrush = Res("TrackBg"), BorderThickness = new Thickness(1) };
            static Brush Fill(uint c) => new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c));
            var picks = new WrapPanel { Width = 8 * 29, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 2) };
            void Paint()
            {
                if (ThemeSwitch.ParseHex(get()) is not uint c) return;
                sw.Background = Fill(c);
                foreach (var x in picks.Children.OfType<Button>()) x.BorderBrush = x.Tag is uint u && u == c ? Res("Fg") : Brushes.Transparent;
            }
            var box = new TextBox { Text = get(), Width = 76, FontSize = 12, Padding = new Thickness(5, 2, 5, 2), Background = Res("ChipBg"), Foreground = Res("Fg"), CaretBrush = Res("Fg"), BorderBrush = Res("TrackBg") };
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            void Commit()
            {
                if (ThemeSwitch.ParseHex(box.Text) is uint c) { var v = $"#{c:X6}"; box.Text = v; if (v != get()) { set(v); Paint(); Save(); } box.BorderBrush = Res("TrackBg"); }
                else box.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D));
            }
            box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Commit(); } };
            box.LostKeyboardFocus += (_, _) => Commit();
            // The block opens the palette; picking a color closes it again.
            picks.Visibility = Visibility.Collapsed;
            var arrow = Text("\uE70D", 8, "Dim"); arrow.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"); arrow.VerticalAlignment = VerticalAlignment.Center; arrow.Margin = new Thickness(6, 0, 0, 0);
            var open = Chip(""); open.Padding = new Thickness(5, 4, 7, 4); open.Margin = new Thickness(0, 0, 8, 0); open.ToolTip = "Pick a color";
            open.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { sw, arrow } };
            System.Windows.Automation.AutomationProperties.SetName(open, name + " palette");
            void Open(bool on) { picks.Visibility = on ? Visibility.Visible : Visibility.Collapsed; arrow.Text = on ? "\uE70E" : "\uE70D"; }
            open.Click += (_, _) => Open(picks.Visibility != Visibility.Visible);
            foreach (var color in Palette)
            {
                var pick = Chip(""); pick.Tag = color; pick.Padding = new Thickness(2); pick.Margin = new Thickness(0, 0, 3, 3); pick.BorderThickness = new Thickness(2); pick.Background = Brushes.Transparent;
                pick.Content = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Background = Fill(color) };
                pick.ToolTip = $"#{color:X6}";
                System.Windows.Automation.AutomationProperties.SetName(pick, $"{name} #{color:X6}");
                pick.Click += (_, _) => { box.Text = $"#{color:X6}"; Commit(); Open(false); open.Focus(); };
                picks.Children.Add(pick);
            }
            p.Children.Add(open); p.Children.Add(box);
            Paint();
            return new StackPanel { Children = { p, picks } };
        }
        TextBlock Up(string text) { var x = L(text); x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(0, 7, 0, 0); return x; }   // stays by the block when the palette opens
        Add(Up("Day"), Hex("Day accent", () => s.AccentDay, v => s.AccentDay = v));
        Add(Up("Night"), Hex("Night accent", () => s.AccentNight, v => s.AccentNight = v));

        Head("Wallpaper", s.ThemeWallpaper, v => s.ThemeWallpaper = v);
        faded = false;   // these can be looked at, and put to use from here, with the theme off
        void Wall(string name, Func<string> get, Action<string> set)
        {
            var path = get();
            var label = Text(path == "" ? "(not set)" : Path.GetFileName(path), 12, File.Exists(path) ? "Fg" : "Dim");
            label.TextTrimming = TextTrimming.CharacterEllipsis; label.VerticalAlignment = VerticalAlignment.Center; label.ToolTip = path == "" ? null : path;
            if (path != "" && !File.Exists(path)) label.Text += " (missing)";
            var choose = SmallChip("Choose…", false, null, () =>
            {
                naming = true;
                try
                {
                    var dlg = new OpenFileDialog { Title = $"{name} wallpaper", Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.jfif|All files|*.*" };
                    if (Path.GetDirectoryName(path) is { Length: > 0 } dir && Directory.Exists(dir)) dlg.InitialDirectory = dir;
                    if (dlg.ShowDialog(this) == true) { set(dlg.FileName); Save(); }
                }
                finally { naming = false; Activate(); }
            });
            choose.Margin = new Thickness(8, 2, 0, 2); choose.HorizontalAlignment = HorizontalAlignment.Right;
            Add(L(name), label, choose);
        }
        var source = new WrapPanel { Margin = new Thickness(0, 2, 0, 0), Children = {
            SmallChip("Generated", s.WallDaily && !s.WallOnline, "A new light-and-blue day picture and a dark night picture every day, drawn by the app and sized for each monitor. Same place day and night, with something different to spot on each monitor; some are rare.", () => { Crew.Hurry(); s.WallDaily = true; s.WallOnline = false; Save(); }),
            SmallChip("Photos & art", s.WallDaily && s.WallOnline, "A new photo or painting every day and night: featured photographs from Wikimedia Commons and public-domain paintings from the Cleveland Museum of Art, picked to be light and blue by day and dark and warm at night, cropped for each monitor", () => { s.WallDaily = true; s.WallOnline = true; Save(); }),
            SmallChip("My pictures", !s.WallDaily, "Use two pictures you pick", () => { s.WallDaily = false; Save(); }) } };
        Add(L("Source"), source);
        if (s.WallDaily)
        {
            var from = Text(s.WallOnline ? "Downloaded from Wikimedia Commons and the Cleveland Museum of Art." : "Made on this PC, nothing is downloaded.", 11, "Dim");
            from.TextWrapping = TextWrapping.Wrap;
            Add(new Border(), from);
        }
        if (s.WallDaily)
        {
            wallPreviews = new StackPanel { Margin = new Thickness(0, 4, 0, 4) };
            FillPreviews();
            Add(new Border(), wallPreviews);
            var acts = new WrapPanel();
            if (s.ThemeOn || !s.WallOnline) acts.Children.Add(   // nothing is downloaded before that
                SmallChip("New pair", false, s.WallOnline ? "Pick a different day and night picture for today" : "Generate a different day and night picture for today", () => { Crew.Hurry(); t.ForgetPaintFailure(); t.NewPair(); }));
            acts.Children.Add(SmallChip("Open folder", false, WallpaperMaker.Folder, () => { System.IO.Directory.CreateDirectory(WallpaperMaker.Folder); System.Diagnostics.Process.Start("explorer.exe", WallpaperMaker.Folder); }));
            Add(new Border(), acts);
        }
        else
        {
            Wall("Day", () => s.WallDay, v => s.WallDay = v);
            Wall("Night", () => s.WallNight, v => s.WallNight = v);
        }
        if (!s.ThemeOn)
        {
            // Only the wallpaper: picking one shouldn't also turn Windows dark or change its colors.
            var use = SmallChip("Use these wallpapers", true, "Puts the day or night one up now and switches between them with the sun. Light/dark mode, accent color and mouse pointer stay as they are.", () =>
            {
                s.ThemeWallpaper = true; s.ThemeMode = s.ThemeAccent = s.ThemePointer = false;
                SetTheme(true);
            });
            use.HorizontalAlignment = HorizontalAlignment.Left;
            Add(new Border(), use);
        }
        faded = !s.ThemeOn;

        Head("Mouse pointer", s.ThemePointer, v => s.ThemePointer = v);
        var schemes = ThemeSwitch.PointerSchemes();
        void Pointer(string name, Func<string> get, Action<string> set)
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            var choices = new List<(string Label, string Scheme)> { ("Normal", ThemeSwitch.DefaultPointer), ("Inverted", "Windows Inverted"), ("Black", "Windows Black") };
            if (!choices.Any(c => c.Scheme == get())) choices.Add((get(), get()));
            foreach (var (lab, sch) in choices.Where(c => schemes.Contains(c.Scheme)))
            {
                var b = SmallChip(lab, get() == sch, sch, () => { set(sch); Save(); });
                b.Margin = new Thickness(0, 0, 6, 4);
                wrap.Children.Add(b);
            }
            Add(L(name), wrap);
        }
        Pointer("Day", () => s.PointerDay, v => s.PointerDay = v);
        Pointer("Night", () => s.PointerNight, v => s.PointerNight = v);
        block.Children.Add(grid);
        if (s.ThemeOn)
        {
            var again = SmallChip("Reapply", false, "Sets everything again, even what already looks right", () => t.Force()); again.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(again, Dock.Right);
            var wrong = Text("Something not switching right?", 11, "Dim"); wrong.VerticalAlignment = VerticalAlignment.Center;
            block.Children.Add(new DockPanel { Margin = new Thickness(0, 10, 0, 0), Children = { again, wrong } });
        }
        UpdateTheme();
        return block;
    }

    TextBlock? nightStatus;

    string NightStateText()
    {
        var s = app.Settings;
        return !s.NightOn ? "Off" : app.Night.CurrentK >= NightColor.Day ? "On" : $"{app.Night.CurrentK}K";
    }

    string NightStatusText(List<MonitorWorker> ws)
    {
        var s = app.Settings;
        var lines = new List<string>();
        if (s.Latitude == null) lines.Add("Set your location to follow the sun.");
        else
        {
            static string T(DateTime? t) => t?.ToString("t") ?? "–";
            lines.Add($"Now {app.Night.CurrentK}K · sunset {T(app.Night.Next(true))} · sunrise {T(app.Night.Next(false))}");
        }
        if (s.NightOn && NightColor.FluxRunning) lines.Add("f.lux is running too, so your screens are tinted twice. Turn off f.lux while you use night color here.");
        foreach (var w in ws.Where(w => w.TintBlocked && !s.NightOnGpu(w.Key))) lines.Add($"{w.Name}: only tints in its Custom color preset.");
        if (s.NightOn && ws.Any(w => s.NightOnGpu(w.Key)) && HdrState.Screens() is { Count: > 0 } hdr)
            foreach (var f in Ddc.Enumerate().Where(f => hdr.Contains(f.Device) && s.NightOnGpu(f.Key)))
                lines.Add($"{f.Name}: HDR is on, so Windows ignores night color here. Turn HDR off" + (app.Workers.TryGetValue(f.Key, out var hw) && !hw.NoContrast ? ", or pick Monitor above." : "."));
        if (s.NightOn && NightColor.Multipliers(app.Night.CurrentK).B < .02)
            lines.Add($"At {app.Night.CurrentK}K blue is fully off, so the Blue sliders have nothing left to change. Set it to about 2300K or higher to keep some blue.");
        return string.Join("\n", lines);
    }

    public void UpdateNight()
    {
        if (nightState != null) nightState.Text = NightStateText();
        if (nightStatus != null) nightStatus.Text = NightStatusText(app.Workers.Values.ToList());
    }

    FrameworkElement NightBlock(List<MonitorWorker> ws)
    {
        var s = app.Settings;
        var block = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };

        if (!(s.NightOn && NightColor.FluxRunning))   // the status line says it more firmly then
        {
            var other = Text("Using f.lux or Windows Night light? Turn it off first, so your screens aren't tinted twice.", 11, "Dim");
            other.TextWrapping = TextWrapping.Wrap; other.Margin = new Thickness(0, 0, 0, 8);
            block.Children.Add(other);
        }

        foreach (var w in ws)
        {
            var mrow = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
            var name = Text(w.Name, 12, "Fg"); name.Width = 112; name.VerticalAlignment = VerticalAlignment.Center;
            mrow.Children.Add(name);
            foreach (var (label, gpu, tip) in new[] {
                ("Monitor", false, "Lowers the monitor's own red/green/blue levels"),
                ("Graphics card", true, "Changes the graphics card's color table, like f.lux. Works on any monitor." ) })
            {
                bool only = w.Software || Ddc.IsLaptop(w.Key), usesGpu = only || s.NightOnGpu(w.Key);   // as NightColor.Apply does it
                if (!gpu && (only || w.NoContrast && usesGpu)) continue;   // no color levels of its own
                var b = Chip(label); b.FontSize = 11; b.Padding = new Thickness(8, 2, 8, 2); b.Margin = new Thickness(0, 0, 6, 4); b.ToolTip = tip;
                if (usesGpu == gpu) Selected(b);
                b.Click += (_, _) =>
                {
                    s.NightMonitor.Remove(w.Key); if (!gpu) s.NightMonitor.Add(w.Key); s.Save();
                    app.Night.Update(force: true); Rebuild();
                };
                mrow.Children.Add(b);
                if (only) { var o = Text("only option here", 11, "Dim"); o.VerticalAlignment = VerticalAlignment.Center; o.Margin = new Thickness(0, 0, 0, 4); o.ToolTip = "This screen has no color levels of its own to change"; mrow.Children.Add(o); }
            }
            block.Children.Add(mrow);
        }
        if (ws.Any(w => !w.NoContrast))
        {
            var ways = Text("Monitor lowers its own red, green and blue. Graphics card tints the picture before it's sent.", 11, "Dim");
            ways.TextWrapping = TextWrapping.Wrap; ways.Margin = new Thickness(0, 0, 0, 6);
            block.Children.Add(ways);
        }

        nightStatus = Text(NightStatusText(ws), 12, "Dim"); nightStatus.TextWrapping = TextWrapping.Wrap; nightStatus.Margin = new Thickness(0, 0, 0, 6);
        block.Children.Add(nightStatus);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        int row = 0;
        void TempRow(string name, string tip, Func<int> get, Action<int> set)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            var label = Text(name, 13, "Fg"); label.VerticalAlignment = VerticalAlignment.Center; label.ToolTip = tip;
            var value = Text($"{get()}K", 13, "Fg"); value.VerticalAlignment = VerticalAlignment.Center; value.TextAlignment = TextAlignment.Right;
            var sl = new Slider { Height = 26, Minimum = NightColor.MinK, Maximum = NightColor.Day, TickFrequency = 100, SmallChange = 100, LargeChange = 500, Value = get() };
            sl.Resources["Accent"] = new SolidColorBrush(Color.FromRgb(0xF0, 0x9A, 0x3E));
            System.Windows.Automation.AutomationProperties.SetName(sl, $"Night {name}");
            sl.ValueChanged += (_, e) =>
            {
                int k = (int)Math.Round(e.NewValue / 100) * 100;
                value.Text = $"{k}K"; set(k); s.Save();
                if (s.NightOn) app.Night.Preview(k);   // show it for a few seconds, then back to the schedule
            };
            Grid.SetRow(label, row); Grid.SetRow(sl, row); Grid.SetRow(value, row);
            Grid.SetColumn(sl, 1); Grid.SetColumn(value, 2);
            grid.Children.Add(label); grid.Children.Add(sl); grid.Children.Add(value);
            row++;
        }
        TempRow("Evening", "From sunset", () => s.EveningK, v => s.EveningK = v);
        TempRow("Late", "From bedtime until wake time", () => s.LateK, v => s.LateK = v);
        block.Children.Add(grid);

        TextBox Box(string text, double width, string name, Func<string, bool> apply, Func<string>? read = null)
        {
            var box = new TextBox { Text = text, Width = width, FontSize = 12, Padding = new Thickness(5, 2, 5, 2), Margin = new Thickness(6, 0, 6, 0), Background = Res("ChipBg"), Foreground = Res("Fg"), CaretBrush = Res("Fg"), BorderBrush = Res("TrackBg"), VerticalAlignment = VerticalAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            void Commit()
            {
                if (apply(box.Text)) { if (read != null) box.Text = read(); s.Save(); app.Night.Update(force: true); box.BorderBrush = Res("TrackBg"); UpdateNight(); }
                else box.BorderBrush = new SolidColorBrush(Color.FromRgb(0xE5, 0x48, 0x4D));
            }
            box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Commit(); } };
            box.LostKeyboardFocus += (_, _) => Commit();
            return box;
        }
        void LateMoved() => Dispatcher.BeginInvoke(() => { app.Auto.Update(); Refresh(); });   // auto brightness follows these times
        static bool ParseTime(string t, Action<int> set)
        {
            if (!TryClock(t, out int m)) return false;
            set(m); return true;
        }

        var times = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        times.Children.Add(Text("Late from", 12, "Dim"));
        times.Children.Add(Box(ClockText(s.BedtimeMin), 70, "Bedtime", t => ParseTime(t, v => { if (v != s.BedtimeMin) { s.BedtimeMin = v; LateMoved(); } }), () => ClockText(s.BedtimeMin)));
        times.Children.Add(Text("to", 12, "Dim"));
        times.Children.Add(Box(ClockText(s.WakeMin), 70, "Wake time", t => ParseTime(t, v => { if (v != s.WakeMin) { s.WakeMin = v; LateMoved(); } }), () => ClockText(s.WakeMin)));
        foreach (var c in times.Children.OfType<TextBlock>()) c.VerticalAlignment = VerticalAlignment.Center;
        block.Children.Add(times);

        var loc = LineWith(s.Latitude == null ? "No location yet" : s.Zip != "" ? $"Sun times for {s.Zip}" : "Sun times for this PC's location",
            s.Latitude == null ? "Set it" : "Change", "Change location", "Opens the location in Settings", () => ShowLocation());
        loc.Margin = new Thickness(0, 8, 0, 0);
        block.Children.Add(loc);
        return block;
    }

    FrameworkElement PictureSection(List<MonitorWorker> ws)
    {
        var p = new StackPanel();
        var own = ws.Where(w => !w.Software && !Ddc.IsLaptop(w.Key)).ToList();
        void Note(string t) { var x = Text(t, 11, "Dim"); x.TextWrapping = TextWrapping.Wrap; x.Margin = new Thickness(0, 0, 0, 6); p.Children.Add(x); }
        if (own.Count > 0) Note("The monitor's own settings, not the graphics card's.");
        foreach (var w in own) p.Children.Add(PictureBlock(w));
        foreach (var w in ws.Except(own))
            Note(Ddc.IsLaptop(w.Key) ? $"{w.Name}: built-in screens only have brightness."
                : $"{w.Name} isn't answering, so the app can only darken its picture. Look for DDC/CI in the monitor's own menu and turn it on. If it isn't there, the monitor may not support it, or a dock or adapter may be blocking it.");
        return p;
    }

    FrameworkElement PictureBlock(MonitorWorker w)
    {
        var title = Text(w.Name, 12, "Dim"); title.FontWeight = FontWeights.SemiBold; title.VerticalAlignment = VerticalAlignment.Center;
        title.Margin = new Thickness(0, 0, 0, 2);
        var restore = Chip("Restore original"); restore.FontSize = 12; restore.Padding = new Thickness(10, 3, 10, 3); restore.Margin = new Thickness(8, 0, 0, 0); restore.VerticalAlignment = VerticalAlignment.Center;
        restore.ToolTip = "Contrast and color go back to how this monitor was when Brightness Panel first saw it";
        restore.Click += (_, _) => w.RestoreOriginal();
        System.Windows.Automation.AutomationProperties.SetName(restore, $"{w.Name} restore original");
        var about = Text("", 11, "Dim"); about.TextWrapping = TextWrapping.Wrap; about.VerticalAlignment = VerticalAlignment.Center;
        var locked = Text("This monitor only lets red, green and blue change in Custom.", 11, "Dim"); locked.TextWrapping = TextWrapping.Wrap; locked.Margin = new Thickness(0, 2, 0, 2); locked.Visibility = Visibility.Collapsed;
        reverts[w.Key] = (restore, about, locked);
        DockPanel.SetDock(restore, Dock.Right);
        var block = new StackPanel { Margin = new Thickness(0, 2, 0, 12), Children = { title } };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        int row = 0;
        foreach (var (code, name) in MonitorWorker.PictureCodes)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            var label = Text(name, 13, "Fg"); label.VerticalAlignment = VerticalAlignment.Center;
            var value = Text("–", 13, "Fg"); value.VerticalAlignment = VerticalAlignment.Center; value.TextAlignment = TextAlignment.Right;
            var s = new Slider { Height = 26, IsEnabled = false };
            var tint = code switch { 0x16 => "#E5484D", 0x18 => "#30A46C", 0x1A => "#3E83F8", _ => null };
            if (tint != null) s.Resources["Accent"] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(tint));
            System.Windows.Automation.AutomationProperties.SetName(s, $"{w.Name} {name}");
            s.ValueChanged += (_, e) =>
            {
                if (syncing) return;
                int v = (int)Math.Round(e.NewValue);
                value.Text = v.ToString();
                w.SetPicture(code, v);
            };
            s.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => dragging = 1));
            s.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { dragging = 0; UpdateRow(w); }));
            Grid.SetRow(label, row); Grid.SetRow(s, row); Grid.SetRow(value, row);
            Grid.SetColumn(s, 1); Grid.SetColumn(value, 2);
            grid.Children.Add(label); grid.Children.Add(s); grid.Children.Add(value);
            pics[(w.Key, code)] = (s, value);
            row++;
        }
        if (w.ColorPresets is { } table)
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 2, 0, 4) };
            var list = new List<(Button, int)>();
            foreach (var (pname, write, read) in table)
            {
                var b = Chip(pname); b.FontSize = 12; b.Padding = new Thickness(9, 3, 9, 3); b.Margin = new Thickness(0, 0, 6, 6);
                b.ToolTip = pname == MonitorWorker.CustomPreset ? "The monitor's user color mode: Red/Green/Blue only take effect here" : $"Monitor color preset (sends {write}, reads back {read})";
                b.Click += (_, _) => w.SetColorPreset(write);
                wrap.Children.Add(b); list.Add((b, read));
            }
            presetChips[w.Key] = list;
            block.Children.Add(wrap);
        }
        block.Children.Add(grid);
        block.Children.Add(locked);
        block.Children.Add(new DockPanel { Margin = new Thickness(0, 6, 0, 0), Children = { restore, about } });
        return block;
    }

    void Put(Row r, int v) { syncing = true; r.Slider.Value = v; r.Percent.Text = Label(v); syncing = false; }
    static string Label(int v) => v < 0 ? $"Dim {-v}" : v + "%";

    Row MakeRow(string name, Action<int> set, bool overlayMark = false)
    {
        // Where Auto goes from contrast to overlay. The thumb's middle stops 12 px from either end.
        var mark = new Grid { Margin = new Thickness(12, 0, 12, 0), IsHitTestVisible = false, Visibility = overlayMark ? Visibility.Visible : Visibility.Collapsed };
        mark.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 + ControlInfo.AutoOverlayFrom, GridUnitType.Star) });
        mark.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - ControlInfo.AutoOverlayFrom, GridUnitType.Star) });
        mark.Children.Add(new Border { Width = 2, Height = 11, CornerRadius = new CornerRadius(1), Background = Res("Dim"), Opacity = .6, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, -1, 0) });
        var r = new Row { Slider = new Slider { Minimum = -100 }, Percent = Text("–", 14, "Fg"), Status = Text("", 12, "Dim") };
        var title = Text(name, 14, "Fg"); title.FontWeight = FontWeights.SemiBold;
        r.Status.Margin = new Thickness(10, 2, 0, 0);
        var left = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, Children = { title, r.Status } };
        DockPanel.SetDock(r.Percent, Dock.Right);
        var head = new DockPanel { Children = { r.Percent, left } };
        var panel = new StackPanel { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 8), Children = { head, new Grid { Children = { new Border { Width = 2, Height = 14, CornerRadius = new CornerRadius(1), Background = Res("Dim"), Opacity = .6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, mark, r.Slider } } } };
        System.Windows.Automation.AutomationProperties.SetName(r.Slider, name + " brightness");
        // Say what the marks mean when the mouse is near one.
        ToolTipService.SetInitialShowDelay(r.Slider, 250);
        r.Slider.PreviewMouseMove += (_, e) =>
        {
            var tip = ControlInfo.Mark(-100 + (e.GetPosition(r.Slider).X - 12) / Math.Max(1, r.Slider.ActualWidth - 24) * 200, overlayMark);
            if (!Equals(r.Slider.ToolTip, tip)) r.Slider.ToolTip = tip;
        };
        r.Slider.ValueChanged += (_, e) =>
        {
            if (syncing) return;
            int v = (int)Math.Round(e.NewValue);
            r.Percent.Text = Label(v);
            set(v);
        };
        r.Slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => dragging = 1));
        r.Slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => dragging = 0));
        r.Root = panel;
        return r;
    }

    Button Chip(string s) => new() { Content = s, Style = (Style)app.FindResource("Chip") };
    static TextBlock Text(string s, double size, string brush)
    {
        var t = new TextBlock { Text = s, FontSize = size };
        t.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return t;
    }
    Brush Res(string k) => (Brush)app.FindResource(k);

    /// <returns>True when light/dark changed since last time.</returns>
    bool ApplyTheme()
    {
        bool light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 0) is int v && v == 1;
        void B(string k, string l, string d) => app.Resources[k] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(light ? l : d));
        B("Bg", "#EEEFF2", "#1B1C1F"); B("Card", "#FBFBFC", "#26272B"); B("CardEdge", "#E0E1E6", "#303136");
        B("Fg", "#1B1B1F", "#F2F2F4"); B("Dim", "#5F6068", "#A3A5AD");
        B("TrackBg", "#CBCCD2", "#4A4C53"); B("ThumbRing", "#FFFFFF", "#4A4C53"); B("ChipBg", "#E8E9ED", "#34363B"); B("ChipHover", "#DCDDE3", "#404248");
        // The Settings accent (stored as ABGR). The window-frame color can lag behind it after a theme switch.
        var accent = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", "AccentColorMenu", null) is int abgr
            ? Color.FromRgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16))
            : SystemParameters.WindowGlassColor;
        accent.A = 255;
        if (!light) accent = Lighten(accent);
        app.Resources["Accent"] = new SolidColorBrush(accent);
        // Text on the accent: whichever of black/white reads better.
        double lum = (.299 * accent.R + .587 * accent.G + .114 * accent.B) / 255;
        app.Resources["OnAccent"] = new SolidColorBrush(lum > .6 ? Color.FromRgb(0x1B, 0x1B, 0x1F) : Colors.White);
        if (!ownCorners) SetResourceReference(BackgroundProperty, "Bg");
        bool changed = lightTheme != null && lightTheme != light;
        lightTheme = light;
        return changed;
    }
    static Color Lighten(Color c) => Color.FromRgb((byte)(c.R + (255 - c.R) * .4), (byte)(c.G + (255 - c.G) * .4), (byte)(c.B + (255 - c.B) * .4));

    public void SavePng(string path)
    {
        ShowActivated = false; Left = -5000; Top = -5000; Show(); scroll.MaxHeight = double.PositiveInfinity; UpdateLayout();
        double w = body.ActualWidth + body.Margin.Left + body.Margin.Right, h = body.ActualHeight + body.Margin.Top + body.Margin.Bottom;
        double top = pin.DesiredSize.Height, under = top + h; h = under + foot.DesiredSize.Height;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Res("Bg"), null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(body) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null,
                new Rect(body.Margin.Left, top + body.Margin.Top, body.ActualWidth, body.ActualHeight));
            if (top > 0) dc.DrawRectangle(new VisualBrush(pin) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null,
                new Rect(pin.Margin.Left, pin.Margin.Top, pin.ActualWidth, pin.ActualHeight));
            dc.DrawRectangle(new VisualBrush(foot) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null,
                new Rect(foot.Margin.Left, under + foot.Margin.Top, foot.ActualWidth, foot.ActualHeight));
        }
        var bmp = new RenderTargetBitmap((int)(w * 2), (int)(h * 2), 192, 192, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path); enc.Save(fs);
    }

    [DllImport("user32")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("user32", SetLastError = true)] static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid g, int flags);
}
