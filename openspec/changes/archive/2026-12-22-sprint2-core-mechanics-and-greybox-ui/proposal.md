# Proposal

## Why

Sprint 1 已打通《问剑录》纯 C# 无头战斗内核与 Godot 4.8 C# 最小事件桥接，但当前仍只能使用 10 张无名白板牌进行基础攻防。要验证游戏最核心的策略区分度与题材反差，必须按根目录 `武侠卡牌策划案.md` 第四部分「12 周垂直切片（MVP）开发里程碑」中的 **Sprint 2（第 3~4 周）：四大核心特色机制打通**，在无头核心层实现三段连招、四象破招与定力「门户大开」、窥真 60 线双态实时切换、工钱账本【核对账目】与污染牌体系，并在 Godot 4.8 中落地可点击试玩的灰盒战斗 UI（含三段连招边框视觉语法与跨 60 线实时文本改写）。

## What Changes

- **三段连招状态机（`ComboTracker`）与「剑意」资源**：在 `WenJianLu.Core` 实现 `IDLE → OPENED → CHAINED → FINISHED` 回合连招流转，支持【起手】【承接】【收势】触发判定、「剑意」积攒与收势引爆，并预留 `keepChainOnDefend` 与 `preserveFirstFinisher` 修饰器位。
- **四象破招与定力「门户大开」（`PostureParryResolver`）**：在 `WenJianLu.Core` 实现敌方意图风格（`HARD` 刚劲 / `FAST` 快攻 / `TOXIC` 阴毒 / `BUFF` 蓄力）与玩家临时招架监听（柔劲化解刚劲反制、刚劲反震快攻）、削减定力逻辑，以及定力归零时向 `ActionQueue` 队首插队 `StaggerBreakAction`（作废敌方当前意图、施加 1 回合眩晕与 +50% 外功易伤、次日苏醒定力回满）。
- **窥真值 60 线双态实时切换（`InsightService`）**：维护战斗内 `CurrentInsight` 与可配置阈值（默认 `60`），提供 `GetEffectiveCardState` 双轨解析（`CORRUPT` 正派牌渗红异化、`AWAKEN_PURIFY` 市井凡人牌拒绝异化觉醒去魅）；窥真跨越 60 线时立即插队发射 `InsightTierChangedEvent`，实时改写全场手牌与敌方双态名称/意图。
- **工钱账本【核对账目】与污染牌体系（`WageLedgerModule`）**：破招或击杀敌人为账本积累「催债怨念」（`Grudge`）；新增 `AuditLedger()` 命令消耗怨念焚毁手牌全部污染牌、赋予下一次攻击无视「不可名状骨甲/护盾」并附带额外真实伤害、广播 `LedgerAuditedEvent`；实装 3 类污染牌（`pol_whisper`【呓语】滞留手牌回合末扣 3 血、`pol_egg`【活卵】计数 2 回合孵化 15 血虫侍、`pol_madness`【癫狂】不可打出占位直到被焚毁）。
- **数据层扩展与 Sprint 2 验证卡池**：扩展 `JsonDataLoader` 与 `EffectResolver` 支持双态条件效果与新增原子操作码，新增 Sprint 2 核心验证卡表（含《拔剑式/剥皮引》、《云龙三折/逆骨三错》、《归鞘斩/合棺斩》、《青城听风架/骨节逆折架》、《剑脊格挡/黑墨凝盾》、《柴刀劈硬木/顺纹解牛刀》及三类污染牌）与双态验证敌人（《青城闭关剑童/剑骨寄生体》等）。
- **Godot 4.8 灰盒可交互战斗 UI（表现层单向消费）**：在 `godot/` 下实现可实际点击游玩与验收的灰盒战斗界面（玩家/敌人血条定力意图、手牌区、真气/窥真/剑意/账本按钮、战斗日志），严格落地工程红线 #2——`OPENED` 时所有【承接】牌边框自动亮起青色墨环、`CHAINED` 时所有【收势】牌亮起炽金/猩红墨焰，且窥真破 60 时卡面与敌人名称/意图实时翻红改写；**前端与 UI 部分仅由主协调 Agent 或 GPT 实施，严禁交给 DeepSeek**。

### Out of Scope（本期明确不做）

- **Sprint 3 内容**：青城剑脉 24 卡 + 凡人市井 24 卡全量录入、丹田主副内功槽、临阵突破与散功继承、独立绝学槽与客栈武学融通、1,000 局自动 Bot 平衡脚本。
- **Sprint 4~5 内容**：第一幕完整敌池（5 普通 + 2 精英 + 清风道长/玄机子双 Boss 多阶段状态机）、水墨卷轴大地图生成器、6 个双态奇遇、破庙败退结算、奇经八脉与藏经阁配装界面、`run_state.json`/`meta_save.json` 完整持久化。
- **正式商业美术与音频**：正式水墨插画绘制、完整 GLSL/Godot 渗血扭曲 Shader 精修、Spine 2D 骨骼动画与 FMOD/Wwise 分层音轨（本期 UI 以可读、高反差的灰盒宣纸/暗红风格主题样式验证交互与视觉语法）。

## Capabilities

### New Capabilities

- `combo-and-posture-parry`: 三段连招状态机（`IDLE → OPENED → CHAINED → FINISHED`）、剑意资源与四象招架/定力「门户大开」破招裁决能力。
- `insight-dual-state-and-ledger`: 窥真值 60 线双态实时切换（正派异化 vs 市井去魅觉醒）、工钱账本怨念积累与【核对账目】反制、以及【呓语】/【活卵】/【癫狂】污染牌行为能力。
- `greybox-combat-ui`: Godot 4.8 可交互灰盒战斗 UI 能力，覆盖单向事件消费、手牌三段连招高亮视觉语法、跨 60 线双态卡面/敌人意图实时刷新与无头场景/布局校验。

### Modified Capabilities

- `headless-combat-core`: 扩展出牌确定性结算管线与战斗状态模型，纳入双态快照锁定、连招上下文、招架监听与易伤/眩晕结算、污染牌回合末处理、账本主动命令以及包含新状态字段的确定性哈希。
- `data-config-and-rng`: 扩展 JSON 卡牌与敌人 Schema 加载校验支持 Sprint 2 新增原子操作码与条件分支，并新增 Sprint 2 特色机制验证卡池、污染牌定义与双态测试敌人配置。

## Impact

- **纯 C# 内核与测试（主力由 `claudeAgent` DeepSeek 实施，Codex 审核/兜底）**：新增 `src/WenJianLu.Core/Domain/`（`ComboTracker`、`PostureParryResolver`、`InsightService`、`WageLedgerModule`）、扩展 `Events/`、`Data/`、`Actions/`、`Engine/`，并扩充 `tests/WenJianLu.Core.Tests/` 与 `src/WenJianLu.HeadlessCli/`。
- **Godot 4.8 灰盒 UI（由主协调 Agent 亲自实施，Codex 辅助审核）**：新增/扩展 `godot/Scenes/CombatGreybox.tscn`（接入 `Main.tscn` 或可切换演示入口）、`godot/Scripts/UI/` 下 `public partial class` 控件脚本与主题 StyleBox，保持表现层零核心规则状态改写。
- **向前兼容性**：Sprint 1 既有 10 张无名白板牌与 90 条单元测试 MUST 继续 100% 通过且行为不回退。
