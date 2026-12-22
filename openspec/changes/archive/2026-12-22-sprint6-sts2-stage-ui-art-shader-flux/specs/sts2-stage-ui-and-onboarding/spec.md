# Spec: sts2-stage-ui-and-onboarding

## ADDED Requirements

### Requirement: 战斗界面必须采用杀戮尖塔 2 横版舞台构图并清晰表达真气费用与完整卡牌规则

The combat UI SHALL present a widescreen battle stage with full-bleed background art, a left-side `PlayerStageControl` displaying the hero portrait and stats, a right-side enemy stage displaying clickable enemy portraits with top intent badges and bottom HP/Posture bars (without text "锁定为目标" buttons), a bottom-left glowing circular `QiOrbControl` ("真气") visually linked to each card's top-left Qi cost badge, vertical `CardViewControl` cards featuring framed 16:10 art and complete Chinese `RulesDescription` (without text "出牌" buttons), and a collapsible combat log drawer instead of a permanent side column.

#### Scenario: 双分辨率下舞台布局、真气球与卡牌完整规则文本无越界且可读
- **WHEN** 在 `1280×720` 与 `1536×648` 视口下运行战斗界面无头布局自检
- **THEN** 主角立绘位、敌人立绘位、左下真气球、卡面插画框与完整中文规则描述 SHALL 全部正确挂载且无非滚动控件超出视口边界

### Requirement: 界面必须提供悬停关键词解释气泡与可重开的新手指引

`CombatGreyboxController`, `RunGreyboxController`, and `TempleGreyboxController` SHALL provide a top-bar `指引 [?]` trigger opening `TutorialOverlayControl` (3-step core rules guide), and hovering any card in combat SHALL display `KeywordTooltipPanel` explaining its active keywords.

#### Scenario: 悬停卡牌展示对应关键词说明且可随时开关新手指引
- **WHEN** 玩家在战斗中悬停带有【起手】或【柔破刚】的卡牌，或点击顶栏「指引」按钮
- **THEN** 系统 SHALL 展示对应关键词规则气泡或 3 步新手引导面板
