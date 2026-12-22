# Spec: meta-temple-and-meridians

## ADDED Requirements

### Requirement: 破庙局末结算必须发放实战感悟、武学残卷并更新图鉴见闻

When a run ends in `Victory` or `Defeat`, `TempleSettlementService.SettleRun` SHALL award `CombatInsight` (实战感悟) and `MartialScrolls` (武学残卷) based on visited nodes, outcome, and peak/final insight, grant an extra scroll bonus when `Insight >= 60`, and record all encountered deck cards and equipped kungfus into `MetaSaveData.Codex.SeenCardIds` and `SeenKungFuIds`.

#### Scenario: 败退与胜利结算产出及高窥真加成
- **WHEN** 一局以高窥真（`Insight >= 60`）通关第一幕或中途败退并调用 `TempleSettlementService.SettleRun`
- **THEN** 玩家的 `CombatInsight` 与 `MartialScrolls` 必然增加，高窥真状态额外获得残卷奖励，且本局牌组与内功 ID 全部写入 `Seen*Ids`

### Requirement: 奇经八脉必须执行逐脉前置与逐重解锁，并在第 7/8 脉翻转旧日印记标志

`MeridianService` SHALL define all 8 meridians (`01_ren` through `08_yinwei`) with 3 tiers each, enforce prerequisite progression (unlocking meridian `N` Tier 1 requires meridian `N-1 >= Tier 1`, and upgrading requires sequential tiers), deduct `CombatInsight` atomically, compute `MetaRunModifiers` for Meridians 1–4, and set `CopperFigureCracked = true` on `07_yangwei` and `OldGodSigilRevealed = true` on `08_yinwei`.

#### Scenario: 前置校验与前 4 脉局内修正生效
- **WHEN** 玩家未打通 `01_ren` 时尝试解锁 `02_chong`
- **THEN** `MeridianService` SHALL 拒绝该操作且不扣除货币
- **WHEN** 玩家依次打通 `01_ren` 至 `04_dai` 并计算 `MetaRunModifiers`
- **THEN** 必须正确聚合生命上限、战后回血、客栈回血比例、辅修槽、突破阈值减免、绝学槽、初始银两与集市折扣

#### Scenario: 第 7/8 脉旧日印记翻转接口
- **WHEN** 玩家打通 `07_yangwei` 1 重与 `08_yinwei` 1 重
- **THEN** `SigilRevealState.CopperFigureCracked` 与 `SigilRevealState.OldGodSigilRevealed` SHALL 依次翻转为 `true`
