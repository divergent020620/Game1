# Design

## Context

Sprint 1~3 已归档并奠定了纯 C# 无头内核（333 条测试全绿，1,000 场双流派 Bot 压测零崩溃零死循环）与 Godot 4.8 单向事件驱动灰盒 UI。Sprint 4 在此基础上向「第一幕完整可玩闭环」延伸，严格维持四层解耦架构与 `MapRng` / `DeckRng` / `AiRng` 三独立随机流隔离。

## Goals / Non-Goals

**Goals:**
- 完整录入第一幕 5 普通 + 2 精英 + 2 关底 Boss（清风道长、玄机子）双态配置与多阶段 AI 状态机。
- 实现确定性平面 DAG 地图生成器 `InkScrollMapGenerator`（100% 由 `MapRng` 驱动，必刷老王支线 1/3 节点）。
- 完整录入第一幕 6 个双态奇遇并实现 `EncounterResolver`。
- 实现 `RunState` / `RunController` 串联地图、战斗、战利品、奇遇、客栈（休整/散功/融通）、鬼市与关底 Boss 胜利结算。
- 升级灰盒 UI 展示 Boss 阶段/光环并新增灰盒大地图跑图场景 `RunGreybox.tscn`，全程不制作美术图片。

**Non-Goals:**
- 不实现磁盘 JSON 存档（`run_state.json` / `meta_save.json` 留待 Sprint 5，但 `RunState` 按节点快照模型设计）。
- 不实现第二/三幕内容与正式美术/Shader/音频。

## Decisions

### 1. 第一幕敌池与多阶段 Boss AI（`BossAiController`）
- **向后兼容数据扩展**：在 `EnemyModels.cs` 新增可选 `EnemyPhaseDefinition`（`phaseId`、`nextPhaseThresholdHpRatio`、`transitionAction`、`loopActions`）及 `EnemyIntentDefinition` 扩展字段（`selfStrength`、`cleanseDebuffs`、`resetPosture`、`thorns`、`enableAura`、`playerWeakTurns`、`playerDrawDelta`、`playerInsightDelta`、`randomHandCostMod`、`allyStrengthBuff`、`allyBlockBuff`、`immuneComboBonus`、`halveSelfInternalInjury`、`discardRandomHandOnHit`、`onNotStaggeredInjectWhisper`）。原有 Sprint 1/2 敌人 JSON 无需任何改动。
- **非中断转阶段规则**：当 Boss 气血跌破 `nextPhaseThresholdHpRatio`（50%）时，仅置位 `enemy.PendingPhaseShift = true`，绝不打断玩家当前回合；敌方回合轮到该 Boss 行动时若存活且未眩晕，先执行 `TransitionAction`、切换 `CurrentPhaseIndex` 并广播 `BossPhaseTransitionEvent` / `BossAuraChangedEvent`。
- **专属反制钩子**：
  - `boss_08_qingfeng`（千腕算盘客）：高窥真二阶段开启 `aura_balance_books`（玩家回合初经 `AiRng` 重算手牌临时费用 `TurnCostOverride` ∈ [0, 2]）；玩家发动 `AuditLedger()` 时立刻削减其 4 点定力并暂停 `aura_balance_books` 2 回合，发射 `BossSpecialHookTriggeredEvent`。
  - `boss_09_xuanjizi`（裂穹观星眼）：4 回合阳卦/阴卦循环，半血强化快攻段数 +1 与反震升至 6 层；打空 9 点定力触发「门户大开」时戳瞎独眼 2 回合（清除反震与星光凝视）并立刻回复玩家 +2 真气。

### 2. 水墨卷轴大地图生成器（`src/WenJianLu.Core/Map/`）
- 使用 `MapRng` 生成 13 层（Row 0~11 路径层 + Row 12 单一 Boss 节点，宽度 3~4 列）的平面无交叉 DAG。
- 规则约束：Row 0 全为普通战 `Combat`；Row 11 全为客栈 `Inn`；相邻层边不交叉（按列单调映射）；每个非 Boss 节点至少有 1 条出边、每个非起点节点至少有 1 条入边；不存在连续两个 `Elite` 或 `Inn`；中段（Row 3~8）必有至少 1 个 `Encounter` 节点携带 `SpecialTag = "LAOWANG_HAMMER"`。

### 3. 双态奇遇与局内完整闭环（`Encounters/` & `Run/`）
- `godot/Data/encounters_act1.json` 完整收录策划案第一幕 01~06 号奇遇，含 `normalText`、`corruptedText` 与多分支选项（支持 `condition`: `ALWAYS`、`INSIGHT_AT_LEAST_60`、`HAS_COMMONER_CARD`、`HAS_COMMONER_OR_INSIGHT_60`、`HAS_LAOWANG_FLAG_OR_COMMONER`）。
- `RunState` 为纯 C# 节点快照状态；`RunController` 暴露确定性命令边界（`StartNewRun`、`SelectMapNode`、`ChooseCardReward`、`SkipCardReward`、`ResolveEncounterOption`、`InnRest`、`InnRespecKungFu`、`InnFuseMartial`、`LeaveInn`、`BuyMarketCard`、`RemoveMarketCard`、`LeaveMarket`），并直接持有当前战斗的 `CombatEngine` 委托战斗内指令。

### 4. Headless Core 与 Presentation Layer 边界
- 新增不可变事件：`BossPhaseTransitionEvent`、`BossAuraChangedEvent`、`BossSpecialHookTriggeredEvent`。
- 灰盒 UI（`CombatGreyboxController`、`RunGreyboxController`）严禁直接改写 `RunState` 或 `CombatState`，所有交互单向通过 `CombatEventBridge` / `RunController` 驱动并在 `1280×720` 与 `1536×648` 通过无头布局校验。
