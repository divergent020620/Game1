# ink-scroll-map-and-run-loop Specification

## Purpose

定义《问剑录》基于独立 `MapRng` 种子流的水墨卷轴平面 DAG 大地图生成器与第一幕完整局内爬塔状态机的行为契约。

## Requirements

### Requirement: 确定性水墨卷轴平面 DAG 大地图生成
`InkScrollMapGenerator` MUST 仅消费 `MapRng` 生成第一幕 13 层平面无交叉 DAG 舆图（含普通战、精英、奇遇、客栈、鬼市与单一点关底 Boss）。生成的舆图 MUST 满足：起点层全为普通战、Boss 前一层全为客栈、无死路、无不可达节点、无交叉边、无相邻精英/客栈连刷、中段必刷至少 1 个带 `LAOWANG_HAMMER` 标记的奇遇节点，且相同主种子生成完全一致的图结构与哈希。

#### Scenario: 同种子生成确定性无死路平面 DAG 并包含老王支线节点
- **WHEN** 以相同主种子连续调用 `InkScrollMapGenerator.GenerateAct1` 两次，并对 200 个不同种子做结构不变量检验
- **THEN** 两次生成的图哈希逐字节一致，且全部 200 张图均无死路、无孤岛、无边交叉、Boss 前一层全为客栈且必含 `LAOWANG_HAMMER` 标记节点

### Requirement: 第一幕完整局内爬塔状态机与无头复现
`RunController` MUST 在纯 C# 无头内核中完整驱动一局第一幕流程：从破庙出发按地图连线选路，依次支持普通/精英/Boss 战斗（战后发放银两与三选一卡牌奖励）、双态奇遇、客栈（休整回血、散功重修、武学融通）、鬼市（买牌、删牌）直至击败第一幕 Boss 结算 `Victory`；CLI `--scenario sprint4-run` MUST 能以固定种子完整复现一局全流程并输出确定性哈希。

#### Scenario: 无头跑通第一幕完整闭环并确定性复现
- **WHEN** 通过 `RunController` 或 CLI `--scenario sprint4-run --seed 202604` 连续运行两次第一幕完整流程
- **THEN** 两次均按合法路径经过战斗、奇遇、客栈/鬼市并抵达关底 Boss，结束时状态与摘要哈希 100% 一致
