using System.Reflection;
using Microsoft.Win32;

namespace NowPlayingHud;

/// <summary>Name, version and author of the app, and the move from its earlier name.</summary>
internal static class AppInfo
{
    public const string Name = "ETS2/ATS NowPlayingHUD";
    /// <summary>File-system / registry name (exe, %APPDATA% folder, autostart entry).</summary>
    public const string Id = "ETS2-ATS-NowPlayingHUD";
    public const string Author = "Wea017net";
    /// <summary>Name used before the rename ("ATS Now Playing").</summary>
    private const string LegacyId = "ATSNowPlaying";

    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v == null ? "?" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    public static string SettingsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Id);
    public static string CacheDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Id);

    /// <summary>
    /// Carries over what the earlier "ATSNowPlaying" build left: settings, the extracted game font cache
    /// (moved, it is about 100 MB) and the "start with Windows" entry (re-pointed at this exe).
    /// </summary>
    public static void MigrateLegacy()
    {
        try
        {
            string oldSettings = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyId);
            if (Directory.Exists(oldSettings) && !Directory.Exists(SettingsDir)) Directory.Move(oldSettings, SettingsDir);
        }
        catch { /* keep defaults */ }
        try
        {
            string oldCache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LegacyId);
            if (Directory.Exists(oldCache) && !Directory.Exists(CacheDir)) Directory.Move(oldCache, CacheDir);
        }
        catch { /* the font is extracted again */ }
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(Settings.RunKey, writable: true);
            if (k?.GetValue(LegacyId) is string)
            {
                k.DeleteValue(LegacyId, false);
                k.SetValue(Id, $"\"{Environment.ProcessPath}\"");
            }
        }
        catch { }
    }
}
