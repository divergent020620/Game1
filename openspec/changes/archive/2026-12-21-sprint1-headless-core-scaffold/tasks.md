# Tasks

## 1. 解决方案与工程骨架搭建

- [x] 1.1 创建根解决方案 `WenJianLu.sln`、基础 `.gitignore` 以及纯 C# 项目 `src/WenJianLu.Core/WenJianLu.Core.csproj`、`src/WenJianLu.HeadlessCli/WenJianLu.HeadlessCli.csproj` 和 `tests/WenJianLu.Core.Tests/WenJianLu.Core.Tests.csproj`（均目标 `net10.0`，`WenJianLu.Core` 零 Godot 引用），运行 `dotnet build WenJianLu.sln` 验证初始编译退出码为 0。
- [x] 1.2 创建 `godot/project.godot` 与 `godot/WenJianLu.Godot.csproj`（`Godot.NET.Sdk/4.8.0`、`net10.0`，项目引用 `..\src\WenJianLu.Core\WenJianLu.Core.csproj`）并加入 `WenJianLu.sln`，运行 `dotnet build godot/WenJianLu.Godot.csproj` 验证 Godot C# 宿主工程编译退出码为 0。

## 2. 独立确定性随机流与静态 JSON 配置层

- [x] 2.1 在 `WenJianLu.Core` 实现基于 `SplitMix64` + `Xoshiro256**` 的 `DeterministicRng`、三独立流上下文 `RngContext`（`MapRng` / `DeckRng` / `AiRng`）及 Fisher-Yates 洗牌算法，并在 `WenJianLu.Core.Tests` 补充流隔离测试、同种子复现测试与 4 牌 24,000 次洗牌卡方均匀性测试（χ² < 41.6），运行 `dotnet test` 确认全部通过。
- [x] 2.2 编写单一数据源静态配置 `godot/Data/cards_starter.json`（兼容双态 Schema 骨架及 10 张无名白板牌：粗浅拳脚×4、胡乱招架×4、猛扑×1、深呼吸×1）与 `godot/Data/enemies_dummy.json`（青城试剑木桩，气血 45 / 定力 6 / 3 步循环意图），在 `WenJianLu.Core` 实现强类型数据模型与 `JsonDataLoader` 严格校验器，并在 `WenJianLu.Core.Tests` 验证正常加载、初始 10 牌构筑、重复 ID 与非法操作码快速失败，运行 `dotnet test` 通过。

## 3. 无头战斗内核与确定性结算管线

- [x] 3.1 在 `WenJianLu.Core` 实现不可变 `CombatEvent` 契约体系（含单调递增序号与 12 类核心事件 record）与同步 `CombatEventBus`，并在 `WenJianLu.Core.Tests` 验证事件订阅顺序、序号单调性与注销隔离，`dotnet test` 通过。
- [x] 3.2 在 `WenJianLu.Core` 实现五区牌库管理器 `DeckZoneManager`（`DrawPile` / `Hand` / `Limbo` / `DiscardPile` / `ExhaustPile`）、手牌上限 10 爆牌弃置与空抽牌堆自动洗牌逻辑，并在 `WenJianLu.Core.Tests` 编写 Limbo 防止自抽测试、爆牌测试与牌区唯一性守恒测试，`dotnet test` 通过。
- [x] 3.3 在 `WenJianLu.Core/Actions/` 实现双端 `ActionQueue`（记录每条动作 `TriggerDepth`，支持队尾入队、队首插队，并同时强制 `MaxTriggerDepth=16` 与 `MaxActionsPerResolution=128` 双重熔断：超限时拒绝入队、清空剩余衍生动作且直接记录 `TriggerDepthCapReachedEvent` 不回灌总线）与操作码分发式 `EffectResolver`（`DEAL_DAMAGE`、`GAIN_BLOCK`、`DRAW_CARDS`），并在 `WenJianLu.Core.Tests` 验证先扣架势再扣气血、指令按序结算、深度熔断与总动作预算熔断且告警不二次触发，`dotnet test` 通过。
- [x] 3.4 在 `WenJianLu.Core` 实现 `CombatEngine`（`StartCombat`、`PlayCard`、`EndPlayerTurn`、胜负判定与非法出牌无副作用拒绝）与规范状态哈希 `CombatStateHasher`，并在 `WenJianLu.Core.Tests` 完成 10 张无名白板牌 3 回合木桩战测试、同种子同指令双跑事件流与状态哈希完全一致测试，以及 10,000 次随机合法操作 Bot 牌区不变量压测，`dotnet test` 全量通过。

## 4. 无头 CLI 回放与 Godot 4.8 表现层最小桥接

- [x] 4.1 实现 `src/WenJianLu.HeadlessCli` 命令行入口（支持 `--seed <ulong>` 与 `--turns <int>`，读取 `godot/Data/` 静态表执行 10 张无名白板牌 3 回合木桩战并打印逐回合事件摘要与最终状态哈希），运行 `dotnet run --project src/WenJianLu.HeadlessCli -- --seed 202601 --turns 3` 两次确认退出码为 0 且输出状态哈希完全一致。
- [x] 4.2 创建 `godot/Scenes/Main.tscn`、`godot/Scripts/Main.cs` 与 `godot/Scripts/CombatEventBridge.cs`（`public partial class`），在 Godot 中读取 `res://Data/` JSON 文本并单向消费 `WenJianLu.Core` 返回的 `CombatEvent` 批次输出摘要日志，严禁直接修改内核规则状态；运行 `dotnet build godot/WenJianLu.Godot.csproj` 确认零错误。

## 5. 全链路集成验收

- [x] 5.1 执行根目录 `dotnet build WenJianLu.sln`、`dotnet test WenJianLu.sln`、核验 `WenJianLu.Core.csproj` 零 Godot 引用，并运行 `Godot_v4.8-stable_mono_win64_console.exe --headless --path godot --quit-after 120`（以及 `python` 场景路径检查脚本如可用）确认退出码为 0、输出包含主场景桥接完成标记且控制台日志无 `ERROR:` 或 `SCRIPT ERROR`。

## Workflow follow-up

- 验收通过后按 OpenSpec 流程同步/归档本变更，并开启 Sprint 2（三段连招、四象破招与定力、窥真 60 线双态切换与工钱账本）。
