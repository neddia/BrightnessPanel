namespace Brightness;

/// <summary>Public links. Fill these in once the pages exist; empty ones don't show anywhere.</summary>
static class About
{
    /// <summary>What people see. The settings folder and startup shortcut keep the older, shorter "Brightness".</summary>
    public const string Name = "Brightness Panel";
    /// <summary>The project's page, e.g. https://github.com/NAME/REPO. Shown in the tray menu, and sent to the picture
    /// sites as the contact for this app (Wikimedia asks every app for one). It says nothing about the user.</summary>
    public const string ProjectUrl = "https://github.com/neddia/BrightnessPanel";
    /// <summary>Where people can donate, e.g. https://github.com/sponsors/NAME or https://ko-fi.com/NAME.</summary>
    public const string SupportUrl = "https://ko-fi.com/neddia";

    public static string Version => typeof(About).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
    public static string UserAgent => $"BrightnessPanel/{Version} ({(ProjectUrl != "" ? ProjectUrl + "; " : "")}desktop app; daily wallpaper)";

    public static void Open(string url) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
}
