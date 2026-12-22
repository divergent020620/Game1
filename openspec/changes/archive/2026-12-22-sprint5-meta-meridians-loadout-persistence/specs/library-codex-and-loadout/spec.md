# Spec: library-codex-and-loadout

## ADDED Requirements

### Requirement: 藏经阁图鉴解锁必须遵守两步协议并禁止绝学与金色内功

`LibraryLoadoutService` SHALL require any non-token card or kungfu to exist in `SeenCardIds` / `SeenKungFuIds` before spending `MartialScrolls` to unlock it into `UnlockedCardIds` / `UnlockedKungFuIds`, and SHALL reject unlocking or equipping any `ULTIMATE` card (`CanSlotAsUltimate == true`) or `LEGENDARY` kungfu.

#### Scenario: 未见过不可解锁与绝学/金内功护栏
- **WHEN** 玩家尝试解锁未见过的卡牌，或尝试解锁 `ULTIMATE` 绝学牌 / `LEGENDARY` 金色内功
- **THEN** `LibraryLoadoutService` SHALL 返回失败且不扣除残卷

### Requirement: 12 点悟性开局配装必须严格校验预算、配额与互斥约束

`LibraryLoadoutService` SHALL validate `ActiveLoadoutConfig` against the player's available loadout budget (up to 12 points): Common card replacement = 2 pts (max 3), Rare card replacement = 4 pts (max 1), Base card removal (`0..7`) = 3 pts (max 1), Blue (`RARE`) kungfu = 3 pts or Purple (`EPIC`) kungfu = 6 pts (mutually exclusive), Origin Token (`tok_qc_tassel` / `tok_red_contract`) = 2 pts (max 1), and build the starting deck from `cards_starter.json` deterministically.

#### Scenario: 合法 12 点配装构建起手牌组与非法超支拦截
- **WHEN** 玩家配置 12 点以内的合法配装（如 1 紫内功 6 点 + 2 普通卡 4 点 + 1 信物 2 点 = 12 点）
- **THEN** 校验通过并基于 `cards_starter.json` 准确替换对应卡位、装备初始内功与信物
- **WHEN** 配装超出当前预算、超出单类上限或选择未解锁条目
- **THEN** 校验 SHALL 拒绝并返回明确错误原因
