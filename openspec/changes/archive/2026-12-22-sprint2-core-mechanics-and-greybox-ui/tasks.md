# Tasks

## 1. 数据层扩展与 Sprint 2 验证卡池（`claudeAgent` DeepSeek 主力）

- [x] 1.1 扩展 `src/WenJianLu.Core/Data/` 强类型模型与 `JsonDataLoader`（向后兼容 Sprint 1 全部 JSON 字段，支持可选 `isPollution`/`unplayable`/`exhaustOnPlay`/`retainInHand`、敌方 `corruptedMaxPosture`/`baseBoneArmor`/`onStaggerBreakSelfDamage`/`onFastHitInjectCardId`，以及递归校验 Sprint 2 原子操作码与 `CONDITIONAL`/`BRANCH_DAMAGE`），新增 `godot/Data/cards_sprint2.json`（含拔剑式/剥皮引、云龙三折/逆骨三错、归鞘斩/合棺斩、青城听风架/骨节逆折架、剑脊格挡/黑墨凝盾、柴刀劈硬木/顺纹解牛刀与 3 类污染牌 `pol_whisper`/`pol_egg`/`pol_madness`）及 `godot/Data/enemies_sprint2.json`（青城闭关剑童/剑骨寄生体、外门试剑木偶/缝合工友傀儡、虫侍），并在 `tests/WenJianLu.Core.Tests/Data/` 补齐加载与非法嵌套分支快速失败单测，运行 `dotnet test` 确认新旧测试全通过。

## 2. 四大领域子系统实现（`claudeAgent` DeepSeek 主力）

- [x] 2.1 在 `src/WenJianLu.Core/Events/` 补充 Sprint 2 不可变事件 record（连招、资源、招架、定力/破招、窥真/跨线、账本/核对、污染注入/焚毁、状态与召唤）及 `ComboStage` 等枚举；在 `src/WenJianLu.Core/Domain/ComboTracker.cs` 实现三段连招状态机（`IDLE → OPENED → CHAINED → FINISHED`、`ChainCount`、`KeepChainOnDefend` 与 `PreserveFirstFinisher` 修饰器位），并在 `tests/WenJianLu.Core.Tests/Domain/ComboTrackerTests.cs` 验证起手→承接→收势、直接承接不触发、防御/收势保留修饰器与回合重置，`dotnet test` 通过。
- [x] 2.2 在 `src/WenJianLu.Core/Domain/InsightService.cs` 与 `WageLedgerModule.cs` 实现窥真 60 线双态服务（`CORRUPT` 与 `AWAKEN_PURIFY` 双轨解析、跨线判定）及工钱账本模块（破招/击杀积怨念、上限钳制、消费怨念与债契清算下次攻击无视护盾/骨甲 + 真实伤害标记），并在 `tests/WenJianLu.Core.Tests/Domain/InsightAndLedgerTests.cs` 覆盖 59→61 跨线切换、市井去魅觉醒、怨念上下限与拒绝校验，`dotnet test` 通过。
- [x] 2.3 在 `src/WenJianLu.Core/Domain/PostureParryResolver.cs` 实现四象招架监听表（柔劲破刚劲、刚劲反快攻、回合开始清空）与定力削减判定逻辑，并在 `tests/WenJianLu.Core.Tests/Domain/PostureParryResolverTests.cs` 验证刚柔匹配、多段快攻逐段反震与定力归零破招触发条件，`dotnet test` 通过。

## 3. 无头战斗引擎 7 步管线与污染牌整合（`claudeAgent` DeepSeek 主力）

- [x] 3.1 扩展 `src/WenJianLu.Core/Deck/` 支持动态分配唯一 `InstanceId` 注入污染牌（`InjectCard`）、焚毁手牌污染牌（`BurnPollution`）、保留手牌标记（`RetainInHand`）以及不可变快照 `CardInstanceSnapshot`（隔离 `RuntimeCounter` 活卵回合计数防止污染历史快照），并在 `tests/WenJianLu.Core.Tests/Deck/` 验证动态注入、焚毁与快照隔离后五区牌数及唯一 ID 守恒，`dotnet test` 通过。
- [x] 3.2 扩展 `src/WenJianLu.Core/Actions/EffectResolver.cs` 与 `src/WenJianLu.Core/Engine/`（`CombatState`、`CombatEngine`、`CombatStateHasher`）接入统一 7 步确定性结算管线：`StartCombat` 递归校验 `normalState` 与非空 `altState`；`PlayCard` 锁定有效双态快照校验 `Unplayable`/费用/递归目标并扣费；单动作后严格按“死亡与胜负截断 → 存活敌方定力归零队首插队 `StaggerBreakAction` → 窥真跨 60 线双向刷新（定力上限钳制不误破招）”核验；回合末先逐张结算【呓语】穿透伤害（致死即刻截断【活卵】孵化）再结算【活卵】与弃牌；接入 `AuditLedger()` 命令与扩展状态哈希；在 `tests/WenJianLu.Core.Tests/Engine/` 完成端到端连招/破招/跨线双向切换/呓语致死截断/账本/污染单测、双跑逐字节复现测试与 10,000 次含 Sprint 2 机制 Bot 压测，且 Sprint 1 原有 90 条测试零回退，`dotnet test WenJianLu.sln` 全量通过。
- [x] 3.3 扩展 `src/WenJianLu.HeadlessCli/` 新增 `--scenario sprint2` 演示模式，跑通“拔剑式→云龙三折→归鞘斩连招 + 柔劲破招门户大开 + 跨 60 线异变 + 工钱账本【核对账目】焚毁污染牌”，连续执行两次 `dotnet run --project src/WenJianLu.HeadlessCli -- --scenario sprint2 --seed 202602` 确认退出码 0 且 `FinalStateHash` 完全一致。

## 4. Godot 4.8 灰盒可交互战斗 UI（主协调 Agent 亲自实施，严禁交给 DeepSeek）

- [x] 4.1 配置 `godot/project.godot` 视口与拉伸参数（`1280×720`、`canvas_items`、`expand`），扩展 `godot/Scripts/CombatEventBridge.cs` 暴露只读双态视图查询、手牌/目标出牌、结束回合、【核对账目】与演示场景启动接口（严格单向消费 `CombatEvent`、零核心状态反写），运行 `dotnet build godot/WenJianLu.Godot.csproj` 确认零错误。
- [x] 4.2 实现 `godot/Scenes/CombatGreybox.tscn` 及 `godot/Scripts/UI/` 下 `public partial class` 控件（`GreyboxThemeFactory.cs`、`CardViewControl.cs`、`EnemyViewControl.cs`、`CombatGreyboxController.cs`），落地手牌三段连招视觉语法（`OPENED` 时承接牌青色墨环高亮、`CHAINED` 时收势牌炽金/猩红墨焰高亮）、窥真破 60 线宣纸淡墨↔暗红渗血与市井炽白朱砂实时卡面/敌人改写、工钱账本按钮与可交互出牌流程，并保持 `Main.tscn` 兼容既有冒烟标记；运行 `dotnet build WenJianLu.sln` 确认零错误。
- [x] 4.3 在 `CombatGreyboxController` 上暴露 Variant 安全的无头验证方法 `RunSprint2DemoAndAssertState()`（返回 `Godot.Collections.Dictionary`，严禁跨语言传 .NET 泛型），并编写运行 `godot/Tests/TestGreyboxUiLayout.gd`（在 `1280×720` 与 `1536×648` 视口下校验所有可见 `Control` 不越界并验证连招高亮/破招/跨 60 线/账本断言全通过），同时运行 `python .agents/skills/godot-nodes-scenes/scripts/check_godot_project.py godot` 确认 0 错误 0 警告。

## 5. 全链路集成验收与 Codex 代码审核

- [x] 5.1 执行根目录 `dotnet build WenJianLu.sln`、`dotnet test WenJianLu.sln`、核验 `WenJianLu.Core.csproj` 零 Godot 引用、运行 `HeadlessCli`（Sprint 1 与 Sprint 2 双模式复现）、运行 Godot 4.8 无头冒烟（`Main.tscn` 与 `TestGreyboxUiLayout.gd` 均退出码 0 且零 `ERROR:`/`SCRIPT ERROR`），并由 Codex（`gpt-6.3-astra`）完成核心机制与边界评审。

## Workflow follow-up

- 验收通过后按 OpenSpec 流程同步/归档 `sprint2-core-mechanics-and-greybox-ui`，随后启动 Sprint 3（双流派 48 卡全量录入、内功突破与散功、独立绝学槽与客栈融通）。
