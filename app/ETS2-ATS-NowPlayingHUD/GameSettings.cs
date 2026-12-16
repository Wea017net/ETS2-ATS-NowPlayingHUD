using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NowPlayingHud;

/// <summary>
/// Reads the route advisor's "background opacity" (ウィジェットオプション → 背景の不透明度) from the
/// active profile: <c>uset g_adviser_alpha "0.8"</c> in the profile's config.cfg.
/// The game writes that file when it saves the profile settings (at the latest when it exits),
/// so a change made in game shows up here once the file is written.
/// </summary>
public sealed class GameSettings
{
    private static readonly Regex AlphaRe = new("^uset g_adviser_alpha \"([0-9.]+)\"", RegexOptions.Multiline);
    private DateTime _nextCheck;
    private string? _file;
    private DateTime _fileTime;

    /// <summary>Panel opacity 0..1 from the game, or null if not found.</summary>
    public float? AdviserAlpha { get; private set; }
    public string? ProfileConfig => _file;

    /// <summary>Cheap to call often: rescans at most every 3 s.</summary>
    public void Refresh()
    {
        if (DateTime.UtcNow < _nextCheck) return;
        _nextCheck = DateTime.UtcNow.AddSeconds(3);
        try
        {
            var cfg = ActiveProfileConfig();
            if (cfg == null) { AdviserAlpha = null; _file = null; return; }
            var t = File.GetLastWriteTimeUtc(cfg);
            if (cfg == _file && t == _fileTime) return;
            _file = cfg; _fileTime = t;
            var m = AlphaRe.Match(File.ReadAllText(cfg));
            AdviserAlpha = m.Success && float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
                ? Math.Clamp(a, 0f, 1f) : null;
        }
        catch { /* file being written: try again next time */ }
    }

    /// <summary>
    /// config.cfg of the most recently used profile (local or Steam Cloud) of the running game,
    /// or of any supported game when none is running.
    /// </summary>
    internal static string? ActiveProfileConfig()
    {
        var running = Games.Running();
        var games = running != null ? new[] { running } : Games.All;
        var dirs = new List<string>();
        var steam = Games.SteamPath();
        foreach (var g in games)
        {
            try
            {
                var docs = Path.Combine(Games.DocumentsDir(g), "profiles");
                if (Directory.Exists(docs)) dirs.AddRange(Directory.GetDirectories(docs));
                var ud = steam == null ? null : Path.Combine(steam, "userdata");
                if (ud != null && Directory.Exists(ud))
                    foreach (var user in Directory.GetDirectories(ud))
                    {
                        var p = Path.Combine(user, g.SteamAppId, "remote", "profiles");
                        if (Directory.Exists(p)) dirs.AddRange(Directory.GetDirectories(p));
                    }
            }
            catch { }
        }
        string? best = null;
        DateTime bestTime = DateTime.MinValue;
        foreach (var d in dirs)
        {
            var cfg = Path.Combine(d, "config.cfg");
            if (!File.Exists(cfg)) continue;
            // profile.sii is rewritten whenever the profile is used; fall back to config.cfg itself
            var prof = Path.Combine(d, "profile.sii");
            var t = File.Exists(prof) ? File.GetLastWriteTimeUtc(prof) : File.GetLastWriteTimeUtc(cfg);
            if (t > bestTime) { bestTime = t; best = cfg; }
        }
        return best;
    }
}
