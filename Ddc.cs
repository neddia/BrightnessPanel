using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Brightness;

/// <summary>Raw DDC/CI access. Nothing here depends on the capabilities string: the MSI MAG274QRF-QD never answers
/// that, but handles brightness (VCP 0x10) fine. It's only asked for to find a monitor's color presets.</summary>
static class Ddc
{
    public const byte Luminance = 0x10, Contrast = 0x12;

    public sealed record Found(string Key, string Name, IntPtr HMonitor, int PhysicalIndex, string Device, System.Drawing.Rectangle Bounds, string Path);

    // Test hook: BRIGHTNESS_FAIL=MSI3CA8:20 makes that monitor unresponsive for the first 20 s.
    static readonly string? FailKey;
    static readonly DateTime FailUntil;
    static Ddc()
    {
        var p = Environment.GetEnvironmentVariable("BRIGHTNESS_FAIL")?.Split(':');
        if (p is { Length: 2 } && int.TryParse(p[1], out var s)) { FailKey = p[0]; FailUntil = DateTime.UtcNow.AddSeconds(s); }
    }
    static bool Faulted(string key) => key == FailKey && DateTime.UtcNow < FailUntil;

    /// <summary>Lists attached monitors. Keyed by EDID model (e.g. MSI3CA8) rather than the
    /// Windows device path, which changes when a monitor lands on another port.</summary>
    public static List<Found> Enumerate()
    {
        var raw = new List<(string model, string path, IntPtr h, int idx, string dev, System.Drawing.Rectangle r)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
        {
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (!GetMonitorInfo(h, ref mi)) return true;
            int phys = 0;
            for (uint i = 0; ; i++)
            {
                var dd = new DISPLAY_DEVICE { cb = Marshal.SizeOf<DISPLAY_DEVICE>() };
                if (!EnumDisplayDevices(mi.szDevice, i, ref dd, 1)) break;
                if ((dd.StateFlags & 1) == 0) continue;
                var parts = dd.DeviceID.Split('#');
                // Windows shows a "Default_Monitor" stand-in while a screen is asleep; it isn't a real one.
                if (parts.Length >= 3 && parts[1] != "Default_Monitor") raw.Add((parts[1], dd.DeviceID, h, phys, mi.szDevice, System.Drawing.Rectangle.FromLTRB(mi.l, mi.t, mi.r, mi.b)));
                phys++;
            }
            return true;
        }, IntPtr.Zero);

        var result = new List<Found>();
        var seen = new Dictionary<string, int>();
        foreach (var m in raw.OrderBy(m => m.path, StringComparer.OrdinalIgnoreCase))
        {
            int n = seen[m.model] = seen.GetValueOrDefault(m.model) + 1;
            var suffix = n > 1 ? $" ({n})" : "";
            result.Add(new Found(n > 1 ? $"{m.model}:{n}" : m.model, EdidName(m.path) + suffix, m.h, m.idx, m.dev, m.r, m.path));
        }
        return result;
    }

    // 0 can be a valid physical-monitor handle, so it is represented as -1 and IntPtr.Zero means "not open".
    static readonly IntPtr ZeroHandle = new(-1);
    static IntPtr Real(IntPtr h) => h == ZeroHandle ? IntPtr.Zero : h;

    // Built-in screens go through Windows instead of monitor commands; this handle stands for one.
    static readonly IntPtr LaptopHandle = new(-2);
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> laptops = new();
    public static bool IsLaptop(string key) => laptops.ContainsKey(key);

    public static IntPtr Open(string key)
    {
        var f = Enumerate().FirstOrDefault(x => x.Key == key);
        if (f != null && LaptopPanel.Id(f.Path) is var id && LaptopPanel.Is(id)) { laptops[key] = id; return LaptopHandle; }
        laptops.TryRemove(key, out _);
        if (f == null || !GetNumberOfPhysicalMonitorsFromHMONITOR(f.HMonitor, out var n) || n == 0) return IntPtr.Zero;
        var arr = new PHYSICAL_MONITOR[n];
        if (!GetPhysicalMonitorsFromHMONITOR(f.HMonitor, n, arr)) return IntPtr.Zero;
        int pick = Math.Min(f.PhysicalIndex, (int)n - 1);
        for (int i = 0; i < n; i++) if (i != pick) DestroyPhysicalMonitor(arr[i].handle);
        return arr[pick].handle == IntPtr.Zero ? ZeroHandle : arr[pick].handle;
    }

    public static void Close(IntPtr h) { if (h != IntPtr.Zero && h != LaptopHandle) DestroyPhysicalMonitor(Real(h)); }

    public static bool Read(string key, IntPtr h, out int cur, out int max, byte code = Luminance)
    {
        cur = 0; max = 100;
        if (Faulted(key) || ReadFaulted(key)) { LastError = -1; return false; }
        if (h == LaptopHandle) return code == Luminance && laptops.TryGetValue(key, out var id) && LaptopPanel.Read(id, out cur);
        if (!GetVCPFeatureAndVCPFeatureReply(Real(h), code, out _, out var c, out var m)) { LastError = Marshal.GetLastWin32Error(); return false; }
        if (m == 0) { LastError = 0; return false; }
        cur = (int)c; max = (int)m;
        if (code == 0x14 && fakePresets != null && fakePresets.TryGetValue(cur, out var other)) cur = other;
        return true;
    }

    // For testing: BRIGHTNESS_FAKE_PRESETS=8:4,6:5 reports color preset 8 as 4 and 6 as 5, like the MSI does.
    static readonly Dictionary<int, int>? fakePresets = Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_PRESETS") is { Length: > 0 } fp
        ? fp.Split(',').Select(x => x.Split(':')).ToDictionary(x => int.Parse(x[0]), x => int.Parse(x[1])) : null;

    /// <summary>What the monitor says it supports, or null if it doesn't say. Takes a second or more.</summary>
    public static string? Capabilities(string key, IntPtr h)
    {
        if (Faulted(key) || ReadFaulted(key) || h == LaptopHandle) return null;
        if (!GetCapabilitiesStringLength(Real(h), out var n) || n is 0 or > 65536) { LastError = Marshal.GetLastWin32Error(); return null; }
        var b = new byte[n];
        if (!CapabilitiesRequestAndCapabilitiesReply(Real(h), b, n)) { LastError = Marshal.GetLastWin32Error(); return null; }
        return Encoding.ASCII.GetString(b).TrimEnd('\0');
    }

    /// <summary>The values a capabilities string lists for one control: "vcp(10 12 14(01 05 0B) 16)" has 1, 5 and 11 for 0x14.</summary>
    public static List<int> Values(string caps, byte code)
    {
        var list = new List<int>();
        int at = caps.IndexOf("vcp(", StringComparison.OrdinalIgnoreCase);
        if (at < 0) return list;
        int depth = 1; bool ours = false; string word = "", last = "";   // last: the code a bracket belongs to, even with a space between
        for (int i = at + 4; i < caps.Length && depth > 0; i++)
        {
            char c = caps[i];
            if (char.IsAsciiHexDigit(c)) { word += c; continue; }
            // Some leave out the spaces, so a run of digits is read two at a time.
            if (depth == 2 && ours) for (int k = 0; k + 2 <= word.Length; k += 2) list.Add(Convert.ToInt32(word.Substring(k, 2), 16));
            if (word != "" || !char.IsWhiteSpace(c)) last = word != "" ? word : c == '(' ? last : "";
            if (c == '(') { if (depth == 1) ours = last.Length >= 2 && Convert.ToInt32(last[^2..], 16) == code; depth++; last = ""; }
            else if (c == ')') { depth--; if (depth == 1) ours = false; }
            word = "";
        }
        return list;
    }

    public static bool Write(string key, IntPtr h, int value, byte code = Luminance)
    {
        if (Faulted(key)) { LastError = -1; return false; }
        if (h == LaptopHandle) return code == Luminance && laptops.TryGetValue(key, out var id) && LaptopPanel.Write(id, value);
        if (SetVCPFeature(Real(h), code, (uint)value)) return true;
        LastError = Marshal.GetLastWin32Error();
        return false;
    }

    /// <summary>Windows' error code for this thread's last failed read or write, for the log.</summary>
    [ThreadStatic] public static int LastError;

    // For testing: a monitor that takes commands but never answers, like the LG sometimes does.
    static readonly string? readFailKey = Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_SILENT");
    static bool ReadFaulted(string key) => key == readFailKey;

    static string EdidName(string path)
    {
        var p = path.Split('#');
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{p[1]}\{p[2]}\Device Parameters");
            if (k?.GetValue("EDID") is byte[] e)
                for (int o = 54; o + 18 <= Math.Min(e.Length, 126); o += 18)
                    if (e[o] == 0 && e[o + 1] == 0 && e[o + 3] == 0xFC)
                        return Encoding.ASCII.GetString(e, o + 5, 13).Split('\n')[0].Trim();
        }
        catch (Exception ex) { Log.Error("EDID", ex); }
        return LaptopPanel.Is(LaptopPanel.Id(path)) ? "Built-in screen" : p[1];   // laptop screens usually have no name
    }

    delegate bool MonitorEnumProc(IntPtr h, IntPtr dc, IntPtr rect, IntPtr data);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize, l, t, r, b, wl, wt, wr, wb, flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct PHYSICAL_MONITOR
    {
        public IntPtr handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string description;
    }
    [DllImport("user32")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFOEX mi);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplayDevicesW")] static extern bool EnumDisplayDevices(string? dev, uint i, ref DISPLAY_DEVICE dd, uint flags);
    [DllImport("dxva2", SetLastError = true)] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr h, out uint n);
    [DllImport("dxva2", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr h, uint n, [Out] PHYSICAL_MONITOR[] arr);
    [DllImport("dxva2")] static extern bool DestroyPhysicalMonitor(IntPtr h);
    [DllImport("dxva2", SetLastError = true)] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr h, byte code, out uint type, out uint cur, out uint max);
    [DllImport("dxva2", SetLastError = true)] static extern bool GetCapabilitiesStringLength(IntPtr h, out uint n);
    [DllImport("dxva2", SetLastError = true)] static extern bool CapabilitiesRequestAndCapabilitiesReply(IntPtr h, [Out] byte[] text, uint n);
    [DllImport("dxva2", SetLastError = true)] static extern bool SetVCPFeature(IntPtr h, byte code, uint value);
}
