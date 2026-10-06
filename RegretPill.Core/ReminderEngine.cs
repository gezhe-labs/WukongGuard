namespace RegretPill.Core;

public enum RuleValidation { Candidate, Fixture, Verified }
public sealed class FactCondition
{
    public string Key { get; set; } = "";
    [System.Text.Json.Serialization.JsonPropertyName("equals")]
    public string ExpectedValue { get; set; } = "";
    public FactScope Scope { get; set; } = FactScope.Playthrough;
}

public sealed class LocationTrigger
{
    public GamePosition Center { get; set; } = new();
    public double Radius { get; set; }
}

public sealed class ReminderRule
{
    public string Id { get; set; } = "";
    public bool Enabled { get; set; }
    public RuleValidation Validation { get; set; }
    public string Category { get; set; } = "missable";
    public string? Region { get; set; }
    public LocationTrigger? Location { get; set; }
    public string? Event { get; set; }
    public bool RearmOnExit { get; set; }
    public string[] RequiredCapabilities { get; set; } = Array.Empty<string>();
    public FactCondition[] Prerequisites { get; set; } = Array.Empty<FactCondition>();
    public FactCondition[] SuppressWhen { get; set; } = Array.Empty<FactCondition>();
    public string[] Spoilers { get; set; } = Array.Empty<string>();
}

public sealed class RulePack
{
    public int SchemaVersion { get; set; } = 1;
    public string GameId { get; set; } = "";
    public string Version { get; set; } = "";
    public string[] SupportedBuilds { get; set; } = Array.Empty<string>();
    public ReminderRule[] Rules { get; set; } = Array.Empty<ReminderRule>();
}

public sealed record RuleDecision(string RuleId, string Reason);
public sealed record Evaluation(IReadOnlyList<ReminderRule> Reminders, IReadOnlyList<RuleDecision> Decisions);

public sealed class ReminderEngine
{
    private readonly RulePack pack;
    private readonly bool allowCandidates;
    private readonly HashSet<string> fired = new(StringComparer.Ordinal);
    public ReminderEngine(RulePack pack, bool allowCandidates = false)
    { Validate(pack); this.pack = pack; this.allowCandidates = allowCandidates; }

    public static void Validate(RulePack pack)
    {
        RegretPill.Shared.GamePaths.ValidateId(pack.GameId);
        if (pack.SchemaVersion != 1 || !StateProtocol.Text(pack.Version, 128)
            || pack.SupportedBuilds == null || pack.SupportedBuilds.Length > 64 || pack.SupportedBuilds.Any(s => !StateProtocol.Text(s, 128))
            || pack.Rules == null || pack.Rules.Length > 1000) throw new FormatException("Invalid rule pack.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var rule in pack.Rules)
        {
            if (rule == null || !StateProtocol.Text(rule.Id, 128) || !ids.Add(rule.Id)
                || !Enum.IsDefined(rule.Validation) || rule.Category is not ("missable" or "hidden_area")
                || rule.Region != null && !StateProtocol.Text(rule.Region, 256)
                || rule.Event != null && !StateProtocol.Text(rule.Event, 128)
                || rule.Region == null && rule.Location == null && rule.Event == null
                || rule.RequiredCapabilities == null || rule.RequiredCapabilities.Any(s => !StateProtocol.Text(s, 128))
                || rule.Prerequisites == null || rule.SuppressWhen == null
                || rule.Prerequisites.Concat(rule.SuppressWhen).Any(c => c == null || !StateProtocol.Text(c.Key, 128)
                    || !StateProtocol.Text(c.ExpectedValue, 256) || !Enum.IsDefined(c.Scope))
                || rule.Spoilers == null || rule.Spoilers.Length != 4 || rule.Spoilers.Any(s => !StateProtocol.Text(s, 4096)))
                throw new FormatException("Invalid rule: " + rule?.Id);
            if (rule.Validation == RuleValidation.Verified && pack.SupportedBuilds.Length == 0)
                throw new FormatException("Verified rules require measured game builds.");
            if (rule.Location is { } location && (location.Center == null || !double.IsFinite(location.Radius)
                || location.Radius <= 0 || !double.IsFinite(location.Center.X) || !double.IsFinite(location.Center.Y)
                || !double.IsFinite(location.Center.Z) || location.Center.Unit is not ("centimeters" or "meters")))
                throw new FormatException("Invalid location trigger.");
            if (rule.RearmOnExit && rule.Location == null && rule.Region == null)
                throw new FormatException("Rearm on exit requires a location or region.");
        }
    }

    public Evaluation Evaluate(StateFrame frame)
    {
        StateProtocol.Validate(frame);
        var reminders = new List<ReminderRule>();
        var decisions = new List<RuleDecision>();
        foreach (var rule in pack.Rules)
        {
            var reason = Check(rule, frame);
            if (reason == "matched") { fired.Add(Key(rule.Id, frame)); reminders.Add(rule); }
            decisions.Add(new RuleDecision(rule.Id, reason));
        }
        return new Evaluation(reminders, decisions);
    }

    public void RetryAfterDeliveryFailure(string ruleId, StateFrame frame) => fired.Remove(Key(ruleId, frame));

    private string Check(ReminderRule rule, StateFrame frame)
    {
        if (frame.GameId != pack.GameId) return "wrong_game";
        if (!rule.Enabled) return "disabled";
        if (rule.Validation == RuleValidation.Fixture && !frame.IsSynthetic
            || rule.Validation == RuleValidation.Verified && frame.IsSynthetic) return "source_mismatch";
        if (rule.Validation == RuleValidation.Candidate && !allowCandidates) return "unverified_rule";
        if (pack.SupportedBuilds.Length > 0 && !pack.SupportedBuilds.Contains(frame.GameBuild, StringComparer.Ordinal)) return "unsupported_build";
        if (frame.Phase != GamePhase.Playing) return "not_playing";
        if (rule.RequiredCapabilities.Except(frame.Capabilities, StringComparer.Ordinal).Any()) return "missing_capability";
        foreach (var condition in rule.SuppressWhen)
        {
            var matches = Matches(condition, frame);
            if (!matches.HasValue) return "suppression_unknown";
            if (matches.Value) return "already_completed";
        }
        foreach (var condition in rule.Prerequisites)
        {
            var matches = Matches(condition, frame);
            if (!matches.HasValue) return "prerequisite_unknown";
            if (!matches.Value) return "prerequisite_not_met";
        }
        if (rule.Region != null && frame.Region == null) return "region_unknown";
        if (rule.Location != null && (frame.Position == null || frame.Position.Unit != rule.Location.Center.Unit)) return "position_unavailable";
        bool inside = (rule.Region == null || rule.Region == frame.Region) && Inside(rule.Location, frame.Position);
        var key = Key(rule.Id, frame);
        if (!inside)
        {
            if (rule.RearmOnExit) fired.Remove(key);
            return "outside_trigger";
        }
        if (rule.Event != null && !frame.Events.Contains(rule.Event, StringComparer.Ordinal)) return "event_not_observed";
        return fired.Contains(key) ? "already_notified" : "matched";
    }

    private static bool? Matches(FactCondition condition, StateFrame frame)
    {
        if (condition.Scope == FactScope.Save && frame.SaveId == null
            || condition.Scope == FactScope.Playthrough && (frame.SaveId == null || frame.PlaythroughId == null)
            || !frame.Facts.TryGetValue(condition.Key, out var fact) || fact.Availability != Availability.Known
            || fact.Scope != condition.Scope) return null;
        return fact.Value == condition.ExpectedValue;
    }

    private static bool Inside(LocationTrigger? location, GamePosition? position)
    {
        if (location == null) return true;
        if (position == null) return false;
        double x = position.X - location.Center.X, y = position.Y - location.Center.Y, z = position.Z - location.Center.Z;
        return x * x + y * y + z * z <= location.Radius * location.Radius;
    }

    private static string Key(string id, StateFrame frame) => string.Join("|", frame.GameId, frame.SessionId,
        frame.SaveId ?? "?", frame.PlaythroughId ?? "?", id);
}
