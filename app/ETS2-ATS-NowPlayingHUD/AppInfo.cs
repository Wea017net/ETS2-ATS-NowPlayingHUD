using System.Reflection;

namespace NowPlayingHud;

/// <summary>Name, version, author and icon of the app, and where it keeps its files.</summary>
internal static class AppInfo
{
    public const string Name = "ETS2/ATS NowPlayingHUD";
    /// <summary>File-system / registry name (exe, %APPDATA% folder, autostart entry).</summary>
    public const string Id = "ETS2-ATS-NowPlayingHUD";
    public const string Author = "Wea017net";
    public const string GitHubUrl = "https://github.com/Wea017net/ETS2-ATS-NowPlayingHUD";

    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v == null ? "?" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    /// <summary>The app icon (Assets/app.ico) in the stored size closest to <paramref name="size"/> pixels.</summary>
    public static Icon LoadIcon(int size)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")!;
        return new Icon(s, size, size);
    }

    public static string SettingsDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Id);
    public static string CacheDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Id);
}
