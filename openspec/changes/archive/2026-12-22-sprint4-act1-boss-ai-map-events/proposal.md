# Proposal

## Why

Sprint 1~3 已完成纯 C# 无头战斗内核、四大核心特色机制、双流派 48 卡、7 本双态内功与独立绝学槽的 1,000 场压测验证，但当前仍仅停留在单场战斗验证阶段，尚未形成完整的第一幕关卡内容与局内爬塔闭环。本变更严格对应根目录 `武侠卡牌策划案.md` 第四部分「12 周垂直切片（MVP）开发里程碑」中的 **Sprint 4（第 7~8 周）：第一幕敌池、双 Boss AI 与大地图奇遇**，目标是在纯逻辑内核与灰盒界面下完整跑通一局「破庙出发 → 选路战斗/奇遇/客栈/鬼市 → 击败第一幕关底 Boss（清风道长 / 玄机子）」的闭环体验。

## What Changes

- **第一幕完整 9 种敌池与双 Boss 多阶段 AI 状态机**：新增 `godot/Data/enemies_act1.json`（5 普通 + 2 精英 + 清风道长 / 玄机子双随机 Boss），在 `WenJianLu.Core` 新增 `BossAiController` 支持半血非中断转阶段（`PendingPhaseShift`）、高窥真光环（清风道长【平账】0~2 费浮动、玄机子【星光凝视】）以及【工钱账本】震碎算盘 -4 定力、破定力戳瞎独眼 +2 真气等专属钩子。
- **水墨卷轴大地图生成器（`InkScrollMapGenerator`）**：基于独立随机流 `MapRng` 生成 13 层无交叉平面 DAG 舆图（普通战 / 精英 / 奇遇 / 客栈 / 鬼市 / 关底 Boss），保证无死路、无孤岛、Boss 前必有客栈休整，且第一幕中段必刷带 `LAOWANG_HAMMER`（铁锤暗印）标记的奇遇节点。
- **第一幕 6 个双态奇遇事件**：新增 `godot/Data/encounters_act1.json`（含老王支线 1/3《后山塌方工棚》、山道茶棚、破亭重伤剑客、松林授业师兄、鬼市黑心典当行、道观墙缝旧欠条），按窥真 60 线切换表里双文本与高窥真/市井/账本专属选项。
- **第一幕完整局内循环（`RunState` / `RunController`）与 CLI 复现**：实现节点快照式局内状态机（选路 → 战斗与战利品三选一 → 双态奇遇 → 客栈休整/散功/武学融通 → 鬼市买牌/删牌 → 击败第一幕 Boss 结算胜利），在 `WenJianLu.HeadlessCli` 新增 `--scenario sprint4-run` 确定性全流程跑图复现。
- **Godot 4.8 灰盒跑图与 Boss UI 升级**：严格保持灰盒 Control 布局（严禁现阶段生图/美术制作），在战斗灰盒展示 Boss 阶段/光环与清风/玄机子演示入口，并新增 `RunGreybox.tscn` 完整交互跑通第一幕大地图、战斗、奇遇、客栈与鬼市。

### Out of Scope（本期明确不做）

- **第二、三幕敌池、奇遇与真结局隐藏 Boss**（留作正式版扩展）。
- **Sprint 5 内容**：破庙败退结算、奇经八脉前 4 脉养成树、藏经阁 12 点悟性配装与 `run_state.json`/`meta_save.json` 磁盘持久化。
- **Sprint 5~6 视听与正式美术**：宣纸水墨立绘（后期优先结合本机 RTX 4090 + Flux 生成单张基础图）、窥真渗血 Shader 与 FMOD 音轨。

## Capabilities

### New Capabilities

- `act1-enemies-and-boss-ai`: 第一幕 9 种双态敌人配置与清风道长 / 玄机子双 Boss 多阶段 AI 状态机、光环与工钱账本/破招反制钩子。
- `ink-scroll-map-and-run-loop`: 基于 `MapRng` 的水墨卷轴平面 DAG 舆图生成器与第一幕完整局内爬塔状态机（战斗、奖励、奇遇、客栈、鬼市、Boss 胜利）。
- `act1-dual-state-encounters`: 第一幕 6 个双态奇遇配置与分支解析器（含老王支线 1/3 必刷保底与表里双文本/特权选项）。

### Modified Capabilities

- `greybox-combat-ui`: 扩展灰盒界面展示 Boss 阶段/光环状态与第一幕 Boss 试玩入口，并新增灰盒大地图跑图界面 `RunGreybox.tscn` 在双分辨率下验证零越界。

## Impact

- **Data Layer**：新增 `godot/Data/enemies_act1.json`、`godot/Data/encounters_act1.json`，保留 `enemies_dummy.json` 与 `enemies_sprint2.json` 零改动。
- **Headless Core**：扩展 `EnemyModels.cs`、`JsonDataLoader.cs`、`CombatEvent.cs`、`CombatState.cs`、`CombatEngine.cs`、`CombatStateHasher.cs`；新增 `BossAiController.cs`、`Map/`、`Encounters/`、`Run/` 模块；严守零 Godot 引用。
- **Presentation Layer**：扩展 `CombatEventBridge.cs`、`CombatGreyboxController.cs`，新增 `RunGreybox.tscn`、`RunGreyboxController.cs` 与多分辨率无头布局校验脚本。
