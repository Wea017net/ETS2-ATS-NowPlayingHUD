using System.Diagnostics;
using System.Drawing.Drawing2D;
using Windows.Media.Control;
using MediaStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace NowPlayingHud;

/// <summary>What is playing right now. Art has the cover's own proportions and is owned by the MediaSource (do not dispose).</summary>
public sealed record NowPlaying(string Title, string Artist, string Album, string App, bool Playing, Bitmap? Art, long Version, Timeline? Time = null);

/// <summary>Where the track is: <paramref name="Position"/> at the moment <paramref name="At"/> (Stopwatch ticks), advancing by <paramref name="Rate"/> (0 while paused).</summary>
public sealed record Timeline(TimeSpan Position, TimeSpan Duration, long At, double Rate)
{
    public TimeSpan Now
    {
        get
        {
            var p = Position + Stopwatch.GetElapsedTime(At) * Rate;
            return p < TimeSpan.Zero ? TimeSpan.Zero : p > Duration ? Duration : p;
        }
    }
}

/// <summary>
/// Reads the "now playing" info Windows shows in its media flyout (SMTC), from any app
/// (music players, browsers...). The apps publish title, artist, album and cover there themselves,
/// so no login or API key is needed.
/// </summary>
public sealed class MediaSource : IDisposable
{
    private readonly CancellationTokenSource _cts = new();
    private GlobalSystemMediaTransportControlsSessionManager? _mgr;
    private string _key = "";
    private Bitmap? _art;
    private string _otherArtist = "";   // from another app playing the same track, when this one leaves the artist out
    private byte[]? _artPrint;          // of the cover as the player gave it
    private Task<Bitmap?>? _original;   // looking for the cover with its real proportions (see LocalCover)
    private int _artTries;
    private Timeline? _time;
    private (TimeSpan Position, TimeSpan End, DateTimeOffset Updated) _timeRaw; // as the app last reported it
    private DateTime _keySince;
    private bool _artRefetched;
    private long _version;
    private volatile NowPlaying? _current;

    // Every read of the media properties leaves the cover's bytes in native memory until the garbage collector
    // runs, and it never does by itself: the managed heap hardly grows. So they are read only when they may have
    // changed, and the leftovers are collected now and then.
    private static readonly TimeSpan RereadAfter = TimeSpan.FromSeconds(2); // for apps that do not announce changes
    private const int CollectAfterReads = 20;
    private GlobalSystemMediaTransportControlsSession? _session;            // the one whose changes we listen to
    private volatile bool _propsChanged = true;
    private DateTime _lastRead;
    private int _reads;
    private string _title = "", _artist = "", _album = "";

    public NowPlaying? Current => _current;
    public string? LastError { get; private set; }

    /// <summary>App id (as in <see cref="NowPlaying.App"/>) whose media is shown before any other's; null: automatic.</summary>
    public string? PreferredApp { get; set; }
    /// <summary>Whether the preferred app also comes first while it is paused and another one is playing.</summary>
    public bool PreferPaused { get; set; } = true;

    /// <summary>Ids of the apps in the Windows media display right now.</summary>
    public string[] Apps
    {
        get
        {
            try { return _mgr?.GetSessions().Select(s => s.SourceAppUserModelId).Distinct().ToArray() ?? Array.Empty<string>(); }
            catch { return Array.Empty<string>(); }
        }
    }

    public MediaSource()
    {
        Task.Run(() => LoopAsync(_cts.Token));
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await PollAsync(); LastError = null; }
            catch (Exception ex) { LastError = ex.Message; _mgr = null; Listen(null); }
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

    private GlobalSystemMediaTransportControlsSession? Pick(GlobalSystemMediaTransportControlsSessionManager mgr)
    {
        static bool IsPlaying(GlobalSystemMediaTransportControlsSession s) => s.GetPlaybackInfo().PlaybackStatus == MediaStatus.Playing;
        if (PreferredApp is { } app)
        {
            var own = mgr.GetSessions().Where(s => s.SourceAppUserModelId == app).ToList();
            var first = own.FirstOrDefault(IsPlaying);
            if (first == null && PreferPaused)
                first = own.FirstOrDefault(s => s.GetPlaybackInfo().PlaybackStatus is not (MediaStatus.Closed or MediaStatus.Stopped));
            if (first != null) return first; // otherwise it has nothing to show: as in automatic
        }
        // what Windows treats as the current media, unless only another app is actually playing
        var current = mgr.GetCurrentSession();
        if (current != null && IsPlaying(current)) return current;
        var sessions = mgr.GetSessions();
        return sessions.FirstOrDefault(IsPlaying) ?? current ?? sessions.FirstOrDefault();
    }

    private void OnPropertiesChanged(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => _propsChanged = true;

    /// <summary>Listens to this session's property changes instead of the previous one's.</summary>
    private void Listen(GlobalSystemMediaTransportControlsSession? s)
    {
        try { if (_session != null) _session.MediaPropertiesChanged -= OnPropertiesChanged; } catch { /* the app is gone */ }
        _session = s;
        _propsChanged = true;
        try { if (s != null) s.MediaPropertiesChanged += OnPropertiesChanged; } catch { /* RereadAfter still applies */ }
    }

    private async Task PollAsync()
    {
        _mgr ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        var s = Pick(_mgr);
        if (s == null) { if (_session != null) Listen(null); Publish(null); return; }
        if (_session?.SourceAppUserModelId != s.SourceAppUserModelId) Listen(s);

        var status = s.GetPlaybackInfo().PlaybackStatus;
        if (status is MediaStatus.Closed or MediaStatus.Stopped) { _propsChanged = true; Publish(null); return; }

        // The cover often arrives a moment after the title: retry while missing, and refetch
        // once ~2 s after a track change in case we got the previous track's cover.
        var sinceKey = DateTime.UtcNow - _keySince;
        bool late = !_artRefetched && sinceKey > TimeSpan.FromSeconds(2);
        bool artMissing = _art == null && sinceKey < TimeSpan.FromSeconds(6);
        bool read = false;
        Windows.Storage.Streams.IRandomAccessStreamReference? thumbnail = null;
        if (_current == null || _propsChanged || late || artMissing || DateTime.UtcNow - _lastRead > RereadAfter)
        {
            read = true;
            _propsChanged = false; // before reading: a change during the read is read again
            _lastRead = DateTime.UtcNow;
            var props = await s.TryGetMediaPropertiesAsync();
            (_title, _artist, _album) = (props?.Title ?? "", props?.Artist ?? "", props?.AlbumTitle ?? "");
            if (late || artMissing || _art == null || Key(s) != _key) thumbnail = props?.Thumbnail;
            if (++_reads >= CollectAfterReads) { _reads = 0; GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false); }
        }
        string title = _title, artist = _artist, album = _album;
        if (title.Length == 0 && artist.Length == 0) { Publish(null); return; }

        string key = Key(s);
        bool changed = key != _key;
        if (changed)
        {
            _key = key;
            _artTries = 0;
            _artRefetched = false;
            _keySince = DateTime.UtcNow;
            _otherArtist = "";
        }
        if (artist.Length == 0)
        {
            // the other app may get to the new track a moment later: keep looking for a while
            if (_otherArtist.Length == 0 && (read || DateTime.UtcNow - _keySince < TimeSpan.FromSeconds(6)))
                _otherArtist = await ArtistFromOthersAsync(_mgr, s, title, album);
            artist = _otherArtist;
        }
        bool artUpdated = false;
        if (changed) { _time = null; DropOriginal(); _artPrint = null; SetArt(null); artUpdated = true; }
        if (late && !changed) _artRefetched = true;
        if (thumbnail != null && (changed || late || (_art == null && _artTries < 15)))
        {
            _artTries++;
            var a = await LoadArtAsync(thumbnail);
            var print = a == null ? null : LocalCover.Print(a);
            if (a != null && _art != null && LocalCover.SameCover(print, _artPrint)) a.Dispose(); // the refetch brought the same one
            else if (a != null)
            {
                DropOriginal();
                _artPrint = print;
                SetArt(a); artUpdated = true;
                if (LocalCover.MayBeSqueezed(s.SourceAppUserModelId, a))
                {
                    _original = LocalCover.FindAsync(title, album, print!);
                    await Task.WhenAny(_original, Task.Delay(800)); // usually there by then, so the squeezed one is never seen
                }
            }
        }
        if (_original is { IsCompleted: true } found)
        {
            _original = null;
            if (found.Result is { } original) { SetArt(original); artUpdated = true; }
        }

        var app = s.SourceAppUserModelId;
        var cur = _current;
        bool playing = status == MediaStatus.Playing;
        bool timeUpdated = UpdateTime(s, playing);
        if (cur == null || artUpdated || timeUpdated || cur.Title != title || cur.Artist != artist || cur.Album != album || cur.Playing != playing || cur.App != app)
            _current = new NowPlaying(title, artist, album, app, playing, _art, Interlocked.Increment(ref _version), _time);
    }

    /// <summary>
    /// The artist another app reports for the same track, or "". Spotify leaves the artist out while it only follows
    /// what another Spotify player on this PC is playing; that player reports it.
    /// </summary>
    private async Task<string> ArtistFromOthersAsync(GlobalSystemMediaTransportControlsSessionManager mgr,
        GlobalSystemMediaTransportControlsSession s, string title, string album)
    {
        var length = Length(s);
        foreach (var other in mgr.GetSessions())
        {
            try
            {
                if (other.SourceAppUserModelId == s.SourceAppUserModelId) continue;
                _reads++;
                var p = await other.TryGetMediaPropertiesAsync();
                if (p?.Artist is { Length: > 0 } artist && SameTrack(title, album, length, p.Title ?? "", p.AlbumTitle ?? "", Length(other))) return artist;
            }
            catch { /* that app is just closing */ }
        }
        return "";

        static TimeSpan Length(GlobalSystemMediaTransportControlsSession x) => x.GetTimelineProperties() is var t ? t.EndTime - t.StartTime : default;
    }

    /// <summary>Same title and album; without both albums, the same title and length.</summary>
    internal static bool SameTrack(string title, string album, TimeSpan length, string title2, string album2, TimeSpan length2)
    {
        if (title.Length == 0 || title != title2) return false;
        if (album.Length > 0 && album2.Length > 0) return album == album2;
        return length > TimeSpan.Zero && length2 > TimeSpan.Zero && (length - length2).Duration() < TimeSpan.FromSeconds(2);
    }

    private string Key(GlobalSystemMediaTransportControlsSession s) => s.SourceAppUserModelId + "\n" + _title + "\n" + _artist + "\n" + _album;

    /// <summary>
    /// Keeps <see cref="_time"/> up to date; true if it changed. Apps report the position only now and then (some only on
    /// play, pause and seek), so it is carried on from the last report, and held if the app pauses without reporting one.
    /// </summary>
    private bool UpdateTime(GlobalSystemMediaTransportControlsSession s, bool playing)
    {
        var t = s.GetTimelineProperties();
        var duration = t.EndTime - t.StartTime;
        var old = _time;
        if (duration < TimeSpan.FromSeconds(1) || duration > TimeSpan.FromHours(24)) // not reported, or a live stream
        {
            _time = null;
            return old != null;
        }
        double rate = playing ? s.GetPlaybackInfo().PlaybackRate ?? 1 : 0;
        var raw = (t.Position, t.EndTime, t.LastUpdatedTime);
        bool reported = old == null || raw != _timeRaw;
        _timeRaw = raw;
        if (!reported && old!.Rate == rate) return false;

        var position = old?.Now ?? TimeSpan.Zero;
        if (reported)
        {
            position = t.Position - t.StartTime;
            var age = DateTimeOffset.Now - t.LastUpdatedTime;
            if (age > TimeSpan.Zero && age < TimeSpan.FromHours(24)) position += age * rate;
            // reports differ a little from the running clock: following each one would make the seconds jump back and forth
            if (old != null && old.Rate == rate && old.Duration == duration && (position - old.Now).Duration() < TimeSpan.FromSeconds(0.5)) return false;
        }
        _time = new Timeline(position, duration, Stopwatch.GetTimestamp(), rate);
        return true;
    }

    private void DropOriginal()
    {
        _original?.ContinueWith(t => t.Result?.Dispose());
        _original = null;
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
            return DecodeArt(ms);
        }
        catch { return null; }
    }

    /// <summary>The cover in its own proportions (video thumbnails are 16:9), scaled down: 256 px on the short side is plenty.</summary>
    internal static Bitmap DecodeArt(Stream s)
    {
        using var img = Image.FromStream(s);
        double k = Math.Min(1, Math.Min(256.0 / Math.Min(img.Width, img.Height), 1024.0 / Math.Max(img.Width, img.Height)));
        int w = Math.Max(1, (int)Math.Round(img.Width * k)), h = Math.Max(1, (int)Math.Round(img.Height * k));
        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        using var ia = new System.Drawing.Imaging.ImageAttributes();
        ia.SetWrapMode(WrapMode.TileFlipXY); // no faded edges
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(img, new Rectangle(0, 0, w, h), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
        return bmp;
    }

    public void Dispose() => _cts.Cancel();
}
