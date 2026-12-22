# greybox-combat-ui Specification

## Purpose

定义《问剑录》Godot 4.8 可交互灰盒战斗 UI 的外部可观测行为契约，确保手牌三段连招视觉语法、窥真 60 线双态实时改写、工钱账本交互以及无头布局校验在表现层单向消费事件架构下正确运作。

## Requirements

### Requirement: 表现层单向驱动的可交互灰盒战斗界面
Godot 4.8 灰盒战斗场景 MUST 使用 `Control` 锚点与 `Container` 容器布局构建完整可交互面板，展示玩家状态（气血、架势、真气、剑意、窥真值/阈值、当前连招阶段）、丹田主/副内功槽与临阵突破进度、1 号独立绝学槽释放按钮、敌方状态（名称、气血、架势、骨甲、定力条、欠账层数、眩晕/易伤状态与当前意图）、手牌区、工钱账本【核对账目】按钮、流派卡组切换按钮（青城剑脉 / 凡人市井）、结束回合按钮以及战斗事件日志。所有交互操作 MUST 仅通过 `CombatEventBridge` 向无头内核提交命令，并单向依据返回的 `CombatEvent` 批次与只读 `CombatSnapshot` 刷新界面，严禁在 UI 脚本中直接修改核心战斗状态。

#### Scenario: 灰盒界面响应出牌、核对账目与结束回合命令
- **WHEN** 用户在灰盒战斗界面点击一张可支付费用的手牌、点击【核对账目】或点击【结束回合】按钮
- **THEN** UI 通过 `CombatEventBridge` 执行对应内核命令并消费返回的 `CombatEvent` 批次，面板上的气血、定力、真气、剑意、手牌与战斗日志实时同步刷新

#### Scenario: 灰盒界面展示丹田内功突破进度、绝学槽释放与敌方欠账
- **WHEN** 用户切换青城或市井演示流派进入灰盒战斗，查看丹田内功面板并点击 1 号独立绝学槽按钮
- **THEN** 界面准确显示主/副内功双态名称与突破进度、敌方「欠账」层数，并在点击绝学按钮后通过 `CombatEventBridge.CastUltimate()` 单向结算刷新画面

#### Scenario: 灰盒界面展示第一幕 Boss 阶段光环与大地图跑图流程
- **WHEN** 在 `1280×720` 与 `1536×648` 下运行无头布局校验脚本测试战斗灰盒 Boss 演示与 `RunGreybox.tscn` 跑图演示
- **THEN** 所有可见 `Control` 节点零越界，进程退出码为 0 且零 `ERROR:` / `SCRIPT ERROR`

### Requirement: 手牌三段连招视觉语法高亮反馈
手牌卡片 UI MUST 根据当前回合连招状态实时切换清晰可辨的边框高亮样式：当连招状态为 `OPENED` 时，手牌中所有【承接】牌边框 MUST 自动切换为青色墨环高亮；当连招状态为 `CHAINED` 时，手牌中所有【收势】牌边框 MUST 自动切换为炽金/猩红墨焰高亮；当连招处于 `IDLE` 或 `FINISHED` 时，所有【起手】牌展示可起手提示且非触发态卡片恢复常规边框。

#### Scenario: 起手后承接牌亮起青色墨环、承接后收势牌亮起炽金墨焰
- **WHEN** 玩家在灰盒界面打出【起手】《拔剑式》，随后打出【承接】《云龙三折》
- **THEN** 打出《拔剑式》后手牌中所有【承接】牌立即呈现青色墨环高亮状态；打出《云龙三折》后手牌中所有【收势】牌立即呈现炽金/猩红墨焰高亮状态

### Requirement: 窥真 60 线跨线实时双态界面改写
当战斗中触发 `InsightTierChangedEvent` 跨越 60 线时，灰盒战斗界面 MUST 立刻将宣纸淡墨主题切换为暗红渗血诡异主题，并实时改写所有手牌的名称、描述、费用/标签（正派牌呈暗红异化样式、市井去魅牌呈炽白朱砂样式）以及敌方名称、定力上限与当前预告意图文本，无需重新加载场景。

#### Scenario: 窥真破 60 瞬间全场卡面与敌人文本实时改写
- **WHEN** 灰盒战斗中玩家窥真值由低于 60 跨过 60 线
- **THEN** 界面背景与窥真指示条切换为高窥真渗血态，手牌中的《拔剑式》当场刷新为《剥皮引》、《柴刀劈硬木》刷新为炽白朱砂《【去魅】顺纹解牛刀》，敌方《青城闭关剑童》刷新为《剑骨寄生体》

### Requirement: Godot 无头布局与冒烟自动化校验
灰盒战斗场景 MUST 通过 `godot-nodes-scenes` 工程路径脚本校验（零断链与零错误），并通过 Godot 4.8 无头测试脚本经由仅使用 Godot Variant 可编组类型的 C# 演示验证方法，在至少 2 种分辨率（如 `1280×720` 与 `1536×648`）下验证所有可见 `Control` 节点不越出视口边界、场景启动零 `ERROR:` / `SCRIPT ERROR`，且驱动一套 Sprint 2 连招/破招/跨 60 线/账本演示完整收尾并输出完成标记。

#### Scenario: 多分辨率无头布局检查与演示冒烟通过
- **WHEN** 在完成 `dotnet build` 后执行 Godot 4.8 无头冒烟与多分辨率 UI 布局检查脚本
- **THEN** 进程退出码为 0，零 `ERROR:` / `SCRIPT ERROR`，所有可见 UI 控件位于视口矩形内，且控制台打印 Sprint 2 灰盒桥接完成标记

### Requirement: 破庙闭关灰盒场景必须展示奇经八脉与 12 点悟性配装并通过双分辨率无头自检

The presentation layer SHALL provide `godot/Scenes/TempleGreybox.tscn` driven by `TempleGreyboxController.cs` using pure Godot Control greybox layout (zero generated art assets), displaying currency bar, scrollable Meridian progression (Meridians 1–8 with 7/8 sigil state), and scrollable Library unlock + 12-point loadout controls, and SHALL pass headless layout containment checks at `1280×720` and `1536×648` via `godot/Tests/TestTempleGreyboxLayout.gd`.

#### Scenario: 双分辨率无头布局与演示断言通过
- **WHEN** 运行 `Godot_v4.8-stable_mono_win64_console.exe --headless --path godot --script res://Tests/TestTempleGreyboxLayout.gd`
- **THEN** 所有可见非滚动控件均位于视口边界内，`RunSprint5TempleDemoAndAssertState()` 返回 `ok = true`，且进程以退出码 0 结束


# Spec: greybox-combat-ui

## ADDED Requirements

### Requirement: 战斗灰盒界面必须提供杀戮尖�?2 级打牌手感、实时动态预览与牌堆查看

`CombatGreyboxController`, `CardViewControl`, and `TargetingArrowOverlay` SHALL provide StS2-style card interaction using pure Godot Control / `_Draw()` / Tween (zero art generation):
- Arc hand layout auto-clamped within viewport bounds;
- Hover lift & left-click drag (or click-pickup) with a quadratic Bezier targeting arrow locking onto enemy widgets and canceling on right-click / `Escape`;
- Keyboard shortcuts (`1`–`9` hand play/select, `E` / `Space` end turn, `Escape` cancel, `F` fast mode);
- Real-time dynamic mechanical preview on card faces (buffed green, weakened red) and floating damage/stagger popups in interactive mode;
- Clickable Draw Pile (shuffled view), Discard Pile, and Exhaust Pile inspector overlays.

#### Scenario: 弧形手牌拖拽瞄准、动态数值预览与牌堆查看在双分辨率下无越�?- **WHEN** �?`1280×720` �?`1536×648` 视口下打开战斗界面并运行无头布局与演示断言
- **THEN** 所有可见非滚动控件 SHALL 严格位于视口边界内，卡牌视图 SHALL 展示动态伤�?架势预览，且 Sprint 2/3/5B 全部演示断言通过

### Requirement: 大地图灰盒界面必须支持连线图画布、嵌入式手操战斗、完整战利品/客栈/鬼市与牌库查�?
`RunGreyboxController` SHALL render the Act 1 DAG via `MapGraphControl` with drawn parent-to-child path edges and hover highlights, SHALL embed `CombatGreyboxController` during `RunPhase.InCombat` (retaining an optional Bot auto-resolve button), SHALL present an StS2-style post-combat loot checklist (Silver, optional Potion, 3-card choice), SHALL expose Rest / Card `+` Upgrade / Respec / Martial Fusion in the Inn, Card & Potion Purchase / Escalating Card Removal / Free Refresh in the Market, and a toggleable Deck/KungFu inspector in the top bar.

#### Scenario: 在大地图进入战斗、战利品、客栈与鬼市节点可完整手操交�?- **WHEN** 玩家�?`RunGreybox.tscn` 查看连线地图并进入战斗、战利品、客栈或鬼市节点
- **THEN** 地图 SHALL 绘制节点连线，战�?SHALL 挂载可手操卡牌界面与丹药栏，战利�?客栈/鬼市 SHALL 提供完整领取、锻造升级、删牌与刷新入口

### Requirement: 破庙灰盒界面必须支持交互式图鉴解锁�?2 点悟性配装编辑与出发/继续按钮

`TempleGreyboxController` SHALL render interactive controls in the Library & Loadout panel allowing players to spend `MartialScrolls` to unlock seen cards, kungfus, and origin tokens, toggle starting loadout replacements/kungfu/token/base-slot removal within the live point budget, and start a new run or resume an existing `run_state.json`.

#### Scenario: 在破庙界面点选解锁图鉴并编辑 12 点悟性配�?- **WHEN** 玩家�?`TempleGreybox.tscn` 点击解锁已见卡牌/内功并调整开局配装，同时在 `1280×720` �?`1536×648` 双分辨率下运行无头布局检�?- **THEN** 所有可见非滚动控件 SHALL 保持在视口边界内，配装点数与合法性实时刷新，且无头验收脚本退出码�?0

