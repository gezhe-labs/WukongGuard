# 多游戏接入：0.6.0-dev2

开发版已整合 GitHub `ui-ux-overhaul` 的 `1070cc8` 提交（共同基线 `5045cd3`）。保留深色托盘、主次及停止按钮、清空记录确认、托盘事件偏好、覆盖层淡入淡出与倒计时条；覆盖层同时保留 gameId/sessionId、显式提醒类别、模拟记录隔离和许可撤销退出。连接过程中也可停止保护。UI 使用流程见 [界面说明](launcher-ui.md)。

这次改动先建立多游戏底座，并准备影之刃零的开发探针。悟空仍通过 B1CSharpLoader 读取状态；影之刃零尚未取得可验证的 PC 运行时，没有安装入口、真实任务字段或已验证提醒规则。开发版不替代已发布的 0.5.0-rc5 实机验证结论。

## 已完成的拆分

```mermaid
flowchart LR
    B1[悟空：B1CSharpLoader] --> WA[悟空 GameStateAdapter]
    WA --> WE[原有悟空规则引擎]
    UE[候选 UE4SS 探针] --> FB[会话文件桥]
    FB --> PH[ProbeHost：状态校验]
    PH --> CE[通用规则引擎]
    WE --> OV[按游戏和会话隔离的覆盖层]
    CE --> OV
```

| 层 | 代码入口 | 当前作用 |
| --- | --- | --- |
| 游戏定义 | `Shared/GameCatalog.cs` | 稳定 gameId、名称、Steam App ID、后端与验证状态。影之刃零可执行文件和安装位置留空。 |
| 运行时后端 | `WukongGuard.Installer/RuntimeBackends.cs` | `IRuntimeBackend` 隔离检测与安装；`WukongRuntimeBackend.cs` 收纳 B1 专属实现。未验证后端拒绝安装。 |
| 通用核心 | `RegretPill.Core` | 状态协议、输入校验、能力要求、条件判断、完成状态抑制和规则去重；不引用游戏程序集。 |
| 开发宿主 | `RegretPill.ProbeHost` | 接收探针快照、记录决策、离线回放；不安装加载器、不启动游戏。 |
| UE 候选探针 | `runtime/ue4ss/RegretPillProbe/scripts` | Lua 通用采样骨架，默认关闭；游戏对象读取和文件写入分离。 |
| 游戏资料 | `games/phantom-blade-zero` | 清单与空规则包；真实规则数量为 0。 |
| 模拟资料 | `fixtures` | 明确标记 synthetic 的演示数据，验证未知→未完成→已完成流程。 |

悟空的具体字段映射和原有规则引擎保留，以限制迁移风险。现在共用的是游戏目录、配置路径、会话协议和覆盖层。后续拿到第二款游戏的真实字段后，再决定是否把悟空规则迁入通用引擎，避免现在猜测一个过大的游戏状态模型。

## 配置和会话隔离

新开发版使用以下目录：

```text
%LOCALAPPDATA%/RegretPill/
  app-settings.json                       # 收起到托盘等应用偏好
  games/
    black-myth-wukong/
      settings.json
      history.jsonl
      active-session.txt
      runtime-status.txt
      diagnostics/
    phantom-blade-zero/
      settings.json
      sessions/<sessionId>/
        inbox/
        ue4ss-session.lua
        ack.txt
        heartbeat.txt
        trace.jsonl
```

启动器首次启动会迁移旧 `%LOCALAPPDATA%/WukongGuard` 下的悟空配置、记录和已知日志，保留旧文件；已有新配置优先。迁移标记避免用户清空记录后又导入旧记录。旧设置中的 `SkipCloseToTrayPrompt` 单独迁入应用偏好。某游戏的清空记录、导出诊断和卸载配置不会处理另一游戏的目录。

每次启用生成新的 sessionId。许可文件包含 `armed`、gameId、sessionId 三行，宿主持续刷新，30 秒无心跳失效。覆盖层管道名称和所有消息都绑定 gameId/sessionId，过期或被替换的会话拒绝消息并关闭；旧清理进程不能撤销新许可。覆盖层可显式绑定游戏 PID，避免将另一游戏窗口当作当前游戏。

0.6 的 Mod、覆盖层和启动器必须成套构建。旧 0.5 的单行许可和全局管道与新协议不互通，不应混用 DLL、EXE 或 ZIP。

## 状态与规则约束

协议 v1 使用 UTF-8 JSON，每帧最多 64 KiB。关键字段是 gameId、sessionId、递增 sequence、UTC observedAtUtc、gameBuild、adapterVersion、phase、capabilities、facts 和 events；可选 region、position、saveId、playthroughId。位置必须注明厘米或米。

`facts` 中每个字段包含 availability（unknown/unavailable/known）、value 和 scope（session/save/playthrough）。未知或不可用时 value 必须为空；未知完成状态不能当作“尚未完成”。周目条件要求同一帧存在 saveId 与 playthroughId，且字段作用域匹配。规则不会把上一存档、上一周目或不同作用域的值补到当前帧。

宿主先检查协议、游戏、会话、顺序与时间，再交给引擎。实时候选输入晚于 5 秒、来自未来超过 2 秒或时间倒退都会被拒绝。离线回放使用记录中的时间作为时钟，不写真实配置和历史。

规则包声明 schemaVersion、gameId、version、supportedBuilds。每条规则独立声明启用状态、candidate/fixture/verified 验证级别、missable/hidden_area 类别、所需能力、前置条件、完成抑制条件、地点或事件和四级提示。verified 规则必须列出实测游戏版本；不匹配的版本停止触发。candidate 需要明确开启，fixture 仅接受模拟帧；verified 拒绝模拟帧。

决策会记录 `not_playing`、`missing_capability`、`suppression_unknown`、`already_completed`、`unsupported_build` 等原因。去重包含游戏、会话、存档、周目和规则；地点规则可声明离开后重新触发。覆盖层发送失败可取消这次去重，以便后续重试。模拟提醒使用 preview 类别，不写入正式提醒记录。

## 现在如何验证

需要 .NET 8 SDK；只安装 .NET Runtime 无法构建。`tools/dev-env.ps1` 优先使用仓库已有的本地 SDK，再使用系统 SDK。以下命令均从仓库根目录执行：

```powershell
. ./tools/dev-env.ps1
$taskDotnet = Get-RegretPillDotnet (Get-Location).Path
./tools/verify.ps1
```

`verify.ps1` 顺序执行通用核心检查、悟空原有规则检查、ProbeHost 构建、离线回放和独立文件桥会话验证。结果写入忽略的 `.artifacts`。此流程不需要游戏安装，也不会安装 Mod。Lua 测试额外需要 Python 和 `lupa`，可指定解释器：

```powershell
./tools/verify.ps1 -Python 'C:/path/to/python.exe'
```

Lua 测试执行实际探针脚本，UE4SS 和游戏对象由测试替身提供。它验证线程分工、Unicode、失败时的未知状态、128 帧背压、撤销许可和心跳超时，不能证明 UE4SS 已能加载影之刃零。

覆盖层构建后可运行 `./tools/test-overlay-session.ps1` 验证消息隔离，运行 `./tools/test-probe-session.ps1 -WithOverlay` 验证 C# 宿主到覆盖层的确认回复与模拟记录隔离。焦点测试另用覆盖层的 `--smoke-input`，需要能访问前台窗口的 Windows 桌面。

单独回放模拟数据：

```powershell
& $taskDotnet run --project RegretPill.ProbeHost -- replay `
  --game-id phantom-blade-zero --input fixtures/ue4ss-demo.jsonl `
  --rules fixtures/ue4ss-demo.rules.json --output .artifacts/replay.jsonl
```

预期三帧依次是 `suppression_unknown`、`matched`、`already_completed`，只产生一次模拟提醒。回放摘要中的 `realGameValidated` 始终为 false。

验证实时文件桥：在一个终端启用独立开发宿主，在另一个终端发送模拟帧。`--data-root` 建议使用测试目录。

```powershell
& $taskDotnet run --project RegretPill.ProbeHost -- listen `
  --game-id phantom-blade-zero --allow-unverified `
  --data-root .artifacts/probe-profile --rules fixtures/ue4ss-demo.rules.json

# 另一个终端，同样加载 dev-env.ps1 并定义 $taskDotnet
& $taskDotnet run --project RegretPill.ProbeHost -- emit-fixture `
  --game-id phantom-blade-zero --data-root .artifacts/probe-profile
```

Ctrl+C 或期限结束撤销本次许可。宿主打印生成的 Lua 会话配置和 trace 路径。文件桥使用先写 `.tmp` 再重命名的方式提交，每次最多处理 64 帧，最多保留 128 帧待消费；未提交文件不被读取。

如需观察模拟覆盖层，先构建 `WukongGuard.Overlay`，将宿主命令加上 `--overlay`，再在另一个终端手动运行覆盖层：

```powershell
& $taskDotnet WukongGuard.Overlay/bin/Release/net8.0-windows/WukongGuard.Overlay.dll `
  --game-id phantom-blade-zero --data-root .artifacts/probe-profile --managed-session
```

开发宿主不自动打开覆盖层。覆盖层只能在已有有效许可下运行；没有真实游戏 PID 时，此模式仅用于被动提示预览，游戏前台快捷键需要后续实机绑定。

## 拿到游戏后需要补的工作

1. **确认启动入口。** 记录实际 PC 可执行文件、发行平台、引擎版本、构建标识和加载器兼容性。UE4SS 是候选方案；加载失败时应更换后端，通用协议和规则层可以继续使用。
2. **先验证最小采样。** 手工部署开发探针，检查角色对象、地图与位置的真实读取方式。只有实测有效的方法才写入该游戏的 adapter。当前 collector 仅尝试通用 Unreal 反射，phase 始终 unknown，不具备任务、背包或周目能力。
3. **建立字段字典。** 对每个语义字段记录原始对象/属性、返回类型、单位、作用域、游戏版本和采样证据。分开记录“读取失败”“字段不存在”和真实 false；不要猜测任务 ID、枚举或偏移。
4. **建立语义适配器。** 将真实地图、任务、背包、存档与周目转换为协议；在切换存档、读档、死亡、菜单、加载和新周目时验证身份及能力变化。
5. **逐条验收内容。** 采集未完成会提醒、已完成不提醒、未知不提醒、离开重进、存档/周目切换与版本不匹配的记录，再把规则从 candidate 改为 verified。
6. **最后接安装和启动器。** 给已验证后端实现检测、准备、修复、停用与卸载，并接入游戏配置卡片。当前影之刃零卡片只显示适配准备状态。

UE4SS 脚本依据官方 API 的线程分工设计：[LoopAsync](https://docs.ue4ss.com/lua-api/global-functions/loopasync.html)、[ExecuteInGameThread](https://docs.ue4ss.com/lua-api/global-functions/executeingamethread.html)、[UObject](https://docs.ue4ss.com/lua-api/classes/uobject.html)。这些 API 文档并不构成具体游戏的兼容性证明。

## 本次验证记录（2026-10-06）

- 通用核心 55 项检查、悟空原有规则 85 项回归、Lua 探针 13 项模拟检查通过。
- 模拟实时文件桥三帧通过，C# 宿主到覆盖层收到 ACK；未知完成状态保持静默、未完成提醒、已完成抑制，宿主和覆盖层结束后许可被清理。
- 覆盖层跨游戏、跨会话消息拒绝，模拟提醒不写历史，类别无需依赖规则 ID 前缀，撤销许可后退出。
- Mod、覆盖层、ProbeHost 和启动器编译通过；生成 0.6.0-dev1 单文件 EXE，并在惰性模拟游戏目录完成载荷校验、配置备份、启停、界面与卸载检查。
- 启动器默认、紧凑、125% 和 150% 布局检查通过。桌面覆盖层测试通过窗口不激活、鼠标穿透、10 秒自动关闭和前台焦点保持（340 次采样）。初次沙箱测试无法读取前台窗口，随后在可访问桌面的环境完成测试。

以上未运行真实悟空或影之刃零，不增加已验证游戏规则数量，也不代替 Xbox 手柄在游戏内的验收。

### UI 整合验证：0.6.0-dev2

合并 `1070cc8` 后重跑 55 项通用核心、85 项悟空规则和 13 项 Lua 模拟检查，全部通过。实时文件桥、C# 宿主到覆盖层、跨游戏/会话拒绝和模拟历史隔离通过。新增桌面检查确认连续提醒在淡入的首帧进入队列，撤销会话取消动画，整个倒计时不抢焦点（339 次采样）。

完整 dev2 EXE 通过载荷校验、模拟安装、配置备份、启停、界面和卸载检查；默认、紧凑、125%/150% 界面检查通过，连接中可停止保护，清空记录首次点击和超时均保留记录，再次确认才清空。本地 UI 构建脚本也已用完整真实载荷验证。整合使用三方比较，本机修改的原始备份保留在 `.artifacts/ui-integration-20261006-141852/before`。
