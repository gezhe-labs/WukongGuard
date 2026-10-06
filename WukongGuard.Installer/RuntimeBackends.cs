using RegretPill.Shared;

namespace WukongGuard.Installer;

internal interface IRuntimeBackend
{
    GameDefinition Game { get; }
    string? TryFindGameRoot();
    bool IsGameRoot(string root);
    bool NeedsPreparation(string root);
    Task PrepareAsync(string root, Action<string> progress, string? sid);
}

internal sealed class B1RuntimeBackend : IRuntimeBackend
{
    public GameDefinition Game => GameCatalog.Wukong;
    public string? TryFindGameRoot() => WukongRuntimeBackend.TryFindGameRoot();
    public bool IsGameRoot(string root) => WukongRuntimeBackend.IsGameRoot(root);
    public bool NeedsPreparation(string root) => WukongRuntimeBackend.NeedsPreparation(root);
    public Task PrepareAsync(string root, Action<string> progress, string? sid) => WukongRuntimeBackend.InstallAsync(root, progress, sid);
}

internal static class RuntimeBackends
{
    private static readonly IRuntimeBackend Wukong = new B1RuntimeBackend();
    internal static IRuntimeBackend Get(string gameId) => gameId == GameCatalog.WukongId ? Wukong
        : throw new NotSupportedException(GameCatalog.Get(gameId).Name + "尚未完成实机适配，暂不能启动保护。");
}
