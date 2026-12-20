using System.Diagnostics;
using System.Drawing.Imaging;

namespace NowPlayingHud;

/// <summary>
/// Renders the widget and hands frames to the in-game plugin through the shared
/// memory channel. When nothing should be shown it sends a fully transparent frame,
/// so the HUD slot disappears.
/// </summary>
public sealed unsafe class Publisher : IDisposable
{
    private readonly Settings _cfg;
    private readonly MediaSource _media;
    private readonly WidgetRenderer _renderer = new();
    private readonly Thread _thread;
    private volatile bool _stop;
    private SharedChannel _ch;

    public bool GameConnected => _ch.GameActive;

    public Publisher(Settings cfg, MediaSource media)
    {
        _cfg = cfg;
        _media = media;
        _ch = new SharedChannel();
        _thread = new Thread(Loop) { IsBackground = true, Name = "publisher" };
        _thread.Start();
        Task.Run(LoadFonts);
    }

    public string FontStatus { get; private set; } = "loading game font";  // diagnostics only

    private readonly GameSettings _gameSettings = new();

    /// <summary>Panel alpha: the game's route advisor opacity setting (automatic) unless a custom value is configured.</summary>
    public int BackgroundAlpha
    {
        get
        {
            if (_cfg.BackgroundAlpha >= 0) return Math.Clamp(_cfg.BackgroundAlpha, 0, 255);
            _gameSettings.Refresh();
            return (int)Math.Round((_gameSettings.AdviserAlpha ?? 0.8f) * 255);
        }
    }

    public string OpacityStatus
    {
        get
        {
            string label = Strings.Get(T.Opacity);
            if (_cfg.BackgroundAlpha >= 0) return $"{label}: {OpacityDialog.Percent(_cfg.BackgroundAlpha)}%{Strings.Get(T.OpacityFixed)}";
            var a = _gameSettings.AdviserAlpha;
            return a == null ? $"{label}: 80%{Strings.Get(T.OpacityNotFound)}" : $"{label}: {a.Value * 100:0}%{Strings.Get(T.OpacityGame)}";
        }
    }
    private volatile int _fontVersion;
    private int _fontLoading;

    /// <summary>A game folder was chosen by hand: load the game's font now if no game was found at start.</summary>
    public void GameFolderChanged()
    {
        if (_renderer.Regular == null) Task.Run(LoadFonts);
    }

    private void LoadFonts()
    {
        if (Interlocked.Exchange(ref _fontLoading, 1) == 1) return;
        try { LoadFontsOnce(); } finally { Interlocked.Exchange(ref _fontLoading, 0); }
    }

    private void LoadFontsOnce()
    {
        try
        {
            var game = GameArchive.FindGame(_cfg.GamePath) ?? throw new DirectoryNotFoundException("American Truck Simulator / Euro Truck Simulator 2 not found");
            var log = new List<string>();
            var regular = GameFont.Load(game, "normal", log.Add);
            var bold = GameFont.Load(game, "normal_bold", log.Add);
            _renderer.Regular = regular;
            _renderer.Bold = bold;
            try { _renderer.Sprites = GameSprites.Load(game, log.Add); } catch (Exception ex) { log.Add("sprites: " + ex.Message); }
            _fontVersion++;
            FontStatus = "game font loaded";
            if (log.Count > 0) File.AppendAllLines(Path.Combine(GameFont.CacheRoot, "font.log"), log.Prepend(DateTime.Now.ToString("s")));
        }
        catch (Exception ex) { FontStatus = "game font unavailable: " + ex.Message; }
    }

    /// <summary>Synchronous font load for the self test.</summary>
    public static (GameFont?, GameFont?) LoadFontsNow(string? gamePath, Action<string> log)
    {
        var game = GameArchive.FindGame(gamePath);
        if (game == null) { log("game not found"); return (null, null); }
        return (GameFont.Load(game, "normal", log), GameFont.Load(game, "normal_bold", log));
    }

    /// <summary>What should be on screen now (null = hidden: turned off, or nothing playing).</summary>
    public NowPlaying? Visible
    {
        get
        {
            if (!_cfg.ShowWidget) return null;
            var np = _media.Current;
            if (np == null || (!np.Playing && !_cfg.ShowWhenPaused)) return null;
            return np;
        }
    }

    private void Loop()
    {
        var clock = Stopwatch.StartNew();
        bool sentHidden = false;
        long lastVersion = -1;
        int lastW = 0, lastH = 0, lastFont = -1, lastAlpha = -1;
        double lastSend = -10;
        while (!_stop)
        {
            double now = clock.Elapsed.TotalSeconds;
            int sleep = 250;
            try
            {
                var np = Visible;
                var tgt = _ch.Target;
                int w = tgt.W, h = tgt.H;
                if (!tgt.Reported) { w = (int)WidgetRenderer.UnitW * 2; h = (int)WidgetRenderer.UnitH * 2; }
                bool game = _ch.GameActive;
                if (np == null)
                {
                    if (!sentHidden || now - lastSend > 1) { SendClear(w, h); sentHidden = true; lastSend = now; }
                }
                else
                {
                    int alpha = BackgroundAlpha;
                    _renderer.Background = Color.FromArgb(alpha, 0x1E, 0x1E, 0x1E);
                    var custom = string.IsNullOrWhiteSpace(_cfg.CustomFont) ? null : _cfg.CustomFont;
                    float offset = custom == null ? 0 : (float)_cfg.GetTextOffset(custom); // game font: no adjustment
                    bool fontChanged = custom != _renderer.CustomFont || offset != _renderer.TextOffset || _cfg.ShowAlbum != _renderer.ShowAlbum || _cfg.Cover != _renderer.Cover || _cfg.ShowPlayState != _renderer.ShowPlayState;
                    _renderer.CustomFont = custom;
                    _renderer.TextOffset = offset;
                    _renderer.ShowAlbum = _cfg.ShowAlbum;
                    _renderer.Cover = _cfg.Cover;
                    _renderer.ShowPlayState = _cfg.ShowPlayState;
                    bool dirty = sentHidden || fontChanged || np.Version != lastVersion || w != lastW || h != lastH || _fontVersion != lastFont || alpha != lastAlpha;
                    lastFont = _fontVersion;
                    lastAlpha = alpha;
                    // animate only while the game is drawing the HUD
                    bool animate = game && _renderer.Animated;
                    if (dirty || animate || now - lastSend > 1)
                    {
                        var bmp = _renderer.Render(np, w, h, now);
                        Send(bmp, tgt.Rgba, tgt.FlipV);
                        lastVersion = np.Version; lastW = w; lastH = h; lastSend = now;
                        sentHidden = false;
                    }
                    if (game && _renderer.Animated) sleep = Math.Max(10, 1000 / Math.Clamp(_cfg.Fps, 1, 60));
                }
                _ch.Heartbeat();
            }
            catch { /* keep running */ }
            Thread.Sleep(sleep);
        }
    }

    private void SendClear(int w, int h)
    {
        byte* dst = _ch.BackBuffer(out int idx);
        new Span<byte>(dst, w * h * 4).Clear();
        _ch.Publish(idx, w, h, w * 4);
    }

    private void Send(Bitmap bmp, bool rgba, bool flipV)
    {
        int w = bmp.Width, h = bmp.Height;
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte* dst = _ch.BackBuffer(out int idx);
            for (int y = 0; y < h; y++)
            {
                byte* s = (byte*)data.Scan0 + (long)(flipV ? h - 1 - y : y) * data.Stride;
                byte* d = dst + (long)y * w * 4;
                if (!rgba) Buffer.MemoryCopy(s, d, w * 4, w * 4);
                else
                    for (int x = 0; x < w * 4; x += 4)
                    { d[x] = s[x + 2]; d[x + 1] = s[x + 1]; d[x + 2] = s[x]; d[x + 3] = s[x + 3]; }
            }
            _ch.Publish(idx, w, h, w * 4);
        }
        finally { bmp.UnlockBits(data); }
    }

    /// <summary>Render the current state into a PNG (self test).</summary>
    public static GameSprites? DemoSprites;
    public static string? DemoCustomFont;
    public static float DemoTextOffset;
    public static bool DemoShowAlbum = true;
    public static CoverMode DemoCover;
    public static bool DemoShowPlayState = true;
    public static void RenderToPng(NowPlaying np, string file, float scale, GameFont? regular = null, GameFont? bold = null)
    {
        using var r = new WidgetRenderer { Regular = regular, Bold = bold, Sprites = DemoSprites, CustomFont = DemoCustomFont, TextOffset = DemoTextOffset, ShowAlbum = DemoShowAlbum, Cover = DemoCover, ShowPlayState = DemoShowPlayState };
        var bmp = r.Render(np, (int)Math.Round(WidgetRenderer.UnitW * scale), (int)Math.Round(WidgetRenderer.UnitH * scale), 3.3);
        bmp.Save(file, ImageFormat.Png);
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join(1000);
        try
        {
            var t = _ch.Target;
            if (t.Reported) SendClear(t.W, t.H);
            _ch.MarkStopped();
        }
        catch { }
        _ch.Dispose();
        _renderer.Dispose();
    }
}
