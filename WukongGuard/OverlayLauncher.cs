using System;
using System.Diagnostics;
using System.IO;
using RegretPill.Shared;

namespace WukongGuard
{
    internal static class OverlayLauncher
    {
        internal static void EnsureRunning()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                    "CSharpLoader", "Mods", "WukongGuard", "Overlay", "WukongGuard.Overlay.exe");
                if (!File.Exists(path))
                {
                    TraceLog.Write("[WukongGuard] packaged overlay not found; start it separately for development");
                    return;
                }
                if (Mod.LauncherLease == null) return;
                var arguments = "--exit-with-game --managed-session --game-id " + GameCatalog.WukongId
                    + " --session-id " + Mod.LauncherLease.SessionId + " --game-pid " + Process.GetCurrentProcess().Id;
                var start = new ProcessStartInfo(path, arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    WorkingDirectory = Path.GetDirectoryName(path)
                };
                var bundledRuntime = Path.Combine(Path.GetDirectoryName(path), "Runtime");
                if (File.Exists(Path.Combine(bundledRuntime, "dotnet.exe")))
                    start.EnvironmentVariables["DOTNET_ROOT"] = bundledRuntime;
                Process.Start(start);
                TraceLog.Write("[WukongGuard] packaged overlay launch requested");
            }
            catch (Exception ex)
            {
                TraceLog.Write("[WukongGuard] packaged overlay launch failed: " + ex);
            }
        }
    }
}
