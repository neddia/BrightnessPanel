# Brightness Panel

**Brightness, night color and dark mode for all your monitors, in one small panel by the clock.**

I was using one app to dim my screens, another for night color, a third for dark mode, and the buttons on my monitors for everything else. This does all of it. It's free.

![Brightness Panel](docs/panel.png)

## Real monitor brightness

Many dimming apps only darken the picture. Brightness Panel turns down the monitor's own backlight, the same as pressing its buttons, so blacks stay deep and the screen gives off less light.

If you want it darker than the monitor can go, keep sliding left. Below 0 it lowers contrast first, then adds a dark overlay.

## What it does

- **Brightness:** each monitor on its own, or all of them together.
- **Auto brightness:** bright by day, dimmer in the evening, following the sun where you live.
- **Night color:** warmer colors after sunset.
- **Day/night theme:** switches light and dark mode, accent color, wallpaper and mouse pointer. Each has its own switch, so you can use just the wallpapers.
- **Presets:** one click to switch on, another to go back to how things were.
- **Contrast and color:** the monitor's own settings, without its menu. How each monitor was the first time the app saw it is saved, and **Restore original** goes back to that.

## A new wallpaper every day

![Generated wallpapers: four places by day, and the same places at night below](docs/wallpapers.jpg)

With the day/night theme on (or after you click **Use these wallpapers**), you get a new pair of wallpapers every day, sized for each monitor. They start out as photos and paintings from online. You can also use two pictures of your own.

Or choose **Generated**, and the app paints them on your PC. Each day is a new place, light and blue by day, and the same place in the dark with no blue at night. In every picture one thing is impossible, and the rest of the world has had to live with it: a teapot the size of a hill with a town grown around it, a flock of top hats, a duck with stairs up its side. Often something is going on: it's being hauled by horses, raining from a cloud, crashing, chased by something else. Nobody drew these. The app makes them up from rules about what can be hollow, heavy, climbed or lived in, then finds a spot to look from where you can tell what it is. With more than one monitor, all of them are in the same place, and each has its own strange thing. The moon is in its real phase. Holidays have rules of their own: Christmas, Halloween, New Year, Valentine's Day, Easter, Independence Day and Thanksgiving bring their own things, colors and decorations, and on nights when a real meteor shower peaks you see it.

## Install

1. Download `BrightnessPanel.exe` from the [Releases page](https://github.com/neddia/BrightnessPanel/releases).
2. Move it somewhere you'll keep it, then open it. There's no installer.
3. Enter your ZIP code so it knows when the sun sets. Outside the US, choose **Not in the US?** to use Windows location.

It's made for 64-bit Windows 10 and 11, and has mostly been tested on Windows 11.

### Updates

The app looks for a new version on the Releases page when it starts and once a day. When there is one, the panel offers it, and nothing is downloaded until you click **Update**. It then checks the download against GitHub's SHA-256 checksum, closes, and reopens as the new version. Your settings stay. If the new version won't start, the old one is put back.

To check yourself or stop the daily check, open **Settings** at the bottom of the panel. Version 1.0.0 doesn't have this, so replace it by hand once.

### If Windows shows a warning

The app isn't signed yet, so Windows may say **Windows protected your PC**. Click **More info**, then **Run anyway**.

To check that your download is the real file first, open PowerShell in its folder and run:

```powershell
Get-FileHash .\BrightnessPanel.exe
```

The result should match the SHA-256 checksum on the Releases page. If it doesn't, delete the file and download it again.

### If a monitor doesn't respond

Turn on **DDC/CI** in the monitor's own menu. Some screens, such as most TVs, don't support it. For those, the app darkens the picture instead and says **Overlay only** next to the name.

### If you use f.lux or Windows Night light

Turn it off before you turn on night color here, so your screens aren't tinted twice.

### Remove it

Open **Settings** at the bottom of the panel, turn off **Start with Windows** and **Show in Start menu**, and choose **Quit**. Then delete the file. Settings are in `%LOCALAPPDATA%\Brightness`, and wallpapers are in `Pictures\Daily wallpapers`.

## Privacy

- There are no accounts, ads or tracking.
- Your ZIP code stays on your PC. It's looked up in a list inside the app.
- **Use this PC's location** asks Windows, which may look it up online through Microsoft.
- Checking for updates asks GitHub for the newest version, and GitHub sees your IP address. You can turn the daily check off in **Settings**.
- With the day/night theme on, wallpapers are downloaded from Wikimedia Commons and the Cleveland Museum of Art, which see your IP address as any website would. Choose **Generated** to make them on your PC instead, or **My pictures** to use your own.

## Build it yourself

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
dotnet publish -c Release --self-contained true -p:SelfContained=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o release
```

## Support

If Brightness Panel is useful to you, you can [leave a tip on Ko-fi](https://ko-fi.com/neddia). It's appreciated, never expected.

## Credits

- People, animals and props in the generated wallpapers: 3D models by Quaternius, Kenney, Kay Lousberg, CreativeTrio and hat_my_guy, all released to the public domain (CC0). They're listed in [tools/models](tools/models/README.md).
- ZIP code positions: US Census Bureau, 2025 Gazetteer Files.
- Online wallpapers: photographers on Wikimedia Commons, and the Cleveland Museum of Art's open access collection. The panel names each picture's maker and license, and links to its page.

## License

[MIT](LICENSE). Downloaded wallpapers keep their own licenses.
