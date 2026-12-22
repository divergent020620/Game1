# Tasks: Sprint 5B — 可手操完整游玩闭环、窥真 60 节奏与机制全接线

## 1. 窥真 60 节奏调优与第一幕遇敌分层（Headless Core + Data）

- [x] 1.1 在 `CombatEngine` 为回合末滞留手牌的 `pol_whisper` 增加 `+3` 窥真（受凡心定锚 `MODIFY_INSIGHT_GAIN_PERCENT` 约束）并确保发出 `InsightChangedEvent` / `InsightThresholdCrossedEvent`
- [x] 1.2 在 `EnemyModels.cs`、`godot/Data/enemies_act1.json` 与 `CombatEngine` 中为第一幕精英（戒律堂长老/丹房道姑）与 Boss（清风/玄机子）普通/转阶段动作补充 `insightDelta` 配置与结算
- [x] 1.3 在 `RunController` 实现第 0~2 层入门怪池分层（`enemy_01..03`）与首战奖励保底 `OPENER` + `CHAINER`
- [x] 1.4 编写单元测试验证呓语滞留涨窥真、精英/Boss 技能涨窥真、第 0~2 层遇敌分层与首战连招保底

## 2. 经脉修正、门派信物、丹药、卡牌升级与故事线索全接线（Headless Core）

- [x] 2.1 创建 `src/WenJianLu.Core/Run/PotionModels.cs`（5 种武侠丹药目录）与 `src/WenJianLu.Core/Engine/CombatStartOptions.cs`（向后兼容可选参数），接入 `FirstTurnExtraDraw`、`StartingGrudge`、`UltimateStartReady`、`BreakthroughThresholdReductionPercent`、`OriginTokenId`（`tok_qc_tassel` / `tok_red_contract`）、`DeckUpgradedFlags` 与 `LedgerExtraPostureBreak`
- [x] 2.2 在 `KungFuManager` 支持突破阈值减免百分比与 `MaxRespecTraits` 上限检查；在 `CombatEngine` 实现 `UsePotion`、`AuditLedger` 的 `LedgerExtraPostureBreak` 额外破 2 点定力，以及 `GetEffectiveCardView` 实时动态伤害/架势/破定力预览
- [x] 2.3 在 `RunState`、`RunStateSnapshot`、`RunStateSerializer` 与 `RunController` 持久化并门控经脉字段、卡牌 `+` 升级（`InnUpgradeCard`）、战后战利品清单（银两/丹药/选牌）、局内丹药使用与鬼市丹药/递增删牌/免费刷新（`RefreshMarket`）
- [x] 2.4 编写单元测试覆盖全部经脉修正、双信物开局效果、`LEDGER_EXTRA_POSTURE_BREAK`、卡牌 `+` 升级、动态预览、丹药、鬼市刷新与递增删牌及快照往返一致哈希

## 3. StS2 级手感灰盒 UI 与统一主流程壳（Godot 4.8 纯 Control/`_Draw()`/Tween，零图片）

- [x] 3.1 创建 `TargetingArrowOverlay.cs`（贝塞尔瞄准箭头）与 `MapGraphControl.cs`（13 层水墨连线爬塔画布）；扩展 `CombatEventBridge` 支持 `AttachExistingEngine`、`UsePotion` 与目标感知 `GetEffectiveCardView`
- [x] 3.2 升级 `CardViewControl.cs` 与 `CombatGreyboxController.cs`：实现弧形扇面手牌、悬停抬起、拖拽/点吸瞄准出牌、快捷键（`1-9`/`Esc`/`E`/`F`）、动态着色数值预览、Tween 飘字微演出、抽/弃/消耗牌堆查看弹窗及嵌入式 Run 战斗模式（含丹药栏与 Bot 托管按钮）
- [x] 3.3 升级 `RunGreyboxController.cs`：大地图改用 `MapGraphControl`、战斗态嵌入 `CombatGreyboxController`、战利品清单、客栈休整/升级/散功/融汇、鬼市买牌/买丹药/递增删牌/免费刷新及顶栏牌库/内功查看
- [x] 3.4 升级 `TempleGreyboxController.cs`（交互式图鉴解锁 + 12 点配装编辑器 + 出发/继续按钮），新增 `GameFlowController.cs` + `GameFlow.tscn` 并接入 `Main.cs`（保持 `--headless` 烟雾测试兼容）

## 4. 平衡统计 CLI、多分辨率无头测试与全链路验收

- [x] 4.1 扩展 `WenJianLu.HeadlessCli` 新增 `--scenario sprint5b-balance` 输出双流派胜率、平均最终窥真、跨 60 阈值占比、零崩溃/零死循环
- [x] 4.2 创建 `godot/Tests/TestGameFlowLayout.gd` 并运行全套构建/单元测试/6 模式 CLI/`check_godot_project.py` 与全部 Godot 无头测试，同步并归档 OpenSpec 后推送远端
