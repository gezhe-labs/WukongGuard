using System.Text.Json;

namespace RegretPill.Shared;

public static class HistoryStore
{
    public static string? SmokeDirectory { get; set; }
    public static string? ProfileRoot { get; set; }
    public static string GameId { get; set; } = GameCatalog.WukongId;
    public sealed class Entry
    {
        public string GameId { get; set; } = GameCatalog.WukongId;
        public string Category { get; set; } = "";
        public string Id { get; set; } = "";
        public DateTime SeenAt { get; set; }
        public string[] Levels { get; set; } = Array.Empty<string>();

        public override string ToString() => $"{SeenAt:MM-dd HH:mm}  {Levels.FirstOrDefault() ?? Id}";
    }

    private static string PathToHistory => SmokeDirectory == null
        ? new GamePaths(GameId, ProfileRoot).History : Path.Combine(SmokeDirectory, "history.jsonl");

    public static void Add(string id, string[] levels, string category = "")
    {
        var entry = new Entry { GameId = GameId, Category = category, Id = id, SeenAt = DateTime.Now, Levels = (string[])levels.Clone() };
        Directory.CreateDirectory(Path.GetDirectoryName(PathToHistory)!);
        File.AppendAllText(PathToHistory, JsonSerializer.Serialize(entry) + Environment.NewLine);
        var file = new FileInfo(PathToHistory);
        if (file.Length > 512 * 1024)
            File.WriteAllLines(PathToHistory, Load().Take(100).Reverse()
                .Select(entry => JsonSerializer.Serialize(entry)));
    }

    public static IReadOnlyList<Entry> Load()
    {
        if (!File.Exists(PathToHistory)) return Array.Empty<Entry>();
        var entries = new List<Entry>();
        foreach (var line in File.ReadLines(PathToHistory).TakeLast(100).Reverse())
        {
            try
            {
                var entry = JsonSerializer.Deserialize<Entry>(line);
                if (entry?.Levels is { Length: 4 } && entry.GameId == GameId) entries.Add(entry);
            }
            catch (JsonException) { }
        }
        return entries;
    }

    public static void Clear() => File.Delete(PathToHistory);
}
