# 《问剑录》全界面深度审计与 3A 级克苏鲁水墨重构方案

> 审计基准：2026-12-22 实机 Vulkan 四屏渲染审视 + 全部 UI 源码与 [`武侠卡牌策划案.md`](../武侠卡牌策划案.md) 对照。  
> **当前进度标注（2026-12-23）**：Phase 1 的 **5 阶渐进窥真 Shader**（`dual_state_ink_mutation.gdshader` + `cosmic_veil_post.gdshader`）已在提交 `03ce355` 实装并编译通过；**美术画风与 Prompt** 正在逐张精调（待用户拍板后再替换现网贴图）；**Phase 2（战斗 3A 手感）与 Phase 3（初始界面/非战斗去灰盒化）尚未实施**，为下一阶段主力开发目标。

---

## 一、 实机逐屏取证：当前版本的 4 个“一票否决级”体验硬伤

1. **破庙首屏严重剧透 + 代码裸露（无主标题页、无开场叙事）**
   - 打开游戏直接进入 [`godot/Scripts/UI/TempleGreyboxController.cs`](../godot/Scripts/UI/TempleGreyboxController.cs)，未挂主题样式的灰色双栏表格盖住 `bg_temple_hub.png`。
   - 直接把策划案最大叙事反转与代码变量名印在界面上：`8. 阴维脉 ... 铜人崩裂显露旧日印记 (OldGodSigilRevealed = true)`。
   - 底栏写着 `（纯灰盒模式）`，顶栏暴露 `模拟结算` / `保存` 调试按钮，右侧按钮超长撑出横向滚动条。
2. **大地图默认滚在山顶 Boss，起点在屏幕外**
   - [`godot/Scripts/UI/MapGraphControl.cs`](../godot/Scripts/UI/MapGraphControl.cs) 自底向上排布 13 层节点，但外层 `ScrollContainer` 默认 `ScrollVertical = 0`（停在第 12 层 Boss），玩家开局所在的**第 0 层可选节点完全在屏幕下方视野外**。
   - 纯黑底色 + Windows 原生彩色 Emoji（`👹 🔥 💀 💰 ❓`），缺乏宣纸山水长卷质感。
3. **美术与高窥真表现待精调**
   - 5 阶渐进 Shader（`L1 → L5`）已在 `03ce355` 升级完成，但底图/异变图的整体画风仍在收敛（需去 AI 塑料感、去西幻恶魔感、禁止马赛克/像素风、禁止高权重 Redux 抄袭 `refer/` 水印参考图，详见 [`HANDOFF.md`](../HANDOFF.md) 第 4 节）。
4. **卡面文本截断、规则漏显与非战斗界面无卡牌实体**
   - 异变后 `2.逆骨三错` 漏显伤害规则退回风味文本；`3.剥皮引` 与 `4.合棺斩` 被 [`godot/Scripts/UI/CardViewControl.cs`](../godot/Scripts/UI/CardViewControl.cs) 的 `MaxLinesVisible = 4` 硬截断。
   - 5 张手牌中 4 张重复使用同一张挥剑插画。
   - 战利品选牌、客栈升级、鬼市买牌、牌库检视（[`godot/Scripts/UI/RunGreyboxController.cs`](../godot/Scripts/UI/RunGreyboxController.cs)）未渲染卡牌控件，全是拉满全屏宽度的纯文字灰按钮，且裸露英文枚举（`Opener`, `COMMON`, `None`, `BASIC`）。

---

## 二、 四大维度的 3A 级重构蓝图

### 1. 美术母题与 5 阶渐进窥真（Shader 已就位，原画待逐张定调）

```mermaid
flowchart LR
    L1["L1: 0-19 凡尘画皮 (水墨冷寂留白/微雾)"] --> L2["L2: 20-39 墨影生疑 (暗角湿墨渗漏/微弱色差)"]
    L2 --> L3["L3: 40-59 妄念渗骨 (敌人错位双重残影/卡面墨渍)"]
    L3 --> L4["L4: 60-79 窥真剥皮 (湿墨噪点溶解撕开画皮 -> 显露同轮廓异变真身)"]
    L4 --> L5["L5: 80-100 不可名状 (边缘景深失焦/深渊帷幕/市井牌炽白朱砂反差)"]
```

- **已实装 Shader**：
  - [`godot/Shaders/dual_state_ink_mutation.gdshader`](../godot/Shaders/dual_state_ink_mutation.gdshader)
  - [`godot/Shaders/cosmic_veil_post.gdshader`](../godot/Shaders/cosmic_veil_post.gdshader)
- **后续美术精调方向**：原创中式民俗怪谈「干净利落墨线 + 脏旧低饱和水彩平涂 + 尸白肤色 + 适度非高清形似感 + 非对称扭曲体态与 1–2 个强叙事克系焦点」，以及全第一幕核心卡的独立水墨意象插画。

---

### 2. 战斗交互与《杀戮尖塔 2》级打击感（Phase 2）

当前点击出牌或结束回合时，[`godot/Scripts/UI/CombatGreyboxController.cs`](../godot/Scripts/UI/CombatGreyboxController.cs) 在同一帧内同步跑完所有结算并直接重绘——没有先后次序、没有挥砍动作、没有受击停顿。

```mermaid
flowchart TD
    Cmd["玩家出牌 / 结束回合 (支持输入缓冲)"] --> Core["Headless Core 0ms 确定性产出 CombatEvent 队列"]
    Core --> Seq["PresentationSequencer 逐拍消费事件流"]
    Seq --> Pose["角色切换 4 姿态套图 (Idle / Attack / Guard / Hit)"]
    Seq --> Vfx["水墨剑弧 Shader + GPUParticles2D 墨血/碎金粒子"]
    Seq --> Feel["真实时间 Hit-Stop (45-90ms) + 衰减创伤震屏 + 血条延迟白条"]
```

- **自由扇形手牌架（`HandFanContainer`）替代 `HBoxContainer`**：
  - 移除 `HandScroll` 裁剪框，改为底部居中的真实圆弧扇形排布（`y = k * dx^2`，5 张舒展、8–10 张自然叠压）。
  - **悬停推挤（Neighbor Push）**：悬停牌回正上浮放大（`Scale 1.24`，完整展开词条零截断），左右邻牌平滑让开 `32px`。
  - **发牌 / 出牌 / 焚毁轨迹动画**：回合开始从抽牌堆沿弧线逐张飞入（间隔 `45ms`）；发动「工钱账本」时【呓语】牌燃起朱砂火灰溶解飞散。
- **角色 4 姿态动作套图 + 分层打击反馈**：
  - 主角与核心敌人/Boss 预留 `idle / attack / guard / hit` 4 姿态槽位；
  - 轻击无顿帧、重击/连招收势 `55ms` 顿帧、破招 `110ms` 顿帧 + 毛笔狂草「破招 · 门户大开！」横幅 + 血条延迟白条。
- **「工钱账本」实体化**：
  - 将右下角灰按钮改造成带血指印、红线装订与算盘珠的实体动态账本挂件；破招充能怨念火光，满怨念微颤泛光，点击拍桌触发讨薪台词并震碎全场污染。

---

### 3. 全流程界面去“灰盒化”（Phase 3 — 当前最高优先 UI 项）

| 界面 | 现状痛点 | 3A 级重构目标 |
| :--- | :--- | :--- |
| **主菜单 + 开场叙事（新增）** | 启动直接进破庙双栏调试表 | 水墨雾气山门主视觉 + 书法《问剑录》标题 + 烛火粒子 + 竖排菜单（新开一局 / 继续讨薪 / 破庙整备 / 退出）；首次开局播 30 秒开场叙事卷轴（欠薪契纸 → 青城封山 → 同行失踪 → 菜刀上山） |
| **破庙局外据点** | 两块大灰框遮死神像、泄露 `OldGodSigilRevealed = true`、含 `纯灰盒模式` / `模拟结算` / `保存` | **场景即菜单**：保留完整破庙背景，中央放置可交互**青铜经络铜人像**，点击穴位点亮任督八脉（前 6 脉金色针灸线，7–8 脉暗红墨线悄然成印，严禁代码剧透）；右侧书案入口打开藏经阁 12 点配装；彻底移除调试按钮与横向滚动条 |
| **第一幕水墨长卷地图** | 纯黑底 + Windows 彩色 Emoji + 默认停在 Row 12 Boss 看不见起点 | 竖幅宣纸水墨群山底图 + 飘动云雾；用**朱砂/青墨古印章图标**替换全部 Emoji；打开地图自动平滑滚动定位到玩家当前层（开局 Row 0 清晰可见，可选节点带呼吸墨环） |
| **战利品 / 客栈 / 鬼市 / 牌库** | 全宽纯文字灰按钮 + 裸露英文枚举（`Opener`, `COMMON`, `None`, `BASIC`） | **全面复用 `CardViewControl` 实体卡牌**：战利品三选一横排展示 3 张大卡；客栈升级弹出**「原卡 → 强化卡(+)」左右并排高亮对比窗**；鬼市货架陈列实体卡牌+丹药+银两价签；牌库检视为 5 列卡牌网格 + 中文类型筛选 |
| **江湖奇遇** | 纯文字段落 + 灰按钮 | 左侧志怪水墨插画框 + 右侧宣纸书卷排版，高窥真识破选项带血墨涂改特效 |

---

### 4. 分辨率、字体排版与九宫格 UI

- **基准分辨率升至 `1920×1080`**（`canvas_items` + `expand`，向下兼容 `1280×720` 与超宽屏）。
- **双字体与 `RichTextLabel` 词条系统**：引入开源可商用中式古籍/行楷与高对比正文字体；卡面正文全面改用 `RichTextLabel` 自动高亮数值（伤害金红、架势青玉、定力琥珀、窥真诡紫）并自适应字号，**零截断、零漏显**。
- **九宫格 UI 贴图（`StyleBoxTexture`）**：逐步以宣纸毛边、青铜包角、朱砂印泥纹理替代纯色 `StyleBoxFlat`。
