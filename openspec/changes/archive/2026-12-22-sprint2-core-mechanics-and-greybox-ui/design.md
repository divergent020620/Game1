# Design

## Context

Sprint 1 已建立并归档《问剑录》的纯 C# 无头内核（`WenJianLu.Core`）、三流确定性 RNG、JSON 静态加载器、无头 CLI 与 Godot 4.8 C# 最小事件桥接（90 条测试全绿，CLI 与 Godot 4.8 无头状态哈希逐字节一致）。本设计承接 `proposal.md` 界定的 **Sprint 2（四大核心特色机制 + 灰盒可交互战斗 UI）**，严格遵守 `武侠卡牌策划案.md` 四层解耦架构与 `AGENTS.md` 多 Agent 分工红线（纯逻辑与测试优先由 `claudeAgent` DeepSeek 实施，Godot 灰盒 UI 与前端表现层由主协调 Agent 亲自实施，Codex `gpt-6.3-astra` 负责审核与兜底）。

## Goals / Non-Goals

**Goals:**
- 在 `WenJianLu.Core/Domain/` 以低耦合领域模块形式落地四大特色子系统：`ComboTracker`、`PostureParryResolver`、`InsightService`、`WageLedgerModule`（含污染牌生命周期）。
- 升级 `CombatEngine` 出牌管线对齐策划案「7 步确定性结算管线」：前置校验 → 双态快照 → 连招预判 → 原子指令入队 → 链式响应 → 跨线/破招/胜负核验 → 归档收尾。
- 保持 Sprint 1 全部 90 条既有测试 100% 兼容且无回归。
- 在 Godot 4.8 中落地一套可点击游玩、支持多分辨率自适应且经无头布局校验的灰盒战斗界面，直观验证三段连招青色/炽金边框高亮语法与窥真 60 线实时双态改写。

**Non-Goals:**
- 不做 Sprint 3 的 48 卡全量录入、内功突破/散功或 1,000 局自动平衡脚本。
- 不做正式美术插画、Spine 骨骼动画、最终商业 Shader 精修或 FMOD/Wwise 音频接入。
- 不做局外奇经八脉与 `run_state.json` / `meta_save.json` 持久化。

## Decisions

### 1. Headless Core 与 Presentation Layer 边界及扩展 `CombatEvent` 契约
继续坚持 Sprint 1 确立的单向数据流：**UI / CLI → `CombatEngine` 命令 → 同步确定性结算 → 不可变 `CombatEvent` 批次 → 表现层消费刷新**。

- **新增引擎公开命令与查询**：
  - `CombatEngine.AuditLedger()` → `CommandResult`（在玩家行动阶段消耗怨念发动【核对账目】）。
  - `CombatEngine.StartCombat(...)` 增加可选参数：`int initialInsight = 0`、`int insightThreshold = 60`、`CardCatalog? cardCatalog = null`（用于动态注入污染牌模板）、`EnemyCatalog? enemyCatalog = null`（用于活卵孵化「虫侍」模板），默认值完全兼容 Sprint 1 调用方。
  - `CombatSnapshot` 扩展只读字段：`ComboSnapshot`（`Stage`, `ChainCount`, `CardsPlayedThisTurn`, `KeepChainOnDefend`, `PreserveFirstFinisher`）、`PlayerSnapshot` 增补 `SwordIntent`、`Insight`、`InsightThreshold`、`IsCorruptedTier`、`LedgerGrudge`、`LedgerMaxGrudge`、`LedgerAuditEmpowerActive`、`ActiveParries`；`EnemySnapshot` 增补 `IsStunned`、`VulnerableTurns`、`BoneArmor`、`InternalInjury`、`EffectiveName`、`IsCorruptedTier`；牌区列表使用值拷贝的不可变 `CardInstanceSnapshot(int InstanceId, CardDefinition Definition, bool Upgraded, int RuntimeCounter)`，避免后续回合修改计数器污染历史快照；手牌视图通过 `GetEffectiveCardView(CardInstanceSnapshot)` 提供当前双态下的名称/描述/费用/高亮状态，**UI 绝不自行硬编码双态判断或连招公式**。
- **Sprint 2 新增不可变 `CombatEvent` 记录**（继承 `CombatEvent(Sequence, TurnNumber, EventType)`）：
  - `ComboStateChangedEvent(Sequence, TurnNumber, PreviousStage, CurrentStage, ChainCount, TriggeredRole)`
  - `ResourceChangedEvent(Sequence, TurnNumber, ResourceName, Delta, NewValue)`（覆盖 `SWORD_INTENT`、`QI` 等）
  - `ParryStanceAppliedEvent(Sequence, TurnNumber, ParryStyle, SourceCardId)`
  - `ParryTriggeredEvent(Sequence, TurnNumber, ParryStyle, AttackerId, CounterDamage, PostureBroken)`
  - `PostureChangedEvent(Sequence, TurnNumber, EnemyId, Delta, CurrentPosture, MaxPosture)`
  - `StaggerBreakTriggeredEvent(Sequence, TurnNumber, EnemyId, CancelledIntentName, VulnerableTurns)`
  - `InsightChangedEvent(Sequence, TurnNumber, Delta, OldInsight, NewInsight, Threshold)`
  - `InsightTierChangedEvent(Sequence, TurnNumber, OldInsight, NewInsight, Threshold, IsCorruptedTier)`
  - `LedgerGrudgeChangedEvent(Sequence, TurnNumber, Delta, CurrentGrudge, MaxGrudge, Reason)`
  - `LedgerAuditedEvent(Sequence, TurnNumber, GrudgeSpent, BurnedPollutionCount, BonusTrueDamage, BarkText)`
  - `CardInjectedEvent(Sequence, TurnNumber, CardInstanceId, CardId, TargetZone)`
  - `PollutionBurnedEvent(Sequence, TurnNumber, CardInstanceId, CardId, SourceReason)`
  - `StatusAppliedEvent(Sequence, TurnNumber, TargetId, StatusId, Delta, TotalStacks)`
  - `EnemySpawnedEvent(Sequence, TurnNumber, EnemyId, DefinitionId, MaxHp, Reason)`

### 2. 四大领域子系统设计（`src/WenJianLu.Core/Domain/`）
- **`ComboTracker`**：
  - 枚举 `ComboStage { Idle, Opened, Chained, Finished }`；`ComboRole { None, Opener, Chainer, Finisher }`。
  - 方法：`ResetTurn()`、`EvaluateForPlay(CardDefinition card, bool isFirstCardOfTurn)` 返回不可变 `ComboContext(bool IsFirstCardOfTurn, bool OpenerTriggered, bool ChainerTriggered, bool FinisherTriggered, ComboStage StageBefore)`、`AdvanceAfterPlay(CardDefinition card, ComboContext ctx)`。
  - 规则：
    - `OPENER`：进入 `Opened`（若处于 `Idle`/`Finished` 均开启新链；`IsFirstCardOfTurn` 供《拔剑式》条件判断）；
    - `CHAINER`：若 `StageBefore` 为 `Opened` 或 `Chained`，`ChainerTriggered = true`，进入 `Chained` 且 `ChainCount++`；否则不触发连招且状态不变/归 `Idle`；
    - `FINISHER`：若 `StageBefore == Chained`，`FinisherTriggered = true`；结算后若 `PreserveFirstFinisher && !FirstFinisherPreservedThisTurn` 则保持 `Chained` 并标记已消耗，否则进入 `Finished`；
    - `NONE`：若 `card.CardType == "PARRY"` 且 `KeepChainOnDefend` 为真则保持当前阶段，否则重置为 `Idle`（`ChainCount = 0`）。
- **`PostureParryResolver`**：
  - 维护本回合挂载的 `ActiveParryListener` 列表（`Style`: `SOFT`/`HARD`、`SourceCardId`、触发效果列表、是否单次或整回合多次触发——柔劲默认化解刚劲触发，刚劲默认对本回合每次快攻反震）。
  - 敌方伤害结算前/命中时调用 `OnEnemyAttackResolved(enemy, intentStyle, rawDamage, ...)`，按匹配表触发反制效果并通过 `ActionQueue` 结算。
  - 任意削定力操作后检查 `enemy.Posture <= 0 && !enemy.IsStunned && enemy.Hp > 0` → 立即调用 `EnqueueFront(StaggerBreakAction)`：作废当前意图（设为「门户大开 · 眩晕」）、`IsStunned = true`、`VulnerableTurns = 1`、发射 `StaggerBreakTriggeredEvent`，并通知 `WageLedgerModule.AddGrudge(1, "StaggerBreak")`。
  - 敌方眩晕回合跳过原行动，行动阶段结束时清除 `IsStunned = false`、`VulnerableTurns = 0`、恢复 `Posture = enemy.CurrentMaxPosture` 并推进 `IntentLoopIndex` 宣告下一意图。
- **`InsightService`**：
  - 维护 `CurrentInsight`、`Threshold`（默认 60）、`PermanentPurifyAwakened`（为 Sprint 3 预留开关）。
  - `IsCorruptedTier => CurrentInsight >= Threshold`。
  - `GetEffectiveCardState(CardDefinition card)`：
    - `CORRUPT` 且 `IsCorruptedTier` 且 `card.AltState != null` → 返回 `card.AltState`；
    - `AWAKEN_PURIFY` 且 `(IsCorruptedTier || PermanentPurifyAwakened)` 且 `card.AltState != null` → 返回 `card.AltState`；
    - 其余返回 `card.NormalState`。
  - 当 `ModifyInsight(delta)` 令 `IsCorruptedTier` 状态从 `false → true`（或未来散功 `true → false`）时，立刻发射 `InsightTierChangedEvent`，并同步刷新所有存活敌人的当前形态（例如《青城闭关剑童》定力上限 4→3，当前定力同步 `Math.Min(Posture, newMaxPosture)`，且当前未执行意图切换为同步骤的 `corrupted` 意图）。
- **`WageLedgerModule` 与污染牌生命周期**：
  - 维护 `Grudge`（初始 0，`MaxGrudge = 3`）、`AuditEmpowerActive`（下次攻击无视骨甲/架势且附带 `AuditBonusTrueDamage = 6`）。
  - `AuditLedger()`：消耗 1 点怨念 → 遍历 `Deck.Hand` 中所有 `Definition.IsPollution == true` 的卡牌移入 `ExhaustPile`（发射 `PollutionBurnedEvent`）→ 置位 `AuditEmpowerActive = true` → 发射 `LedgerAuditedEvent`（含经典台词 `"少跟我念经，三月十五劈柴四十担，一共八百文！"`）。
  - **污染牌回合末处理（在 `EndPlayerTurn` 弃牌前执行）**：
    - `pol_whisper`（【呓语】）：手牌中每张对玩家造成 3 点穿透伤害（无视架势），随后随手牌正常弃入弃牌堆；
    - `pol_egg`（【活卵】）：每张在 `CardInstance` 运行时计数器 `EggTurnsHeld++`，达到 2 回合时移入 `ExhaustPile` 并在敌方阵营生成一个 15 血「虫侍」（`minion_worm_servant`）并发射 `EnemySpawnedEvent`，未满 2 回合则保留在手牌中继续计数；
    - `pol_madness`（【癫狂】）：`RetainInHand == true`，回合末不随手牌弃入弃牌堆，留在手牌区占用 1 格，直到被【核对账目】或去魅牌焚毁。
  - **双态校验与锁定契约**：`StartCombat` 递归校验所有卡牌 `NormalState` 与非空 `AltState` 的费用（`>= 0`）及嵌套效果合法性；`PlayCard` 在任何状态变更前锁定当前有效态 `effectiveState = InsightService.GetEffectiveCardState(card.Definition)`，基于 `effectiveState` 校验 `Unplayable`、真气费用与递归目标合法性，并按锁定快照扣费与入队结算。
  - **动作后固定核验顺序（消除竞态）**：每条原子动作执行并发布其直接事件后，固定按以下三步顺序核验：
    1. **死亡与胜负截断**：若敌方血量由 `> 0` 降至 `0`，标记死亡并为账本 `+1` 怨念（`Reason: "EnemyKilled"`）；若玩家血量归 `0` 或所有敌人均死亡，立即发射 `CombatEndedEvent` 并清空队列中止剩余动作（死敌不再触发破招或跨线）。
    2. **定力归零队首插队破招**：对存活且未眩晕的敌人，若 `Posture <= 0`，立即 `EnqueueFront(StaggerBreakAction)`（优先于后续普通效果执行，确保同牌后段或下张牌立即生效 +50% 易伤）。
    3. **窥真跨线双向同步**：若 `IsCorruptedTier` 相对动作前发生变化（`false → true` 越线或 `true → false` 回落），立即发射 `InsightTierChangedEvent` 并同步刷新存活敌人的双态名称、意图与定力上限（新上限至少为 1；当 `Posture > newMaxPosture` 时钳制为 `newMaxPosture`，绝不因上限缩减把原本 `> 0` 的定力凭空钳为 0 触发误破招）。
  - **回合末污染牌固定顺序**：先逐张结算手牌中【呓语】（每张造成 3 点穿透伤害后立刻检查玩家是否致死，致死即刻发射 `CombatEndedEvent(Defeat)` 截断后续活卵孵化与弃牌）；玩家存活时再结算手牌【活卵】计数与 2 回合孵化「虫侍」，最后将所有 `RetainInHand == false` 的手牌弃入弃牌堆。
  - **动态实例 ID 分配**：`DeckZoneManager` 维护单调递增 `NextInstanceId`，新注入的污染牌获得全局唯一新 ID 并纳入五区总牌数不变量守恒。

### 3. 数据表扩展与向后兼容策略
- 保留 `godot/Data/cards_starter.json` 与 `godot/Data/enemies_dummy.json` 原样不变，保证 Sprint 1 全部测试与 CLI 默认模式零回归。
- 新增 `godot/Data/cards_sprint2.json` 与 `godot/Data/enemies_sprint2.json`（均符合统一双态 Schema）：
  - `CardEffectDefinition` 扩展支持条件与多段打击字段（均为可选默认值，兼容 Sprint 1 JSON）：`Hits`（默认 1）、`Condition`、`Then`、`IfTrue`、`IfFalse`、`Resource`、`Status`、`CardId`、`Zone`、`Count`、`ParryStyle`、`IgnoreBlock`、`IgnoreBoneArmor`、`PerStackBonus`、`CardFilter` 等。
  - `EnemyDefinition` 扩展可选字段：`CorruptedMaxPosture`（如剑骨寄生体 `3`）、`BaseBoneArmor`、`OnStaggerBreakSelfDamage`（剑骨寄生体被破招骨刺自爆 5 穿透伤）、`OnFastHitInjectCardId`（剑骨寄生体快攻命中塞 1 张 `pol_whisper`）。
- 状态哈希 `CombatStateHasher` 同步纳入 `ComboStage`、`ChainCount`、`SwordIntent`、`Insight`、`LedgerGrudge`、`AuditEmpowerActive`、敌方 `IsStunned`/`VulnerableTurns`/`BoneArmor`/`InternalInjury` 及 `CardInstance.RuntimeCounter`（如活卵计数），维持 100% 比特级确定性。

### 4. Godot 4.8 灰盒战斗 UI 架构（由主协调 Agent 亲自实施）
- 遵循 `godot-ui-control` 与 `godot-csharp` 规范：
  - `godot/project.godot` 配置 `[display]`：`viewport_width=1280`、`viewport_height=720`、`stretch/mode="canvas_items"`、`stretch/aspect="expand"`。
  - 场景结构：`godot/Scenes/CombatGreybox.tscn`（根节点 `CombatGreyboxRoot : Control`，Full Rect 锚点 + `MarginContainer` + `VBoxContainer` 分区）：
    - **顶栏（TopBar）**：回合号、当前窥真值与 60 线进度条/状态徽章（低窥真宣纸淡墨 vs 高窥真暗红渗血）、连招指示条（`起手 → 承接 → 收势` 当前阶段高亮）、场景重置/测试加窥真调试按钮（仅用于灰盒演示快速体验跨 60 线，走受控引擎演示入口）。
    - **中区（Arena）**：左侧玩家状态卡（气血、架势、真气、剑意、活跃招架徽章与【工钱账本 · 核对账目】按钮，显示怨念点数与债契强化态），右侧敌方卡片区（动态展示所有存活敌人：双态名称、气血/架势/骨甲、定力槽、眩晕/易伤标识、当前意图风格与数值，点击可选中目标），最右侧折叠/滚动式精简事件日志面板。
    - **底栏（HandBar）**：水平 `HBoxContainer` 手牌区 + 抽牌堆/弃牌堆/消耗堆计数 + 【结束回合】按钮。每张手牌使用 `CardViewControl : PanelContainer`（`public partial class`），动态套用 5 套程序化 `StyleBoxFlat` 主题样式：
      - 常规画皮宣纸边框（低窥真默认）
      - **青色墨环高亮**（连招 `OPENED` 时的所有【承接】牌）
      - **炽金/猩红墨焰高亮**（连招 `CHAINED` 时的所有【收势】牌）
      - **暗红渗血异化边框**（高窥真 `CORRUPT` 牌 / 污染牌）
      - **炽白朱砂去魅边框**（高窥真 `AWAKEN_PURIFY` 市井觉醒牌）
  - **无头自动化校验（Variant 安全跨语言契约）**：
    - 保留 `Main.tscn` 现有 Sprint 1 冒烟契约不破坏，同时在 `CombatGreyboxController : Control` 上暴露仅使用 Godot Variant 可编组类型的公开验证方法 `public Godot.Collections.Dictionary RunSprint2DemoAndAssertState()`（内部调用纯 C# `CombatEventBridge` 执行「拔剑式→云龙三折→归鞘斩」连招高亮、柔劲破招、跨 60 线卡面改写与【核对账目】焚毁污染牌，返回 `{ "ok", "comboOpenedHighlighted", "comboChainedHighlighted", "parryStaggered", "insightCorrupted", "ledgerBurnedCount", "stateHash", "error" }`）。
    - 新增 `godot/Tests/TestGreyboxUiLayout.gd`（`extends SceneTree`），在 `1280×720` 与 `1536×648` 两个视口下实例化 `CombatGreybox.tscn`，仅通过 `ui.call("RunSprint2DemoAndAssertState")` 驱动演示（严禁跨语言传递 .NET 泛型类型），断言返回 `ok == true`、所有可见 `Control` 节点均不越出视口边界且退出码为 0。

### 5. 模块文件归属与多 Agent 分工（严格遵循 `AGENTS.md`）
- **`claudeAgent`（DeepSeek `deepseek-v4.1-flash[1M]`）— 纯 C# 核心、数据与测试主力**：
  - `godot/Data/cards_sprint2.json`、`godot/Data/enemies_sprint2.json`
  - `src/WenJianLu.Core/Domain/`（`ComboTracker.cs`、`PostureParryResolver.cs`、`InsightService.cs`、`WageLedgerModule.cs`）
  - `src/WenJianLu.Core/Events/`、`Data/`、`Deck/`、`Actions/`、`Engine/` 扩展
  - `tests/WenJianLu.Core.Tests/` 全套 Sprint 2 单元测试与 10,000 次含连招/破招/双态/污染 Bot 压测
  - `src/WenJianLu.HeadlessCli/` 新增 `--scenario sprint2` 演示模式
- **主协调 Agent（Antigravity / Gemini）— 前端 / Godot UI 亲自实施（严禁交给 DeepSeek）**：
  - `godot/Scenes/CombatGreybox.tscn`、`godot/Scenes/Main.tscn`（如需挂载/切换）、`godot/project.godot` 视口拉伸配置
  - `godot/Scripts/CombatEventBridge.cs` 扩展、`godot/Scripts/UI/`（`CombatGreyboxController.cs`、`CardViewControl.cs`、`EnemyViewControl.cs`、`GreyboxThemeFactory.cs`）
  - `godot/Tests/TestGreyboxUiLayout.gd` 无头多分辨率布局与交互校验脚本
- **Codex（`gpt-6.3-astra`）— 架构与代码审核 + 疑难兜底**：
  - 评审 Sprint 2 规划文档与关键纯 C# 核心实现（特别是管线结算顺序、破招插队与跨 60 线边界）；如遇复杂 C# 或 Godot 兼容阻塞时兜底攻关。

## Risks / Trade-offs

- **[Risk] 效果 JSON 递归嵌套（`CONDITIONAL` / `BRANCH_DAMAGE`）可能导致反序列化复杂度上升或破坏 Sprint 1 扁平效果测试** → **Mitigation**：所有新增字段设为可空可选，Sprint 1 原有扁平 `cards_starter.json` 零改动，且 `JsonDataLoader` 对递归分支执行深度上限与操作码白名单校验。
- **[Risk] 窥真跨越 60 线、定力归零破招、敌方死亡三者在同一张牌结算中同时发生时，事件与动作顺序易出现竞态** → **Mitigation**：在 `CombatEngine` 中严格固化动作后三步顺序（死亡与胜负截断 → 存活敌方定力归零 `EnqueueFront(StaggerBreakAction)` → 窥真跨线双向同步且定力上限缩减不误破招），并在单元测试中覆盖三者并发触发场景。
- **[Risk] 灰盒 UI 节点过多导致小屏或非 16:9 分辨率下控件重叠/出界** → **Mitigation**：严格使用 `Control` 容器嵌套 + `canvas_items` / `expand` 拉伸，并通过 `TestGreyboxUiLayout.gd` 在 `1280×720` 与 `1536×648` 双分辨率下执行自动化边界包围断言。
