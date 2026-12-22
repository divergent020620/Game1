# Spec: dual-state-art-and-shader

## ADDED Requirements

### Requirement: 双态异变必须基于单张水墨基础图与 dual_state_ink_mutation.gdshader 驱动

`ArtAssetRegistry` SHALL load single ink-wash base textures from `res://Assets/Art/` (preferring exact asset IDs before category fallbacks so batch-generated Flux art auto-loads without code edits) and bind `res://Shaders/dual_state_ink_mutation.gdshader` to drive corruption (`mutation_amount`) and Commoner purification (`purify_mode`), compiling with zero `SHADER ERROR`s in Godot 4.8 headless mode.

#### Scenario: 无头编译双态水墨 Shader 零报错
- **WHEN** 运行 `Godot_v4.8-stable_mono_win64_console.exe --headless --path godot --script res://Tests/TestShaderCompile.gd`
- **THEN** `dual_state_ink_mutation.gdshader` SHALL 编译通过、输出零 `SHADER ERROR` 并以退出码 0 结束
