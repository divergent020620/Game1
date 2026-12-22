# 《问剑录》跨机器 / 跨会话交接文档（HANDOFF）

> **交接时间戳**：`2026-12-23 01:55 +08:00`  
> **状态时效提示**：本文档记录的所有分支、提交、测试与文件状态仅保证在**上述时间戳**真实有效。下一任 Agent 动手前，请务必先执行 `git status`、`git log -n 5 --oneline` 并核实当前机器的 `.NET 10` / `Godot 4.8` / 网络代理环境，切勿盲信旧状态。  
> **交接场景**：从**家里电脑（RTX 4090）**切换至**单位电脑**继续开发。

---

## 1. 推荐调用技能（Suggested Skills）

本仓库已在 `.agents/skills/`（同步至 `.claude/skills/`）内置项目技能（含本次新增的 `handoff`），下个会话按任务方向直接调用：
- **初始界面 / 破庙 / 地图 / 商店重构（Phase 3，单位首选）**：`game-ui-ux`、`godot-ui-control`、`godot-ui-rich-text`、`game-visuals`、`godot-csharp`
- **战斗扇形手牌 / 演出队列 / 打击感（Phase 2，单位首选）**：`game-feel`、`input-systems`、`game-visuals`、`godot-animation`、`godot-shaders`
- **美术画风定调 / Prompt 精修**：`create-game-assets`
- **规范提案与下次交接**：`openspec`、`handoff`

---

## 2. 家里电脑 vs 单位电脑：环境差异与明天开工推荐

### 关键环境差异
- **家里电脑独有（单位电脑没有）**：`C:\AI\ComfyUI\ComfyUI_windows_portable\` 下的 RTX 4090 本地生图环境（`flux1-dev-fp8.safetensors` 17.25 GB、7 个 LoRA、`flux1-redux-dev`、`RMBG-1.4` 透明抠图权重）。
- **已随 GitHub 同步、单位拉取即用**：全部 C# 核心与 Godot 工程、5 阶渐进 Shader、11 套现网透明立绘、8 张 `refer/` 风格参考图、`tools/flux/` 与 `tools/art/` 全部脚本、`docs/UI_UX_3A_AUDIT.md`、以及仓库内置的 `handoff` 技能。

### 明天在单位最适合推进的三条线（零本地 GPU 依赖）
1. **【强烈推荐 · 首选 A】Phase 3 — 初始界面与非战斗 3A 重构**（用户明确反馈“现在初始界面丑爆了”，且完全不依赖本地 4090）：
   - 新增水墨主标题页（《问剑录》）+ 30 秒开场叙事卷轴；
   - 重构 `godot/Scripts/UI/TempleGreyboxController.cs`：拆除覆盖背景的灰色调试表格，**立刻删除 `OldGodSigilRevealed = true` 剧透、`纯灰盒模式`、`模拟结算`、`保存` 调试控件**，修复右侧横向溢出，改为“场景即菜单 + 可交互青铜经络铜人像”；
   - 重构 `godot/Scripts/UI/MapGraphControl.cs`：修复默认停在顶层 Row 12 Boss 导致 Row 0 起点滚出屏幕的 Bug，宣纸长卷底图 + 朱砂印章节点替换 Windows 彩色 Emoji；
   - 重构 `godot/Scripts/UI/RunGreyboxController.cs`：奖励 / 客栈（`原卡 → 强化卡+` 并排对比）/ 鬼市 / 牌库检视全部改为 `CardViewControl` 卡牌网格，清除英文枚举（`Opener`, `COMMON`, `None`, `BASIC`）。
2. **【首选 B】Phase 2 — 战斗 3A 手感与演出**：
   - 真实弧形扇面手牌 `HandFanContainer`（悬停放大 + 邻牌推让）；
   - `godot/Scripts/UI/CardViewControl.cs` 切换 `RichTextLabel` 零截断，修复 `2.逆骨三错` 规则漏显、`3.剥皮引` / `4.合棺斩` 4 行截断；
   - `godot/Scripts/UI/CombatGreyboxController.cs` 引入异步 `PresentationSequencer` 逐拍消费 `CombatEvent`（打破当前回合结束 0ms 瞬结）+ 实体化「工钱账本」挂件。
3. **【首选 C】美术 Prompt 逐张定稿（配合用户自有 Gemini 额度，或定稿后回家交 4090 跑图）**：
   - 参考 `refer/`（已在仓库中），按第 4 节避坑规则逐张打磨原创“中式墨线 + 脏旧水彩” Prompt，或用用户自有 Gemini 网页额度先出 UI 雕花/主角 4 姿态基准图。

---

## 3. 工程基线、红线与参考索引（不重复粘贴全文）

- **总设计源**：[`武侠卡牌策划案.md`](武侠卡牌策划案.md)
- **项目红线与分工**：[`AGENTS.md`](AGENTS.md)
  - 四层解耦（`WenJianLu.Core` 零 Godot 依赖）；单底图 + Shader 渐进异变；节点快照 `run_state.json`。
  - **绝对红线**：**严禁调用 Antigravity 内置 `image-generator` 消耗反重力额度**（全部生图仅限家里 4090 ComfyUI 或用户自有 Gemini 网页/API 额度）。
- **完整 3A UI/UX 审计方案**：[`docs/UI_UX_3A_AUDIT.md`](docs/UI_UX_3A_AUDIT.md)
- **核心已落地提交（`main`）**：
  - `d019891`：StS2 核心手感与完整局内循环
  - `a6bf824` / `559df2b`：4090 FLUX.1-dev FP8 + RMBG-1.4 透明抠图管线、去框化 StS2 战斗舞台与暗漆武侠卡牌
  - `03ce355`：5 阶渐进窥真 Shader（`godot/Shaders/dual_state_ink_mutation.gdshader` + `cosmic_veil_post.gdshader`）与成对 `*_eldritch.png` 接入
  - `cb2ae8d`：`refer/` 参考图与风格实验脚本入库
- **最近一次全绿验证（`03ce355` 基线，之后仅增文档/参考图/实验脚本）**：
  - `dotnet build WenJianLu.sln` 0 warning / 0 error；`dotnet test WenJianLu.sln` **355 / 355 通过**；`check_godot_project.py godot` 0 errors / 0 warnings；5 项 Godot 无头测试（含 `TestShaderCompile.gd`）全绿。

---

## 4. 美术风格复盘与避坑摘要（下轮出图必读）

- **目标审美**：中式民俗怪谈 / 道诡感「干净利落的墨线勾勒 + 脏旧低饱和水彩平涂 + 尸白肤色 + 适度非高清“形似”感 + 灰黄旧纸底淡淡巨神/山门线稿 + 非对称扭曲体态与 1–2 个强叙事恐怖焦点」。
- **版权红线**：`refer/` 下 8 张图含 B 站画师水印 **`格子的乱七八糟`**，**严禁商用或用高权重 `FLUX.1-Redux` 照搬其构图**，必须建立原创画风规范。
- **已验证失败、严禁重踩**：
  1. 裸 `FLUX.1-dev` → AI 塑料 Cosplay / 3D 锐利感；
  2. 像素/马赛克（`ume_modern_pixelart`）→ 用户明确否决；
  3. `dark-fantasy-eldritch-horror-flux` → 西幻尖耳红眼恶魔；
  4. 高权重 `Redux (0.32–0.34)` + 低 `FluxGuidance (2.2)` 喂未裁切 `refer/` → 吞掉怪物核心道具（血骨剑/算盘/断指扫帚）并带入乱码假汉字与伪红章；
  5. `Junji_Ito_Style_F1D` + 泛化 `creepy/eerie` → 铅笔密排线、尖耳地精、现代鞋、正面站桩。
- **下轮出图起点**：弃用或极低权重 Redux 与 `Junji_Ito`，主打 `ink_watercolor_hybrid_flux` + `_ink_wash_painting_style_flux_lora`，`FluxGuidance` 提至 `3.0–3.5`，显式锁定正常人耳、粗布道鞋/草鞋、干净墨线+平涂脏旧水彩、零文字零红章；**未经用户逐张拍板，不得覆盖 `godot/Assets/Art/`**。

---

## 5. 家里 RTX 4090 本地 AI 资产清点（回家后切勿重复下载）

- **PowerShell 5.1 注意**：禁止使用 `&&`（改用 `;`）；家里电脑 `.NET 10` 需置顶 `$env:DOTNET_ROOT="$env:USERPROFILE\.dotnet"; $env:PATH="$env:USERPROFILE\.dotnet;$env:PATH"`；ModelScope 下载需 `--noproxy "*"`（`aria2c` 8 线程可达 `37–41 MiB/s`），GitHub/HF 走 `http://127.0.0.1:17890`。
- **ComfyUI 路径**：`C:\AI\ComfyUI\ComfyUI_windows_portable\ComfyUI\models\`
  - `checkpoints\flux1-dev-fp8.safetensors`（17.25 GB）
  - `style_models\flux1-redux-dev.safetensors` & `clip_vision\sigclip_vision_patch14_384.safetensors`
  - `loras\`：`ink_watercolor_hybrid_flux`、`_ink_wash_painting_style_flux_lora`、`sumi-e-ink-wash-calligraphy-style-lora-flux`、`darkfantasy_illustration_v2`、`Junji_Ito_Style_F1D`、`dark-fantasy-eldritch-horror-flux-il-sdxl-sd1.5`、`ume_modern_pixelart`
- **RMBG-1.4 抠图模型**：`C:\AI\ComfyUI\models\rmbg14\`
- **本地未提交杂项提醒**：家里电脑本地 `godot/project.godot` 有 Godot 编辑器写入的 BOM 残留行（`"ï»¿config_version"=5`），已刻意不提交，避免污染远端仓库。

---

## 6. 明天在单位快速开场（2 步）

1. 先拉最新代码：`git pull origin main`
2. 新开对话后直接复制发给 Agent：
   > 先阅读 `HANDOFF.md`、`AGENTS.md` 和 `docs/UI_UX_3A_AUDIT.md`。我现在在单位电脑（没有家里 4090 本地生图环境），我们先按 **【选一个：Phase 3 重构主标题页、开场叙事与破庙初始界面 / Phase 2 升级扇形手牌与异步战斗演出 / 逐张精修中式水墨怪谈怪物 Prompt】** 开工。
