using System.Text.Json.Nodes;

namespace RegretPill.Shared;

public static class ProfileStore
{
    public static void MigrateWukong(string? root = null, string? legacyRoot = null)
    {
        var paths = new GamePaths(GameCatalog.WukongId, root);
        legacyRoot ??= GamePaths.LegacyRoot;
        using var mutex = new Mutex(false, @"Local\RegretPillProfileMigration");
        bool held;
        try { held = mutex.WaitOne(TimeSpan.FromSeconds(10)); }
        catch (AbandonedMutexException) { held = true; }
        if (!held) throw new IOException("Profile migration is already running.");
        try
        {
            string marker = Path.Combine(paths.Profile, ".legacy-migrated-v1");
            if (File.Exists(marker)) return;
            var legacySettings = Path.Combine(legacyRoot, "settings.json");
            // Parse before writing anything. A corrupt legacy file remains available for recovery.
            var legacy = Read(legacySettings);
            var game = Read(paths.Settings);
            foreach (var pair in legacy)
                if (pair.Key != "SkipCloseToTrayPrompt" && !game.ContainsKey(pair.Key))
                    game[pair.Key] = pair.Value?.DeepClone();
            Write(paths.Settings, game);
            var appPath = Path.Combine(paths.Root, "app-settings.json");
            var app = Read(appPath);
            if (!app.ContainsKey("SkipCloseToTrayPrompt") && legacy.ContainsKey("SkipCloseToTrayPrompt"))
                app["SkipCloseToTrayPrompt"] = legacy["SkipCloseToTrayPrompt"]?.DeepClone();
            Write(appPath, app);
            CopyIfMissing(Path.Combine(legacyRoot, "history.jsonl"), paths.History);
            foreach (string name in new[] { "guard.log", "probe.log", "overlay.log", "overlay.log.previous", "installer.log" })
                CopyIfMissing(Path.Combine(legacyRoot, name), Path.Combine(paths.Diagnostics, name));
            File.WriteAllText(marker, "1");
        }
        finally { mutex.ReleaseMutex(); }
    }

    public static JsonObject Read(string path) => File.Exists(path)
        ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new FormatException("Settings must be an object.")
        : new JsonObject();

    public static void Update(string path, string key, JsonNode? value)
    {
        // Serialize read/modify/write in both the launcher and overlay.
        using var mutex = new Mutex(false, @"Local\RegretPillSettingsMutation");
        bool held;
        try { held = mutex.WaitOne(TimeSpan.FromSeconds(5)); }
        catch (AbandonedMutexException) { held = true; }
        if (!held) throw new IOException("Settings are being updated.");
        try { var settings = Read(path); settings[key] = value; Write(path, settings); }
        finally { mutex.ReleaseMutex(); }
    }

    private static void Write(string path, JsonObject settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temporary, settings.ToJsonString());
        File.Move(temporary, path, true);
    }

    private static void CopyIfMissing(string source, string destination)
    {
        if (!File.Exists(source) || File.Exists(destination)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(source, destination);
    }
}
