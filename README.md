# Brightness Panel

**Brightness, night color and dark mode for every monitor, in one place. Windows should have come with this.**

I was using one app to dim my screens, another for night color, a third to switch dark mode, and the buttons on the monitors for everything else. This does all of it from one small panel by the clock. It's free.

![Brightness Panel](docs/panel.png)

## What it does

- **Brightness for each monitor**, or all together. It sets the monitor's own backlight, and laptop screens go through Windows.
- **Darker than the monitor allows.** Below 0 it lowers contrast, then adds a dark overlay. You can also pick just one way.
- **Night color** after sunset, through the graphics card or the monitor's own red, green and blue.
- **Auto brightness** that follows the sun.
- **Day/night theme**: light and dark mode, accent color, wallpaper and mouse pointer.
- **Contrast, color and presets** for monitors that support them.

If a monitor can't be controlled, the app darkens the picture instead and says so next to its name.

## Install

1. Download `BrightnessPanel.exe` from the [Releases page](https://github.com/neddia/BrightnessPanel/releases). Nothing else is needed.
2. Put it where you want to keep it, then open it.
3. Type your ZIP code. Outside the US, choose **Not in the US?** to use Windows location.

Windows may warn that it doesn't know the app, because it isn't signed yet.

It's made for 64-bit Windows 10 and 11, and has mostly been tested on Windows 11. For an external monitor, turn on **DDC/CI** in the monitor's own menu.

To remove it, turn off **Start with Windows** in the tray menu, choose **Quit**, then delete the file. Settings are in `%LOCALAPPDATA%\Brightness` and wallpapers in `Pictures\Daily wallpapers`.

## Privacy

- No account, ads or tracking.
- Your ZIP code stays on your PC. It's looked up in a list inside the app.
- **Use this PC's location** asks Windows, which may look it up online through Microsoft.
- Wallpapers are painted on your PC unless you choose **Photos & art**. Then they're downloaded from Wikimedia Commons and the Cleveland Museum of Art, which see your IP address as any website would.

## Build it yourself

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
dotnet publish -c Release --self-contained true -p:SelfContained=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o release
```

## Credits

- ZIP code positions: US Census Bureau, 2025 Gazetteer Files.
- Online wallpapers: photographers on Wikimedia Commons, and the Cleveland Museum of Art's open access collection. The panel names each picture's maker and license, and links to its page.

## License

[MIT](LICENSE). Downloaded wallpapers keep their own licenses.
