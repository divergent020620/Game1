# Spec: insight-pacing-and-balance

## ADDED Requirements

### Requirement: 窥真值在第一幕正常推进中必须具备自然触达 60 阈值的节奏张力

`CombatEngine` and Act 1 enemy data (`godot/Data/enemies_act1.json`) SHALL apply measured Insight pressure during normal combat — including `+3` Insight (subject to `MODIFY_INSIGHT_GAIN_PERCENT` purification modifiers) when an unburned `pol_whisper` remains in hand at turn end, and configured `insightDelta` on key Act 1 Elite and Boss normal/transition actions — emitting `InsightChangedEvent` and `InsightThresholdCrossedEvent` deterministically so that a player taking high-risk options naturally crosses 60 Insight before or during the Act 1 Boss fight while a cautious purification route can still remain below 60.

#### Scenario: 手牌滞留呓语与精英/Boss 技能推进窥真跨过 60 阈值
- **WHEN** 玩家在手牌滞留【呓语】结束回合，或承受带有 `insightDelta` 的第一幕精英/Boss 技能
- **THEN** 玩家窥真值 SHALL 按规则增长并发出 `InsightChangedEvent`；跨越 60 时 SHALL 立即发出 `InsightThresholdCrossedEvent` 并激活双态牌面/凡心觉醒

### Requirement: 第一幕前期遇敌必须分层且首战奖励保底连招启动牌

`RunController` SHALL restrict normal encounters on map rows `0..2` to the introductory enemy pool (`enemy_01_sword_boy`, `enemy_02_gatekeeper`, `enemy_03_sweeper`) before unlocking the full 5-group pool on row `>= 3`, and SHALL guarantee that the first combat reward offers at least one `OPENER` and one `CHAINER` card for the active archetype.

#### Scenario: 第 0~2 层不刷出木偶或双抄经道童且首战奖励包含连招起手与承接
- **WHEN** 玩家从第 0 层开始新的一局第一幕冒险并赢下首场普通战
- **THEN** 第 0~2 层的普通战斗敌人 SHALL 仅来自入门 3 怪池，且首战 3 选 1 奖励中 SHALL 至少包含 1 张 `OPENER` 与 1 张 `CHAINER` 牌
