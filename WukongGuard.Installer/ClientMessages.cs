namespace WukongGuard.Installer;

internal static class ClientMessages
{
    // These are the original messages thrown by setup and session management.
    // Do not translate paths, OS error details or diagnostic log files.
    private static readonly Dictionary<string, string> English = new()
    {
        ["目录不正确：请选择包含 b1\\Binaries\\Win64 的 BlackMythWukong 文件夹。"] = "Select the BlackMythWukong folder containing b1\\Binaries\\Win64.",
        ["没有找到游戏：请先用卡片上的「选择目录」指定 BlackMythWukong 文件夹。"] = "Game not found. Click Browse and select the BlackMythWukong folder.",
        ["保护已停止。本局不会继续提醒；下次启用请先退出游戏。"] = "Protection stopped. Close the game before starting protection again.",
        ["本次保护已停止。需要时再次点击「启动保护」。"] = "Protection stopped. Click Start protection when you’re ready.",
        ["停止失败："] = "Could not stop protection. ",
        ["无法识别当前 Windows 用户。"] = "Could not identify the current Windows user.",
        ["组件目录仍不可写，请打开游戏配置中的诊断。"] = "Cannot write to the mod folder. Open Game settings and check Diagnostics.",
        ["无法找到当前 EXE。"] = "Cannot find the current EXE.",
        ["管理员准备进程未启动。"] = "Windows could not start setup as administrator.",
        ["组件准备失败，请打开游戏配置中的诊断查看日志。"] = "Setup failed. Open Game settings and check the logs under Diagnostics.",
        ["系统授权被取消。需要时点击「重试启动」。"] = "Permission request canceled. Click Retry to try again.",
        ["无法启动清理程序。"] = "Could not start cleanup.",
        ["游戏内提醒窗口尚未连接，请先启用保护并启动游戏。"] = "Start protection and launch the game to connect the overlay.",
        ["游戏内提醒窗口没有确认操作，请查看日志。"] = "The overlay did not respond. Check the logs.",
        ["程序缺少内置游戏组件。"] = "The bundled game module is missing.",
        ["请先选择游戏安装目录。"] = "Select the game folder first.",
        ["所选目录中未找到《黑神话：悟空》游戏程序。请选择 BlackMythWukong 文件夹。"] = "Game not found. Select the BlackMythWukong folder.",
        ["请先完全退出《黑神话：悟空》，然后重新安装。"] = "Close Black Myth: Wukong completely, then reinstall.",
        ["请先退出正在运行的提醒窗口，然后重新准备。"] = "Close the running alert window, then retry setup.",
        ["安装包目录结构无效。"] = "Invalid package layout.",
        ["安装包缺少文件："] = "Missing package file: ",
        ["安装包缺少 SHA256 文件清单。"] = "Missing SHA256 manifest.",
        ["安装包哈希清单格式错误。"] = "Invalid SHA256 manifest format.",
        ["安装包文件路径无效："] = "Invalid package path: ",
        ["安装包文件校验失败："] = "File verification failed: ",
        ["安装包文件清单不完整。"] = "Incomplete package manifest.",
        ["检测到其他 version.dll 或部分加载器文件。为避免覆盖其他 Mod，请先手动处理加载器冲突。"] = "Conflicting version.dll or incomplete loader. Resolve the conflict before continuing.",
        ["B1CSharpLoader 下载文件大小异常。"] = "Unexpected B1CSharpLoader file size.",
        ["B1CSharpLoader 官方文件 SHA256 校验失败。安装已停止。"] = "B1CSharpLoader SHA256 verification failed. Setup stopped.",
        ["B1CSharpLoader 官方文件结构无效。"] = "Invalid B1CSharpLoader package layout.",
        ["B1CSharpLoader 配置文件缺失，准备已停止。"] = "Missing B1CSharpLoader configuration. Setup stopped.",
        ["Windows 用户标识格式无效。"] = "Invalid Windows user ID.",
        ["无法设置后悔药组件目录权限。"] = "Could not set permissions on the RegretPill mod folder.",
        ["后悔药组件目录权限配置失败："] = "Failed to set mod folder permissions: ",
        ["游戏组件尚未准备完成。"] = "Game components are not ready.",
        ["请先完全退出游戏，再启用本次游戏。"] = "Close the game completely before starting protection.",
        ["游戏会话正在切换，请稍后重试。"] = "The game session is changing. Try again shortly.",
    };

    internal static string Display(string message)
    {
        if (Chinese || message.Length == 0) return message;
        if (English.TryGetValue(message, out var translated)) return translated;
        foreach (var (prefix, value) in English)
            if (prefix.EndsWith('：') && message.StartsWith(prefix, StringComparison.Ordinal))
                return value + Display(message[prefix.Length..]);
        return message;
    }
}
