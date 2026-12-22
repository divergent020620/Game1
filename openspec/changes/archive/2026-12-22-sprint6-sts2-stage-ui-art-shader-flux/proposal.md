# Proposal: Sprint 6 Phase 1 — StS2 发售级舞台 UI、首批水墨核心美术、双态 Shader 与本机 4090 Flux 批量管线

## Why

Sprint 1~5B 已完成纯逻辑与可游玩闭环，但灰盒表单式界面远未达到发售级精品独游（《杀戮尖塔 2》）的视觉与体验标准：
1. 战斗界面右侧 300px 固定日志栏挤压主舞台，缺少主角与敌人的人物形象站位、场景背景槽与卡面插画框；
2. 卡牌未明确体现“费用即真气”（缺少与卡面角标呼应的左下角真气能量球），且缺少完整清晰的中文规则效果描述与关键词提示；
3. 缺少新手指引与术语解释气泡，初次上手容易摸不着头脑；
4. 尚未接入单张水墨底图 + 双态异变 Shader 以及本机 RTX 4090（24 GB 显存、C 盘 151.2 GB 可用空间）的本地 Flux 批量生图管线。

本变更对应 [`武侠卡牌策划案.md`](../../../武侠卡牌策划案.md) 的美术架构红线（单张水墨底图 + Shader 驱动双态异变）与 Sprint 6 视觉表现里程碑。

### Out of Scope
- 音频与 BGM 混音系统（留待 Sprint 6 Phase 2）。
- 第二幕、第三幕新增地图与敌人。

## What Changes

- **首批统一风格水墨核心美术 + 双态异变 Shader**：使用 Nano Banana（`image-generator`）生成首批 15 张暗黑水墨武侠克苏鲁基准图（青城山门背景、破庙背景、主角立绘、6 位第一幕核心敌人与 Boss 立绘、6 张代表卡牌插画），建立 `asset_manifest.json` 与 `ArtAssetRegistry.cs` 自动匹配回退机制，并编写 `dual_state_ink_mutation.gdshader`。
- **完整卡牌规则描述与关键词体系（Headless Core）**：扩展 `EffectiveCardView` 增加 `RulesDescription` 与 `KeywordIds`，动态呈现全部中文规则效果与增减益数值。
- **《杀戮尖塔 2》发售级 UI 重构**：
  - 撤掉常驻右侧 300px 日志栏改为顶栏可折叠战报抽屉，释放 65% 主舞台空间；
  - 左侧 `PlayerStageControl`（主角全身立绘 + 气血/架势/状态/内功）与右侧 `EnemyViewControl`（大号意图图标 + 可直接点击/拖拽锁定的敌人立绘 + 气血/定力条，砍掉丑陋的「锁定为目标」按钮）；
  - 左下角发光圆形「真气」能量球 (`QiOrbControl`) 与卡牌左上角真气角标统一视觉语言；
  - 标准竖版卡牌 (`CardViewControl`)：真气角标 + 卡名 + 16:10 插画框 + 连招丝带 + 完整规则文本（砍掉底部突兀的「拖拽/出牌」按钮）；
  - 新增 `KeywordTooltipPanel` 关键词悬停气泡与 `TutorialOverlayControl` 3 步新手指引。
- **本机 RTX 4090 + Flux FP8 批量生图工厂（`tools/flux/`）**：提供 `C:\AI\ComfyUI` + `FLUX.1-dev FP8`（支持 schnell 切换）一键安装脚本与第一幕全量提示词批量生成脚本，后续生成的每张独立卡图/敌图放入 `godot/Assets/Art/` 即可零代码自动生效。

## Capabilities

### New Capabilities
- `sts2-stage-ui-and-onboarding`: 杀戮尖塔 2 级横版战斗舞台、圆形真气球、完整竖版卡牌美学、关键词悬停气泡与 3 步新手指引。
- `dual-state-art-and-shader`: 单张水墨基础图 + `dual_state_ink_mutation.gdshader` 驱动窥真双态异变、`ArtAssetRegistry` 资产注册与本机 4090 Flux 批量生成管线。

### Modified Capabilities
- `greybox-combat-ui`: 升级战斗、破庙与大地图界面至带真实立绘/背景/Shader/指引的发售级框架。

## Impact
- `src/WenJianLu.Core`：扩展 `EffectiveCardView` 与 `CombatEngine` 规则文本生成（零 Godot 依赖、100% 向后兼容）。
- `godot/Assets/Art/`、`godot/Shaders/`、`godot/Scripts/UI/`：新增首批美术、双态 Shader 与 StS2 舞台 UI 组件。
- `tools/flux/`：新增 `install_comfyui_flux_4090.ps1`、`prompts_act1.json`、`generate_batch.py`。
