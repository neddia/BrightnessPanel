using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Brightness;

/// <summary>Makes a new pair of wallpapers every day: a light, blue one for the day and a dark one with no blue
/// for the night, both of the same place. Each monitor gets its own picture at its exact size and orientation.
/// Recipe picks what's in them, Painter paints them.</summary>
static class WallpaperMaker
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Daily wallpapers");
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

    /// <summary>The night of the 14th lasts until the morning of the 15th.</summary>
    public static DateTime PictureDate(bool dark, DateTime now) => dark && now.Hour < 12 ? now.Date.AddDays(-1) : now.Date;

    /// <summary>"Lake · a whale (rare)"</summary>
    public static string Caption(DateTime date, bool dark, int reroll) => Recipe.For(date, dark, reroll).Caption;

    static byte[] Paint(DateTime date, bool dark, int reroll, int monitor, int w, int h) => Painter.Paint(Recipe.For(date, dark, reroll), date, dark, monitor, w, h, South);

    static string Slot(DateTime date, bool dark, int reroll) => $"{date:yyyy-MM-dd} {(dark ? "night" : "day")}{(reroll > 0 ? $" v{reroll + 1}" : "")}";

    const string Painted = " painted.png";   // pictures from before Painter end in just .png, and are not used any more

    /// <summary>.png = generated here, .jpg = a photo or painting from online.</summary>
    static string FileFor(DateTime date, bool dark, int reroll, int index, Mon m, string ext) =>
        Path.Combine(Folder, $"{Slot(date, dark, reroll)} - {index + 1} ({m.W}x{m.H}){ext}");

    /// <summary>Monitor id to picture file; makes the ones that don't exist yet. With online on, each monitor gets a
    /// photo or painting; if that can't be had right now (no network), a generated one stands in and online is
    /// tried again on a later call, once RetryDue.</summary>
    public static Dictionary<string, string> Ensure(DateTime date, bool dark, int reroll, List<Mon> mons, bool online)
    {
        var map = new Dictionary<string, string>();
        lock (gate)
        {
            Directory.CreateDirectory(Folder);
            for (int i = 0; i < mons.Count; i++)
            {
                var png = FileFor(date, dark, reroll, i, mons[i], Painted);
                var jpg = FileFor(date, dark, reroll, i, mons[i], ".jpg");
                if (online)
                {
                    if (File.Exists(jpg)) { map[mons[i].Id] = jpg; continue; }
                    if ((!File.Exists(png) || RetryDue) && OnlineWallpaper.Make(date, dark, reroll, i, mons[i].W, mons[i].H, jpg)) { map[mons[i].Id] = jpg; continue; }
                }
                if (!File.Exists(png))
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    Save(Paint(date, dark, reroll, i, mons[i].W, mons[i].H), mons[i].W, mons[i].H, png);
                    Log.Write($"wallpaper: generated {Path.GetFileName(png)} ({Caption(date, dark, reroll)}) in {sw.ElapsedMilliseconds} ms");
                    GC.Collect(2, GCCollectionMode.Aggressive, true, true);   // a picture takes some 100 MB to paint: give it back to Windows now, not some day
                }
                map[mons[i].Id] = png;
            }
            if (online && map.Values.All(f => f.EndsWith(".jpg"))) OnlineWallpaper.ClearFailure();
            Cleanup();
        }
        return map;
    }

    /// <summary>A download failed a while ago: worth trying online again.</summary>
    public static bool RetryDue => OnlineWallpaper.RetryDue;

    /// <summary>The slot's files that exist (for the panel's previews): online ones first when online is on, only generated
    /// ones when it's off.</summary>
    public static List<string> Existing(DateTime date, bool dark, int reroll, bool online)
    {
        if (!Directory.Exists(Folder)) return new();
        var all = Directory.GetFiles(Folder, $"{Slot(date, dark, reroll)} - *.*").Where(f => f.EndsWith(Painted) || online && f.EndsWith(".jpg"));
        return all.GroupBy(f => Path.GetFileNameWithoutExtension(f.Replace(Painted, ".png")))
                  .Select(g => g.OrderBy(f => f.EndsWith(".jpg") ? 0 : 1).First())
                  .OrderBy(f => f).ToList();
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
                Save(Paint(date, dark, 0, 0, w, h), w, h, Path.Combine(dir, $"{d} {(dark ? "night" : "day")} {Caption(date, dark, 0)} {w}x{h}.png"));
            }
    }

    /// <summary>For testing: chosen scenes and finds ("Lake:whale:7:night"), into a folder.</summary>
    public static void Samples(string dir, int w, int h, IEnumerable<string> what)
    {
        Directory.CreateDirectory(dir); int n = 0;
        foreach (var s in what)
        {
            var p = s.Split(':'); bool dark = p[3] == "night"; var date = p.Length > 4 ? DateTime.Parse(p[4]) : DateTime.Today;
            var sw = System.Diagnostics.Stopwatch.StartNew(); var px = Painter.Paint(Recipe.Test(p[0], p[1], int.Parse(p[2]), dark), date, dark, 0, w, h);
            Save(px, w, h, Path.Combine(dir, $"{n++} {p[0]} {p[1]} {p[2]} {p[3]} {sw.ElapsedMilliseconds}ms.png"));
        }
    }

    /// <summary>Keeps two weeks of pictures. Anything you move into a subfolder (say "Keep") is left alone.</summary>
    static void Cleanup()
    {
        var cutoff = DateTime.Today.AddDays(-14);
        foreach (var f in Directory.GetFiles(Folder, "*.*").Where(f => f.EndsWith(".png") || f.EndsWith(".jpg")))
        {
            var name = Path.GetFileName(f);
            if (name.Length >= 10 && DateTime.TryParseExact(name[..10], "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out var d) && d < cutoff)
                try { File.Delete(f); } catch { }
        }
    }

    static void Save(byte[] px, int w, int h, string path)
    {
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, px, w * 4);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(bmp));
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
