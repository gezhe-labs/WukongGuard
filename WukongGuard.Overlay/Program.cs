using System.IO.Pipes;
using System.Text;
using RegretPill.Shared;

namespace WukongGuard.Overlay;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--smoke-input" && args[1] == "--output")
        {
            ApplicationConfiguration.Initialize();
            return InputSmoke.Run(args[2]);
        }
        string gameId = Argument(args, "--game-id") ?? GameCatalog.WukongId;
        GameCatalog.Get(gameId);
        string? root = Argument(args, "--data-root");
        var paths = new GamePaths(gameId, root);
        var lease = SessionLease.ReadFresh(paths.Session, gameId, DateTime.UtcNow);
        if (lease == null || Argument(args, "--session-id") is { } requested && requested != lease.SessionId) return 2;
        if (gameId == GameCatalog.WukongId && root == null) ProfileStore.MigrateWukong();
        SettingsStore.GameId = HistoryStore.GameId = gameId;
        SettingsStore.ProfileRoot = HistoryStore.ProfileRoot = root;
        int? gamePid = int.TryParse(Argument(args, "--game-pid"), out int pid) && pid > 0 ? pid : null;
        using var singleInstance = new Mutex(true, "Local\\RegretPillOverlay." + gameId + "." + lease.SessionId, out bool created);
        if (!created) return 0;
        ApplicationConfiguration.Initialize();
        using var form = new AlertForm(args.Contains("--exit-with-game", StringComparer.Ordinal),
            args.Contains("--managed-session", StringComparer.Ordinal), gameId, lease.SessionId, gamePid);
        var server = new Thread(() => Serve(form, paths, lease)) { IsBackground = true, Name = "RegretPill pipe" };
        server.Start();
        Application.Run(form);
        return 0;
    }

    private static string? Argument(string[] args, string name)
    { int index = Array.IndexOf(args, name); return index >= 0 && index + 1 < args.Length ? args[index + 1] : null; }

    private static void Serve(AlertForm form, GamePaths paths, SessionLease lease)
    {
        while (!form.IsDisposed)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(GamePaths.OverlayPipe(lease.GameId, lease.SessionId), PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.None);
                pipe.WaitForConnection();
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                var read = reader.ReadLineAsync();
                if (!read.Wait(1500)) continue;
                var current = SessionLease.ReadFresh(paths.Session, lease.GameId, DateTime.UtcNow);
                if (current?.SessionId != lease.SessionId
                    || !OverlayWire.TryUnwrap(read.Result, lease.GameId, lease.SessionId, out string line)) continue;
                string[] parts = line.Split('|');
                if (form.IsDisposed || !form.IsHandleCreated) continue;
                if (parts.Length == 2 && parts[0] == "STATUS")
                {
                    string status = Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]));
                    if (status.Length > 100) continue;
                    form.Invoke(new Action(() => form.SetStatus(status)));
                }
                else if (line == "CLEAR_HISTORY")
                {
                    form.Invoke(new Action(form.ClearHistory));
                }
                else if (line == "CLEAR_SESSION")
                {
                    form.Invoke(new Action(form.ClearSession));
                }
                else if ((parts.Length == 6 && parts[0] == "SHOW") || (parts.Length == 7 && parts[0] == "SHOW2"))
                {
                    int offset = parts[0] == "SHOW2" ? 1 : 0;
                    string? category = offset == 1 ? parts[1] : null;
                    if (category != null && category is not ("missable" or "hidden_area" or "preview")) continue;
                    string[] levels = new string[4];
                    for (int i = 0; i < 4; i++)
                        levels[i] = Encoding.UTF8.GetString(Convert.FromBase64String(parts[i + 2 + offset]));
                    string id = Encoding.UTF8.GetString(Convert.FromBase64String(parts[1 + offset]));
                    if (id.Length > 128 || levels.Any(level => string.IsNullOrWhiteSpace(level) || level.Length > 4096)) continue;
                    form.Invoke(new Action(() => form.ShowAlert(id, levels, category)));
                }
                else continue;
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false));
                writer.WriteLine("ACK");
                writer.Flush();
            }
            catch (Exception) { Thread.Sleep(500); }
        }
    }
}
