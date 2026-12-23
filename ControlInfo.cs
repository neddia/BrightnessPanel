namespace Brightness;

/// <summary>Says in a few words how a screen's brightness is being set right now. Nothing for the normal case
/// (a monitor's own backlight), so text only appears when something else is going on. Tip has the full story.</summary>
static class ControlInfo
{
    public static (string Short, string Tip) Describe(DimMethod method, int value, bool software, bool builtIn, bool noContrast, bool silent)
    {
        bool below = value < 0 && value != MonitorWorker.Unknown;
        if (software)
            return ((method == DimMethod.Gamma ? "Graphics card" : "Overlay") + " only",
                "This screen doesn't answer brightness commands, so the picture is darkened instead and the backlight stays as it is. If it's a monitor, look for DDC/CI in its own menu and turn it on.");

        string how = "", tip = builtIn
            ? "Built-in screen: Windows sets its backlight, the same as its own brightness slider."
            : "Sets the monitor's own backlight.";
        if (below)
        {
            bool fallback = noContrast && (method is DimMethod.Auto or DimMethod.Contrast);
            how = fallback ? "Overlay" : method switch
            {
                DimMethod.Contrast => "Contrast",
                DimMethod.Gamma => "Graphics card",
                DimMethod.Overlay => "Overlay",
                _ => value < AutoOverlayFrom ? "Contrast + overlay" : "Contrast",
            };
            tip += "\nBelow 0 the backlight is at its lowest, and the picture is darkened too: " + how.ToLowerInvariant() + ".";
            if (fallback) tip += "\nIts contrast can't be changed from here, so an overlay is used instead.";
        }
        else if (builtIn) how = "Through Windows";
        if (silent)
        {
            how = "Not replying";   // the tip still says how it is dimmed
            tip += "\nThe monitor takes commands but isn't answering, so this is the level last sent, not one it confirmed. Turning it off and on usually fixes that.";
        }
        return (how, tip);
    }

    /// <summary>Where Auto starts adding the overlay (Dimmer uses the same point).</summary>
    public const int AutoOverlayFrom = -50;

    public static string Method(DimMethod m) => m switch
    {
        DimMethod.Auto => "Lowers contrast, then adds a dark overlay past the small mark.",
        DimMethod.Contrast => "Lowers the monitor's own contrast.",
        DimMethod.Gamma => "Darkens the picture in the graphics card.",
        _ => "Puts a dark layer over the picture.",
    };
}
