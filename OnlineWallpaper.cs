using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Brightness;

/// <summary>Daily wallpapers made by people: public-domain paintings from the Cleveland Museum of Art and
/// featured photographs from Wikimedia Commons. Neither needs an account or key. A small preview of each
/// candidate is measured to sort it: light and blue for the day, dark and warm (no blue) for the night.
/// Each monitor gets one that fits its shape, cropped to its exact size. What was used is remembered so
/// pictures only repeat once every one that fits has been used.</summary>
static class OnlineWallpaper
{
    public sealed class Item
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public string Credit { get; set; } = "";       // artist or photographer, and license
        public string Page { get; set; } = "";
        public string Thumb { get; set; } = "";        // small preview, for measuring
        public string Full { get; set; } = "";
        public int W { get; set; }                     // size of Full
        public int H { get; set; }
        public bool Night { get; set; }                // a night, dusk or sunset scene (only these are used at night)
    }

    public sealed class Credit
    {
        public string Title { get; set; } = "";
        public string By { get; set; } = "";
        public string Page { get; set; } = "";
    }

    sealed class Store
    {
        public int Version { get; set; }
        public DateTime Fetched { get; set; }
        public List<Item> Items { get; set; } = new();
        public Dictionary<string, double[]> Look { get; set; } = new();     // id -> measured brightness, share of blue, red, blue
        public HashSet<string> Bad { get; set; } = new();                    // gone from the source, or unreadable
        public Dictionary<string, string> Used { get; set; } = new();       // id -> date used
        public Dictionary<string, Credit> Files { get; set; } = new();      // picture file name -> credit
    }

    static readonly string StoreFile = Path.Combine(Settings.Dir, "online-wallpapers.json");
    static readonly object gate = new();       // the store and what's being picked; held while previews are fetched: never take it on the UI thread
    static readonly object loadGate = new();   // only held while the store file is read
    static Store? store;
    static volatile Dictionary<string, Credit>? credits;   // a copy of store.Files, replaced and never changed, for the panel
    static readonly HttpClient http = MakeClient();
    static DateTime lastFailure;

    /// <summary>When the last download failed (no network, say). The painted picture is used meanwhile.</summary>
    public static DateTime LastFailure => lastFailure;
    public static void ClearFailure() { lastFailure = default; refusals = 0; }
    static int refusals;

    /// <summary>How long to leave the sites alone: 10 minutes without a network, but twice as long each time a site
    /// itself refuses (up to 6 hours), so many copies of the app don't keep knocking on a site that is struggling.</summary>
    static TimeSpan Pause => TimeSpan.FromMinutes(refusals == 0 ? 10 : Math.Min(360, 10 * Math.Pow(2, refusals - 1)));
    public static bool RetryDue => lastFailure != default && DateTime.Now - lastFailure > Pause;
    static void Failed(HttpRequestException? ex)
    {
        bool again = DateTime.Now - lastFailure < TimeSpan.FromSeconds(30);   // the other monitor's download, failing along with this one
        lastFailure = DateTime.Now;
        if (!again) refusals = ex?.StatusCode != null ? Math.Min(refusals + 1, 10) : 0;
    }

    /// <summary>This one picture is gone. Anything else (403, 429, 5xx) is about the site, not the picture.</summary>
    static bool Gone(HttpRequestException ex) => ex.StatusCode is System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.Gone;

    static HttpClient MakeClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd(About.UserAgent);
        return h;
    }

    const int StoreVersion = 3;

    static Store Load()
    {
        lock (loadGate)
        {
            if (credits == null) { store = ReadStore(); credits = new(store.Files); }
            return store!;
        }
    }

    static Store ReadStore()
    {
        Store? store = null;
        try { if (File.Exists(StoreFile)) store = JsonSerializer.Deserialize<Store>(File.ReadAllText(StoreFile)); }
        catch (Exception ex) { Log.Error("online wallpaper: store unreadable, starting over", ex); }
        if (store != null && store.Version != StoreVersion) store = new Store { Used = store.Used, Files = store.Files, Look = store.Look, Bad = store.Bad };
        return store ?? new Store { Version = StoreVersion };
    }

    static void SaveStore()
    {
        try
        {
            Directory.CreateDirectory(Settings.Dir);
            var tmp = StoreFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(store));
            File.Move(tmp, StoreFile, true);
        }
        catch (Exception ex) { Log.Error("online wallpaper", ex); }
    }

    /// <summary>Title, artist and source page of a picture this made. Doesn't wait for downloads, so the panel can
    /// open during one.</summary>
    public static Credit? CreditFor(string file)
    {
        if (credits == null) Load();
        return credits!.TryGetValue(Path.GetFileName(file), out var c) ? c : null;
    }

    static readonly HashSet<string> taken = new();   // being downloaded for another monitor right now

    /// <summary>Picks, downloads, crops and saves a picture for one monitor. False if it couldn't
    /// (no network, or nothing suitable); the caller paints one instead. Monitors can be done side by side: only the
    /// picking goes one at a time.</summary>
    public static bool Make(DateTime date, bool dark, int reroll, int monitor, int W, int H, string path, bool remember = true, Action<string, double?>? report = null)
    {
        string want = dark ? "night" : "day";
        string slot = $"{date:yyyy-MM-dd}|{want}|{reroll}|{monitor}";
        int measured = 0;
        while (true)
        {
            Item? it = null;
            try
            {
                report?.Invoke("choosing a picture", null);
                lock (gate)
                {
                    if (lastFailure != default && !RetryDue) return false;   // just failed: don't ask again for the next monitor
                    var s = Load();
                    if (!Listed(s)) return false;
                    it = Choose(s, want, slot, W, H, ref measured);
                    if (it == null)
                    {
                        SaveStore();
                        Log.Write($"online wallpaper: nothing suitable for {want} {W}x{H} (measured {measured})");
                        return false;
                    }
                    taken.Add(it.Id);
                }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                report?.Invoke("downloading", 0);
                var data = Get(FullFor(it, W, H), report == null ? null : p => report("downloading", p));
                report?.Invoke("fitting it to the screen", null);
                SaveCropped(data, W, H, path);
                lock (gate)
                {
                    var s = Load();
                    if (remember)
                    {
                        s.Used[it.Id] = $"{date:yyyy-MM-dd}";
                        s.Files[Path.GetFileName(path)] = new Credit { Title = it.Title, By = it.Credit, Page = it.Page };
                    }
                    foreach (var f in s.Files.Keys.Where(f => !File.Exists(Path.Combine(WallpaperMaker.Folder, f))).ToList()) s.Files.Remove(f);
                    credits = new(s.Files);
                    SaveStore();
                }
                Log.Write($"online wallpaper: {Path.GetFileName(path)} = \"{it.Title}\" ({it.Credit}) in {sw.ElapsedMilliseconds} ms after measuring {measured}");
                return true;
            }
            catch (HttpRequestException ex) when (Gone(ex) && it != null)
            {
                Log.Write($"online wallpaper: {it.Id}: {ex.Message}");
                lock (gate) Load().Bad.Add(it.Id);   // gone from the source: pick another
            }
            catch (HttpRequestException ex) { Log.Write("online wallpaper: download failed: " + ex.Message); lock (gate) { Failed(ex); SaveStore(); } return false; }
            catch (OperationCanceledException) { Log.Write("online wallpaper: download timed out"); lock (gate) { Failed(null); SaveStore(); } return false; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The connection broke off, the disk is full or Windows guards the folder: no other picture would do better.
                Log.Write("online wallpaper: couldn't download or save: " + ex.Message); lock (gate) Failed(null); return false;
            }
            catch (Exception ex) when (it != null) { Log.Error($"online wallpaper: {it.Id}", ex); lock (gate) Load().Bad.Add(it.Id); }
            finally { if (it != null) lock (gate) taken.Remove(it.Id); }
        }
    }

    /// <summary>Makes sure there's a list to pick from. Call under gate.</summary>
    static bool Listed(Store s)
    {
        try
        {
            if (s.Items.Count < 50) Refresh(s);   // first time: nothing to pick from yet
            else if (DateTime.Now - s.Fetched > TimeSpan.FromDays(30) && !refreshing)
            {
                refreshing = true;   // monthly: pick from the old list meanwhile
                Task.Run(() =>
                {
                    try { var (items, whole) = Collect(); lock (gate) { Adopt(s, items, whole); SaveStore(); } }
                    catch (Exception ex) { Log.Write("online wallpaper: list refresh failed: " + ex.Message); }
                    finally { refreshing = false; }
                });
            }
        }
        catch (Exception ex)
        {
            Log.Write("online wallpaper: list refresh failed: " + ex.Message);
            if (s.Items.Count == 0) { Failed(ex as HttpRequestException); return false; }
        }
        return true;
    }

    /// <summary>What to use next, best first. Those not measured yet are among them. Call under gate.</summary>
    static List<Item> Order(Store s, string want, string slot, int W, int H) => s.Items
        .Where(i => (want == "day" || i.Night) && Fits(i, W, H, .36, 2.05) && !s.Bad.Contains(i.Id) && !taken.Contains(i.Id)
                    && (!s.Look.TryGetValue(i.Id, out var lk) || Kind(lk) == want))
        // unused ones first; once a small pool (the portrait monitor's) runs out, the longest-unused come back
        .OrderBy(i => s.Used.TryGetValue(i.Id, out var u) ? u : "")
        // a good fit first; a tighter crop or softer picture before repeating one
        .ThenBy(i => Fits(i, W, H, .55, 1.3) ? 0 : 1)
        .ThenBy(i => s.Look.ContainsKey(i.Id) ? 0 : 1)   // known to be right: no waiting while others are looked at
        .ThenBy(i => Hash(slot + "|" + i.Id))
        .ToList();

    static Item? Choose(Store s, string want, string slot, int W, int H, ref int measured)
    {
        var order = Order(s, want, slot, W, H);
        for (int n = 0; n < order.Count; n++)
        {
            if (!s.Look.TryGetValue(order[n].Id, out var look))
            {
                if (measured >= 48) continue;   // enough looking: one that was used before, then
                // fetch the previews of this and the next few unmeasured ones at once
                var batch = order.Skip(n).Where(x => !s.Look.ContainsKey(x.Id) && !s.Bad.Contains(x.Id)).Take(6).ToList();
                measured += batch.Count;
                Note(s, batch, Previews(batch));
                if (!s.Look.TryGetValue(order[n].Id, out look)) continue;
            }
            if (Kind(look) == want) return order[n];
        }
        return null;
    }

    static byte[]?[] Previews(List<Item> batch) => Task.WhenAll(batch.Select(b => Task.Run(() => Preview(b.Thumb)))).GetAwaiter().GetResult();

    static void Note(Store s, List<Item> batch, byte[]?[] got)
    {
        for (int k = 0; k < batch.Count; k++)
            if (got[k] is { } bytes)
                try { s.Look[batch[k].Id] = Measure(bytes); } catch { s.Bad.Add(batch[k].Id); }
            else s.Bad.Add(batch[k].Id);
    }

    static int lookingAhead;

    /// <summary>In the background, once nobody is waiting: measures enough previews that the next few day and night
    /// pictures can be picked without looking at any first. Small downloads (about 25 KB each), a few at a time.</summary>
    public static void LookAhead(IEnumerable<(int W, int H)> sizes)
    {
        if (Interlocked.Exchange(ref lookingAhead, 1) == 1) return;
        var all = sizes.Distinct().ToList();
        Task.Run(() =>
        {
            int looked = 0;
            try
            {
                foreach (var (W, H) in all)
                    foreach (var want in new[] { "day", "night" })
                        for (int round = 0; round < 6; round++)
                        {
                            Thread.Sleep(1000);
                            Store s; List<Item> batch;
                            lock (gate)
                            {
                                if (lastFailure != default) return;
                                s = Load();
                                var order = Order(s, want, "", W, H);
                                if (order.Take(3).All(i => s.Look.ContainsKey(i.Id))) break;
                                batch = order.Where(i => !s.Look.ContainsKey(i.Id)).Take(6).ToList();
                            }
                            var got = Previews(batch);
                            lock (gate) { Note(s, batch, got); SaveStore(); }
                            looked += batch.Count;
                        }
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException) { Log.Write("online wallpaper: looking ahead: " + ex.Message); }
            catch (Exception ex) { Log.Error("online wallpaper: looking ahead", ex); }
            finally
            {
                if (looked > 0) Log.Write($"online wallpaper: looked ahead at {looked} previews");
                Interlocked.Exchange(ref lookingAhead, 0);
            }
        });
    }

    // ---------------- choosing ----------------

    /// <summary>Whether filling the screen keeps at least this share of the picture and enlarges it at most this much.
    /// Sites offer at most 3840 pixels across, so 5K and 8K screens always need some enlarging.</summary>
    static bool Fits(Item i, int W, int H, double minKept, double maxScale)
    {
        if (i.W <= 0 || i.H <= 0) return false;
        double a = (double)i.W / i.H, m = (double)W / H;
        double kept = Math.Min(a / m, m / a);
        double scale = Math.Max((double)W / i.W, (double)H / i.H);
        return kept >= minKept && scale <= maxScale;
    }

    /// <summary>The smallest size on offer that still fills the screen sharply (Commons has 1920 as well as 3840).</summary>
    static string FullFor(Item i, int W, int H) =>
        i.W == 3840 && i.Full.Contains("/3840px-") && W <= 1920 && H <= i.H / 2 ? i.Full.Replace("/3840px-", "/1920px-") : i.Full;

    static ulong Hash(string s)
    {
        ulong h = 14695981039346656037;
        foreach (char c in s) { h ^= c; h *= 1099511628211; }
        return h;
    }

    /// <summary>"day" (light, and blue is a real part of it), "night" (dark, with no blue cast) or "none".</summary>
    static string Kind(double[] m)
    {
        double L = m[0], blueFrac = m[1], R = m[2], B = m[3];
        if (L >= .42 && blueFrac >= .18 && B >= R - .02) return "day";
        if (L <= .30 && L >= .03 && blueFrac <= .14 && R >= B * .95) return "night";
        return "none";
    }

    static double[] Measure(byte[] data)
    {
        var px = Pixels(data, 64, out int n);
        double sumL = 0, sumR = 0, sumB = 0; int blue = 0;
        for (int i = 0; i < n; i++)
        {
            double b = px[i * 4] / 255.0, g = px[i * 4 + 1] / 255.0, r = px[i * 4 + 2] / 255.0;
            sumL += .2126 * r + .7152 * g + .0722 * b; sumR += r; sumB += b;
            if (b > r * 1.15 + .03 && b >= g - .03) blue++;
        }
        return new[] { Math.Round(sumL / n, 3), Math.Round((double)blue / n, 3), Math.Round(sumR / n, 3), Math.Round(sumB / n, 3) };
    }

    static byte[] Pixels(byte[] data, int width, out int n)
    {
        var bi = new BitmapImage();
        bi.BeginInit(); bi.StreamSource = new MemoryStream(data); bi.DecodePixelWidth = width; bi.CacheOption = BitmapCacheOption.OnLoad; bi.EndInit(); bi.Freeze();
        var conv = new FormatConvertedBitmap(bi, PixelFormats.Bgr32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight; n = w * h;
        var px = new byte[n * 4];
        conv.CopyPixels(px, w * 4, 0);
        return px;
    }

    /// <summary>Scales to cover the monitor (high-quality resampling) and crops the middle.</summary>
    static void SaveCropped(byte[] data, int W, int H, string path)
    {
        var probe = BitmapFrame.Create(new MemoryStream(data), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        int sw = probe.PixelWidth, sh = probe.PixelHeight;
        double scale = Math.Max((double)W / sw, (double)H / sh);
        int dw = Math.Max(W, (int)Math.Ceiling(sw * scale)), dh = Math.Max(H, (int)Math.Ceiling(sh * scale));
        var bi = new BitmapImage();
        bi.BeginInit(); bi.StreamSource = new MemoryStream(data); bi.DecodePixelWidth = dw; bi.DecodePixelHeight = dh;
        bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; bi.EndInit(); bi.Freeze();
        var conv = new FormatConvertedBitmap(bi, PixelFormats.Bgr32, null, 0);
        var crop = new CroppedBitmap(conv, new Int32Rect((conv.PixelWidth - W) / 2, (conv.PixelHeight - H) / 2, W, H));
        var enc = new JpegBitmapEncoder { QualityLevel = 93 };
        enc.Frames.Add(BitmapFrame.Create(crop));
        var tmp = path + ".tmp";
        using (var fs = File.Create(tmp)) enc.Save(fs);
        File.Move(tmp, path, true);
    }

    static readonly Dictionary<string, DateTime> lastCall = new();
    static volatile bool refreshing;

    /// <summary>A preview, or null if it's gone from the source. No network, or a site refusing us, throws.</summary>
    static byte[]? Preview(string url)
    {
        try { return Get(url); }
        catch (HttpRequestException ex) when (Gone(ex)) { return null; }
    }

    static readonly int fakeSlow = int.TryParse(Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_SLOW"), out var ms) ? ms : 0;   // for testing: waits this long after each part of a download

    /// <summary>Calls to a site's search API go at least half a second apart (both sites ask for that);
    /// picture downloads don't wait. Waits and retries when asked to slow down.</summary>
    static byte[] Get(string url, Action<double>? progress = null)
    {
        bool api = url.Contains("/api");
        var host = new Uri(url).Host;
        for (int attempt = 0; ; attempt++)
        {
            if (api)
            {
                TimeSpan wait;
                lock (lastCall)
                {
                    var next = (lastCall.TryGetValue(host, out var t) ? t : default).AddMilliseconds(500);
                    var now = DateTime.Now;
                    wait = next > now ? next - now : TimeSpan.Zero;
                    lastCall[host] = now + wait;
                }
                if (wait > TimeSpan.Zero) Thread.Sleep(wait);
            }
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(45));   // for all of it: the client's own limit stops counting at the headers
            using var r = http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, limit.Token).GetAwaiter().GetResult();
            if ((int)r.StatusCode == 429 && attempt < 3)
            {
                var after = r.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5 * (attempt + 1));
                if (after <= TimeSpan.FromSeconds(30)) { Thread.Sleep(after < TimeSpan.Zero ? TimeSpan.Zero : after); continue; }
                // asked to wait longer than that: give up for now, Pause takes over
            }
            r.EnsureSuccessStatusCode();
            using var from = r.Content.ReadAsStreamAsync(limit.Token).GetAwaiter().GetResult();
            long size = r.Content.Headers.ContentLength ?? 0;
            var all = new MemoryStream((int)Math.Clamp(size, 0, 64 << 20)); var part = new byte[81920]; double told = 0;
            for (int n; (n = from.ReadAsync(part, limit.Token).AsTask().GetAwaiter().GetResult()) > 0;)
            {
                all.Write(part, 0, n);
                if (progress != null && fakeSlow > 0) Thread.Sleep(fakeSlow);
                if (progress != null && size > 0 && (double)all.Length / size is var done && done - told >= .03) progress(told = done);
            }
            return all.ToArray();
        }
    }

    static JsonDocument Json(string url) => JsonDocument.Parse(Get(url));

    // ---------------- the list ----------------

    // Wikimedia Commons: categories of featured and quality (community-reviewed) photographs; true = night scenes.
    static readonly (string Name, bool Night)[] CommonsCategories = {
        ("Featured pictures of landscapes", false), ("Featured pictures of mountains", false), ("Featured pictures of clouds", false),
        ("Featured pictures of snow", false), ("Featured pictures of natural phenomena", false), ("Featured pictures of skylines", false),
        ("Featured pictures of sunsets", true), ("Featured pictures of twilights", true), ("Featured pictures of the Milky Way", true),
        ("Featured pictures of aurora", true), ("Featured pictures of astronomy", true), ("Quality images of sunsets", true) };

    // Cleveland Museum of Art: public-domain paintings.
    static readonly string[] MuseumSearches = {
        "landscape", "seascape", "sky", "river", "mountains", "clouds", "snow", "harbor", "lake", "coast",
        "moonlight", "night", "evening", "sunset", "nocturne", "fire", "candle", "twilight" };

    static void Refresh(Store s)
    {
        var (items, whole) = Collect();
        Adopt(s, items, whole);
        s.Version = StoreVersion;
        SaveStore();
    }

    /// <summary>Takes a new list. If part of it couldn't be fetched, what was known before is kept and it's fetched again tomorrow.</summary>
    static void Adopt(Store s, List<Item> items, bool whole)
    {
        if (!whole) { var have = items.Select(i => i.Id).ToHashSet(); items.AddRange(s.Items.Where(i => !have.Contains(i.Id))); }
        s.Items = items;
        s.Fetched = whole ? DateTime.Now : DateTime.Now.AddDays(-29);
    }

    /// <summary>The list of candidates from both sites (fetched side by side), and whether all of it could be had.</summary>
    static (List<Item> Items, bool Whole) Collect()
    {
        int missed = 0;
        // A site that refuses once will refuse the rest too: stop asking.
        bool Stop(string what, Exception ex) { Interlocked.Increment(ref missed); Log.Write($"online wallpaper: {what}: {ex.Message}"); return ex is HttpRequestException h && !Gone(h); }
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var photos = Task.Run(() =>
        {
            var d = new Dictionary<string, Item>();
            foreach (var (cat, night) in CommonsCategories)
                try { foreach (var it in Commons(cat, night)) if (!d.TryAdd(it.Id, it) && night) d[it.Id].Night = true; }
                catch (Exception ex) { if (Stop($"Commons \"{cat}\"", ex)) break; }
            return d;
        });
        var paintings = Task.Run(() =>
        {
            var d = new Dictionary<string, Item>();
            foreach (var q in MuseumSearches)
                try { foreach (var it in Museum(q)) d.TryAdd(it.Id, it); }
                catch (Exception ex) { if (Stop($"museum \"{q}\"", ex)) break; }
            return d;
        });
        var items = photos.Result.Values.Concat(paintings.Result.Values).ToList();
        if (items.Count == 0) throw new HttpRequestException("no pictures from either source");
        Log.Write($"online wallpaper: list refreshed in {sw.Elapsed.TotalSeconds:0} s, {photos.Result.Count} photos and {paintings.Result.Count} paintings, {items.Count(i => i.Night)} of them night scenes");
        return (items, missed == 0);
    }

    static IEnumerable<Item> Commons(string category, bool night)
    {
        string? cont = null;
        for (int page = 0; page < 6; page++)
        {
            var url = "https://commons.wikimedia.org/w/api.php?action=query&format=json&generator=categorymembers&gcmtype=file&gcmlimit=100"
                    + "&gcmtitle=" + Uri.EscapeDataString("Category:" + category)
                    + "&prop=imageinfo&iiprop=url|size|mime|extmetadata&iiextmetadatafilter=Artist|LicenseShortName|ObjectName"
                    + (cont != null ? "&gcmcontinue=" + Uri.EscapeDataString(cont) : "");
            using var doc = Json(url);
            var root = doc.RootElement;
            if (root.TryGetProperty("query", out var q) && q.TryGetProperty("pages", out var pages))
                foreach (var p in pages.EnumerateObject())
                {
                    if (!p.Value.TryGetProperty("imageinfo", out var iis) || iis.GetArrayLength() == 0) continue;
                    var ii = iis[0];
                    if (Str(ii, "mime") != "image/jpeg") continue;
                    int w = ii.GetProperty("width").GetInt32(), h = ii.GetProperty("height").GetInt32();
                    var orig = Str(ii, "url").Split('?')[0];
                    var m = Regex.Match(orig, @"^https://upload\.wikimedia\.org/wikipedia/commons/(\w/\w\w/)([^/?]+)$");
                    if (!m.Success) continue;
                    // 330 and 3840 are among the sizes Commons serves (others are refused)
                    string Thumb(int tw) => $"https://thumb.wikimedia.org/wikipedia/commons/thumb/{m.Groups[1].Value}{m.Groups[2].Value}/{tw}px-{m.Groups[2].Value}";
                    // only standard sizes: Commons limits downloads of originals and odd sizes
                    int fw = w >= 3840 ? 3840 : w >= 1920 ? 1920 : 0;
                    if (fw == 0) continue;
                    string full = Thumb(fw); int fh = (int)Math.Round((double)h * fw / w);
                    var meta = ii.TryGetProperty("extmetadata", out var em) ? em : default;
                    string Meta(string k) => meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty(k, out var v) && v.TryGetProperty("value", out var vv) ? Clean(vv.GetString()) : "";
                    var title = Meta("ObjectName");
                    if (title == "") title = Clean(Path.GetFileNameWithoutExtension(p.Value.GetProperty("title").GetString()?[5..] ?? "").Replace('_', ' '));
                    var artist = Meta("Artist"); var lic = Meta("LicenseShortName");
                    yield return new Item
                    {
                        Id = "commons:" + m.Groups[2].Value, Title = title,
                        Credit = string.Join(" · ", new[] { artist, lic, "Wikimedia Commons" }.Where(x => x != "")),
                        Page = Str(ii, "descriptionurl"), Thumb = Thumb(330), Full = full, W = fw, H = fh,
                        Night = night || NightWords.IsMatch(title),
                    };
                }
            if (root.TryGetProperty("continue", out var c) && c.TryGetProperty("gcmcontinue", out var gc)) cont = gc.GetString();
            else yield break;
        }
    }

    static IEnumerable<Item> Museum(string query)
    {
        using var doc = Json("https://openaccess-api.clevelandart.org/api/artworks/?type=Painting&cc0=1&has_image=1&limit=150&fields=id,title,creators,url,images&q=" + Uri.EscapeDataString(query));
        foreach (var a in doc.RootElement.GetProperty("data").EnumerateArray())
        {
            if (!a.TryGetProperty("images", out var im) || im.ValueKind != JsonValueKind.Object) continue;
            if (!im.TryGetProperty("print", out var pr) || pr.ValueKind != JsonValueKind.Object) continue;
            if (!im.TryGetProperty("web", out var web) || web.ValueKind != JsonValueKind.Object) continue;
            if (!int.TryParse(Str(pr, "width"), out var w) || !int.TryParse(Str(pr, "height"), out var h)) continue;
            var t = Str(a, "title");
            if (!Scene.IsMatch(t)) continue;
            string by = "";
            if (a.TryGetProperty("creators", out var cr) && cr.ValueKind == JsonValueKind.Array && cr.GetArrayLength() > 0)
                by = Regex.Replace(Str(cr[0], "description"), @"\s*\(.*$", "");
            yield return new Item
            {
                Id = "cma:" + a.GetProperty("id").GetRawText(), Title = Clean(Str(a, "title")),
                Credit = string.Join(" · ", new[] { by, "Cleveland Museum of Art", "public domain" }.Where(x => x != "")),
                Page = Str(a, "url"), Thumb = Str(web, "url"), Full = Str(pr, "url"), W = w, H = h,
                Night = NightWords.IsMatch(t),
            };
        }
    }

    // Painting titles that name a place rather than a person or a story.
    static readonly Regex Scene = new(@"\b(landscape|view|coast|sea|seascape|river|mountains?|harbou?r|lake|moonlight|moonlit|nocturne|sunset|sunrise|twilight|valley|forest|woods|sky|clouds|bay|beach|shore|falls|waterfall|snow|winter landscape|road|fields?|meadow|hills?|cliffs?|marsh|pond|stream|canal|bridge|village|island|glacier|storm|ocean|waves|boats|ships|mill|farm|pasture|vista|panorama|town|city|port|lagoon|dunes?|desert|lighthouse|wilderness|gorge|cascade|bank)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Titles of night, dusk and sunset scenes.
    static readonly Regex NightWords = new(@"\b(night|nocturne|moon|moonlight|moonlit|evening|sunset|dusk|twilight|stars?|starry|milky way|aurora|lanterns?|fireworks|blue hour|nacht|noche|nuit|notte|abend|soir)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    static string Str(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    static string Clean(string? html)
    {
        var t = System.Net.WebUtility.HtmlDecode(Regex.Replace(html ?? "", "<[^>]+>", " "));
        t = Regex.Replace(t, @"\s+", " ").Trim();
        return t.Length > 90 ? t[..87] + "…" : t;
    }
}
