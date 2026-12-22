# Design: Sprint 6 Phase 1 — StS2 发售级舞台 UI、水墨双态 Shader 与 4090 Flux 管线

## Architecture Boundaries

- **Headless Core (`WenJianLu.Core`)**：负责根据当前窥真双态、升级状态、连招阶段、易伤/虚弱计算 `EffectiveCardView.RulesDescription` 与 `KeywordIds`；不涉及任何纹理、Shader 或 UI 布局。
- **Presentation Layer (`godot/Scripts/UI/`)**：单向读取 `CombatSnapshot` 与 `EffectiveCardView`，通过 `ArtAssetRegistry` 绑定单张水墨纹理与 `dual_state_ink_mutation.gdshader`，绝不反向修改核心状态。
- **Art Production (`godot/Assets/Art/` & `tools/flux/`)**：所有生成资产登记于 `asset_manifest.json`；`ArtAssetRegistry` 遵循“精确 ID 优先 → 类别兜底”解析策略，确保本机 4090 Flux 后续批量出图即插即用。

## Key Components

1. **Dual-State Ink Mutation Shader (`godot/Shaders/dual_state_ink_mutation.gdshader`)**：
   - `shader_type canvas_item;`
   - `mutation_amount` (`0.0..1.0`) 随窥真比例平滑驱动细微 UV 扭曲与暗红/星紫墨纹渗染；
   - `purify_mode` (`0.0..1.0`) 为市井凡心定锚觉醒牌面提供朱砂金边护体光晕。
2. **StS2 Stage Combat Layout (`CombatGreyboxController.cs`)**：
   - 顶栏（~46px）：流派标题、窥真条、连招提示、丹药栏、折叠战报开关、新手指引按钮、常速/极速；
   - 主舞台（~56% 高度）：全幅水墨背景 + 左侧 `PlayerStageControl`（主角立绘 + 血条/架势/内功）+ 右侧 `EnemyViewControl` 群像（顶部意图 + 中部可点/可拖敌立绘 + 底部血条/定力条）；
   - 底部战斗 HUD（~34% 高度）：左下 `QiOrbControl`（发光真气球 `3/3 真气`）+ 抽牌堆 | 中央竖版手牌区（`CardViewControl`，无按钮，整卡悬停抬起/拖拽出牌/点击快出） | 右下结束回合 + 工钱账本 + 绝学 + 弃牌/消耗堆。
3. **Onboarding & Keyword Tooltips**：
   - `KeywordTooltipPanel` 随卡牌悬停实时解释当前牌涉及的全部核心机制词条；
   - `TutorialOverlayControl` 提供 3 步图文/条目上手引导（无头测试模式自动隐藏，不阻塞自动化验证）。
4. **Local RTX 4090 Flux FP8 Pipeline (`tools/flux/`)**：
   - 目标目录 `C:\AI\ComfyUI`，默认配置 `FLUX.1-dev FP8`（支持 `-Model schnell`），配合 `prompts_act1.json` 与 `generate_batch.py` 直接对接 `http://127.0.0.1:8188` 批量生成第一幕全量独立插画。
