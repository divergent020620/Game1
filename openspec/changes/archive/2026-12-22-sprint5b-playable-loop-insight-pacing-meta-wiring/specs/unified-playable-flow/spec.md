# Spec: unified-playable-flow

## ADDED Requirements

### Requirement: 顶层主流程必须无缝串联破庙闭关、第一幕大地图、手操卡牌战斗与局末结算

The presentation layer SHALL provide a unified `GameFlowController` hosted by `Main.tscn` (while preserving headless smoke compatibility when `DisplayServer.GetName() == "headless"`) that transitions seamlessly between Temple (`TempleGreybox`), Act 1 Run Map (`RunGreybox`), embedded manual card combat (`CombatGreybox` attached to `RunController.ActiveCombat`), and post-run Temple settlement without manual scene switching.

#### Scenario: 从破庙配装出发完成战斗并结算回破庙
- **WHEN** 玩家在破庙完成经脉/图鉴/12 点配装并点击「下山讨薪」，在大地图选择战斗节点并手动出牌击败敌人或结束整局后点击「返回破庙结算」
- **THEN** 系统 SHALL 自动执行 `TempleSettlementService.SettleRun`，将新增感悟、残卷与已见图鉴写回 `meta_save.json`，并平滑切回破庙视图展示最新状态

### Requirement: 节点边界必须自动写入 run_state.json 并支持破庙断点继续

`GameFlowController` SHALL automatically save a node-boundary `RunStateSnapshot` to `run_state.json` via `RunStateSerializer.SaveToFile` whenever a run starts or returns to `RunPhase.MapNavigation` (never mid-combat), SHALL delete `run_state.json` (and its backups) upon settling a finished run, and SHALL enable a「继续上次征程」entry in the Temple whenever a valid `run_state.json` exists.

#### Scenario: 中途退出后从破庙继续上次征程
- **WHEN** 玩家在第一幕推进若干节点后关闭并返回破庙，点击「继续上次征程」
- **THEN** 系统 SHALL 通过 `RunStateSerializer.LoadFromFile` 与 `RunController.RestoreFromSnapshot` 精确恢复气血、牌库、窥真、银两与当前地图进度，且恢复后的状态哈希与保存前一致
