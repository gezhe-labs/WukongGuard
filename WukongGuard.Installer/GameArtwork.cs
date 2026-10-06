using Microsoft.Win32;
using RegretPill.Shared;

namespace WukongGuard.Installer;

internal static class GameArtwork
{
    // Artwork belongs to Game Science. Use the player's existing Steam artwork;
    // the public executable and source repository do not redistribute it.
    internal static Image? Load(string? gameRoot, GameDefinition? definition = null)
    {
        definition ??= GameCatalog.Wukong;
        var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var user = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            using var machine = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
            Add(user?.GetValue("SteamPath") as string);
            Add(machine?.GetValue("InstallPath") as string);
            if (!string.IsNullOrWhiteSpace(gameRoot))
                Add(Directory.GetParent(gameRoot)?.Parent?.Parent?.FullName);
            foreach (var drive in Environment.GetLogicalDrives())
                foreach (var suffix in new[] { "Steam", @"Program Files (x86)\Steam", @"Program Files\Steam" })
                    Add(Path.Combine(drive, suffix));
            foreach (var root in roots)
            {
                var cache = Path.Combine(root, "appcache", "librarycache");
                var appId = definition.SteamAppId;
                foreach (var name in new[] { appId + @"\library_hero.jpg", appId + "_library_hero.jpg",
                    appId + @"\library_header_schinese.jpg", appId + "_library_header.jpg" })
                {
                    var file = Path.Combine(cache, name);
                    if (!File.Exists(file)) continue;
                    try
                    {
                        using var original = Image.FromFile(file);
                        return new Bitmap(original);
                    }
                    catch (ArgumentException) { }
                    catch (IOException) { }
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;

        void Add(string? path)
        {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path)) roots.Add(path);
        }
    }
}
