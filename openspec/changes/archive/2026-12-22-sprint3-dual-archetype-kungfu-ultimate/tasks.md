# Tasks

## 1. 数据扩展与双流派 48 卡 + 7 内功配置（多路 `deepseek-v4.1-flash[1M]` 并行）

- [x] 1.1 扩展 `src/WenJianLu.Core/Data/`（`CardModels.cs`、`JsonDataLoader.cs`、`KungFuModels.cs`、`KungFuDataLoader.cs`）支持 Sprint 3 全部原子操作码（`APPLY_DEBT`、`DOUBLE_DEBT`、`CONSUME_DEBT_DAMAGE`、`HEAL`、`GAIN_QI`、`MODIFY_NEXT_CARD_COST`、`PULL_CARD`、`DISCARD_CARDS`、`CLEANSE_SELF_DEBUFF`、`REGISTER_POWER`、`GRANT_LEDGER_GRUDGE`、`BREAK_ALL_BLOCK` 与 `ALL_ENEMIES`/`RANDOM_ENEMY`/动态缩放字段）、多卡表合并 `MergeCardCatalogs`，以及 `godot/Data/kungfu.json`（7 本双态内功）加载与校验单测，`dotnet test` 通过。
- [x] 1.2 按 `武侠卡牌策划案.md` 完整录入青城剑脉 24 张双态卡 `godot/Data/cards_qingcheng.json`（10 普通 + 12 稀有 + 2 绝学，含低/高窥真双态与样本构筑），并在 `tests/WenJianLu.Core.Tests/Data/QingChengCardsTests.cs` 验证 24 张全量加载、品质分布与绝学槽标记，`dotnet test` 通过。
- [x] 1.3 按 `武侠卡牌策划案.md` 完整录入凡人市井讨薪流 24 张双态卡 `godot/Data/cards_commoner.json`（10 普通 + 12 稀有 + 2 绝学，全部为 `AWAKEN_PURIFY` 拒绝异化觉醒），并在 `tests/WenJianLu.Core.Tests/Data/CommonerCardsTests.cs` 验证 24 张全量加载、去魅觉醒与绝学槽标记，`dotnet test` 通过。

## 2. 内功突破/散功、独立绝学槽与武学融通领域模块（`deepseek-v4.1-flash[1M]` 并行）

- [x] 2.1 在 `src/WenJianLu.Core/Events/` 新增 `KungFuBreakthroughEvent`、`UltimateCastEvent`、`PowerRegisteredEvent`、`DebtAccruedEvent`；实现 `src/WenJianLu.Core/Domain/KungFuManager.cs`（主/副修槽、衰减倍率、双态切换、临阵突破进度与触发、散功降窥真与 `PermanentTraits` 永久继承）、`UltimateSlotModule.cs`（1 号独立绝学槽装备/冷却/减 CD）与 `MartialFusionService.cs`（市井俗招 + 克系绝学去魅融通生成《劈柴·断星式》等自创绝学），并编写 `tests/WenJianLu.Core.Tests/Domain/KungFuAndUltimateTests.cs` 全覆盖测试，`dotnet test` 通过。

## 3. 无头战斗引擎整合与 1,000 场双流派 Bot 压测（`deepseek-v4.1-flash[1M]` 并行）

- [x] 3.1 扩展 `src/WenJianLu.Core/Actions/EffectResolver.cs` 与 `src/WenJianLu.Core/Engine/`（`CombatState.cs`、`CombatEngine.cs`、`CombatStateHasher.cs`）：完整支持欠账增伤/拖欠加息/清算、全体/随机目标、能力牌 `POWER`、回血/回气/减费/拉牌、内功主副修事件绑定与 `MidCombatBreakthroughAction` 队首插队、永久散功底蕴生效、《人间烟火经》永久去魅锁死，以及 `CastUltimate(targetEnemyIndex)`；在 `tests/WenJianLu.Core.Tests/Engine/Sprint3CombatIntegrationTests.cs` 验证青城/市井 48 卡代表机制、临阵突破、散功底蕴、绝学槽与融通绝学实战，且 Sprint 1 & 2 原有 229 条测试零回归，`dotnet test` 通过。
- [x] 3.2 实现 `src/WenJianLu.Core/Simulation/CombatBotRunner.cs` 与 `src/WenJianLu.HeadlessCli/` `--scenario sprint3-bot --runs 1000 --seed <ulong>` 模式，覆盖青城低/高窥真与凡人市井低/高窥真 4 套构筑连续模拟 1,000 场战斗，在 `tests/WenJianLu.Core.Tests/Simulation/BotSimulationTests.cs` 与 CLI 双跑中验证零崩溃、零死循环、牌区守恒且汇总哈希 100% 一致。

## 4. Godot 4.8 灰盒 UI 升级（主协调 Agent 亲自实施，严禁交给 DeepSeek）

- [x] 4.1 扩展 `godot/Scripts/CombatEventBridge.cs` 与 `godot/Scripts/UI/`（`CombatGreyboxController.cs`、`EnemyViewControl.cs`、`GreyboxThemeFactory.cs`），新增丹田主/副内功槽与临阵突破进度展示、1 号独立绝学槽按钮、敌方「欠账」层数显示与「青城剑脉 / 凡人市井」流派切换试玩，同步升级 `godot/Tests/TestGreyboxUiLayout.gd` 在 `1280×720` 与 `1536×648` 验证新 UI 零越界、绝学槽可释放且 `check_godot_project.py` 0 错误 0 警告。

## 5. 全链路集成验收

- [x] 5.1 执行根目录 `dotnet build WenJianLu.sln`、`dotnet test WenJianLu.sln`、验证 `WenJianLu.Core.csproj` 零 Godot 引用、运行 `HeadlessCli`（`sprint1`、`sprint2` 与 `sprint3-bot --runs 1000` 三模式复现），以及 Godot 4.8 无头冒烟（`Main.tscn` 与 `TestGreyboxUiLayout.gd` 均退出码 0 且零 `ERROR:`/`SCRIPT ERROR`）。

## Workflow follow-up

- 验收通过后按 OpenSpec 流程同步/归档 `sprint3-dual-archetype-kungfu-ultimate`，并启动 Sprint 4（第一幕完整敌池、双 Boss AI 状态机、水墨卷轴大地图与 6 个双态奇遇）。
