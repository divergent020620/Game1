# Design

## Context

本设计服务于 `proposal.md` 中界定的《问剑录》Sprint 1（工程骨架与无头战斗内核），严格落实根目录 `武侠卡牌策划案.md` 的四层解耦架构与 `AGENTS.md` 中的本机环境约束（Godot `4.8.stable.mono` + `.NET 10 SDK 10.0.405`）。当前仓库尚无工程代码，需要从零建立兼顾纯 C# 高速压测与 Godot 4.8 C# 原生导出能力的目录结构、事件契约与确定性模拟基座。

## Goals / Non-Goals

**Goals:**
- 建立清晰的多项目 `.sln` 布局，使 `WenJianLu.Core` 在编译期即被物理隔离于 Godot 引擎之外。
- 建立可复用到 Sprint 2~6 的核心管线骨架：`CombatEngine`、`ActionQueue`、`EventBus`、`EffectResolver`、五区牌库模型、确定性 `RngContext` 与不可变 `CombatEvent` 契约。
- 为双态卡牌（`normalState` / `altState`）、连招角色（`comboRole`）、破招风格（`parryStyle`）与定力（`Posture`）在数据模型中预留强类型字段，确保 Sprint 2 接入时无需破坏性重构。
- 建立单向事件消费的最小 Godot 4.8 场景桥接，以及一键可运行的 `dotnet test`、无头 CLI 模拟与 Godot `--headless` 冒烟验证。

**Non-Goals:**
- 不实现 Sprint 2 的三段连招、四象破招、窥真 60 线实时切换、工钱账本与污染牌逻辑。
- 不实现正式 UI 布局、拖拽交互、Shader、Spine 动画、音频混音或 `run_state.json` / `meta_save.json` 完整局内外存档。
- 不做网络联机或多线程并发战斗引擎（单场战斗严格保持单线程确定性顺序结算）。

## Decisions

### 1. 解决方案与 Godot 工程目录布局
采用仓库根 `.sln` + 独立 `godot/` 宿主目录 + `godot/Data/` 作为静态 JSON 单一数据源：

```text
WenJianLu.sln
├── src/
│   ├── WenJianLu.Core/             # 纯 C# 类库 (net10.0，零 Godot 依赖)
│   └── WenJianLu.HeadlessCli/      # 命令行无头验证与回放入口 (net10.0)
├── tests/
│   └── WenJianLu.Core.Tests/       # xUnit 自动化测试与不变量/洗牌/确定性压测 (net10.0)
└── godot/                          # Godot 4.8 工程根目录 (project.godot)
    ├── project.godot
    ├── WenJianLu.Godot.csproj      # Godot.NET.Sdk/4.8.0 (net10.0)，引用 WenJianLu.Core
    ├── Data/                       # 静态 JSON 单一数据源 (res://Data/...)
    │   ├── cards_starter.json      # 初始 10 张无名白板牌定义 + 双态 Schema 骨架
    │   └── enemies_dummy.json      # Sprint 1 木桩敌人配置
    ├── Scenes/
    │   └── Main.tscn               # 最小主场景
    └── Scripts/
        ├── Main.cs                 # Godot 入口节点 (public partial class)
        └── CombatEventBridge.cs    # CombatEvent 单向消费桥接层
```

- **备选方案**：将 `project.godot` 放在仓库根目录。放弃原因：Godot 会扫描 `openspec/`、`.agents/`、`src/`、`tests/` 目录，且 Godot 默认 C# glob 容易与独立类库/测试项目重复编译同一 `.cs` 文件，维护成本高。
- **数据路径策略**：将静态 JSON 置于 `godot/Data/`，Godot 侧可直接通过 `res://Data/...` 加载并在后续导出打包中原生包含；`WenJianLu.Core` 仅接收文件路径或 JSON 文本/流，零 `res://` 耦合；测试与 CLI 直接读取 `godot/Data/`，保证单一数据源。

### 2. Headless Core 与 Presentation Layer 边界及 `CombatEvent` 契约
严格遵循单向数据流：**Presentation Layer 发送意图命令（Command）→ Headless Core 同步完成确定性结算 → Headless Core 返回不可变 `CombatEvent` 批次 → Presentation Layer 消费事件更新画面/日志**。

- **边界约束**：
  - `WenJianLu.Core` 严禁引用 `Godot` 命名空间；仅依赖 .NET 标准库（`System.Text.Json`、`System.Security.Cryptography` 等）。
  - 表现层只能通过 `CombatEngine` 公开命令方法（`StartCombat`、`PlayCard`、`EndPlayerTurn`）与只读查询接口（`GetSnapshot`、`ComputeStateHash`）交互，禁止暴露可变内部集合供表现层直接修改。
- **`CombatEvent` 契约**：
  - 所有事件继承不可变基类 `public abstract record CombatEvent(long Sequence, int TurnNumber, string EventType)`，序号在单场战斗内从 `1` 单调递增。
  - Sprint 1 冻结的核心事件集：
    - `CombatStartedEvent(Sequence, TurnNumber, MasterSeed, PlayerMaxHp, EnemyIds)`
    - `TurnStartedEvent(Sequence, TurnNumber, ActorSide, CurrentQi)`
    - `DeckReshuffledEvent(Sequence, TurnNumber, CardCount)`
    - `CardZoneChangedEvent(Sequence, TurnNumber, CardInstanceId, CardId, FromZone, ToZone, Reason)`
    - `CardDrawnEvent(Sequence, TurnNumber, CardInstanceId, CardId, BurnedToDiscard)`
    - `CardPlayedEvent(Sequence, TurnNumber, CardInstanceId, CardId, CostPaid, TargetEnemyIndex)`
    - `DamageDealtEvent(Sequence, TurnNumber, SourceId, TargetId, RawAmount, BlockedAmount, HpLoss, RemainingHp, RemainingBlock)`
    - `BlockGainedEvent(Sequence, TurnNumber, TargetId, Amount, TotalBlock)`
    - `EnemyIntentDeclaredEvent(Sequence, TurnNumber, EnemyId, IntentName, Style, Damage, Block)`
    - `TurnEndedEvent(Sequence, TurnNumber, ActorSide)`
    - `CombatEndedEvent(Sequence, TurnNumber, Outcome)`（`Victory` / `Defeat`）
    - `TriggerDepthCapReachedEvent(Sequence, TurnNumber, TriggerDepth, DepthCap, ProcessedActions, ActionBudget, SourceAction)`
  - 每次命令调用返回 `CommandResult(bool Accepted, string? RejectionReason, IReadOnlyList<CombatEvent> Events)`，既方便表现层按批次排队演出，也方便测试精准断言单次出牌产出的事件。

### 3. 确定性管线：`ActionQueue`、`EventBus`、`EffectResolver` 与五区牌库
- **五区牌库模型**：每张战斗内卡牌实例化为 `CardInstance(int InstanceId, CardDefinition Definition, bool Upgraded)`，牌区枚举为 `CardZone { DrawPile, Hand, Limbo, DiscardPile, ExhaustPile }`。所有迁移经由统一 `DeckZoneManager.Move(...)` 执行，单步内先移除原区再加入目标区，并内置不变量断言（每实例仅存于一个区域、总数守恒）。
- **FIFO `ActionQueue` 与双重熔断语义**：
  - `ActionQueue` 采用双端队列（`LinkedList<QueuedAction>`），每条入队项携带 `TriggerDepth`（由玩家出牌或回合推进直接生成的根动作为 `0`，由事件监听衍生的动作为 `parentDepth + 1`）。常规效果 `EnqueueTail`，高优先级反应（Sprint 2 的 `StaggerBreakAction`、`MidCombatBreakthroughAction`）支持 `EnqueueFront`。
  - 同时启用两道护栏：**衍生触发深度上限 `MaxTriggerDepth`（默认 `16`）** 与 **单次结算总处理动作数上限 `MaxActionsPerResolution`（默认 `128`）**。
  - **超限处置规则**：当任一新衍生动作满足 `triggerDepth > MaxTriggerDepth` 或当前结算周期 `processedActions >= MaxActionsPerResolution` 时，拒绝该动作入队、立即清空队列中所有剩余待执行的衍生动作（`TriggerDepth > 0`），并直接将 `TriggerDepthCapReachedEvent` 追加到输出事件流——**严禁经由 `CombatEventBus` 广播该告警事件**，确保熔断告警绝不产生二次触发。
- **`EventBus` 解耦**：
  - 核心内部维护同步、按注册顺序触发的轻量 `CombatEventBus`，订阅者可监听 `CombatEvent` 并通过受限上下文向 `ActionQueue` 插入衍生指令。Sprint 1 建立完整发布/订阅与清理机制，Sprint 2 六大子系统直接挂接其上。
- **`EffectResolver` 解释器**：
  - 基于操作码分发表（`Dictionary<string, IEffectHandler>`）解析 `CardEffectDef`，Sprint 1 注册 `DEAL_DAMAGE`、`GAIN_BLOCK`、`DRAW_CARDS`，未注册操作码在配置加载期即被 `JsonDataLoader` 拦截，避免运行期静默跳过。

### 4. 独立确定性 PRNG 与状态哈希
- **PRNG 算法选择**：在 `WenJianLu.Core` 内实现纯 C# **Xoshiro256\*\***（由 **SplitMix64** 对主种子加领域常量盐值初始化），生成三个完全独立实例：`MapRng`、`DeckRng`、`AiRng`。
  - **备选方案**：直接使用 `System.Random(seed)`。放弃原因：`System.Random` 在不同 .NET 版本间算法演进不承诺跨大版本比特级一致，且内部状态不可轻松序列化用于状态哈希与后续节点快照存档。
- **确定性状态哈希**：`CombatStateHasher` 将回合数、战斗阶段、玩家气血/架势/真气、敌方列表（ID/气血/架势/定力/意图指针）、五个牌区按序实例 ID 列表及三个 RNG 内部状态拼接为规范字节流，计算 SHA-256 十六进制字符串。相同种子与操作序列可实现比特级复现校验。

### 5. 数据表 JSON Schema 兼容性设计
- `godot/Data/cards_starter.json` 直接采用策划案 `cards.json` 的核心字段结构（`id`、`archetype`、`rarity`、`cardType`、`comboRole`、`parryStyle`、`canSlotAsUltimate`、`corruptionBehavior`、`normalState`、`altState`），Sprint 1 初始 10 张白板牌使用 `archetype: "NONE"`、`corruptionBehavior: "NONE"`、`normalState` 填满完整数据，`altState: null`。
- `godot/Data/enemies_dummy.json` 预留 `baseMaxHp`、`baseMaxPosture`、`normalName`、`corruptedName` 与 `loopActions` 循环意图数组，Sprint 1 提供「青城试剑木桩」（气血 45、定力 6，循环：轻拍 6 伤 → 蓄势 5 架势 → 重拍 8 伤），保证 10 张无名白板牌可以稳定完成至少 3 回合的攻防、抽牌与洗牌验证，同时也为 Sprint 4 Boss 多阶段状态机铺路。

### 6. 模块边界与文件归属（支持多 Agent 并行实施）
- `src/WenJianLu.Core/Rng/`：`DeterministicRng.cs`、`RngContext.cs`、`DeckShuffler.cs`（无内部依赖）。
- `src/WenJianLu.Core/Data/`：`CardModels.cs`、`EnemyModels.cs`、`JsonDataLoader.cs`、`StarterDeckBuilder.cs`（仅依赖 `System.Text.Json`）。
- `src/WenJianLu.Core/Events/`：`CombatEvent.cs`、`CombatEventBus.cs`（只读事件记录与同步总线，无状态依赖）。
- `src/WenJianLu.Core/Deck/`：`CardInstance.cs`、`CardZone.cs`、`DeckZoneManager.cs`（依赖 `Rng/` 与 `Data/`）。
- `src/WenJianLu.Core/Actions/`：`ICombatAction.cs`、`ActionQueue.cs`、`EffectResolver.cs`（依赖 `Events/`、`Data/`、`Deck/`）。
- `src/WenJianLu.Core/Engine/`：`CombatState.cs`、`CommandResult.cs`、`CombatStateHasher.cs`、`CombatEngine.cs`（组合上述子模块并对外提供唯一命令入口）。
- `src/WenJianLu.HeadlessCli/` 与 `godot/Scripts/`：分别作为 CLI 与 Godot 4.8 表现层消费者，仅调用 `Engine/` 与 `Data/` 公开契约，可与 `WenJianLu.Core.Tests` 独立并行开发。

## Risks / Trade-offs

- **[Risk] 本机 `dotnet --info` 存在 Windows workload 初始化 `NullReferenceException`（退出码 1）** → **Mitigation**：所有验证脚本与任务验收均采用 `dotnet --version`、`dotnet --list-sdks`、`dotnet build`、`dotnet test`，不依赖 `dotnet --info`；已在 `AGENTS.md` 明确记录。
- **[Risk] Godot 4.8 C# 首次打开或命令行运行前若未先执行 `dotnet build`，可能找不到编译产物导致脚本加载失败** → **Mitigation**：验收流程强制先执行 `dotnet build WenJianLu.sln`，再执行 `Godot_v4.8-stable_mono_win64_console.exe --headless --path godot --quit-after 120`，并在日志中正则检查主场景桥接完成标记且零 `ERROR:` / `SCRIPT ERROR`。
- **[Risk] 牌区操作疏漏导致卡牌重复或丢失** → **Mitigation**：统一通过 `DeckZoneManager` 封装所有牌区迁移，并在单元测试中加入 10,000 次随机合法操作 Bot 不变量测试，确保每步牌数与唯一实例 ID 100% 守恒。
- **[Risk] Godot `res://` 路径与纯 C# 文件系统路径在无头模式下可能出现工作目录差异** → **Mitigation**：`CombatEventBridge` 在 Godot 内通过 `ProjectSettings.GlobalizePath("res://Data")` 或 `Godot.FileAccess` 读取 JSON 文本后以纯字符串交给 `WenJianLu.Core` 的 `JsonDataLoader`，彻底消除核心层对文件系统路径的硬编码假设。
