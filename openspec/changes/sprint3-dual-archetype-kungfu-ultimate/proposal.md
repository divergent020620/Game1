# Proposal

## Why

Sprint 1 与 Sprint 2 已完成纯 C# 无头战斗内核、四大核心特色机制及 Godot 4.8 灰盒战斗 UI 验证，但当前仅有 6 张验证卡与白板牌，尚未形成完整可构筑的流派闭环与丹田内功/绝学成长体系。本变更严格对应根目录 `武侠卡牌策划案.md` 第四部分「12 周垂直切片（MVP）开发里程碑」中的 **Sprint 3（第 5~6 周）：双流派 48 卡与内功/绝学闭环**，旨在补齐青城剑脉 24 卡 + 凡人市井 24 卡全量配置、7 本双态内功（含主副修、临阵突破与散功底蕴继承）、1 号独立绝学槽与客栈武学融通，并通过 1,000 场无头 Bot 自动打牌压测证明零崩溃、零死循环。

## What Changes

- **双流派 48 卡全量数据表与「欠账」词条**：按 `武侠卡牌策划案.md` 完整录入 **青城剑脉 24 张双态卡**（`godot/Data/cards_qingcheng.json`）与 **凡人市井讨薪流 24 张双态卡**（`godot/Data/cards_commoner.json`），在 `WenJianLu.Core` 扩展支持「欠账」（`DEBT`）词条（市井牌 +1/层增伤、敌方非攻击回合末「拖欠加息 +2」、收势清算与翻倍）、全体目标 `ALL_ENEMIES`、能力牌 `POWER`、本回合减费与临时状态扩展。
- **丹田主/副内功槽、临阵突破与散功继承（`KungFuManager`）**：新增 `godot/Data/kungfu.json`（初始《庄稼把式吐纳》+ 青城 3 本 + 市井 3 本共 7 本双态内功），实现主修完整效果与辅修衰减倍率、基于 `EventBus` 自动推进并在战斗中途队首插队 `MidCombatBreakthroughAction` 的临阵突破升级，以及客栈散功重修（降窥真并在 ≥2 重时永久写入 `PermanentTraits` 畸变底蕴）。
- **1 号独立绝学槽与客栈武学融通（`UltimateSlotModule` & `MartialFusionService`）**：支持将 `canSlotAsUltimate: true` 的绝学牌装配进独立绝学槽（不占抽牌堆，经 `CastUltimate` 释放），并实现客栈「武学融通」将市井俗招与克系绝学拆解去魅生成无污染融合自创绝学（如《劈柴·断星式》）。
- **1,000 场双流派无头自动打牌 Bot 压测**：在 `WenJianLu.Core` / `WenJianLu.HeadlessCli` 新增确定性 Bot 压测运行器（`--scenario sprint3-bot --runs 1000`），覆盖青城低/高窥真与市井低/高窥真样本构筑，验收 1,000 场零空指针、零无限循环、牌区守恒并输出胜率与均回合统计。
- **Godot 4.8 灰盒 UI 升级（主协调 Agent 亲自实施）**：在 `CombatGreybox.tscn` 增补丹田主/副内功面板（含突破进度）、1 号独立绝学槽释放按钮、敌方「欠账」显示与青城/市井双流派切换试玩，并保持双分辨率无头布局测试零越界。

### Out of Scope（本期明确不做）

- **Sprint 4 内容**：第一幕完整 5 普通 + 2 精英 + 清风道长/玄机子双 Boss 多阶段 AI 状态机、水墨卷轴大地图生成器与 6 个双态奇遇事件。
- **Sprint 5~6 内容**：破庙败退结算、奇经八脉前 4 脉养成树、藏经阁 12 点悟性配装界面、`run_state.json`/`meta_save.json` 完整局内外持久化、正式商业水墨立绘/Shader 精修与 FMOD 音频。
- **少林骨甲流与唐门虫巢流**：按策划案 MVP 定界，留作正式版扩展。

## Capabilities

### New Capabilities

- `dual-archetype-48-cards`: 青城剑脉 24 卡 + 凡人市井 24 卡全量双态数据表、「欠账」因果债契词条、群攻/能力牌扩展结算，以及 1,000 场双流派无头 Bot 压测能力。
- `kungfu-and-ultimate-systems`: 丹田主/副内功槽（7 本双态内功）、基于事件总线的临阵突破自动升级、散功重修畸变底蕴继承、1 号独立绝学槽释放与客栈武学融通去魅能力。

### Modified Capabilities

- `greybox-combat-ui`: 扩展 Godot 4.8 灰盒战斗 UI 展示丹田主/副内功槽与突破进度、1 号独立绝学槽按钮、敌方「欠账」状态及双流派卡组切换试玩。

## Impact

- **纯 C# 内核、数据表、测试与 CLI（并行由多个常规 `deepseek-v4.1-flash[1M]` 实施）**：新增 `godot/Data/cards_qingcheng.json`、`cards_commoner.json`、`kungfu.json`，新增 `src/WenJianLu.Core/Domain/KungFuManager.cs`、`UltimateSlotModule.cs`、`MartialFusionService.cs`、`src/WenJianLu.Core/Simulation/CombatBotRunner.cs`，扩展 `Data/`、`Events/`、`Actions/`、`Engine/`、`HeadlessCli/` 与 `tests/WenJianLu.Core.Tests/`。
- **Godot 4.8 灰盒 UI（由主协调 Agent 亲自实施）**：扩展 `godot/Scripts/CombatEventBridge.cs`、`godot/Scripts/UI/` 与 `godot/Tests/TestGreyboxUiLayout.gd`。
- **向后兼容性**：Sprint 1 & Sprint 2 全部 229 条既有测试与 `HeadlessCli` `sprint1`/`sprint2` 模式 MUST 保持 100% 通过。
