# Proposal: Sprint 5 — 破庙养成、奇经八脉、藏经阁配装与原子存档

## Why

Sprint 4 已跑通第一幕完整 Roguelike 单局闭环，但尚未具备局外成长循环（破庙结算、奇经八脉前 4 脉养成树与 5~8 脉旧日印记翻转接口、藏经阁两步解锁与 12 点悟性开局配装）以及跨局/中途恢复所需的原子版本化持久化能力（`meta_save.json` 与 `run_state.json`）。本变更在保持纯逻辑与灰盒 Control UI 约束（不生成任何图片/美术资产）的前提下，补齐 Sprint 5 全部闭环能力。

## What Changes

- **破庙结算与奇经八脉养成（`WenJianLu.Core/Meta`）**：实现局末结算（发放「实战感悟」与「武学残卷」，含窥真 ≥ 60 额外残卷加成并记录已见过牌/内功）、8 条经脉 × 3 重完整目录与前置校验、前 4 脉局内修正聚合，以及第 7/8 脉旧日印记翻转状态接口。
- **藏经阁两步解锁与 12 点悟性开局配装（`WenJianLu.Core/Meta`）**：实现「局内见过 → 消耗残卷解锁」两步协议（严禁 `ULTIMATE` 与 `LEGENDARY` 进入开局配装）、12 点悟性预算硬性校验与自定义起手牌组/内功/信物构建。
- **原子版本化存档与节点快照恢复（`WenJianLu.Core/Persistence`）**：实现 `.tmp → .bak → target` 原子写入、损坏主档回退 `.bak`、高版本存档拒绝（`SaveVersionTooNewException`），并将 `meta_save.json` 与 `run_state.json` 接入 `RunController`（含 `DeterministicRng.RestoreState` 保证断点恢复后哈希 100% 一致）。
- **CLI 与 Godot 4.8 灰盒破庙闭关界面**：新增 `HeadlessCli --scenario sprint5-meta` 演示闭环，以及纯 Control 灰盒场景 `godot/Scenes/TempleGreybox.tscn`、`TempleGreyboxController.cs` 与多分辨率无头布局自检 `TestTempleGreyboxLayout.gd`。

## Capabilities

### New Capabilities

- `meta-temple-and-meridians`: 破庙局末结算、实战感悟/武学残卷经济、奇经八脉 8 脉 3 重养成树及前 4 脉局内修正与第 7/8 脉旧日印记翻转接口。
- `library-codex-and-loadout`: 藏经阁图鉴两步解锁、禁用绝学/金内功护栏与 12 点悟性预算开局配装构建。
- `atomic-save-persistence`: `meta_save.json` 与节点级 `run_state.json` 的原子写入、`.bak` 损坏回退、版本前向保护与 `RunController` 断点无损恢复。

### Modified Capabilities

- `greybox-combat-ui`: 扩展纯 Control 灰盒界面集合，新增破庙闭关/奇经八脉/藏经阁 12 点配装灰盒场景 `TempleGreybox.tscn` 与多分辨率无头布局校验脚本。

## Impact

- 纯 C# 核心库新增 `src/WenJianLu.Core/Meta/`、`src/WenJianLu.Core/Persistence/`，扩展 `DeterministicRng`、`RunState`、`RunController`，继续保持零 Godot 依赖。
- 单元测试新增 `tests/WenJianLu.Core.Tests/Meta/MetaAndLoadoutTests.cs` 与 `tests/WenJianLu.Core.Tests/Persistence/SavePersistenceTests.cs`。
- `WenJianLu.HeadlessCli` 新增 `--scenario sprint5-meta`。
- Godot 工程新增 `godot/Scripts/UI/TempleGreyboxController.cs`、`godot/Scenes/TempleGreybox.tscn`、`godot/Tests/TestTempleGreyboxLayout.gd`；不生成任何图片资产。
