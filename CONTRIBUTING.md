# Contributing to ETS2/ATS NowPlayingHUD

**English** | [日本語](CONTRIBUTING_ja.md)

Thank you for your interest in ETS2/ATS NowPlayingHUD!

Contributions of all kinds are welcome: bug reports, feature requests, better translations and documentation, and code.
You can write issues and pull requests in English or Japanese.

## Ways to contribute

- Report bugs and share steps to reproduce them
- Suggest new features and improvements
- Correct the translations of the tray menu
- Improve the documentation
- Open pull requests that fix bugs or improve features

Before you start on a large change, please open an issue first to discuss the approach.

## Creating issues

You can report bugs and suggest features in [Issues](https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD/issues).
Please check that there is no issue about the same thing yet, and fill in the form of the template.

For bug reports, these logs make it easier to find the cause:
- Plugin log: `<game folder>\bin\win_x64\plugins\ETS2-ATS-NowPlayingHUD.log`
- Installation log: `%LOCALAPPDATA%\ETS2-ATS-NowPlayingHUD\install.log`

> [!IMPORTANT]
> Before you share logs or images, check that they contain no personal information (such as paths with your Windows user
> name).

## Setting up the development environment

### Requirements

- Windows 11 64-bit
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Zig](https://ziglang.org/) (`winget install zig.zig`; releases are built with 0.17.1)
- Git

### Building

1. Fork the repository and clone your fork.

   ```powershell
   git clone https://github.com/YOUR_USERNAME/ETS2-ATS-NowPlayingHUD.git
   cd ETS2-ATS-NowPlayingHUD
   ```

2. Build the plugin and the app. The results go to the `dist` folder.

   ```powershell
   .\build.ps1
   ```

If you only changed the app, you can use the following command from the second build on.
The app embeds the plugin made by `build.ps1`, so run `build.ps1` at least once first.

```powershell
dotnet publish app\ETS2-ATS-NowPlayingHUD -c Release -o dist\app
```

The exe cannot be overwritten while the app is running. Quit the app with "Quit" in the tray menu before you build.

> [!NOTE]
> An app you build yourself also sends anonymous usage data to the author's TelemetryDeck.
> Please turn off "Send anonymous usage data" in the tray menu while developing.

### Folder structure

| Location | Contents |
| --- | --- |
| `app/ETS2-ATS-NowPlayingHUD` | The app in the system tray (C#): gets the track info, draws the widget, installs the plugin and the mod |
| `native` | The plugin loaded by the game (C) |
| `native/test` | Programs for trying the plugin without the game |

The app and the plugin communicate through shared memory. If you change `native/nph_shared.h`, change `SharedChannel.cs` to
the same layout.

## Testing

You can check these things without the game:

```powershell
# Save the widget drawn from the current track info to out.png
dist\app\ETS2-ATS-NowPlayingHUD.exe --selftest out.png log.txt
```

```powershell
# Write out the tray menu texts in every language (missing ones are marked ERROR)
dist\app\ETS2-ATS-NowPlayingHUD.exe --selftest strings strings.txt
```

```powershell
# Try the plugin (run it while the app is running; the result is saved to out.bmp)
build\nph_test.exe dist\plugin\ETS2-ATS-NowPlayingHUD.dll 4 out.bmp 448 102
```

If you changed the plugin or the way the mod is built, please also test it in the actual game (ETS2 or ATS) if you can.

## Translations

The tray menu texts are in `Strings.cs` and `StringsMore*.cs` in `app/ETS2-ATS-NowPlayingHUD`.

- Languages are separated by the game's language codes (`ja_jp`, `de_de` and so on).
- The order of the texts matters, so do not rearrange them.
- When you add an item, add it in the same position to `T` in `Strings.cs` and to every language in the file you put it in.
  Use the English text for languages you cannot translate.
- After a change, check it with `--selftest strings` above.

Translations other than Japanese and English have not been checked by native speakers. If something sounds unnatural, please
let us know.

## Creating pull requests

1. Create a working branch from the latest `main` branch.

   ```powershell
   git checkout -b fix/short-description
   ```

2. Make your changes, then build and test them.
3. Write commit messages that explain the change. Start them with `feat:`, `fix:`, `docs:`, `chore:` or similar.
4. Push to your fork and open a pull request against the `main` branch of this repository.

In the description, include the purpose of the change, the main changes, what you tested, and related issues (if any).
If you changed how the widget or the menu looks, screenshots from before and after make the review easier.

Please keep each pull request to one purpose where possible, and leave out unrelated changes.

## Coding guidelines

- Follow the style and naming of the existing code.
- Aim for readable code and avoid unnecessary complexity.
- The plugin runs inside the game. Errors must not stop the game, and drawing must not be slowed down.
- If you add a dependency, explain the reason and its license in the pull request, and add it to
  [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).
- If you change something users can see, update both `README.md` and `README_ja.md`. If you can only write one of the
  languages, say so in the pull request.

> [!WARNING]
> Do not commit the following:
> - Files extracted from the games (`.scs`, fonts, images and so on)
> - Credentials such as passwords and access tokens

## License and rights

This project is released under the [MIT License](LICENSE). Code you contribute is distributed under the same license.
Please make sure that you have the necessary rights and permissions for what you submit.

This is an unofficial project and is not affiliated with SCS Software.

## Conduct

Please communicate respectfully and constructively. If you disagree, keep the discussion focused on the code or the proposal.
Harassment, discriminatory remarks and personal attacks are not acceptable.
