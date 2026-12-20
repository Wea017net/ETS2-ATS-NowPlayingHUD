<p align="center">
  <img src="docs/images/icon.png" width="150" height="150" alt="ETS2/ATS NowPlayingHUD Icon">
</p>

<h1 align="center">ETS2/ATS NowPlayingHUD</h1>

<p align="center">
A mod for American Truck Simulator / Euro Truck Simulator 2 that shows the cover art, title and artist (and album) of the
music or video playing on your PC in the HUD (the stack of route advisor widgets), in the same style as the game's own
radio widget.
</p>

<p align="center">
  <a href="README.md">English</a> | <a href="README_ja.md">日本語</a>
</p>

<p align="center">
  <a href="https://opensource.org/licenses/MIT"><img src="https://img.shields.io/badge/License-MIT-yellow.svg" alt="License"></a>
  <a href="https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/releases/latest"><img alt="GitHub release (latest by date)" src="https://img.shields.io/github/v/release/Wea017net/ETS2-ATS-NowPlayingHUD?logo=github&label=Latest"></a>
  <a href="https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/releases"><img alt="GitHub release (total downloads)" src="https://img.shields.io/github/downloads/Wea017net/ETS2-ATS-NowPlayingHUD/total"></a>
  <img src="https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/actions/workflows/dotnet.yml/badge.svg" alt="Build Status">
</p>

## Installation

> [!IMPORTANT]
> The mod cannot be installed while the game is running. Close the game before you start.

1. Download the latest `ETS2-ATS-NowPlayingHUD_win-x64_<version>.zip` from [Releases](https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/releases).
2. Extract the ZIP file.
3. Start `ETS2-ATS-NowPlayingHUD.exe` in the extracted folder. The app runs in the system tray. Click its icon to open
   the menu.
4. With the game closed, choose "ETS2: Not installed" / "ATS: Not installed" → "Install" in the tray menu.
   If it says "Not found", select the game folder as described in
   [Managing and updating the mod](#managing-and-updating-the-mod).
5. Enable "NowPlayingHUD" in the game's Mod Manager.
6. Play a track on your PC and start the game. The widget appears above the route advisor.

> [!TIP]
> "● Showing in game" in the tray menu means that the app is connected to the game.
> You can also turn on "Start with Windows" in the tray menu.

## Screenshots
### Euro Truck Simulator 2
![The widget above the route advisor at the bottom left of the ETS2 screen, showing the cover art, title, artist and playback position of the current track](docs/images/screenshot_ets2.webp)

### American Truck Simulator
![The widget above the route advisor at the bottom right of the ATS screen, showing the cover art, title, artist and playback position of the current track](docs/images/screenshot_ats.webp)

## Supported apps
Any app that reports what it is playing to Windows and appears in Quick Settings is supported, such as music players and
browsers.

For example, these apps work:
- Spotify
- Google Chrome
- Microsoft Edge
- Media Player

> [!NOTE]
> The following app does not report what it is playing to Windows, so it cannot be shown in the game.
> - Music Center for PC (Sony)

## Requirements
### Games
- Euro Truck Simulator 2 (tested with the Steam version 1.62)
- American Truck Simulator (tested with the Steam version 1.62)

### Operating system

- Windows 11 64-bit

> [!NOTE]
> - Windows 11 on ARM and Windows 10 64-bit have not been tested.
> - macOS and Linux are not supported.

## How it works

```
Music players, browsers and other apps that report what they are playing to Windows
   │ Windows media info (System Media Transport Controls)
   ▼
ETS2-ATS-NowPlayingHUD.exe (runs in the system tray)
   - gets the track info and cover art and draws the 280×64 widget
   - writes it to the shared memory "Local\ETS2-ATS-NowPlayingHUD.frame"
   ▼
amtrucks.exe / eurotrucks2.exe + bin\win_x64\plugins\ETS2-ATS-NowPlayingHUD.dll (the plugin in native\)
   - hooks D3D11, finds the marker texture (NPHUDTX1) and replaces its contents every frame
     (SCS UI definitions cannot run code, so the picture is delivered by the plugin)
   ▲
now_playing_hud.scs (the in-game mod)
   - adds one 280×64 slot to /ui/adviser_gps.sii (the layout of the route advisor HUD) and shows the marker texture in it
```

## Features and behavior
- When nothing is playing (the player is closed or stopped), the texture becomes fully transparent and the widget is hidden.

- "Appearance → Third line" in the tray menu sets the third line to either the playback position (`0:02 ▬▬▬▬ 3:42`, the
  default) or the album name.
  The playback position shows the current time on the left and the length of the track on the right, with a bar styled after
  the game's fatigue gauge.
  The times always use the game's font. A custom font and the text height position do not apply to them.
  If the app does not report a position (live streams, for example), only the title and artist are shown, as two vertically
  centered lines.
  With the album name selected, tracks and videos without album info use the same two lines.
  If there is no artist either and only a title is available, the title is shown as a single vertically centered line.

- Turn off "Appearance → Show play / pause state" in the tray menu to hide the playing animation and the pause icon at the
  right end. The text then extends into the free space.

- Cover art that is not square (such as video thumbnails) is shown whole, with the margins filled by a blurred copy of the
  same image.
  "Appearance → Non-square cover art" in the tray menu can crop it to a square or stretch it to a square instead.
  It can also be shown without filling the margins. The text then moves left into the free space beside a portrait image,
  and a landscape image is centered vertically.
  Spotify stretches the cover art of local files into a square before passing it to Windows. While Spotify is playing, the
  app therefore looks in the Windows search index for a music file with the same title and album, and uses the original
  image from that file.

- Text is drawn with the game's own HUD font (`/font/normal.font` / `normal_bold.font`, including Japanese and Korean).

  On first start, the font images are extracted from base.scs (their GDeflate compression is unpacked with the `dstorage.dll`
  that comes with the game) and cached in `%LOCALAPPDATA%\ETS2-ATS-NowPlayingHUD\font`. The cache takes about 100 MB and is
  rebuilt automatically when the game is updated.
  Segoe UI / Yu Gothic UI is used while the fonts are being extracted.

  If a line contains even one character that the game's font lacks (such as 『』), the whole line is drawn in
  Yu Gothic UI / Segoe UI, so that fonts are not mixed within a line.

  "Appearance → Font → Custom..." in the tray menu switches to any font installed on your PC.
  Windows automatically substitutes another font for characters it lacks. "Default (game font)" goes back to the game's font.

  If a font sits too high or too low, adjust it in steps of 0.5 units with ▲ Move up / ▼ Move down under "Text height
  position" in the same submenu.
  The menu stays open, so you can watch the game while adjusting. The value is saved for each font.
  The game's font ("Default (game font)") is placed exactly as in the game, so the height position is only available for
  custom fonts.

- "Show widget" in the tray menu shows or hides the widget.
  Set a key of your choice under "Show/hide hotkey" (Ctrl / Alt / Shift + a key, or a function key) to toggle it while playing.

- Track info comes from every app that appears in the Windows media display (Media Player, music streaming apps, YouTube in
  a browser, and so on).
  If several apps have track info, those that are playing take precedence over paused ones.
  If several apps are playing at the same time, the one Windows treats as the current media is shown.
  To always give one app priority, choose it under "Preferred app" in the tray menu. Its track is then shown even while it is
  paused and another app is playing
  (with "Show while paused" turned off, it only has priority while it is playing).
  When the chosen app has no track to show, another app's track is shown, selected in the same way as with "Automatic".

- The background is #1E1E1E, like the game's HUD panels, and its opacity follows the background opacity in the game's widget
  options.
  The game writes this setting to the profile's config.cfg when it exits, so **a value changed while playing takes effect the
  next time you start the game**.

  Choose "Custom..." under "Appearance → Background opacity" in the tray menu to set the opacity in the app instead of using
  the game's setting.
  The widget in the game follows the slider immediately. OK keeps the new value and Cancel restores the old one.
  "Automatic (game setting)" goes back to the game's setting.

- The widget does not follow the game's own settings for its audio player or for keeping widgets hidden. As long as the mod
  is enabled and "Show widget" is on, it is always shown while a track is playing.

## Managing and updating the mod

"ETS2: …" / "ATS: …" in the tray menu show the state of each game.

| Shown | Meaning | Submenu |
| --- | --- | --- |
| Not found | The game is not in your Steam libraries | Choose folder... |
| Not installed | The plugin or the mod is missing | Install |
| Reinstall needed | The installed plugin or mod is out of date. Shown while the game is running, or when updating the plugin needs administrator rights (otherwise it is updated automatically) | Reinstall / Uninstall |
| Installed | Up to date | Reinstall / Uninstall |

"Target resolution: ETS2 2560x1440 / ATS …" below them shows which game resolution the mod installed in each game was made
for. If you change the resolution, the mod is rebuilt automatically after you close the game.

The game folders are found automatically through your Steam libraries. The folder in use is shown at the top of the submenu.

If you bought the game outside Steam, or it is in a place that is not in your Steam libraries, use "Choose folder..." in the
submenu to select the installation folder (the one containing `base.scs` and `bin\win_x64\amtrucks.exe` / `eurotrucks2.exe`).
If you select `bin\win_x64` or a Steam library folder, the game folder is found from there.
The selected folder is also used to read the fonts and graphics.
"Find automatically (Steam)" goes back to automatic detection. The app also goes back to searching Steam by itself if the
game is no longer in the selected folder.

The mod is built during installation from the HUD definition of the game on your own PC (`/ui/adviser_gps.sii`). No game
files are distributed.
The texture also matches the game's resolution (`r_mode_width` / `r_mode_height` in `Documents\<game name>\config.cfg`). At
1440p it is 448×102, which is 1:1 with the screen.
If the game has never been started and there is no config.cfg, the main monitor's resolution is used (the game starts at the
desktop resolution the first time).

After installation, the app keeps everything up to date automatically. While the app is running, it checks right after a game
exits and every 30 seconds. If the game is closed, it does the following:
- The mod is rebuilt when the game's resolution has changed, when a game update has changed the HUD, or when the app has been
  updated. The new mod is used from the next start of the game.
- The plugin is replaced when the app has been updated. If the game folder needs administrator rights, the app does not ask
  for them on its own and only shows a notification. In that case, choose "Reinstall" in the menu.
- Nothing is done to games you have uninstalled it from or never installed it into.
- What was done is logged in `%LOCALAPPDATA%\ETS2-ATS-NowPlayingHUD\install.log`.

> [!NOTE]
> If you change the resolution while the game is running, the mod's image looks stretched for the rest of that session,
> because the game loads it at startup. It fits again from the next start.

- If the game folder is not writable during installation (for example under Program Files), you are asked whether to run as administrator.
- You can also install and uninstall from the command line: `ETS2-ATS-NowPlayingHUD.exe --install [all|ats|ets2]` installs and
  `--uninstall [all|ats|ets2]` uninstalls (`all` = both games, the default).

## Settings

Change the settings in the tray menu or in `%APPDATA%\ETS2-ATS-NowPlayingHUD\settings.json`.

> [!IMPORTANT]
> Quit the app before you edit `settings.json` yourself. The app reads the file only when it starts, and rewrites the whole
> file when you change a setting in the tray menu.

| Key | Default | Description |
| --- | --- | --- |
| ShowWidget | true | Show the widget (toggled with the tray menu / hotkey) |
| Hotkey | null | Hotkey for showing and hiding the widget (e.g. `Ctrl+Shift+N`). null = none |
| ShowAlbum | false | What the third line shows (tray menu "Appearance → Third line"). true = album name, false = playback position (with a progress bar). Without album info or a position, two centered lines are shown; with only a title, one centered line |
| CoverMode | "fit" | How cover art that is not square is shown (tray menu "Appearance → Non-square cover art"). `fit` = whole image, margins filled with a blurred copy, `compact` = whole image, margins not filled (the text moves left beside portrait images), `crop` = cropped to a square, `stretch` = stretched to a square |
| ShowPlayState | true | Show the playing animation and the pause icon (when off, the text extends into the free space) |
| ShowWhenPaused | true | Keep showing the widget while paused |
| PreferredApp | null | App whose track is shown first (tray menu "Preferred app"; the app ID Windows uses, such as `Chrome`). null = automatic (the app that is playing) |
| CustomFont | null | Font name for the widget's text (tray menu "Appearance → Font"). null = the game's font |
| TextOffsets | {} | Text height position (HUD units, + = down). One value per font name, used only for custom fonts and not for the game's font |
| Language | null | Language of the tray menu (the game's language codes, such as `ja_jp`, `en_us` and `de_de`; all 43 languages of ATS / ETS2). null = automatic (the game's language, or the Windows language if it is not found) |
| SendUsageData | true | Send anonymous usage data (tray menu "Send anonymous usage data") |
| Fps | 48 | Frame rate of the playing animation and scrolling |
| BackgroundAlpha | -1 | Background opacity (tray menu "Appearance → Background opacity"). -1 = automatic: follows the background opacity in the game's widget options (`g_adviser_alpha` in the profile's config.cfg), 0–255 = custom |
| GameDirs | {} | Game folders chosen by hand (tray menu "Choose folder...", e.g. `{"ATS": "E:\\Games\\American Truck Simulator"}`). Games not listed are found through Steam |
| GamePath | (automatic) | Folder to read the fonts and graphics from (normally not needed; takes precedence over GameDirs / Steam) |

## Usage data

To help improve the app, it sends anonymous usage data to [TelemetryDeck](https://telemetrydeck.com/).
This is on by default. To stop it, turn off "Send anonymous usage data" in the tray menu.

Data is sent when the widget is shown in a game, only once a day for each game. It consists of:
- The game the widget was shown in (ETS2 or ATS)
- The date and time of sending
- The app version
- The Windows version
- The CPU type (such as x64)
- The display language of the app
- The resolution of the main monitor
- The region set in Windows (country or region)
- A hash of a random ID created on your PC (used to avoid counting the same user more than once)

Titles and other playback info, the app used for playback, your game profile and your Windows user name are not sent.
If the data cannot be sent, the app keeps working as usual.

## Limitations

> [!WARNING]
> - The mod replaces the whole of `/ui/adviser_gps.sii`, so it cannot be used together with other mods that change the layout
>   of the route advisor HUD (the one higher in the list wins).
> - It works with DirectX 11 only (because the plugin hooks D3D11).
> - It cannot be used with TruckersMP.

## Troubleshooting

- Look at `<game folder>\bin\win_x64\plugins\ETS2-ATS-NowPlayingHUD.log`.
  `marker texture detected via ...` means that the game has loaded the widget's texture.
  `showing frames from the tray app` means that the picture from the app is arriving.
- If the widget does not appear, check that the mod is enabled, then report the problem on
  [GitHub Issues](https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/issues) with the log attached.

> [!TIP]
> To check the app without the game, run `ETS2-ATS-NowPlayingHUD.exe --selftest out.png log.txt`.
> It saves the track info Windows currently has and the widget drawn from it.

## Building

```powershell
.\build.ps1
```

Requirements: Zig (compiles the plugin's C code, `winget install zig.zig`) and the .NET 10 SDK.
The plugin (`dist\plugin\ETS2-ATS-NowPlayingHUD.dll`) is embedded in the app's exe, so `dist\app` is all you need to
distribute.

To try the plugin without the game, start the app and run
`build\nph_test.exe dist\plugin\ETS2-ATS-NowPlayingHUD.dll 4 out.bmp 448 102`.
It creates a texture the way the game does and saves what the plugin wrote into it to out.bmp.

## Uninstalling

- With the game closed, choose "ETS2: …" / "ATS: …" → "Uninstall" in the tray menu.
  This removes the plugin, its log and the mod. Other plugins and mods are not touched.
- Turn off "Start with Windows" in the tray menu, then quit the app.

## Contributing

Bug reports, suggestions, translation fixes and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

This project is released under the [MIT License](LICENSE).
The licenses of the third-party software it includes are listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
