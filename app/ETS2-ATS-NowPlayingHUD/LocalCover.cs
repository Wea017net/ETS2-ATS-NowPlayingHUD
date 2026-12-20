using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace NowPlayingHud;

/// <summary>
/// Spotify squeezes the covers of local music files into a square before it hands them to Windows, so their proportions
/// are lost. This finds the music file on this PC (through the Windows search index, by title and album) and takes the
/// cover from there, if it is the same picture and not square.
/// </summary>
internal static class LocalCover
{
    private const int PrintSize = 16;
    private const double SamePicture = 12, Identical = 1.5; // mean difference per colour value, 0..255

    public static bool MayBeSqueezed(string app, Bitmap art) =>
        app.Contains("Spotify", StringComparison.OrdinalIgnoreCase) && CoverImage.IsSquare(art.Width, art.Height);

    /// <summary>The cover with its real proportions, or null. Never throws.</summary>
    public static Task<Bitmap?> FindAsync(string title, string album, byte[] print) => Task.Run(async () =>
    {
        try
        {
            foreach (var path in FindFiles(title, album))
            {
                try
                {
                    var file = await StorageFile.GetFileFromPathAsync(path);
                    using var thumb = await file.GetThumbnailAsync(ThumbnailMode.SingleItem, 512);
                    if (thumb == null || thumb.Type != ThumbnailType.Image) continue; // only the file type's icon
                    using var st = thumb.AsStreamForRead();
                    using var ms = new MemoryStream();
                    await st.CopyToAsync(ms);
                    ms.Position = 0;
                    var art = MediaSource.DecodeArt(ms);
                    if (!CoverImage.IsSquare(art.Width, art.Height) && Difference(Print(art), print) < SamePicture) return art;
                    art.Dispose();
                }
                catch { /* moved, unreadable: try the next one */ }
            }
        }
        catch { /* no search index: keep what the player gave */ }
        return (Bitmap?)null;
    });

    private static List<string> FindFiles(string title, string album)
    {
        var found = new List<string>();
        if (title.Length == 0 || Type.GetTypeFromProgID("ADODB.Connection") is not { } type) return found;
        static string Quote(string s) => "'" + s.Replace("'", "''") + "'";
        dynamic db = Activator.CreateInstance(type)!;
        try
        {
            db.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            dynamic rows = db.Execute("SELECT TOP 5 System.ItemUrl FROM SystemIndex WHERE SCOPE='file:' AND System.Title=" + Quote(title)
                + (album.Length > 0 ? " AND System.Music.AlbumTitle=" + Quote(album) : ""));
            try
            {
                for (; !rows.EOF; rows.MoveNext())
                    if (rows.Fields[0].Value is string url && url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                        found.Add(url[5..].Replace('/', '\\'));
                rows.Close();
            }
            finally { Marshal.FinalReleaseComObject(rows); }
            db.Close();
        }
        finally { Marshal.FinalReleaseComObject(db); }
        return found;
    }

    /// <summary>The picture squeezed into a tiny square: equal for the same picture whatever its size and proportions.</summary>
    public static unsafe byte[] Print(Bitmap art)
    {
        using var small = new Bitmap(PrintSize, PrintSize, PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(small))
        using (var ia = new ImageAttributes())
        {
            ia.SetWrapMode(WrapMode.TileFlipXY);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(art, new Rectangle(0, 0, PrintSize, PrintSize), 0, 0, art.Width, art.Height, GraphicsUnit.Pixel, ia);
        }
        var print = new byte[PrintSize * PrintSize * 3];
        var bd = small.LockBits(new Rectangle(0, 0, PrintSize, PrintSize), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        for (int y = 0, i = 0; y < PrintSize; y++)
            for (int x = 0; x < PrintSize; x++)
                for (int c = 0; c < 3; c++) print[i++] = ((byte*)bd.Scan0)[y * bd.Stride + x * 4 + c];
        small.UnlockBits(bd);
        return print;
    }

    public static bool SameCover(byte[]? a, byte[]? b) => a != null && b != null && Difference(a, b) < Identical;

    internal static double Difference(byte[] a, byte[] b)
    {
        long sum = 0;
        for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
        return (double)sum / a.Length;
    }
}
