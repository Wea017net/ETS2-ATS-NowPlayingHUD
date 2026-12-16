using System.Diagnostics;

namespace NowPlayingHud;

public enum InstallState { Checking, NotFound, NotInstalled, Outdated, Installed }

/// <summary>The game is running: the plugin and the mod cannot be replaced now.</summary>
public sealed class GameRunningException(GameInfo game) : Exception(game.Name + " is running")
{
    public GameInfo Game { get; } = game;
}

/// <summary>
/// Installs this app's two game-side parts into ATS / ETS2:
///   the plugin  &lt;game&gt;\bin\win_x64\plugins\ETS2-ATS-NowPlayingHUD.dll  (embedded in this exe)
///   the mod     Documents\&lt;game&gt;\mod\now_playing_hud.scs              (built from the game's HUD, see ModBuilder)
/// </summary>
public static class GameInstaller
{
    public const string PluginName = AppInfo.Id + ".dll";

    private static readonly Lazy<byte[]?> Plugin = new(() =>
    {
        using var s = typeof(GameInstaller).Assembly.GetManifestResourceStream("plugin.dll");
        if (s == null) return null;
        var b = new byte[s.Length];
        s.ReadExactly(b);
        return b;
    });

    public static string PluginPath(string gameDir) => Path.Combine(gameDir, "bin", "win_x64", "plugins", PluginName);
    public static string ModPath(GameInfo g) => Path.Combine(Games.DocumentsDir(g), "mod", ModBuilder.FileName);

    public static bool IsRunning(GameInfo g)
    {
        var ps = Process.GetProcessesByName(g.Exe);
        foreach (var p in ps) p.Dispose();
        return ps.Length > 0;
    }

    // the HUD layout per game folder, re-read only when the game's archives change (game update / DLC)
    private static readonly Dictionary<string, (string Fingerprint, string? Hud)> HudCache = new();

    private static string? HudLayout(string gameDir)
    {
        string fp = string.Join("|", new DirectoryInfo(gameDir).GetFiles("*.scs").OrderBy(f => f.Name, StringComparer.Ordinal)
            .Select(f => $"{f.Name}:{f.Length}:{f.LastWriteTimeUtc.Ticks}"));
        lock (HudCache)
            if (HudCache.TryGetValue(gameDir, out var c) && c.Fingerprint == fp) return c.Hud;
        var hud = ModBuilder.ReadHudLayout(gameDir);
        lock (HudCache) HudCache[gameDir] = (fp, hud);
        return hud;
    }

    /// <summary>Whether this game has the plugin and the mod, and whether they are current. Reads game files: call off the UI thread.</summary>
    public static InstallState Check(GameInfo g)
    {
        var dir = Games.InstallDir(g);
        if (dir == null) return InstallState.NotFound;
        string plugin = PluginPath(dir), mod = ModPath(g);
        if (!File.Exists(plugin) || !File.Exists(mod)) return InstallState.NotInstalled;
        try
        {
            bool pluginCurrent = Plugin.Value == null || File.ReadAllBytes(plugin).AsSpan().SequenceEqual(Plugin.Value);
            var hud = HudLayout(dir);
            bool modCurrent = hud == null || ModBuilder.ReadStamp(mod) == ModBuilder.Stamp(hud, ModBuilder.Scale(g));
            return pluginCurrent && modCurrent ? InstallState.Installed : InstallState.Outdated;
        }
        catch { return InstallState.Installed; }
    }

    /// <summary>Copies the plugin and builds the mod. Throws GameRunningException, UnauthorizedAccessException (needs admin) ...</summary>
    public static void Install(GameInfo g)
    {
        var dir = Games.InstallDir(g) ?? throw new DirectoryNotFoundException(g.Name + " not found");
        if (IsRunning(g)) throw new GameRunningException(g);
        var plugin = Plugin.Value ?? throw new FileNotFoundException("the plugin is not bundled with this build (build.ps1 builds it first)");
        var hud = HudLayout(dir) ?? throw new FileNotFoundException("/ui/adviser_gps.sii not found in the game archives");

        lock (Gate)
        {
            string pluginPath = PluginPath(dir);
            Directory.CreateDirectory(Path.GetDirectoryName(pluginPath)!);
            File.WriteAllBytes(pluginPath, plugin);
            ModBuilder.Build(hud, ModBuilder.Scale(g), ModPath(g), ModBuilder.ScreenText(g));
        }
        Log($"{g.Short}: installed ({ModBuilder.ScreenText(g)})");
    }

    /// <summary>Removes the plugin (and its log) and the mod. Files of other plugins / mods are left alone.</summary>
    public static void Uninstall(GameInfo g)
    {
        if (IsRunning(g)) throw new GameRunningException(g);
        lock (Gate)
        {
            if (Games.InstallDir(g) is string dir)
            {
                string plugin = PluginPath(dir);
                File.Delete(plugin);
                File.Delete(Path.ChangeExtension(plugin, ".log"));
            }
            File.Delete(ModPath(g));
        }
        Log($"{g.Short}: uninstalled");
    }

    // installs, uninstalls and the background upkeep never write the same files at once
    private static readonly object Gate = new();

    /// <summary>What <see cref="Maintain"/> did.</summary>
    public readonly record struct Upkeep(bool ModRebuilt, bool PluginUpdated, bool PluginNeedsAdmin);

    /// <summary>
    /// Keeps an installed game current without asking: while the game is closed, rebuilds the mod when the
    /// game's resolution, its HUD layout (game update) or this app changed, and replaces an older plugin if
    /// the game folder is writable (if not, <see cref="Upkeep.PluginNeedsAdmin"/>: no UAC prompt from the background).
    /// Only files that are there are renewed: a game the user uninstalled (or never installed) is left alone.
    /// Reads game files: call off the UI thread.
    /// </summary>
    public static Upkeep Maintain(GameInfo g)
    {
        var dir = Games.InstallDir(g);
        if (dir == null || IsRunning(g)) return default;
        bool modRebuilt = false, pluginUpdated = false, needsAdmin = false;
        lock (Gate)
        {
            string mod = ModPath(g), plugin = PluginPath(dir);
            if (File.Exists(mod) && HudLayout(dir) is string hud)
            {
                double scale = ModBuilder.Scale(g);
                string? was = ModBuilder.ReadStamp(mod);
                if (was != ModBuilder.Stamp(hud, scale))
                {
                    try
                    {
                        ModBuilder.Build(hud, scale, mod, ModBuilder.ScreenText(g));
                        modRebuilt = true;
                        Log($"{g.Short}: mod rebuilt for {ModBuilder.ScreenText(g)} (was: {was ?? "no stamp"})");
                    }
                    catch (Exception ex) { Log($"{g.Short}: mod rebuild failed: {ex.Message}"); }
                }
            }
            if (File.Exists(plugin) && Plugin.Value is byte[] bytes)
            {
                try
                {
                    if (!File.ReadAllBytes(plugin).AsSpan().SequenceEqual(bytes))
                    {
                        File.WriteAllBytes(plugin, bytes);
                        pluginUpdated = true;
                        Log($"{g.Short}: plugin updated");
                    }
                }
                catch (UnauthorizedAccessException) { needsAdmin = true; }
                catch (IOException ex) { Log($"{g.Short}: plugin update failed: {ex.Message}"); } // in use (game just started)
            }
        }
        return new Upkeep(modRebuilt, pluginUpdated, needsAdmin);
    }

    /// <summary>%LOCALAPPDATA%\ETS2-ATS-NowPlayingHUD\install.log: what was installed / renewed and when.</summary>
    private static void Log(string line)
    {
        try
        {
            Directory.CreateDirectory(AppInfo.CacheDir);
            File.AppendAllText(Path.Combine(AppInfo.CacheDir, "install.log"), $"{DateTime.Now:s} {line}\r\n");
        }
        catch { /* diagnostics only */ }
    }

    /// <summary>Runs "--install / --uninstall &lt;game&gt;" as administrator (game folder not writable). False if refused.</summary>
    public static bool RunElevated(string verb, GameInfo g)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"--{verb} {g.Short.ToLowerInvariant()} --quiet")
            {
                UseShellExecute = true, Verb = "runas",
            });
            p?.WaitForExit();
            return p?.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; } // UAC prompt cancelled
    }
}
