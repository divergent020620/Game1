# Tasks: Sprint 5 — 破庙养成、奇经八脉、藏经阁配装与原子存档

## 1. Meta、奇经八脉、破庙结算与 12 点悟性配装

- [x] 1.1 创建 `src/WenJianLu.Core/Meta/MetaSaveData.cs`（版本化 Schema、货币、8 脉进度、`SigilRevealState`、藏经阁图鉴、`ActiveLoadoutConfig`、`NarrativeFlags`、`MetaRunModifiers`）
- [x] 1.2 创建 `src/WenJianLu.Core/Meta/MeridianService.cs`（8 脉 × 3 重完整目录、前置/货币校验、7/8 脉旧日印记翻转标志、前 4 脉局内修正聚合与悟性预算计算）
- [x] 1.3 创建 `src/WenJianLu.Core/Meta/TempleSettlementService.cs`（局末结算发放实战感悟与武学残卷、窥真 ≥ 60 额外残卷、记录已见牌与内功）
- [x] 1.4 创建 `src/WenJianLu.Core/Meta/LibraryLoadoutService.cs`（藏经阁两步解锁、禁用绝学/金内功护栏、12 点悟性配装校验与起手牌组/内功/信物构建）

## 2. 原子版本化存档与 RunController 集成

- [x] 2.1 在 `src/WenJianLu.Core/Rng/DeterministicRng.cs` 添加 `RestoreState(ulong s0, ulong s1, ulong s2, ulong s3)` 精确恢复接口
- [x] 2.2 创建 `src/WenJianLu.Core/Persistence/AtomicJsonStorage.cs`（`.tmp → .bak → target` 原子写入、损坏回退 `.bak`、`SaveVersionTooNewException`）
- [x] 2.3 创建 `src/WenJianLu.Core/Persistence/MetaSaveSerializer.cs` 与 `RunStateSerializer.cs`（`saveVersion: 1`、`ulong` 字符串化、节点快照序列化/反序列化）
- [x] 2.4 扩展 `src/WenJianLu.Core/Run/RunState.cs` 与 `RunController.cs`：新增 `StartNewRunWithMeta`、`CaptureNodeSnapshot`、`RestoreFromSnapshot`（含前 4 脉修正与断点一致哈希）

## 3. 单元测试与 HeadlessCli 演示模式

- [x] 3.1 创建 `tests/WenJianLu.Core.Tests/Meta/MetaAndLoadoutTests.cs` 覆盖奇经八脉、结算、两步解锁与 12 点配装全部规则
- [x] 3.2 创建 `tests/WenJianLu.Core.Tests/Persistence/SavePersistenceTests.cs` 覆盖原子写入、`.bak` 损坏恢复、高版本拒绝及中局快照断点一致哈希
- [x] 3.3 扩展 `src/WenJianLu.HeadlessCli/Program.cs` 与 `HeadlessReplay.cs` 新增 `--scenario sprint5-meta`

## 4. Godot 4.8 灰盒破庙闭关界面与全链路验证

- [x] 4.1 创建 `godot/Scripts/UI/TempleGreyboxController.cs`、`godot/Scenes/TempleGreybox.tscn` 与 `godot/Tests/TestTempleGreyboxLayout.gd`（纯 Control 灰盒，零图片生成）
- [x] 4.2 全链路验收：`dotnet build`/`test` 全绿、5 个 `HeadlessCli` 场景通过、`check_godot_project.py` 0 错 0 警、Godot 4.8 无头测试全通过，随后归档 OpenSpec 并推送远端
