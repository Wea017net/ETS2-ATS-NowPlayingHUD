using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NowPlayingHud;

/// <summary>What to do with covers that are not square (video thumbnails, portrait artwork).</summary>
public enum CoverMode
{
    /// <summary>The whole picture; the rest of the square is filled with a blurred copy of it.</summary>
    Fit,
    /// <summary>The centre of the picture: top and bottom or left and right are cut off.</summary>
    Crop,
    /// <summary>The whole picture, distorted into a square.</summary>
    Stretch,
    /// <summary>The whole picture without margins. Beside a portrait one the text moves left; a wide one is centred vertically.</summary>
    Compact,
}

/// <summary>The cover as it goes into the widget's square box (smaller only with <see cref="CoverMode.Compact"/>). Made once per cover, size and mode, not per frame.</summary>
internal sealed unsafe class CoverImage : IDisposable
{
    private Bitmap? _out;
    private (Bitmap Art, Size Size, CoverMode Mode) _made;

    /// <summary>The finished, opaque picture (owned by this object). <paramref name="fallback"/> is used if the art cannot be drawn.</summary>
    public Bitmap Get(Bitmap art, Bitmap fallback, Size size, CoverMode mode)
    {
        if (_out != null && ReferenceEquals(_made.Art, art) && _made.Size == size && _made.Mode == mode) return _out;
        Bitmap made;
        try { made = Make(art, size, mode); }
        catch (ArgumentException) { made = Make(fallback, size, mode); } // disposed meanwhile
        _out?.Dispose();
        _out = made;
        _made = (art, size, mode);
        return made;
    }

    /// <summary>Square, or only a few pixels off (which would give thin blurred strips).</summary>
    public static bool IsSquare(int w, int h) => Math.Abs(w - h) <= 0.02 * Math.Max(w, h);

    private static Bitmap Make(Bitmap art, Size size, CoverMode mode)
    {
        int aw = art.Width, ah = art.Height;
        if (IsSquare(aw, ah)) mode = CoverMode.Crop;
        if (mode == CoverMode.Compact)
        {
            if (ah > aw) size.Width = Math.Clamp((int)Math.Round((double)size.Height * aw / ah), 1, size.Width);
            else size.Height = Even((double)size.Width * ah / aw, size.Height);
            mode = CoverMode.Stretch; // to its own proportions: nothing is distorted
        }
        var bmp = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
        try
        {
            using var g = Graphics.FromImage(bmp);
            g.Clear(Color.FromArgb(0x1E, 0x1E, 0x1E)); // behind covers with transparent parts
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var box = new Rectangle(Point.Empty, size);
            switch (mode)
            {
                case CoverMode.Stretch:
                    Draw(g, art, box, new RectangleF(0, 0, aw, ah));
                    break;
                case CoverMode.Crop:
                    Draw(g, art, box, Centre(aw, ah, size));
                    break;
                default:
                    using (var back = Blurred(art, size)) Draw(g, back, box, new RectangleF(0, 0, back.Width, back.Height));
                    double k = Math.Min((double)size.Width / aw, (double)size.Height / ah);
                    int w = Even(aw * k, size.Width), h = Even(ah * k, size.Height);
                    Draw(g, art, new Rectangle((size.Width - w) / 2, (size.Height - h) / 2, w, h), new RectangleF(0, 0, aw, ah));
                    break;
            }
            return bmp;
        }
        catch { bmp.Dispose(); throw; }
    }

    /// <summary>Whole pixels that leave the same margin on both sides.</summary>
    private static int Even(double length, int box)
    {
        int n = Math.Clamp((int)Math.Round(length), 1, box);
        return (box - n) % 2 == 0 ? n : n + 1;
    }

    /// <summary>The largest centred part of a w x h picture with the box's proportions.</summary>
    private static RectangleF Centre(int w, int h, Size box)
    {
        float k = Math.Min((float)w / box.Width, (float)h / box.Height);
        float sw = box.Width * k, sh = box.Height * k;
        return new RectangleF((w - sw) / 2, (h - sh) / 2, sw, sh);
    }

    private static void Draw(Graphics g, Bitmap src, Rectangle to, RectangleF from)
    {
        using var ia = new ImageAttributes();
        ia.SetWrapMode(WrapMode.TileFlipXY); // stops GDI+ from fading the edges while resampling
        g.DrawImage(src, to, from.X, from.Y, from.Width, from.Height, GraphicsUnit.Pixel, ia);
    }

    /// <summary>The picture filling the box, strongly blurred. Small: it is scaled up when drawn, which a blur does not show.</summary>
    private static Bitmap Blurred(Bitmap art, Size box)
    {
        const int N = 64, Radius = 3, Passes = 3; // about a Gaussian with sigma 3.5 of 64
        var bmp = new Bitmap(N, N, PixelFormat.Format32bppRgb);
        try
        {
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(0x1E, 0x1E, 0x1E));
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                Draw(g, art, new Rectangle(0, 0, N, N), Centre(art.Width, art.Height, box));
            }
            var bd = bmp.LockBits(new Rectangle(0, 0, N, N), ImageLockMode.ReadWrite, PixelFormat.Format32bppRgb);
            try
            {
                byte* p = (byte*)bd.Scan0;
                for (int i = 0; i < Passes; i++)
                    for (int line = 0; line < N; line++)
                        for (int c = 0; c < 3; c++) BoxBlur(p + line * bd.Stride + c, 4, N, Radius);
                for (int i = 0; i < Passes; i++)
                    for (int col = 0; col < N; col++)
                        for (int c = 0; c < 3; c++) BoxBlur(p + col * 4 + c, bd.Stride, N, Radius);
            }
            finally { bmp.UnlockBits(bd); }
            return bmp;
        }
        catch { bmp.Dispose(); throw; }
    }

    /// <summary>Running average over n (at most 64) values that lie <paramref name="step"/> bytes apart; the ends are repeated outwards.</summary>
    private static void BoxBlur(byte* p, int step, int n, int radius)
    {
        byte* src = stackalloc byte[64];
        for (int i = 0; i < n; i++) src[i] = p[i * step];
        int width = 2 * radius + 1, sum = 0;
        for (int i = -radius; i <= radius; i++) sum += src[Math.Clamp(i, 0, n - 1)];
        for (int i = 0; i < n; i++)
        {
            p[i * step] = (byte)((sum + width / 2) / width);
            sum += src[Math.Min(i + radius + 1, n - 1)] - src[Math.Max(i - radius, 0)];
        }
    }

    public void Dispose() => _out?.Dispose();
}
