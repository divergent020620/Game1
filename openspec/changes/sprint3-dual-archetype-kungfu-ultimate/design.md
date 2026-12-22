# Design

## Context

Sprint 1 与 Sprint 2 已归档并奠定完整无头内核与灰盒战斗 UI 基座（229 条测试全绿，CLI 与 Godot 4.8 无头状态哈希逐字节一致）。本设计实现 `proposal.md` 界定的 **Sprint 3（双流派 48 卡全量录入、丹田主副内功与临阵突破/散功继承、1 号独立绝学槽与客栈武学融通、1,000 局双流派无头 Bot 压测及灰盒 UI 升级）**，并在架构上充分拆解出零冲突并行模块，最大化发挥多路 `claudeAgent`（常规 `deepseek-v4.1-flash[1M]`）与主协调 Agent（Godot 前端 UI）的并发吞吐。

## Goals / Non-Goals

**Goals:**
- 全量录入青城剑脉 24 卡 + 凡人市井 24 卡双态 JSON，所有特例逻辑统一收敛至数据驱动原子操作码 + 少量可测试自定义 Handler，避免每张卡硬编码分支。
- 落地 `KungFuManager`（7 本双态内功、主副修衰减、EventBus 临阵突破插队、散功降窥真与 `PermanentTraits` 永久继承）、`UltimateSlotModule`（1 号独立绝学槽）与 `MartialFusionService`（客栈去魅融通）。
- 落地 `CombatBotRunner` 跑通 1,000 场双流派确定性无头模拟，确保零崩溃、零死循环与牌区不变量守恒。
- 同步升级 Godot 4.8 灰盒 UI 展示内功槽、绝学槽按钮、欠账层数与双流派切换，保持双分辨率零越界。

**Non-Goals:**
- 不实现第一幕完整 9 敌/双 Boss AI 状态机、大地图生成与奇遇事件（留待 Sprint 4）。
- 不实现破庙局外奇经八脉与 JSON 文件落盘存档（留待 Sprint 5；`PermanentTraits` 先以纯内存领域模型和可序列化结构就位）。

## Decisions

### 1. 48 卡数据表组织与扩展操作码
- **分流派静态表 + 统一合并加载**：
  - 保留 `godot/Data/cards_starter.json` 与 `cards_sprint2.json` 零改动，确保 Sprint 1 & 2 全部 229 条测试 100% 零回归。
  - 新增 `godot/Data/cards_qingcheng.json`（青城剑脉完整 24 卡 + 样本构筑牌表）与 `godot/Data/cards_commoner.json`（凡人市井完整 24 卡 + 样本构筑牌表），均复用统一 `cards.v1.json` 双态 Schema；`JsonDataLoader` 新增 `MergeCardCatalogs(params CardCatalog[] catalogs)` 支持多表合并（保留相同 ID 幂等去重或冲突校验）。
- **Sprint 3 扩展原子操作码**（全部纳入 `JsonDataLoader` 白名单与 `EffectResolver` 分发表）：
  - `APPLY_DEBT` / `DOUBLE_DEBT` / `CONSUME_DEBT_DAMAGE`（支持全清或半清 `ratioPercent: 50`、每层增伤、每层回血、每 N 层削定力或返还真气）；
  - `DEAL_DAMAGE` 扩展支持 `target: "ALL_ENEMIES"` / `"RANDOM_ENEMY"`、按手牌数/污染数/欠账数/出牌数/受击次数动态加成（`scaleBy`: `"HAND_COUNT"` / `"POLLUTION_IN_HAND"` / `"TARGET_DEBT"` / `"CARDS_PLAYED_THIS_TURN"` / `"DAMAGE_TAKEN_COUNT"` / `"BURNED_POLLUTION_COUNT"`、`scaleFactor`）；
  - `HEAL`（回血，受限每战上限或高窥真限制）、`GAIN_QI`（回复真气）、`MODIFY_NEXT_CARD_COST`（如《夯土扎马》下张承接牌费用 -1）、`PULL_CARD`（从抽/弃牌堆拉指定标签牌入手牌）、`DISCARD_RANDOM_OR_HAND`、`CLEANSE_SELF_DEBUFF`、`REGISTER_POWER`（能力牌注册本场事件监听被动，如《以气御剑》《以疯养剑》《松风剑意》《剑心通明》《账房铁律》《油盐不进》《工友同心》）、`GRANT_LEDGER_GRUDGE`、`BREAK_ALL_BLOCK`（清除敌方全部架势/骨甲）。

### 2. 丹田内功、临阵突破与散功继承（`src/WenJianLu.Core/Domain/KungFuManager.cs`）
- **配置模型**：`godot/Data/kungfu.json` 严格对齐策划案 `kungfu.v1.json`（`id`、`archetype`、`rarity`、`element`、`corruptionBehavior`、`normal.tiers[1..2]` 含 `breakthrough { event, targetCount }`、`subSlotModifier`、`corrupted` / `awakenPurify`、`respecInheritance { minLevelRequired, traitId, name, effects }`）。
- **主副修与突破管线**：
  - `KungFuRuntimeState(KungFuDefinition Definition, int Level, int BreakthroughProgress, bool IsSubSlot)`；
  - `KungFuManager` 持有 `MainSlot`、`SubSlot`（可选）、`PermanentTraits`（`List<RespecTraitDefinition>`）；
  - 战斗开局 `AttachToCombat(CombatEngine)` 订阅 `CombatEventBus`：监听 `ComboStateChangedEvent`（三段连招计数）、`StaggerBreakTriggeredEvent`（破招计数）、`ParryTriggeredEvent`（招架计数）、`PollutionBurnedEvent`（焚毁污染计数）、`StatusAppliedEvent`（欠账计数）等；
  - 计数达标瞬间向 `CombatEngine` 队首插队 `MidCombatBreakthroughAction`：升级 `Level = 2`、发射 `KungFuBreakthroughEvent(Sequence, TurnNumber, KungFuId, KungFuName, NewLevel, IsSubSlot)`，立刻生效 2 重触发器。
  - **《人间烟火经》高窥真锁定**：若装备《人间烟火经》且战斗中窥真曾达 60，自动将 `InsightService.PermanentPurifyAwakened = true`！
- **散功重修**：`RespecKungFu(bool isSubSlot, ref int currentInsight, int insightReduction = 15)` 移除目标内功、降低 `currentInsight`（下限 0）；若 `Level >= respecInheritance.MinLevelRequired`，将对应 `RespecTraitDefinition` 写入 `PermanentTraits`（不重复添加），并在下次战斗开局自动生效（如 `trait_star_arm` 最大生命 -6 且每回合首攻 +3 伤）。

### 3. 1 号独立绝学槽与客栈武学融通
- **`UltimateSlotModule`（`src/WenJianLu.Core/Domain/UltimateSlotModule.cs`）**：
  - 装备 1 张 `canSlotAsUltimate == true` 的绝学牌；战斗中默认具备独立冷却（`CooldownTurns = 2` 或每战/每 N 回合就绪，开局第 1 回合就绪或累计 2 次连招/破招充能就绪——采用清晰直观规则：**每场战斗开局就绪，释放后进入 2 回合冷却，每完成 1 次破招或三段连招额外减 1 回合冷却**，兼顾爽感与防无限连发）。
  - `CombatEngine.CastUltimate(int? targetEnemyIndex = null)` 复用完整 7 步管线（校验就绪、真气与双态目标、扣费、结算、动作后三步核验、发射 `UltimateCastEvent` 并进入冷却），绝学牌不进入抽牌堆与弃牌堆，严守五区牌库不变量。
- **`MartialFusionService`（`src/WenJianLu.Core/Domain/MartialFusionService.cs`）**：
  - `Fuse(CardDefinition commonerCard, CardDefinition eldritchUltimate)`：校验前者为凡人市井外功（`archetype == "COMMONER"`）且后者为可入绝学槽的克系正派绝学（`canSlotAsUltimate == true` 且 `corruptionBehavior == "CORRUPT"`）；
  - 合并生成去魅自创绝学 `CardDefinition`（`id: $"fused_{commonerCard.Id}_{eldritchUltimate.Id}"`、`canSlotAsUltimate: true`、`corruptionBehavior: "AWAKEN_PURIFY"`、名称如《劈柴·断星式》），保留克系绝学的高伤/削定力/全体机制并剔除所有 `INJECT_CARD`（污染注入）、正向 `MODIFY_INSIGHT` 与 `LOSE_HP` 负面代价，同时继承市井牌的去魅破骨甲特征。

### 4. Headless Core 与 Presentation Layer 契约扩展
- **新增不可变 `CombatEvent`**：
  - `KungFuBreakthroughEvent(Sequence, TurnNumber, KungFuId, KungFuName, NewLevel, IsSubSlot)`
  - `UltimateCastEvent(Sequence, TurnNumber, CardId, CardName, CostPaid, TargetEnemyIndex)`
  - `PowerRegisteredEvent(Sequence, TurnNumber, PowerId, PowerName)`
  - `DebtAccruedEvent(Sequence, TurnNumber, EnemyId, Delta, TotalDebt, Reason)`
- **`CombatSnapshot` 扩展（向后兼容默认值）**：
  - `KungFuSlotSnapshot? MainKungFu`、`KungFuSlotSnapshot? SubKungFu`、`IReadOnlyList<string> PermanentTraitIds`、`UltimateSlotSnapshot? UltimateSlot`、`EnemySnapshot.Debt`。
- **Godot 灰盒 UI 升级（由主协调 Agent 亲自实施）**：
  - 玩家侧栏新增「丹田内功（主/副 + 突破进度条）」与「1 号独立绝学槽」释放按钮；敌方卡片显示「欠账」层数；顶栏增加「青城剑脉 / 凡人市井」切换按钮；`TestGreyboxUiLayout.gd` 同步校验新控件在 `1280×720` 与 `1536×648` 零越界。

### 5. 并行 Swarm 文件归属（严格零冲突）
- **Worker 1（`claudeAgent` `deepseek-v4.1-flash[1M]`）**：`godot/Data/cards_qingcheng.json`（24 卡）+ `tests/WenJianLu.Core.Tests/Data/QingChengCardsTests.cs`
- **Worker 2（`claudeAgent` `deepseek-v4.1-flash[1M]`）**：`godot/Data/cards_commoner.json`（24 卡）+ `tests/WenJianLu.Core.Tests/Data/CommonerCardsTests.cs`
- **Worker 3（`claudeAgent` `deepseek-v4.1-flash[1M]`）**：`godot/Data/kungfu.json`（7 内功）+ `src/WenJianLu.Core/Data/KungFuModels.cs` + `KungFuDataLoader.cs` + `src/WenJianLu.Core/Domain/KungFuManager.cs`、`UltimateSlotModule.cs`、`MartialFusionService.cs` + 对应单测
- **Worker 4（`claudeAgent` `deepseek-v4.1-flash[1M]`，待 1~3 模型就位后）**：`src/WenJianLu.Core/Events/`、`Actions/`、`Engine/` 整合 48 卡操作码 + 欠账 + 内功突破/散功 + 绝学槽 + 能力牌
- **Worker 5（`claudeAgent` `deepseek-v4.1-flash[1M]`）**：`src/WenJianLu.Core/Simulation/CombatBotRunner.cs`（1,000 场压测）+ `src/WenJianLu.HeadlessCli/` `--scenario sprint3-bot` + 压测测试
- **主协调 Agent（Gemini — 亲自实施）**：`godot/Scripts/CombatEventBridge.cs`、`godot/Scripts/UI/`、`godot/Tests/TestGreyboxUiLayout.gd` 全套前端 UI 升级与最终全链路验收！

## Risks / Trade-offs

- **[Risk] 48 张卡机制丰富，单卡极少数机制（如“锁死意图”或“回血转欠账”）在 Sprint 3 无 Boss AI 阶段尚无靶机** → **Mitigation**：所有 48 卡均按策划案真实数值与核心机制完整录入，对依赖 Sprint 4 特殊 Boss 被动的次要词条通过标准状态/标志位挂载（如 `INTENT_LOCKED`、`IMMUNE_POLLUTION_1T`、`NEGATE_POLLUTION_TURN`），确保零空操作码且 Sprint 4 无缝衔接。
- **[Risk] 1,000 场 Bot 自动打牌在部分 0 费循环牌组合下可能出现单回合长链** → **Mitigation**：沿用 `ActionQueue` 双重熔断与 Bot 单回合出牌上限（默认 32 次）+ 单场最大回合上限（默认 50 回合），并在 1,000 场压测中明确统计与断言零无限循环。
