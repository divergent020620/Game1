# Design: Sprint 5B — 可手操完整游玩闭环、窥真 60 节奏与机制全接线

## Context

《问剑录》严格遵循四层解耦架构（`Data Layer` → `Headless Core` → `Domain Systems` → `Presentation Layer`）与三条工程红线：
- `WenJianLu.Core` 保持纯 C#，不依赖 Godot 节点或渲染 API；
- Presentation Layer 仅通过 `CombatEngine` / `RunController` / `Meta` 服务与 `CombatEvent` / 不可变快照单向驱动视图，不反向改写核心规则；
- 局内存档 `run_state.json` 严格在节点边界（离开节点 / 战斗开局前）快照保存，绝不序列化回合内动作队列；
- 本期继续保持纯 Control 灰盒界面，零图片生成。

## Goals / Non-Goals

**Goals**
1. 玩家打开 `Main.tscn` 即可无断点手玩完整一局：破庙闭关（解锁图鉴 + 点选 12 点配装 + 经脉养成）→ 自动保存 `meta_save.json` → 进入第一幕大地图（可继续 `run_state.json`）→ 手操每一场卡牌战斗 → 奇遇/客栈（含散功、融汇）/鬼市（含删牌、免费刷新）→ 关底 Boss 胜负结算回破庙。
2. 正常推进第一幕时，玩家在精英/Boss 战及呓语滞留压力下能够自然触达窥真 60 阈值博弈，而不再长期停留在 0~32。
3. `MetaRunModifiers`、两大门派信物与 `LEDGER_EXTRA_POSTURE_BREAK` 全部在 Headless Core 真实生效，并有单元测试覆盖。
4. 第 0~2 层遇敌分层 + 首战连招牌保底，消除零养成新手卡墙并收窄青城/市井胜率差。

**Non-Goals**
- 不做美术立绘、Flux 底图、双态 Shader、粒子特效与音频系统（Sprint 6）。
- 不做第二幕/第三幕新内容。

## Architecture & Decisions

### 1. 统一游玩流程壳（Presentation Layer：`GameFlowController`）

- **入口整合**：`Main.cs` 在 `DisplayServer.GetName() == "headless"` 时继续运行既有 Sprint 1 确定性烟雾验证（保证旧验收脚本 100% 兼容）；在交互式窗口（及新的流程测试脚本）下挂载 `GameFlowController` 替代孤立的 `CombatGreybox.tscn`。
- **状态切换**：`GameFlowController` 管理三个灰盒视图的切换与存档生命周期：
  1. **Temple 态（`TempleGreyboxController`）**：启动时通过 `MetaSaveSerializer.LoadFromFile` 加载 `user://saves/meta_save.json`（缺失则新建），检测是否存在有效 `user://saves/run_state.json` 以点亮「继续上次征程」按钮；
  2. **Run 态（`RunGreyboxController`）**：接收 `RunController` 实例。每次离开地图节点/奖励/奇遇/客栈/鬼市时自动调用 `RunStateSerializer.SaveToFile(runPath, run.CaptureNodeSnapshot())`；
  3. **Embedded Combat 态**：`RunGreyboxController` 在 `RunPhase.InCombat` 时不再只放 Bot 按钮，而是将 `CombatGreyboxController` 以嵌入式模式绑定到 `RunController.ActiveCombat`（通过 `CombatEventBridge.AttachExistingEngine(CombatEngine)`，单向消费 `CombatEvent` 与 `CombatSnapshot`），让玩家全程手操出牌/连招/破招/账本/绝学；同时保留「Bot 托管本场」按钮用于快速测试。战斗结束时 `CombatGreybox` 触发回调通知 `RunGreybox` 调用 `RunController.SyncCombatOutcome()` 并切回奖励/结算视图。
  4. **Settlement 态**：单局进入 `Victory` 或 `Defeat` 后点击「返回破庙结算」，调用 `TempleSettlementService.SettleRun(meta, run.State)`，原子保存 `meta_save.json`，调用 `AtomicJsonStorage.DeleteWithBackups(runPath)` 清理已终结的局内存档，切回破庙并展示本次结算感悟/残卷与新解锁见闻。

### 2. 窥真 60 阈值自然节奏（Headless Core + Data）

- **【呓语】滞留手牌附加窥真**：在 `CombatEngine` 回合末处理手牌中未清除的 `pol_whisper` 时，除扣血外额外施加 `+3` 窥真（经 `InsightService` 计算，受《庄稼把式吐纳》等 `MODIFY_INSIGHT_GAIN_PERCENT` 凡心定锚减半规则约束，且严格发出 `InsightChangedEvent` 与跨越 60 时的 `InsightThresholdCrossedEvent`）。
- **精英与 Boss 低窥真压迫**：在 `godot/Data/enemies_act1.json` 中为精英（`enemy_06_discipline_elder`、`enemy_07_alchemy_nun`）与 Boss（`boss_08_qingfeng`、`boss_09_xuanjizi`）的普通阶段代表技能及转阶段动作增加 `insightDelta`（如精英 `+4~5`、Boss 技能 `+4~6`、Boss 转阶段 `+8`），由 `CombatEngine` 执行敌方意图时统一走 `InsightService` 结算并发出事件。
- **目标节奏**：走保守清净路线（主动避开高窥真奇遇、及时用账本焚毁呓语）仍可将窥真压在 60 以下；而正常激进路线或选 1~2 次高窥真奇遇后，在第 8~12 层（精英/Boss 战前后）自然跨过 60 触发双态异变/凡心觉醒。

### 3. 经脉、信物与故事线索全接线（Headless Core）

- **引入 `CombatStartOptions`（向后兼容）**：在 `WenJianLu.Core.Engine` 新增不可变配置记录 `CombatStartOptions`（默认全零/空），作为 `CombatEngine.StartCombat` 的可选末尾参数（默认 `null`，不破坏现有 350 个测试与旧调用方）：
  - `FirstTurnExtraDraw`（阳跷脉 2 重 `+1`）：首回合抽牌阶段额外抽牌；
  - `StartingGrudge`（阳跷脉 3 重 `+1`）：开局通过 `WageLedgerModule` 赋予初始怨念并发出 `GrudgeChangedEvent`；
  - `UltimateStartReady`（督脉 2 重）：控制绝学开局就绪与充能加成；
  - `BreakthroughThresholdReductionPercent`（冲脉 2 重 `20%`）：传入 `KungFuManager` 计算有效突破目标 `Math.Max(1, (int)Math.Ceiling(rawTarget * (100 - reduction) / 100.0))`；
  - `OriginTokenId`：
    - `tok_qc_tassel`（青城破损剑穗）：开局赋予玩家 1 层「剑意」（`SWORD_INTENT`）并可发出对应事件；
    - `tok_red_contract`（撕裂的红契）：开局赋予 1 层工钱怨念或给随机敌人挂 2 层「欠账」；
  - `LedgerExtraPostureBreak`（来自 `RunState.StoryFlags.Contains("LEDGER_EXTRA_POSTURE_BREAK")`）：调用 `CombatEngine.AuditLedger()` 时额外对全体存活敌人削减 2 点定力（触发正常 `PostureChangedEvent` 与 `EnemyStaggeredEvent`）。
- **局内系统门控与扩展（`RunState` / `RunController`）**：
  - `RunState` 持久化以下来自 `MetaRunModifiers` 的运行期参数（并同步扩充 `RunStateSnapshot` 保持向后兼容默认回退）：`SubKungFuSlotUnlocked`、`MaxRespecTraits`、`UltimateSlotUnlocked`、`UltimateStartReady`、`BreakthroughThresholdReductionPercent`、`FreeMarketRefreshCount`、`InnMartialFusionUnlocked`、`FirstTurnExtraDraw`、`StartingGrudge`。
  - `RunController` 新增 `RefreshMarket()`（消耗免费刷新次数重新抽取 3 张集市牌）、在 `InnRespecKungFu` 检查 `MaxRespecTraits` 上限、在 `InnFuseMartial` 检查 `InnMartialFusionUnlocked`（`StartNewRun` 测试模式保持全解锁，走 `StartNewRunWithMeta` 按经脉门控）。

### 4. 第一幕遇敌分层与双流派平衡（Headless Core）

- **遇敌分层**：`RunController.PickNormalEnemies(int row)` 在 `row <= 2` 时仅从入门 3 怪池（`enemy_01_sword_boy`、`enemy_02_gatekeeper`、`enemy_03_sweeper`）抽取，避免零养成新手首战撞上带 8 格挡 + 2 荆棘的木偶或双抄经道童；`row >= 3` 解锁完整 5 组普通池。
- **首战连招保底**：单局首次普通战奖励（`VisitedNodeIds.Count <= 2`）保底包含至少 1 张本流派 `OPENER` 与 1 张 `CHAINER` 牌，确保零经脉玩家第 1 战结束即可体验三段连招。
- **平衡回归门禁**：扩展 `HeadlessCli` 新增统计报告（100 种子青城 vs 市井通关率、平均最终窥真、跨 60 阈值局数占比），确保调优可量化、可确定性复现。

### 5. 灰盒交互升级（Presentation Layer，零图片）

- `TempleGreyboxController`：右栏拆分「图鉴解锁（已见卡牌/内功/信物可点击消耗残卷解锁）」与「12 点悟性配装器（可点击增删替换牌、切换初始内功、切换信物、移除基础槽位 `0..7`，实时显示已用点数与校验原因）」，顶栏提供「保存配置」「下山讨薪（新局）」「继续上次征程（存在 `run_state.json` 时启用）」。
- `RunGreyboxController`：战斗态嵌入 `CombatGreyboxController` 手操；客栈态补齐「散功重修（主/副槽）」与「武学融汇」按钮；鬼市态补齐「删牌（列出牌库可删项）」与「免费刷新」按钮；顶栏新增「查看牌库/内功」折展面板。
