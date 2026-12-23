using System.Runtime.InteropServices;

namespace Brightness;

/// <summary>Whether HDR is on per screen. With HDR on, Windows ignores the graphics card's color table,
/// so night color through it does nothing.</summary>
static class HdrState
{
    static readonly string? fake = Environment.GetEnvironmentVariable("BRIGHTNESS_FAKE_HDR");   // for testing: "\\.\DISPLAY1" or "all"

    /// <summary>Device names (\\.\DISPLAY1) of the screens showing HDR.</summary>
    public static HashSet<string> Screens()
    {
        if (cached != null && Environment.TickCount64 - cachedAt < 5000) return cached;   // asked on every step of a color change
        cachedAt = Environment.TickCount64;
        return cached = Ask();
    }
    static HashSet<string>? cached; static long cachedAt;

    static HashSet<string> Ask()
    {
        var on = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (GetDisplayConfigBufferSizes(2, out uint np, out uint nm) != 0) return on;   // 2 = active paths
            var paths = new PATH[np]; var modes = new MODE[nm];
            if (QueryDisplayConfig(2, ref np, paths, ref nm, modes, IntPtr.Zero) != 0) return on;
            for (int i = 0; i < np; i++)
            {
                var name = new SOURCE_NAME { h = new HEADER { type = 1, size = Marshal.SizeOf<SOURCE_NAME>(), adapter = paths[i].srcAdapter, id = paths[i].srcId } };
                if (DisplayConfigGetDeviceInfo(ref name) != 0) continue;
                // Newer Windows says which mode is active; older only whether "advanced color" is on, which means HDR there.
                var v2 = new COLOR2 { h = new HEADER { type = 15, size = Marshal.SizeOf<COLOR2>(), adapter = paths[i].dstAdapter, id = paths[i].dstId } };
                bool hdr;
                if (DisplayConfigGetDeviceInfo(ref v2) == 0) hdr = v2.activeMode == 2;
                else
                {
                    var v1 = new COLOR1 { h = new HEADER { type = 9, size = Marshal.SizeOf<COLOR1>(), adapter = paths[i].dstAdapter, id = paths[i].dstId } };
                    hdr = DisplayConfigGetDeviceInfo(ref v1) == 0 && (v1.flags & 2) != 0;
                }
                if (hdr || fake == "all" || fake == name.device) on.Add(name.device);
            }
        }
        catch (Exception ex) { Log.Write("hdr: " + ex.Message); }
        return on;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct HEADER { public int type, size; public long adapter; public uint id; }
    [StructLayout(LayoutKind.Sequential, Pack = 4, CharSet = CharSet.Unicode)] struct SOURCE_NAME { public HEADER h; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string device; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct COLOR1 { public HEADER h; public uint flags, encoding, bits; }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct COLOR2 { public HEADER h; public uint flags, encoding, bits, activeMode; }
    // DISPLAYCONFIG_PATH_INFO: 72 bytes, of which only the ids are used here.
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PATH
    {
        public long srcAdapter; public uint srcId, srcMode, srcStatus;
        public long dstAdapter; public uint dstId, dstMode, tech, rotation, scaling, rateNum, rateDen, scan; public int available; public uint dstStatus;
        public uint flags;
    }
    [StructLayout(LayoutKind.Sequential, Size = 64)] struct MODE { public uint type, id; }

    [DllImport("user32")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32")] static extern int QueryDisplayConfig(uint flags, ref uint np, [Out] PATH[] paths, ref uint nm, [Out] MODE[] modes, IntPtr topology);
    [DllImport("user32")] static extern int DisplayConfigGetDeviceInfo(ref SOURCE_NAME r);
    [DllImport("user32")] static extern int DisplayConfigGetDeviceInfo(ref COLOR1 r);
    [DllImport("user32")] static extern int DisplayConfigGetDeviceInfo(ref COLOR2 r);
}
