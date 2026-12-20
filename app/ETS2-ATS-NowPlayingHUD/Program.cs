using System.Drawing.Drawing2D;

namespace NowPlayingHud;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest") { SelfTest(args); return 0; }
        if (args.Length > 0 && args[0] is "--install" or "--uninstall") return InstallCommand(args);

        using var single = new Mutex(true, @"Local\" + AppInfo.Id + ".App", out bool first);
        if (!first)
        {
            Strings.Select(Settings.Load().Language);
            MessageBox.Show(Strings.Get(T.AlreadyRunning), AppInfo.Name);
            return 0;
        }
        Settings.RefreshAutoStartPath();
        ApplicationConfiguration.Initialize();
        Application.Run(new TrayContext());
        return 0;
    }

    /// <summary>
    /// --install [all|ats|ets2] [--quiet]   /   --uninstall [all|ats|ets2] [--quiet]
    /// Same as the tray menu's game items (the "run as administrator" retry uses it).
    /// "all" skips games that are not installed. --quiet only reports errors. Exit code 0 = all done.
    /// </summary>
    private static int InstallCommand(string[] a)
    {
        ApplicationConfiguration.Initialize();
        Strings.Select(Settings.Load().Language);
        bool remove = a[0] == "--uninstall", quiet = a.Contains("--quiet");
        string which = a.Skip(1).FirstOrDefault(s => !s.StartsWith("--"))?.ToLowerInvariant() ?? "all";
        var games = Games.All.Where(g => which == "all" || g.Short.Equals(which, StringComparison.OrdinalIgnoreCase)).ToList();
        if (which == "all") games = games.Where(g => Games.InstallDir(g) != null).ToList();
        if (games.Count == 0)
        {
            MessageBox.Show($"{(which == "all" ? "ATS / ETS2" : which.ToUpperInvariant())}: {Strings.Get(T.StateNotFound)}", AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return 1;
        }
        var done = new List<string>();
        var errors = new List<string>();
        foreach (var g in games)
        {
            try
            {
                if (remove) GameInstaller.Uninstall(g); else GameInstaller.Install(g);
                done.Add(string.Format(Strings.Get(remove ? T.UninstallDone : T.InstallDone), g.Name));
            }
            catch (GameRunningException) { errors.Add(string.Format(Strings.Get(T.CloseGameFirst), g.Name)); }
            catch (UnauthorizedAccessException) when (!quiet && GameInstaller.RunElevated(remove ? "uninstall" : "install", g))
            {
                // game folder not writable (e.g. Program Files): done again as administrator
                done.Add(string.Format(Strings.Get(remove ? T.UninstallDone : T.InstallDone), g.Name));
            }
            catch (Exception ex) { errors.Add(string.Format(Strings.Get(T.ActionFailed), g.Name, ex.Message)); }
        }
        var lines = (quiet ? errors : done.Concat(errors)).ToList();
        if (lines.Count > 0)
            MessageBox.Show(string.Join("\n\n", lines), AppInfo.Name, MessageBoxButtons.OK,
                errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        return errors.Count == 0 ? 0 : 1;
    }

    /// <summary>
    /// Developer self test without the game:
    ///   --selftest &lt;out.png&gt; &lt;log.txt&gt; [seconds]   live SMTC data -> PNG
    ///   --selftest demo &lt;out.png&gt;                      sample data -> PNG
    /// </summary>
    private static void SelfTest(string[] a)
    {
        if (a.Length >= 3 && a[1] == "opacity")
        {
            var gs = new GameSettings();
            gs.Refresh();
            File.WriteAllText(a[2], $"profile config: {gs.ProfileConfig}\ng_adviser_alpha: {gs.AdviserAlpha?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "(not found)"}\n");
            return;
        }
        if (a.Length >= 4 && a[1] == "buildmod")
        {
            // the mod as the installer would build it, for one game: --selftest buildmod out.scs ats|ets2
            var g = Games.All.First(x => x.Short.Equals(a[3], StringComparison.OrdinalIgnoreCase));
            var hud = ModBuilder.ReadHudLayout(Games.InstallDir(g)!)!;
            double scale = ModBuilder.Scale(g);
            ModBuilder.Build(hud, scale, a[2], ModBuilder.ScreenText(g));
            File.WriteAllText(Path.ChangeExtension(a[2], ".txt"), $"scale {scale}\nstamp {ModBuilder.Stamp(hud, scale)}\n");
            return;
        }
        if (a.Length >= 4 && a[1] == "finddir")
        {
            // which install folder a picked folder resolves to: --selftest finddir out.txt <picked folder>...
            File.WriteAllLines(a[2], a.Skip(3).SelectMany(p => Games.All.Select(g => $"{g.Short} {p} -> {Games.FindGameDirFrom(g, p) ?? "(none)"}")));
            return;
        }
        if (a.Length >= 3 && a[1] == "maintain")
        {
            // one round of the tray's background upkeep, and the state after it
            File.WriteAllLines(a[2], Games.All.Select(g =>
                $"{g.Short}: {GameInstaller.Maintain(g)} -> {GameInstaller.Check(g)} screen={ModBuilder.ReadScreen(GameInstaller.ModPath(g))}"));
            return;
        }
        if (a.Length >= 3 && a[1] == "screen")
        {
            File.WriteAllLines(a[2], Games.All.Select(g =>
                $"{g.Short}: config={ModBuilder.ConfigScreenSize(g)} monitor={ModBuilder.PrimaryDisplaySize()} used={ModBuilder.ScreenText(g)} scale={ModBuilder.Scale(g)}"));
            return;
        }
        if (a.Length >= 3 && a[1] == "installstate")
        {
            File.WriteAllLines(a[2], Games.All.Select(g =>
                $"{g.Short}: {GameInstaller.Check(g)} dir={Games.InstallDir(g)} mod={GameInstaller.ModPath(g)}"));
            return;
        }
        if (a.Length >= 3 && a[1] == "strings")
        {
            // every language complete + the texts of each, to eyeball the menu in all languages
            var lines = Strings.Check().Select(e => "ERROR " + e).ToList();
            lines.Add("auto: game=" + (Strings.GameLanguage() ?? "(none)"));
            foreach (var (code, name) in Strings.Languages)
            {
                Strings.Select(code);
                lines.Add($"[{code}] {name}");
                foreach (var k in Enum.GetValues<T>()) lines.Add($"  {k}: {Strings.Get(k)}");
            }
            File.WriteAllLines(a[2], lines);
            return;
        }
        if (a.Length >= 3 && a[1] == "hotkeys")
        {
            // Format -> Parse round trip, and which keys are accepted
            var cases = new[]
            {
                Keys.Control | Keys.Shift | Keys.N, Keys.Alt | Keys.D1, Keys.F9, Keys.Control | Keys.NumPad5,
                Keys.Control | Keys.Oemplus, Keys.Shift | Keys.Next, Keys.Pause, Keys.N, Keys.Control | Keys.ShiftKey,
            };
            var lines = cases.Select(k => $"{k} -> valid={GlobalHotkey.IsValid(k)} text=\"{GlobalHotkey.Format(k)}\" back={GlobalHotkey.Parse(GlobalHotkey.Format(k)) == k}").ToList();
            File.WriteAllLines(a[2], lines);
            return;
        }
        if (a.Length >= 3 && a[1] == "about")
        {
            // the About window as an image, in the configured language (or the one given)
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Strings.Select(a.Length > 3 ? a[3] : Settings.Load().Language);
            using var dlg = new AboutDialog { ShowInTaskbar = false, Opacity = 0 };
            dlg.Show();
            using var shot = new Bitmap(dlg.Width, dlg.Height);
            dlg.DrawToBitmap(shot, new Rectangle(0, 0, dlg.Width, dlg.Height));
            shot.Save(a[2]);
            return;
        }
        if (a.Length >= 3 && a[1] == "menu")
        {
            // the tray menu as an image (the app must not be running: this starts a full tray instance)
            ApplicationConfiguration.Initialize();
            using var ctx = new TrayContext(selfTest: true);
            ctx.RenderMenuWhenChecked(a[2], a.Length > 3 ? a[3] : null);
            Application.Run(ctx);
            return;
        }
        if (a.Length >= 3 && a[1] == "sessions")
        {
            File.WriteAllLines(a[2], MediaSource.DescribeSessions().GetAwaiter().GetResult());
            return;
        }
        if (a.Length >= 3 && a[1] == "sprites")
        {
            var slog = new List<string>();
            var game = GameArchive.FindGame(Settings.Load().GamePath)!;
            using var sp = GameSprites.Load(game, slog.Add);
            sp.Animation?.Save(Path.Combine(a[2], "player_animation.png"));
            sp.Paused?.Save(Path.Combine(a[2], "player_paused.png"));
            File.WriteAllLines(Path.Combine(a[2], "sprites.log"), slog);
            return;
        }
        if (a.Length >= 4 && a[1] == "cover")
        {
            // an image file as the cover, in each of the ways to show it: --selftest cover <image> <out.png> [scale]
            using var file = File.OpenRead(a[2]);
            using var cover = MediaSource.DecodeArt(file);
            foreach (var mode in Enum.GetValues<CoverMode>())
            {
                Publisher.DemoCover = mode;
                Publisher.RenderToPng(new NowPlaying("Title", "Artist", "Album", "", true, cover, 1), Path.ChangeExtension(a[3], $".{mode.ToString().ToLowerInvariant()}.png"),
                    a.Length > 4 ? float.Parse(a[4], System.Globalization.CultureInfo.InvariantCulture) : 1.6f);
            }
            return;
        }
        if (a.Length >= 3 && a[1] == "demo")
        {
            float scale = a.Length > 3 ? float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture) : 4;
            var dlog = new List<string>();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var (reg, bold) = a.Contains("--gdi") ? (null, null) : Publisher.LoadFontsNow(Settings.Load().GamePath, dlog.Add);
            int fi = Array.IndexOf(a, "--font");
            if (fi > 0 && fi + 1 < a.Length) Publisher.DemoCustomFont = a[fi + 1];
            int oi = Array.IndexOf(a, "--offset");
            if (oi > 0 && oi + 1 < a.Length) Publisher.DemoTextOffset = float.Parse(a[oi + 1], System.Globalization.CultureInfo.InvariantCulture);
            if (!a.Contains("--gdi")) Publisher.DemoSprites = GameSprites.Load(GameArchive.FindGame(Settings.Load().GamePath)!, dlog.Add);
            dlog.Add($"fonts loaded in {sw.ElapsedMilliseconds} ms: regular={reg != null} bold={bold != null}");
            using var art = new Bitmap(256, 256);
            using (var g = Graphics.FromImage(art))
            using (var b = new LinearGradientBrush(new Rectangle(0, 0, 256, 256), Color.MediumPurple, Color.DeepSkyBlue, 45f))
                g.FillRectangle(b, 0, 0, 256, 256);
            Publisher.RenderToPng(new NowPlaying("Opia", "CYNHN", "Opia", "Spotify", true, art, 1), a[2], scale, reg, bold);
            Publisher.RenderToPng(new NowPlaying("夜に駆ける - とても長い曲名のテストです", "YOASOBI", "THE BOOK", "Spotify", false, null, 1),
                Path.ChangeExtension(a[2], ".jp.png"), scale, reg, bold);
            Publisher.RenderToPng(new NowPlaying("$21,172 / 7日: $36,931", "0% Midtown Jack feat. ILSE", "Pump It!", "Spotify", true, art, 1),
                Path.ChangeExtension(a[2], ".cmp.png"), scale, reg, bold);
            // two-line layout: media without an album, and the album turned off
            Publisher.RenderToPng(new NowPlaying("Opia", "CYNHN", "", "Spotify", true, art, 1),
                Path.ChangeExtension(a[2], ".noalbum.png"), scale, reg, bold);
            Publisher.DemoShowAlbum = false;
            Publisher.RenderToPng(new NowPlaying("Opia", "CYNHN", "Opia", "Spotify", true, art, 1),
                Path.ChangeExtension(a[2], ".albumoff.png"), scale, reg, bold);
            // without the play state, playing and paused
            Publisher.DemoShowPlayState = false;
            foreach (var playing in new[] { true, false })
                Publisher.RenderToPng(new NowPlaying("夜に駆ける - とても長い曲名のテストです。とても長い曲名", "YOASOBI", "THE BOOK", "Spotify", playing, art, 1,
                        new Timeline(TimeSpan.FromSeconds(111), TimeSpan.FromSeconds(222), System.Diagnostics.Stopwatch.GetTimestamp(), 0)),
                    Path.ChangeExtension(a[2], $".nostate-{(playing ? "playing" : "paused")}.png"), scale, reg, bold);
            Publisher.DemoShowPlayState = true;
            // and with a playback position: the progress bar takes the album's line
            foreach (var (name, pos, len) in new[] { ("start", 2, 222), ("middle", 111, 222), ("long", 754, 5025), ("end", 222, 222) })
                Publisher.RenderToPng(new NowPlaying("Opia", "CYNHN", "Opia", "Spotify", true, art, 1,
                        new Timeline(TimeSpan.FromSeconds(pos), TimeSpan.FromSeconds(len), System.Diagnostics.Stopwatch.GetTimestamp(), 0)),
                    Path.ChangeExtension(a[2], $".progress-{name}.png"), scale, reg, bold);
            Publisher.DemoShowAlbum = true;
            Publisher.RenderToPng(new NowPlaying("Opia", "", "", "Chrome", true, null, 1),
                Path.ChangeExtension(a[2], ".titleonly.png"), scale, reg, bold);
            Publisher.RenderToPng(new NowPlaying("Opia", "", "Opia", "Spotify", false, art, 1),
                Path.ChangeExtension(a[2], ".noartist.png"), scale, reg, bold);
            File.WriteAllLines(Path.ChangeExtension(a[2], ".log"), dlog);
            return;
        }
        var log = new List<string>();
        try
        {
            using var media = new MediaSource { PreferredApp = Settings.Load().PreferredApp };
            double secs = a.Length > 3 ? double.Parse(a[3]) : 4;
            var end = DateTime.Now.AddSeconds(secs);
            while (DateTime.Now < end) Thread.Sleep(200);
            var np = media.Current;
            log.Add(np == null ? "nothing playing" : $"app={np.App} playing={np.Playing} title={np.Title} artist={np.Artist} album={np.Album} art={(np.Art == null ? "none" : $"{np.Art.Width}x{np.Art.Height}")}");
            if (media.LastError != null) log.Add("error: " + media.LastError);
            if (np != null)
            {
                // render like the running app: game fonts and radio sprites (the user's font settings apply)
                var cfg = Settings.Load();
                var (reg, bold) = Publisher.LoadFontsNow(cfg.GamePath, log.Add);
                if (GameArchive.FindGame(cfg.GamePath) is string game) Publisher.DemoSprites = GameSprites.Load(game, log.Add);
                Publisher.DemoCustomFont = string.IsNullOrWhiteSpace(cfg.CustomFont) ? null : cfg.CustomFont;
                Publisher.DemoTextOffset = Publisher.DemoCustomFont == null ? 0 : (float)cfg.GetTextOffset(Publisher.DemoCustomFont);
                Publisher.DemoShowAlbum = cfg.ShowAlbum;
                Publisher.DemoCover = cfg.Cover;
                Publisher.DemoShowPlayState = cfg.ShowPlayState;
                log.Add($"font: {(Publisher.DemoCustomFont ?? "game (default)")}, offset {Publisher.DemoTextOffset}, album {(cfg.ShowAlbum ? "on" : "off")}");
                foreach (var (label, text, f) in new[] { ("title", np.Title, bold), ("artist", np.Artist, reg), ("album", np.Album, reg) })
                {
                    var missing = f == null ? "" : string.Concat(text.EnumerateRunes().Select(r => r.ToString()).Where(s => !f.CanRender(s)).Distinct());
                    log.Add($"  {label}: \"{text}\" -> " + (Publisher.DemoCustomFont != null ? "custom font"
                        : f == null ? "Segoe UI / Yu Gothic UI (game font not loaded)"
                        : missing.Length == 0 ? "game font" : $"FALLBACK: whole line in Segoe UI / Yu Gothic UI (game font lacks {missing})"));
                }
                Publisher.RenderToPng(np, a[1], 4, reg, bold);
            }
        }
        catch (Exception ex) { log.Add("ERROR " + ex); }
        File.WriteAllLines(a[2], log);
    }
}

