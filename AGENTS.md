# 项目总规则

## 1. 项目概览

《问剑录》是一款克苏鲁武侠讨薪题材 Roguelike 爬塔卡牌游戏。完整设计源以根目录 [`武侠卡牌策划案.md`](武侠卡牌策划案.md) 为准；实现、提案和评审不得与策划案及已批准规范相冲突。

## 2. 本机开发环境与验证命令

已在本机验证的环境（Windows x64）：

- **.NET SDK**：8.0.428（按需求安装）与 10.0.405（Godot 4.8 C# 所需）；另有旧版 6.0.428。安装根目录：`C:\Program Files\dotnet`，CLI：`C:\Program Files\dotnet\dotnet.exe`。
- **Godot**：4.8.stable.mono.official.6b1d9928d（Mono / .NET 版）。
  - GUI：`C:\Users\27404\AppData\Local\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64.exe`
  - Console：`C:\Users\27404\AppData\Local\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe`
- 用户级 PATH 已追加 `C:\Program Files\dotnet` 与上述 Godot 安装目录，原有 PATH 条目保留。winget 的 `godot` / `godot_console` 别名未创建；使用完整 exe 名或上述路径。
- 前置工具：OpenSpec CLI 2.4.1、Node.js v24.14.1、pnpm 11.7.0。

常用检查与无头命令：

```powershell
dotnet --version
dotnet --list-sdks
dotnet --info
Godot_v4.8-stable_mono_win64.exe --version
Godot_v4.8-stable_mono_win64_console.exe --headless --version
# 在项目根目录导入资源并检查编辑器启动；项目建立后使用
Godot_v4.8-stable_mono_win64_console.exe --headless --editor --path . --quit
# 运行项目的无头主场景；按项目实际入口和测试框架调整
Godot_v4.8-stable_mono_win64_console.exe --headless --path . --quit
```

本机验证记录：`dotnet --version` 返回 `10.0.405`，`dotnet --list-sdks` 列出 6.0.428、8.0.428、10.0.405；Godot Console 的 `--headless --version` 成功返回 `4.8.stable.mono.official.6b1d9928d`（退出码 0）。**当前 `dotnet --info` 有本机异常**：虽打印 SDK 及运行时清单，但以退出码 1 结束，并报告 `Microsoft.DotNet.Cli.Installer.Windows.InstallerBase` 类型初始化中的 `NullReferenceException`。在此问题修复前，以 `dotnet --version` 与 `dotnet --list-sdks` 核验 SDK；不得将 `--info` 记为通过。

## 3. 技术栈与工程架构铁律

### 技术栈

- 引擎：Godot 4.x；游戏逻辑使用 C# / .NET。
- 确保目标 Godot 版本所需 .NET SDK 已安装。Godot 4.8 使用 .NET 10 SDK；SDK 8 仍保留用于兼容需要 .NET 8 的工具或分支。

### 四层解耦架构

1. **Data Layer**：JSON 配置、`RunState` / `MetaSave`；随机性使用独立种子流 `MapRng`、`DeckRng`、`AiRng`，避免子系统争用同一 RNG。
2. **Headless Core**：独立纯 C# 类库；不得依赖 Godot 渲染、场景树或 UI 节点，必须可脱离画面进行确定性模拟与验证。
3. **Domain Systems**：通过事件总线解耦六大子系统：三段连招、定力破招、窥真双态、内功突破与散功、工钱账本、Boss AI 状态机。
4. **Presentation Layer**：消费 `CombatEvent` 队列并逐帧演出；不得反向承载或改写核心规则状态。

### 三条工程红线

- 双态异变使用**单张水墨基础图 + Shader 驱动异变层**，避免重复制作两套完整立绘。MVP 玩法验证阶段保持灰盒界面、暂不生成图片资源；后期进入正式美术阶段（Sprint 6）时，优先利用本机 RTX 4090 + Flux 生成单张水墨基础图，再由 Shader 驱动双态异变层。
- 手牌 UI 必须清晰表达三段连招的起手、承接、收势顺序与当前状态。
- 局内存档采用节点快照 `run_state.json`，记录战斗开局前及离开地图节点时的状态；不序列化回合内细粒度动作队列。

## 4. OpenSpec 与项目技能目录

- 项目级 OpenSpec 配置：`openspec/config.yaml`，工作语言为简体中文（`zh-CN`）。
- 重大功能开发优先采用 OpenSpec 提案 → 规范 → 设计 → 任务 → 实施流程；实施与策划案、架构边界和既有规范保持一致。
- 项目技能位于 `.agents/skills/`，并同步到 `.claude/skills/`。当前目录含 **7 个 OpenSpec 技能、15 个通用游戏开发技能、10 个 Godot 4 技能、1 个跨会话交接技能（`handoff`）**；技能清单及锁定信息见根目录 `skills-lock.json`。

## 5. 多 Agent 委托与分工规范

- **分工策略（用户明确偏好）**：
  - **纯逻辑与数据主力（`claudeAgent` / DeepSeek `deepseek-v4.1-flash[1M]`）**：日常非视觉类执行任务（纯 C# 无头核心逻辑、数据表 JSON、单元测试、CLI 工具与压测脚本等）优先委托给 `claudeAgent`，**鼓励按文件/模块无冲突边界并发派发多个 `claudeAgent` 并行推进**（默认使用常规 `deepseek-v4.1-flash[1M]`，少用 `deepseek-v4.1-flash-fast`，勿硬编码 `claude-sonnet-*` 等未接入模型）。**严禁将前端 UI、Godot 场景/界面、Shader、动画演出、图片/美术资源等视觉与表现层任务交给 DeepSeek。**
  - **主协调与前端/视觉主导（Antigravity / Gemini）**：负责需求对齐、OpenSpec 规范把控、接口边界与任务拆解、所有 Godot UI/Control 布局、手牌连招视觉语法、双态 Shader、动画演出，以及日常代码审查与最终验收。**严禁调用反重力内置 `image-generator` 消耗反重力生图额度**：后续所有游戏美术资产仅使用本机 RTX 4090 ComfyUI FLUX.1-dev FP8（零额度）或用户自己的 Gemini 网页/API 额度生成。
  - **极少动用顶级兜底（`codex` / GPT `gpt-6.3-astra`）**：日常不常规调用 `gpt-6.3-astra`（包括常规评审），**仅在主协调 Agent 与 DeepSeek 真正遇到搞不定的疑难阻塞或顽固 Bug 时才请教兜底**。
- 子 Agent 只执行分派范围，不嵌套启动子代理；交付前必须运行与改动对应的实际命令并报告结果。
- 涉及多个 Agent 时先明确接口、文件归属和验收标准；主协调 Agent 汇总并检查整合结果。

## 6. Git 版本管理与远端推送

- 远端仓库：`origin` = `https://github.com/divergent020620/Game1.git`（主分支 `main`）。
- 仓库级代理已配置在 `.git/config`：`http.proxy` / `https.proxy` = `http://127.0.0.1:17890`。
- `.gitignore` 已忽略 `.NET` 构建产物（`bin/`、`obj/`、`TestResults/`）与 Godot 缓存（`.godot/`）；每个 Sprint 验收全绿后统一提交并推送到 `origin/main`。
