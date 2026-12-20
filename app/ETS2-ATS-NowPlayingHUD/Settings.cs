using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace NowPlayingHud;

public sealed class Settings
{
    public bool ShowWidget { get; set; } = true;     // tray "Show widget" / hotkey
    public string? Hotkey { get; set; }              // e.g. "Ctrl+Shift+N"; null: none
    public string? CustomFont { get; set; }          // font family for the widget text; null: the game's own font
    /// <summary>Vertical text offset in HUD units (+ = down), per font ("" = the game font).</summary>
    public Dictionary<string, double> TextOffsets { get; set; } = new();
    public string? Language { get; set; }            // tray menu language (game locale code, e.g. "ja_jp"); null: automatic
    public bool ShowAlbum { get; set; }              // third line: the album name instead of the playback position
    /// <summary>How covers that are not square are shown: "fit", "compact", "crop" or "stretch" (text, so a typo in the file does not lose the other settings).</summary>
    public string CoverMode { get; set; } = "fit";
    [JsonIgnore]
    public CoverMode Cover
    {
        get => Enum.TryParse<CoverMode>(CoverMode, true, out var m) && Enum.IsDefined(m) ? m : NowPlayingHud.CoverMode.Fit;
        set => CoverMode = value.ToString().ToLowerInvariant();
    }
    public bool ShowWhenPaused { get; set; } = true;
    public bool ShowPlayState { get; set; } = true;  // the animation while playing / the pause mark
    public string? PreferredApp { get; set; }        // app id in the Windows media display, e.g. "Chrome"; null: automatic (the playing one)
    public bool SendUsageData { get; set; } = true;  // anonymous, see UsageData.cs
    public int Fps { get; set; } = 48;            // the radio animation runs at 48 fps
    public int BackgroundAlpha { get; set; } = -1;    // -1: follow the game (g_adviser_alpha), 0..255: fixed
    public string? GamePath { get; set; }            // auto-detected from Steam when empty
    /// <summary>Game folders chosen by hand in the tray menu ("ATS" / "ETS2" -> folder); others are found through Steam.</summary>
    public Dictionary<string, string> GameDirs { get; set; } = new();

    private static string Dir => AppInfo.SettingsDir;
    private static string FilePath => Path.Combine(Dir, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { /* fall back to defaults */ }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }

    public double GetTextOffset(string? font) => TextOffsets.TryGetValue(font ?? "", out var v) ? v : 0;

    /// <summary>Copy-on-write: the render thread reads the dictionary while the menu changes it.</summary>
    public void SetTextOffset(string? font, double value)
    {
        var d = new Dictionary<string, double>(TextOffsets);
        if (Math.Abs(value) < 0.001) d.Remove(font ?? "");
        else d[font ?? ""] = Math.Round(value, 2);
        TextOffsets = d;
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = AppInfo.Id;

    /// <summary>
    /// If "Start with Windows" is on but points at another copy or an old location of the exe (folder renamed / moved),
    /// point it at this exe.
    /// </summary>
    public static void RefreshAutoStartPath()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            string current = $"\"{Environment.ProcessPath}\"";
            if (k?.GetValue(RunName) is string v && !string.Equals(v, current, StringComparison.OrdinalIgnoreCase))
                k.SetValue(RunName, current);
        }
        catch { /* leave it */ }
    }

    public static bool AutoStart
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(RunName) is string;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue(RunName, $"\"{Environment.ProcessPath}\"");
            else k.DeleteValue(RunName, false);
        }
    }
}
