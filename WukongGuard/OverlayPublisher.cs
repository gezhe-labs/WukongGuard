using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using WukongGuard.Core;
using RegretPill.Shared;

namespace WukongGuard
{
    internal static class OverlayPublisher
    {
        private static int missingLogged;

        internal static void Show(MissableRule rule, Action<bool> completed = null)
        {
            string[] items = new string[7];
            items[0] = "SHOW2";
            items[1] = rule.Category ?? "missable";
            items[2] = Convert.ToBase64String(Encoding.UTF8.GetBytes(rule.Id));
            for (int i = 0; i < 4; i++)
                items[i + 3] = Convert.ToBase64String(Encoding.UTF8.GetBytes(rule.Spoilers[i]));
            string line = string.Join("|", items);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                bool delivered = Send(line);
                try { completed?.Invoke(delivered); }
                catch (Exception ex) { TraceLog.Write("[WukongGuard] delivery callback failed: " + ex); }
            });
        }

        internal static void ReportStatus(string status)
        {
            string line = "STATUS|" + Convert.ToBase64String(Encoding.UTF8.GetBytes(status));
            ThreadPool.QueueUserWorkItem(_ => Send(line));
        }

        private static bool Send(string line)
        {
            try
            {
                if (!Mod.IsLauncherRunning() || Mod.LauncherLease == null) return false;
                line = OverlayWire.Wrap(Mod.LauncherLease, line);
                using (var pipe = new NamedPipeClientStream(".", GamePaths.OverlayPipe(GameCatalog.WukongId, Mod.LauncherLease.SessionId), PipeDirection.InOut))
                {
                    pipe.Connect(300);
                    // The game's Mono pipe stream does not implement ReadTimeout.
                    // The overlay replies with ACK and closes the connection.
                    using (var writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, true))
                    {
                        writer.WriteLine(line);
                        writer.Flush();
                    }
                    using (var reader = new StreamReader(pipe, Encoding.UTF8))
                    {
                        var reply = reader.ReadLineAsync();
                        if (reply.Wait(1500) && reply.Result == "ACK")
                        {
                            Interlocked.Exchange(ref missingLogged, 0);
                            return true;
                        }
                    }
                    throw new IOException("overlay did not acknowledge display");
                }
            }
            catch (Exception ex)
            {
                if (Interlocked.Exchange(ref missingLogged, 1) == 0)
                    TraceLog.Write("[WukongGuard] overlay unavailable: " + ex);
                return false;
            }
        }
    }
}
