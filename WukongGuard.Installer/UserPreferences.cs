using System.Text.Json.Nodes;
using RegretPill.Shared;

namespace WukongGuard.Installer;

internal static class UserPreferences
{
    internal static string? SmokeDirectory { get; set; }
    internal static string GameId { get; set; } = GameCatalog.WukongId;
    private static string SettingsPath => SmokeDirectory == null
        ? new GamePaths(GameId).Settings : Path.Combine(SmokeDirectory, "settings.json");
    private static string AppSettingsPath => Path.Combine(SmokeDirectory ?? GamePaths.DefaultRoot, "app-settings.json");

    internal static bool LoadHiddenAreaHints() => ReadBool("HiddenAreaHints", false);
    internal static bool LoadGamepadMenuHold() => ReadBool("GamepadMenuHold", true);
    internal static bool LoadTrayNotifications() => ReadBool("TrayNotifications", true);
    internal static bool LoadSkipCloseToTrayPrompt()
    { try { return ProfileStore.Read(AppSettingsPath)["SkipCloseToTrayPrompt"]?.GetValue<bool>() ?? false; } catch { return false; } }
    internal static string? LoadGameRoot()
    {
        try
        {
            var path = Read()["GameRoot"]?.GetValue<string>();
            return path != null && Installation.IsGameRoot(path) ? path : null;
        }
        catch { return null; }
    }

    internal static void SaveGameRoot(string value) => Save("GameRoot", value);
    internal static string LoadMoreHotkey()
    {
        try { return Read()["MoreHotkey"]?.GetValue<string>() == "CtrlAltShiftG"
            ? "CtrlAltShiftG" : "CtrlShiftG"; }
        catch { return "CtrlShiftG"; }
    }

    internal static void SaveHiddenAreaHints(bool value) => Save("HiddenAreaHints", value);
    internal static void SaveGamepadMenuHold(bool value) => Save("GamepadMenuHold", value);
    internal static void SaveTrayNotifications(bool value) => Save("TrayNotifications", value);
    internal static void SaveSkipCloseToTrayPrompt(bool value) => ProfileStore.Update(AppSettingsPath, "SkipCloseToTrayPrompt", JsonValue.Create(value));
    internal static void SaveMoreHotkey(string value)
    {
        if (value is not ("CtrlShiftG" or "CtrlAltShiftG"))
            throw new ArgumentOutOfRangeException(nameof(value));
        Save("MoreHotkey", value);
    }

    private static bool ReadBool(string name, bool fallback)
    {
        try { return Read()[name]?.GetValue<bool>() ?? fallback; }
        catch { return fallback; }
    }

    private static JsonObject Read() => File.Exists(SettingsPath)
        ? JsonNode.Parse(File.ReadAllText(SettingsPath)) as JsonObject ?? new JsonObject()
        : new JsonObject();

    private static void Save(string name, object value)
    {
        ProfileStore.Update(SettingsPath, name, value is bool flag ? JsonValue.Create(flag) : JsonValue.Create((string)value));
    }
}
