using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Brightness;

enum UpdatePhase { None, Checking, Latest, Available, Downloading, Restarting, Failed }

/// <summary>Finds newer versions on the GitHub Releases page and, when asked, downloads one and swaps it in.
/// Windows doesn't let a running program overwrite its own file, so the new copy does the swap: it's started with
/// --replace, waits for this one to close, takes its place, and puts the old file back if the new one won't start.</summary>
sealed class Updater
{
    sealed record Release(Version Version, string Page, string Url, long Size, string Sha256);

    const string AssetName = "BrightnessPanel.exe";
    static readonly TimeSpan Stall = TimeSpan.FromSeconds(30);

    /// <summary>For testing: a stand-in for GitHub's answer, on this PC only.</summary>
    static readonly Uri? testFeed = Uri.TryCreate(Environment.GetEnvironmentVariable("BRIGHTNESS_UPDATE_FEED"), UriKind.Absolute, out var u) && u.IsLoopback ? u : null;
    public static bool Testing => testFeed != null;

    static readonly HttpClient http = MakeClient();
    static HttpClient MakeClient()
    {
        var h = new HttpClient { Timeout = Stall };   // for the answer to start; the download has its own limit
        h.DefaultRequestHeaders.UserAgent.ParseAdd(About.UserAgent);
        return h;
    }

    readonly App app;
    Release? found;
    Version? skipped;      // "Not now": left alone until the app is next opened
    DateTime nextCheck = DateTime.UtcNow + TimeSpan.FromMinutes(1);

    public Updater(App app) => this.app = app;

    public UpdatePhase Phase { get; private set; }
    public string Error { get; private set; } = "";
    public int Percent { get; private set; }
    /// <summary>The newer version, if one was found.</summary>
    public string? NewVersion => found?.Version.ToString(3);
    /// <summary>What the last update came to, told once when the app opens again.</summary>
    public string? Notice { get; set; }
    /// <summary>True when only the percentage moved.</summary>
    public event Action<bool>? Changed;

    bool Busy => Phase is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Restarting;
    void Set(UpdatePhase p, string error = "") { Phase = p; Error = error; Changed?.Invoke(false); }

    /// <summary>Every minute: looks for a new version shortly after the app starts and then once a day.</summary>
    public void Tick()
    {
        if (!app.Settings.UpdateCheck || Busy || DateTime.UtcNow < nextCheck) return;
        _ = Check(asked: false);
    }

    /// <param name="asked">The user asked, so say how it went. Otherwise only a new version shows.</param>
    public async Task Check(bool asked)
    {
        if (Busy) return;
        nextCheck = DateTime.UtcNow + TimeSpan.FromDays(1);
        if (asked) { skipped = null; Notice = null; Set(UpdatePhase.Checking); }
        try
        {
            var newest = await Latest();
            if (Busy && !asked) return;   // the user started something meanwhile
            bool newer = newest.Version > Version.Parse(About.Version);
            found = newer ? newest : null;
            if (newer) Log.Write($"update: version {newest.Version} is out");
            if (newer && newest.Version != skipped) Set(UpdatePhase.Available);
            else if (asked) Set(UpdatePhase.Latest);
        }
        catch (Exception ex)
        {
            Log.Error("update check", ex);
            nextCheck = DateTime.UtcNow + TimeSpan.FromHours(1);
            if (asked) Set(UpdatePhase.Failed, "Couldn't check for updates. Check your internet connection, then try again.");
        }
    }

    static async Task<Release> Latest()
    {
        var repo = new Uri(About.ProjectUrl).AbsolutePath.Trim('/');
        using var doc = JsonDocument.Parse(await http.GetStringAsync(testFeed ?? new Uri($"https://api.github.com/repos/{repo}/releases/latest")));
        var r = doc.RootElement;
        var tag = r.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var v)) throw new InvalidDataException($"release tag \"{tag}\" isn't a version number");
        v = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        foreach (var a in r.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != AssetName) continue;
            var url = a.GetProperty("browser_download_url").GetString() ?? "";
            var digest = a.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
            if (!digest.StartsWith("sha256:") || digest.Length != 7 + 64) throw new InvalidDataException("the release has no SHA-256 checksum");
            if (testFeed == null ? !url.StartsWith(About.ProjectUrl + "/releases/download/", StringComparison.OrdinalIgnoreCase) : !new Uri(url).IsLoopback)
                throw new InvalidDataException("unexpected download address " + url);
            return new Release(v, $"{About.ProjectUrl}/releases/tag/{Uri.EscapeDataString(tag)}", url, a.GetProperty("size").GetInt64(), digest[7..]);
        }
        throw new InvalidDataException($"release {tag} has no {AssetName}");
    }

    public void OpenPage()
    {
        var page = found?.Page ?? About.ProjectUrl + "/releases";
        if (Testing) Log.Write("test: would open " + page); else About.Open(page);
    }

    /// <summary>Shows a version that "Not now" put away.</summary>
    public void Offer() { if (!Busy) { skipped = null; Set(UpdatePhase.Available); } }

    public void NotNow() { skipped = found?.Version; Set(UpdatePhase.None); }

    /// <summary>The panel closed: results that were only worth reading once go away.</summary>
    public void Seen()
    {
        Notice = null;
        if (Phase == UpdatePhase.Latest) Phase = UpdatePhase.None;
        else if (Phase == UpdatePhase.Failed) Phase = found != null ? UpdatePhase.Available : UpdatePhase.None;
    }

    // Next to the app, so they're on the same drive and a folder that can't be written to shows up before downloading.
    static string Beside(string exe, string what) => Path.Combine(Path.GetDirectoryName(exe)!, Path.GetFileNameWithoutExtension(exe) + what);
    static string NewFile(string exe) => Beside(exe, ".update.exe");
    static string OldFile(string exe) => Beside(exe, ".before-update.exe");

    public async Task Install()
    {
        if (Busy || found is not { } r) return;
        var exe = Environment.ProcessPath!;
        var file = NewFile(exe);
        Percent = 0; Notice = null;
        Set(UpdatePhase.Downloading);
        try
        {
            FileStream save;
            try { save = File.Create(file); }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                Log.Error("update: can't write next to the app", ex);
                Set(UpdatePhase.Failed, "The app can't change files in its own folder, so download the new version from the Releases page and replace it yourself.");
                OpenPage();
                return;
            }
            using (save) await Download(r, save);
            Set(UpdatePhase.Restarting);
            await Task.Run(() => HandOver(file, exe));
            Log.Write($"update: closing so version {r.Version} can take over");
            app.CloseForUpdate(r.Version.ToString(3));
        }
        catch (Exception ex)
        {
            Log.Error("update", ex);
            try { File.Delete(file); } catch { }
            Set(UpdatePhase.Failed, ex switch
            {
                InvalidDataException => "The download didn't match the file on GitHub, so it was deleted. Nothing was changed.",
                HttpRequestException or OperationCanceledException => "The download didn't finish. Nothing was changed.",
                IOException => "The download couldn't be saved. Nothing was changed.",
                _ => "The new version couldn't be opened. Nothing was changed.",
            });
        }
    }

    async Task Download(Release r, FileStream save)
    {
        using var stop = new CancellationTokenSource(Stall);
        using var answer = await http.GetAsync(r.Url, HttpCompletionOption.ResponseHeadersRead, stop.Token);
        answer.EnsureSuccessStatusCode();
        using var from = await answer.Content.ReadAsStreamAsync(stop.Token);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        long got = 0;
        while (true)
        {
            stop.CancelAfter(Stall);   // starts over with every piece: slow is fine, stuck isn't
            int n;
            try { n = await from.ReadAsync(buffer, stop.Token); }
            catch (IOException ex) { throw new HttpRequestException("the connection was lost", ex); }
            if (n == 0) break;
            got += n;
            if (got > r.Size) throw new InvalidDataException("the download is larger than it should be");
            sha.AppendData(buffer, 0, n);
            await save.WriteAsync(buffer.AsMemory(0, n), stop.Token);
            int p = (int)(got * 100 / r.Size);
            if (p != Percent) { Percent = p; Changed?.Invoke(true); }
        }
        var hash = Convert.ToHexString(sha.GetHashAndReset());
        if (got != r.Size || !hash.Equals(r.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException($"checksum {hash} ({got} bytes) instead of {r.Sha256} ({r.Size})");
    }

    /// <summary>Opens the new copy and waits until it says it's running, so this one never closes for a file that won't open.</summary>
    static void HandOver(string file, string exe)
    {
        using var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Instance.Name("UpdateReady"));
        ready.Reset();
        using var p = Start(file, "--replace", exe, Environment.ProcessId.ToString());
        using var ended = new ProcessWait(p);
        if (WaitHandle.WaitAny(new WaitHandle[] { ready, ended }, TimeSpan.FromSeconds(60)) == 0) return;
        if (!p.HasExited) { p.Kill(); p.WaitForExit(5000); }
        throw new InvalidOperationException("the new version didn't open");
    }

    static Process Start(string file, params string[] args)
    {
        var i = new ProcessStartInfo(file) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(file)! };
        foreach (var a in args) i.ArgumentList.Add(a);
        return Process.Start(i)!;
    }

    /// <summary>Lets a process's end be waited for together with events.</summary>
    sealed class ProcessWait : WaitHandle
    {
        public ProcessWait(Process p) => SafeWaitHandle = new Microsoft.Win32.SafeHandles.SafeWaitHandle(p.Handle, false);
    }

    /// <summary>Runs in the downloaded copy, before any of the interface is loaded: --replace (file to replace) (process to wait for).
    /// Versions already out start newer ones with exactly these, so they have to keep working.</summary>
    public static void Replace(string exe, int oldProcess)
    {
        try
        {
            Process? old = null;
            try { old = Process.GetProcessById(oldProcess); } catch (ArgumentException) { }   // already closed
            using (old)
            {
                using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Instance.Name("UpdateReady"))) ready.Set();
                if (old != null && !old.WaitForExit(120_000)) { Log.Write("update: the old version didn't close, so nothing was changed"); return; }
            }
            var backup = OldFile(exe);
            Retry(() => File.Move(exe, backup, true));   // virus scanners can hold on to files for a moment
            try
            {
                Retry(() => File.Copy(Environment.ProcessPath!, exe, true));
                using var started = new EventWaitHandle(false, EventResetMode.ManualReset, Instance.Name("Updated"));
                started.Reset();
                using var p = Start(exe, "--updated");
                using var ended = new ProcessWait(p);
                if (WaitHandle.WaitAny(new WaitHandle[] { started, ended }, TimeSpan.FromSeconds(90)) == 0) return;
                if (!p.HasExited) { p.Kill(); p.WaitForExit(5000); }
                throw new InvalidOperationException("the new version didn't start");
            }
            catch (Exception ex)
            {
                Log.Write("update: putting the old version back: " + ex);
                Retry(() => File.Move(backup, exe, true));
                Start(exe, "--update-failed").Dispose();
            }
        }
        catch (Exception ex)
        {
            Log.Write("update failed: " + ex);
            try { if (File.Exists(exe)) Start(exe, "--update-failed").Dispose(); } catch (Exception e) { Log.Write("update: couldn't open the app again: " + e); }
        }
    }

    static void Retry(Action a)
    {
        for (int i = 0; ; i++)
            try { a(); return; }
            catch (Exception ex) when (i < 40 && (ex is IOException or UnauthorizedAccessException)) { Thread.Sleep(250); }
    }

    /// <summary>The app is up: tells the copy that swapped it in, and clears away what an update left behind.</summary>
    public void Started(string[] args)
    {
        if (args.Contains("--updated"))
        {
            Notice = $"Updated to version {About.Version}";
            if (EventWaitHandle.TryOpenExisting(Instance.Name("Updated"), out var e)) using (e) e.Set();
        }
        else if (args.Contains("--update-failed")) Notice = $"The update didn't work, so this is still version {About.Version}";
        var exe = Environment.ProcessPath!;
        var left = new[] { NewFile(exe), OldFile(exe) }.Where(File.Exists).ToList();
        if (left.Count > 0) Task.Run(() =>
        {
            foreach (var f in left)
                try { Retry(() => File.Delete(f)); }   // the copy that did the swap may still be closing
                catch (Exception ex) { Log.Error("update: clearing up", ex); }
        });
    }
}
