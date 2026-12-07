<div align="center">

<p>
  <b>🌐 简体中文</b> &nbsp;|&nbsp; <a href="README.en.md"><b>English</b></a>
</p>

<img src="docs/images/banner-hero.jpg" alt="洲鼠工坊 · DeltaRat Forge — G.T.I. 特勤处鼠鼠后勤自动化终端视觉横幅" width="100%" />

<br />

<img src="docs/images/logo-mascot.png" alt="洲鼠工坊 G.T.I. 四目夜视战术潜行鼠士气章" width="88" />

# 洲鼠工坊 · DeltaRat Forge

**DeltaCrafter-Fixed** —— 《三角洲行动》烽火地带特勤处 24h 本地自动制造、3h 哈夫币利润榜精算与交易行安全出货助手

[![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20x64-0078D6?style=flat-square)](#环境要求与快速上手)
[![Framework](https://img.shields.io/badge/.NET%208.0-WinUI%203%20Fluent-512BD4?style=flat-square&logo=dotnet)](#源码构建与测试)
[![OCR](https://img.shields.io/badge/OCR-PP--OCRv5%20ONNX%20Offline-059669?style=flat-square)](#核心特性一览)
[![Tests](https://img.shields.io/badge/Unit%20Tests-1163%20Passed-2EA043?style=flat-square)](#源码构建与测试)
[![Version](https://img.shields.io/badge/Version-v0.5.0--fix.1-D97706?style=flat-square)](CHANGELOG.md)
[![License](https://img.shields.io/badge/License-MIT-3B82F6?style=flat-square)](LICENSE)

<p>
  <a href="#三角洲鼠鼠文化--工程设计哲学">鼠鼠文化哲学</a> •
  <a href="#启动界面实拍多页与双主题预览">界面实拍</a> •
  <a href="#实测硬指标">实测指标</a> •
  <a href="#端到端闭环架构">闭环架构</a> •
  <a href="#核心特性一览">核心特性</a> •
  <a href="#实机效果实拍">游戏实拍</a> •
  <a href="#环境要求与快速上手">快速上手</a> •
  <a href="#源码构建与测试">构建与测试</a>
</p>

</div>

> **项目说明与溯源**：**洲鼠工坊 · DeltaRat Forge**（仓库代号 `DeltaCrafter-Fixed`）是基于上游 [ixekico/DeltaCrafting](https://github.com/ixekico/DeltaCrafting) `v0.4.0`（固定基线提交 `04b19179fb629bf6803dde1b17fd8857ba516d45`）持续深度演进的非官方社区修复与增强分支。本仓库完整保留上游 MIT 许可证、版权声明与第三方组件声明。本项目**不是**游戏官方产品，也**不是**上游官方发布；全部视觉识别、调度与上架操作均在 **100% 本地离线环境**运行，绝不上传账号信息、配置或游戏截图。

---

## 三角洲“鼠鼠文化” × 工程设计哲学

在《三角洲行动》**烽火地带（Operations）**里，**“鼠鼠”从来不只是一只卡通小老鼠**——它是一整套深入阿萨拉战场的**低风险生存哲学与后勤理财文化**：不跟六套猛攻队在航天桥头硬刚，不给乌鲁鲁当烧烤素材；卡好战备、对上暗号、摸到高价值物资第一时间塞进 **3×3 安全箱**，局外则把 **特勤处四台工位** 经营成 24 小时稳健运转的哈夫币印钞机。

**洲鼠工坊 v0.5.0-fix.1** 将这套纯正的三角洲鼠鼠文化与硬核 G.T.I. 战术终端美学深度融进每一处交互与安全机制：

| 三角洲鼠鼠文化符号 | 社区语境 | 在「洲鼠工坊」中的硬核工程映射 |
| --- | --- | --- |
| **暗号 `1·1·3`（哒·哒·哒哒哒）** | 局内同行相遇切单发对节奏，确认友方、和平摸金不误伤 | 标题栏 & 徽章内置 `1·1·3` 信号灯条；后台对应 **同帧探针复核 + 双票共识 + 未知页自动暂停 2h**，对局中绝不打扰、绝不盲点 |
| **3×3 顶级安全箱托管** | 摸到大红/小金秒塞安全箱，哪怕撤离失败也不白给 | 总览页 **「3×3 安全箱待上架货架」** 实时显示 9 格占用与物品胶囊；底层由 `ScheduleState.PendingSales` 随领取检查点原子落盘，断网/重启下轮 **断点续卖、逐项核销绝不双卖** |
| **囤囤鼠 / 哈基蜂 / 跑刀鼠 / 卡战备** | 不同流派的后勤习惯：全自动吃息、卖弹留药、压价快出或自产备弹 | 根据玩家四工位真实配置自动推导 **后勤鼠鼠流派徽章**（`囤囤鼠 · 印钞流` / `哈基蜂 · 均衡流` / `跑刀鼠 · 速出回血` / `卡战备 · 自给流`），支持单工位独立切换「自动上架 / 留仓自用」 |
| **特勤处理财 · 攒哈夫币** | 紧盯深夜低价材料与晚高峰配件溢价，挑最赚的配方持续挂机 | 计划页新增 **「囤囤鼠行情速览 · 哈夫币利润榜」**（直读本地 3h 缓存），总览页遥测 KPI 实时汇总 **预估时产哈夫币** 与单工位收益提示 |
| **出货「得吃」高亮** | 完工收获瞬间情绪价值拉满，稳稳落袋 | 工位进入 `ReadyToCollect` 时自动点亮 **「得吃 · 可领」暖金高亮卡框**，战术潜行鼠徽章四目 GPNVG-18 夜视仪同步亮起鎏金光效与大红钻石标 |
| **绝不喂给黑心军需处** | 辛辛苦苦搓出的金弹全新护甲，绝不能手滑贱卖给系统回收 | 直入 **交易行「出售」页**、启用 **同帧伽马无关压暗硬过滤**，弹窗闸门硬拒任何含「军需处 / 回收 / 绑定」文案的对话框 |

---

## 启动界面实拍（多页与双主题预览）

> 以下 5 张截图均来自 **「洲鼠工坊 · DeltaRat Forge v0.5.0-fix.1」** WinUI 3 自包含桌面端在独立 `--data-dir` 沙盒与脱敏行情缓存下的真实渲染画面，完整支持 Windows 11 Mica 云母材质、侧边栏一键切换 **黑夜战术（深色） / 白昼简报（浅色）** 双主题、全站统一 G.T.I. 翡翠战术控件色板，以及 **鼠鼠电台 / 精简战术** 双文案风格。

### 1. 工坊总览指挥台：双主题实时切换

<table>
  <tr>
    <td width="50%" valign="top">
      <b>黑夜战术（深色主题 · 工坊总览）</b><br />
      四目 GPNVG-18 战术潜行鼠士气章、<code>1·1·3</code> 暗号电台、四联 G.T.I. 遥测 KPI、3×3 安全箱待上架货架与 2×2 镜像特勤处工位卡。<br /><br />
      <img src="docs/images/ui-overview-dark.png" alt="洲鼠工坊 v0.5.0-fix.1 黑夜战术深色总览界面实拍" width="100%" />
    </td>
    <td width="50%" valign="top">
      <b>白昼简报（浅色主题 · 工坊总览）</b><br />
      AA+ 高对比度白昼简报色板，全部 102 项三主题令牌（含 3×3 安全箱格阵、遥测 KPI 语义边框与可领取高亮卡框）经侧边栏一键实时切换。<br /><br />
      <img src="docs/images/ui-overview-light.png" alt="洲鼠工坊 v0.5.0-fix.1 白昼简报浅色总览界面实拍" width="100%" />
    </td>
  </tr>
</table>

### 2. 制造计划 · 哈夫币行情速览 & 实时运行日志

<table>
  <tr>
    <td width="50%" valign="top">
      <b>制造计划与出货策略（双列规则卡 + 囤囤鼠行情速览 + 2×2 工位）</b><br />
      3h 本地行情对照四工位时利/总利并实时标出当前生效口径，每台工位独立切换「选品模式」与「自动上架 / 留仓自用」G.T.I. 翡翠开关（图中为 <code>哈基蜂 · 均衡流</code> 3 卖 1 留）。<br /><br />
      <img src="docs/images/ui-plan-dark.png" alt="洲鼠工坊制造计划与囤囤鼠行情速览界面实拍" width="100%" />
    </td>
    <td width="50%" valign="top">
      <b>运行日志与现场排查（多词 AND 搜索 + 实时激活态筛选）</b><br />
      内置带激活高亮的 <code># 交易行上架</code> / <code># OCR 识别</code> / <code># 利润行情</code> / <code># 仅警告/错误</code> 切换胶囊、双主题自适应等级徽标与实时计数胶囊。<br /><br />
      <img src="docs/images/ui-logs-dark.png" alt="洲鼠工坊运行日志与多关键字筛选界面实拍" width="100%" />
    </td>
  </tr>
</table>

### 3. 工坊设置 · 鼠鼠电台风格与安全红线对照

<div align="center">
  <img src="docs/images/ui-settings-dark.png" alt="洲鼠工坊设置页、电台文案风格切换与鼠鼠文化安全红线对照英雄卡实拍" width="86%" />
</div>

---

## 分支与版本状态

| 渠道 | 版本 / 状态 | 说明 |
| --- | --- | --- |
| **`main` 分支源码** | **`v0.5.0-fix.1`**（最新同步至 2026-12-07） | 深度升级至 **G.T.I. Black Site 战术鼠鼠视觉体系**（原创四目 GPNVG-18 潜行鼠士气章图标/矢量徽标、`1·1·3` 暗号交互电台、自动推导鼠鼠流派徽章、响应式四联遥测 KPI、3×3 安全箱待上架格阵、计划页宽窗双列规则卡与 3h 哈夫币行情速览、单工位「自动上架 / 留仓自用」翡翠开关、日志带激活态快捷筛选胶囊与实时双主题等级徽标、侧边栏一键深浅主题切换与「鼠鼠电台 / 精简战术」文案风格），叠加离线 **PP-OCRv5 ONNX 双引擎**、**交易行断点续卖**、**CJK 全链路转简体**与**售罄红通道四分辨率优雅退回**，自动化回归测试达 **1163** 项全通过。 |
| **GitHub Releases** | [`v0.4.0-fix.1`](https://github.com/Shuang-Sec/DeltaCrafter-Fixed/releases)（2026-10-24） | 首个预发布自包含运行包；如需体验 `v0.5.0-fix.1` 最新全部特性，可按下方 [源码构建与测试](#源码构建与测试) 一键本地构建自包含运行包。 |

---

## 实测硬指标

| 验证维度 | 实测表现 | 依据来源 |
| --- | --- | --- |
| **本地 PP-OCRv5 ONNX 端到端基准** | **15 / 15（100.0%）**（Windows OCR 基线为 7 / 15 · 46.7%） | 同源 15 项 1440p 实机截图全场景回放 |
| **历史故障槽位倒计时识别率** | **123 / 124（99.2%）**（仅余 1 张真实空白槽位） | 44 张历史故障槽位原图离线回放 |
| **交易行压暗不可售格过滤** | **亮格误杀 0 / 160** · **暗格 39 / 39（100%）跳过** | 6 张实机交易行出售页共 199 格回放 |
| **价格变动提醒 `(已售罄)` 识别** | **1440p / 1080p / 900p / 720p 全 100% 零误点** | PP-OCRv5 & Windows OCR 双引擎夹具回放 |
| **大厅 ESC 抽屉 & 制药台配方回放** | **ESC 抽屉 13 / 13 命中** · **制药台 8 / 8 命中** | 真实失败现场原图 + 对局/好友页负例零误判 |
| **自动化回归测试套件** | **1163 通过 · 0 失败 · 0 跳过**（Release x64 零警告） | `DeltaCrafter.Core.Tests` + 实机 ONNX 集成用例 |

---

## 端到端闭环架构

<div align="center">
  <img src="docs/images/architecture-pipeline.svg" alt="洲鼠工坊全自动特勤处制造与交易行出货闭环架构图" width="100%" />
</div>

---

## 核心特性一览

### 1. 🎖️ G.T.I. 战术鼠鼠 WinUI 3 Fluent 界面（`v0.5.0-fix.1` 深度迭代）

- **原创战术潜行鼠士气章（非幼稚卡通）**：全新绘制四目 GPNVG-18 全景夜视仪潜行鼠士气章应用图标（256px PNG + 7 尺寸 `16–256px` ICO）与纯矢量动态徽标 `RatMascotView`——随引擎状态在 `CozyIdle / Watching / Working / HappyLoot / Alert` 间实时切换四目夜视仪光效、大红钻石标与底部 `1·1·3` 信号灯条；全站覆写 WinUI 3 开关/导航指示条/超链接为 G.T.I. 战术翡翠 × 战术青，支持 **黑夜战术（深色）/ 白昼简报（浅色）/ 高对比度** 102 键三主题 100% 对等令牌、侧边栏一键切换以及下探至 `520px` 极限窄窗自适应零裁切。
- **G.T.I. 特勤处指挥台与 3×3 安全箱货架**：总览页顶部集成 **鼠鼠流派徽章**、**`1·1·3` 可交互阿萨拉后勤电台**（设置页可切为「精简战术」直述模式）、窄窗自动 2×2 折行且零值不虚警的 **响应式四联遥测 KPI（运转 / 得吃 / 3×3 待卖 / 预估时产哈夫币）**、带 9 格实时占用灯阵的 **3×3 安全箱待上架货架**，以及按游戏真实 2×2 布局排布的工位卡片（含 `TECH-01`~`ARMOR-04` 编号、同物品防残留单次批量 `×N`、精准匹配当前在制物品的哈夫币收益提示、百分比进度条与「得吃 · 可领」暖金高亮边框）。
- **囤囤鼠行情速览与一键日志排查**：制造计划页宽窗自动双列并排规则卡、内置标示当前生效口径的 **3h 哈夫币利润榜速览卡**（直读本地缓存、零额外请求）与单工位「自动上架 / 留仓自用」翡翠拨动开关；运行日志页新增带激活高亮的 `# 交易行上架` / `# OCR 识别` / `# 利润行情` / `# 制造计划` / `# 仅警告/错误` 切换胶囊、双主题实时感知 `LogLevelBadge` 与实时计数徽标。

### 2. 🧠 本地深度学习双引擎 OCR（PP-OCRv5 ONNX + CJK 全链路规整）

- **100% 本地 CPU 推理，零 Python、零云端上传**：内置官方校验 `RapidAI/RapidOCR v3.10.0` PP-OCRv5 中文移动版 ONNX 模型（约 21.5 MB，`RapidOcrNet 4.2.0` + `SkiaSharp` + `ONNX Runtime 1.29.0`）；精简版未装系统中文 OCR 语言包的 Windows 也可开箱即用，异常时自动回退至 Windows 内置 OCR。
- **全链路 CJK 繁异体 / 日文新字体转简体与零宽清洗**：`CjkSimplifiedNormalizer` 结合局部 `FormKC`、`LCMapStringEx` 与日文新字体映射表，将 `強→强`、`護→护`、`薬→药`、`弾→弹` 等异体统一转简体，并全链路剔除上游行情接口偶发零宽空格（`U+200B`/`U+FEFF`），消除静默配方错配。

<details>
<summary>展开查看：槽位共识、倒计时容错与目录规范化细节</summary>

- **槽位名称双票高置信合并**：去空白后修正已实测中文同形误读（`喵准镜/描准镜 → 瞄准镜`、`氵敫 → 激`、`PEQ一2 → PEQ-2`），剥离详情标题前 `僉`/`※` 品质图标与尾部 `*150` 列表图标噪声，优先保留独立标题共识与高倍率读数。
- **倒计时全链路容错**：独立计时 ROI 支持形近字归一化（`J/a/A/O/口/〇 → 0`、`& → 7`、`℃ → :0`）与详情页「剩余时尚」容错；常规失败时零额外 OCR 救回严格六位单分隔紧凑计时（`HHMM:SS` / `HH:MMSS`）。
- **配方目录规范化与升级合并**：内置 `Data/items.json`（rev 4）补齐 `.300 BLK TAC-TX`、`轻语战术消音器`、`PEQ-2红色激光镭指` 与 `OLIGHT WARRIOR 3S战术手电` 稳定匹配键；修订号升级时自动先备份 `.bak` 并合并保留玩家自扫描条目。

</details>

### 3. 🛒 领取后自动上架交易行（默认关闭 · 零军需处误卖 · 3×3 安全箱断点续卖）

- **双粒度安全开关**：在「制造计划」页提供全局总开关（**默认关闭**）、降价档位 `0–3`（从默认最低价点价格 `-` 次数，默认 `0`），以及四工位各自独立的 **「自动上架 / 留仓自用」** 拨动开关（轻松实现“哈基蜂均衡流”：金弹护甲挂行回血、医疗针剂留仓自用）。
- **直入交易行出售页，绝不触碰军需处**：全部工位完成领取、续造并落盘倒计时后，经顶栏词级定位进入「交易行 → 出售（请选择要上架的道具）」，彻底跳过含「军需处回收」按钮的仓库弹窗；弹窗安全闸门硬拒任何「军需处 / 回收 / 绑定 / 不可上架」文案。
- **持久化待上架队列（断点续卖）**：`ScheduleState.PendingSales` 随领取检查点原子落盘，逐项即时核销绝不双卖；遇断网、后续工位异常、售罄或重启时保留未售项待下轮自动补卖（附 72 小时过期与关闭设施上架前置清理）。
- **只读实机验收入口**：开启设置页「开发者模式」后，总览页「单步调试」提供「检查交易行可上架物品（只看不卖）」，零风险先验收跨箱识别与弹窗核验再开启正式上架。

<details>
<summary>展开查看：神经网络 4 段整带扫描、压暗过滤、全批量数量闭环与防误卖红线</summary>

- **4 段重叠整带单遍跨箱扫描与双行合成**：单页仅 4 次 ONNX 推理扫全主仓库（归顶深滚至底）及玩家已装备的任意数量扩容箱；自动合成同格上下双行弹药标签（如 `4.6x30` + `AP SX` → `4.6x30 AP SX`），网格阶段即预拒同口径冲突弹种。
- **同帧纯白基准伽马无关压暗过滤 + 光标停泊**：通过同帧参考白校准过滤游戏着色器压暗的绑定/不可售格（6 张实图 199 格亮格 0 误杀、39 暗格全跳过）；翻箱/滚页前自动将光标停泊至网格外空白区，彻底消除悬停浮窗遮挡。
- **配方单次产量学习与滑条闭环调节**：自动从实机生产详情学习 `*150` / `*4` / `*1` 批量并持久化缓存（支持同轮重造回填）；支持滑条点击/拖拽双模式调节，具备售位超限回调与绝不超卖库存硬保护，执行**单次不可重复**上架。
- **双层防误卖白名单与全新护甲适配**：自定义模式严格锁定当前手选预设；利润模式白名单为 `当前推荐 ∪ 近 5 轮推荐历史 ∪ 本轮助手亲手开工物品`，护甲/头盔自动兼容 `（全新）` 满耐久后缀并严格拒识 `轻微磨损`/`破损`，全面守护玩家手造大金与贵重装备。

</details>

### 4. 📈 每 3 小时公共利润行情 & 四工位独立策略

- 接入只读国服制造利润榜（免 API Key，主备域名自动故障转移），每 3 小时静默更新行情快照并跨重启缓存，网络异常时保留最后有效行情与当前计划。
- 四个特勤处工位各自独立切换：**「自定义物品」** / **「每小时利润最高」** / **「总利润最高」**，切回自定义即时恢复原有手选配置。

### 5. 🛡️ 同帧安全护栏、多模态恢复与健壮调度引擎

- **临近完工自然转可领取 & 末尾有界补位**：解决入页瞬间只剩 `00:00:01` 在观察窗内自然完工导致的假失败与 30 分钟退避，单轮内自动完成最多 1 次有界补位并统一前往交易行。
- **价格变动提醒 `(已售罄)` 优雅退回 & 单设施失败隔离**：扩大购买确认 ROI 并新增右侧状态列红通道对比度增强，4 种 16:9 分辨率精准识别 `(已售罄)` 与确认后滞留，有界按 ESC 退回且单设施开工受阻绝不阻断其余工位观察与已领取产物上架；单帧最深模态优先分类器按 `价格变动弹窗 → 补齐弹窗 → 生产页 → 特勤处总览` 严格逐层恢复。
- **全链路防打扰与防误点**：
  - **随机收取窗口**：在 `[执行缓冲, 执行缓冲 + 240 秒]`（默认 1–5 分钟）按“设施 + 完成分钟”FNV-1a 稳定推导随机领取时刻，不卡点、不抖动；
  - **不打扰运行中游戏**：仅在游戏完全退出时预启动；大厅 ESC 左侧系统抽屉独立识别与安全退回，后台切前台留出 300ms DWM 稳定期；遇对局/社交/邮件等未知界面最多按 1 次 ESC，仍未恢复自动暂停 2 小时；
  - **细分业务异常**：识别仓库空间不足顶部 Toast、领取错误码 29 瞬时重试补点 1 次、低等级未解锁工位优雅隔离、绿色「生产」按钮去边框多倍率识别。

---

## 实机效果实拍

> 以下截图均取自本机真实游戏画面，已遮挡账号 UID 与世界频道聊天，未做任何内容修饰。

<table>
  <tr>
    <td width="50%" valign="top">
      <b>槽位计时形近字归一化</b><br />
      游戏显示 <code>00:57:57</code>，旧 OCR 误读为 <code>0J58：09</code>；独立计时 ROI 归一化与双遍单调校验后准确恢复。<br /><br />
      <img src="docs/images/pharmacy-timer.jpg" alt="制药台卡片计时特写" width="100%" />
    </td>
    <td width="50%" valign="top">
      <b>特勤处四工位同帧总览观察</b><br />
      每遍观察与点击前均在同一原始帧复核「升级制造」探针且无断线遮挡，防离页误点。<br /><br />
      <img src="docs/images/specops-overview.jpg" alt="特勤处四工位总览" width="100%" />
    </td>
  </tr>
  <tr>
    <td colspan="2" valign="top">
      <b>价格变动提醒：绿色总金额确认 &amp; 右侧 <code>(已售罄)</code> 红通道识别</b><br />
      扩大后的确认弹窗 ROI 完整覆盖总金额按钮（本帧 <code>125,230</code>）与右侧状态列；正常确认精准点击，遇 <code>(已售罄)</code> 则零误点优雅退回生产页并隔离单工位。<br /><br />
      <img src="docs/images/purchase-confirm.jpg" alt="价格变动提醒购买确认弹窗" width="100%" />
    </td>
  </tr>
</table>

---

## 环境要求与快速上手

- **系统要求**：Windows 10 2004+ 或 Windows 11（x64），需以**管理员权限**运行（与游戏同权限级别，防止 `SendInput` 被 UIPI 拦截）。
- **OCR 引擎**：内置 **PP-OCRv5 ONNX** 本地模型，开箱即用无需安装系统中文 OCR 语言包；若系统装有简体中文 OCR 组件则自动作为兜底备用引擎。
- **显示建议**：游戏使用 **16:9 无边框窗口**；1920×1080 与 2560×1440 已覆盖缩放测试与实图验证。

### 上手四步走

1. **获取程序**：按下方指南本地编译 `v0.5.0-fix.1`（或从 [Releases](https://github.com/Shuang-Sec/DeltaCrafter-Fixed/releases) 下载运行包并核对 `.sha256`），**完整解压**到独立目录后双击 `DeltaCrafter.Fixed.exe`。
2. **绑定游戏**：在「工坊设置」页指定游戏/启动器路径并定位游戏窗口。
3. **先同步、再排产**：默认不启用制造计划且自动循环/自动上架均关闭。先在「工坊总览」点击 **「识别当前任务」** 确认四工位识别准确，再到「制造计划」配置各工位模式与物品。
4. **按需开启自动循环与自动上架**：
   - 「材料不足时自动一键补齐」会消耗游戏内哈夫币，不希望自动购买请保持关闭；
   - 如需启用「领取后自动上架交易行」，强烈建议先开启开发者模式执行一次 **「检查交易行可上架物品（只看不卖）」** 验收后再打开正式开关；
   - 画面识别与模拟输入依赖可见桌面，手动操作游戏前请先暂停或退出助手。

---

## 配置隔离与安全更新

- **100% 独立配置目录**：使用 `%LocalAppData%\DeltaCrafterFixed`，绝不读取或覆盖上游原版 `%LocalAppData%\DeltaCrafter`；可执行文件名（`DeltaCrafter.Fixed.exe`）、单实例互斥键（`DeltaCrafterFixed-Main`）与开机自启计划任务名均完全隔离，老版本升级到 `v0.5.0-fix.1` 零迁移风险。
- **禁用自动覆盖更新**：停用自动更新下载与覆盖安装，防止被上游版本静默替换。
- **无痛升级与回退**：右键系统托盘退出运行中的助手，用新版完整发布目录覆盖旧程序目录即可，本地数据目录 `%LocalAppData%\DeltaCrafterFixed` 原样保留。

---

## 项目架构与目录结构

依赖方向严格单向约束：**`UI (DeltaCrafter.App) → L3 → L2 → L1 → L0`**；核心层不引用 WinUI / WindowsAppSDK，保障全流程逻辑与界面展示规则均可独立单元测试。

```text
DeltaCrafter-Fixed/
├── src/
│   ├── DeltaCrafter.Core/         # 自动化核心（net8.0-windows10.0.19041.0）
│   │   ├── Data/                  # 内置默认模板：anchors.json (rev 13)、items.json (rev 4)、ocr/ (PP-OCRv5 ONNX)
│   │   ├── L0/                    # 纯数据模型与展示规则（TextMatch、CjkSimplifiedNormalizer、DashboardPresentation 等）
│   │   ├── L1/                    # 单一系统能力（OcrBrick、RapidOcrEngineBackend、ScreenCaptureBrick、InputBrick 等）
│   │   ├── L2/                    # 单业务流程（ScreenProbe、CollectFlow、CraftStartFlow、MarketSellFlow、ScheduleEngine 等）
│   │   └── L3/                    # 跨流程总编排（AutomationCoordinator、ProfitPlanCoordinator、UpdateCoordinator）
│   └── DeltaCrafter.App/          # 「洲鼠工坊」WinUI 3 Fluent 桌面端（unpackaged 自包含 win-x64）
│       ├── Assets/                # 原创 G.T.I. 四目夜视潜行鼠士气章图标（AppIcon.png + 7 尺寸 AppIcon.ico）
│       ├── Controls/              # RatMascotView、SafeBoxBadge、TelemetryTile、LogLevelBadge、FacilityCard、WrapPanel 等
│       ├── Design/                # 102 键三主题 G.T.I. 战术令牌与卡片样式（Tokens.xaml / Cards.xaml）
│       ├── Pages/                 # 工坊总览、制造计划、运行日志、工坊设置
│       ├── ViewModels/            # MVVM 状态模型
│       └── Services/              # 组合根 AppHost、托盘、主题、通知与利润行情服务
├── tests/
│   └── DeltaCrafter.Core.Tests/   # xUnit 全量回归测试套件（1163 项用例 + PP-OCRv5 实机模型集成测试）
├── scripts/
│   ├── build-release.ps1          # 锁定依赖还原、Release 构建、全量测试、自包含打包与 SHA-256 生成
│   └── Test-ReleasePrivacy.ps1    # 源码（Source）与发布包（Package）双模式隐私脱敏扫描
├── docs/                          # 构建与校准指南、验证记录、中英视觉横幅、双语架构图与全页实拍
└── licenses/                      # 第三方组件许可与声明原文
```

---

## 源码构建与测试

需安装符合 [global.json](global.json) 要求的 **.NET 8 SDK（8.0.4xx）** 与 **PowerShell 7（`pwsh`）**。

### 1. 日常编译与全量回归测试

```powershell
dotnet restore DeltaCrafter.sln --configfile nuget.config
dotnet build DeltaCrafter.sln -c Release -p:Platform=x64 --no-restore
dotnet test tests/DeltaCrafter.Core.Tests/DeltaCrafter.Core.Tests.csproj -c Release -p:Platform=x64 --no-build --no-restore
```

### 2. 一键生成自包含发布包（含隐私扫描与 SHA-256）

```powershell
pwsh -File scripts/build-release.ps1
```

脚本依次执行源码隐私扫描、锁定版本依赖还原、Release/x64 全量构建、全部 **1163** 项单元测试、自包含 `win-x64` 发布（确定性编译、路径映射 `/_/`、无 PDB）、发布包隐私扫描，最终输出 ZIP 与 `.sha256` 至 `artifacts/`。

### 3. 提交与发布前隐私脱敏扫描

```powershell
pwsh -File scripts/Test-ReleasePrivacy.ps1 -Mode Source
pwsh -File scripts/Test-ReleasePrivacy.ps1 -Mode Package -Path artifacts/DeltaCrafter-Fixed-win-x64
```

---

## 文档索引

| 文档 | 说明 |
| --- | --- |
| [README.en.md](README.en.md) | English Documentation (Full bilingual homepage with English banner & architecture diagram) |
| [CHANGELOG.md](CHANGELOG.md) | 完整变更日志（含 `v0.5.0-fix.1` 深度鼠鼠文化界面升级与历次核心修复记录） |
| [docs/验证记录.md](docs/验证记录.md) | 单元测试、历史真图离线回放、沙盒 UI 验收与通宵实机运行验证记录 |
| [docs/构建与校准指南.md](docs/构建与校准指南.md) | 本地自包含打包、默认模板资源、ROI 标定与发布回退指南 |
| [CONTRIBUTING.md](CONTRIBUTING.md) | 架构分层约束、OCR 规则新增标准、UI 圆角/主题规范与 PR 提交规范 |
| [SECURITY.md](SECURITY.md) | 安全范围界定与漏洞私下报告指引 |
| [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) | 第三方依赖组件（含 RapidOCR / ONNX Runtime / SkiaSharp / WinAppSDK）许可汇总 |

---

## 验证边界、安全与许可

- **验证边界**：公开测试套件（**1163** 项）使用构造文本、默认模板与脱敏样本，不包含任何个人账号、原始日志或私密截图；虽已完成多项实机回放、沙盒桌面端渲染验收与通宵自动巡检冒烟（详见 [验证记录](docs/验证记录.md)），仍不对所有分辨率/DPI 组合、游戏 UI 改版、第三方行情接口波动或游戏风控提供稳定性承诺。
- **代码签名提示**：本项目发布包未进行商业代码签名，Windows SmartScreen 可能提示未知发布者；核对 SHA-256 仅校验文件完整性，不代表商业签名，请自行审查源码，不要关闭系统安全防护。
- **使用风险**：游戏自动化可能违反游戏服务条款或触发反作弊、封号及虚拟资产损失风险；本项目不提供任何绕过反作弊的功能，不承诺安全或收益，使用前请充分评估相关规则。
- **开源许可**：本项目源码沿用 [MIT License](LICENSE)，第三方许可详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) 与 `licenses/`。
