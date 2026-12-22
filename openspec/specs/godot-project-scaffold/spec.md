# godot-project-scaffold Specification

## Purpose

定义《问剑录》Godot 4.8（.NET 10 / C#）工程脚手架、纯 C# 无头内核的零引擎依赖边界，以及表现层单向消费战斗事件与无头自动化冒烟验证契约。

## Requirements

### Requirement: 纯 C# 无头核心零引擎依赖边界
`WenJianLu.Core` 类库 MUST 作为独立纯 C# 项目编译运行，严禁引用 `Godot.NET.Sdk`、`GodotSharp` 或任何 Godot 场景树、节点与渲染 API。所有战斗单元测试与命令行无头模拟器 MUST 仅依赖 .NET 10 运行时即可执行，无需启动 Godot 编辑器或运行时。

#### Scenario: 脱离 Godot 独立编译并运行核心测试
- **WHEN** 在命令行执行针对核心类库与测试项目的 `dotnet build` 与 `dotnet test`
- **THEN** 编译与全部自动化测试均退出码为 0，且检查 `WenJianLu.Core.csproj` 不含任何 Godot 程序集或 SDK 引用

### Requirement: Godot 4.8 C# 宿主工程与单向事件消费桥接
Godot 宿主工程 MUST 使用 `Godot.NET.Sdk/4.8.0` 与 `net10.0` 目标框架，并项目引用 `WenJianLu.Core`。主场景挂载的 C# 节点脚本 MUST 声明为与文件名同名的 `public partial class`，通过调用内核命令接口并单向消费返回的不可变 `CombatEvent` 批次来更新表现或输出日志，严禁在表现层脚本中直接改写内核私有规则状态。

#### Scenario: Godot 主场景通过事件桥接完成一次最小无头木桩战演练
- **WHEN** Godot 主场景启动并触发最小表现层桥接脚本
- **THEN** 桥接脚本加载静态 JSON 配置、驱动 `WenJianLu.Core` 执行一次确定性木桩战并逐条消费 `CombatEvent` 输出结构化摘要，全程未直接篡改核心规则状态

### Requirement: 全链路自动化构建与 Godot 无头冒烟验证
整个解决方案 MUST 支持从仓库根目录一键 `dotnet build` 与 `dotnet test` 通过；命令行无头入口 MUST 能执行 10 张无名白板牌的 3 回合木桩战并打印事件摘要与最终状态哈希；使用本机 Godot 4.8 Console 可执行文件对 Godot 工程目录运行 `--headless --path <godot_dir> --quit-after 120` 冒烟启动时，进程 MUST 以退出码 0 正常退出，控制台输出 MUST 包含主场景桥接完成标记且不得包含 `ERROR:` 或 `SCRIPT ERROR`。

#### Scenario: 命令行无头验证 3 回合白板木桩战
- **WHEN** 运行命令行无头验证入口并指定确定性种子（如 `--seed 202601`）
- **THEN** 进程退出码为 0，标准输出清晰列出 3 个回合的抽牌、出牌、伤害/架势结算、敌方行动与可复现最终状态哈希

#### Scenario: Godot 4.8 无头冒烟启动零报错
- **WHEN** 在完成 `dotnet build` 后使用 Godot 4.8 Mono Console 以 `--headless --path godot --quit-after 120` 启动主场景
- **THEN** Godot 进程以退出码 0 退出，控制台输出包含主场景桥接完成标记且不存在任何 `ERROR:` 或 `SCRIPT ERROR`
