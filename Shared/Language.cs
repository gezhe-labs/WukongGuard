#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace RegretPill.Shared;

internal static class Language
{
    internal const string Key = "Language";
    internal static string Preference { get; private set; } = "system";
    internal static bool Chinese => Resolve(Preference, CultureInfo.CurrentUICulture) == "zh";
    internal static string T(string zh, string en) => Chinese ? zh : en;

    internal static string Resolve(string? preference, CultureInfo uiCulture) => preference switch
    {
        "zh" => "zh",
        "en" => "en",
        _ => uiCulture.TwoLetterISOLanguageName == "zh" ? "zh" : "en"
    };

    internal static void Select(string? preference) =>
        Preference = preference is "zh" or "en" ? preference : "system";

    internal static bool Reload(string path)
    {
        var previous = Preference;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var settings = JsonDocument.Parse(file);
            var root = settings.RootElement;
            Select(root.ValueKind == JsonValueKind.Object && root.TryGetProperty(Key, out var value)
                && value.ValueKind == JsonValueKind.String ? value.GetString() : null);
        }
        catch (FileNotFoundException) { Select(null); }
        catch (DirectoryNotFoundException) { Select(null); }
        // A transient sharing error must not change a live popup mid-session.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return previous != Preference;
    }

    // The mod and status file use the original protocol in both languages.
    internal static string Runtime(string status)
    {
        if (Chinese) return status;
        var waiting = Regex.Match(status, @"^等待角色数据；正式规则(\d+)条$");
        if (waiting.Success) return $"Waiting for player data · {waiting.Groups[1]} rules";
        var active = Regex.Match(status, @"^实时读取正常；失效提醒(\d+)条；隐藏地区(开启|关闭)$");
        if (active.Success)
            return $"Connected · {active.Groups[1]} missable alerts · Secret areas {(active.Groups[2].Value == "开启" ? "on" : "off")}";
        return status switch
        {
            "等待游戏消息" => "Waiting for the game",
            "插件已停止" => "Mod stopped",
            "部分任务状态不可用；依赖该状态的提醒暂停" => "Some quest data is unavailable. Affected alerts are paused.",
            "运行时读取失败；提醒暂停" => "Cannot read game data. Alerts paused.",
            "尚未收到有效的实时数据。" => "Waiting for live game data.",
            _ => status
        };
    }
}

internal static class AlertText
{
    private static readonly Dictionary<string, string[]> English = ReadEnglish();

    private static Dictionary<string, string[]> ReadEnglish()
    {
        using var source = typeof(AlertText).Assembly.GetManifestResourceStream("alerts.en.json")
            ?? throw new InvalidDataException("Missing alerts.en.json");
        return JsonSerializer.Deserialize<Dictionary<string, string[]>>(source)!;
    }

    // Store the original payload in the queue and history. Translate only at display time.
    internal static string Level(string id, string[] source, int level)
    {
        if (Language.Chinese) return source[level];
        if (id.StartsWith("preview_", StringComparison.Ordinal)) id = id["preview_".Length..];
        else if (id.StartsWith("auto_experience_", StringComparison.Ordinal)) id = id["auto_experience_".Length..];
        if (id == "overlay_demo" && source[0].StartsWith("这是后悔药", StringComparison.Ordinal)) id = "overlay_demo_runtime";
        return English.TryGetValue(id, out var text) && text.Length == 4 ? text[level] : source[level];
    }
}
