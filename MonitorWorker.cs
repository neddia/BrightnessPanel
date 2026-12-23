namespace Brightness;

enum MonState { Connecting, Ready, Missing }

/// <summary>Owns one monitor on its own thread, so a slow or silent monitor can't stall the UI
/// or the other one. Never gives up while the monitor is attached; the newest value wins.</summary>
sealed class MonitorWorker
{
    public string Key { get; }
    public string Name { get; }
    public MonState State { get; private set; } = MonState.Connecting;
    public int Value { get; private set; }   // percent; below 0 = extra dimming; Unknown = not read yet
    public const int Unknown = int.MinValue;
    /// <summary>Saves (or with null, clears) the contrast to go back to.</summary>
    public event Action<MonitorWorker, int?>? ContrastBaseChanged;
    public event Action<MonitorWorker>? Changed;

    readonly object gate = new();
    readonly AutoResetEvent wake = new(false);
    int? target;
    bool wantRead = true, stale, attached = true;
    int max = 100, fails;
    // Reads are counted apart from everything else: the LG at times takes every command but answers nothing
    // until its display restarts, and brightness still works then.
    int readFails;
    long readAfter;                    // no reads before this time (Environment.TickCount64)
    bool writesWork;                   // a write went through since the last failed one
    bool answered;                     // this monitor has replied at least once, now or in an earlier run

    /// <summary>The monitor has never replied (monitor control off in its menu, a TV, a dock that doesn't pass
    /// commands on…), so brightness is done by darkening the picture instead.</summary>
    public bool Software { get; private set; }
    /// <summary>No contrast control to dim with (built-in screens, or a monitor that won't tell its contrast).</summary>
    public bool NoContrast { get { lock (gate) return Software || noContrast || Ddc.IsLaptop(Key); } }
    /// <summary>Takes commands but hasn't answered the last few questions, so Value is what was sent, not confirmed.</summary>
    public bool Silent { get { lock (gate) return attached && !Software && writesWork && readFails >= 3; } }
    bool noContrast, laptop;
    /// <summary>Raised when Software or NoContrast changes, so dimming can be redone the right way.</summary>
    public event Action<MonitorWorker>? ControlChanged;
    /// <summary>Raised the first time a monitor ever replies.</summary>
    public event Action<MonitorWorker>? Answered;
    IntPtr handle;
    int? contrastBase;                 // the user's own contrast, kept while dimmed
    double contrastFactor = 1;
    bool contrastPending;

    // What the user last chose, kept so it can be put back when a monitor resets itself on wake.
    int? want;
    bool restoring, picRestore;
    int restoreChecks = 1;
    readonly Dictionary<byte, int> picWant = new();   // read-form values, preset included

    /// <summary>Picture controls shown in the panel. RGB are the monitor's own color gains.</summary>
    public static readonly (byte Code, string Name)[] PictureCodes = { (Ddc.Contrast, "Contrast"), (0x16, "Red"), (0x18, "Green"), (0x1A, "Blue") };
    readonly Dictionary<byte, int> picWrites = new();
    readonly Dictionary<byte, (int Cur, int Max)> pic = new(), picOriginal = new();
    bool picRead;
    public bool PictureTried { get; private set; }
    public Dictionary<byte, (int Cur, int Max)> Picture { get { lock (gate) return new(pic); } }
    public bool PictureChanged { get { lock (gate) return picOriginal.Any(o => pic.TryGetValue(o.Key, out var p) && p.Cur != o.Value.Cur); } }

    public const byte PresetCode = 0x14;

    /// <summary>Color presets per model. The MSI reads back different numbers than it is written with
    /// (found by writing each value and reading it back), so both are kept. Names follow the standard
    /// meaning of the written value; check them against the monitor's own menu.</summary>
    static readonly Dictionary<string, (string Name, int Write, int Read)[]> presetTables = new()
    {
        ["MSI3CA8"] = new[] { ("Cool", 8, 4), ("Normal", 6, 5), ("Warm", 5, 6), ("sRGB", 1, 8), ("Custom", 11, 7) },
    };
    public (string Name, int Write, int Read)[]? ColorPresets => presetTables.GetValueOrDefault(Key);
    public const string CustomPreset = "Custom";
    int? presetWrite;

    /// <summary>The current color preset's write value, if this model's presets are known.</summary>
    public int? CurrentPresetWrite
    {
        get
        {
            var t = ColorPresets;
            lock (gate) return t != null && pic.TryGetValue(PresetCode, out var p) && t.Any(x => x.Read == p.Cur) ? t.First(x => x.Read == p.Cur).Write : null;
        }
    }

    bool presetLast;
    public void SetColorPreset(int write)
    {
        var e = ColorPresets?.FirstOrDefault(x => x.Write == write);
        lock (gate) { if (Software) return; presetWrite = write; if (e is { Name: not null } x) picWant[PresetCode] = x.Read; }
        wake.Set();
    }

    /// <summary>Puts back a saved set of picture values: preset first, then contrast and color.
    /// On a monitor with presets, RGB is only written for its custom preset, since writing RGB
    /// switches the monitor to custom.</summary>
    public void ApplyPicture(Dictionary<byte, int> want, bool allGains = false)
    {
        var t = ColorPresets;
        int? preset = t != null && want.TryGetValue(PresetCode, out var pv) ? pv : null;
        // allGains: restore the custom RGB as well, then switch to the preset afterwards.
        if (preset != null) { lock (gate) presetLast = allGains; SetColorPreset(preset.Value); }
        bool gains = allGains || t == null || preset == null || t.Any(x => x.Name == CustomPreset && x.Write == preset);
        foreach (var (code, v) in want)
        {
            if (code == PresetCode) continue;
            if (code != Ddc.Contrast && !gains) continue;
            SetPicture(code, v);
        }
    }

    /// <summary>Current values in a form ApplyPicture takes back (null until read).</summary>
    /// <summary>What to save to disk: the contrast/color the user last chose (preset in read form).</summary>
    public Dictionary<byte, int> PictureWant() { lock (gate) return new(picWant); }

    /// <summary>The contrast/color the user last chose, in a form ApplyPicture takes back. Unlike a snapshot it
    /// doesn't wait for the monitor to be read again.</summary>
    public Dictionary<byte, int> PictureChosen()
    {
        var d = PictureWant();
        if (d.Remove(PresetCode, out var read) && ColorPresets?.FirstOrDefault(x => x.Read == read) is { Name: not null } e) d[PresetCode] = e.Write;
        return d;
    }

    public Dictionary<byte, int>? PictureSnapshot()
    {
        if (!PictureTried) return null;
        var d = Picture.Where(p => p.Key != PresetCode).ToDictionary(p => p.Key, p => p.Value.Cur);
        if (CurrentPresetWrite is int w) d[PresetCode] = w;
        return d;
    }

    public void ReadPicture() { lock (gate) { if (Software) return; picRead = true; readAfter = 0; } wake.Set(); }

    // Night color: multipliers on the user's own RGB. Everything outside this class (sliders, presets,
    // saved settings) sees the user's values; only what goes to and comes from the monitor is tinted.
    readonly double[] tint = { 1, 1, 1 };
    static int GainIndex(byte c) => c switch { 0x16 => 0, 0x18 => 1, 0x1A => 2, _ => -1 };

    /// <summary>RGB only works in the MSI's custom preset; writing it in another preset would switch preset.</summary>
    bool TintAllowedLocked()
    {
        var t = ColorPresets;
        return t == null || (pic.TryGetValue(PresetCode, out var p) && t.Any(x => x.Name == CustomPreset && x.Read == p.Cur));
    }
    public bool TintBlocked { get { lock (gate) return PictureTried && !TintAllowedLocked(); } }

    /// <summary>RGB level that gives the panel's full output. The LG's levels default to 50, and higher
    /// values overdrive (clip) the channel; others are neutral at their maximum.</summary>
    static readonly Dictionary<string, int> neutralGain = new() { ["GSM772A"] = 50 };

    static int Tinted(int v, double t, int neutral, int mx)
    {
        if (t >= 1) return v;
        // Overdrive above neutral changes nothing visible, so it is dropped quickly (t^8) as night starts;
        // the visible part is scaled by the tint. Continuous: at t = 1 this is v.
        int baseV = Math.Min(v, neutral);
        return Math.Clamp((int)Math.Round(baseV * t + (v - baseV) * Math.Pow(t, 8)), 0, mx);
    }

    int ToMonitor(byte code, int v)
    {
        int i = GainIndex(code);
        if (i < 0 || !TintAllowedLocked()) return v;
        int mx = pic.TryGetValue(code, out var p) ? p.Max : 100;
        return Tinted(v, tint[i], neutralGain.GetValueOrDefault(Key, mx), mx);
    }

    // The multiplier actually on the monitor for each channel (what we last wrote), used to read values back.
    readonly double[] applied = { 1, 1, 1 };
    double Expected(int i) => TintAllowedLocked() ? tint[i] : 1;

    int FromMonitor(byte code, int cur)
    {
        int i = GainIndex(code);
        if (i < 0 || applied[i] >= 1) return cur;
        int mx = pic.TryGetValue(code, out var p) ? p.Max : 100;
        // Our own tinted write: report the user's value it came from.
        if (picWant.TryGetValue(code, out var w) && Math.Abs(Tinted(w, applied[i], neutralGain.GetValueOrDefault(Key, mx), mx) - cur) <= 1) return w;
        return applied[i] < .05 ? cur : Math.Clamp((int)Math.Round(cur / applied[i]), 0, mx);
    }

    /// <summary>Queues RGB writes for channels whose tint on the monitor isn't the one wanted. Call under gate.</summary>
    void QueueTintLocked()
    {
        if (!TintAllowedLocked()) return;   // MSI outside its custom preset: leave its stored RGB alone
        foreach (var code in new byte[] { 0x16, 0x18, 0x1A })
        {
            int i = GainIndex(code);
            if (picWant.TryGetValue(code, out var v) && Math.Abs(Expected(i) - applied[i]) > 1e-6 && !picWrites.ContainsKey(code))
                picWrites[code] = v;   // converted to the tinted value when written
        }
    }

    public void SetTint(double r, double g, double b)
    {
        lock (gate)
        {
            tint[0] = r; tint[1] = g; tint[2] = b;
            if (Software) return;
            if (PictureTried) QueueTintLocked();   // before the first read the preset (and so whether to tint) is unknown
        }
        wake.Set();
    }

    /// <summary>For quitting: true once queued color writes have gone out.</summary>
    public bool WaitPictureIdle(int ms)
    {
        for (var until = Environment.TickCount64 + ms; Environment.TickCount64 < until; Thread.Sleep(50))
            lock (gate) if (picWrites.Count == 0 || !attached) return true;
        return false;
    }

    /// <summary>Contrast set while dimming is active becomes the level dimming returns to.</summary>
    public void SetPicture(byte code, int v)
    {
        bool newBase = false;
        lock (gate)
        {
            if (Software) return;
            if (code == Ddc.Contrast && contrastBase != null) { contrastBase = v; contrastPending = true; newBase = true; }
            else picWrites[code] = v;
            if (pic.TryGetValue(code, out var p)) pic[code] = (v, p.Max);
            picWant[code] = v;
        }
        if (newBase) ContrastBaseChanged?.Invoke(this, v);
        wake.Set();
    }

    /// <summary>Back to the values first read since the app started.</summary>
    public void RevertPicture()
    {
        Dictionary<byte, int> back;
        var t = ColorPresets;
        lock (gate) back = picOriginal.Where(o => o.Key != PresetCode).ToDictionary(o => o.Key, o => o.Value.Cur);
        lock (gate)
            if (t != null && picOriginal.TryGetValue(PresetCode, out var p) && t.FirstOrDefault(x => x.Read == p.Cur) is { Name: not null } e)
                back[PresetCode] = e.Write;
        ApplyPicture(back, allGains: true);
    }

    public MonitorWorker(string key, string name, int lastKnown, int? savedContrast, Dictionary<byte, int>? savedPicture, bool everAnswered)
    {
        Key = key; Name = name; Value = lastKnown; answered = everAnswered;
        if (lastKnown >= 0) want = lastKnown;
        restoring = true;   // monitors may also reset when powered on before the app starts
        if (savedPicture is { Count: > 0 })
        {
            foreach (var (c, v) in savedPicture) picWant[c] = v;
            picRestore = picRead = true;   // contrast and color get the same treatment as brightness
        }
        contrastBase = savedContrast;
        contrastPending = savedContrast != null;   // left dimmed by a crash: put it back
    }

    /// <summary>Call after subscribing to Changed, so the first result isn't missed.</summary>
    public void Start() => new Thread(Loop) { IsBackground = true, Name = Key }.Start();

    public void Set(int percent)
    {
        lock (gate) { Value = Math.Clamp(percent, -100, 100); want = Math.Max(0, Value); if (!Software) target = want; }
        wake.Set();
    }

    /// <summary>Scales the monitor's contrast; 1 restores the original.</summary>
    public void SetContrast(double factor)
    {
        lock (gate)
        {
            if (factor == contrastFactor) return;
            contrastFactor = factor;
            if (contrastBase == null && (Software || noContrast || Ddc.IsLaptop(Key))) { contrastPending = false; return; }
            contrastPending = true; readAfter = 0;
        }
        wake.Set();
    }

    public bool WaitContrastRestored(int ms)
    {
        for (var until = Environment.TickCount64 + ms; Environment.TickCount64 < until; Thread.Sleep(50))
            lock (gate) if (!contrastPending && contrastBase == null) return true;
        return false;
    }

    /// <summary>Drops the old handle and re-reads, e.g. after wake or a display change.</summary>
    public void Refresh(bool isAttached, bool restore = false)
    {
        lock (gate)
        {
            if (restore) { restoring = true; restoreChecks = 3; picRestore = true; picRead = true; }
            if (!isAttached) State = MonState.Missing;
            else if (State == MonState.Missing) State = MonState.Connecting;
            attached = isAttached; stale = true; wantRead = true; fails = readFails = 0; readAfter = 0; writesWork = false;
            if (contrastBase != null) contrastPending = true;
        }
        Changed?.Invoke(this);
        wake.Set();
    }

    void Loop()
    {
        while (true)
        {
            int wait;
            try { wait = Step(); }
            catch (Exception ex) { Log.Write($"{Key}: {ex}"); wait = 5000; }
            wake.WaitOne(wait);
        }
    }

    /// <returns>Milliseconds until the next attempt, or -1 to sleep until signalled.</returns>
    int Step()
    {
        int? t, pre; bool read, contrast, readPic;
        KeyValuePair<byte, int>? pw;
        lock (gate)
        {
            if (stale) { Ddc.Close(handle); handle = IntPtr.Zero; stale = false; }
            if (!attached) return -1;
            long hold = readAfter - Environment.TickCount64;   // reads failed lately: leave the monitor alone for a while
            bool may = hold <= 0;
            t = target; read = wantRead && may; readPic = picRead && may;
            contrast = contrastPending && (may || contrastBase != null && contrastFactor < 1);   // the other two cases need an answer
            pw = picWrites.Count > 0 ? picWrites.First() : null;
            pre = presetWrite != null && (!presetLast || picWrites.Count == 0) ? presetWrite : null;
            if (t == null && !read && !contrast && pw == null && !readPic && presetWrite == null)
                return !may && (wantRead || picRead || contrastPending) ? (int)hold + 1 : -1;
        }
        if (handle == IntPtr.Zero && (handle = Ddc.Open(Key)) == IntPtr.Zero) return Failed("no handle");
        if (Ddc.IsLaptop(Key) != laptop) { laptop = !laptop; ControlChanged?.Invoke(this); }   // redo dimming without contrast

        if (Ddc.IsLaptop(Key))
            lock (gate)
            {
                // Only brightness exists here.
                picWrites.Clear(); presetWrite = null; contrastPending = false; contrast = false; pw = null; pre = null;
                if (picRead) { picRead = false; PictureTried = true; }
                if (t == null && !read) return 0;
            }

        if (t is int pct)
        {
            if (!Ddc.Write(Key, handle, Raw(pct))) return Failed("write");
            bool done;
            lock (gate) { done = target == pct; if (done) target = null; }
            Succeeded(answered: false);
            if (!done || wake.WaitOne(250)) return 0;   // newer work arrived
            // A monitor that is still waking can accept a write and ignore it, so check once.
            if (readFails == 0 && !Ddc.IsLaptop(Key) && Ddc.Read(Key, handle, out var got, out var m))
            {
                max = m;
                if (got != Raw(pct)) { Log.Write($"{Key}: wrote {Raw(pct)}, read {got}; writing again"); Ddc.Write(Key, handle, Raw(pct)); }
            }
            return 0;
        }

        if (contrast) return ContrastStep();

        if (pre is int pv)
        {
            if (!Ddc.Write(Key, handle, pv, PresetCode)) return Failed("preset write");
            lock (gate) { if (presetWrite == pv) { presetWrite = null; presetLast = false; } picRead = true; }
            Thread.Sleep(500);   // the monitor switches modes; give it time before the next command
            Succeeded(answered: false);
            return 0;
        }

        if (pw is { } w)
        {
            bool dimmed;
            lock (gate) { dimmed = w.Key == Ddc.Contrast && contrastBase != null; if (dimmed) picWrites.Remove(w.Key); }
            if (dimmed) { SetPicture(w.Key, w.Value); return 0; }   // dimming started meanwhile: becomes the level to return to
            int mv, gi = GainIndex(w.Key); double used;
            lock (gate) { mv = ToMonitor(w.Key, w.Value); used = gi >= 0 ? Expected(gi) : 1; }
            if (!Ddc.Write(Key, handle, mv, w.Key)) return Failed($"VCP {w.Key:X2} write");
            if (gi >= 0) lock (gate) applied[gi] = used;
            lock (gate) { if (picWrites.TryGetValue(w.Key, out var x) && x == w.Value) picWrites.Remove(w.Key); picRead = true; }
            Thread.Sleep(60);
            Succeeded(answered: false);
            return 0;
        }

        // Brightness before picture values, so a monitor that won't give the picture still gets its brightness back after wake.
        if (!read) return PictureStep();

        if (!Ddc.Read(Key, handle, out var cur, out var mx))
        {
            lock (gate)
                if (readFails == 2 && restoring && !Software && want is int keep && target == null)
                {
                    // It woke up but won't say what its brightness is: send ours anyway.
                    target = keep;   // still checked against the monitor once it answers
                    Log.Write($"{Key}: no answer after waking, sending {keep}%");
                }
            return Failed("read", isRead: true);
        }
        int? fix = null;
        lock (gate)
        {
            max = mx; wantRead = false;
            bool r = restoring; restoring = false;
            // A monitor that is still waking may reset after the first read: look again a bit later.
            if (r && --restoreChecks > 0)
                new Timer(_ => { lock (gate) { restoring = true; wantRead = true; } wake.Set(); }, null, 4000, Timeout.Infinite);
            if (target == null)
            {
                // The MSI goes back to its own saved brightness whenever its display turns off: put ours back.
                if (r && want is int keep && Math.Abs(cur - Raw(keep)) > 1) target = fix = keep;
                else if (Value >= 0 || Value == Unknown) want = Value = (int)Math.Round(cur * 100.0 / mx);
            }
        }
        if (fix != null) Log.Write($"{Key}: monitor came back at {cur}, restoring {fix}%");
        Succeeded();
        return 0;
    }

    int ContrastStep()
    {
        double f;
        lock (gate)
        {
            f = contrastFactor;
            if (contrastBase == null && f >= 1) { contrastPending = false; return 0; }
        }
        if (contrastBase == null)
        {
            if (!Ddc.Read(Key, handle, out var c, out _, Ddc.Contrast)) return Failed("contrast read", isRead: true);
            ContrastBaseChanged?.Invoke(this, c);   // on disk before the first change
            lock (gate) contrastBase = c;
            Thread.Sleep(60);
        }
        int want = (int)Math.Round(contrastBase.Value * f);
        if (!Ddc.Write(Key, handle, want, Ddc.Contrast)) return Failed("contrast write");
        Thread.Sleep(80);
        if (f >= 1)
        {
            // Only forget the original once the monitor confirms it is back.
            if (!Ddc.Read(Key, handle, out var got, out _, Ddc.Contrast) || got != want) return Failed("contrast restore", isRead: true);
            ContrastBaseChanged?.Invoke(this, null);
            lock (gate) contrastBase = null;
        }
        lock (gate) if (contrastFactor == f) contrastPending = false;
        Succeeded(answered: f >= 1);
        return 0;
    }

    int PictureStep()
    {
        if (wake.WaitOne(150)) return 0;   // a drag is still sending values: read once it stops
        Thread.Sleep(60);                 // give the monitor a moment to apply the last write
        int ok = 0;
        // Preset first: whether RGB is tinted depends on it.
        foreach (var code in PictureCodes.Select(c => c.Code).Prepend(PresetCode))
        {
            lock (gate) if (picWrites.Count > 0 || presetWrite != null || target != null) return 0;
            int cur = 0, max = 0; bool got = false;
            for (int i = 0; i < 2 && !got; i++) { got = Ddc.Read(Key, handle, out cur, out max, code); Thread.Sleep(40); }
            if (!got || max <= 0) continue;
            ok++;
            bool contrastBack = false;
            lock (gate)
            {
                if (code == Ddc.Contrast && noContrast) { noContrast = false; contrastBack = true; }
                if (code == Ddc.Contrast && contrastBase != null) cur = contrastBase.Value;   // show the undimmed level
                if (!pic.ContainsKey(code)) pic[code] = (cur, max);   // max needed by the conversion below
                cur = FromMonitor(code, cur);                          // untinted: the user's own value
                pic[code] = (cur, max);
                picOriginal.TryAdd(code, (cur, max));
            }
            if (contrastBack) ControlChanged?.Invoke(this);
        }
        if (ok == 0) return Failed("picture read", isRead: true);
        Dictionary<byte, int>? fix = null;
        var table = ColorPresets;
        lock (gate)
        {
            picRead = false; PictureTried = true;
            if (picRestore)
            {
                picRestore = false;
                var diff = picWant.Where(k => pic.TryGetValue(k.Key, out var p) && p.Cur != k.Value).ToList();
                if (diff.Count > 0)
                {
                    fix = diff.Where(k => k.Key != PresetCode).ToDictionary(k => k.Key, k => k.Value);
                    // Always include the preset, so RGB is only written when the wanted preset is custom.
                    if (table != null && picWant.TryGetValue(PresetCode, out var pr) && table.FirstOrDefault(x => x.Read == pr) is { Name: not null } e)
                        fix[PresetCode] = e.Write;
                }
                foreach (var p in pic) picWant.TryAdd(p.Key, p.Value.Cur);
            }
            else foreach (var p in pic) picWant[p.Key] = p.Value.Cur;   // adopt changes made with the monitor's buttons
            if (fix == null) QueueTintLocked();   // e.g. first read at night, or preset switched to custom
        }
        if (fix is { Count: > 0 })
        {
            Log.Write($"{Key}: picture reset on wake, restoring " + string.Join(" ", fix.Select(f => $"{f.Key:X2}={f.Value}")));
            ApplyPicture(fix);
        }
        Succeeded();
        return 0;
    }

    int Raw(int pct) => (int)Math.Round(pct * max / 100.0);

    /// <param name="answered">True when the monitor replied to something; a write that went out isn't a reply.</param>
    void Succeeded(bool answered = true)
    {
        bool first = false, back = false;
        lock (gate)
        {
            int n = answered ? Math.Max(fails, readFails) : fails;
            if (n > 0) Log.Write($"{Key}: {(answered || readFails == 0 ? "answering" : "taking commands")} again after {n} failed attempts");
            fails = 0; writesWork = true;
            if (answered) { readFails = 0; readAfter = 0; first = !this.answered; this.answered = true; }
            if (answered && Software)
            {
                Software = false; back = true;
                Log.Write($"{Key}: answers after all, using its own brightness");
            }
            if (attached) State = MonState.Ready;
        }
        if (first) Answered?.Invoke(this);
        if (back) ControlChanged?.Invoke(this);
        Changed?.Invoke(this);
    }

    int Failed(string what, bool isRead = false)
    {
        int error = Ddc.LastError;
        Ddc.Close(handle); handle = IntPtr.Zero;
        int n, wait;
        bool changed = false;
        lock (gate)
        {
            if (!isRead) writesWork = false;
            n = isRead ? ++readFails : ++fails;
            // One-off misses are normal on DDC; only tell the user once it persists.
            if (n >= 3 && attached && !writesWork && !Software) State = MonState.Connecting;
            if (!Software && !answered && attached && fails + readFails >= 6)
            {
                // Still asked now and then (and on wake or when the panel opens), in case it was only slow to start.
                Software = changed = true;
                State = MonState.Ready;
                if (Value == Unknown) Value = 100;
                restoring = true;   // if it does answer later, it gets the brightness chosen by then (or keeps its own if none was)
                target = null; picWrites.Clear(); presetWrite = null; contrastPending = false; picRead = false; PictureTried = true; wantRead = true;
                Log.Write($"{Key}: never answered, dimming the picture instead");
            }
            if (what == "contrast read" && n >= 3 && !noContrast)
            {
                noContrast = changed = true; contrastPending = false;
                Log.Write($"{Key}: won't tell its contrast, dimming with an overlay instead");
            }
            // Waking, reconnecting, opening the panel or moving a slider tries again at once, so the pauses can be long.
            wait = isRead
                ? n switch { <= 2 => 150, <= 5 => 2000, <= 8 => 15000, _ => 300000 }
                : n switch { <= 2 => 150, <= 6 => 500, <= 20 => 2000, <= 40 => 10000, _ => 60000 };
            if (isRead) readAfter = Environment.TickCount64 + wait;
        }
        if (n is 1 or 3 || n % 20 == 0) Log.Write($"{Key}: {what} failed (attempt {n}, error {error:X8})");
        if (changed) ControlChanged?.Invoke(this);
        Changed?.Invoke(this);
        return isRead ? 0 : wait;   // reads wait through readAfter, so other work isn't held up
    }
}
