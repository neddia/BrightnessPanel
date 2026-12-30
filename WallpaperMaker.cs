using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Brightness;

/// <summary>Makes a new pair of wallpapers every day: a light, blue one for the day and a dark one with no blue
/// for the night, both of the same place. Each monitor has its own strange thing in it, and gets its own picture at its exact size and orientation.
/// Worlds.Daily picks what's in them and paints them.</summary>
static class WallpaperMaker
{
    // BRIGHTNESS_PICTURES is for testing.
    public static readonly string Folder = Environment.GetEnvironmentVariable("BRIGHTNESS_PICTURES") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Daily wallpapers");
    /// <summary>South of the equator: seasons the other way round, and the moon too.</summary>
    public static bool South;
    static readonly object gate = new();

    public sealed record Mon(string Id, int X, int Y, int W, int H);

    /// <summary>Monitors as the wallpaper interface sees them (call on an STA thread).</summary>
    public static List<Mon> Monitors()
    {
        var list = new List<Mon>();
        var dw = (IDesktopWallpaper)new DesktopWallpaperClass();
        try
        {
            uint n = dw.GetMonitorDevicePathCount();
            for (uint i = 0; i < n; i++)
            {
                var id = dw.GetMonitorDevicePathAt(i);
                try { dw.GetMonitorRECT(id, out var r); if (r.R > r.L && r.B > r.T) list.Add(new(id, r.L, r.T, r.R - r.L, r.B - r.T)); }
                catch { /* monitor that's off */ }
            }
        }
        finally { Marshal.ReleaseComObject(dw); }
        return list.OrderBy(m => m.X).ThenBy(m => m.Y).ToList();
    }

    /// <summary>The same list for the panel, which can't call the wallpaper interface: Windows refuses that while it's
    /// in the middle of some messages, and the panel's thread often is.</summary>
    public static List<Mon> Screens() => System.Windows.Forms.Screen.AllScreens.Select(s => new Mon(s.DeviceName, s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height)).OrderBy(m => m.X).ThenBy(m => m.Y).ToList();

    // ---- what's being made right now, for the panel ----

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Doing, double? Part)> working = new();
    /// <summary>Something in Working changed; true when a picture was finished (or given up). Comes on any thread.</summary>
    public static event Action<bool>? Progressed;
    /// <summary>What's happening to this picture ("downloading", .45), or null.</summary>
    public static (string Doing, double? Part)? Working(DateTime date, bool dark, int reroll, int index, Mon m) => working.TryGetValue(FileFor(date, dark, reroll, index, m, ""), out var w) ? w : null;
    static void Report(string key, string doing, double? part = null) { working[key] = (doing, part); Progressed?.Invoke(false); }
    static void Done(string key) { if (working.TryRemove(key, out _)) Progressed?.Invoke(true); }

    /// <summary>The night of the 14th lasts until the morning of the 15th.</summary>
    public static DateTime PictureDate(bool dark, DateTime now) => dark && now.Hour < 12 ? now.Date.AddDays(-1) : now.Date;

    /// <summary>"Dunes · duck, as big as a tower · hand, floating": the place, and what's in it on each of these pictures, which know it themselves.</summary>
    public static string Caption(IEnumerable<string> files)
    {
        var parts = new List<string>();
        foreach (var f in files)
            try
            {
                using var fs = File.OpenRead(f); var title = (BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].Metadata as BitmapMetadata)?.Title;
                foreach (var p in (title ?? "").Split(" · ", StringSplitOptions.RemoveEmptyEntries)) if (!parts.Contains(p)) parts.Add(p);
            }
            catch { /* being written, or not a picture any more */ }
        return parts.Count > 0 ? string.Join(" · ", parts) : "generated";
    }

    static (byte[] Pixels, string Title) Paint(DateTime date, bool dark, int reroll, int monitor, int monitors, int w, int h) => Crew.Run(() => Worlds.Daily.Paint(date, dark, reroll, monitor, monitors, w, h, South));

    static readonly int fakeFails = int.TryParse(Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_PAINT_FAIL"), out var n) ? n : 0;   // for testing: this many tries fail

    /// <summary>What's painted follows from the date, so a picture that fails would fail all day. Then a different one is
    /// painted in its place, the same one each time (and mostly by day as by night).</summary>
    static (byte[] Pixels, string Title) PaintOrAnother(DateTime date, bool dark, int reroll, int monitor, int monitors, int w, int h)
    {
        for (int k = 0; ; k++)
            try
            {
                if (k < fakeFails) throw new InvalidOperationException("test: painting failed");
                return Paint(date, dark, reroll + k * 1000, monitor, monitors, w, h);
            }
            catch (Exception ex) when (k < 3 && ex is not OutOfMemoryException)
            {
                Log.Error($"wallpaper: painting {Slot(date, dark, reroll)} - {monitor + 1} failed (try {k + 1}), trying a different one", ex);
            }
    }

    static string Slot(DateTime date, bool dark, int reroll) => $"{date:yyyy-MM-dd} {(dark ? "night" : "day")}{(reroll > 0 ? $" v{reroll + 1}" : "")}";

    // JPEG at top quality: Windows puts it up in half the time a PNG takes, and it saves much faster too. (Older versions
    // made .png and " painted.png", which are not used any more.)
    const string Painted = " painted.jpg";
    /// <summary>A photo or painting from online, not one generated here.</summary>
    public static bool IsOnline(string file) => file.EndsWith(".jpg") && !file.EndsWith(Painted);

    /// <summary>Ends in Painted = generated here, just .jpg = a photo or painting from online.</summary>
    static string FileFor(DateTime date, bool dark, int reroll, int index, Mon m, string ext) =>
        Path.Combine(Folder, $"{Slot(date, dark, reroll)} - {index + 1} ({m.W}x{m.H}){ext}");

    // Generated pictures that stand in because the sites had nothing that fits (found out since the app started).
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> nothingFits = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>With online on: whether this generated picture will do for now. It does if a download just failed or nothing
    /// fits, but not if it's only there because Generated was on before.</summary>
    static bool StandsIn(string painted) => !RetryDue && (OnlineWallpaper.LastFailure != default || nothingFits.ContainsKey(Path.GetFileName(painted)));

    /// <summary>Monitor id to picture file; makes the ones that don't exist yet. With online on, each monitor gets a
    /// photo or painting; if that can't be had right now (no network), a generated one stands in and online is
    /// tried again on a later call, once RetryDue.</summary>
    public static Dictionary<string, string> Ensure(DateTime date, bool dark, int reroll, List<Mon> mons, bool online)
    {
        // While another call is painting, look now and then whether it has made these too: waiting for it to finish
        // would mean waiting for the pair that isn't on screen as well.
        while (!Monitor.TryEnter(gate, 30))
            if (Ready(date, dark, reroll, mons, online) is { } made) return made;
        var map = new Dictionary<string, string>();
        var saves = new List<Task>(); bool anyMade = false;
        var keys = mons.Select((m, i) => FileFor(date, dark, reroll, i, m, "")).ToList();
        try
        {
            Directory.CreateDirectory(Folder);
            if (online)
            {
                // All monitors at once: it's mostly waiting for the sites.
                var need = Enumerable.Range(0, mons.Count).Where(i =>
                {
                    var painted = FileFor(date, dark, reroll, i, mons[i], Painted);
                    return !File.Exists(FileFor(date, dark, reroll, i, mons[i], ".jpg")) && (!File.Exists(painted) || !StandsIn(painted));
                }).ToList();
                foreach (var i in need) Report(keys[i], "waiting");
                Parallel.ForEach(need, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
                {
                    if (OnlineWallpaper.Make(date, dark, reroll, i, mons[i].W, mons[i].H, FileFor(date, dark, reroll, i, mons[i], ".jpg"), report: (doing, part) => Report(keys[i], doing, part))) { anyMade = true; Done(keys[i]); }
                    else if (OnlineWallpaper.LastFailure == default) nothingFits[Path.GetFileName(FileFor(date, dark, reroll, i, mons[i], Painted))] = true;
                });
            }
            for (int i = 0; i < mons.Count; i++) if (!File.Exists(FileFor(date, dark, reroll, i, mons[i], Painted)) && !(online && File.Exists(FileFor(date, dark, reroll, i, mons[i], ".jpg")))) Report(keys[i], "waiting");
            for (int i = 0; i < mons.Count; i++)
            {
                var painted = FileFor(date, dark, reroll, i, mons[i], Painted);
                var photo = FileFor(date, dark, reroll, i, mons[i], ".jpg");
                if (online && File.Exists(photo)) { map[mons[i].Id] = photo; continue; }
                if (!File.Exists(painted))
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var m = mons[i]; var key = keys[i]; anyMade = true;
                    Report(key, "painting");
                    var (px, title) = PaintOrAnother(date, dark, reroll, i, mons.Count, m.W, m.H); long took = sw.ElapsedMilliseconds; var how = Crew.Last;
                    // Saving keeps only one core busy, so the next picture is painted meanwhile.
                    saves.Add(Task.Run(() =>
                    {
                        sw.Restart(); Save(px, m.W, m.H, painted, title); Done(key);
                        Log.Write($"wallpaper: generated {Path.GetFileName(painted)} ({title}): painted in {took} ms {how}, saved in {sw.ElapsedMilliseconds} ms");
                    }));
                }
                map[mons[i].Id] = painted;
            }
            foreach (var s in saves) s.GetAwaiter().GetResult();   // the files have to be there before anyone uses them
            if (online && map.Values.All(IsOnline)) OnlineWallpaper.ClearFailure();
            if (online) OnlineWallpaper.LookAhead(mons.Select(m => (m.W, m.H)));
            Cleanup();
        }
        finally
        {
            try { Task.WaitAll(saves.ToArray()); } catch { /* thrown above, or painting failed first */ }
            Monitor.Exit(gate);
            foreach (var k in keys) Done(k);   // given up on
            saves.Clear();
            if (anyMade) GC.Collect(2, GCCollectionMode.Aggressive, true, true);   // also when it failed: a picture takes some 100 MB to paint or resize: give it back to Windows now, not some day
        }
        return map;
    }

    /// <summary>The pictures Ensure would give, if they're all there already; otherwise null.</summary>
    static Dictionary<string, string>? Ready(DateTime date, bool dark, int reroll, List<Mon> mons, bool online)
    {
        var map = new Dictionary<string, string>();
        for (int i = 0; i < mons.Count; i++)
        {
            var painted = FileFor(date, dark, reroll, i, mons[i], Painted);
            var photo = FileFor(date, dark, reroll, i, mons[i], ".jpg");
            if (online && File.Exists(photo)) map[mons[i].Id] = photo;
            else if (File.Exists(painted) && (!online || StandsIn(painted))) map[mons[i].Id] = painted;
            else return null;
        }
        return map;
    }

    /// <summary>A download failed a while ago: worth trying online again.</summary>
    public static bool RetryDue => OnlineWallpaper.RetryDue;

    /// <summary>One monitor's picture if it's there (for the panel's previews): with online on the online one, or a
    /// generated one that stands in for it; with it off only a generated one.</summary>
    public static string? Picture(DateTime date, bool dark, int reroll, int index, Mon m, bool online)
    {
        string painted = FileFor(date, dark, reroll, index, m, Painted), photo = FileFor(date, dark, reroll, index, m, ".jpg");
        if (online && File.Exists(photo)) return photo;
        return File.Exists(painted) && (!online || StandsIn(painted)) ? painted : null;
    }

    /// <summary>For testing: a few days of online picks into a folder, without marking them used.</summary>
    public static void OnlineSamples(string dir, int days, int w, int h)
    {
        Directory.CreateDirectory(dir);
        for (int d = 0; d < days; d++)
            foreach (var dark in new[] { false, true })
            {
                var date = DateTime.Today.AddDays(d);
                var f = Path.Combine(dir, $"{d} {(dark ? "night" : "day")} {w}x{h}.jpg");
                if (!OnlineWallpaper.Make(date, dark, 0, w > h ? 1 : 0, w, h, f, remember: false)) Log.Write($"samples: none for {f}");
            }
    }

    /// <summary>For testing: a few days of pictures, small, into a folder.</summary>
    public static void Samples(string dir, int days, int w, int h)
    {
        Directory.CreateDirectory(dir);
        for (int d = 0; d < days; d++)
            foreach (var dark in new[] { false, true })
            {
                var date = DateTime.Today.AddDays(d);
                var (px, title) = Paint(date, dark, 0, 0, 1, w, h); Save(px, w, h, Path.Combine(dir, $"{d} {(dark ? "night" : "day")} {title} {w}x{h}.png"));
            }
    }

    /// <summary>For testing: "new pairs" as they come out on a tall and a wide monitor, at a quarter of full size.</summary>
    public static void Pairs(string dir, DateTime date, int from, int to)
    {
        Directory.CreateDirectory(dir);
        for (int n = from; n < to; n++) foreach (var dark in new[] { false, true }) for (int i = 0; i < 2; i++)
        {
            var (w, h) = i == 0 ? (360, 640) : (640, 360);
            var (px, title) = Paint(date, dark, n, i, 2, w, h); Save(px, w, h, Path.Combine(dir, $"{n} {(dark ? 2 : 0) + i} {title}.png"));
        }
    }

    const long MostBytes = 2L << 30;

    /// <summary>Keeps two weeks of pictures, and less if they take over 2 GB (many "New pair"s); the last two days always
    /// stay. Anything you move into a subfolder (say "Keep") is left alone.</summary>
    static void Cleanup()
    {
        try
        {
            var today = DateTime.Today; long total = 0; int gone = 0;
            var dated = new List<(FileInfo File, DateTime Date)>();
            foreach (var f in new DirectoryInfo(Folder).GetFiles())
                if (f.Name.Length >= 10 && DateTime.TryParseExact(f.Name[..10], "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var d))
                {
                    if (f.Extension is ".png" or ".jpg") dated.Add((f, d));
                    else if ((f.Name.EndsWith(".jpg.tmp") || f.Name.EndsWith(".png.tmp")) && f.LastWriteTime < today.AddDays(-1)) Delete(f);   // the app was ended while saving
                }
            foreach (var (f, d) in dated.OrderByDescending(x => x.Date).ThenByDescending(x => x.File.LastWriteTimeUtc))
            {
                total += f.Length;
                if (d < today.AddDays(-14) || total > MostBytes && d < today.AddDays(-1)) Delete(f);
            }
            if (gone > 0) Log.Write($"wallpaper: deleted {gone} old pictures");

            void Delete(FileInfo f) { try { f.Delete(); gone++; } catch { /* in use: next time */ } }
        }
        catch (Exception ex) { Log.Error("wallpaper: cleaning up", ex); }
    }

    static void Save(byte[] px, int w, int h, string path, string title = "")
    {
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        BitmapEncoder enc = path.EndsWith(".png") ? new PngBitmapEncoder() : new JpegBitmapEncoder { QualityLevel = 100 };
        enc.Frames.Add(title == "" ? BitmapFrame.Create(bmp) : BitmapFrame.Create(bmp, null, new BitmapMetadata("jpg") { Title = title }, null));   // the panel reads it back
        var tmp = path + ".tmp";
        using (var fs = File.Create(tmp)) enc.Save(fs);
        File.Move(tmp, path, true);
    }

    // ---- Windows wallpaper interface ----

    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorId);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId, out Rect r);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
    }
    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int L, T, R, B; }
    [ComImport, Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD")] internal class DesktopWallpaperClass { }
}
