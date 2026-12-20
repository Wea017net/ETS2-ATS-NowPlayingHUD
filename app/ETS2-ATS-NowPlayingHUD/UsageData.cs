using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NowPlayingHud;

/// <summary>
/// Anonymous usage data (tray "Send anonymous usage data"): one event per game and day, when the widget is shown in it,
/// to TelemetryDeck (https://telemetrydeck.com/docs/ingest/v3/). What is sent is listed in <see cref="Event"/> and the README.
/// Runs in the background and never throws: the app works the same if nothing can be sent.
/// </summary>
internal sealed class UsageData
{
    private const string Url = "https://nom.telemetrydeck.com/v3/com.wea017net/";
    private const string TelemetryAppId = "7A5B093C-44C4-49FA-8FD0-20E45177A588";
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(10), RetryAfter = TimeSpan.FromMinutes(30);

    /// <summary>Kept in telemetry.json: a random id made on this PC, and per game the day (local time) of the last event.</summary>
    private sealed class State
    {
        public string? InstallationId { get; set; }
        public Dictionary<string, string> LastSent { get; set; } = new();
    }

    private readonly string _file;
    private readonly HttpMessageHandler? _handler; // tests only
    private readonly bool _testMode;
    private readonly object _lock = new();
    private volatile bool _enabled;
    private DateTime _nextCheck;
    private int _busy;

    public UsageData(bool enabled, string? file = null, HttpMessageHandler? handler = null, bool testMode = false)
    {
        _enabled = enabled;
        _file = file ?? Path.Combine(AppInfo.SettingsDir, "telemetry.json");
        _handler = handler;
        _testMode = testMode;
    }

    /// <summary>Turning it off also forgets the id. The days stay, so switching back and forth does not send twice.</summary>
    public void SetEnabled(bool on)
    {
        _enabled = on;
        if (on) return;
        Task.Run(() =>
        {
            try { lock (_lock) { if (File.Exists(_file)) { var s = Load(); s.InstallationId = null; Save(s); } } }
            catch { /* nothing is sent anyway */ }
        });
    }

    /// <summary>The widget is on screen in a game now. Cheap to call often.</summary>
    public void Shown()
    {
        if (!_enabled || DateTime.UtcNow < _nextCheck || Interlocked.Exchange(ref _busy, 1) == 1) return;
        _nextCheck = DateTime.UtcNow + CheckEvery;
        Task.Run(async () =>
        {
            try
            {
                var running = Games.All.Where(GameInstaller.IsRunning).ToList();
                if (running.Count == 1 && !await SendOncePerDayAsync(running[0].Short)) _nextCheck = DateTime.UtcNow + RetryAfter; // both at once: cannot tell which
            }
            catch { _nextCheck = DateTime.UtcNow + RetryAfter; }
            finally { Volatile.Write(ref _busy, 0); }
        });
    }

    /// <summary>False if it should be tried again later.</summary>
    internal async Task<bool> SendOncePerDayAsync(string game)
    {
        string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), id;
        string? before;
        lock (_lock)
        {
            if (!_enabled) return true;
            var s = Load();
            before = s.LastSent.GetValueOrDefault(game);
            if (before == today) return true;
            id = s.InstallationId ??= Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            s.LastSent[game] = today;
            Save(s); // before sending: if the day cannot be kept, nothing is sent rather than again and again
        }
        if (await PostAsync(JsonSerializer.Serialize(new[] { Event(game, id) }))) return true;
        lock (_lock)
        {
            var s = Load();
            if (before == null) s.LastSent.Remove(game); else s.LastSent[game] = before;
            Save(s);
        }
        return false;
    }

    /// <summary>Everything that is sent.</summary>
    private Dictionary<string, object> Event(string game, string id)
    {
        var os = Environment.OSVersion.Version;
        var e = new Dictionary<string, object>
        {
            ["appID"] = TelemetryAppId,
            ["clientUser"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id))).ToLowerInvariant(),
            ["receivedAt"] = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'+00:00'", CultureInfo.InvariantCulture),
            ["type"] = "Game.widgetShown",
            ["isTestMode"] = _testMode ? "true" : "false",
            ["Game.name"] = game,
            ["TelemetryDeck.AppInfo.version"] = AppInfo.Version,
            ["TelemetryDeck.Device.operatingSystem"] = "Windows",
            ["TelemetryDeck.Device.systemVersion"] = $"{os.Major}.{os.Minor}.{os.Build}",
            ["TelemetryDeck.Device.architecture"] = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
            ["TelemetryDeck.RunContext.language"] = LanguageTag(Strings.Current),
        };
        if (Screen.PrimaryScreen is { } screen)
            e["TelemetryDeck.Device.Screens.Primary.resolution"] = $"{screen.Bounds.Width},{screen.Bounds.Height}";
        try { e["TelemetryDeck.UserPreference.region"] = RegionInfo.CurrentRegion.TwoLetterISORegionName; } catch (ArgumentException) { /* not set */ }
        return e;
    }

    /// <summary>"ja", or with the region where the app has several variants of the language: "pt-br".</summary>
    internal static string LanguageTag(string code)
    {
        string language = code.Split('_')[0];
        return Strings.Languages.Count(l => l.Code.StartsWith(language + "_", StringComparison.Ordinal)) > 1 ? code.Replace('_', '-') : language;
    }

    /// <summary>False only if the event certainly did not arrive. When in doubt it counts as sent, so there is never a second one that day.</summary>
    private async Task<bool> PostAsync(string json)
    {
        try
        {
            using var http = _handler == null ? new HttpClient() : new HttpClient(_handler, disposeHandler: false);
            http.Timeout = TimeSpan.FromSeconds(10);
            using var content = new StringContent(json, Encoding.UTF8);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
            using var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = content };
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            return response.StatusCode != HttpStatusCode.ServiceUnavailable;
        }
        catch (HttpRequestException ex)
        {
            return ex.HttpRequestError is not (HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError
                or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError);
        }
        catch (OperationCanceledException) { return true; } // timeout: it may have arrived
    }

    private State Load()
    {
        try { if (File.Exists(_file)) return JsonSerializer.Deserialize<State>(File.ReadAllText(_file)) ?? new(); }
        catch (JsonException) { /* damaged: start again */ }
        return new();
    }

    private void Save(State s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
        File.WriteAllText(_file + ".tmp", JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(_file + ".tmp", _file, overwrite: true);
    }
}
