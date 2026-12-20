using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace NowPlayingHud;

/// <summary>
/// Draws the HUD widget. Geometry follows the game's radio widget
/// (/ui/radio_widget_common.sii, 280 x 64 HUD units): cover 54x54 at (5,5),
/// three text lines in x 66..227, play/pause indicator in x 227..273.
/// Everything is laid out in HUD units and scaled to the texture size the game reports.
/// Text uses the game's own font (GameFont) once it is loaded, GDI+ until then.
/// </summary>
public sealed unsafe class WidgetRenderer : IDisposable
{
    public const float UnitW = 280, UnitH = 64;
    private const float TextLeft = 66, TextRight = 224, TextRightWide = 272, Gap = 36, ScrollSpeed = 24, ScrollPause = 2.5f, Fade = 6;

    private readonly record struct Line(float Top, float Height, bool Bold, Color Color);
    // title, artist, album as in the radio widget's three-line layout (group 113: rows 3-23, 22-40, 40-58)
    private static readonly Line[] Roles =
    {
        new(3, 20, true, Color.White),                      // title
        new(22, 18, false, Color.White),                    // artist
        new(40, 18, false, Color.FromArgb(255, 175, 175, 175)), // album
    };
    // Row centres by number of lines shown, so the block stays centred in the panel:
    // 3 = the radio's three-line rows, 2 = its two-line rows (group 112: 14-32, 32-50), 1 = the panel's middle.
    private static readonly float[][] RowCentres = { new float[0], new[] { 32f }, new[] { 23f, 41f }, new[] { 13f, 31f, 49f } };

    private const int ProgressRole = 2; // in the album's place

    // The game's fatigue gauge (adviser_gps.sii, next to the bed): 4 units high, square ends; colours measured in game.
    private const float BarH = 4, BarGap = 7;
    private static readonly Color BarFill = Color.FromArgb(255, 222, 222, 222), BarTrack = Color.FromArgb(29, 255, 255, 255);

    private readonly Bitmap _noCover = LoadNoCover();
    private readonly CoverImage _cover = new();
    private float _textR = TextRight;
    private float _textL = TextLeft; // further left beside a cover narrower than the box (CoverMode.Compact)
    private Bitmap? _bmp;
    private Graphics? _g;
    private long _version = -1;
    private double _since;
    private NowPlaying? _last;
    private readonly Dictionary<(string, float, bool), Font> _fonts = new();

    /// <summary>Panel colour. The game's HUD panels are #1E1E1E at about 80 % opacity (measured in game).</summary>
    public Color Background { get; set; } = Color.FromArgb(204, 0x1E, 0x1E, 0x1E);
    public GameFont? Regular { get; set; }
    public GameFont? Bold { get; set; }
    /// <summary>Installed font family chosen by the user; null = the game's own font.</summary>
    public string? CustomFont { get; set; }
    /// <summary>Vertical text offset in HUD units (+ = down), to line up fonts that sit high or low.</summary>
    public float TextOffset { get; set; }
    /// <summary>
    /// Third line with the album name. When off, the line shows the playback position instead.
    /// Without either (the media has no album / does not report a position) title and artist are centred.
    /// </summary>
    public bool ShowAlbum { get; set; } = true;
    /// <summary>The animation while playing / the pause mark, at the right end.</summary>
    public bool ShowPlayState { get; set; } = true;
    /// <summary>What to do with covers that are not square.</summary>
    public CoverMode Cover { get; set; }
    /// <summary>The radio widget's own play/pause graphics; self-drawn ones are used until loaded.</summary>
    public GameSprites? Sprites { get; set; }

    /// <summary>True when the last frame had moving parts (equalizer, scrolling text).</summary>
    public bool Animated { get; private set; }

    public Bitmap Render(NowPlaying np, int w, int h, double now)
    {
        if (_bmp == null || _bmp.Width != w || _bmp.Height != h)
        {
            _g?.Dispose(); _bmp?.Dispose();
            _bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            _g = Graphics.FromImage(_bmp);
        }
        var g = _g!;
        if (np.Version != _version && (_version < 0 || TextChanged(np))) _since = now;
        _version = np.Version;
        _last = np;
        double t = now - _since;
        float ppu = w / UnitW;

        g.ResetTransform();
        g.ResetClip();
        g.CompositingMode = CompositingMode.SourceCopy;
        g.Clear(Color.Transparent);
        g.ScaleTransform(w / UnitW, h / UnitH);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;

        // panel (copied, not blended, so the translucent colour lands as is)
        using (var path = RoundRect(new RectangleF(0, 0, UnitW, UnitH), 4))
        using (var b = new SolidBrush(Background))
            g.FillPath(b, path);
        g.CompositingMode = CompositingMode.SourceCopy;

        // cover (opaque). Snapped to whole pixels: at e.g. 1.6 px/unit the box ends at 94.4 px, and a
        // partially covered edge pixel would be copied as translucent.
        float sx = w / UnitW, sy = h / UnitH;
        int cx0 = (int)MathF.Round(5 * sx), cy0 = (int)MathF.Round(5 * sy);
        int cx1 = (int)MathF.Round(59 * sx), cy1 = (int)MathF.Round(59 * sy);
        var coverPx = new Rectangle(cx0, cy0, cx1 - cx0, cy1 - cy0);
        g.ResetTransform();
        var cover = _cover.Get(np.Art ?? _noCover, _noCover, coverPx.Size, Cover);
        g.DrawImageUnscaled(cover, coverPx.X, coverPx.Y + (coverPx.Height - cover.Height) / 2);
        _textL = TextLeft - (coverPx.Width - cover.Width) / sx;
        g.ScaleTransform(sx, sy);
        g.CompositingMode = CompositingMode.SourceOver;

        // play state
        Animated = false;
        _textR = ShowPlayState ? TextRight : TextRightWide; // without it the text takes its place
        if (ShowPlayState)
        {
            if (np.Playing) { DrawPlaying(g, now); Animated = true; }
            else DrawPausedIcon(g);
        }

        // text
        // A line uses the game font only if the font has every character of it; otherwise the whole line
        // is drawn with Yu Gothic UI / Segoe UI (mixing the two fonts in one line looks unnatural).
        // Lines without text (no artist / no album) are left out and the rest centred.
        // With the album turned off, its line is the progress bar.
        var all = new[] { np.Title, np.Artist, ShowAlbum ? np.Album : null };
        var time = ShowAlbum ? null : np.Time;
        var shown = Enumerable.Range(0, Roles.Length).Where(i => !string.IsNullOrWhiteSpace(all[i]) || (i == ProgressRole && time != null)).ToArray();
        var text = shown.Select(i => all[i] ?? "").ToArray();
        var lines = shown.Select((role, row) => Roles[role] with { Top = RowCentres[shown.Length][row] - Roles[role].Height / 2 }).ToArray();
        var gameLines = new List<int>();
        (string Text, float X)[]? gameTimes = null;
        for (int i = 0; i < lines.Length; i++)
        {
            if (shown[i] == ProgressRole && time != null) { lines[i] = lines[i] with { Color = Color.White }; gameTimes = DrawProgress(g, time, lines[i], sx, sy); continue; } // not the album's grey
            var f = lines[i].Bold ? Bold : Regular;
            if (CustomFont == null && f != null && f.CanRender(text[i])) gameLines.Add(i);
            else DrawLineGdi(g, text[i], lines[i], t);
        }
        if (gameLines.Count > 0 || gameTimes != null)
        {
            g.Flush();
            var bd = _bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            try
            {
                foreach (int i in gameLines) DrawLineGame((byte*)bd.Scan0, w, h, ppu, text[i], lines[i], t);
                foreach (var (s, x) in gameTimes ?? Array.Empty<(string, float)>())
                    Regular!.Draw((byte*)bd.Scan0, w, h, ppu, s, x, lines[^1].Top, lines[^1].Height, Regular.DefaultScale, lines[^1].Color,
                        new RectangleF(0, 0, UnitW, UnitH), 0, 0);
            }
            finally { _bmp.UnlockBits(bd); }
        }
        return _bmp;
    }

    private bool TextChanged(NowPlaying np) => _last == null || _last.Title != np.Title || _last.Artist != np.Artist || _last.Album != np.Album;

    /// <summary>Horizontal scroll offset for text wider than the line (ticker: wait, one loop, wait).</summary>
    private float ScrollOffset(float tw, double t, out bool scrolling)
    {
        scrolling = tw > _textR - _textL;
        if (!scrolling) return 0;
        Animated = true;
        float loop = tw + Gap;
        double cycle = ScrollPause + loop / ScrollSpeed;
        double p = t % cycle;
        return p < ScrollPause ? 0 : (float)((p - ScrollPause) * ScrollSpeed);
    }

    private void DrawLineGame(byte* buf, int w, int h, float ppu, string text, Line ln, double t)
    {
        var f = (ln.Bold ? Bold : Regular)!;
        float scale = f.DefaultScale;
        float tw = f.Measure(text, scale);
        float off = ScrollOffset(tw, t, out bool scrolling);
        float top = ln.Top + TextOffset;
        var clip = new RectangleF(_textL, top - 2, _textR - _textL, ln.Height + 4);
        float fl = scrolling && off > 0 ? Fade : 0, fr = scrolling ? Fade : 0;
        f.Draw(buf, w, h, ppu, text, _textL - off, top, ln.Height, scale, ln.Color, clip, fl, fr);
        if (scrolling) f.Draw(buf, w, h, ppu, text, _textL - off + tw + Gap, top, ln.Height, scale, ln.Color, clip, fl, fr);
    }

    // ------------------------------------------------------------ playback position
    private static string Clock(TimeSpan t, bool hours) =>
        hours ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{(int)t.TotalMinutes}:{t.Seconds:00}";

    /// <summary>
    /// "0:02 [bar] 3:42" across the text column. The times belong to the bar: always in the game's font and at its height,
    /// whatever font and text height the user chose for the other lines. Draws the bar, and the times unless they are in the game's font:
    /// those are returned with their left edges, to be drawn with the other lines in that font.
    /// </summary>
    private (string, float)[]? DrawProgress(Graphics g, Timeline time, Line ln, float sx, float sy)
    {
        bool hours = time.Duration.TotalHours >= 1;
        var now = time.Now;
        string left = Clock(now, hours), right = Clock(time.Duration, hours);
        var game = Regular != null && Regular.CanRender("0123456789:") ? Regular : null;
        var font = game == null ? FontFor(right, 13f, false, custom: false) : null; // not loaded yet
        float Width(string s) => game?.Measure(s, game.DefaultScale) ?? g.MeasureString(s, font!, PointF.Empty, Fmt).Width;

        // room for the widest time of this length, so the bar stays put while the digits change
        float digit = 0;
        for (char c = '0'; c <= '9'; c++) digit = Math.Max(digit, Width(c.ToString()));
        float slot = right.Sum(c => char.IsDigit(c) ? digit : Width(c.ToString()));
        float rightX = _textR - Width(right);

        // level with the middle of the digits, which is 1 unit below the line's; whole pixels, except for the end of the filled part, which moves smoothly
        float x0 = MathF.Round((_textL + slot + BarGap) * sx) / sx, x1 = MathF.Round((_textR - slot - BarGap) * sx) / sx;
        float h = MathF.Max(1, MathF.Round(BarH * sy)) / sy, y = MathF.Round((ln.Top + ln.Height / 2 + 1 - h / 2) * sy) / sy;
        using (var track = new SolidBrush(BarTrack)) g.FillRectangle(track, x0, y, x1 - x0, h);
        if (time.Rate != 0) Animated = true;
        float done = (x1 - x0) * (float)(now / time.Duration);
        if (done > 0) using (var fill = new SolidBrush(BarFill)) g.FillRectangle(fill, x0, y, done, h);

        if (game != null) return new[] { (left, _textL), (right, rightX) };
        using var b = new SolidBrush(ln.Color);
        float ty = ln.Top + (ln.Height - font!.GetHeight(g)) / 2;
        g.DrawString(left, font, b, _textL, ty, Fmt);
        g.DrawString(right, font, b, rightX, ty, Fmt);
        return null;
    }

    // ------------------------------------------------------------ GDI+ fallback (font not loaded yet / missing glyphs)
    private static readonly StringFormat Fmt = MakeFmt();
    private static StringFormat MakeFmt()
    {
        var f = (StringFormat)StringFormat.GenericTypographic.Clone();
        f.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
        return f;
    }

    private void DrawLineGdi(Graphics g, string text, Line ln, double t)
    {
        var font = FontFor(text, ln.Bold ? 14.5f : 13f, ln.Bold);
        float tw = g.MeasureString(text, font, PointF.Empty, Fmt).Width;
        float off = ScrollOffset(tw, t, out bool scrolling);
        float top = ln.Top + TextOffset;
        float y = top + (ln.Height - font.GetHeight(g)) / 2;
        g.SetClip(new RectangleF(_textL, top - 2, _textR - _textL, ln.Height + 4));
        using var b = new SolidBrush(ln.Color);
        g.DrawString(text, font, b, _textL - off, y, Fmt);
        if (scrolling) g.DrawString(text, font, b, _textL - off + tw + Gap, y, Fmt);
        g.ResetClip();
    }

    private Font FontFor(string text, float size, bool bold, bool custom = true)
    {
        bool cjk = text.Any(ch => ch >= 0x2E80);
        string family = (custom ? CustomFont : null) ?? (cjk ? "Yu Gothic UI" : "Segoe UI");
        var key = (family, size, bold);
        if (!_fonts.TryGetValue(key, out var f))
            _fonts[key] = f = CreateFont(family, size, bold) ?? CreateFont(cjk ? "Yu Gothic UI" : "Segoe UI", size, bold)!;
        return f;
    }

    /// <summary>The font, or null if the family is not installed. Falls back to the styles the family has.</summary>
    private static Font? CreateFont(string family, float size, bool bold)
    {
        try
        {
            using var ff = new FontFamily(family);
            foreach (var st in bold ? new[] { FontStyle.Bold, FontStyle.Regular, FontStyle.Italic } : new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic })
                if (ff.IsStyleAvailable(st)) return new Font(ff, size, st, GraphicsUnit.Pixel);
        }
        catch (ArgumentException) { /* not installed */ }
        return null;
    }

    // ------------------------------------------------------------ shapes
    /// <summary>Shown when the media has no cover: the embedded Assets/no_cover.png (opaque, square).</summary>
    private static Bitmap LoadNoCover()
    {
        using var s = typeof(WidgetRenderer).Assembly.GetManifestResourceStream("no_cover.png")!;
        using var b = new Bitmap(s);
        return new Bitmap(b); // a copy: GDI+ needs the stream for as long as the original lives
    }

    // the radio widget's indicator box: x 227..273, y 9..55 (46 x 46 units)
    private static readonly RectangleF IndicatorBox = new(227, 9, 46, 46);

    private void DrawPlaying(Graphics g, double now)
    {
        var sp = Sprites;
        if (sp?.Animation == null) { DrawEqualizer(g, now); return; }
        g.DrawImage(sp.Animation, IndicatorBox, sp.FrameAt(now), GraphicsUnit.Pixel);
    }

    /// <summary>
    /// Pause mark (two bars). The radio's own "paused" graphic is five dots, which reads as
    /// "silent" rather than "paused", so this is drawn in the same style as the animation
    /// sprite instead: square bars, colour #CCCCCC, laid out on its 72 px frame grid.
    /// </summary>
    private static void DrawPausedIcon(Graphics g)
    {
        const float u = 46f / 72f;                   // indicator units per sprite pixel
        const float bw = 5 * u, bh = 26 * u, gap = 6 * u;
        float x0 = IndicatorBox.X + IndicatorBox.Width / 2 - (2 * bw + gap) / 2;
        float y0 = IndicatorBox.Y + IndicatorBox.Height / 2 - bh / 2;
        var smooth = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.None;        // crisp bar edges like the sprite
        using var b = new SolidBrush(Color.FromArgb(255, 204, 204, 204));
        g.FillRectangle(b, x0, y0, bw, bh);
        g.FillRectangle(b, x0 + bw + gap, y0, bw, bh);
        g.SmoothingMode = smooth;
    }

    private static void DrawEqualizer(Graphics g, double now)
    {
        // five bars, centred in the 46x46 indicator box at (227,9)
        const float bw = 2.6f, gap = 1.9f, maxH = 20, cx = 250, baseY = 42;
        float x0 = cx - (5 * bw + 4 * gap) / 2;
        using var b = new SolidBrush(Color.White);
        double[] f = { 7.1, 9.3, 6.2, 8.4, 10.6 }, ph = { 0.0, 1.3, 2.1, 0.7, 2.8 };
        for (int i = 0; i < 5; i++)
        {
            double v = 0.5 + 0.3 * Math.Sin(now * f[i] + ph[i]) + 0.2 * Math.Sin(now * f[(i + 2) % 5] * 0.53 + ph[(i + 3) % 5]);
            float hgt = 3 + (float)Math.Clamp(v, 0, 1) * (maxH - 3);
            g.FillRectangle(b, x0 + i * (bw + gap), baseY - hgt, bw, hgt);
        }
    }

    private static GraphicsPath RoundRect(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public void Dispose()
    {
        foreach (var f in _fonts.Values) f.Dispose();
        _g?.Dispose();
        _bmp?.Dispose();
        _cover.Dispose();
        _noCover.Dispose();
    }
}
