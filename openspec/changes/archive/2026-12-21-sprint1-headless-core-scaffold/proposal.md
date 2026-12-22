# Proposal

## Why

《问剑录》处于从零建仓阶段，必须先建立可脱离 Godot 渲染与场景树运行的纯 C# 无头战斗内核（Headless Core）以及 Godot 4.8（.NET 10 / C#）工程骨架，才能为后续三段连招、定力破招、窥真双态与 Boss AI 状态机提供确定性模拟和自动化压测基座。本变更严格对应根目录 `武侠卡牌策划案.md` 第四部分「12 周垂直切片（MVP）开发里程碑」中的 **Sprint 1（第 1~2 周）：工程骨架与无头战斗内核**，以及第二部分「四层解耦架构」与第三部分「核心数据表 JSON Schema 规范」。

## What Changes

- 建立 `.sln` 多项目解决方案与 Godot 4.8（`Godot.NET.Sdk/4.8.0`、`net10.0`）工程骨架，严格隔离纯 C# 无头核心类库（`WenJianLu.Core`）、自动化测试项目（`WenJianLu.Core.Tests`）、命令行无头验证入口（`WenJianLu.HeadlessCli`）与 Godot 表现层宿主（`WenJianLu.Godot`）。
- 在 `WenJianLu.Core` 中实现数据配置加载器与分离的确定性随机数流（`MapRng`、`DeckRng`、`AiRng`），支持加载兼容策划案 `cards.json` 双态结构的初始 10 张「无名白板」牌库（粗浅拳脚×4、胡乱招架×4、猛扑×1、深呼吸×1）以及木桩敌人配置。
- 在 `WenJianLu.Core` 中实现无头战斗内核核心管线：`CombatEngine` 回合循环、五区牌库流转（抽牌堆 / 手牌 / 结算中 Limbo / 弃牌堆 / 消耗堆）、`ActionQueue` 原子指令队列、`EventBus` 领域事件总线、`EffectResolver` 基础效果解释器，以及不可变 `CombatEvent` 产出队列与确定性状态哈希。
- 在 `WenJianLu.Godot` 中提供最小主场景与 `CombatEvent` 消费桥接脚本，验证 Godot 4.8 C# 编译与无头启动零报错。
- 提供可执行的自动化单元测试与命令行木桩战回放，验证“10 张无名白板牌打完至少 3 回合木桩战 + 相同种子与输入序列 100% 确定性复现”。

### Out of Scope（本期明确不做）

- **Sprint 2 特色机制**：三段连招状态机（`ComboTracker`）、四象破招与定力「门户大开」（`PostureParryResolver`）、窥真值 60 线双态实时切换（`InsightService`）、工钱账本【核对账目】与污染牌体系（仅在数据模型与管线预留扩展位，不实现业务规则）。
- **Sprint 3+ 玩法内容**：青城剑脉/凡人市井 48 卡全量录入、丹田内功槽与临阵突破/散功、独立绝学槽与客栈武学融通、第一幕敌池与 Boss 多阶段 AI 状态机、水墨卷轴大地图、双态奇遇、局外奇经八脉与藏经阁。
- **美术与正式 UI 演出**：正式手牌拖拽动画、水墨/克系双态 Shader、Spine 骨骼动画、FMOD/Wwise 音频接入与 `run_state.json` / `meta_save.json` 完整局内外持久化。

## Capabilities

### New Capabilities

- `headless-combat-core`: 纯 C# 无头战斗内核能力，覆盖战斗回合生命周期、牌区不变量与 Limbo 结算流转、`ActionQueue` / `EventBus` / `EffectResolver` 确定性管线、不可变 `CombatEvent` 队列及状态哈希校验。
- `data-config-and-rng`: 静态 JSON 数据配置加载与 Schema 校验能力（含双态卡牌数据结构骨架、10 张无名白板牌、木桩敌人配置）以及独立种子流（`MapRng` / `DeckRng` / `AiRng`）与可复现 Fisher-Yates 洗牌能力。
- `godot-project-scaffold`: Godot 4.8（.NET 10 / C#）工程与解决方案脚手架能力，保障 `WenJianLu.Core` 零引擎依赖、Godot 表现层通过 `CombatEvent` 队列单向消费内核事件，并支持 `dotnet build` / `dotnet test` 与 Godot `--headless` 冒烟验证。

### Modified Capabilities

<!-- 无既有规范修改 -->

## Impact

- **新增目录与工程文件**：根目录解决方案文件（`WenJianLu.sln`）、`src/WenJianLu.Core/`、`src/WenJianLu.HeadlessCli/`、`tests/WenJianLu.Core.Tests/`、`game/`（或根目录 Godot 4.8 `project.godot` 与 `WenJianLu.Godot.csproj`）、`data/`（初始 JSON 静态配置表）。
- **工具链依赖**：基于本机已验证的 `.NET 10 SDK (10.0.405)` 与 `Godot 4.8.stable.mono`（C#）；`WenJianLu.Core` 仅使用 .NET 标准库（`System.Text.Json` 等），零 Godot 程序集引用；测试框架使用 xUnit。
- **后续演进契约**：Sprint 2~6 的六大玩法子系统将直接通过 `EventBus`、`ActionQueue`、`EffectResolver` 扩展点与 `CombatEvent` 契约接入，无需重写内核或破坏四层解耦边界。
