using RegretPill.Shared;

namespace WukongGuard.Installer;

// Desktop orchestration remains independent of the B1 loader implementation.
internal static class Installation
{
    internal const string ProductVersion = ProductInfo.Version;
    private static IRuntimeBackend Backend => RuntimeBackends.Get(GameCatalog.WukongId);
    internal static string? TryFindGameRoot() => Backend.TryFindGameRoot();
    internal static bool IsGameRoot(string path) => Backend.IsGameRoot(path);
    internal static bool NeedsPreparation(string root) => Backend.NeedsPreparation(root);
    internal static void VerifyPayload() => WukongRuntimeBackend.VerifyPayload();
    internal static Task InstallAsync(string root, Action<string> progress, string? sid = null) =>
        Backend.PrepareAsync(root, progress, sid);
    internal static void RepairSessionAccess(string root, string sid) => WukongRuntimeBackend.RepairSessionAccess(root, sid);
    internal static void Log(string message) => WukongRuntimeBackend.Log(message);
}
