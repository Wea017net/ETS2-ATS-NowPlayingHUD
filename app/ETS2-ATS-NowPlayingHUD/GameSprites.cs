using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NowPlayingHud;

/// <summary>
/// The radio widget's own play/pause graphics, taken from the game (base.scs):
///   /material/ui/radio/player_animation  flipbook, 8x8 frames, "ui.flipsheet.rfx" aux[0] = { fps, columns, frames }
///   /material/ui/radio/player_paused     pause icon
/// </summary>
public sealed class GameSprites : IDisposable
{
    public Bitmap? Animation { get; private set; }
    public int Columns { get; private set; } = 8;
    public int Frames { get; private set; } = 64;
    public float Fps { get; private set; } = 48;
    public Bitmap? Paused { get; private set; }

    public static GameSprites Load(string gameDir, Action<string>? log = null)
    {
        var s = new GameSprites();
        using var arc = new GameArchive(Path.Combine(gameDir, "base.scs"));
        s.Animation = LoadImage(arc, gameDir, "material/ui/radio/player_animation.tobj", log);
        s.Paused = LoadImage(arc, gameDir, "material/ui/radio/player_paused.tobj", log);
        // flipbook parameters from the material: aux[0] : { 48, 8, 64 }
        var mat = arc.ReadFile("material/ui/radio/player_animation.mat");
        if (mat != null)
        {
            var m = System.Text.RegularExpressions.Regex.Match(System.Text.Encoding.UTF8.GetString(mat),
                @"aux\[0\]\s*:\s*\{\s*([0-9.]+)\s*,\s*([0-9.]+)\s*,\s*([0-9.]+)");
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (m.Success)
            {
                s.Fps = float.Parse(m.Groups[1].Value, ci);
                s.Columns = Math.Max(1, (int)float.Parse(m.Groups[2].Value, ci));
                s.Frames = Math.Max(1, (int)float.Parse(m.Groups[3].Value, ci));
            }
        }
        log?.Invoke($"sprites: animation={(s.Animation == null ? "none" : $"{s.Animation.Width}x{s.Animation.Height}")} fps={s.Fps} cols={s.Columns} frames={s.Frames} paused={(s.Paused == null ? "none" : $"{s.Paused.Width}x{s.Paused.Height}")}");
        return s;
    }

    private static Bitmap? LoadImage(GameArchive arc, string gameDir, string path, Action<string>? log)
    {
        try
        {
            var img = arc.ReadImage(path, gameDir);
            if (img == null) { log?.Invoke("not found: " + path); return null; }
            var (px, w, h, pitch, fmt) = img.Value;
            if (fmt == 61) { log?.Invoke("unexpected R8 sprite: " + path); return null; }
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            bool rgba = fmt is 28 or 29;
            var row = new byte[w * 4];
            for (int y = 0; y < h; y++)
            {
                Buffer.BlockCopy(px, y * pitch, row, 0, w * 4);
                if (rgba) for (int x = 0; x < row.Length; x += 4) (row[x], row[x + 2]) = (row[x + 2], row[x]);
                Marshal.Copy(row, 0, bd.Scan0 + y * bd.Stride, row.Length);
            }
            bmp.UnlockBits(bd);
            return bmp;
        }
        catch (Exception ex) { log?.Invoke($"{path}: {ex.Message}"); return null; }
    }

    /// <summary>Source rectangle of the flipbook frame to show at time t (seconds).</summary>
    public Rectangle FrameAt(double t)
    {
        int rows = (Frames + Columns - 1) / Columns;
        int fw = Animation!.Width / Columns, fh = Animation.Height / rows;
        int i = (int)(t * Fps) % Frames;
        return new Rectangle(i % Columns * fw, i / Columns * fh, fw, fh);
    }

    public void Dispose() { Animation?.Dispose(); Paused?.Dispose(); }
}
