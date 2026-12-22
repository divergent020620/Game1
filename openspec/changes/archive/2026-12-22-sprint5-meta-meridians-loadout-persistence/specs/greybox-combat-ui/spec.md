# Spec: greybox-combat-ui

## ADDED Requirements

### Requirement: 破庙闭关灰盒场景必须展示奇经八脉与 12 点悟性配装并通过双分辨率无头自检

The presentation layer SHALL provide `godot/Scenes/TempleGreybox.tscn` driven by `TempleGreyboxController.cs` using pure Godot Control greybox layout (zero generated art assets), displaying currency bar, scrollable Meridian progression (Meridians 1–8 with 7/8 sigil state), and scrollable Library unlock + 12-point loadout controls, and SHALL pass headless layout containment checks at `1280×720` and `1536×648` via `godot/Tests/TestTempleGreyboxLayout.gd`.

#### Scenario: 双分辨率无头布局与演示断言通过
- **WHEN** 运行 `Godot_v4.8-stable_mono_win64_console.exe --headless --path godot --script res://Tests/TestTempleGreyboxLayout.gd`
- **THEN** 所有可见非滚动控件均位于视口边界内，`RunSprint5TempleDemoAndAssertState()` 返回 `ok = true`，且进程以退出码 0 结束
