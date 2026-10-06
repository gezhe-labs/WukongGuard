#nullable disable
using System;
using System.IO;
using System.Text;

namespace RegretPill.Shared
{
    public sealed class SessionLease
    {
        public string GameId { get; }
        public string SessionId { get; }
        public SessionLease(string gameId, string sessionId)
        { GamePaths.ValidateId(gameId); ValidateSessionId(sessionId); GameId = gameId; SessionId = sessionId; }

        public static void ValidateSessionId(string id)
        {
            Guid parsed;
            if (id == null || id.Length != 32 || !Guid.TryParseExact(id, "N", out parsed))
                throw new ArgumentException("Session identifier must be a GUID in N format.", nameof(id));
        }

        public static SessionLease Create(string path, string gameId)
        {
            var lease = new SessionLease(gameId, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + lease.SessionId + ".tmp";
            File.WriteAllLines(temporary, new[] { "armed", gameId, lease.SessionId }, new UTF8Encoding(false));
            // Mutation is serialized by the owning host. Never copy partial lease contents.
            if (File.Exists(path)) File.Delete(path);
            File.Move(temporary, path);
            return lease;
        }

        public static SessionLease ReadFresh(string path, string gameId, DateTime nowUtc)
        {
            try
            {
                var age = nowUtc - File.GetLastWriteTimeUtc(path);
                if (age < TimeSpan.Zero || age >= TimeSpan.FromSeconds(30)) return null;
                var lines = File.ReadAllLines(path);
                if (lines.Length != 3 || lines[0] != "armed" || lines[1] != gameId) return null;
                return new SessionLease(lines[1], lines[2]);
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
        }

        public bool Refresh(string path)
        {
            var current = ReadFresh(path, GameId, DateTime.UtcNow);
            if (current == null || current.SessionId != SessionId) return false;
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return true;
        }

        public bool Revoke(string path)
        {
            // An expired lease is still owned by this session; do not require freshness to clean it.
            if (!File.Exists(path)) return false;
            var lines = File.ReadAllLines(path);
            if (lines.Length != 3 || lines[1] != GameId || lines[2] != SessionId) return false;
            File.Delete(path);
            return true;
        }
    }

    public static class OverlayWire
    {
        public static string Wrap(SessionLease lease, string command)
            => "RP1|" + lease.GameId + "|" + lease.SessionId + "|" + command;

        public static bool TryUnwrap(string line, string gameId, string sessionId, out string command)
        {
            command = null;
            if (line == null || line.Length > 65536 || sessionId == null) return false;
            string prefix = "RP1|" + gameId + "|" + sessionId + "|";
            if (!line.StartsWith(prefix, StringComparison.Ordinal)) return false;
            command = line.Substring(prefix.Length);
            return true;
        }
    }
}
