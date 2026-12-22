# Spec Delta

## Purpose

扩展灰盒界面以展示第一幕 Boss 阶段与光环，并提供第一幕大地图跑图灰盒界面 `RunGreybox.tscn`，全程保持纯 Control 灰盒无美术生图并在双分辨率下通过无头布局校验。

## MODIFIED Requirements

### Requirement: 表现层单向驱动的可交互灰盒战斗界面
Godot 4.8 灰盒界面 MUST 使用 `Control` 锚点与 `Container` 容器布局构建完整可交互面板：战斗灰盒展示玩家状态、丹田主/副内功槽与突破进度、1 号独立绝学槽按钮、敌方状态（含定力条、欠账层数、Boss 阶段与光环状态）、手牌区、工钱账本按钮、流派与第一幕 Boss 演示切换按钮及战斗事件日志；大地图跑图灰盒 `RunGreybox.tscn` MUST 支持查看水墨卷轴分层节点、选路进入战斗/双态奇遇/客栈/鬼市并全程单向消费无头内核状态，严禁在 UI 层直接改写核心规则状态。

#### Scenario: 灰盒界面展示第一幕 Boss 阶段光环与大地图跑图流程
- **WHEN** 在 `1280×720` 与 `1536×648` 下运行无头布局校验脚本测试战斗灰盒 Boss 演示与 `RunGreybox.tscn` 跑图演示
- **THEN** 所有可见 `Control` 节点零越界，进程退出码为 0 且零 `ERROR:` / `SCRIPT ERROR`
