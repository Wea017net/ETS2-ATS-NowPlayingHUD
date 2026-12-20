using System.Runtime.InteropServices;

namespace NowPlayingHud;

/// <summary>Readable names for the app ids of the Windows media display ("Chrome" -> "Google Chrome"), as in the Start menu.</summary>
internal static class AppNames
{
    private static readonly Dictionary<string, string> Known = new();

    /// <summary>Call from the UI thread (the shell objects need an STA thread).</summary>
    public static string Get(string id)
    {
        if (Known.TryGetValue(id, out var name)) return name;
        return Known[id] = FromShell(id) ?? (id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFileNameWithoutExtension(id) : id);
    }

    private static string? FromShell(string id)
    {
        dynamic? shell = null;
        try
        {
            if (Type.GetTypeFromProgID("Shell.Application") is not { } type) return null;
            shell = Activator.CreateInstance(type)!;
            return shell.NameSpace("shell:AppsFolder")?.ParseName(id)?.Name as string is { Length: > 0 } name ? name : null;
        }
        catch { return null; }
        finally { if (shell != null) Marshal.FinalReleaseComObject(shell); }
    }
}
