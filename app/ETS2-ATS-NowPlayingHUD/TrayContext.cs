using System.Reflection;

namespace NowPlayingHud;

/// <summary>Tray icon and menu (opens with either mouse button). Texts come from <see cref="Strings"/>.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly Settings _cfg = Settings.Load();
    private readonly MediaSource _media;
    private readonly Publisher _pub;
    private readonly UsageData _usage;
    private readonly NotifyIcon _icon;
    private readonly ContextMenuStrip _menu = new();
    private readonly GlobalHotkey _hotkey = new();
    private readonly ToolStripMenuItem _show = new();
    private readonly ToolStripMenuItem _hotkeyItem = new();
    private readonly ToolStripMenuItem _offsetLabel = new() { Enabled = false };
    private readonly ToolStripMenuItem _offsetUp = new();
    private readonly ToolStripMenuItem _offsetDown = new();
    private readonly ToolStripMenuItem _offsetReset = new();
    private bool _keepMenuOpen;
    private const double OffsetStep = 0.5, OffsetMax = 20; // HUD units (1 unit = 1.6 px at 1440p)
    private readonly ToolStripMenuItem _song = new() { Enabled = false };
    private readonly ToolStripMenuItem _game = new() { Enabled = false };
    private readonly ToolStripMenuItem _modSize = new() { Enabled = false, Visible = false };
    private readonly ToolStripMenuItem _opacity = new();
    private readonly ToolStripMenuItem _opacityAuto = new();
    private readonly ToolStripMenuItem _opacityCustom = new();
    private readonly ToolStripMenuItem _look = new();       // submenu: everything about how the widget looks
    private readonly ToolStripMenuItem _line3 = new();
    private readonly ToolStripMenuItem _line3Album = new();
    private readonly ToolStripMenuItem _line3Progress = new();
    private readonly ToolStripMenuItem _cover = new();
    private readonly (CoverMode Mode, T Text, ToolStripMenuItem Item)[] _coverModes =
    {
        (CoverMode.Fit, T.CoverFit, new()), (CoverMode.Compact, T.CoverCompact, new()), (CoverMode.Crop, T.CoverCrop, new()), (CoverMode.Stretch, T.CoverStretch, new()),
    };
    private readonly ToolStripMenuItem _paused = new();
    private readonly ToolStripMenuItem _playState = new();
    private readonly ToolStripMenuItem _prefer = new();
    private readonly ToolStripMenuItem _preferAuto = new();
    private readonly ToolStripMenuItem _preferHint = new() { Enabled = false };
    private readonly ToolStripMenuItem _font = new();
    private readonly ToolStripMenuItem _fontDefault = new();
    private readonly ToolStripMenuItem _fontCustom = new();
    private readonly ToolStripMenuItem _language = new();
    private readonly ToolStripMenuItem _languageAuto = new();
    private readonly ToolStripMenuItem _autoStart = new();
    private readonly ToolStripMenuItem _sendUsage = new();
    private readonly ToolStripMenuItem _gitHub = new();
    private readonly ToolStripMenuItem _about = new();
    private readonly ToolStripMenuItem _quit = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };

    /// <summary>"ETS2: Installed" etc. in the menu, with install / uninstall in its submenu.</summary>
    private sealed class GameItem(GameInfo game)
    {
        public GameInfo Game { get; } = game;
        public ToolStripMenuItem Root { get; } = new();
        public ToolStripMenuItem Action { get; } = new();
        public ToolStripMenuItem Remove { get; } = new();
        public ToolStripMenuItem Folder { get; } = new() { Enabled = false };   // where the game is (information only)
        public ToolStripSeparator FolderSep { get; } = new();
        public ToolStripMenuItem ChooseDir { get; } = new();
        public ToolStripMenuItem AutoDir { get; } = new();
        public InstallState State { get; set; } = InstallState.Checking;
        public string? Dir { get; set; }
        public string? ModSize { get; set; }   // the game resolution the installed mod was made for, e.g. "2560x1440"
    }
    private readonly GameItem[] _games = Games.All.OrderBy(g => g.Short == "ETS2" ? 0 : 1).Select(g => new GameItem(g)).ToArray();
    private readonly SynchronizationContext _ui;
    private int _checking;
    private volatile bool _recheck;
    private readonly HashSet<string> _adminNoticeShown = new();
    private int _ticks;
    private bool _wasConnected;
    private DateTime _fastCheckUntil;

    /// <param name="selfTest">Only for a picture of the menu: sends no usage data.</param>
    public TrayContext(bool selfTest = false)
    {
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        Strings.Select(_cfg.Language);
        _media = new MediaSource { PreferredApp = _cfg.PreferredApp, PreferPaused = _cfg.ShowWhenPaused };
        _pub = new Publisher(_cfg, _media);
        _usage = new UsageData(_cfg.SendUsageData && !selfTest);

        Games.ManualDirs = new Dictionary<string, string>(_cfg.GameDirs);
        foreach (var gi in _games)
        {
            gi.Action.Click += (_, _) => InstallOrRemove(gi, remove: false);
            gi.Remove.Click += (_, _) => InstallOrRemove(gi, remove: true);
            gi.ChooseDir.Click += (_, _) => ChooseGameDir(gi);
            gi.AutoDir.Click += (_, _) => SetGameDir(gi, null);
            gi.Root.DropDownItems.AddRange(new ToolStripItem[]
            {
                gi.Folder, gi.FolderSep, gi.Action, gi.Remove, new ToolStripSeparator(), gi.ChooseDir, gi.AutoDir,
            });
        }

        _show.Click += (_, _) => ToggleWidget();
        _hotkeyItem.Click += (_, _) => ChooseHotkey();
        _hotkey.Pressed += ToggleWidget;
        var hk = GlobalHotkey.Parse(_cfg.Hotkey);
        if (hk != Keys.None && !_hotkey.Set(hk))
            _pendingWarning = $"{Strings.Get(T.Hotkey)}: {GlobalHotkey.Format(hk)}\n{Strings.Get(T.HotkeyInUse)}";

        _line3Album.Click += (_, _) => { _cfg.ShowAlbum = true; _cfg.Save(); UpdateTexts(); };
        _line3Progress.Click += (_, _) => { _cfg.ShowAlbum = false; _cfg.Save(); UpdateTexts(); };
        _line3.DropDownItems.AddRange(new ToolStripItem[] { _line3Progress, _line3Album });
        foreach (var (mode, _, item) in _coverModes)
        {
            item.Click += (_, _) => { _cfg.Cover = mode; _cfg.Save(); UpdateTexts(); };
            _cover.DropDownItems.Add(item);
        }
        _paused.Click +=(_, _) => { _media.PreferPaused = _cfg.ShowWhenPaused = !_cfg.ShowWhenPaused; _cfg.Save(); UpdateTexts(); };
        _playState.Click += (_, _) => { _cfg.ShowPlayState = !_cfg.ShowPlayState; _cfg.Save(); UpdateTexts(); };
        _preferAuto.Click += (_, _) => PreferApp(null);
        _prefer.DropDownItems.AddRange(new ToolStripItem[] { _preferAuto, new ToolStripSeparator(), _preferHint });

        _opacityAuto.Click += (_, _) => { _cfg.BackgroundAlpha = -1; _cfg.Save(); UpdateTexts(); UpdateStatus(); };
        _opacityCustom.Click += (_, _) => ChooseOpacity();
        _opacity.DropDownItems.AddRange(new ToolStripItem[] { _opacityAuto, _opacityCustom });

        _fontDefault.Click +=(_, _) => { _cfg.CustomFont = null; _cfg.Save(); UpdateTexts(); };
        _fontCustom.Click += (_, _) => ChooseFont();
        _offsetUp.Click += (_, _) => MoveText(-OffsetStep);
        _offsetDown.Click += (_, _) => MoveText(+OffsetStep);
        _offsetReset.Click += (_, _) => MoveText(0);
        _font.DropDownItems.AddRange(new ToolStripItem[]
        {
            _fontDefault, _fontCustom, new ToolStripSeparator(), _offsetLabel, _offsetUp, _offsetDown, _offsetReset,
        });
        // keep the menu open while nudging the text, so the result can be watched in game
        _font.DropDown.ItemClicked += (_, e) => _keepMenuOpen = e.ClickedItem == _offsetUp || e.ClickedItem == _offsetDown || e.ClickedItem == _offsetReset;
        _font.DropDown.Closing += KeepOpen;
        _look.DropDown.Closing += KeepOpen;
        _menu.Closing += KeepOpen;

        _languageAuto.Click += (_, _) => SetLanguage(null);
        _language.DropDownItems.Add(_languageAuto);
        _language.DropDownItems.Add(new ToolStripSeparator());
        foreach (var (code, name) in Strings.Languages)
        {
            var item = new ToolStripMenuItem(name) { Tag = code };
            item.Click += (_, _) => SetLanguage(code);
            _language.DropDownItems.Add(item);
        }

        _autoStart.Click += (_, _) =>
        {
            try { Settings.AutoStart = !SafeAutoStart(); } catch (Exception ex) { MessageBox.Show(ex.Message, AppInfo.Name); }
            UpdateTexts();
        };
        _sendUsage.Click += (_, _) =>
        {
            _cfg.SendUsageData = !_cfg.SendUsageData;
            _usage.SetEnabled(_cfg.SendUsageData);
            _cfg.Save();
            UpdateTexts();
        };
        _gitHub.Click += (_, _) => OpenGitHub();
        _about.Click += (_, _) => { using var dlg = new AboutDialog(); dlg.ShowDialog(); };
        _quit.Click += (_, _) => ExitThread();

        // what is going on | what is shown | in which games | the app itself
        _look.DropDownItems.AddRange(new ToolStripItem[] { _line3, _playState, _cover, new ToolStripSeparator(), _font, _opacity });
        _menu.Items.AddRange(new ToolStripItem[]
        {
            _song, _game, new ToolStripSeparator(),
            _show, _paused, _hotkeyItem, _prefer, _look, new ToolStripSeparator(),
        });
        _menu.Items.AddRange(_games.Select(gi => (ToolStripItem)gi.Root).ToArray());
        _menu.Items.AddRange(new ToolStripItem[]
        {
            _modSize, new ToolStripSeparator(),
            _language, _autoStart, _sendUsage, _gitHub, _about, new ToolStripSeparator(),
            _quit,
        });
        _menu.Opening += (_, _) => { if (_cfg.Language == null) Strings.Select(null); ListApps(); UpdateTexts(); UpdateStatus(); CheckGames(); };

        _icon = new NotifyIcon { Icon = AppInfo.LoadIcon(SystemInformation.SmallIconSize.Width), ContextMenuStrip = _menu, Visible = true, Text = AppInfo.Name };
        _icon.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) ShowMenu(); };
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
        UpdateTexts();
        UpdateStatus();
        CheckGames();
        if (_pendingWarning != null) _icon.ShowBalloonTip(8000, AppInfo.Name, _pendingWarning, ToolTipIcon.Warning);
    }

    private string? _pendingWarning;

    /// <summary>Every second: the status lines, and when to look at the games again (see <see cref="CheckGames"/>).</summary>
    private void OnTick()
    {
        UpdateStatus();
        _ticks++;
        bool connected = _pub.GameConnected;
        if (_wasConnected && !connected) _fastCheckUntil = DateTime.UtcNow.AddMinutes(1); // the game is closing: it writes config.cfg on exit
        _wasConnected = connected;
        if (connected && _pub.Visible != null) _usage.Shown();
        if (connected) return;                                                         // nothing can be replaced while it runs
        if (_ticks % 30 == 0 || (DateTime.UtcNow < _fastCheckUntil && _ticks % 2 == 0)) CheckGames();
    }

    /// <summary>--selftest menu: the context menu and its submenus as it looks after the game check, to a PNG.</summary>
    internal void RenderMenuWhenChecked(string png, string? lang)
    {
        if (lang != null) { _cfg.Language = lang; Strings.Select(lang); UpdateTexts(); } // not saved
        var t = new System.Windows.Forms.Timer { Interval = 200 };
        t.Tick += (_, _) =>
        {
            if (_games.Any(g => g.State == InstallState.Checking)) return;
            t.Stop();
            _menu.Show(new Point(0, 0));
            Application.DoEvents();
            var shots = new List<Bitmap>();
            void Shoot(ToolStripDropDown d)
            {
                Application.DoEvents();
                var b = new Bitmap(d.Width, d.Height);
                d.DrawToBitmap(b, new Rectangle(0, 0, d.Width, d.Height));
                shots.Add(b);
            }
            Shoot(_menu);
            foreach (var i in new[] { _prefer, _look, _line3, _cover, _font, _opacity, _games[0].Root }) { i.ShowDropDown(); Shoot(i.DropDown); }
            using var bmp = new Bitmap(shots[0].Width + 8 + shots.Skip(1).Max(b => b.Width), Math.Max(shots[0].Height, shots.Skip(1).Sum(b => b.Height + 8)));
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.DrawImageUnscaled(shots[0], 0, 0);
                int y = 0;
                foreach (var b in shots.Skip(1)) { g.DrawImageUnscaled(b, shots[0].Width + 8, y); y += b.Height + 8; }
            }
            foreach (var b in shots) b.Dispose();
            bmp.Save(png);
            _menu.Close();
            ExitThread();
        };
        t.Start();
    }

    /// <summary>
    /// Brings closed games up to date (GameInstaller.Maintain: mod for the current resolution / HUD, newer plugin),
    /// re-checks what is installed where (reads game files, so in the background) and updates the items.
    /// Runs at start, every 30 s, every 2 s for a minute after the game disconnects (so a resolution changed in game
    /// is in the mod before the next start), when the menu opens and after an install.
    /// </summary>
    private void CheckGames()
    {
        // a check already running may have read the old folders: run once more when it is done
        if (Interlocked.Exchange(ref _checking, 1) == 1) { _recheck = true; return; }
        _recheck = false;
        Task.Run(() =>
        {
            var upkeep = _games.Select(gi => { try { return GameInstaller.Maintain(gi.Game); } catch { return default; } }).ToArray();
            var states = _games.Select(gi => { try { return GameInstaller.Check(gi.Game); } catch { return InstallState.NotFound; } }).ToArray();
            var dirs = _games.Select(gi => { try { return Games.InstallDir(gi.Game); } catch { return null; } }).ToArray();
            var sizes = _games.Select(gi => ModBuilder.ReadScreen(GameInstaller.ModPath(gi.Game))).ToArray();
            _ui.Post(_ =>
            {
                for (int i = 0; i < _games.Length; i++) (_games[i].State, _games[i].Dir, _games[i].ModSize) = (states[i], dirs[i], sizes[i]);
                Interlocked.Exchange(ref _checking, 0);
                // the plugin is under Program Files or similar: say so once, rather than a UAC prompt out of nowhere
                for (int i = 0; i < _games.Length; i++)
                    if (upkeep[i].PluginNeedsAdmin && _adminNoticeShown.Add(_games[i].Game.Short))
                    {
                        var text = string.Format(Strings.Get(T.PluginNeedsAdmin), _games[i].Game.Name);
                        _icon.ShowBalloonTip(10000, AppInfo.Name, text.Length > 255 ? text[..254] + "…" : text, ToolTipIcon.Info);
                    }
                if (_recheck) { CheckGames(); return; }
                UpdateGameTexts();
            }, null);
        });
    }

    private void UpdateGameTexts()
    {
        // under "connected / not connected": the game resolution the mod installed in each game was made for
        var sizes = _games.Where(gi => gi.ModSize != null).Select(gi => $"{gi.Game.Short} {gi.ModSize}").ToList();
        _modSize.Text = sizes.Count > 0 ? string.Format(Strings.Get(T.ModResolution), string.Join(" / ", sizes)) : "";
        _modSize.Visible = sizes.Count > 0;
        foreach (var gi in _games)
        {
            gi.Root.Text = $"{gi.Game.Short}: " + gi.State switch
            {
                InstallState.Checking => "…",
                InstallState.NotFound => Strings.Get(T.StateNotFound),
                InstallState.NotInstalled => Strings.Get(T.StateNotInstalled),
                InstallState.Outdated => Strings.Get(T.StateOutdated),
                _ => Strings.Get(T.StateInstalled),
            };
            // the folder in use, shown when known (a chosen folder or one found through Steam)
            bool showDir = gi.State != InstallState.Checking && gi.Dir != null;
            gi.Folder.Text = gi.Dir ?? "";
            gi.Folder.Visible = gi.FolderSep.Visible = showDir;
            gi.ChooseDir.Text = Strings.Get(T.ChooseFolder);
            gi.AutoDir.Text = Strings.Get(T.AutoDetectFolder);
            gi.AutoDir.Visible = Games.ManualDirs.ContainsKey(gi.Game.Short);
            gi.Action.Text = Strings.Get(gi.State switch
            {
                InstallState.Installed or InstallState.Outdated => T.Reinstall,
                _ => T.Install,
            });
            gi.Action.Enabled = gi.State is InstallState.NotInstalled or InstallState.Outdated or InstallState.Installed;
            gi.Remove.Text = Strings.Get(T.Uninstall);
            gi.Remove.Enabled = gi.State is InstallState.Outdated or InstallState.Installed;
        }
    }

    /// <summary>"Choose folder...": for a game Steam does not know about (other store, moved folder ...).</summary>
    private void ChooseGameDir(GameItem gi)
    {
        var g = gi.Game;
        using var dlg = new FolderBrowserDialog
        {
            Description = string.Format(Strings.Get(T.ChooseFolderPrompt), g.Name),
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
            InitialDirectory = gi.Dir ?? Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        var dir = Games.FindGameDirFrom(g, dlg.SelectedPath);
        if (dir == null)
        {
            MessageBox.Show(string.Format(Strings.Get(T.FolderInvalid), g.Name), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        SetGameDir(gi, dir);
    }

    /// <summary>Uses <paramref name="dir"/> for the game from now on (null: find it through Steam again).</summary>
    private void SetGameDir(GameItem gi, string? dir)
    {
        var dirs = new Dictionary<string, string>(_cfg.GameDirs);
        if (dir == null) dirs.Remove(gi.Game.Short); else dirs[gi.Game.Short] = dir;
        _cfg.GameDirs = dirs;
        _cfg.Save();
        Games.ManualDirs = new Dictionary<string, string>(dirs);
        _pub.GameFolderChanged();
        gi.State = InstallState.Checking;
        UpdateGameTexts();
        CheckGames();
    }

    private void InstallOrRemove(GameItem gi, bool remove)
    {
        var g = gi.Game;
        if (remove && MessageBox.Show(string.Format(Strings.Get(T.UninstallConfirm), g.Name), AppInfo.Name,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        bool done = false;
        try
        {
            if (remove) GameInstaller.Uninstall(g); else GameInstaller.Install(g);
            done = true;
        }
        catch (GameRunningException)
        {
            MessageBox.Show(string.Format(Strings.Get(T.CloseGameFirst), g.Name), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (UnauthorizedAccessException)
        {
            // the game folder is not writable for this user (e.g. under Program Files): retry as administrator
            done = GameInstaller.RunElevated(remove ? "uninstall" : "install", g);
        }
        catch (Exception ex)
        {
            MessageBox.Show(string.Format(Strings.Get(T.ActionFailed), g.Name, ex.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        if (done)
            MessageBox.Show(string.Format(Strings.Get(remove ? T.UninstallDone : T.InstallDone), g.Name), AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        gi.State = InstallState.Checking;
        UpdateGameTexts();
        CheckGames();
    }

    private void PreferApp(string? id)
    {
        _media.PreferredApp = _cfg.PreferredApp = id;
        _cfg.Save();
        UpdateTexts();
    }

    /// <summary>The apps with media right now and the chosen one, between "automatic" and the hint (when the menu opens).</summary>
    private void ListApps()
    {
        foreach (var old in _prefer.DropDownItems.OfType<ToolStripMenuItem>().Where(i => i.Tag is string).ToList()) old.Dispose(); // also takes it out
        var ids = _media.Apps.Concat(_cfg.PreferredApp is { } p ? new[] { p } : Array.Empty<string>()).Distinct();
        foreach (var (id, name) in ids.Select(id => (id, AppNames.Get(id))).OrderBy(a => a.Item2, StringComparer.CurrentCultureIgnoreCase))
        {
            var item = new ToolStripMenuItem(name.Replace("&", "&&")) { Tag = id };
            item.Click += (_, _) => PreferApp(id);
            _prefer.DropDownItems.Insert(_prefer.DropDownItems.IndexOf(_preferHint), item);
        }
    }

    private void ToggleWidget()
    {
        _cfg.ShowWidget = !_cfg.ShowWidget;
        _cfg.Save();
        UpdateTexts();
    }

    private void ChooseHotkey()
    {
        var old = GlobalHotkey.Parse(_cfg.Hotkey);
        _hotkey.Clear(); // so pressing the current combination reaches the dialog
        using var dlg = new HotkeyDialog(old);
        var keys = dlg.ShowDialog() == DialogResult.OK ? dlg.Result : old;
        if (!_hotkey.Set(keys))
        {
            MessageBox.Show(Strings.Get(T.HotkeyInUse), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            keys = _hotkey.Set(old) ? old : Keys.None;
        }
        _cfg.Hotkey = keys == Keys.None ? null : GlobalHotkey.Format(keys);
        _cfg.Save();
        UpdateTexts();
    }

    private void MoveText(double delta)
    {
        double v = delta == 0 ? 0 : Math.Clamp(_cfg.GetTextOffset(_cfg.CustomFont) + delta, -OffsetMax, OffsetMax);
        _cfg.SetTextOffset(_cfg.CustomFont, v);
        _cfg.Save();
        UpdateTexts();
        // the click's close requests (submenu and root) have all been cancelled by now
        _menu.BeginInvoke(() => _keepMenuOpen = false);
    }

    private void KeepOpen(object? sender, ToolStripDropDownClosingEventArgs e)
    {
        if (_keepMenuOpen && e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true;
    }

    /// <summary>
    /// Opens the context menu on left click too. NotifyIcon's own (private) ShowContextMenu positions it
    /// like a right click and makes it close when clicking elsewhere.
    /// </summary>
    private void ShowMenu()
    {
        var show = typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic);
        if (show != null) show.Invoke(_icon, null);
        else _menu.Show(Cursor.Position);
    }

    private static bool SafeAutoStart() { try { return Settings.AutoStart; } catch { return false; } }

    /// <summary>The project page in the default browser.</summary>
    private static void OpenGitHub()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(AppInfo.GitHubUrl) { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) { MessageBox.Show($"{AppInfo.GitHubUrl}\n\n{ex.Message}", AppInfo.Name); }
    }

    private void SetLanguage(string? code)
    {
        _cfg.Language = code;
        _cfg.Save();
        Strings.Select(code);
        UpdateTexts();
        UpdateStatus();
    }

    /// <summary>Custom opacity: starts from what is shown now (the game's value when coming from automatic).</summary>
    private void ChooseOpacity()
    {
        int old = _cfg.BackgroundAlpha;
        using var dlg = new OpacityDialog(_pub.BackgroundAlpha);
        dlg.Preview += a => _cfg.BackgroundAlpha = a; // live in game, saved only on OK
        if (dlg.ShowDialog() == DialogResult.OK)
        {
            _cfg.BackgroundAlpha = dlg.Alpha;
            _cfg.Save();
        }
        else _cfg.BackgroundAlpha = old;
        UpdateTexts();
        UpdateStatus();
    }

    private void ChooseFont()
    {
        using var dlg = new FontDialog
        {
            ShowEffects = false, ShowColor = false, AllowVerticalFonts = false,
            FontMustExist = true, ShowHelp = false,
        };
        try { dlg.Font = new Font(_cfg.CustomFont ?? "Segoe UI", 12); } catch { }
        try
        {
            if (dlg.ShowDialog() != DialogResult.OK) return;
            _cfg.CustomFont = dlg.Font.FontFamily.Name;
            _cfg.Save();
        }
        catch (ArgumentException) // e.g. non-TrueType fonts ("Only TrueType fonts are supported")
        {
            MessageBox.Show(Strings.Get(T.FontUnusable), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        UpdateTexts();
    }

    /// <summary>Static texts and check marks (language / settings changed).</summary>
    private void UpdateTexts()
    {
        UpdateGameTexts();
        _show.Text = Strings.Get(T.ShowWidget);
        _show.Checked = _cfg.ShowWidget;
        var hk = GlobalHotkey.Parse(_cfg.Hotkey);
        _hotkeyItem.Text = $"{Strings.Get(T.Hotkey)}: {(hk == Keys.None ? Strings.Get(T.HotkeyNone) : GlobalHotkey.Format(hk))}...";

        // height adjustment is for custom fonts only: the game font is already placed like in game
        bool custom = _cfg.CustomFont != null;
        double off = custom ? _cfg.GetTextOffset(_cfg.CustomFont) : 0;
        _offsetLabel.Text = $"{Strings.Get(T.TextPosition)}: {off.ToString("+0.0;-0.0;0.0", System.Globalization.CultureInfo.InvariantCulture)}";
        _offsetUp.Text = "▲ " + Strings.Get(T.MoveUp);
        _offsetDown.Text = "▼ " + Strings.Get(T.MoveDown);
        _offsetReset.Text = Strings.Get(T.Reset);
        _offsetUp.Enabled = custom && off > -OffsetMax;
        _offsetDown.Enabled = custom && off < OffsetMax;
        _offsetReset.Enabled = custom;

        bool customAlpha = _cfg.BackgroundAlpha >= 0;
        _opacityAuto.Text = Strings.Get(T.OpacityAuto);
        _opacityAuto.Checked = !customAlpha;
        _opacityCustom.Text = Strings.Get(T.OpacityCustom) + (customAlpha ? $" ({OpacityDialog.Percent(_cfg.BackgroundAlpha)}%)" : "");
        _opacityCustom.Checked = customAlpha;

        _look.Text = Strings.Get(T.Appearance);
        _line3.Text = Strings.Get(T.ThirdLine);
        _line3Album.Text = Strings.Get(T.ThirdLineAlbum);
        _line3Album.Checked = _cfg.ShowAlbum;
        _line3Progress.Text = Strings.Get(T.ThirdLineProgress);
        _line3Progress.Checked = !_cfg.ShowAlbum;
        _cover.Text = Strings.Get(T.NonSquareCover);
        foreach (var (mode, text, item) in _coverModes) { item.Text = Strings.Get(text); item.Checked = _cfg.Cover == mode; }
        _paused.Text = Strings.Get(T.ShowWhenPaused);
        _paused.Checked = _cfg.ShowWhenPaused;
        _playState.Text = Strings.Get(T.ShowPlayState);
        _playState.Checked = _cfg.ShowPlayState;
        _prefer.Text = Strings.Get(T.PreferredApp);
        _preferAuto.Text = Strings.Get(T.PreferredAppAuto);
        _preferAuto.Checked = _cfg.PreferredApp == null;
        _preferHint.Text = Strings.Get(T.PreferredAppHint);
        foreach (var item in _prefer.DropDownItems.OfType<ToolStripMenuItem>())
            if (item.Tag is string id) item.Checked = id == _cfg.PreferredApp;

        _font.Text = Strings.Get(T.Font);
        _fontDefault.Text = Strings.Get(T.FontDefault);
        _fontDefault.Checked = _cfg.CustomFont == null;
        _fontCustom.Text = Strings.Get(T.FontCustom) + (_cfg.CustomFont != null ? $" ({_cfg.CustomFont})" : "");
        _fontCustom.Checked = _cfg.CustomFont != null;

        _language.Text = Strings.Get(T.Language);
        _languageAuto.Text = Strings.Get(T.LanguageAuto);
        _languageAuto.Checked = _cfg.Language == null;
        foreach (var item in _language.DropDownItems.OfType<ToolStripMenuItem>())
            if (item.Tag is string code) item.Checked = code == _cfg.Language;

        _autoStart.Text = Strings.Get(T.AutoStart);
        _autoStart.Checked = SafeAutoStart();
        _sendUsage.Text = Strings.Get(T.SendUsageData);
        _sendUsage.Checked = _cfg.SendUsageData;
        _gitHub.Text = Strings.Get(T.OpenGitHub);
        _about.Text = Strings.Get(T.About);
        _quit.Text = Strings.Get(T.Quit);
    }

    /// <summary>Live status lines (every second).</summary>
    private void UpdateStatus()
    {
        var np = _media.Current;
        _song.Text = np == null ? Strings.Get(T.NoTrack) : $"{(np.Playing ? "▶" : "❚❚")} {Shorten(np.Artist.Length > 0 ? $"{np.Title} — {np.Artist}" : np.Title, SongWidth).Replace("&", "&&")}";
        _game.Text = Strings.Get(_pub.GameConnected ? T.Connected : T.NotConnected);
        _opacity.Text = _pub.OpacityStatus;
        var tip = AppInfo.Name + "\n" +(np == null ? Strings.Get(T.NothingPlaying) : np.Title);
        _icon.Text = tip.Length > 63 ? tip[..62] + "…" : tip;
    }

    private const int SongWidth = 48; // about as wide as the widest other items, so a long title does not stretch the menu

    /// <summary>Cuts the text to this many half-width characters (a kanji or kana counts as two), ending in "..." if it was longer.</summary>
    internal static string Shorten(string text, int width)
    {
        static int Width(string element) => element[0] >= 0x1100 && element[0] is not (>= '\uFF61' and <= '\uFFDC') ? 2 : 1;
        var elements = new List<string>(); // whole characters as seen on screen: emoji and accents are not split
        for (var e = System.Globalization.StringInfo.GetTextElementEnumerator(text); e.MoveNext();) elements.Add(e.GetTextElement());
        if (elements.Sum(Width) <= width) return text;
        int used = 3, n = 0;
        while (used + Width(elements[n]) <= width) used += Width(elements[n++]);
        return string.Concat(elements.Take(n)).TrimEnd() + "...";
    }

    protected override void ExitThreadCore()
    {
        _timer.Stop();
        _hotkey.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        _pub.Dispose();
        _media.Dispose();
        _menu.Dispose();
        base.ExitThreadCore();
    }
}
