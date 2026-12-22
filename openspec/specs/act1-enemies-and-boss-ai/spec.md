# act1-enemies-and-boss-ai Specification

## Purpose

定义《问剑录》第一幕 9 种双态敌人配置与清风道长 / 玄机子双 Boss 多阶段 AI 状态机、高窥真光环与讨薪反制钩子的行为契约。

## Requirements

### Requirement: 第一幕完整 9 种双态敌人全量加载与校验
静态数据目录 MUST 提供第一幕完整敌池配置 `godot/Data/enemies_act1.json`（涵盖 5 种普通怪含抄经小道童双人组、2 种精英怪、以及清风道长与玄机子 2 名关底 Boss），每名敌人 MUST 同时包含低窥真画皮态与高窥真异变态名称与意图，并通过 `JsonDataLoader` 严格校验多阶段定义与扩展意图字段，同时保持 Sprint 1/2 既有敌人配置零破坏。

#### Scenario: 加载第一幕完整敌池通过校验
- **WHEN** 系统通过 `JsonDataLoader.LoadEnemiesFromFile` 加载 `godot/Data/enemies_act1.json`
- **THEN** 成功加载 5 种普通怪（含抄经双童）、2 种精英怪与 2 名多阶段 Boss（`boss_08_qingfeng`、`boss_09_xuanjizi`），所有双态意图与转阶段阈值均合法

### Requirement: 双 Boss 非中断血线转阶段与高窥真光环反制
Boss AI 状态机 MUST 在气血跌破转阶段阈值（50%）时置位待转阶段标记而不中断玩家当前回合；在敌方回合执行转场技切入二阶段并广播 `BossPhaseTransitionEvent`。高窥真下清风道长开启【平账】光环经 `AiRng` 将玩家手牌临时费用重算为 0~2 费，玩家发动【核对账目】MUST 直接削减其 4 点定力并暂停【平账】2 回合；玄机子遵循阳卦/阴卦 4 回合循环并在半血强化段数与反震，打空其 9 点定力触发「门户大开」时 MUST 清除反震/凝视并回复玩家 2 点真气。

#### Scenario: 清风道长半血转阶段开启平账并被账本震碎算盘
- **WHEN** 玩家在高窥真态将清风道长气血压至 82 以下并结束回合，随后在下一回合点击【核对账目】
- **THEN** 玩家当前回合不被中断；敌方回合触发 `BossPhaseTransitionEvent` 切入二阶段并开启 `aura_balance_books` 重算手牌费用；玩家发动【核对账目】后清风道长立刻扣减 4 点定力且平账暂停 2 回合

#### Scenario: 玄机子破定力戳瞎独眼清除反震并回复真气
- **WHEN** 玩家在战斗中打空玄机子的 9 点定力触发「门户大开」
- **THEN** 玄机子的临时反震与星光凝视立刻清除、进入致盲状态 2 回合，且玩家立刻回复 2 点真气
