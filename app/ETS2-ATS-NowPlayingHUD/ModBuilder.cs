using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NowPlayingHud;

/// <summary>
/// Builds the game-side mod (now_playing_hud.scs) from the installed game's own HUD layout.
///
/// It takes /ui/adviser_gps.sii (the route advisor stack: minimap, job info, radio ...) and
/// inserts one extra widget the size of the radio widget (280 x 64 HUD units) at the top of the stack.
/// The widget shows a transparent "marker" texture whose first pixels carry the tag the plugin looks
/// for (native/nph_shared.h); the plugin then fills it every frame with what the app draws.
/// Built on the player's PC, so no game file is redistributed and the texture matches their resolution.
/// </summary>
public static class ModBuilder
{
    public const string FileName = "now_playing_hud.scs";
    public const string DisplayName = "NowPlayingHUD";
    private const string Hud = "ui/adviser_gps.sii";
    private const string Ours = "_nameless._.now.playing";
    private const string TexBase = "/material/ui/now_playing/widget";
    private const string IconFile = "mod_icon.jpg";             // picture in the game's Mod Manager (276 x 162 JPG)
    private const string StampFile = "nowplayinghud.stamp";
    private const string ScreenFile = "nowplayinghud.screen";   // the game resolution it was made for, for the tray menu

    private static readonly Lazy<byte[]> Icon = new(() =>
    {
        using var s = typeof(ModBuilder).Assembly.GetManifestResourceStream(IconFile)!;
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    });

    /// <summary>The game's HUD layout file (the newest copy across its archives), or null.</summary>
    public static string? ReadHudLayout(string gameDir)
    {
        // later archives win (dlc over base); base_share is where the HUD lives today
        var archives = Directory.GetFiles(gameDir, "*.scs")
            .Select(Path.GetFileName)
            .Where(f => Regex.IsMatch(f!, @"^(base|base_share|core|def)\.scs$|^dlc_.*\.scs$"))
            .Order(StringComparer.Ordinal);
        byte[]? found = null;
        foreach (var f in archives)
        {
            try
            {
                using var a = new GameArchive(Path.Combine(gameDir, f!));
                if (a.ReadFile(Hud) is byte[] d) found = d;
            }
            catch { /* other archive formats: the HUD is not in them */ }
        }
        return found == null ? null : Encoding.UTF8.GetString(found);
    }

    /// <summary>
    /// The resolution the game will start with: r_mode_width / r_mode_height from Documents\&lt;game&gt;\config.cfg.
    /// Before the game has ever run there is no config.cfg; the game then starts at the desktop resolution,
    /// so the main monitor's display mode is used. Null only if neither is known.
    /// </summary>
    public static (int Width, int Height)? ScreenSize(GameInfo game) => ConfigScreenSize(game) ?? PrimaryDisplaySize();

    /// <summary>The resolution in the game's config.cfg, or null (no config.cfg yet).</summary>
    public static (int Width, int Height)? ConfigScreenSize(GameInfo game)
    {
        try
        {
            var cfg = File.ReadAllText(Path.Combine(Games.DocumentsDir(game), "config.cfg"));
            var w = Regex.Match(cfg, @"uset r_mode_width ""([0-9]+)""");
            var h = Regex.Match(cfg, @"uset r_mode_height ""([0-9]+)""");
            if (w.Success && h.Success) return (int.Parse(w.Groups[1].Value), int.Parse(h.Groups[1].Value));
        }
        catch { /* unknown */ }
        return null;
    }

    /// <summary>The main monitor's current display mode in real pixels (not affected by DPI scaling), or null.</summary>
    public static (int Width, int Height)? PrimaryDisplaySize()
    {
        var dm = new DevMode { dmSize = (short)Marshal.SizeOf<DevMode>() };
        return EnumDisplaySettingsW(null, -1 /* ENUM_CURRENT_SETTINGS */, ref dm) && dm.dmPelsWidth > 0 && dm.dmPelsHeight > 0
            ? (dm.dmPelsWidth, dm.dmPelsHeight) : null;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsW(string? device, int mode, ref DevMode dm);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    /// <summary>"2560x1440", or null if the game's resolution is unknown.</summary>
    public static string? ScreenText(GameInfo game) => ScreenSize(game) is var (w, h) ? $"{w}x{h}" : null;

    /// <summary>Texture pixels per HUD unit so the widget is drawn 1:1 on screen (HUD space is 900 units high).</summary>
    public static double Scale(GameInfo game) =>
        ScreenSize(game) is var (_, h) && h >= 600 ? Math.Clamp(h / 900.0, 1, 7) : 2;

    /// <summary>
    /// What a mod built now would be made from. A mod with a different stamp is out of date
    /// (new app version or mod icon, the game changed its HUD, or the resolution changed).
    /// </summary>
    public static string Stamp(string hudLayout, double scale)
    {
        static string Hash(byte[] data, int length) => Convert.ToHexString(SHA256.HashData(data))[..length];
        return $"app={AppInfo.Version};icon={Hash(Icon.Value, 8)};hud={Hash(Encoding.UTF8.GetBytes(hudLayout), 16)};" +
               $"scale={scale.ToString("0.###", CultureInfo.InvariantCulture)}";
    }

    /// <summary>The stamp inside an installed mod, or null if it is missing / not ours.</summary>
    public static string? ReadStamp(string modFile)
    {
        try
        {
            using var z = ZipFile.OpenRead(modFile);
            var e = z.GetEntry(StampFile);
            if (e == null) return null;
            using var r = new StreamReader(e.Open());
            return r.ReadToEnd().Trim();
        }
        catch { return null; }
    }

    /// <summary>
    /// The game resolution an installed mod was made for ("2560x1440"). Mods made before this was recorded give
    /// only the height from their stamp ("1440p"), older ones null; null also if the mod is missing.
    /// </summary>
    public static string? ReadScreen(string modFile)
    {
        try
        {
            using var z = ZipFile.OpenRead(modFile);
            string? Entry(string name)
            {
                if (z.GetEntry(name) is not { } e) return null;
                using var r = new StreamReader(e.Open());
                return r.ReadToEnd().Trim();
            }
            if (Entry(ScreenFile) is { Length: > 0 } screen) return screen;
            var m = Regex.Match(Entry(StampFile) ?? "", @"scale=([0-9.]+)");
            return m.Success ? $"{Math.Round(double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 900)}p" : null;
        }
        catch { return null; }
    }

    /// <summary>Writes the mod to <paramref name="outFile"/>. <paramref name="screen"/>: the game resolution it is for ("2560x1440"), if known.</summary>
    public static void Build(string hudLayout, double scale, string outFile, string? screen = null)
    {
        string sii = hudLayout;
        if (sii.Contains("now.playing")) throw new InvalidDataException("the game's HUD layout is already patched");

        var blocks = Regex.Matches(sii, @"^([\w:]+) : ([\w.]+) \{\r?\n([\s\S]*?)^\}", RegexOptions.Multiline);
        var layout = blocks.FirstOrDefault(b => b.Groups[1].Value == "ui::linear_layout" &&
                                               Regex.IsMatch(b.Groups[3].Value, @"my_children\[\d+\]: _nameless\._\.radio\b"))
                     ?? throw new InvalidDataException("route advisor stack (linear layout with the radio widget) not found: HUD format changed?");
        var radio = blocks.FirstOrDefault(b => b.Groups[2].Value == "_nameless._.radio")
                    ?? throw new InvalidDataException("radio widget not found in the HUD layout");
        string layoutName = layout.Groups[2].Value, layoutBody = layout.Groups[3].Value;

        int L = (int)Math.Round(Num(radio.Groups[3].Value, "coords_l")), R = (int)Math.Round(Num(radio.Groups[3].Value, "coords_r"));
        int B = (int)Math.Round(Num(radio.Groups[3].Value, "coords_b"));
        int W = R - L, H = 64, T = B + H;
        if (W is <= 100 or >= 600) throw new InvalidDataException("unexpected radio widget width " + W);

        // our widget first in the stack: when nothing plays it is fully transparent, so no gap shows
        var children = Regex.Matches(layoutBody, @"^ my_children\[\d+\]: (\S+)", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToList();
        children.Insert(0, Ours);
        var list = $" my_children: {children.Count}\n" + string.Concat(children.Select((c, i) => $" my_children[{i}]: {c}\n"));
        var newBody = new Regex(@"^ my_children: \d+\r?\n(?: my_children\[\d+\]: \S+\r?\n)*", RegexOptions.Multiline).Replace(layoutBody, list, 1);
        sii = sii.Replace(layout.Value, layout.Value.Replace(layoutBody, newBody));

        string mat = TexBase + ".mat";
        string ourBlocks = $@"
ui::group : {Ours} {{
 fitting: true
 my_children: 1
 my_children[0]: {Ours}.img
 coords_l: {L}
 coords_r: {R}
 coords_t: {T}
 coords_b: {B}
 area_l: {L}
 area_r: {R}
 area_t: {T}
 area_b: {B}
 id: 0
 layer: 2
 tab: -1
 pointer: -1
 my_parent: {layoutName}
}}

ui::text : {Ours}.img {{
 text: ""<img src={mat} xscale=stretch yscale=stretch>""
 coords_l: {L}
 coords_r: {R}
 coords_t: {T}
 coords_b: {B}
 area_l: 1
 area_r: 0
 area_t: 0
 area_b: 1
 id: 0
 layer: 25
 tab: -1
 pointer: -1
 my_parent: {Ours}
}}
".Replace("\r\n", "\n");
        int end = sii.LastIndexOf('}');
        sii = sii[..end] + ourBlocks + "\n" + sii[end..];

        // marker texture: fully transparent except the 16-byte tag (row 0, first 4 pixels;
        // layout in native/nph_shared.h: tag, 0, version, flags, 0 ...)
        int tw = (int)Math.Round(W * scale), th = (int)Math.Round(H * scale);
        var px = new byte[tw * th * 4];
        Encoding.ASCII.GetBytes("NPHUDTX1").CopyTo(px, 0);
        px[9] = 1;

        var files = new (string Name, byte[] Data)[]
        {
            (Hud, Encoding.UTF8.GetBytes(sii)),
            (TexBase + ".dds", Dds(tw, th, px)),
            (TexBase + ".tobj", Tobj(TexBase + ".dds")),
            (mat, Encoding.ASCII.GetBytes("effect : \"ui.rfx\" {\n\ttexture : \"texture\" {\n\t\tsource : \"widget.tobj\"\n\t\tu_address : clamp\n\t\tv_address : clamp\n\t\tmip_filter : none\n\t}\n}\n")),
            ("manifest.sii", Encoding.UTF8.GetBytes(
                "SiiNunit\n{\nmod_package : .package_name\n{\n" +
                $"\tpackage_version: \"{AppInfo.Version}\"\n\tdisplay_name: \"{DisplayName}\"\n\tauthor: \"{AppInfo.Author}\"\n" +
                $"\ticon: \"{IconFile}\"\n" +
                "\tcategory[]: \"ui\"\n\tdescription_file: \"description.txt\"\n}\n}\n")),
            (IconFile, Icon.Value),
            ("description.txt", Encoding.UTF8.GetBytes(
                "Shows the music or video playing on the PC in the route advisor HUD, styled like the radio widget.\n" +
                $"Requires the {AppInfo.Name} app ({AppInfo.Id}.exe) running and its plugin in bin\\win_x64\\plugins.\n" +
                $"Texture {tw}x{th}. Replaces /ui/adviser_gps.sii (conflicts with other HUD layout mods).\n")),
            (StampFile, Encoding.ASCII.GetBytes(Stamp(hudLayout, scale))),
        };
        if (screen != null) files = [.. files, (ScreenFile, Encoding.ASCII.GetBytes(screen))];

        Directory.CreateDirectory(Path.GetDirectoryName(outFile)!);
        string tmp = outFile + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            foreach (var (name, data) in files)
            {
                var e = zip.CreateEntry(name.TrimStart('/'), CompressionLevel.Optimal);
                using var s = e.Open();
                s.Write(data);
            }
        File.Move(tmp, outFile, overwrite: true);
    }

    private static double Num(string body, string key)
    {
        var m = Regex.Match(body, $@"^ {key}: (\S+)", RegexOptions.Multiline);
        if (!m.Success) return double.NaN;
        var v = m.Groups[1].Value;
        if (v.StartsWith('&')) return BitConverter.Int32BitsToSingle(Convert.ToInt32(v[1..], 16)); // float bits, big-endian hex
        return double.Parse(v, CultureInfo.InvariantCulture);
    }

    /// <summary>Uncompressed A8R8G8B8 DDS, 1 mip.</summary>
    private static byte[] Dds(int w, int h, byte[] bgra)
    {
        var d = new byte[128 + bgra.Length];
        void U(int o, uint v) => BitConverter.TryWriteBytes(d.AsSpan(o), v);
        Encoding.ASCII.GetBytes("DDS ").CopyTo(d, 0);
        U(4, 124);
        U(8, 0x1 | 0x2 | 0x4 | 0x8 | 0x1000); // CAPS|HEIGHT|WIDTH|PITCH|PIXELFORMAT
        U(12, (uint)h); U(16, (uint)w); U(20, (uint)w * 4); U(28, 1);
        U(76, 32); U(80, 0x1 | 0x40); U(88, 32);                 // pixel format: ALPHAPIXELS | RGB, 32 bpp
        U(92, 0x00ff0000); U(96, 0x0000ff00); U(100, 0x000000ff); U(104, 0xff000000);
        U(108, 0x1000);                                          // caps: TEXTURE
        bgra.CopyTo(d, 128);
        return d;
    }

    /// <summary>Binary .tobj (0x70b10a01) pointing at the .dds: 2D, linear, no mips, clamp to edge, uncompressed, sRGB.</summary>
    private static byte[] Tobj(string ddsPath)
    {
        var h = new byte[40];
        BitConverter.TryWriteBytes(h.AsSpan(0), 0x70b10a01u);
        BitConverter.TryWriteBytes(h.AsSpan(20), (ushort)1);
        h[24] = 2;              // type: 2D map
        h[26] = 3; h[27] = 3;   // mag / min filter: linear
        h[28] = 2;              // mip filter: no mips
        h[30] = h[31] = h[32] = 2; // address u/v/w: clamp to edge
        h[33] = 1;              // no compression
        h[37] = 1;              // unknown10
        h[38] = 0;              // sRGB
        var p = Encoding.UTF8.GetBytes(ddsPath);
        var o = new byte[40 + 8 + p.Length];
        h.CopyTo(o, 0);
        BitConverter.TryWriteBytes(o.AsSpan(40), (ulong)p.Length);
        p.CopyTo(o, 48);
        return o;
    }
}
