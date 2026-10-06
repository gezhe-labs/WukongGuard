#nullable disable
using System;
using System.IO;
using System.Text.RegularExpressions;

namespace RegretPill.Shared
{
    // Linked into the net472 Mod as source; no desktop or JSON dependencies here.
    public sealed class GamePaths
    {
        public string GameId { get; }
        public string Root { get; }
        public string Profile { get; }
        public string Settings => Path.Combine(Profile, "settings.json");
        public string History => Path.Combine(Profile, "history.jsonl");
        public string Session => Path.Combine(Profile, "active-session.txt");
        public string RuntimeStatus => Path.Combine(Profile, "runtime-status.txt");
        public string Diagnostics => Path.Combine(Profile, "diagnostics");
        public string Inbox(string sessionId)
        {
            SessionLease.ValidateSessionId(sessionId);
            return Path.Combine(Profile, "sessions", sessionId, "inbox");
        }
        public static string DefaultRoot => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RegretPill");
        public static string LegacyRoot => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WukongGuard");
        public static string OverlayPipe(string gameId, string sessionId)
        { ValidateId(gameId); SessionLease.ValidateSessionId(sessionId); return "RegretPill.overlay." + gameId + "." + sessionId; }

        public GamePaths(string gameId, string root = null)
        {
            ValidateId(gameId);
            GameId = gameId; Root = Path.GetFullPath(root ?? DefaultRoot);
            Profile = Path.Combine(Root, "games", gameId);
        }

        public static void ValidateId(string id)
        {
            if (id == null || !Regex.IsMatch(id, @"\A[a-z][a-z0-9-]{0,63}\z"))
                throw new ArgumentException("Invalid game identifier.", nameof(id));
        }
    }
}
