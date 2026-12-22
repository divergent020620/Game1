# Tasks: Sprint 6 Phase 1 — StS2 舞台 UI、水墨核心美术、双态 Shader 与 4090 Flux 管线

## 1. 首批水墨核心美术与双态异变 Shader

- [x] 1.1 生成统一暗黑水墨武侠克苏鲁风格的首批核心美术并规范化存放至 `godot/Assets/Art/`（8 张 Nano Banana 实绘立绘与卡面 + 15 张分层暗黑水墨矢量底图覆盖全部背景/主角/敌人/Boss/卡面）
- [x] 1.2 创建 `godot/Assets/Art/asset_manifest.json` 与 `godot/Shaders/dual_state_ink_mutation.gdshader`

## 2. Headless Core 完整卡牌规则描述与关键词

- [x] 2.1 扩展 `EffectiveCardView`（`RulesDescription`, `KeywordIds`）并在 `CombatEngine` 中实现全效果中文规则描述动态生成与关键词提取
- [x] 2.2 在 `tests/WenJianLu.Core.Tests/Meta/Sprint5BGameplayWiringTests.cs` 补充规则文本与关键词单元测试

## 3. StS2 发售级 UI 舞台重构与新手指引

- [x] 3.1 创建 `ArtAssetRegistry.cs`、`QiOrbControl.cs`、`KeywordTooltipPanel.cs`、`TutorialOverlayControl.cs`、`PlayerStageControl.cs`
- [x] 3.2 升级 `EnemyViewControl.cs`（立绘 + 顶部意图 + 定力/血条，移除「锁定为目标」按钮）与 `CardViewControl.cs`（真气角标 + 16:10 插画框 + 完整规则描述，移除「拖拽/出牌」按钮）
- [x] 3.3 重构 `CombatGreyboxController.cs` 为全幅背景 + StS2 横版舞台 + 折叠战报抽屉 + 左下真气球 + 悬停关键词气泡 + 3 步新手指引，并美化 `GreyboxThemeFactory.cs`、`TempleGreyboxController.cs`、`RunGreyboxController.cs`

## 4. 本机 RTX 4090 + Flux FP8 批量管线与全链路验证

- [x] 4.1 创建 `tools/flux/install_comfyui_flux_4090.ps1`、`tools/flux/prompts_act1.json` 与 `tools/flux/generate_batch.py`
- [x] 4.2 创建 `godot/Tests/TestShaderCompile.gd` 并通过 `dotnet build/test`、`check_godot_project.py`、Shader 无头编译检查与全部 5 个 Godot 无头测试，同步归档 OpenSpec 并推送远端
