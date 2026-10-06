using System.Text.Json;
using System.Text.Json.Nodes;
using RegretPill.Core;
using RegretPill.Shared;

internal static class Program
{
    private static int checks;
    private static readonly string Session = new string('1', 32);
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-10-06T00:00:00Z");

    private static void Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "RegretPill-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            TestMigration(root);
            TestSessions(root);
            TestProtocol();
            TestRules();
            TestBridge(root);
            Console.WriteLine($"All {checks} multi-game checks passed.");
        }
        finally
        {
            // Delete only the fresh directory created by this test.
            if (Path.GetFullPath(root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)
                && Path.GetFileName(root).StartsWith("RegretPill-tests-")) Directory.Delete(root, true);
        }
    }

    private static void TestMigration(string root)
    {
        string legacy = Path.Combine(root, "legacy"), profiles = Path.Combine(root, "profiles");
        Directory.CreateDirectory(legacy);
        File.WriteAllText(Path.Combine(legacy, "settings.json"),
            """{"HiddenAreaHints":true,"MoreHotkey":"CtrlAltShiftG","SkipCloseToTrayPrompt":true,"GameRoot":"old-game"}""");
        File.WriteAllText(Path.Combine(legacy, "history.jsonl"),
            """{"Id":"legacy-rule","SeenAt":"2026-10-01T00:00:00","Levels":["0","1","2","3"]}""");
        File.WriteAllText(Path.Combine(legacy, "guard.log"), "legacy-log");
        var wukong = new GamePaths(GameCatalog.WukongId, profiles);
        var phantom = new GamePaths(GameCatalog.PhantomBladeZeroId, profiles);
        ProfileStore.Update(wukong.Settings, "MoreHotkey", JsonValue.Create("CtrlShiftG"));
        ProfileStore.MigrateWukong(profiles, legacy);
        var settings = ProfileStore.Read(wukong.Settings);
        Check(settings["HiddenAreaHints"]!.GetValue<bool>(), "legacy reminder choice migrated");
        Check(settings["MoreHotkey"]!.GetValue<string>() == "CtrlShiftG", "new profile choices preserved");
        Check(!settings.ContainsKey("SkipCloseToTrayPrompt")
            && ProfileStore.Read(Path.Combine(profiles, "app-settings.json"))["SkipCloseToTrayPrompt"]!.GetValue<bool>(),
            "tray choice is application scoped");
        Check(File.ReadAllText(Path.Combine(wukong.Diagnostics, "guard.log")) == "legacy-log", "legacy diagnostics migrated");
        HistoryStore.ProfileRoot = profiles;
        HistoryStore.GameId = GameCatalog.WukongId;
        Check(HistoryStore.Load().Count == 1, "legacy history remains readable");
        HistoryStore.Clear();
        ProfileStore.MigrateWukong(profiles, legacy);
        Check(HistoryStore.Load().Count == 0, "migration does not resurrect cleared history");
        HistoryStore.Add("same-id", new[] { "w0", "w1", "w2", "w3" });
        HistoryStore.GameId = GameCatalog.PhantomBladeZeroId;
        Check(HistoryStore.Load().Count == 0 && !File.Exists(phantom.Settings), "other game has an isolated profile");
        HistoryStore.Add("same-id", new[] { "p0", "p1", "p2", "p3" });
        HistoryStore.Clear();
        HistoryStore.GameId = GameCatalog.WukongId;
        Check(HistoryStore.Load()[0].Levels[0] == "w0", "clearing other game history preserves Wukong history");
        Check(File.Exists(Path.Combine(legacy, "history.jsonl")), "original profile remains intact");
        HistoryStore.ProfileRoot = null;
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "{broken");
        Reject(() => ProfileStore.MigrateWukong(Path.Combine(root, "corrupt-profiles"), legacy), "corrupt settings are not overwritten");
        Reject(() => new GamePaths("../escape", profiles), "profile path traversal rejected");
        Check(!GameCatalog.PhantomBladeZero.RuntimeValidated && GameCatalog.PhantomBladeZero.ExecutableRelativePath == null,
            "candidate game has no invented executable or compatibility claim");
    }

    private static void TestSessions(string root)
    {
        var paths = new GamePaths(GameCatalog.PhantomBladeZeroId, root);
        var old = SessionLease.Create(paths.Session, paths.GameId);
        var current = SessionLease.Create(paths.Session, paths.GameId);
        Check(!old.Refresh(paths.Session) && !old.Revoke(paths.Session), "old session cannot renew or revoke its replacement");
        Check(current.Refresh(paths.Session), "current session can heartbeat");
        Check(SessionLease.ReadFresh(paths.Session, GameCatalog.WukongId, DateTime.UtcNow) == null, "wrong game cannot reuse lease");
        string wire = OverlayWire.Wrap(current, "STATUS|sample");
        Check(OverlayWire.TryUnwrap(wire, paths.GameId, current.SessionId, out string command) && command == "STATUS|sample",
            "overlay envelope round trips");
        Check(!OverlayWire.TryUnwrap(wire, paths.GameId, old.SessionId, out _), "stale overlay session rejected");
        Check(GamePaths.OverlayPipe(paths.GameId, old.SessionId) != GamePaths.OverlayPipe(paths.GameId, current.SessionId),
            "overlay pipe names isolate sessions");
        File.SetLastWriteTimeUtc(paths.Session, DateTime.UtcNow.AddSeconds(-31));
        Check(SessionLease.ReadFresh(paths.Session, paths.GameId, DateTime.UtcNow) == null, "expired lease cannot enable runtime");
        Check(current.Revoke(paths.Session), "owner can clean up an expired lease");
    }

    private static void TestProtocol()
    {
        var frame = Frame();
        Check(StateProtocol.Parse(JsonSerializer.Serialize(frame, StateProtocol.Json)).Facts["quest.completed"].Value == "false",
            "typed snapshot JSON round trips");
        Reject(() => StateProtocol.Parse("""{"protocolVersion":1,"protocolVersion":2}"""), "duplicate frame properties rejected");
        frame.ProtocolVersion = 2;
        Reject(() => StateProtocol.Validate(frame), "unknown protocol version rejected");
        frame = Frame(); frame.Position = new() { X = double.NaN };
        Reject(() => StateProtocol.Validate(frame), "nonfinite position rejected");
        frame = Frame(); frame.Facts["quest.completed"].Availability = Availability.Unknown;
        Reject(() => StateProtocol.Validate(frame), "unknown fact cannot carry a definite value");
        var gate = new FrameGate(GameCatalog.PhantomBladeZeroId, Session);
        frame = Frame(); frame.GameId = GameCatalog.WukongId;
        Check(gate.Accept(frame, Now) == "wrong_game", "foreign game frame rejected");
        frame = Frame(); frame.SessionId = new string('2', 32);
        Check(gate.Accept(frame, Now) == "wrong_session", "foreign session frame rejected");
        frame = Frame();
        Check(gate.Accept(frame, Now.AddSeconds(6)) == "stale_sample", "stale sample rejected");
        Check(gate.Accept(frame, Now.AddSeconds(-3)) == "future_sample", "future sample rejected");
        Check(gate.Accept(frame, Now) == null && gate.Accept(frame, Now) == "out_of_order", "duplicate sequence rejected");
        frame.Sequence = 2; frame.ObservedAtUtc = Now.AddSeconds(-1);
        Check(gate.Accept(frame, Now) == "time_regressed", "observation time regression rejected");
    }

    private static void TestRules()
    {
        var pack = Pack();
        var engine = new ReminderEngine(pack);
        var frame = Frame();
        frame.Facts["quest.completed"] = new() { Availability = Availability.Unknown, Scope = FactScope.Playthrough };
        Check(engine.Evaluate(frame).Decisions[0].Reason == "suppression_unknown", "unknown completion remains silent");
        frame = Frame(); frame.Facts["quest.completed"].Value = "true";
        Check(engine.Evaluate(frame).Decisions[0].Reason == "already_completed", "completed task suppresses reminder");
        frame = Frame(); frame.SaveId = null;
        Check(engine.Evaluate(frame).Reminders.Count == 0, "unknown save identity cannot prove completion semantics");
        frame = Frame(); frame.Facts["quest.completed"].Scope = FactScope.Save;
        Check(engine.Evaluate(frame).Reminders.Count == 0, "inherited save fact cannot substitute for current playthrough fact");
        frame = Frame(); frame.Phase = GamePhase.Loading;
        Check(engine.Evaluate(frame).Reminders.Count == 0, "loading never triggers reminders");
        frame = Frame(); frame.Capabilities = Array.Empty<string>();
        Check(engine.Evaluate(frame).Decisions[0].Reason == "missing_capability", "missing adapter capability remains silent");
        frame = Frame(); frame.IsSynthetic = false;
        Check(engine.Evaluate(frame).Decisions[0].Reason == "source_mismatch", "fixture rules cannot run on real game samples");
        frame = Frame(); frame.GameBuild = "different-build";
        Check(engine.Evaluate(frame).Decisions[0].Reason == "unsupported_build", "unsupported build remains silent");
        frame = Frame();
        Check(engine.Evaluate(frame).Reminders.Count == 1 && engine.Evaluate(frame).Reminders.Count == 0,
            "same identity and trigger deduplicated");
        frame.SaveId = "slot-2";
        Check(engine.Evaluate(frame).Reminders.Count == 1, "different save does not inherit reminder state");
        frame.PlaythroughId = "run-2";
        Check(engine.Evaluate(frame).Reminders.Count == 1, "different playthrough does not inherit reminder state");
        engine.RetryAfterDeliveryFailure("risk", frame);
        Check(engine.Evaluate(frame).Reminders.Count == 1, "delivery failure permits retry");
        pack = Pack(); pack.Rules[0].Validation = RuleValidation.Candidate;
        Check(new ReminderEngine(pack).Evaluate(Frame()).Decisions[0].Reason == "unverified_rule", "candidate rules opt in explicitly");
        pack = Pack(); pack.Rules[0].Event = "enter-risk";
        var eventEngine = new ReminderEngine(pack);
        frame = Frame();
        Check(eventEngine.Evaluate(frame).Reminders.Count == 0, "event trigger waits for measured event");
        frame.Events = new[] { "enter-risk" };
        Check(eventEngine.Evaluate(frame).Reminders.Count == 1, "event trigger works without coordinates");
        pack = Pack(); pack.Rules[0].Location = new() { Center = new() { Unit = "meters" }, Radius = 10 };
        var positionEngine = new ReminderEngine(pack);
        frame = Frame(); frame.Position = new() { Unit = "centimeters" };
        Check(positionEngine.Evaluate(frame).Decisions[0].Reason == "position_unavailable", "position units are not silently mixed");
        frame.Position.Unit = "meters";
        Check(positionEngine.Evaluate(frame).Reminders.Count == 1, "matching coordinate units trigger");
        pack = Pack(); pack.Rules[0].RearmOnExit = true;
        var rearmEngine = new ReminderEngine(pack);
        frame = Frame(); rearmEngine.Evaluate(frame);
        frame.Region = "outside"; rearmEngine.Evaluate(frame);
        frame.Region = "risk-region";
        Check(rearmEngine.Evaluate(frame).Reminders.Count == 1, "explicit exit rearming works");
        pack = Pack(); pack.Rules[0].Validation = RuleValidation.Verified; pack.SupportedBuilds = Array.Empty<string>();
        Reject(() => new ReminderEngine(pack), "verified rule requires measured build");
    }

    private static void TestBridge(string root)
    {
        var paths = new GamePaths(GameCatalog.PhantomBladeZeroId, Path.Combine(root, "bridge"));
        var bridge = new FileBridge(paths, Session);
        File.WriteAllText(Path.Combine(bridge.Inbox, "unfinished.json.tmp"), "{unfinished");
        Check(bridge.Drain().Count == 0, "partially written frame ignored");
        Check(bridge.Write(Frame()), "valid frame atomically queued");
        File.WriteAllText(Path.Combine(bridge.Inbox, "bad.json"), "{bad");
        var drained = bridge.Drain();
        Check(drained.Count == 2 && drained.Count(x => x.Frame != null) == 1 && drained.Count(x => x.Error != null) == 1,
            "bad frame is diagnosed without losing valid frame");
        Check(bridge.Drain().Count == 0, "committed frames consumed exactly once");
        for (int index = 1; index <= FileBridge.MaxPendingFrames; index++)
        { var frame = Frame(); frame.Sequence = index; bridge.Write(frame); }
        var extra = Frame(); extra.Sequence = 129;
        Check(!bridge.Write(extra), "inbox applies bounded backpressure");
    }

    private static StateFrame Frame() => new()
    {
        GameId = GameCatalog.PhantomBladeZeroId, SessionId = Session, Sequence = 1, ObservedAtUtc = Now,
        GameBuild = "fixture-v1", AdapterVersion = "fixture/1", IsSynthetic = true, Phase = GamePhase.Playing,
        SaveId = "slot-1", PlaythroughId = "run-1", Region = "risk-region", Capabilities = new[] { "quests" },
        Facts = new() { ["quest.completed"] = new() { Availability = Availability.Known, Value = "false", Scope = FactScope.Playthrough } }
    };

    private static RulePack Pack() => new()
    {
        GameId = GameCatalog.PhantomBladeZeroId, Version = "fixture-1", SupportedBuilds = new[] { "fixture-v1" },
        Rules = new[] { new ReminderRule { Id = "risk", Enabled = true, Validation = RuleValidation.Fixture,
            Region = "risk-region", RequiredCapabilities = new[] { "quests" },
            SuppressWhen = new[] { new FactCondition { Key = "quest.completed", ExpectedValue = "true", Scope = FactScope.Playthrough } },
            Spoilers = new[] { "0", "1", "2", "3" } } }
    };

    private static void Check(bool condition, string name)
    { if (!condition) throw new Exception("FAILED: " + name); checks++; Console.WriteLine("PASS " + name); }
    private static void Reject(Action action, string name)
    {
        try { action(); }
        catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException) { Check(true, name); return; }
        throw new Exception("FAILED: " + name);
    }
}
