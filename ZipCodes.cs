using System.IO;
using System.IO.Compression;

namespace Brightness;

/// <summary>US ZIP codes to map positions, from the list built into the app (zips.bin: 2025 Census Bureau
/// ZIP areas). Nothing is looked up online.</summary>
static class ZipCodes
{
    /// <summary>zips.bin, unzipped: count (int32), ZIPs in order (int32 each), then latitudes and longitudes in hundredths of a degree (int16 each).</summary>
    static byte[] Load()
    {
        using var s = typeof(ZipCodes).Assembly.GetManifestResourceStream("zips.bin")!;
        using var z = new GZipStream(s, CompressionMode.Decompress);
        using var m = new MemoryStream();
        z.CopyTo(m);
        return m.ToArray();
    }

    /// <summary>The ZIP whose middle is closest to a position, or "" if none is near (outside the US).</summary>
    public static string Nearest(double lat, double lon)
    {
        var d = Load();
        int n = BitConverter.ToInt32(d, 0), best = -1; double bestGap = .35 * .35;   // about 25 miles
        double east = Math.Cos(lat * Math.PI / 180);
        for (int i = 0; i < n; i++)
        {
            double a = BitConverter.ToInt16(d, 4 + n * 4 + i * 2) / 100.0 - lat, o = (BitConverter.ToInt16(d, 4 + n * 6 + i * 2) / 100.0 - lon) * east;
            if (a * a + o * o < bestGap) { bestGap = a * a + o * o; best = i; }
        }
        return best < 0 ? "" : BitConverter.ToInt32(d, 4 + best * 4).ToString("00000");
    }

    /// <summary>Accepts 12345 or 12345-6789. A ZIP without an area of its own (PO boxes, single buildings) gets the
    /// nearest number that starts with the same three digits, which is the same region: close enough for sun times. That number is then in near, which is otherwise empty.</summary>
    public static bool TryFind(string text, out string zip, out double lat, out double lon, out string near)
    {
        zip = near = ""; lat = lon = 0;
        var t = text.Trim();
        if (t.Length == 10 && t[5] == '-' && t[6..].All(char.IsAsciiDigit)) t = t[..5];
        if (t.Length != 5 || !t.All(char.IsAsciiDigit)) return false;
        int want = int.Parse(t);
        var d = Load();   // rarely used, so not kept in memory
        int n = BitConverter.ToInt32(d, 0), best = -1, bestGap = int.MaxValue;
        for (int i = 0; i < n; i++)
        {
            int z = BitConverter.ToInt32(d, 4 + i * 4), gap = Math.Abs(z - want);
            if (z / 100 == want / 100 && gap < bestGap) { best = i; bestGap = gap; }
        }
        if (best < 0) return false;
        zip = t;
        if (bestGap > 0) near = BitConverter.ToInt32(d, 4 + best * 4).ToString("00000");
        lat = BitConverter.ToInt16(d, 4 + n * 4 + best * 2) / 100.0;
        lon = BitConverter.ToInt16(d, 4 + n * 6 + best * 2) / 100.0;
        return true;
    }
}
