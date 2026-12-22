# Proposal: Sprint 5B — 可手操完整游玩闭环、窥真 60 节奏调优与经脉/信物/线索全接线

## Why

在完成 Sprint 1 ~ Sprint 5 纯逻辑与灰盒 MVP 后，我们对当前版本进行了 20 局第一幕实战跑图（种子 `202601..202610`，青城剑脉与市井讨薪各 10 局）以及全工程场景与代码接线审计，发现 5 个直接影响可玩性与核心卖点表达的真实问题：

1. **实测 20 局跑图数据**：
   - 青城剑脉：6 胜 4 败（胜率 60%）；市井讨薪：8 胜 2 败（胜率 80%）。
   - 牌库普遍膨胀至 19–23 张（缺删牌入口与前期节奏引导）。
   - **最关键发现：20 局里窥真值最高仅达 32（平均约 12），0/20 局触发过 60 阈值双态异变！**《问剑录》最核心的“窥真破 60 撕开画皮 / 牌面异变 / 凡心觉醒 / Boss 异化光环”在正常推进中几乎沦为隐藏机制。
2. **P0-1 场景割裂与无法手操完整一局**：
   - `Main.tscn` 仅挂载孤立的 `CombatGreybox.tscn`（固定 Sprint 2 沙盒）；`RunGreybox.tscn` 进入战斗节点后只有「自动结算本场战斗 (Bot)」按钮，无法手动出牌；`TempleGreybox.tscn` 的藏经阁与 12 点配装区域仅作文字展示，无法点选解锁、配置配装或“带着当前配装下山 / 继续上次中断的 `run_state.json`”。
3. **P1-3 经脉修正、门派信物与故事线索“算了但没接进局内”**：
   - `MeridianService.ComputeRunModifiers` 算出的 `SubKungFuSlotUnlocked`、`BreakthroughThresholdReductionPercent`、`MaxRespecTraits`、`UltimateSlotUnlocked`、`UltimateStartReady`、`FreeMarketRefreshCount`、`InnMartialFusionUnlocked`、`FirstTurnExtraDraw`、`StartingGrudge` 大多尚未传入 `RunController` / `CombatEngine` 生效。
   - 门派信物 `tok_qc_tassel`（青城破损剑穗）与 `tok_red_contract`（撕裂的红契）尚无战斗开局实装效果。
   - 奇遇 `enc_06_wall_iou` 写入的 `LEDGER_EXTRA_POSTURE_BREAK` 标记未在 `CombatEngine.AuditLedger()` 读取生效。
   - `RunGreybox.tscn` 的客栈未开放散功重修与武学融汇，鬼市未开放删牌与免费刷新。
4. **P1-4 第一幕前期遇敌未分层与零养成新手卡墙**：
   - 零经脉 `StartNewRunWithMeta` 起手 10 张基础牌无连招标签，第 0 层就可能直接撞到 `enemy_04_wooden_puppet`（55 HP + 8 格挡 + 2 荆棘）或双抄经道童，新手前期体验陡峭且难以及早体验三段连招。
5. **P2-5 灰盒战斗与地图信息可读性不足**：
   - 大地图缺少当前牌库/内功查看与节点路径提示；战斗界面缺少抽牌堆/弃牌堆明细预览。

本提案对应 [`武侠卡牌策划案.md`](../../../武侠卡牌策划案.md) 中的核心玩法闭环、窥真双态张力、奇经八脉与藏经阁养成体系及第一幕节奏设计，目标是在进入 Sprint 6 正式美术前，先让灰盒版成为一款**从破庙到关底 Boss 全程可手操、机制全接线、核心卖点自然涌现**的真正可玩版本。

### Out of Scope

- 不生成任何正式立绘、UI 贴图、Flux 底图、双态 Shader 或音效（严格留待 Sprint 6）。
- 不新增第二幕、第三幕地图与敌人内容。

## What Changes

- **统一游玩主流程壳与自动存档闭环**：在 Godot 表现层引入顶层 `GameFlowController` 挂载至 `Main.tscn`（保留 `--headless` 烟雾测试兼容），打通「破庙闭关（读 `meta_save.json`）→ 继续/新开第一幕大地图（自动读写 `run_state.json`）→ 嵌入式可手操战斗（复用 `CombatGreybox`）→ 局末结算写回破庙」。
- **窥真 60 阈值自然节奏与第一幕平衡**：为【呓语】滞留手牌及第一幕精英/Boss 关键技能加入适度窥真压迫，使正常单局在中后段自然面临压低窥真 vs 冲破 60 的抉择；对第 0~2 层普通遇敌分层并保证首战 3 选 1 必带流派连招启动牌，收窄青城与市井胜率差。
- **经脉、信物与故事线索全接线**：通过 `CombatStartOptions` 与 `RunState` / `RunController` 将 1~6 脉关键修正、两大门派信物开局效果、`LEDGER_EXTRA_POSTURE_BREAK` 账本强化、客栈散功/融汇与鬼市删牌/免费刷新全部接入实战与灰盒 UI。
- **交互式灰盒 UI 升级（对标《杀戮尖塔 2》手感，零图片生成）**：
  - 战斗手牌升级为**弧形扇面排布 + 悬停抬起放大 + 拖拽/点吸出牌 + 贝塞尔曲线瞄准箭头 + 快捷键（`1-9`/`Esc`/`E`/`F`）**；
  - 卡牌正面实时显示**动态着色伤害/架势/破定力预览**（增益变绿、减益变红），并接入基于 `CombatEvent` 的灰盒 Tween 飘字/受击震动微演出与**抽牌堆（乱序防透视）/弃牌堆/消耗堆/完整牌库**弹窗查看；
  - 大地图升级为**可视化连线 DAG 画布 (`MapGraphControl`)**，绘制水墨路径连线与悬停可达分支高亮；
  - 爬塔内部循环补全**卡牌 `+` 升级与客栈锻造**、**战后战利品清单 + 局内丹药槽**、**鬼市递增费用删牌 + 丹药购买 + 免费刷新**；
  - `RunGreybox` 战斗态嵌入可手操 `CombatGreybox`（保留 Bot 托管快捷按钮），`TempleGreybox` 右栏升级为可点击解锁图鉴与 12 点配装编辑器。

## Capabilities

### New Capabilities

- `unified-playable-flow`: 顶层灰盒主流程串联（破庙 ↔ 大地图 ↔ 手操战斗 ↔ 局末结算）与节点边界自动持久化/断点继续。
- `insight-pacing-and-balance`: 窥真值 60 阈值自然节奏（呓语滞留 + 精英/Boss 窥真压迫）、第一幕前期遇敌分层与青城/市井双流派平衡验收标准。
- `meta-and-story-wiring`: 奇经八脉修正、门派信物开局效果、`LEDGER_EXTRA_POSTURE_BREAK` 账本强化以及客栈/鬼市进阶功能的局内全量接线。

### Modified Capabilities

- `greybox-combat-ui`: 扩展纯 Control 灰盒界面，支持在 `RunGreybox` 中嵌入式手操战斗、完整客栈/鬼市与牌库查看，以及在 `TempleGreybox` 中交互式解锁图鉴与点选 12 点悟性配装。

## Impact

- `src/WenJianLu.Core`：扩展 `CombatStartOptions`、`CombatEngine`、`KungFuManager`、`RunState`、`RunController`（继续保持零 Godot 依赖与旧 API 向后兼容）。
- `godot/Data/enemies_act1.json`：为第一幕精英/Boss 补充低窥真阶段的适度窥真压迫参数。
- `godot/Scripts/UI/` 与 `godot/Scenes/`：新增 `GameFlowController`，升级 `Main.cs`、`CombatGreyboxController.cs`、`RunGreyboxController.cs`、`TempleGreyboxController.cs` 及无头布局/闭环测试脚本；不新增任何图片资产。
- `tests/WenJianLu.Core.Tests/` 与 `src/WenJianLu.HeadlessCli/`：新增接线与平衡回归测试及 100 种子平衡统计模式。
