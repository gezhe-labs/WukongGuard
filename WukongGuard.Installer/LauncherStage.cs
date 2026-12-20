namespace WukongGuard.Installer;

internal enum LauncherStage { Idle, Preparing, Ready, Connecting, Running, RuntimeIssue, Failed, GameEnded, GameAlreadyRunning }

internal sealed record StagePresentation(string Heading, string Button, string Guidance, bool Enabled, bool Primary, Color Color)
{
    internal static StagePresentation For(LauncherStage stage) => stage switch
    {
        LauncherStage.Preparing => new(T("正在准备保护", "Preparing protection"), T("正在准备…", "Preparing…"),
            T("正在检查游戏目录并准备组件；首次使用可能需要系统授权。", "Checking your game folder and setting up files. Windows may ask for permission."), false, false, UiStyle.Accent),
        LauncherStage.Ready => new(T("已就绪，等待游戏启动", "Ready · Waiting for the game"), T("取消待命", "Cancel standby"),
            T("已就绪。现在从 Steam 启动游戏，后悔药会自动连接。", "Start the game from Steam. RegretPill will connect automatically."), true, false, UiStyle.Accent),
        LauncherStage.Connecting => new(T("正在连接游戏", "Connecting to the game"), T("连接中…", "Connecting…"),
            T("已检测到游戏，正在确认实时读取状态。", "Game detected. Checking the connection."), false, false, UiStyle.Accent),
        LauncherStage.Running => new(T("实时读取正常", "Connected"), T("停止保护", "Stop protection"),
            T("保护运行中；符合触发条件时才会显示提醒。", "Protection is active. Alerts appear when you reach a trigger location."), true, false, UiStyle.Success),
        LauncherStage.RuntimeIssue => new(T("实时读取需检查", "Check connection"), T("查看诊断", "Diagnostics"),
            T("游戏已运行，但尚未确认实时读取；提醒可能无法触发。", "Live data is unavailable. Some alerts may not appear."), true, false, UiStyle.Error),
        LauncherStage.Failed => new(T("启动未完成", "Setup incomplete"), T("重试启动", "Retry"),
            T("请检查游戏目录或打开诊断，修复后重试。", "Check your game folder or open Diagnostics, then try again."), true, true, UiStyle.Error),
        LauncherStage.GameEnded => new(T("本次游戏已结束", "Game closed"), T("重新启动", "Start again"),
            T("本次保护已结束；再次进入游戏前请重新启动。", "Protection has ended. Start it again before your next session."), true, true, UiStyle.Muted),
        LauncherStage.GameAlreadyRunning => new(T("游戏已经运行", "Game already running"), T("等待游戏退出", "Waiting for game to close"),
            T("请先退出游戏，再点击启动保护；保护组件需要在游戏启动前加载。", "Close the game, then click Start protection before launching it again."), false, false, UiStyle.Error),
        _ => new(T("保护尚未启动", "Protection is off"), T("启动保护", "Start protection"), T("先点这里，再由你从 Steam 启动游戏。", "Click here first, then launch the game from Steam."), true, true, UiStyle.Muted)
    };
}
