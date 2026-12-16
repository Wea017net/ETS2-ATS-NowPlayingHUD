using System.Drawing.Drawing2D;
using System.Reflection;

namespace NowPlayingHud;

/// <summary>Tray icon and menu (opens with either mouse button). Texts come from <see cref="Strings"/>.</summary>
internal sealed class TrayContext : ApplicationContext
{
    private readonly Settings _cfg = Settings.Load();
    private readonly MediaSource _media;
    private readonly Publisher _pub;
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
    private readonly ToolStripMenuItem _album = new();
    private readonly ToolStripMenuItem _paused = new();
    private readonly ToolStripMenuItem _font = new();
    private readonly ToolStripMenuItem _fontDefault = new();
    private readonly ToolStripMenuItem _fontCustom = new();
    private readonly ToolStripMenuItem _language = new();
    private readonly ToolStripMenuItem _languageAuto = new();
    private readonly ToolStripMenuItem _autoStart = new();
    private readonly ToolStripMenuItem _about = new();
    private readonly ToolStripMenuItem _quit = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };

    /// <summary>"ETS2: Installed" etc. at the top of the menu, with install / uninstall in its submenu.</summary>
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

    public TrayContext()
    {
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        Strings.Select(_cfg.Language);
        _media = new MediaSource();
        _pub = new Publisher(_cfg, _media);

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

        _album.Click += (_, _) => { _cfg.ShowAlbum = !_cfg.ShowAlbum; _cfg.Save(); UpdateTexts(); };
        _paused.Click +=(_, _) => { _cfg.ShowWhenPaused = !_cfg.ShowWhenPaused; _cfg.Save(); UpdateTexts(); };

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
        _about.Click += (_, _) => { using var dlg = new AboutDialog(); dlg.ShowDialog(); };
        _quit.Click += (_, _) => ExitThread();

        _menu.Items.AddRange(_games.Select(gi => (ToolStripItem)gi.Root).ToArray());
        _menu.Items.AddRange(new ToolStripItem[]
        {
            new ToolStripSeparator(),
            _show, _hotkeyItem, new ToolStripSeparator(),
            _song, _game, _modSize, new ToolStripSeparator(),
            _album, _paused, _opacity, _font, new ToolStripSeparator(),
            _language, _autoStart, _about, new ToolStripSeparator(),
            _quit,
        });
        _menu.Opening += (_, _) => { if (_cfg.Language == null) Strings.Select(null); UpdateTexts(); UpdateStatus(); CheckGames(); };

        _icon = new NotifyIcon { Icon = MakeIcon(), ContextMenuStrip = _menu, Visible = true, Text = AppInfo.Name };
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
        if (connected) return;                                                         // nothing can be replaced while it runs
        if (_ticks % 30 == 0 || (DateTime.UtcNow < _fastCheckUntil && _ticks % 2 == 0)) CheckGames();
    }

    /// <summary>--selftest menu: the context menu (and one game's submenu) as it looks after the game check, to a PNG.</summary>
    internal void RenderMenuWhenChecked(string png, string? lang)
    {
        if (lang != null) { Strings.Select(lang); UpdateTexts(); }
        var t = new System.Windows.Forms.Timer { Interval = 200 };
        t.Tick += (_, _) =>
        {
            if (_games.Any(g => g.State == InstallState.Checking)) return;
            t.Stop();
            _menu.Show(new Point(0, 0));
            _games[0].Root.ShowDropDown();
            Application.DoEvents();
            var sub = _games[0].Root.DropDown;
            using var bmp = new Bitmap(_menu.Width + sub.Width + 8, Math.Max(_menu.Height, sub.Height));
            using (var g = Graphics.FromImage(bmp)) g.Clear(Color.White);
            _menu.DrawToBitmap(bmp, new Rectangle(0, 0, _menu.Width, _menu.Height));
            sub.DrawToBitmap(bmp, new Rectangle(_menu.Width + 8, 0, sub.Width, sub.Height));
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

        _album.Text = Strings.Get(T.ShowAlbum);
        _album.Checked = _cfg.ShowAlbum;
        _paused.Text = Strings.Get(T.ShowWhenPaused);
        _paused.Checked = _cfg.ShowWhenPaused;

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
        _about.Text = Strings.Get(T.About);
        _quit.Text = Strings.Get(T.Quit);
    }

    /// <summary>Live status lines (every second).</summary>
    private void UpdateStatus()
    {
        var np = _media.Current;
        _song.Text = np == null ? Strings.Get(T.NoTrack) : $"{(np.Playing ? "▶" : "❚❚")} {np.Title} — {np.Artist}";
        _game.Text = Strings.Get(_pub.GameConnected ? T.Connected : T.NotConnected);
        _opacity.Text = _pub.OpacityStatus;
        var tip = AppInfo.Name + "\n" +(np == null ? Strings.Get(T.NothingPlaying) : np.Title);
        _icon.Text = tip.Length > 63 ? tip[..62] + "…" : tip;
    }

    private static Icon MakeIcon()
    {
        using var bmp = DrawIcon(32);
        return Icon.FromHandle(bmp.GetHicon());
    }

    /// <summary>The app icon (green note on a dark disc), drawn on a 32-unit grid at any size.</summary>
    public static Bitmap DrawIcon(int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(size / 32f, size / 32f);
        using var bg = new SolidBrush(Color.FromArgb(255, 30, 30, 30));
        g.FillEllipse(bg, 1, 1, 30, 30);
        using var w = new SolidBrush(Color.FromArgb(255, 80, 220, 120));
        g.FillEllipse(w, 8, 19, 9, 7);
        g.FillRectangle(w, 15, 7, 2.5f, 16);
        g.FillPolygon(w, new[] { new PointF(15, 7), new PointF(24, 10), new PointF(24, 14), new PointF(17.5f, 11.5f) });
        return bmp;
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
