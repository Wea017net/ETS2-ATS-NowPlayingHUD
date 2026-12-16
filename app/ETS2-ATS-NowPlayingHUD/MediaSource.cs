using System.Drawing.Drawing2D;
using Windows.Media.Control;
using MediaStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace NowPlayingHud;

/// <summary>What is playing right now. Art is owned by the MediaSource (do not dispose).</summary>
public sealed record NowPlaying(string Title, string Artist, string Album, string App, bool Playing, Bitmap? Art, long Version);

/// <summary>
/// Reads the "now playing" info Windows shows in its media flyout (SMTC), from any app
/// (Spotify, Media Player, browsers...). Spotify publishes title, artist, album and the
/// album cover there, so no Spotify login or API key is needed.
/// </summary>
public sealed class MediaSource : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private GlobalSystemMediaTransportControlsSessionManager? _mgr;
    private string _key = "";
    private Bitmap? _art;
    private int _artTries;
    private DateTime _keySince;
    private bool _artRefetched;
    private long _version;
    private volatile NowPlaying? _current;

    public NowPlaying? Current => _current;
    public string? LastError { get; private set; }

    public MediaSource()
    {
        Task.Run(() => LoopAsync(_cts.Token));
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await PollAsync(); LastError = null; }
            catch (Exception ex) { LastError = ex.Message; _mgr = null; }
            try { await Task.Delay(400, ct); } catch (OperationCanceledException) { }
        }
    }

    /// <summary>Every media session Windows knows about (self test / diagnostics).</summary>
    public static async Task<List<string>> DescribeSessions()
    {
        var lines = new List<string>();
        var mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        lines.Add("current: " + (mgr.GetCurrentSession()?.SourceAppUserModelId ?? "(none)"));
        foreach (var s in mgr.GetSessions())
        {
            var st = s.GetPlaybackInfo().PlaybackStatus;
            var p = await s.TryGetMediaPropertiesAsync();
            lines.Add($"{s.SourceAppUserModelId} | {st} | title={p?.Title} | artist={p?.Artist} | album={p?.AlbumTitle} | thumb={(p?.Thumbnail != null)}");
        }
        return lines;
    }

    public static bool IsSpotify(string aumid) => aumid.Contains("spotify", StringComparison.OrdinalIgnoreCase);

    private GlobalSystemMediaTransportControlsSession? Pick(GlobalSystemMediaTransportControlsSessionManager mgr)
    {
        var sessions = mgr.GetSessions();
        // any app: a playing Spotify first, then any playing app, then what Windows shows as current
        GlobalSystemMediaTransportControlsSession? playing = null;
        foreach (var s in sessions)
        {
            if (s.GetPlaybackInfo().PlaybackStatus != MediaStatus.Playing) continue;
            if (IsSpotify(s.SourceAppUserModelId)) return s;
            playing ??= s;
        }
        return playing ?? mgr.GetCurrentSession() ?? sessions.FirstOrDefault();
    }

    private async Task PollAsync()
    {
        _mgr ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var s = Pick(_mgr);
        if (s == null) { Publish(null); return; }

        var status = s.GetPlaybackInfo().PlaybackStatus;
        if (status is MediaStatus.Closed or MediaStatus.Stopped) { Publish(null); return; }
        var props = await s.TryGetMediaPropertiesAsync();
        string title = props?.Title ?? "", artist = props?.Artist ?? "", album = props?.AlbumTitle ?? "";
        if (title.Length == 0 && artist.Length == 0) { Publish(null); return; }

        string key = s.SourceAppUserModelId + "\n" + title + "\n" + artist + "\n" + album;
        bool changed = key != _key;
        if (changed)
        {
            _key = key;
            _artTries = 0;
            _artRefetched = false;
            _keySince = DateTime.UtcNow;
        }
        // The cover often arrives a moment after the title: retry while missing, and refetch
        // once ~2 s after a track change in case we got the previous track's cover.
        bool late = !_artRefetched && DateTime.UtcNow - _keySince > TimeSpan.FromSeconds(2);
        bool artUpdated = false;
        if (changed) { SetArt(null); artUpdated = true; }
        if (props?.Thumbnail != null && (changed || late || (_art == null && _artTries < 15)))
        {
            if (late) _artRefetched = true;
            _artTries++;
            var a = await LoadArtAsync(props.Thumbnail);
            if (a != null) { SetArt(a); artUpdated = true; }
        }

        var app = IsSpotify(s.SourceAppUserModelId) ? "Spotify" : s.SourceAppUserModelId;
        var cur = _current;
        bool playing = status == MediaStatus.Playing;
        if (cur == null || artUpdated || cur.Title != title || cur.Artist != artist || cur.Album != album || cur.Playing != playing || cur.App != app)
            _current = new NowPlaying(title, artist, album, app, playing, _art, Interlocked.Increment(ref _version));
    }

    private void SetArt(Bitmap? a)
    {
        var old = _art;
        _art = a;
        // keep the old bitmap alive briefly: the renderer may still be drawing it
        if (old != null && !ReferenceEquals(old, a)) _ = Task.Delay(3000).ContinueWith(_ => old.Dispose());
    }

    private void Publish(NowPlaying? np)
    {
        if (np == null && _current == null) return;
        _current = np;
        if (np == null) _key = "";
    }

    private static async Task<Bitmap?> LoadArtAsync(Windows.Storage.Streams.IRandomAccessStreamReference? r)
    {
        if (r == null) return null;
        try
        {
            using var ras = await r.OpenReadAsync();
            using var st = ras.AsStreamForRead();
            using var ms = new MemoryStream();
            await st.CopyToAsync(ms);
            if (ms.Length == 0) return null;
            ms.Position = 0;
            using var img = Image.FromStream(ms);
            // square, centre-cropped (video thumbnails are 16:9), 256 px is plenty
            int side = Math.Min(img.Width, img.Height);
            var src = new Rectangle((img.Width - side) / 2, (img.Height - side) / 2, side, side);
            var bmp = new Bitmap(256, 256, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(img, new Rectangle(0, 0, 256, 256), src, GraphicsUnit.Pixel);
            return bmp;
        }
        catch { return null; }
    }

    public void Dispose() => _cts.Cancel();
}
