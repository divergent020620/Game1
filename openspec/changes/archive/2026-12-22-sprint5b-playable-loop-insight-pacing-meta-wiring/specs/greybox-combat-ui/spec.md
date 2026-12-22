# Spec: greybox-combat-ui

## ADDED Requirements

### Requirement: 战斗灰盒界面必须提供杀戮尖塔 2 级打牌手感、实时动态预览与牌堆查看

`CombatGreyboxController`, `CardViewControl`, and `TargetingArrowOverlay` SHALL provide StS2-style card interaction using pure Godot Control / `_Draw()` / Tween (zero art generation):
- Arc hand layout auto-clamped within viewport bounds;
- Hover lift & left-click drag (or click-pickup) with a quadratic Bezier targeting arrow locking onto enemy widgets and canceling on right-click / `Escape`;
- Keyboard shortcuts (`1`–`9` hand play/select, `E` / `Space` end turn, `Escape` cancel, `F` fast mode);
- Real-time dynamic mechanical preview on card faces (buffed green, weakened red) and floating damage/stagger popups in interactive mode;
- Clickable Draw Pile (shuffled view), Discard Pile, and Exhaust Pile inspector overlays.

#### Scenario: 弧形手牌拖拽瞄准、动态数值预览与牌堆查看在双分辨率下无越界
- **WHEN** 在 `1280×720` 与 `1536×648` 视口下打开战斗界面并运行无头布局与演示断言
- **THEN** 所有可见非滚动控件 SHALL 严格位于视口边界内，卡牌视图 SHALL 展示动态伤害/架势预览，且 Sprint 2/3/5B 全部演示断言通过

### Requirement: 大地图灰盒界面必须支持连线图画布、嵌入式手操战斗、完整战利品/客栈/鬼市与牌库查看

`RunGreyboxController` SHALL render the Act 1 DAG via `MapGraphControl` with drawn parent-to-child path edges and hover highlights, SHALL embed `CombatGreyboxController` during `RunPhase.InCombat` (retaining an optional Bot auto-resolve button), SHALL present an StS2-style post-combat loot checklist (Silver, optional Potion, 3-card choice), SHALL expose Rest / Card `+` Upgrade / Respec / Martial Fusion in the Inn, Card & Potion Purchase / Escalating Card Removal / Free Refresh in the Market, and a toggleable Deck/KungFu inspector in the top bar.

#### Scenario: 在大地图进入战斗、战利品、客栈与鬼市节点可完整手操交互
- **WHEN** 玩家在 `RunGreybox.tscn` 查看连线地图并进入战斗、战利品、客栈或鬼市节点
- **THEN** 地图 SHALL 绘制节点连线，战斗 SHALL 挂载可手操卡牌界面与丹药栏，战利品/客栈/鬼市 SHALL 提供完整领取、锻造升级、删牌与刷新入口

### Requirement: 破庙灰盒界面必须支持交互式图鉴解锁、12 点悟性配装编辑与出发/继续按钮

`TempleGreyboxController` SHALL render interactive controls in the Library & Loadout panel allowing players to spend `MartialScrolls` to unlock seen cards, kungfus, and origin tokens, toggle starting loadout replacements/kungfu/token/base-slot removal within the live point budget, and start a new run or resume an existing `run_state.json`.

#### Scenario: 在破庙界面点选解锁图鉴并编辑 12 点悟性配装
- **WHEN** 玩家在 `TempleGreybox.tscn` 点击解锁已见卡牌/内功并调整开局配装，同时在 `1280×720` 与 `1536×648` 双分辨率下运行无头布局检查
- **THEN** 所有可见非滚动控件 SHALL 保持在视口边界内，配装点数与合法性实时刷新，且无头验收脚本退出码为 0
