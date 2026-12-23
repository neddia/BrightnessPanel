using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Brightness;

/// <summary>Brightness of a built-in screen (laptop, tablet, some all-in-ones). These don't take monitor
/// commands; Windows sets them through WMI, the same way as its own brightness slider.</summary>
static class LaptopPanel
{
    // For testing without a laptop: BRIGHTNESS_FAKE_LAPTOP=<monitor key> acts as a built-in screen kept in memory.
    static readonly string? fake = Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_LAPTOP");
    static int fakeLevel = 60;
    static bool IsFake(string id) => fake != null && id.Contains($@"\{fake}\");

    static readonly ConcurrentDictionary<string, bool> known = new();
    static int errors;
    const int NotFound = unchecked((int)0x80041002), NotSupported = unchecked((int)0x8004100C);

    /// <summary>WMI's name for a screen, from its device path (\\?\DISPLAY#SHP14F9#5&amp;1234&amp;0&amp;UID1#{…}).</summary>
    public static string Id(string devicePath)
    {
        var p = devicePath.Split('#');
        return p.Length >= 3 ? $@"DISPLAY\{p[1]}\{p[2]}_0" : "";
    }

    /// <summary>True if Windows controls this screen's brightness itself.</summary>
    public static bool Is(string id)
    {
        if (id == "") return false;
        if (IsFake(id)) return true;
        if (known.TryGetValue(id, out var k)) return k;
        try { Find("WmiMonitorBrightness", id); return known[id] = true; }
        catch (Exception ex)
        {
            int hr = Inner(ex).HResult;
            if (hr is NotFound or NotSupported) return known[id] = false;   // a normal monitor, or a PC without a built-in screen
            Log.Write($"built-in screen check: {hr:X8} {Inner(ex).Message.Trim()}");
            if (Interlocked.Increment(ref errors) >= 5) return known[id] = false;
            return false;   // asked again next time
        }
    }

    public static bool Read(string id, out int percent)
    {
        percent = 0;
        if (IsFake(id)) { percent = fakeLevel; return true; }
        try { percent = Convert.ToInt32(Get(Find("WmiMonitorBrightness", id), "CurrentBrightness")); return true; }
        catch (Exception ex) { Ddc.LastError = Inner(ex).HResult; return false; }
    }

    public static bool Write(string id, int percent)
    {
        if (IsFake(id)) { fakeLevel = percent; Log.Write($"fake built-in screen set to {percent}%"); return true; }
        try
        {
            // Some screens only have certain steps: use the nearest one.
            if (Get(Find("WmiMonitorBrightness", id), "Level") is Array { Length: > 0 } steps)
                percent = steps.Cast<object>().Select(Convert.ToInt32).MinBy(s => Math.Abs(s - percent));
            var o = Find("WmiMonitorBrightnessMethods", id);
            o.GetType().InvokeMember("WmiSetBrightness", BindingFlags.InvokeMethod, null, o, new object[] { 0, (byte)percent });
            return true;
        }
        catch (Exception ex) { Ddc.LastError = Inner(ex).HResult; return false; }
    }

    // Reflection rather than "dynamic": WMI numbers its properties per object, and dynamic reuses the first object's numbers.
    static object Find(string cls, string id)
    {
        var wmi = Marshal.BindToMoniker(@"winmgmts:\\.\root\wmi");
        return wmi.GetType().InvokeMember("Get", BindingFlags.InvokeMethod, null, wmi, new object[] { $"{cls}.InstanceName=\"{id.Replace(@"\", @"\\")}\"" })!;
    }
    static object? Get(object o, string property) => o.GetType().InvokeMember(property, BindingFlags.GetProperty, null, o, null);
    static Exception Inner(Exception ex) => ex is TargetInvocationException { InnerException: { } i } ? i : ex;
}
