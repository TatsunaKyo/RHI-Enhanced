using System.Diagnostics;

namespace RenoDXCommander.Enhanced;

public static class GameSafety
{
    private static readonly string[] ProtectionPrefixes =
    [
        "EasyAntiCheat", "EACLauncher", "BattlEye", "BEService", "BEClient",
        "FACEIT", "GameGuard", "XIGNCODE", "Riot Vanguard", "vgk", "vgc", "EAAntiCheat",
    ];

    private static readonly HashSet<string> LauncherNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "start_protected_game.exe", "ProtectedGame.exe", "InstallAntiCheat.exe",
    };

    public static bool HasProtectionMarkers(string root)
    {
        var entries = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            MaxRecursionDepth = 2,
            AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = false,
        };
        return Directory.EnumerateFileSystemEntries(root, "*", entries).Any(path =>
        {
            var name = Path.GetFileName(path);
            return LauncherNames.Contains(name) || ProtectionPrefixes.Any(prefix =>
                name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        });
    }

    public static bool UsesLocalReShadeAddons(string ini)
    {
        if (!File.Exists(ini)) return true;
        bool addonSection = false;
        foreach (var raw in File.ReadLines(ini))
        {
            string line = raw.Trim().TrimStart('\uFEFF');
            if (line.StartsWith('['))
            {
                addonSection = line.Equals("[ADDON]", StringComparison.OrdinalIgnoreCase);
                continue;
            }
            if (!addonSection) continue;
            var separator = line.IndexOf('=');
            if (separator <= 0) continue;
            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim().Trim('"');
            if (key.Equals("AddonPath", StringComparison.OrdinalIgnoreCase) && value is not ("" or "." or @".\" or "./"))
                return false;
            if (key.Equals("DisabledAddons", StringComparison.OrdinalIgnoreCase) &&
                (value.Contains("AeonSR", StringComparison.OrdinalIgnoreCase) ||
                 value.Contains("Aeon SR", StringComparison.OrdinalIgnoreCase)))
                return false;
        }
        return true;
    }

    public static void RequireClosed(string executable)
    {
        var processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));
        try
        {
            if (processes.Any(process => !process.HasExited))
                throw new InvalidOperationException("Close the game before changing its add-on.");
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }
}
