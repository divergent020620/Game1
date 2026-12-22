# Design: Sprint 5 — 破庙养成、藏经阁配装与原子版本化存档

## Context

《问剑录》遵循四层解耦架构与三条工程红线：
1. `WenJianLu.Core` 为纯 C# 类库，不得依赖 Godot 节点或渲染 API。
2. 局内存档 `run_state.json` 严格为**节点快照**（仅在离开地图节点或战斗开局前保存），不序列化回合内细粒度动作队列。
3. MVP 阶段保持纯 Control 灰盒界面，不生成任何图片或美术资产。

## Goals / Non-Goals

**Goals**
- 完整落地策划案中的破庙局末结算、奇经八脉 8 脉 × 3 重目录与前 4 脉生效修正、第 7/8 脉旧日印记翻转状态位。
- 落地藏经阁两步解锁协议与 12 点悟性配装硬性校验。
- 落地 `.tmp → .bak → target` 原子存档、`saveVersion` 检查、损坏主档回退 `.bak`、`ulong` 种子/RNG 状态字符串化，以及 `RunController` 节点快照恢复后 `ComputeRunHash()` 100% 确定性一致。
- 提供 `TempleGreybox.tscn` 纯 Control 灰盒闭关界面与双分辨率（`1280×720`、`1536×648`）无头布局验证。

**Non-Goals**
- 不生成铜人立绘、旧日印记贴图或 Shader（延后至 Sprint 6）。
- 不实现跨幕（第二幕、第三幕）地图内容。

## Decisions

1. **奇经八脉数据结构与前置**：
   - `MeridianService` 静态持有全部 8 脉（`01_ren`..`08_yinwei`）× 3 重的消耗与描述；解锁任意一脉第 1 重需前置经脉达到 ≥ 1 重，升重需逐级递进（1→2→3）。
   - `07_yangwei` 达到 ≥ 1 重置位 `SigilRevealState.CopperFigureCracked = true`；`08_yinwei` 达到 ≥ 1 重置位 `SigilRevealState.OldGodSigilRevealed = true`。
   - 开局配装悟性预算上限：`BaseBudget(2) + 阳跷脉(05: +2/+3/+3 -> 10) + 阴维脉3重(08 T3: +2 -> 12)`，同时提供方法支持自定义预算或完整 12 点上限测试。

2. **藏经阁与 12 点悟性配装**：
   - 两步解锁：卡牌/内功必须先在 `MetaSaveData.Codex.Seen*Ids` 中记录，才可消耗残卷（普通卡 3、稀有卡 8、蓝内功 10、紫内功 22；信物 `tok_qc_tassel` / `tok_red_contract` 固定 15 残卷）进入 `Unlocked*Ids`。
   - 护栏：`ULTIMATE`（或 `CanSlotAsUltimate == true`）与 `LEGENDARY` 内功禁止解锁或配装。
   - 配装规则：基准为 `cards_starter.json` 10 张牌（索引 `0..7` 为 4 拳脚 + 4 招架）；普通牌替换 2 点（最多 3 张）、稀有牌替换 4 点（最多 1 张）、移除基础牌 3 点（最多 1 张，索引 `0..7`）、蓝内功 3 点 / 紫内功 6 点（互斥）、初始信物 2 点（最多 1 件）。

3. **原子存档与节点快照恢复**：
   - `AtomicJsonStorage` 写入流程：`WriteAllText(path + ".tmp")` → 若主文件存在则 `File.Copy(path, path + ".bak", true)` → `File.Move(tmp, path, overwrite: true)`。
   - 读取时先尝试主文件并执行业务校验；若主文件缺失或 JSON/校验损坏则回退 `.bak`；若 `saveVersion > CurrentSaveVersion (1)` 则立即抛出 `SaveVersionTooNewException`（不吞异常、不静默降级）。
   - 所有 `ulong` 种子与 `DeterministicRng` 四元组 `(S0, S1, S2, S3)` 均以十进制字符串写入 JSON，避免 JSON Number 精度丢失；`DeterministicRng.RestoreState` 恢复精确状态，保证断点恢复后续演进与不中断运行产出完全一致的 `ComputeRunHash()`。
