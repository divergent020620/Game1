# 《问剑录》Session 交接文档（HANDOFF）

> 更新时间：2026-12-23  
> 仓库：`https://github.com/divergent020620/Game1.git`（主分支 `main`）  
> 交接前基线提交：`cb2ae8d`  
> 总设计源：`武侠卡牌策划案.md` ｜ 工程与协作红线：`AGENTS.md`

---

## 1. 项目基线与工程红线

### 四层解耦与三条铁律（详见 `AGENTS.md`）
- **四层解耦**：`Data Layer` → `Headless Core (WenJianLu.Core)` → `Domain Systems` → `Presentation Layer`。`WenJianLu.Core` 严禁依赖任何 Godot 节点、渲染或 UI。
- **单底图 + 渐进异变 Shader**：双态异变使用单张水墨基础图 + Shader 驱动渐进异变层（不盲目复制多套立绘）。
- **节点快照存档**：局内存档为节点级快照 `run_state.json`，不序列化回合内细粒度动作队列。
- **严禁消耗 Antigravity 生图额度**：**禁止调用 Antigravity 内置 `image-generator`（Nano Banana）**。后续所有美术资产仅允许使用**本机 RTX 4090 ComfyUI**（零额度）或**用户自有 Gemini 网页/API 额度**生成。

### 最近一次全绿验证基线（提交 `03ce355`，后续 `cb2ae8d` 仅增加 `refer/` 与实验脚本）
- `dotnet build WenJianLu.sln`：0 warnings / 0 errors
- `dotnet test WenJianLu.sln`：**355 / 355 通过**
- `check_godot_project.py godot`：0 errors / 0 warnings（75 个文件）
- Godot 无头验证：`TestShaderCompile.gd`、`TestGreyboxUiLayout.gd`、`TestRunGreyboxLayout.gd`、`TestTempleGreyboxLayout.gd`、`TestGameFlowLayout.gd` 全部退出码 `0`。

---

## 2. 本机开发环境与已就绪 AI 模型资产（切勿重复下载）

### Shell / SDK / 引擎路径（Windows PowerShell 5.1）
- **PowerShell 5.1 语法注意**：严禁使用 `&&` 或 `||`，使用 `;` 分隔并检查 `$LASTEXITCODE`。
- **.NET 10 SDK**：每次新终端会话执行 `dotnet` 前需显式置顶路径：
  ```powershell
  $env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
  $env:PATH = "$env:USERPROFILE\.dotnet;$env:PATH"
  ```
- **Godot 4.8 Mono Console**：
  `C:\Users\A\AppData\Local\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.8-stable_mono_win64\Godot_v4.8-stable_mono_win64_console.exe`
- **网络与代理**：
  - GitHub / HuggingFace：使用仓库代理 `http://127.0.0.1:17890`。
  - ModelScope：**必须绕过代理**（`--noproxy "*"`），配合 `aria2c` 8 线程实测可达 `37–41 MiB/s`。

### 本机 RTX 4090 (24 GB VRAM) + ComfyUI Portable 已下载模型清单
- ComfyUI 根目录：`C:\AI\ComfyUI\ComfyUI_windows_portable\`（内置 Python 环境含 PyTorch `2.14.1+cu130`、CUDA、PIL、numpy、torchvision、transformers）。
- **Checkpoint**：
  - `ComfyUI\models\checkpoints\flux1-dev-fp8.safetensors`（17.25 GB，已校验完整）
- **Style / Vision（Redux 套件）**：
  - `ComfyUI\models\style_models\flux1-redux-dev.safetensors`
  - `ComfyUI\models\clip_vision\sigclip_vision_patch14_384.safetensors`
- **LoRAs（`ComfyUI\models\loras\`）**：
  - `ink_watercolor_hybrid_flux.safetensors`（水墨+水彩混合）
  - `_ink_wash_painting_style_flux_lora.safetensors`（水墨写意）
  - `sumi-e-ink-wash-calligraphy-style-lora-flux.safetensors`（墨迹书法水墨）
  - `darkfantasy_illustration_v2.safetensors`（暗黑奇幻插画）
  - `Junji_Ito_Style_F1D.safetensors`（伊藤润二风格，慎用，见第 4 节避坑）
  - `dark-fantasy-eldritch-horror-flux-il-sdxl-sd1.5.safetensors`（偏西幻恶魔，见第 4 节避坑）
  - `ume_modern_pixelart.safetensors`（像素风，用户已明确否决像素/马赛克）
- **透明抠图模型（RMBG-1.4）**：
  - `C:\AI\ComfyUI\models\rmbg14\`（`model.pth`、`briarmbg.py`、`MyConfig.py`、`config.json`、`__init__.py` 已就绪）

### 仓库内已有的美术与自动化脚本
- `tools/flux/`：
  - `install_comfyui_flux_4090.ps1`（ModelScope + aria2c 安装脚本）
  - `generate_batch.py`（官方 `FluxGuidance=3.5` + `ConditioningZeroOut` + `KSampler cfg=1.0` 批处理出图）
  - `generate_eldritch_samples.py`（Normal txt2img + 剪影锁定 img2img `*_eldritch.png` 双图管线）
  - `generate_folk_horror_showcase.py`（民俗怪谈实验脚本）
  - `generate_daogui_refer_showcase.py`（`refer/` Redux+LoRA 风格探索实验脚本）
  - `prompts_act1.json`（第一幕基础提示词配置）
- `tools/art/`：
  - `remove_character_backgrounds.py`（RMBG-1.4 批量透明抠图，支持 Normal/Eldritch 联合外接框对齐）
  - `generate_ink_svgs.py`（早期水墨占位矢量生成脚本）

---

## 3. 本 Session 已完成里程碑

按提交时间顺序：
1. **`d019891`** — Sprint 5b：对齐《杀戮尖塔 2》核心手感与循环（连线地图、丹药、卡牌升级、窥真节奏与完整可玩闭环）。
2. **`efaae36` / `4c7dfae`** — StS2 战斗舞台初版、真气球、完整卡牌规则展示、战斗动态演出（呼吸、前扑、受击震动、屏震、真气脉动）与快速 Flux 安装脚手架。
3. **`a6bf824`** — 将 FLUX.1-dev FP8 下载源切换至 ModelScope 直连 + `aria2c` 8 线程，修正 `FluxGuidance` 工作流并在本机 RTX 4090 生成第一幕核心原画。
4. **`559df2b`** — 去框化 StS2 战斗舞台与暗漆武侠卡牌重构：移除 5 层嵌套丑框与黑底深棕顶栏；补齐第一幕全部角色并经 RMBG-1.4 生成 11 套透明 RGBA 立绘；新增金色锁定角标/脚底环、血条+定力条、悬浮意图胶囊。
5. **`03ce355`** — Phase 1 双 LoRA 管线与 **5 阶渐进窥真 Shader（`L1 → L5`）**：
   - `godot/Shaders/dual_state_ink_mutation.gdshader`（`L1 0–19 凡尘画皮` → `L2 20–39 墨影生疑` → `L3 40–59 妄念渗骨` 幽影叠化 → `L4 60–79 窥真剥皮` 湿墨溶解 → `L5 80–100 不可名状`）
   - `godot/Shaders/cosmic_veil_post.gdshader`（全屏墨雾与边缘窥真帷幕，位于卡牌后层）
   - 已在 `ArtAssetRegistry.cs`、`CombatGreyboxController.cs`、`EnemyViewControl.cs`、`PlayerStageControl.cs` 完成 5 阶 `insight / 100f` 与成对 `*_eldritch.png` 接入。
6. **`cb2ae8d`** — 存档用户提供的 8 张 `refer/`（《道诡异仙》系参考图）与风格探索实验脚本，为下一轮逐张精调美术 Prompt 做准备。

---

## 4. 美术风格复盘与下轮避坑指南（下一轮生图必读）

### 目标审美方向
- **中式民俗怪谈 / 道诡感**：干净利落的墨线勾勒 + 低饱和脏旧水彩平涂 + 尸白/蜡黄肤色 + 适度非高清“形似”感（不要现代 3D/厚涂精修味）+ 灰黄旧纸底淡淡的巨神/山门线稿 + 非对称扭曲体态与 1–2 个克制但直击人心的恐怖焦点。
- **版权红线**：`refer/` 目录下 8 张参考图带有 B 站画师水印 **`格子的乱七八糟`**，**严禁商用或用高权重 FLUX.1-Redux 照搬其构图与特征**。必须抽离共性技法，建立《问剑录》原创画风规范。

### 已验证失败、严禁重踩的坑
1. **裸 FLUX.1-dev（无风格 LoRA）**：塑料 AI Cosplay 感、高清 3D 体积光。
2. **像素 / 马赛克风格**（`ume_modern_pixelart` + 96×96 降采样）：用户已明确拒绝（“不需要马赛克风格”）。
3. **`dark-fantasy-eldritch-horror-flux` LoRA**：强行拉向西幻尖耳红眼恶魔 / 重金属风，彻底破坏中式武侠底色。
4. **高权重 `FLUX.1-Redux`（`0.32–0.34`）+ 低 Guidance（`2.2`）直接喂未裁切 `refer/`**：
   - 会压制并吞掉自定义怪物道具（血骨长剑、人牙算盘、断指扫帚、麻子脸等），导致角色失真；
   - 未裁切参考图会泄漏假汉字乱码与伪红印章。
5. **`Junji_Ito_Style_F1D` + 笼统的 `creepy/eerie` 词汇**：
   - 容易出现密密麻麻的铅笔排线阴影（而非干净墨线 + 平涂水彩）；
   - 容易长出尖耳地精耳朵、现代球鞋、呆板正面站桩姿态。

### 下轮出图配方起点（先逐张精调，用户拍板后再批量替换进 `godot/Assets/Art/`）
- **模型组合**：停用或极低权重使用 Redux 与 `Junji_Ito_Style_F1D`，改以 `ink_watercolor_hybrid_flux` + `_ink_wash_painting_style_flux_lora` 为主力。
- **引导参数**：提高 `FluxGuidance` 至 `3.0–3.5`，确保每个角色的标志性异变道具和动作被准确执行。
- **显式防呆约束**：
  - 正常人耳（严禁尖耳）、粗布道鞋/草鞋/赤足（严禁现代鞋）；
  - 干净利落的墨线轮廓 + 脏旧低饱和水彩平涂（严禁铅笔密排线、3D 体积光、照片级清晰度）；
  - 严禁任何文字、印章、水印、边框；
  - 明确给出非对称扭曲体态 + 1–2 个强叙事克系焦点（如锁骨生铜钱、断指扎扫帚、血骨长剑、后颈叠眼）。
- **审批闸口**：未获用户逐张拍板前，**不得覆盖** `godot/Assets/Art/` 中的现网资源。

---

## 5. 3A UI/UX 改造待办清单（基于实机 Vulkan 四屏审视）

> 详细图文审视记录位于本机 artifact：`ui_ux_3a_audit_and_redesign.md`。以下按优先级整理为可执行待办：

### P0：美术定调与逐张打磨（阻塞全量资产替换）
- 先逐个与用户对齐角色/怪物/背景的 Prompt 与实拍样本，确认原创“水墨线稿 + 脏旧水彩”画风闭环。

### P1：Phase 3 — 初始界面与非战斗系统大改造（用户明确反馈“当前初始界面丑爆了”）
1. **主标题页（Title Screen）与 30 秒开场叙事卷轴**：
   - 当前直接进入破庙调试界面，缺少主界面与世界观代入。
   - 需新增宣纸水墨主标题页（《问剑录》：`新开一局` / `继续讨薪` / `破庙整备` / `退出`）及开场叙事（欠薪契纸 → 青城封山 → 同行失踪 → 菜刀上山）。
2. **破庙界面重构（`godot/Scripts/UI/TempleGreyboxController.cs`）**：
   - 彻底拆除覆盖 `bg_temple_hub.png` 的整屏灰色调试表格，改为“场景即菜单”。
   - **立刻清除剧透与开发者调试控件**：移除暴露变量名与剧透的 `OldGodSigilRevealed = true`、`纯灰盒模式`、`模拟结算`、`保存` 按钮。
   - 修复右侧面板横向滚动条溢出。
   - 用可交互的 **铜人经脉穴位图** 呈现八脉成长，底部提供简洁藏经/出发入口。
3. **爬塔地图重构（`godot/Scripts/UI/MapGraphControl.cs`）**：
   - 将纯黑底 + Windows 彩色 Emoji（`👹 🔥 💀 💰 ❓`）替换为宣纸长卷底图 + 朱砂/墨印节点图标。
   - **修复默认滚动位置 Bug**：当前 `ScrollContainer` 打开时停在顶部 Row 12 Boss，导致玩家起始 Row 0 节点滚出屏幕外；需在打开地图时自动滚动定位到当前可达层。
4. **奖励 / 客栈升级 / 坊市 / 牌库检视（`godot/Scripts/UI/RunGreyboxController.cs`）**：
   - 移除全宽纯文本列表按钮与裸露英文枚举（`Opener`, `COMMON`, `None`, `BASIC`）。
   - 全部改用 `CardViewControl` 卡牌网格渲染；客栈升级界面改为 `原卡 → 强化卡+` 并排对比预览。

### P2：Phase 2 — 战斗 3A 手感与演出升级
1. **手牌扇形容器（`HandFanContainer`）**：替换当前平铺 `HBoxContainer`，实现真实弧形重叠扇面 + 悬停放大与邻牌推让。
2. **卡面排版与插画补全（`godot/Scripts/UI/CardViewControl.cs`）**：
   - 改为 `RichTextLabel` 消除截断；
   - 修复 `2.逆骨三错` 退回风味文本未显示规则、`3.剥皮引` / `4.合棺斩` 超过 4 行被截断的问题；
   - 为不同招式补齐独立卡面插画（避免 5 张手牌中 4 张重复同一张剑图）。
3. **战斗演出节奏与打击感（`godot/Scripts/UI/CombatGreyboxController.cs`）**：
   - 引入异步 `PresentationSequencer` 逐条消费 `CombatEvent`（打破当前结束回合 0ms 瞬结）；
   - 规划角色 4 姿态序列（`idle / attack / guard / hit`）；
   - 补充墨刃挥砍 VFX、`GPUParticles2D` 与真实卡肉顿帧，实体化“工钱账本”符箓组件。

### 已知本地未提交杂项
- `godot/project.godot` 在本地存在 Godot 编辑器自动写入的 BOM 异常行（`"ï»¿config_version"=5`），本次交接**刻意未提交**。下个 Session 如不需要可直接 `git checkout -- godot/project.godot` 还原。

---

## 6. 下个 Session 快速开场指引

新开对话时，直接发送以下任意一句即可秒接上下文：

- **继续精调美术 Prompt**：  
  `先阅读 HANDOFF.md 和 AGENTS.md。我们接着逐张打磨《问剑录》的原创中式水墨+脏旧水彩怪物 Prompt（不用 Redux 抄 refer/，也不用马赛克/西幻风格），先从第一只怪开始，把完整 Prompt 给我看再跑本机 4090 出样。`
- **先改掉丑爆的初始界面**：  
  `先阅读 HANDOFF.md 和 AGENTS.md。我们先按 P1 优先级重构初始界面：新增水墨主标题页 + 开场叙事，并把 TempleGreyboxController.cs 改成“场景即菜单”的破庙界面（彻底清理调试表格和 OldGodSigilRevealed 剧透）。`
