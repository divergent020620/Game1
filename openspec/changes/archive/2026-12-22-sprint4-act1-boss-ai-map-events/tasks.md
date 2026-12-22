# Tasks

## 1. 第一幕完整敌池与双 Boss 多阶段 AI 状态机

- [x] 1.1 扩展 `src/WenJianLu.Core/Data/`（`EnemyModels.cs`、`JsonDataLoader.cs`）、`Events/CombatEvent.cs`、`Deck/CardInstance.cs`、`Engine/`（`CombatState.cs`、`CombatEngine.cs`、`CombatStateHasher.cs`、`Actions/CombatActionContext.cs`），新增 `src/WenJianLu.Core/Domain/BossAiController.cs` 与 `godot/Data/enemies_act1.json`（第一幕 5 普通 + 2 精英 + 清风道长 / 玄机子双随机 Boss），编写 `tests/WenJianLu.Core.Tests/Domain/Act1EnemiesAndBossAiTests.cs` 验证全部 9 种敌人、半血非中断转阶段、平账改费、账本震碎算盘 -4 定力与玄机子破招回 2 气，`dotnet test` 通过且既有 333 条测试零回归。

## 2. 水墨卷轴大地图与第一幕 6 双态奇遇

- [x] 2.1 新增 `src/WenJianLu.Core/Map/MapModels.cs` 与 `InkScrollMapGenerator.cs`（严格使用 `MapRng` 生成 13 层无交叉平面 DAG、Boss 前必有客栈、中段必刷 `LAOWANG_HAMMER` 节点），编写 `tests/WenJianLu.Core.Tests/Map/InkScrollMapGeneratorTests.cs` 在 200 个种子上验证无死路、无孤岛、无边交叉与确定性哈希，`dotnet test` 通过。
- [x] 2.2 新增 `godot/Data/encounters_act1.json`（第一幕全部 6 个双态奇遇）及 `src/WenJianLu.Core/Encounters/`（`EncounterModels.cs`、`EncounterDataLoader.cs`、`EncounterResolver.cs`），编写 `tests/WenJianLu.Core.Tests/Encounters/Act1EncountersTests.cs` 验证 6 奇遇加载、窥真 60 线文本切换、特权选项解锁与老王支线 1/3 标记，`dotnet test` 通过。

## 3. 第一幕完整局内闭环与无头 CLI 复现

- [x] 3.1 新增 `src/WenJianLu.Core/Run/`（`RunState.cs`、`RunController.cs`）串联选路、战斗与三选一奖励、奇遇、客栈（休整/散功/融通）、鬼市与第一幕 Boss 胜利结算；扩展 `src/WenJianLu.HeadlessCli/` 新增 `--scenario sprint4-run --seed <ulong> --archetype <qingcheng|commoner>` 模式，并编写 `tests/WenJianLu.Core.Tests/Run/Act1RunLoopTests.cs` 验证完整局内流程与双跑确定性哈希一致，`dotnet test` 通过。

## 4. Godot 4.8 灰盒跑图与 Boss UI 升级

- [x] 4.1 升级 `godot/Scripts/CombatEventBridge.cs`、`CombatGreyboxController.cs`、`EnemyViewControl.cs` 支持第一幕 Boss 阶段/光环显示与清风/玄机子演示切换；新增 `godot/Scenes/RunGreybox.tscn`、`godot/Scripts/UI/RunGreyboxController.cs` 与 `godot/Tests/TestRunGreyboxLayout.gd`，在 `1280×720` 与 `1536×648` 双分辨率验证零越界且 `check_godot_project.py` 0 错误 0 警告。

## 5. 全链路集成验收

- [x] 5.1 执行 `dotnet build WenJianLu.sln`、`dotnet test WenJianLu.sln`、验证 `WenJianLu.Core.csproj` 零 Godot 引用、运行 `HeadlessCli`（`sprint1`、`sprint2`、`sprint3-bot`、`sprint4-run` 四模式复现）以及 Godot 4.8 无头冒烟（`Main.tscn`、`TestGreyboxUiLayout.gd`、`TestRunGreyboxLayout.gd` 均退出码 0）。
