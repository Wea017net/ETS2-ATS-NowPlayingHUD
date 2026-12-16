using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NowPlayingHud;

/// <summary>A supported SCS game. ATS and ETS2 share the HUD layout, fonts and radio graphics.</summary>
public sealed record GameInfo(string Name, string Short, string Folder, string SteamAppId, string Exe);

public static class Games
{
    public static readonly GameInfo[] All =
    {
        new("American Truck Simulator", "ATS", "American Truck Simulator", "270880", "amtrucks"),
        new("Euro Truck Simulator 2", "ETS2", "Euro Truck Simulator 2", "227300", "eurotrucks2"),
    };

    /// <summary>The game that is running now, if any.</summary>
    public static GameInfo? Running()
    {
        foreach (var g in All)
        {
            var ps = Process.GetProcessesByName(g.Exe);
            bool running = ps.Length > 0;
            foreach (var p in ps) p.Dispose();
            if (running) return g;
        }
        return null;
    }

    public static string? SteamPath()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            return k?.GetValue("SteamPath") as string;
        }
        catch { return null; }
    }

    /// <summary>Steam library folders (each containing steamapps\common).</summary>
    public static List<string> SteamLibraries()
    {
        var libs = new List<string>();
        try
        {
            var steam = SteamPath();
            if (steam == null) return libs;
            var vdf = File.ReadAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"));
            foreach (Match m in Regex.Matches(vdf, "\"path\"\\s+\"([^\"]+)\""))
                libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        catch { }
        return libs;
    }

    /// <summary>
    /// Game folders chosen by hand (Settings.GameDirs, keyed by <see cref="GameInfo.Short"/>).
    /// Replaced as a whole when changed (read from background threads). Loaded from the settings on first use.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ManualDirs { get; set; } = Settings.Load().GameDirs;

    /// <summary>Install folder of a game (the one chosen by hand if still valid, else through Steam), or null if not found.</summary>
    public static string? InstallDir(GameInfo g) =>
        ManualDirs.TryGetValue(g.Short, out var m) && IsGameDir(g, m) ? m : SteamDir(g);

    /// <summary>Install folder of a game found through Steam, or null.</summary>
    public static string? SteamDir(GameInfo g)
    {
        foreach (var lib in SteamLibraries())
        {
            var p = Path.Combine(lib, "steamapps", "common", g.Folder);
            if (File.Exists(Path.Combine(p, "base.scs"))) return p;
        }
        return null;
    }

    /// <summary>Whether <paramref name="dir"/> is the install folder of <paramref name="g"/> (base.scs and the game's exe).</summary>
    public static bool IsGameDir(GameInfo g, string? dir)
    {
        try
        {
            return !string.IsNullOrEmpty(dir) && File.Exists(Path.Combine(dir, "base.scs")) &&
                   File.Exists(Path.Combine(dir, "bin", "win_x64", g.Exe + ".exe"));
        }
        catch { return false; }
    }

    /// <summary>
    /// The game's install folder from a folder the user picked: that folder, one above it (e.g. they picked bin\win_x64),
    /// or one below it (a Steam library, steamapps\common or a parent folder). Null if none of them is the game.
    /// </summary>
    public static string? FindGameDirFrom(GameInfo g, string picked)
    {
        for (var d = new DirectoryInfo(picked); d != null; d = d.Parent)
            if (IsGameDir(g, d.FullName)) return d.FullName;
        foreach (var sub in new[] { g.Folder, Path.Combine("common", g.Folder), Path.Combine("steamapps", "common", g.Folder) })
        {
            var p = Path.Combine(picked, sub);
            if (IsGameDir(g, p)) return Path.GetFullPath(p);
        }
        return null;
    }

    /// <summary>Documents\&lt;game&gt; (profiles, config.cfg, mod).</summary>
    public static string DocumentsDir(GameInfo g) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), g.Folder);
}
