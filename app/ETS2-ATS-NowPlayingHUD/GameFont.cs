using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace NowPlayingHud;

/// <summary>
/// The game's own UI font (/font/normal.font, an MSDF atlas font), rendered on the CPU so the
/// widget text looks exactly like the radio widget's. The atlas pages are extracted once from
/// base.scs (GDeflate, via the game's dstorage.dll) and cached as 1024x1024 PNG tiles in
/// %LOCALAPPDATA%\ETS2-ATS-NowPlayingHUD\font.
/// </summary>
public sealed class GameFont
{
    private const int Tile = 1024;

    private sealed record Page(string Tobj, int W, int H, float Scale, float Range);
    private readonly record struct Glyph(float AX, float AY, float W, float H, float PX, float PY, float Adv, int Page);

    private readonly Page[] _pages;
    private readonly Dictionary<int, Glyph> _glyphs = new();
    private readonly string _cacheDir, _name;
    private readonly bool[] _pageOk;
    private readonly Dictionary<(int, int, int), byte[]?> _tiles = new();
    private readonly LinkedList<(int, int, int)> _lru = new();

    public float VertSpan { get; }      // reference px
    public float DefaultScale { get; }  // HUD units per reference px

    private GameFont(string name, string fontText, string cacheDir)
    {
        _name = name;
        _cacheDir = cacheDir;
        var pages = new List<Page>();
        foreach (var raw in fontText.Split('\n'))
        {
            var line = raw.Trim();
            int hash = line.IndexOf('#');
            string data = hash >= 0 ? line[..hash].Trim() : line;
            if (data.Length == 0) continue;
            if (data.StartsWith("vert_span:")) VertSpan = F(data[10..]);
            else if (data.StartsWith("default_scale:")) DefaultScale = F(data[14..]);
            else if (data.StartsWith("image:"))
            {
                var p = data[6..].Split(',');
                pages.Add(new Page(p[0].Trim().Replace(".mat", ".tobj"), (int)F(p[1]), (int)F(p[2]), F(p[3]), F(p[5])));
            }
            else if (data[0] == 'x' && data.Contains(','))
            {
                var p = data.Split(',');
                if (p.Length < 9) continue;
                int cp = int.Parse(p[0].AsSpan(1), NumberStyles.HexNumber);
                _glyphs.TryAdd(cp, new Glyph(F(p[1]), F(p[2]), F(p[3]), F(p[4]), F(p[5]), F(p[6]), F(p[7]), (int)F(p[8])));
            }
        }
        _pages = pages.ToArray();
        _pageOk = new bool[_pages.Length];
        if (VertSpan <= 0) VertSpan = 21.4f;
        if (DefaultScale <= 0) DefaultScale = 0.83f;
    }

    private static float F(string s) => float.Parse(s.Trim(), CultureInfo.InvariantCulture);

    /// <summary>
    /// The texture a page's material uses. Usually /font/x_N.mat -> /font/x_N.tobj, but a page can share
    /// another font's texture (normal_bold_5.mat uses /font/normal_5.tobj for ★ and ✔).
    /// </summary>
    private static string TexturePath(GameArchive arc, string guessedTobj)
    {
        try
        {
            var mat = arc.ReadFile(guessedTobj.TrimStart('/').Replace(".tobj", ".mat"));
            if (mat != null)
            {
                var m = System.Text.RegularExpressions.Regex.Match(Encoding.UTF8.GetString(mat), "source\\s*:\\s*\"([^\"]+)\"");
                if (m.Success) return m.Groups[1].Value;
            }
        }
        catch { /* fall back to the name guess */ }
        return guessedTobj;
    }

    public static string CacheRoot => Path.Combine(AppInfo.CacheDir, "font");

    /// <summary>Loads the font, extracting atlas pages from the game on first use (slow, run in background).</summary>
    public static GameFont Load(string gameDir, string name, Action<string>? log = null)
    {
        var baseScs = Path.Combine(gameDir, "base.scs");
        var fi = new FileInfo(baseScs);
        var stamp = $"{fi.Length:x}_{fi.LastWriteTimeUtc.Ticks:x}";
        var dir = Path.Combine(CacheRoot, stamp);
        Directory.CreateDirectory(dir);
        string fontFile = Path.Combine(dir, name + ".font");
        GameArchive? arc = null;
        try
        {
            if (!File.Exists(fontFile))
            {
                arc ??= new GameArchive(baseScs);
                var d = arc.ReadFile($"font/{name}.font") ?? throw new FileNotFoundException($"/font/{name}.font not in base.scs");
                File.WriteAllBytes(fontFile, d);
            }
            var font = new GameFont(name, File.ReadAllText(fontFile, Encoding.UTF8), dir);
            for (int i = 0; i < font._pages.Length; i++)
            {
                var pg = font._pages[i];
                var done = Path.Combine(dir, $"{name}_{i}.ok");
                if (!File.Exists(done))
                {
                    try
                    {
                        arc ??= new GameArchive(baseScs);
                        var tobj = TexturePath(arc, pg.Tobj);
                        var img = arc.ReadImage(tobj, gameDir);
                        if (img == null) { log?.Invoke($"{name}: page {i} ({tobj}) not found"); continue; }
                        WriteTiles(dir, name, i, img.Value.Pixels, img.Value.W, img.Value.H, img.Value.Pitch, img.Value.DxgiFormat == 61 ? 1 : 4);
                        File.WriteAllText(done, "");
                        log?.Invoke($"{name}: extracted page {i} {img.Value.W}x{img.Value.H}");
                    }
                    catch (Exception ex) { log?.Invoke($"{name}: page {i} failed: {ex.Message}"); continue; }
                }
                font._pageOk[i] = true;
            }
            return font;
        }
        finally { arc?.Dispose(); }
    }

    private static unsafe void WriteTiles(string dir, string name, int page, byte[] px, int w, int h, int pitch, int bpp)
    {
        for (int ty = 0; ty * Tile < h; ty++)
            for (int tx = 0; tx * Tile < w; tx++)
            {
                int tw = Math.Min(Tile, w - tx * Tile), th = Math.Min(Tile, h - ty * Tile);
                using var bmp = new Bitmap(tw, th, PixelFormat.Format32bppRgb);
                var bd = bmp.LockBits(new Rectangle(0, 0, tw, th), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                for (int y = 0; y < th; y++)
                {
                    int src = (ty * Tile + y) * pitch + tx * Tile * bpp;
                    if (bpp == 4) { Marshal.Copy(px, src, bd.Scan0 + y * bd.Stride, tw * 4); continue; }
                    // single-channel SDF (CJK pages): replicate into B, G, R so the MSDF median gives the same value
                    byte* d = (byte*)(bd.Scan0 + y * bd.Stride);
                    for (int x = 0; x < tw; x++) { byte v = px[src + x]; d[x * 4] = v; d[x * 4 + 1] = v; d[x * 4 + 2] = v; d[x * 4 + 3] = 255; }
                }
                bmp.UnlockBits(bd);
                bmp.Save(Path.Combine(dir, $"{name}_{page}_{tx}_{ty}.png"), ImageFormat.Png);
            }
    }

    private byte[]? TileData(int page, int tx, int ty)
    {
        var key = (page, tx, ty);
        if (_tiles.TryGetValue(key, out var t)) return t;
        byte[]? data = null;
        var file = Path.Combine(_cacheDir, $"{_name}_{page}_{tx}_{ty}.png");
        if (File.Exists(file))
        {
            using var bmp = new Bitmap(file);
            data = new byte[Tile * Tile * 4];
            var bd = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            for (int y = 0; y < bmp.Height; y++) Marshal.Copy(bd.Scan0 + y * bd.Stride, data, y * Tile * 4, bmp.Width * 4);
            bmp.UnlockBits(bd);
        }
        _tiles[key] = data;
        _lru.AddFirst(key);
        while (_lru.Count > 24) { _tiles.Remove(_lru.Last!.Value); _lru.RemoveLast(); }
        return data;
    }

    /// <summary>Median of the MSDF channels at integer texel (x, y) of a page.</summary>
    private float Texel(int page, int x, int y)
    {
        var pg = _pages[page];
        x = Math.Clamp(x, 0, pg.W - 1); y = Math.Clamp(y, 0, pg.H - 1);
        var t = TileData(page, x / Tile, y / Tile);
        if (t == null) return 0;
        int i = ((y % Tile) * Tile + (x % Tile)) * 4;
        float b = t[i], g = t[i + 1], r = t[i + 2];
        return Math.Max(Math.Min(r, g), Math.Min(Math.Max(r, g), b)) / 255f;
    }

    private bool TryGlyph(int cp, out Glyph g)
    {
        if (_glyphs.TryGetValue(cp, out g) && g.Page < _pages.Length && _pageOk[g.Page]) return true;
        return false;
    }

    public bool CanRender(string s)
    {
        foreach (var r in s.EnumerateRunes())
            if (!TryGlyph(r.Value, out _) && !char.IsWhiteSpace((char)Math.Min(r.Value, 0xffff))) return false;
        return true;
    }

    private float Advance(int cp)
    {
        if (TryGlyph(cp, out var g)) return g.Adv * _pages[g.Page].Scale;
        return TryGlyph(' ', out var sp) ? sp.Adv * _pages[sp.Page].Scale : 4f;
    }

    /// <summary>Text width in HUD units.</summary>
    public float Measure(string s, float scale)
    {
        float w = 0;
        foreach (var r in s.EnumerateRunes()) w += Advance(r.Value);
        return w * scale;
    }

    /// <summary>
    /// Draws text into a straight-alpha BGRA buffer. x/top/clip in HUD units; pxPerUnit converts to buffer px.
    /// The line box starts at <paramref name="top"/> and is <paramref name="lineH"/> high; text is centred in it.
    /// fade: width (units) of soft edges at the left/right of the clip.
    /// </summary>
    public unsafe void Draw(byte* buf, int bw, int bh, float pxPerUnit, string s, float x, float top, float lineH, float scale,
                            Color color, RectangleF clip, float fadeL, float fadeR)
    {
        float k = scale * pxPerUnit; // buffer px per reference px
        float penTop = (top + (lineH - VertSpan * scale) / 2) * pxPerUnit;
        float pen = x * pxPerUnit;
        int cx0 = Math.Max(0, (int)MathF.Floor(clip.Left * pxPerUnit)), cx1 = Math.Min(bw, (int)MathF.Ceiling(clip.Right * pxPerUnit));
        int cy0 = Math.Max(0, (int)MathF.Floor(clip.Top * pxPerUnit)), cy1 = Math.Min(bh, (int)MathF.Ceiling(clip.Bottom * pxPerUnit));
        float fl = fadeL * pxPerUnit, fr = fadeR * pxPerUnit, clipL = clip.Left * pxPerUnit, clipR = clip.Right * pxPerUnit;
        foreach (var rune in s.EnumerateRunes())
        {
            int cp = rune.Value;
            if (!TryGlyph(cp, out var g)) { pen += Advance(cp) * k; continue; }
            var pg = _pages[g.Page];
            float sc = pg.Scale * k;        // buffer px per atlas px
            const float m = 2f;             // atlas px of distance field around the glyph box, for anti-aliasing
            float qx = pen + (g.PX - m) * sc, qy = penTop + (g.PY - m) * sc;
            float qw = (g.W + 2 * m) * sc, qh = (g.H + 2 * m) * sc;
            float range = pg.Range * sc;
            int x0 = Math.Max(cx0, (int)MathF.Floor(qx)), x1 = Math.Min(cx1, (int)MathF.Ceiling(qx + qw));
            int y0 = Math.Max(cy0, (int)MathF.Floor(qy)), y1 = Math.Min(cy1, (int)MathF.Ceiling(qy + qh));
            for (int py = y0; py < y1; py++)
            {
                float v = g.AY - m + (py + 0.5f - qy) / sc - 0.5f;
                int vy = (int)MathF.Floor(v); float fy = v - vy;
                for (int px = x0; px < x1; px++)
                {
                    float u = g.AX - m + (px + 0.5f - qx) / sc - 0.5f;
                    int ux = (int)MathF.Floor(u); float fx = u - ux;
                    float sd = Lerp(Lerp(Texel(g.Page, ux, vy), Texel(g.Page, ux + 1, vy), fx),
                                    Lerp(Texel(g.Page, ux, vy + 1), Texel(g.Page, ux + 1, vy + 1), fx), fy);
                    float a = Math.Clamp((sd - 0.5f) * range + 0.5f, 0f, 1f);
                    if (a <= 0) continue;
                    float pc = px + 0.5f;
                    if (fl > 0 && pc < clipL + fl) a *= Math.Clamp((pc - clipL) / fl, 0, 1);
                    if (fr > 0 && pc > clipR - fr) a *= Math.Clamp((clipR - pc) / fr, 0, 1);
                    a *= color.A / 255f;
                    Blend(buf + ((long)py * bw + px) * 4, color, a);
                }
            }
            pen += g.Adv * sc;
        }
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary>Source-over onto a straight-alpha BGRA pixel.</summary>
    private static unsafe void Blend(byte* d, Color c, float a)
    {
        float da = d[3] / 255f;
        float oa = a + da * (1 - a);
        if (oa <= 0) return;
        d[0] = (byte)Math.Round((c.B * a + d[0] * da * (1 - a)) / oa);
        d[1] = (byte)Math.Round((c.G * a + d[1] * da * (1 - a)) / oa);
        d[2] = (byte)Math.Round((c.R * a + d[2] * da * (1 - a)) / oa);
        d[3] = (byte)Math.Round(oa * 255);
    }
}
