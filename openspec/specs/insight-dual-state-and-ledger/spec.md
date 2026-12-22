# insight-dual-state-and-ledger Specification

## Purpose

定义《问剑录》窥真值 60 线表里双态实时切换、市井凡人牌「拒绝异化」去魅觉醒、工钱账本怨念积累与【核对账目】反制，以及三类克系污染牌的行为契约。

## Requirements

### Requirement: 窥真值阈值与表里双态实时切换
窥真服务 MUST 维护当前窥真值 `CurrentInsight`（初始为 0，下限钳制为 0）与双态切换阈值 `InsightThreshold`（默认 60，支持按配置覆盖）。系统 MUST 提供统一的形态解析接口 `GetEffectiveCardState`：当窥真值低于阈值时，所有卡牌返回 `normalState`（武侠画皮）；当窥真值达到或超过阈值时，`corruptionBehavior == "CORRUPT"` 的卡牌 MUST 切换为 `altState`（克苏鲁异化态），`corruptionBehavior == "AWAKEN_PURIFY"` 的市井凡人牌 MUST 切换为 `altState`（拒绝异化・去魅觉醒态），`NONE` 类白板/污染牌保持 `normalState`。战斗中途窥真值跨越阈值线时，内核 MUST 立刻插队发射 `InsightTierChangedEvent`，实时切换手牌有效态与所有存活敌人的双态名称、定力上限（若有异变缩减则同步钳制）与当前已预告意图。

#### Scenario: 窥真值跨越 60 线实时改写手牌与敌人意图
- **WHEN** 战斗中玩家当前窥真值为 58，打出一张使窥真 +4 的卡牌令窥真值变为 62
- **THEN** 内核立即发射 `InsightTierChangedEvent(OldInsight: 58, NewInsight: 62, IsCorruptedTier: true)`，手牌中的《拔剑式》实时切换为《剥皮引》、《柴刀劈硬木》切换为《【去魅】顺纹解牛刀》，且场上《青城闭关剑童》实时切换为《剑骨寄生体》（定力上限由 4 降为 3，当前定力钳制但不因上限缩减凭空归零破招）

#### Scenario: 窥真值回落至阈值以下时双向切回画皮态
- **WHEN** 玩家窥真值由 62 降低至 55（低于阈值 60）
- **THEN** 内核发射 `InsightTierChangedEvent(OldInsight: 62, NewInsight: 55, IsCorruptedTier: false)`，手牌与存活敌人同步切回低窥真画皮态（`PermanentPurifyAwakened` 锁定标记除外）

#### Scenario: 出牌瞬间锁定形态快照避免结算中途分裂
- **WHEN** 玩家在窥真值为 59 时打出本身会使窥真 +2 的卡牌
- **THEN** 本张牌本次完整按出手瞬间的形态快照结算完毕，随后因窥真达到 61 触发 `InsightTierChangedEvent` 影响后续手牌与敌人

### Requirement: 工钱账本怨念积累与核对账目主动反制
工钱账本模块 MUST 维护当前「催债怨念」`Grudge`（初始为 0，上限 `MaxGrudge` 默认 3）与每次发动消耗（默认 1 点）。每当玩家成功触发敌方「门户大开」破招或击杀任一敌人时，账本怨念 MUST 自动 +1（不超过上限）。在玩家行动阶段且怨念足够时，玩家可随时发起 `AuditLedger()` 命令发动【核对账目】：消耗 1 点怨念、瞬间焚毁手牌区全部污染牌（移入消耗堆或彻底焚毁并计数）、为玩家挂载「债契清算」下一次攻击强化（无视敌方不可名状骨甲与普通架势，且附带 6 点额外真实伤害），并广播 `LedgerAuditedEvent` 供 Boss 专属钩子订阅。

#### Scenario: 破招与击杀为账本积累怨念并发动核对账目
- **WHEN** 玩家通过破招获得 1 点怨念且当前手牌中存在 2 张【呓语】与 1 张【癫狂】，随后发动 `AuditLedger()`
- **THEN** 怨念减 1，手牌中全部 3 张污染牌被焚毁移出牌库循环，玩家获得「债契清算」下次攻击强化并产出 `LedgerAuditedEvent(BurnedPollutionCount: 3)`

#### Scenario: 怨念不足时拒绝核对账目且无副作用
- **WHEN** 玩家当前账本怨念为 0，尝试调用 `AuditLedger()`
- **THEN** 命令返回拒绝结果，手牌、怨念值与事件流均保持不变

### Requirement: 三类污染牌注入与回合末惩罚机制
系统 MUST 支持通过原子效果向抽牌堆、手牌或弃牌堆动态注入具有唯一运行时实例 ID 的污染牌，并保持五区牌库不变量成立。三类污染牌 MUST 具备差异化规则：
- **【呓语】(`pol_whisper`)**：不可被常规打出（或仅在特定规则下消耗），若玩家回合结束时仍滞留于手牌区，每张 MUST 在弃牌前对玩家造成 3 点穿透伤害（无视架势）；
- **【活卵】(`pol_egg`)**：滞留手牌计数 2 个回合结束仍未被焚毁或清理时，MUST 自毁并在敌方阵营孵化 1 个 15 血「虫侍」敌人；
- **【癫狂】(`pol_madness`)**：不可打出且回合结束时保留在手牌区永久占用 1 个手牌位，直至被【核对账目】或去魅牌焚毁。

#### Scenario: 呓语滞留手牌回合末扣血且致死时截断活卵孵化
- **WHEN** 玩家拥有 10 点架势、剩余 5 点气血，手牌中滞留 2 张【呓语】与 1 张将满 2 回合的【活卵】并结束回合
- **THEN** 回合末先逐张结算【呓语】穿透伤害（无视架势，第 2 张扣血令气血归 0），战斗立即以失败终止并截断后续【活卵】孵化与弃牌流程

#### Scenario: 癫狂保留手牌占位直至被账本焚毁
- **WHEN** 玩家手牌中有 1 张【癫狂】并结束回合
- **THEN** 其他非保留手牌进入弃牌堆，【癫狂】仍留在手牌区占用 1 个手牌位，直到发动【核对账目】或去魅牌将其焚毁
