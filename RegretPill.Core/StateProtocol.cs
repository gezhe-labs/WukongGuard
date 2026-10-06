using System.Text.Json;
using System.Text.Json.Serialization;
using RegretPill.Shared;

namespace RegretPill.Core;

public enum GamePhase { Unknown, Loading, Menu, Playing }
public enum Availability { Unknown, Unavailable, Known }
public enum FactScope { Session, Save, Playthrough }

public sealed class StateFact
{
    public Availability Availability { get; set; }
    public string? Value { get; set; }
    public FactScope Scope { get; set; } = FactScope.Session;
}

public sealed class GamePosition
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public string Unit { get; set; } = "centimeters";
}

public sealed class StateFrame
{
    public int ProtocolVersion { get; set; } = 1;
    public string GameId { get; set; } = "";
    public string SessionId { get; set; } = "";
    public long Sequence { get; set; }
    public DateTimeOffset ObservedAtUtc { get; set; }
    public string GameBuild { get; set; } = "unknown";
    public string AdapterVersion { get; set; } = "";
    public bool IsSynthetic { get; set; }
    public string? SaveId { get; set; }
    public string? PlaythroughId { get; set; }
    public GamePhase Phase { get; set; }
    public string? Region { get; set; }
    public GamePosition? Position { get; set; }
    public string[] Capabilities { get; set; } = Array.Empty<string>();
    public Dictionary<string, StateFact> Facts { get; set; } = new(StringComparer.Ordinal);
    public string[] Events { get; set; } = Array.Empty<string>();
}

public static class StateProtocol
{
    public const int MaxFrameBytes = 65536;
    public static JsonSerializerOptions Json { get; } = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var options = new JsonSerializerOptions
        { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }

    public static StateFrame Parse(string json)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(json) > MaxFrameBytes) throw new FormatException("Frame is too large.");
        // Reject duplicate properties instead of silently accepting the last value.
        using var document = JsonDocument.Parse(json);
        CheckDuplicates(document.RootElement);
        var frame = JsonSerializer.Deserialize<StateFrame>(json, Json) ?? throw new FormatException("Missing frame.");
        Validate(frame);
        return frame;
    }

    private static void CheckDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new FormatException("Duplicate property: " + property.Name);
                CheckDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var child in element.EnumerateArray()) CheckDuplicates(child);
    }

    public static void Validate(StateFrame frame)
    {
        if (frame.ProtocolVersion != 1) throw new FormatException("Unsupported protocol version.");
        GamePaths.ValidateId(frame.GameId);
        SessionLease.ValidateSessionId(frame.SessionId);
        if (frame.Sequence <= 0 || frame.ObservedAtUtc == default || frame.ObservedAtUtc.Offset != TimeSpan.Zero)
            throw new FormatException("Sequence and UTC observation time are required.");
        if (!Text(frame.GameBuild, 128) || !Text(frame.AdapterVersion, 128)
            || frame.SaveId != null && !Text(frame.SaveId, 128)
            || frame.PlaythroughId != null && !Text(frame.PlaythroughId, 128)
            || frame.Region != null && !Text(frame.Region, 256)) throw new FormatException("Invalid identity or region.");
        if (!Enum.IsDefined(frame.Phase) || frame.Capabilities == null || frame.Capabilities.Length > 32
            || frame.Capabilities.Any(s => !Text(s, 128)) || frame.Events == null || frame.Events.Length > 32
            || frame.Events.Any(s => !Text(s, 128)) || frame.Facts == null || frame.Facts.Count > 128)
            throw new FormatException("Invalid capabilities, phase or events.");
        foreach (var pair in frame.Facts)
        {
            var fact = pair.Value;
            if (!Text(pair.Key, 128) || fact == null || !Enum.IsDefined(fact.Availability) || !Enum.IsDefined(fact.Scope)
                || fact.Availability == Availability.Known && !Text(fact.Value, 256)
                || fact.Availability != Availability.Known && fact.Value != null)
                throw new FormatException("Invalid fact: " + pair.Key);
        }
        if (frame.Position is { } p && (!double.IsFinite(p.X) || !double.IsFinite(p.Y) || !double.IsFinite(p.Z)
            || p.Unit is not ("centimeters" or "meters"))) throw new FormatException("Invalid position or unit.");
    }

    internal static bool Text(string? value, int max) => !string.IsNullOrWhiteSpace(value)
        && value.Length <= max && !value.Any(char.IsControl);
}

public sealed class FrameGate
{
    private readonly string gameId, sessionId;
    private long lastSequence;
    private DateTimeOffset lastObserved;
    public FrameGate(string gameId, string sessionId)
    { GamePaths.ValidateId(gameId); SessionLease.ValidateSessionId(sessionId); this.gameId = gameId; this.sessionId = sessionId; }

    public string? Accept(StateFrame frame, DateTimeOffset receivedAtUtc)
    {
        StateProtocol.Validate(frame);
        if (frame.GameId != gameId) return "wrong_game";
        if (frame.SessionId != sessionId) return "wrong_session";
        if (frame.Sequence <= lastSequence) return "out_of_order";
        if (frame.ObservedAtUtc < lastObserved) return "time_regressed";
        var age = receivedAtUtc - frame.ObservedAtUtc;
        if (age < TimeSpan.FromSeconds(-2)) return "future_sample";
        if (age > TimeSpan.FromSeconds(5)) return "stale_sample";
        lastSequence = frame.Sequence; lastObserved = frame.ObservedAtUtc;
        return null;
    }
}
