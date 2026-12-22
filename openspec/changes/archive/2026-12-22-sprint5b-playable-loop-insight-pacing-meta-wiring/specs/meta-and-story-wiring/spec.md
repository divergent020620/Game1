# Spec: meta-and-story-wiring

## ADDED Requirements

### Requirement: 奇经八脉修正与门派信物开局效果必须在局内战斗与节点中真实生效

`CombatEngine.StartCombat` (via optional `CombatStartOptions`) and `RunController` SHALL apply all unlocked `MetaRunModifiers` and equipped `OriginTokenId` effects:
- `FirstTurnExtraDraw` grants extra draw on Turn 1;
- `StartingGrudge` grants starting Wage Ledger grudge;
- `BreakthroughThresholdReductionPercent` reduces kungfu breakthrough target count (minimum 1);
- `MaxRespecTraits` caps permanent respec traits;
- `SubKungFuSlotUnlocked`, `UltimateSlotUnlocked`, and `InnMartialFusionUnlocked` gate corresponding slots/actions on meta-started runs;
- `FreeMarketRefreshCount` enables free market stock refreshes via `RunController.RefreshMarket()`;
- `tok_qc_tassel` grants 1 starting `SWORD_INTENT` at combat start, and `tok_red_contract` grants 1 starting Wage Ledger grudge (or starting enemy debt) at combat start.

#### Scenario: 携带经脉修正与门派信物开战生效
- **WHEN** 玩家携带着已打通的冲脉/督脉/带脉/阳跷脉修正与 `tok_qc_tassel` 或 `tok_red_contract` 通过 `StartNewRunWithMeta` 进入战斗或鬼市
- **THEN** 首回合抽牌数、初始怨念/剑意、突破目标减免、鬼市免费刷新次数与客栈融汇权限 SHALL 与 `MetaRunModifiers` 及信物定义完全一致

### Requirement: 故事线索 LEDGER_EXTRA_POSTURE_BREAK 必须在核对账目时强化破定力

When `RunState.StoryFlags` contains `LEDGER_EXTRA_POSTURE_BREAK` (acquired from `enc_06_wall_iou`), `CombatEngine.AuditLedger()` SHALL inflict an additional `2` posture damage to all living enemies, emitting standard `PostureChangedEvent` and triggering `EnemyStaggeredEvent` if posture reaches 0.

#### Scenario: 持有旧欠条线索发动核对账目额外破定力
- **WHEN** 玩家在奇遇「道观墙缝里的旧欠条」获得 `LEDGER_EXTRA_POSTURE_BREAK` 后在战斗中执行 `AuditLedger()`
- **THEN** 存活敌人的定力 SHALL 额外减少 2 点并按标准规则结算「门户大开」
