using System.Globalization;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using RegretPill.Core;
using RegretPill.Shared;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            if (args.Length == 0) throw new ArgumentException("Commands: replay, listen, emit-fixture. See docs/multi-game-development.md.");
            string gameId = Option(args, "--game-id") ?? GameCatalog.PhantomBladeZeroId;
            GameCatalog.Get(gameId);
            return args[0] switch
            {
                "replay" => Replay(args, gameId),
                "listen" => await Listen(args, gameId),
                "emit-fixture" => EmitFixture(args, gameId),
                _ => throw new ArgumentException("Unknown command: " + args[0])
            };
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }

    private static RulePack LoadRules(string path)
    {
        var pack = JsonSerializer.Deserialize<RulePack>(File.ReadAllText(path), StateProtocol.Json)
            ?? throw new FormatException("Missing rule pack.");
        ReminderEngine.Validate(pack);
        return pack;
    }

    private static int Replay(string[] args, string gameId)
    {
        var engine = new ReminderEngine(LoadRules(Required(args, "--rules")), args.Contains("--allow-candidates"));
        string? output = Option(args, "--output");
        if (output != null) Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        using var writer = output == null ? null : new StreamWriter(output, false, new UTF8Encoding(false));
        FrameGate? gate = null;
        int lineNumber = 0, accepted = 0, rejected = 0, reminders = 0;
        foreach (var line in File.ReadLines(Required(args, "--input")))
        {
            lineNumber++;
            try
            {
                var frame = StateProtocol.Parse(line);
                gate ??= new FrameGate(gameId, frame.SessionId);
                // Recorded observation time is the replay clock; no real overlay or profile writes.
                var reason = gate.Accept(frame, frame.ObservedAtUtc);
                if (reason != null) { rejected++; Report(writer, new { lineNumber, rejected = reason }); continue; }
                var result = engine.Evaluate(frame);
                accepted++; reminders += result.Reminders.Count;
                Report(writer, new { lineNumber, frame.Sequence, frame.IsSynthetic, decisions = result.Decisions,
                    reminders = result.Reminders.Select(r => r.Id).ToArray() });
            }
            catch (Exception ex) when (ex is FormatException or JsonException or ArgumentException)
            { rejected++; Report(writer, new { lineNumber, rejected = "invalid_frame", error = ex.Message }); }
        }
        Report(writer, new { mode = "replay", accepted, rejected, reminders, realGameValidated = false });
        return rejected == 0 ? 0 : 2;
    }

    private static async Task<int> Listen(string[] args, string gameId)
    {
        if (gameId == GameCatalog.WukongId) throw new ArgumentException("Use the existing Wukong launcher for B1 sessions.");
        if (!args.Contains("--allow-unverified")) throw new ArgumentException("This is an unverified development probe. Pass --allow-unverified explicitly.");
        int duration = int.Parse(Option(args, "--duration-seconds") ?? "600", CultureInfo.InvariantCulture);
        if (duration < 1 || duration > 86400) throw new ArgumentException("Duration must be 1..86400 seconds.");
        var rulePath = Option(args, "--rules");
        var pack = rulePath == null ? null : LoadRules(rulePath);
        if (pack != null && pack.GameId != gameId) throw new ArgumentException("Rule pack belongs to a different game.");
        var engine = pack == null ? null : new ReminderEngine(pack, args.Contains("--allow-candidates"));
        var paths = new GamePaths(gameId, Option(args, "--data-root"));
        using var mutex = new Mutex(true, @"Local\RegretPillProbeHost." + gameId, out bool created);
        if (!created || SessionLease.ReadFresh(paths.Session, gameId, DateTime.UtcNow) != null)
            throw new IOException("A probe session is already active for this game.");
        var lease = SessionLease.Create(paths.Session, gameId);
        using var sessionCleanup = new SessionCleanup(lease, paths.Session);
        var bridge = new FileBridge(paths, lease.SessionId);
        var gate = new FrameGate(gameId, lease.SessionId);
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; cancellation.Cancel(); };
        Console.CancelKeyPress += cancel;
        string sessionDirectory = Path.GetDirectoryName(bridge.Inbox)!;
        Directory.CreateDirectory(paths.Diagnostics);
        using var trace = new StreamWriter(Path.Combine(sessionDirectory, "trace.jsonl"), false, new UTF8Encoding(false)) { AutoFlush = true };
        string config = Path.Combine(sessionDirectory, "ue4ss-session.lua");
        string ackPath = Path.Combine(sessionDirectory, "ack.txt");
        string heartbeatPath = Path.Combine(sessionDirectory, "heartbeat.txt");
        File.WriteAllText(ackPath, "0");
        File.WriteAllText(heartbeatPath, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        File.WriteAllText(config, "return { Enabled = true, GameId = " + Lua(gameId) + ", SessionId = " + Lua(lease.SessionId)
            + ", InboxPath = " + Lua(bridge.Inbox) + ", LeasePath = " + Lua(paths.Session) + ", AckPath = " + Lua(ackPath)
            + ", HeartbeatPath = " + Lua(heartbeatPath) + ", GameBuild = \"unknown\", IsSynthetic = false }\n", new UTF8Encoding(false));
        Console.WriteLine("Development probe; no loader installation or real game compatibility claim.");
        Console.WriteLine("Session config: " + config);
        Console.WriteLine("Trace: " + Path.Combine(sessionDirectory, "trace.jsonl"));
        long acknowledged = 0;
        var deadline = DateTimeOffset.UtcNow.AddSeconds(duration);
        try
        {
            while (!cancellation.IsCancellationRequested && DateTimeOffset.UtcNow < deadline)
            {
                if (!lease.Refresh(paths.Session)) throw new IOException("Probe lease was revoked or replaced.");
                File.WriteAllText(heartbeatPath, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
                foreach (var item in bridge.Drain())
                {
                    if (item.Frame == null) { Report(trace, new { rejected = item.Error }); continue; }
                    var frame = item.Frame;
                    acknowledged = Math.Max(acknowledged, frame.Sequence);
                    string? reason = gate.Accept(frame, DateTimeOffset.UtcNow);
                    if (reason != null) { Report(trace, new { frame.Sequence, rejected = reason }); continue; }
                    var result = engine?.Evaluate(frame);
                    Report(trace, new { frame, decisions = result?.Decisions, realGameValidated = false });
                    if (args.Contains("--overlay") && result != null)
                        foreach (var rule in result.Reminders)
                            if (!await SendOverlay(lease, rule, frame.IsSynthetic, cancellation.Token)) engine!.RetryAfterDeliveryFailure(rule.Id, frame);
                }
                File.WriteAllText(ackPath, acknowledged.ToString(CultureInfo.InvariantCulture));
                await Task.Delay(250, cancellation.Token);
            }
        }
        catch (OperationCanceledException) { }
        finally { lease.Revoke(paths.Session); Console.CancelKeyPress -= cancel; }
        return 0;
    }

    private static int EmitFixture(string[] args, string gameId)
    {
        var paths = new GamePaths(gameId, Required(args, "--data-root"));
        var lease = SessionLease.ReadFresh(paths.Session, gameId, DateTime.UtcNow) ?? throw new IOException("Start listen first.");
        var bridge = new FileBridge(paths, lease.SessionId);
        for (int index = 1; index <= 3; index++)
        {
            var frame = new StateFrame
            {
                GameId = gameId, SessionId = lease.SessionId, Sequence = index, ObservedAtUtc = DateTimeOffset.UtcNow,
                AdapterVersion = "fixture/1", GameBuild = "fixture-v1", IsSynthetic = true, Phase = GamePhase.Playing,
                Region = "fixture-risk-entrance", SaveId = "fixture-slot", PlaythroughId = "fixture-run-1",
                Capabilities = new[] { "region", "quest_completion" },
                Facts = new() { ["fixture.quest.completed"] = new StateFact
                { Availability = index == 1 ? Availability.Unknown : Availability.Known,
                    Value = index == 1 ? null : index == 2 ? "false" : "true", Scope = FactScope.Playthrough } }
            };
            if (!bridge.Write(frame)) throw new IOException("Probe inbox is full.");
        }
        Console.WriteLine("Three synthetic frames sent; this does not read a game.");
        return 0;
    }

    private static async Task<bool> SendOverlay(SessionLease lease, ReminderRule rule, bool synthetic, CancellationToken cancellation)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            timeout.CancelAfter(1500);
            using var pipe = new NamedPipeClientStream(".", GamePaths.OverlayPipe(lease.GameId, lease.SessionId), PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(timeout.Token);
            var parts = new[] { "SHOW2", synthetic ? "preview" : rule.Category, Encode(rule.Id) }.Concat(rule.Spoilers.Select(Encode));
            using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true);
            await writer.WriteLineAsync(OverlayWire.Wrap(lease, string.Join("|", parts)));
            await writer.FlushAsync(timeout.Token);
            using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
            return await reader.ReadLineAsync(timeout.Token) == "ACK";
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or TimeoutException)
        { Console.Error.WriteLine("Overlay delivery failed: " + ex.Message); return false; }
    }

    private static void Report(TextWriter? writer, object value)
    { string line = JsonSerializer.Serialize(value, StateProtocol.Json); writer?.WriteLine(line); Console.WriteLine(line); }
    private static string Encode(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
    private static string Lua(string value) => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
    private static string Required(string[] args, string name) => Option(args, name) ?? throw new ArgumentException("Missing " + name);
    private static string? Option(string[] args, string name)
    { int index = Array.IndexOf(args, name); return index >= 0 && index + 1 < args.Length ? args[index + 1] : null; }

    private sealed class SessionCleanup(SessionLease lease, string path) : IDisposable
    { public void Dispose() => lease.Revoke(path); }
}
