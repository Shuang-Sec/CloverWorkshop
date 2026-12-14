# 更新日志

## [0.6.2] - 2026-12-14

- 自动模式：未配置 Token 且 DFMInfo 主备站均遇到网络或源站故障时，读取鼠鼠工具公开制造利润榜。按三级设施分别取小时利润和总利润；缺工位、条目损坏、时间无效或超过 3 小时均保留原行情。单源模式、已配置 Token 的回退顺序和 3 小时刷新周期不变。
- 公开榜超时或服务器报错时，等待 2 秒后再试一次。手动刷新拿到比本机更早的行情时，保留较新的快照并提示原因。

## [0.6.1] - 2026-12-13

### 利润行情多源容灾、手动立即刷新、设置热生效与异常诊断升级

- **问题背景**：自 `2026-12-13 00:00` 起，第三方公共接口 `dfapi1.eleven.icu`（`HTTP 522` 源站连接超时）与 `dfapi.eleven.icu`（连接握手后无响应超时）出现连续不可用；同时旧版仅显示备站超时文案，掩盖了主站真实错误、缺少手动刷新与备用官方数据源配置入口，且后台刷新时 `PlanViewModel.RefreshDoctrineAndBoard` 在页面未挂载状态下清空集合可能抛出 `COMException (0x80004005)`。
- **多源合法容灾与完整失败聚合（`L0/AppSettings` & `L1/ProfitAdvisorBrick`）**：
  - `AppSettings` 新增向后兼容配置 `ProfitSourceMode`（`Auto` 自动容灾 / `DfmInfoOnly` 仅 DFMInfo / `OrziceOnly` 仅三角洲数据帝）、`ProfitCustomMirrorUrl`（可选 DFMInfo 兼容 HTTPS 镜像）、`OrziceApiToken`（可选三角洲数据帝个人 API Token）与 `OrziceFacilityLevel`（特勤处部门等级 `1..3`）；
  - 正式接入官方开放平台 **三角洲数据帝 OpenAPI (`https://orzice.com/workApi/v1/sjz_api/manufacturePro`)**（绝不爬取明确禁止自动抓取的站点），支持按设施等级与收录状态过滤后同时选出 `price`（单次总利润）与 `price_hour`（每小时利润）榜首，并在 `HTTP 404`（无权限/Token 无效）时立即中止后续请求；
  - 聚合自定义镜像、主站 `dfapi1.eleven.icu`（含 `HTTP 522/524` 源站超时释义）、备站 `dfapi.eleven.icu` 与回退数据源的完整失败摘要并保持原有异常语义；全链路对 `OrziceApiToken`（含原串、URL 编码及 `token=` 查询串）强制脱敏，绝不写入日志或异常提示。
- **手动立即刷新与设置热生效（`L3/ProfitPlanCoordinator` & `AppHost` & `ProfitPlanService`）**：
  - `ProfitPlanCoordinator` 新增 `ForceRefreshAsync` 跳过 3 小时间隔限制（仍受并发门控保护并在刷新后重置 3h 调度周期，保留失败不清空上次有效行情缓存的不变量）；
  - `AppHost` 注入动态 `Func<ProfitSourceOptions>` 读取，用户在设置页切换数据源策略、镜像或 Token 后无需重启即刻生效；`ProfitPlanService.RefreshNowAsync` 新增 `Interlocked` 并发防重入与状态/看板即时同步。
- **制造计划页与设置页体验修复（`PlanPage` / `PlanViewModel` / `SettingsPage` / `SettingsViewModel`）**：
  - 在「制造计划」页「囤囤鼠行情速览」卡片标题栏与底部状态横幅新增 **「立即刷新行情」** 按钮（带 `ProgressRing` 加载态），失败时将底部横幅切换为 `Warning` 严重度并标注缓存保留提示；
  - 修复 `PlanViewModel.RefreshDoctrineAndBoard` 与 `RefreshFacilities` 在后台/托盘未挂载视觉树时同步集合可能引发的 `COMException (0x80004005)`（同数差量原地替换 + 捕获挂起并于 `OnNavigatedTo` 补刷，绝不中断 `plan.json` 写入）；
  - 在「工坊设置」页新增 **「利润行情数据源」** 分组（策略选择、HTTPS 镜像格式即时校验、`PasswordBox` Token 录入与官网入口、部门等级 `1–3` 选择及「测试并刷新行情」按钮）。
- **验证**：Release x64 零警告零错误，新增 10 项核心与调度回归测试（覆盖 `522 + 超时` 聚合诊断、HTTPS 镜像校验与降级、`Orzice` 列表过滤与排序、`Auto/OrziceOnly` 路由、`HTTP 404` 早停、多形态 Token 脱敏及 `ForceRefreshAsync` 调度），单元测试累计 **1187 通过 · 0 失败 · 0 跳过**；通过源码与发布产物全量隐私扫描。

## [0.6.0] - 2026-12-08

### 品牌全面同步为「四叶工坊 · Clover Workshop」、项目主页深度焕新与 Windows 一键安装包正式发布

- **品牌名称、GitHub 仓库与程序元数据全链路深度同步**：
  - 正式统一项目名称为 **「四叶工坊 · Clover Workshop」**，GitHub 仓库由 `Shuang-Sec/DeltaCrafter-Fixed` 更名为 **`Shuang-Sec/CloverWorkshop`**（GitHub 自动保留历史 URL 与 Git 克隆永久重定向），同步更新 GitHub 仓库 About 介绍、Topics 标签与最新正式 Release；
  - `Directory.Build.props` 升级至正式语义版本 **`0.6.0`**（`AssemblyVersion` / `FileVersion` 同步 `0.6.0.0`，`Product` 升级为 `四叶工坊 · Clover Workshop`）；
  - 全面统一应用内标题栏与窗口标题（`四叶工坊 · Clover Workshop v0.6.0`）、系统托盘提示、启动日志、致命错误弹窗、设置页关于英雄卡、`SettingsViewModel` GitHub 主页入口与 `UpdateService` 手动下载指引至 `Shuang-Sec/CloverWorkshop`；
  - **100% 保持老用户数据与运行隔离向后兼容**：数据目录严格沿用 `%LocalAppData%\DeltaCrafterFixed`、单实例互斥键沿用 `DeltaCrafterFixed-Main`、开机自启计划任务沿用 `DeltaCrafterFixed-AutoStart`、主程序名沿用 `DeltaCrafter.Fixed.exe`，原 `DeltaCrafter-Fixed` 用户升级零配置丢失。
- **全新 Inno Setup 6 Windows 图形安装包正式发布（安装包 + 便携版双分发）**：
  - 新增 `installer/CloverWorkshop.iss`、原创 MIT 许可简体中文向导语言包 `installer/ChineseSimplified.isl`、中英双语安装前说明（`info-before-zh.txt` / `info-before-en.txt`）及四叶萌宠向导侧栏/角标视觉资源（`wizard-banner.bmp` / `wizard-small.bmp`），并完整收录 `licenses/InnoSetup-6.7.3-LICENSE.txt` 至 `THIRD-PARTY-NOTICES.md`；
  - 安装包（`CloverWorkshop-0.6.0-win-x64-Setup.exe`）采用 `lzma2/max` 固态压缩，支持简体中文 / English 双语自动适配、免安装期 UAC 干扰的当前用户默认安装（`%LocalAppData%\Programs\CloverWorkshop`，同时支持 `/ALLUSERS` 机器级安装）、自动创建桌面与开始菜单快捷方式、固定 `AppId` 平滑覆盖升级、`shellexec` 提权启动主程序，以及**卸载绝不删除 `%LocalAppData%\DeltaCrafterFixed` 个人数据**的强保护；
  - 升级 `scripts/build-release.ps1` 与 `scripts/Test-ReleasePrivacy.ps1`：按版本隔离输出至 `artifacts/v<Version>/`，一次构建同时产出 `Setup.exe` 与 `Portable.zip` 及各自 `.sha256`，并对源码目录（含 `installer/`）、展开目录、便携 ZIP 与最终 `Setup.exe` 执行全量隐私脱敏扫描（支持 `-SkipInstaller` 按需仅出便携版）。
- **项目介绍、视觉横幅、架构图与实拍截图全面更新**：
  - 深度重写优化 `README.md` 与 `README.en.md` 项目介绍，新增顶栏「一键下载与安装（Setup.exe / Portable.zip）」对比引导与老用户无痛升级说明，同步更新 `CONTRIBUTING.md`、`SECURITY.md`、`THIRD-PARTY-NOTICES.md`、`docs/构建与校准指南.md` 与 `docs/验证记录.md`；
  - 重绘中英文 `v0.6.0` 四叶萌宠卡通横幅（`docs/images/banner-hero.jpg` / `banner-hero.en.jpg`）、更新中英双语架构图（`architecture-pipeline.svg` / `architecture-pipeline.en.svg`），并在独立中性盘符 `--data-dir` 沙盒中实机重拍全套 **5 张 `v0.6.0` 真实 WinUI 3 界面截图**。

## [0.5.0-fix.2] - 2026-12-08

### 可爱卡通「四叶（Clover）」全面视觉焕新与总览界面精简

- **版本迭代**：`Directory.Build.props` 升级至 `0.5.0-fix.2`（`AssemblyVersion` / `FileVersion` 同步 `0.5.0.2`），延续独立配置隔离 `%LocalAppData%\DeltaCrafterFixed` 与 `DeltaCrafter.Fixed.exe`，支持与旧版本并排部署、零迁移风险。
- **《三角洲行动》军犬「四叶（Clover）」Q 版可爱卡通形象落地**：
  - 以支援型干员「旅人」身边的萨尔路斯猎狼犬搭档「四叶」为原型，绘制佩戴四叶草项圈吊牌与 K9 救援背心的三态 Q 版透明卡通原画（`CloverIdle.png` 待命微笑 / `CloverWatching.png` 乖乖守候 / `CloverWorking.png` 护目镜值勤），并生成全新 `AppIcon.png` / `docs/images/logo-mascot.png` 与 7 尺寸 `16–256px` `AppIcon.ico`；
  - 重构 `Controls/RatMascotView.xaml` 为圆润双层糖果相框的 Q 版四叶动态伴宠贴纸（贴底自然裁切、零底部悬空弧边，清理并对齐 `CloverWatching.png` 居中比例），随 `CozyIdle / Watching / Working / HappyLoot / Alert` 实时切换三态原画与全 `{ThemeResource}` 驱动的幸运四叶草 / 闪星 / 小宝石 / 卡通汗滴与惊叹号角标；同步更新 `DashboardPresentation.ResolveRatDialogue` 默认伴宠气泡文案为四叶口吻（彻底移除旧夜视仪与暗号术语，兼容既有枚举与配置）。
- **全面切换软萌可爱卡通双主题设计体系**：
  - `Design/Tokens.xaml` 升级为 **晴日四叶（奶油卡通浅色）/ 星夜四叶（星靛粉彩卡通深色）/ 高对比度** **97 键三主题 100% 对等、零冗余死键**色板（清理全部旧夜视仪/暗号点阵死键，四叶草薄荷绿 × 奶油蜜糖黄 × 草莓珊瑚粉 × 晴空糖果蓝），全站圆角整体升级为更柔和圆润的 `12px / 18px / 22px` 与 `1.5px` 轻盈卡通描边；
  - 浅色主按钮升级为高对比度（>10:1）蜜糖黄配深可可棕文字；`FacilityCard` 加粗顶部糖果色条与圆角进度条；`SettingCard` 左侧图标升级为圆角薄荷绿软萌徽章；`PageHeader` 改用跨系统锐利的**纯矢量四叶草图标**替代 Emoji 眉标；侧边栏底部主题切换升级为原生支持 UIA `InvokePattern` 与 `520px` 紧凑居中对齐的 `Button`，并同步修复 `Program.cs` 与 `LogViewModel.cs` 残留旧品牌文案。
- **精简界面复杂元素，保留全部实用文案与功能按钮**：
  - 彻底移除总览英雄卡底部复杂的「对暗号」滚动电台行与 `[↻ 对暗号]` 按钮（同步清理 `OverviewViewModel` 无用状态，同时保留 `L0` 纯函数向后兼容）；
  - 移除主窗口标题栏与设置页关于卡中的 `1·1·3` 暗号点阵胶囊，使顶栏与关于卡更清爽直观；
  - 完整保留所有核心操作按钮、流派徽章、四联遥测 KPI、3×3 安全箱货架、2×2 工位卡片、3h 哈夫币行情速览与运行日志多词筛选；在 `DashboardPresentation` 新增 `SanitizeSingleLineLog`（接入 `UiLogSink` 与 `OverviewViewModel`，根治 WinRT/COM 多行异常撕裂运行日志与总览动态的问题）与 `ComputeTrayIconGuid`（`TrayService` 按可执行文件路径与数据目录生成确定性 GUID，彻底规避并排升级目录或 `--data-dir` 沙盒触发 Windows `Shell_NotifyIcon` 路径绑定冲突；并支持 `--no-tray` 沙盒调试参数）。
- **双语 GitHub 主页、卡通横幅、架构图与实拍截图同步焕新**：
  - 重绘中英文四叶萌宠卡通横幅（`docs/images/banner-hero.jpg` / `banner-hero.en.jpg`）与浅粉彩卡通闭环架构图（`docs/images/architecture-pipeline.svg` / `architecture-pipeline.en.svg`，全矢量四叶草零 Emoji 依赖）；
  - 实机启动独立 `--data-dir` 沙盒并经中性盘符映射重拍全套 **5 张零裁切、零告警干扰、零本地绝对路径** 的真实 WinUI 3 界面截图，同步更新 `README.md` 与 `README.en.md`。
- **验证**：单元测试累计 **1177 通过、0 失败、0 跳过**（Release x64 零警告零错误，新增四叶伴宠文案、多行日志规整与托盘路径隔离 GUID 回归用例）；`Tokens.xaml` **97 键**三主题 100% 对等且 0 冗余死键；独立 `--data-dir` 沙盒纯 UIA 实机自动化验收通过（断言无 `对暗号`/`1·1·3`/`洲鼠工坊`/`鼠鼠值班` 残留、全部操作按钮与四工位齐全、日志 `# OCR 识别` 快捷筛选与清空态生效、侧边栏主题切换按钮原生 `InvokePattern` 在宽窗与 `520px` 紧凑窗均实现实时双主题切换与配置落盘、实拍验收 `CozyIdle`/`Watching`/`HappyLoot`/`Alert` 四种情绪与精简文案风格）；`Test-ReleasePrivacy.ps1` `Source` 与 `Package` 双模式隐私扫描通过。

## [0.5.0-fix.1] - 2026-12-07

### 三角洲「鼠鼠文化」深度视觉与交互升级、哈夫币行情可视化、双语 GitHub 主页与版本迭代

- **版本迭代**：`Directory.Build.props` 升级至 `0.5.0-fix.1`（`AssemblyVersion` / `FileVersion` 同步 `0.5.0.1`），延续独立配置隔离 `%LocalAppData%\DeltaCrafterFixed` 与 `DeltaCrafter.Fixed.exe`，老版本无痛平滑升级。
- **重塑纯正《三角洲行动》G.T.I. 战术鼠鼠视觉体系（告别幼稚卡通仓鼠）**：
  - 全新设计 **G.T.I. 四目 GPNVG-18 全景夜视仪战术潜行鼠士气章** 应用图标（256×256 `AppIcon.png` / `docs/images/logo-mascot.png` 与 7 尺寸 `16–256px` `AppIcon.ico`），并完全重写 `Controls/RatMascotView.xaml` 矢量徽标：带缺口暗灰战术鼠耳、ComTac 战术耳罩与麦杆、半面呼吸面罩、随 `RatMood` 实时变色的 4 颗 GPNVG-18 镜片、`HappyLoot` 大红钻石标与底部 **`1·1·3` 鼠鼠和平暗号灯条**；
  - `Design/Tokens.xaml` 升级为 **G.T.I. 信号翠绿 `#10D98D` × 哈夫币鎏金 `#F2B94B` × 大红 `#EF4455` × 战术青 `#38BDF8`** 语义色板，统一覆写 `ToggleSwitch`、`ToggleButton`、`HyperlinkButton`、`NavigationView` 激活条、`InfoBar` 与 `StatusBadge(Info)`（消除系统默认强调色割裂），扩展至 **102 键三主题（`Default` / `Light` / `HighContrast`）100% 对等校验**，全站坚持圆角不变量；同时修复总览主 CTA 悬停态与日志等级徽标在实时深浅切换下的颜色错位（新增 `Controls/LogLevelBadge` 替代旧 `Application.Current.Resources` 转换器）。
- **全四页深度界面完善与鼠鼠文化工程映射**：
  - **主窗口外壳（`MainWindow`）**：标题栏新增 `1·1·3` 鼠鼠暗号微信号灯条并支持窄窗自适应分级隐藏（`< 640px` / `< 560px` 零遮挡窗口控制键）；`CompactModeThresholdWidth` 下调至 `420px` 避免 520px 窄窗汉堡键覆盖眉标；侧边栏底部新增 **一键深浅主题切换**，与设置页下拉框双向同步落盘；支持子页 `NavigateTo` 快捷跳转并优化初始 DPI 自适应逻辑窗口尺寸（`1240×920` 并夹紧显示器 `WorkArea`）；
  - **总览指挥台（`OverviewPage` / `OverviewViewModel` / `FacilityCard` / `SafeBoxBadge` / `TelemetryTile`）**：
    - `PageHeader` 新增等宽战术眉标（`G.T.I. BLACK SITE // 阿萨拉特勤处后勤终端`）与右侧 **自动推导鼠鼠流派徽章**（`囤囤鼠 · 印钞流` / `哈基蜂 · 均衡流` / `跑刀鼠 · 速出回血` / `卡战备 · 自给流` / `倒爷鼠 · 定向出货`）；
    - 英雄指挥台内置 **可点击「对暗号」切换的 10 条阿萨拉后勤电台播报**，支持在设置页切换 **「鼠鼠电台 / 精简战术」** 双文案风格（`AppSettings.CopyTone`，向后兼容旧版 `settings.json`）；
    - 新增 **响应式四联 G.T.I. 遥测 KPI 栏（`Controls/TelemetryTile`）**：宽窗 4 列横排、窄窗自动 2×2 折行零截断，零值呈中性静音态、活跃态点亮鎏金/大红/翡翠语义边框；严格排除需人工阻塞工位与非榜首在制物品防时产虚高，并准确汇总 `在制 · 待领 · 需人工` 三态副标；
    - 升级待上架断点货架为 **「3×3 安全箱待上架货架」**（全新 `Controls/SafeBoxBadge` 9 格主题感知微缩格阵 + 逐件物品胶囊 + 完整悬停摘要）；
    - `FacilityCard` 新增顶部圆角工位信号色条、`TECH-01`~`ARMOR-04` 战术编号、同物品防残留单次批量标签（`DashboardPresentation.FormatBatchQuantityBadge`）、严格按当前在制物品匹配的缓存哈夫币收益提示（杜绝把下轮榜首利润挂到不同物品名下）、进度条百分比与 `PhaseReady` 暖金「得吃 · 可领」高亮边框；值班动态卡新增「查看全部日志 →」直达链接；
  - **制造计划页（`PlanPage` / `PlanViewModel` / `ProfitPlanService`）**：
    - `ProfitPlanService` 暴露只读 `LatestSnapshot` 并在行情更新时同步刷新总览与计划页；顶部「调度与补料策略 | 交易行自动上架」宽窗（`≥ 820px`）自动双列并排、窄窗单列堆叠；
    - 新增 **「囤囤鼠行情速览 · 哈夫币利润榜（3H CACHE）」** 2×2 四工位时利/总利对比卡（含 `生效 · 时利` / `生效 · 总利` / `自定义` 实时激活标识、窄窗标题防裁切 `WrapPanel` 与原地差量更新零闪烁）；
    - 2×2 设施配置卡新增等宽编号、实时预估收益副标，并将 `CheckBox` 升级为风格统一且文案明确的 **「自动上架 / 留仓自用」G.T.I. 翡翠 `ToggleSwitch`**（完整保留 `AutoSuggestBox` 经典 `{Binding}` 与失焦落盘契约）；
  - **运行日志与工坊设置（`LogPage` / `SettingsPage`）**：
    - 运行日志页新增带实时激活高亮的 `# 交易行上架` / `# OCR 识别` / `# 利润行情` / `# 制造计划` / `# 仅警告/错误` `ToggleButton` 快捷筛选胶囊、`Controls/LogLevelBadge` 双主题自适应等级徽标与等宽行分隔；
    - 设置页新增 **「电台文案风格」** 配置项，关于英雄卡内嵌可折叠 **「三角洲『鼠鼠文化』× 工程安全红线对照」** 速查面板。
- **中英双语 GitHub 项目主页与全套实拍截图同步升级**：
  - 新增完整原生英文文档 [README.en.md](README.en.md) 并与 [README.md](README.md) 顶部互链；同步更新 `scripts/Test-ReleasePrivacy.ps1` 与 `scripts/build-release.ps1` 纳入 `README.en.md` 扫描与打包；
  - 重绘中英双版 **G.T.I. Black Site 视觉横幅**（`docs/images/banner-hero.jpg` / `banner-hero.en.jpg`）与 **双语端到端闭环架构图**（`docs/images/architecture-pipeline.svg` / `architecture-pipeline.en.svg`，扩充跨平台字体安全边距）；
  - 实机启动独立 `--data-dir` 沙盒 WinUI 3 应用，重拍并更新 **5 张零裁切全页实拍截图**（深/浅双主题总览、制造计划首屏全览、带错峰时间戳的运行日志、工坊设置与关于卡）并全部嵌至中英文 GitHub 主页。
- **验证**：单元测试累计 **1163 通过、0 失败、0 跳过**（Release x64 零警告零错误，新增覆盖在制物品利润防错挂、需人工工位排除、三态副标汇总、手动换品批量防残留、`HasLogSearchToken` 与 `ProfitBoardRow` 激活态等回归测试）；通过 `Tokens.xaml` **102 键**三主题 100% 对等校验、独立 `--data-dir` 沙盒 19 项实时交互断言与 520px/680px 窄窗 + 浅色日志主题实拍核验，以及完整 `scripts/build-release.ps1` 自包含打包与 `Test-ReleasePrivacy.ps1` `Source` / `Package` 双模式隐私脱敏扫描。

### 以下为合并入 `0.5.0-fix.1` 的前期深度修复与演进记录（2026-11-28 – 2026-12-07）

### 2026-12-07 全新「洲鼠工坊 · DeltaRat Forge」品牌视觉、战术鼠鼠 WinUI 3 界面重构与 GitHub 主页升级

- **全新品牌与三角洲鼠鼠文化视觉体系（完全兼容既有配置隔离）**：
  - 确立品牌名 **「洲鼠工坊 · DeltaRat Forge」**（保留仓库代号 `DeltaCrafter-Fixed`、`DeltaCrafter.Fixed.exe`、`DeltaCrafterFixed-Main` 单实例键与 `%LocalAppData%\DeltaCrafterFixed` 数据目录，老用户零迁移风险）；
  - 全新绘制圆角战术鼠鼠应用图标（`AppIcon.png` 256×256 透明圆角 + 7 尺寸 `16–256px` `AppIcon.ico`）与深/浅/高对比度三主题战术暗金 × 夜视仪翠绿设计令牌（`Design/Tokens.xaml`、`Design/Cards.xaml`）。
- **WinUI 3 桌面界面全面升级与新能力可视化**：
  - **原创矢量战术鼠鼠伴宠（`Controls/RatMascotView`）**：随调度器模式与四工位实况在 `CozyIdle / Watching / Working / HappyLoot / Alert` 间实时切换头盔夜视仪光效、表情与贴心提示气泡，全部颜色走 `VisualState` + `{ThemeResource}` 支持实时深浅切换；
  - **总览指挥台重构（`OverviewPage` / `OverviewViewModel`）**：新增响应式英雄指挥卡、战术暗金主操作按钮（`RatPrimaryButtonStyle`）、四大能力状态胶囊（`PP-OCRv5` 离线视觉 / 自动循环 / 交易行上架档位 / 待上架队列）、**「鼠鼠待上架货架」**断点续卖横幅（由 L3 新增线程安全 `AutomationCoordinator.PendingSalesSnapshot()` 驱动）、按游戏真实 2×2 镜像排布的四工位卡片（修复原 4 卡窄窗 3+1 孤卡折行）以及带工位专属图标徽章（`FacilityIconBadge`）、实时制造进度条与策略微标签的 `FacilityCard`；
  - **全页响应式窄窗与多 DPI 适配（`Controls/WrapPanel`、`MainWindow`）**：新增轻量零依赖 `WrapPanel` 接入总览页操作栏/能力胶囊、计划页上架防坑徽章、日志页筛选工具条与设置页关于英雄卡，配合 `NavigationView` 860px 自动折叠紧凑导轨，实测窄至 `680px` 仍零裁切；`MainWindow` 改用基于 `GetDpiForWindow` 与显示器 `WorkArea` 夹紧的物理像素换算（`DashboardPresentation.ComputeInitialWindowPhysicalSize`），修复 `AppWindow.Resize` 在 125%/150% DPI 下将逻辑尺寸误作物理像素导致窗口缩窄的隐患；
  - **制造计划 / 运行日志 / 设置页升级**：计划页拆分为「调度与补料策略」与「交易行自动上架防坑护栏」两张语义卡并为 2×2 工位卡加入专属色标与防挤压排版（严格保留 `AutoSuggestBox` 经典 `{Binding}` 不变量）；运行日志页新增多关键字空格 AND 实时搜索框、实时同步总数的可见条数胶囊（同步修复非命中新日志到达时分母滞后及环形缓冲淘汰同步问题）、语义等级微徽章与零匹配空态「重置筛选条件」引导；设置页升级为「关于洲鼠工坊」英雄卡并新增 GitHub 主页快捷入口；
  - **纯函数展示层（`L0/DashboardPresentation.cs`）与启动韧性加固**：将鼠鼠对话推导、制造进度条计算、待上架队列汇总、工位策略标签、日志多词搜索/条数格式化与 DPI 物理窗口换算抽离至零 UI 依赖的 L0 纯函数层；`AppDataBrick` 新增可选 `--data-dir` 隔离参数并拦截冲突选项与非法路径字符（默认仍严格保持 `%LocalAppData%\DeltaCrafterFixed` 与 `DeltaCrafterFixed-Main` 单实例键不变）；`TrayService` 统一 `ContextFlyout` 与 `ForceCreate` 异常时的资源释放与 `SecondWindow → PopupMenu → 无托盘主窗` 降级保护（避免关闭窗口误隐藏无托盘窗口）。
- **GitHub 项目主页焕新**：
  - 重构 `README.md`，新增原创战术鼠鼠工坊视觉横幅（`docs/images/banner-hero.jpg`）、深浅双主题真实 UI 渲染预览（`docs/images/ui-overview-dark.png` / `ui-overview-light.png`）、五卡等宽跨平台字体的端到端闭环 SVG 架构图（`docs/images/architecture-pipeline.svg`）、实测硬指标总览表与全部最新功能模块化展示，修复失效的 `logo=windows` 徽标并同步更新 `docs/验证记录.md` 与 `docs/构建与校准指南.md` 中的模板修订号与测试计数。
- **验证**：新增 `DashboardPresentationTests` 39 项回归测试（覆盖 2×2 排布、全部鼠鼠情绪优先级与负值钳制、进度条时钟倒退/到期边界、待上架损坏条目与截断、策略标签矩阵、日志多词筛选与计数边界、多 DPI × 多工作区窗口换算、`PendingSalesSnapshot` 防御拷贝与 `--data-dir` 隔离/异常参数防护）；Release x64（含 WinUI 3 XAML）零警告零错误，单元测试 **1122 通过、0 失败、0 跳过**；完成 `Tokens.xaml` 三主题 44 键 100% 对等校验、Edge 无头渲染核验 `architecture-pipeline.svg`、独立沙盒 `--data-dir` 实机拉起自包含 WinUI 3 应用并完成交互与窄窗全套自动化验收（覆盖 1180×780 初始窗口、780px/680px 窄窗全四页零裁切、日志实时过滤与新日志分母同步刷新+一键重置、制造计划 `AutoSuggestBox` 失焦落盘与 `Custom ↔ HourlyProfit` 往返恢复、设置页实时深浅主题切换），以及完整 `scripts/build-release.ps1` 自包含打包与 `Test-ReleasePrivacy.ps1` `Source` / `Package` 双模式隐私扫描。

### 2026-12-02 持久化待上架队列（断点续卖）、价格变动提醒「(已售罄)」优雅退出与单设施开工失败隔离

- **根因（依据 2026-12-02 `03:33–03:35` 实机日志与同帧诊断截图）**：
  - `03:33–03:34` 工作台（`4.6×30mm AP SX`）、制药台（`战地医疗箱`）与防具台（`重型突击背心`）均已正常领取并续造成功，待售列表暂存在内存变量 `collectedForSale` 中；
  - `03:34:46` 轮到技术中心补齐「XCOG突击3.5倍瞄准镜」缺料时弹出「价格变动提醒」弹窗，点击确认后剩余缺料「强力胶」变为 `(已售罄)` 且弹窗不再包含「购买成功」文案；旧 `PurchaseConfirmationDialogRoi`（`W=0.55`）未覆盖右侧 `(已售罄)` 列（`x≈0.72..0.78`），且 `WaitForReplenishOutcomeAsync` 未识别价格变动弹窗内的已售罄或确认后滞留态，干等 15 秒抛出 `StepFailedException("确认购买缺料")` 中断整轮；
  - 中断直接跳过了本轮交易行上架阶段并丢弃内存中的 `collectedForSale`，且 `04:05` 下一轮补跑时三设施已进入制造中状态，导致已领取的产物滞留仓库未再上架。
- **深度修复**：
  - **持久化待上架队列（断点续卖）**：`RunState` 新增向后兼容字段 `ScheduleState.PendingSales`（`PendingMarketSale`，含唯一 `Id`、设施、展示/匹配名、预设白名单约束、`DesiredQuantity` 与入队时间）；`ScheduleEngine.RecordCollectionCheckpoint` 在单次持锁与单次写盘内原子保存设施空闲态、清空旧开工标记并持久化待售项（同时在读取与清理路径防御损坏空条目及无效设施枚举）；`MarketSellFlow.SellBatchAsync` 与 `AutomationCoordinator.RunAutoSellStageAsync` 支持逐项 `onItemResolved` 即时核销并同步写入摘要（批次中途异常或取消绝不重复卖出前序已上架物品且保留已上架报告），仅在交易行实际处理完毕（上架成功或明确绑定/未找到/预设不符/栏位满/弹窗闸门跳过）时移除；修复 `MarketSellFlow.EnsureOnMarketSellCoreAsync` 在 3 次点击顶栏「交易行」均未命中时误将 `!clickedMarket` 当成「已在出售页」的隐患，确保导航失败一律返回 `false` 并以 `RetainForRetry=true` 保留待售队列待下轮补卖；同时提供 72 小时过期与关闭设施自动上架时的前置清理保护；
  - **修复「价格变动提醒」含 `(已售罄)` 与确认后滞留场景**：将 `ScreenProbe.PurchaseConfirmationDialogRoi` 宽度由 `0.55` 扩至 `0.68`（完整覆盖右侧单价与 `(已售罄)` 列），新增右侧状态列专项 ROI `PurchaseConfirmationStatusColumnRoi` 与红通道线性对比度增强 `CropAndEnhanceRedText`（将暗灰背景上暗红小字「(已售罄)」拉升为高对比度灰度图），扩充 `HasSoldOutMarker` / `IsPriceChangeSoldOutText`（兼容多分辨率下 Windows OCR 误读 `已售馨`/`已罄`/`〔己售〕`/`(已售)`）与 `ReadPurchaseDialogStateFromFrameAsync` / `InspectOrConfirmPurchaseDialogAsync`；`CraftStartFlow.WaitForReplenishOutcomeCoreAsync` 在命中 `SoldOut` 时零点击直接按有界 ESC 退回生产页，在确认点击后仍滞留超过 `2.5s`（或无按钮滞留 `4s`，含临界 15s 截止时的宽限延展与终检）时不再重复点击确认，同样按有界 ESC 退回并按单设施缺料/售罄受阻优雅返回，且在宽限等待期间优先检测 `WarehouseFullException` 绝不吞异常；
  - **单设施开工失败隔离与单帧最深模态优先返页恢复**：新增 `CraftStartFlow.IsIsolatableCraftFailure`（仅对普通步骤失败放行隔离，严格排除用户取消、仓库已满、未知画面卡死、窗口失焦/关闭、网络断线与未知确认弹窗，含 `InnerException` 链）、单帧最深模态优先分类器 `ScreenProbe.DetectCraftOverlayScreenFromFrameAsync`（严格按 `price-change-dialog → replenish-popup → production → specops-home` 顺序分类，杜绝半透明遮罩下露出的顶栏「全部类型」导致弹窗误判或提前通过校验）以及严格递减层级 DAG `RecoverToSpecOpsHomeAsync`（绝不对未知画面盲按 ESC）；`AutomationCoordinator.RunSpecOpsRoundCoreAsync` 在单设施开工抛出可恢复失败并安全退回总览后继续完成其余工位观察与本轮已领取产物上架，并在收尾后仍抛出原失败异常以保留完整的错误日志、通知与退避语义（同时保留并存的末尾不完整观察摘要）。
- **验证**：新增 43 项核心回归用例（`PriceChangeSoldOutReplenishTests` + `PendingSalesAndFailureIsolationTests`），包含脱敏实机失败夹具 `Fixtures/price-change-sold-out.png` 在 **2560×1440 / 1920×1080 / 1600×900 / 1280×720** 四种 16:9 分辨率下 PP-OCRv5 与 Windows OCR 双引擎全量回放（100% 识别 `SoldOut`、零误点）与 `purchase-confirm.jpg` 正常确认正例回放、交易行入口失败保留待售队列、断点续卖跨重启与真实 `onItemResolved` 逐项核销防双卖、宽限期内仓库满不吞异常与临界 15s 收尾、以及 2026-12-02 凌晨现场完整编排回放；Release x64（含 WinUI）零警告零错误，单元测试 **1083 通过、0 失败、0 跳过**；`Test-ReleasePrivacy.ps1` `Source` 与 `Package` 双模式通过。

### 2026-12-01 全链路 CJK 繁异体/日文新字体转简体规范化、上游零宽字符清洗与领取瞬时错误安全补点

- **根因（依据 2026-12-01 `02:01`、`04:00` 与 `10:38` 实机日志及诊断原图）**：
  - `10:38:42` 在制药台列表查找「感知强化剂」时，该物品清晰位于第 1 页第 7 行，但 PP-OCRv5 多语种 CJK 字典（18,385 字，含繁体与日文新字体）在 `2.0x` 与 `1.5x` 下将「强（U+5F3A）」识别为极易混淆的异体字「強（U+5F37）」（同时将「体能强化剂」读作「体能強化剂」），导致严格配方名匹配静默失败；
  - `04:00:51` 行情接口返回的 `.45 ACP Super\u200B` 携带不可见零宽空格（`U+200B`，不属于 `char.IsWhiteSpace`），原 `Trim()` 与 `TextMatch.Canonical` 均未剥离，构成后续配方查找潜伏缺陷；
  - `02:00:57` 点击工作台领取槽位时游戏服务器瞬时弹出顶部提示「连接失败（错误码：29）请求失败！请重试~」，原流程未对明确瞬时错误提示做有界补点导致延误 30 分钟（2:31 重试后全部正常领取续造并上架 `7.62×39mm AP 120/176`、`战地医疗箱`、`H09防暴头盔`）。
- **深度修复**：
  - **新增 `CjkSimplifiedNormalizer` 并贯穿 OCR 输出与匹配双层**：结合康熙部首/CJK 兼容字局部 `FormKC`、Windows `LCMapStringEx(LCMAP_SIMPLIFIED_CHINESE)`（覆盖全部约 3,500 繁体汉字如 `強→强`、`護→护`、`維→维`、`戰→战`、`領→领`）以及日文新字体/异体映射表（如 `産→产`、`黒→黑`、`戦→战`、`弾→弹`、`撃→击`、`薬→药`、`剤→剂`、`軽→轻`），原样保留全部 ASCII、标点与 `℃`；同步接入 `RapidOcrEngineBackend.ConvertResult`（保护全站页面探针、按钮、配方列表与市场网格）与 `TextMatch.Canonical`；实测全部 114 项内置简体目录条目 0 变样；
  - **零宽/不可见格式字符清洗**：`CjkSimplifiedNormalizer.StripFormatCharacters` 在 `ProfitAdvisorBrick` 入库、`RapidOcrEngineBackend` 输出与 `TextMatch.Canonical` 全链路剔除 `UnicodeCategory.Format`（`U+200B`/`U+FEFF` 等）；
  - **生产列表原生 `1.0x` 兜底与诊断样例日志**：`CraftStartFlow.ScanListPageAsync` 在高分屏（`Width >= 1920`）下 `2x / 1.5x` 未命中时追加同帧 `1.0x` 复核，未命中调试日志同步打印读到行样例；
  - **领取入口瞬时服务端错误安全补点 1 次**：`CollectFlow.WaitForCollectEntryWithTransientRetryAsync` 复读顶部 Toast 区，仅在显式观测到「请求失败/连接失败 + 请重试/错误码」（且非仓库空间不足）并等待 `1.8s` 后确认仍留在特勤处总览页时安全补点 1 次槽位，绝不触碰生产页同位按钮。
- **验证**：`20261201-103842-fail-查找物品.png` 实图回放 `2x / 1.5x / 1x` 制药台首页 8 项配方（含 `感知强化剂` 与 `体能强化剂`）全部 **8/8（100%）** 精准命中；Release x64 零警告零错误，单元测试 **1040 通过、0 失败、0 跳过**（新增 18 项回归用例）；`Test-ReleasePrivacy.ps1` `Source` 与 `Package` 双模式通过。

### 2026-11-30 修复大厅 ESC 左侧系统抽屉被误判为模式选择页死循环点击与前台切回首帧误按 ESC

- **根因（依据 2026-11-30 `00:58–09:56` 连续 14 轮失败日志与 13 帧实机诊断截图）**：
  - `00:58:55` 定时触发时游戏窗口处于非最小化后台遮挡态，`GameWindowBrick.TryEnsureForeground` 经 ALT 解锁前台后在 `GetForegroundWindow()` 命中瞬间零等待即返回，随后的 GDI `BitBlt` 在 DWM/DX 首帧完成呈现前采到了残留桌面画面；
  - `LaunchFlow.NavigateToLobbyAsync` 在首次遇到未知画面时未做短时稳定复采即立刻发出 `ESC`，此时游戏其实已渲染出大厅画面，导致原本已在大厅的游戏被误按进了**左侧 ESC 系统抽屉菜单**（上半为 `烽火地带`/`全面战场`/`黑潮爆破`/`黑鹰坠落` 纵向模式卡，下半为 `进入特勤处`/`客服`/`设置`/`退出游戏` 系统入口）；
  - `ScreenProbe.ReadModeSelectionFromFrameAsync` 的左侧纵向卡片兜底分支（`X=0.02..0.28, Y=0.16..0.80`）未排除底部系统抽屉条目，将该大厅 ESC 菜单误判为启动「模式选择」页；同时 `LaunchFlow` 对 `SelectMode` 未设点击上限，导致每 6 秒对已选中的「烽火地带」卡片无效连点 35 次直至 240 秒超时，反复失败 14 轮长达 9 小时（期间 `03:03` 自动重连后仍陷在同款死循环中）；同期复核历史 `fail-等待大厅` 截图确认 `2026-11-29 20:17` 及更早对局/好友页均属独立场景，非同类误判。
- **深度修复**：
  - **后台切前台 DWM 稳定等待（`GameWindowBrick`）**：新增 `ForegroundTransitionSettleMs = 300ms` 与可测边界 `EnsureForegroundWithSettle`，仅当目标窗口由非前台切换到前台成功时留出 300ms 合成等待并复核前台与客户区（已在前台或激活失败零额外开销）；
  - **首次未知画面短时稳定复采（`LaunchFlow`）**：新增 `ProbeScreenBeforeDispatchAsync`（`UnknownScreenSettleMs = 1500ms`），首次识别未知画面且尚未消耗未知 ESC 预算时先等待并复采一帧，过滤刚前台化 DWM 残留帧或切页过渡帧，避免把已在大厅的游戏误按进 ESC 菜单；
  - **大厅 ESC 系统抽屉独立识别、互斥排除与有界恢复（`ScreenProbe` / `LaunchFlow`）**：
    - 新增 `LaunchFlow.LobbySystemMenuScreen`（`"lobby-system-menu"`，在 `KnownScreens` 中优先于 `mode-select`）、`ScreenProbe.LobbySystemMenuCardsRoi` / `LobbySystemMenuFooterRoi`、`IsLobbySystemMenuText` 与单帧缓存探针 `ReadLobbySystemMenuFromFrameAsync`：要求上半模式卡区至少命中 2 张模式卡（兼容 PP-OCRv5 与 Windows OCR 回退，且彻底排除对局内暂停菜单）且下半系统区命中「进入特勤处 + 系统项」或全部三项「客服 + 设置 + 退出游戏」（彻底排除启动模式选择页与特勤处左下角 `Tab 进入特勤处` 提示）；
    - `IsModeSelectionMenuText`、`ReadModeSelectionFromFrameAsync`、`MatchScreenFromFrameAsync(..., mode-select)` 与 `ClickModeEntryAsync` 全面互斥排除大厅 ESC 系统抽屉，杜绝再对其点击「烽火地带」；
    - `LaunchFlow.DispatchLobbyScreen` 为 `lobby-system-menu` 分配独立有界动作 `EscapeLobbySystemMenu`（上限 `MaxLobbySystemMenuEscapes = 2`，不消耗 `UnknownEscs`）安全按 ESC 返回大厅，同时为 `SelectMode` 补充硬上限 `MaxModeSelectClicks = 5` 防止任何异常页面再陷入 240s 死循环连点。
- **验证**：新增 29 项核心单元与合成帧实机 OCR 回归用例（覆盖 `ModeSelectionCompatibilityTests`、`LaunchNavigationGuardTests`、`ForegroundActivationTests`），Release/Debug x64 全量构建零警告零错误，单元测试 **1022 通过、0 失败、0 跳过**；离线回放全部 13 张 2026-11-30 凌晨失败原图（`13/13` 命中 `lobby-system-menu`、`mode-select = false`，代表帧在 PP-OCRv5 与 Windows OCR 双引擎下均全通过）、2 张负例原图（对局中与好友页均零误判）以及 `17:59` 特勤处原图（4 工位含防具台 `00:00:01 → ReadyToCollect` 全部稳定判定）；`Test-ReleasePrivacy.ps1` `Source` 与 `Package` 双模式通过。

### 2026-11-30 修复临近完工倒计时（如 `00:00:01`）在观察窗口内自然归零导致假失败与 30 分钟退避

- **根因（依据 2026-11-30 `17:58–18:00` 定时实机日志与同帧诊断截图）**：
  - 本轮进入特勤处总览页时，工作台与制药台已可领取，而防具台（`GN重型头盔`）恰好只剩 **`00:00:01`**；第 1 遍（2x）读出 `Crafting 00:00:01`，2.1 秒后的第 2–5 遍（1x/2x 交替）防具台已自然完工并连续 4 遍稳定读出 `ReadyToCollect`；
  - `CollectFlow.ResolveSlot` 原规则无条件丢弃 `Crafting` 首票之后的全部 `ReadyToCollect` 票（未判断首票倒计时按实际流逝是否已可能归零），导致防具台锁死在已过期的 `00:00:01` 首票上，连续 5 遍仍被误报为 `仅一票,未获第二票`；
  - 随后的末尾统一观察已在 2 遍内稳定确认全部 4 个工位（含 `防具台=ReadyToCollect`）并落盘，但 `AutomationCoordinator.RunRoundAsync` 仍无视末尾已恢复事实：先执行 `ApplyAfterRunAsync` 误判“下一轮已在眼前、保持游戏打开直接衔接”，紧接着又抛出开头 `batch` 失败并触发 **30 分钟失败退避**，使已完工的防具台白白滞留半小时。
- **深度修复**：
  - **`CollectFlow.ResolveSlot` 支持到期自然转可领取并修正有效票计数**：新增 `CanHaveCompletedCrafting`（`CraftCompletionGraceSeconds = 2.0s`，覆盖整秒显示与实测入页首帧约 1.7s 计时同步跳变）；当 `Crafting` 首票按实际流逝已可能归零时，允许后续 `ReadyToCollect` 票接替为新基准，但仍强制要求**至少两票独立 `ReadyToCollect` 才达成一致**；对剩余时间较长（如 `00:58:09`）的在制工位继续严格丢弃负向票，且失败诊断票数仅统计未被丢弃的有效票（避免早到负向票把“仅一票”误报成“多票冲突”）；同时在 `ObservationBatch` 记录剩余时间补偿基准时间戳 `ObservedAtMs`（规避 `DumpAsync` 耗时造成的时钟基准漂移）；
  - **`AutomationCoordinator.RunRoundAsync` 末尾有界补位、去重摘要与权威失败退避判定**：抽出可测编排边界 `RunSpecOpsRoundAsync`，仍在特勤处总览页时通过 `SelectCatchUpFacilities` 执行最多 1 次有界补位，处理「初读瞬态未定但末尾稳定确认为可领取/空闲」或「初读制造中、经实测流逝已自然完工并在末尾双票确认为可领取」的启用工位（拒绝重复处理、拒绝受阻/禁用/负流逝及长剩余时间误触发），补位后统一复核并随同轮一次前往交易行；延迟汇报未动作工位的静态状态以消除补位工位的“制造中+已领取”重复矛盾摘要；通过 `SelectIncompleteObservation(plan, final)` 始终以权威末尾复核为准且仅对已启用工位判定观察缺陷（杜绝“初读已恢复工位被误报而掩盖末尾真实未定工位”及“未启用工位拖累启用工位进入 30 分钟退避”），并经 `ShouldKeepGameOpenForImminentRun` 禁止在即将进入失败退避时误报“下一轮已在眼前”。
- **验证**：新增 20 项核心单元与端到端编排回归测试（`SlotConsensusTests` 11 项 + `RoundCatchUpOrchestrationTests` 9 项），完整覆盖 2026-11-30 真实 5 遍时序、`00:00:00` 边界、宽限前后早到误票保护与有效票数统计、长倒计时连续 4 票抗误杀、有界补位完整闭环（含手动自留保护、`NeedsManual` 不覆盖、摘要去重、取消中断、禁用工位隔离与权威末尾报错）；Release x64 全量构建零警告零错误，单元测试 **993 通过、0 失败、0 跳过**；`Test-ReleasePrivacy.ps1 -Mode Source` 通过。

### 2026-11-29 根除多格亮起可售大件被 `HasBoundBadge` 假阳性误杀与主仓库滚动条外侧雾面误抖

- **根因（依据 `18:10–18:12` 定时实机全链路验证日志与同帧截图离线复现）**：
  - 本轮 `4.6×30mm AP SX` 成功从 `30/150` 调节并上架全量 **`150/150`**（`521,563`），`精英防弹背心（全新）` 成功上架 `1/1`（`342,185`），主仓库第 1 页 5 个压暗「精密护甲」全部零误点跳过（`relL=0.48–0.56`）；
  - 但主仓库第 3 页真正亮起可售的 3×2「精密护甲维修包」（`relL=1.00, 亮=223.5`）虽已被 `EvaluateTileDimmedRelative` 准确判为亮格（`IsDimmed=false`），却因旧 1×1 像素检测 `HasBoundBadge(..., cellH)` 切中 3×2 金属白色箱体边角触发假阳性并被 `MarketSellFlow` 硬跳过（跨 6 张真实交易行出售页共 199 格实测：`HasBoundBadge` 对 39 个真实压暗绑定格召回率为 **0/39**，反而对亮格产生多起假阳性）；
  - 同时 `IsGridScrollbarUnchanged` 原采样宽度（`W=0.016`，`x=0.948..0.964`）有 87% 落在仓库右侧面板外的动态雾面背景中，导致主仓库触底后重复空翻 4 次。
- **深度修复**：
  - **统一 `ScreenProbe.BuildMarketGridCluster`**：在交易行「出售（请选择要上架的道具）」页中，由游戏引擎着色器压暗判定 `EvaluateTileDimmedRelative` 作为唯一可售亮度硬过滤，仅对已压暗格（`dimmed=true`）附加 `HasBoundBadge` 标记，**彻底杜绝亮起多格大件被 1×1 像素启发式误杀**（点开弹窗后仍由 Stage 2 严格复核全名与绑定/禁售红线）；同步将点击坐标夹紧在网格视口 `[gridLeft+4..gridRight, 4..gridBottom]` 内，并将同页连续上架后的网格刷新等待从 `180ms` 提升至 `260ms`；
  - **收紧滚动条轨道与网格变化检测边界**：依据实图逐列像素测量（滚动条严格位于 `x=0.9473..0.9502`），将 `IsGridScrollbarUnchanged` 轨道收紧至 `x=0.9465..0.9520`、`IsGridRegionUnchanged` 右扩收紧至 `+0.003`，彻底隔绝面板外雾面动画干扰。
- **验证**：跨 6 张真实交易行原图（199 格）回放实测 `亮格误标绑定 = 0/160`、全部 `39` 个压暗格 `100%` 跳过；`18:12` 实图亮色「精密护甲」12/12 扫点全部放行、`15:43` 实图 5/5 暗色「精密护甲」全部跳过；Release x64 零警告零错误，单元测试 **973 通过、0 失败、0 跳过**（新增 2 项回归用例）；`Test-ReleasePrivacy.ps1` `Source` 与 `Package` 双模式通过。

### 2026-11-29 交易行自动上架全量批量回填、配方产量持久化缓存与滑条/售位硬保护

- **根因（依据 `15:42–15:43` 实机全链路验证日志）**：PP-OCRv5 与伽马无关压暗格过滤已零误点、零悬停浮窗完成 `LA-3C绿色激光镭指` 自动上架，但因该批次早在字段上线前开工导致 `lastAssistantCraftedQuantity` 为 `null`，且虽然 33 秒后同轮续造已准确读出 `*4` 并落盘，`collectedForSale` 中先前构建的请求未同步回填 `DesiredQuantity`，触发弹窗跳过数量调节只卖出了 `1/4`。
- **深度修复**：
  - **配方产量持久化缓存 + 同轮重造回填 + 实机标定默认表**：`ScheduleState` 新增向后兼容字段 `KnownRecipeBatchQuantities`（键为 `TextMatch.RecipeCanonical`），`CraftStartFlow` 每次选中或开工配方时自动从实机详情标题学习并持久化 `*N`（即使后续缺料受阻也会保留学习值），`ScheduleEngine` 提供「实机已学习缓存 → 9 项实机截图直接核验的多产出默认表」双层解析（实机读数恒优先于默认表）；`AutomationCoordinator` 在全工位续造完成后通过 `BackfillSaleRequestQuantities` 统一回填 `DesiredQuantity`，`AutomationCoordinatorDebug` 只读核验同步注入目标批量；
  - **滑条拖拽自动回退、售位超限回调与弹窗入场光标停泊**：`InputBrick` / `ScreenProbe` 新增平滑拖拽原语 `DragBetween` / `DragNormalizedPoints`，`AdjustListingQuantityAsync` 在 UMG 滑条忽略单点轨道时自动回退按住滑块拖拽，并新增 `WillUse > Avail` 售位超限守卫（小步 `+` 越界单步回调，大跨度滑条越界按比例回拉并收敛至可用售位对应的最大安全数量，绝不触发售位不足拒单）；打开上架弹窗后先将光标停泊至窗外安全点 `(0.684, 0.785)` 再等待 `850ms` 稳定，杜绝与第 5–6 行仓库格重叠吞掉 `+` 悬停事件；
  - **多件总收入复核与多售位精确扣减**：`ReadListingModalFromFrameAsync` 改为按 `单价 × 当前出售数量` 计算多件税前基准额用于金色预期收入 OCR 复核；`MarketSellItemOutcome` 记录实际消耗售位 `SlotsConsumed`，`ScanAndProcessBatchSinglePassAsync` 按真实消耗售位扣减剩余栏位（如 150 发子弹消耗 3 售位）。
- **锚点实图复核与验证**：跨 4 张真实「△ 上架物品」原图逐像素核验，`anchors.json` `rev 13` 的 `qty-minus`/`qty-plus`/`qty-slider-left`/`qty-slider-right`/`price-minus`/`price-plus` 与实图中心误差均 `< 1 px`；Release x64 零警告零错误，单元测试 **971 通过、0 失败、0 跳过**（新增 18 项回归用例）；`Test-ReleasePrivacy.ps1` 通过。

### 2026-11-29 交易行压暗不可售格伽马无关自校准过滤、悬停浮窗零污染与错弹预拒点深度优化

- **根因（依据 11:25 PP-OCRv5 首轮实机日志）**：PP-OCRv5 已准确读出全部中文/口径物品名，但实机暴露出 3 项非 OCR 缺陷：
  1. 旧压暗判定依赖绝对像素最大值 `maxLum < 148` 且向上外扩 `tileTop - cellH*0.06`，在高亮度/HDR 画面或 `PP-OCRv5 UnClipRatio` 检测框贴近上沿时渗入上一行亮格高光，漏过主仓库第 1 页 5 个压暗绑定「精密护甲」（`亮=98.9–107.1`）；
  2. 翻箱/滚页后光标停留在仓库网格中央，触发游戏悬停浮窗（如 `精密护甲维修包 / 228,636`）遮挡下方格子并制造假标题命中；
  3. 对同口径异弹种（如 `4.6x30 FMJ SX` vs 目标 `4.6x30mm AP SX`）仍按裸口径逐一点击错弹，且在无目标扩容箱上重复执行了冗余的亮字二值化与 Windows 英文 OCR。
- **深度修复**：
  - **同帧纯白基准伽马无关压暗检测**：`ItemBindingBadgeDetector` 新增 `MeasureReferenceWhiteLum` 与 `EvaluateTileDimmedRelative`（仅采样文字框内缩 15% 纵向 / 5% 横向的核心笔画 `p98` 与严格位于文字下方且远离滚动条的格体 `p95`，以 `relLabel < 0.61 && relBody < 0.90` 判定）；跨高低伽马、全 6 品质与 1×1~4×4 尺寸的 49 个真实格子实测 **49/49 零误判、零漏判**（暗格上限 `0.54` vs 亮格下限 `0.67`）；
  - **扫格前光标停泊中性空白区（零悬停浮窗）**：`ScreenProbe` 新增 `ParkCursorAtNormalizedPoint`（停放至网格外空白雾面背景 `(0.555, 0.880)` 不点击），在切换容器、主仓库归顶、每次下滚、点击无响应与上架后重扫前自动移开光标；
  - **错弹种网格阶段预拒点与扫描提速**：`ScoreMarketGridCandidate` 与 `MatchCandidatesFromClusters` 新增 `IsConflictingAmmoVariant`，明确冲突弹种（如 `4.6x30 FMJ SX` vs `AP SX`）直接屏蔽该格裸口径召回；PP-OCRv5 主引擎模式下跳过冗余 Windows `en-US` OCR 并仅在单页词簇 `< 8` 时触发二值化补扫，整轮 7 容器扫描提速约 2.5 倍。
- **验证**：Release x64 零警告零错误，单元测试 **953 通过、0 失败、0 跳过**（新增 10 项用例）；`Test-ReleasePrivacy.ps1` 通过。

### 2026-11-29 底层 OCR 架构全面升级：本地深度学习 PP-OCRv5 ONNX 双引擎 + 神经网络交易行整带与双行合成

- **根治系统性游戏 UI 识别痛点（PP-OCRv5 ONNX 主引擎 + Windows OCR 无缝兜底）**：
  - 引入 `RapidOcrNet 4.2.0` + `Microsoft.ML.OnnxRuntime 1.29.0` + `SkiaSharp 3.119.1`（`ExcludeAssets="build"` 屏蔽上游未使用的拉丁模型），内置经 SHA-256 校验的官方 `RapidAI/RapidOCR v3.10.0` PP-OCRv5 中文移动版 ONNX 模型（4 文件共 21.50 MB，Apache-2.0，100% 本地 CPU 推理、零 Python、零云端上传）；
  - 新增 `RapidOcrEngineBackend`：面向正置游戏 UI 标定 `DoAngle=false` 与 `Padding=48`（规避小按钮与窄 ROI 被 DBNet 感受野截断）、采用 `SkiaSharp` 线性重采样并显式将 GDI `BitBlt` 零 Alpha 通道归一化为 `255`、输出逐词物理像素边界框并全程加锁保证多线程安全；
  - 升级 `OcrBrick` 为双引擎且实现 `IDisposable`（由 `AppHost.Shutdown()` 释放）：主引擎就绪时即便精简版 Windows 未装系统简体中文 OCR 语言包也可正常运行，模型缺失或单帧异常时自动无缝回退至 Windows 内置 OCR；启动日志与设置页「关于」卡片同步展示当前生效的 OCR 引擎状态。
- **交易行神经网络 4 段重叠整带扫描、同格双行弹药标签合成与全链路提速**：
  - `ScreenProbe.Market.cs` 新增 `BuildMarketGridNeuralBands`（4 段重叠水平分带，单页仅 4 次 ONNX 推理覆盖全部 9×12 网格，同步升级按需亮字二值化补扫走 4 段整带）与 `MergeAdjacentTwoLineTileClusters`（仅合成同一格上半区上下紧邻的两行标签，如 `4.6x30` + `AP SX` → `4.6x30 AP SX`，严禁跨格与拼接堆叠数 `80`/`120`）；
  - `ScoreMarketGridCandidate` 针对同格双行弹药新增精确弹种后缀加权（同口径+同弹种打 **92 分**，同口径异弹种打 65 分），优先一次点中精确弹盒；
  - `TextMatch.MatchesRecipeName` 与 `ParseRecipeBatchQuantity` 兼容生产详情 `*150` 右侧列表图标 `[≡]` 偶发尾字符（`=`/`≡`/`三`/`|`），同时保持型号差异严格校验不变；
  - `ReadNetworkReconnectFromFrameAsync` 在神经网络主引擎下对大弹窗区（50%×30%）仅跑 `1.0x` 单遍，将全流程界面探测与挂机轮询延迟降低约 2.5–3 倍。
- **第三方许可与合规**：`licenses/` 完整收录 `RapidOcrNet`、`RapidOCR / PaddleOCR`、`Microsoft.ML.OnnxRuntime`、`SkiaSharp` 与 `Clipper2` 官方许可及第三方通知正文，并同步更新 `THIRD-PARTY-NOTICES.md`。
- **实机原图基准与回归验证**：
  - 同源 15 项真实游戏截图全场景基准（含 2560×1440 历史故障原图绿色「生产」按钮、`08:00:00` 计时、补齐弹窗、断线重连，以及交易行上架弹窗、栏位分数与仓库网格）：Windows OCR 基线 **7/15（46.7%）** → PP-OCRv5 ONNX 升级后 **15/15（100.0%）**；
  - Release x64（含 WinUI XAML）零警告零错误，单元测试 **943 通过、0 失败、0 跳过**（新增 16 项 PP-OCRv5 真实 ONNX 集成、零 Alpha GDI 帧、缺失模型无缝回退、并发与释放、神经网络分带与双行弹药合成回归用例）；`Test-ReleasePrivacy.ps1` `Source` 与 `Package` 双模式通过，自包含 `win-x64` 发布包 0 散落 `.xbf`、0 非 Windows 原生库、0 `.pdb`。

### 2026-11-29 自动上架按配方单次产量精准调节数量、金底弹窗二值化核验与主仓库归顶复位

- **按配方单次产出数量（`*150` / `*4` / `*1`）闭环调节上架数量**：
  - `ScreenProbe.ParseRecipeBatchQuantity` 在 `CraftStartFlow` 确认生产详情标题时自动解析单次产量（如 `4.6x30mm AP SX * 150 → 150`、`LA-3C绿色激光镭指 * 4 → 4`、无尾缀装备 → `1`，严格不与口径 `4.6x30mm` 混淆），并经 `ScheduleEngine` 随开工记录持久化至 `FacilityRuntime.LastAssistantCraftedQuantity`；
  - `anchors.json` 升至 `rev 13`，补齐「△ 上架物品」弹窗的数量减/加按钮（`qty-minus` / `qty-plus`）与数量滑条端点（`qty-slider-left` / `qty-slider-right`）归一化坐标；
  - `MarketSellFlow.AdjustListingQuantityAsync` 实现闭环数量调节：先探测步长，大跨度（如 `60 → 150`）单次点击滑条快速定位再逐次微调，小跨度（如 `1 → 4`）直接点 `+` 核对；触及游戏单笔上限或售位上限自动优雅停手，大步长越界立即回调且上架前二次校验硬拒绝 `SellQuantity > targetQty`，绝不超卖额外自用库存。
- **依据 `10:08` 实机日志补齐 3 项关键识别与滚动修复**：
  - **压暗不可售格硬跳过（只点击亮起可售格）**：新增 `ItemBindingBadgeDetector.IsTileDimmedUnsellable`（实测交易行压暗格最高亮度仅 `119–132`，可售亮格均 `>= 185`，以 `< 148` 硬过滤），在 `MarketSellFlow` 点击前直接跳过全部暗色绑定/磨损格，不再浪费点击在暗色格上；
  - **金底/红底上架弹窗标题白字二值化复核**：`10:08:22` 实机已成功命中并点开主仓库第 3 页「精密护甲维修包」弹窗，但原图 OCR 将亮金底标题误读为 `精栌甲维修包`；`IsListingTitleMatchAsync` 现按实测金/紫底亮度分布（底色 `62–105`、白字 `140–212`）新增白字二值化（`th=145/130/160/175`）复核（不放宽全名规则），`RoiListingIncome` 同步补齐亮度二值化复核（修复 `180,050 → 50`）；
  - **主仓库扫描前归顶复位与首页半重叠保底**：`10:08:15` 实机证实游戏会记住玩家上次在主仓库停留的滚动位置导致漏掉顶部弹药，`MarketSellFlow` 扫主仓库前新增 `ResetGridScrollToTopAsync` 向上滚回顶部，同时将首页条带回稳至 `0.027H` 并在首页词簇 `< 16` 时自动半重叠复扫同一帧；
  - **全口径截断弹药召回与可选英文（en-US）OCR 双引擎补扫**：`ScoreMarketGridCandidate` 新增 `MatchesAmmoCaliberPrefix` 兼容 `4.6x30`、`.300 Blac...`、`5.7x28`、`7.62x51` 等截断口径；`OcrBrick` 新增可选 `en-US` 英文 OCR 引擎（未安装时优雅退回中文引擎），并在 `MarketSellFlow` 仅对尚未命中的含英文/数字/口径目标及左上角 `上架数量 X/15` 兜底启用，彻底消除简体中文 OCR 将小号纯英文数字标签脑补成汉字（如 `LA-3C → -老lu灬`、`4.6x30 → 43/4彐`、`9/15 → 酊15`）的系统性缺陷；弹窗日志同步展示二值化复核后的干净标题。
- **验证**：Release x64 零警告零错误，单元测试 **927 通过、0 失败、0 跳过**（新增 29 项回归用例）；`10:26` 实机只读验收已确认压暗格 0 误点、主仓库第 3 页直接命中亮色「精密护甲维修包」并经 `th=145, 2.5x` 白字二值化复核精确读出全名与预期收入 `185,301`（`DryRunVerified`）。

### 2026-11-29 交易行全品质网格识别深度加固与「画面诊断」最小化自动还原

- **紧致去图标条带 + 按需亮字二值化分半补扫（系统性解决金色/亮底大件漏检）**：
  - 将交易行网格标签条带收紧至更贴合 0.013H 字高的 `0.022H`（首页）与 `0.024H` / 步距 `0.011H`（滚动后），彻底剔除下方 3D 物品图标（如大件维修包白色提手、装备/大金顶部高光）对中文小字 OCR 的干扰；
  - `MarketSellFlow` 在单页原图首遍对未命中待售目标按需复用同一截帧执行 `ExtractMarketGridEnhancedClustersFromFrameAsync`：仅筛选含高亮白字前景的条带（跳过空白与变暗绑定行），按左右两半（中线 6% 重叠）裁切并以阈值 `155` 二值化，将金色/红色/紫色等各品质浅底统一归黑、白字归纯白，同时避免一侧高密 ASCII 标签干扰另一侧中文字识别；首遍已命中时零额外开销。
- **阶段一候选通用容错召回（阶段二弹窗全名严格核验不变）**：
  - `ScreenProbe.ScoreMarketGridCandidate` 新增小字形近字规整（`护丰/护早/户甲 → 护甲`、`脎密/唁密 → 精密`、`强佬/强倦 → 强化`、`头盆/头盖 → 头盔`、`背必 → 背心`）与通用 4 字中文前缀「双半段（前 2 修饰字 ∩ 后 2 品类字）」保底召回，既可救回同时损毁 2 字的小字标签，又严格拒识同修饰异品类（`精密头盔`）与异修饰同品类（`标准护甲`/`高级护甲`/`自制护甲`）。
- **弹窗预期收入与售位读数补强 &「单步调试 → 截图并识别当前画面」最小化自动还原**：
  - `ReadListingModalFromFrameAsync` 在预期收入读数缺失或显著偏低（`< 售价 × 0.5`）时同帧追加 `3x / 1.5x` 复核（修复 `26,825` 偶发漏位为 `2,625` 的展示瑕疵）；`ReadMarketSlotUsageFromFrameAsync` 补充 `2.5x` 与 `th=170` 增强回退；
  - `AutomationCoordinator.DebugDumpAsync` 新增 `FindOrRestoreGameClientAsync`，当游戏处于「保持运行(最小化)」任务栏状态时自动还原并前台化再截帧，修复点击「截图并识别当前画面」直接报找不到 16:9 窗口的问题。
- **验证**：2026-11-28 23:21 至 2026-11-29 08:28 通宵无人值守实机完成 4 轮定时任务（0 报错、0 警告、含夜间断线 1 键自动重连），真实自动上架售出 4 次（3 次 `LA-3C绿色激光镭指` + 1 次 `精英防弹背心（全新）`，移出再悬停点击每次 `0.59–0.62s` 一次成功）；本次深度加固 Release x64 零警告零错误，单元测试 **898 通过、0 失败、0 跳过**（新增 13 项回归用例）。

### 2026-11-28 自动上架近 5 轮利润推荐白名单与护甲「全新」后缀适配

- **利润榜轮换容错（近 5 轮推荐历史 + 助手开工记录）**：
  - `FacilityPlan` 新增向后兼容持久化列表 `RecentRecommendedItems`（最多保留最近 5 轮推荐物品，`CreateExecutionSnapshot` 同步深拷贝），`ProfitPlanApplier` 在行情切换 `A → B` 时自动将切出旧推荐与切入新推荐压入白名单；
  - `FacilityRuntime` 新增向后兼容字段 `LastAssistantCraftedItem`，由 `AutomationCoordinator.CreateCraftStartedCheckpoint` 在助手亲手开工时落盘并在领取后清理；
  - `AutomationCoordinator.TryCreateAutoSellRequest` 规则升级：**自定义模式**继续严格锁定当前手选预设；**利润推荐模式**允许上架「当前推荐 ∪ 最近 5 轮推荐历史 ∪ 本轮助手亲手开工物品」中的产物（解决「开工时推荐 A，造完时推荐已切为 B」导致 A 被误拦的问题），凡与上述白名单均不符的产物（如玩家手动制造的贵重物品）继续严格保护留仓拒卖。
- **护甲/头盔「△ 上架物品」弹窗 `（全新）` 后缀适配**：2026-11-28 10:03 实机单遍扫描 3 秒内即命中主仓库「重型突击背心」并完整读出报价与售位，仅因弹窗标题附带耐久状态后缀 `重型突击背心（全新）`（OCR 偶发 `（全新的`）导致精确标题比对判不匹配。新增 `ScreenProbe.MatchesListingModalItemName` 仅剥离尾部 `（全新）`/`(全新)`/`（全新的` 后再做严格 `MatchesRecipeName` 比对，**完整保留并拒识 `（轻微磨损）`/`（破损）`**，确保仅匹配刚造出的全新满耐久护甲/头盔。
- **扩容箱高重叠早停优化**：在 `MarketSellFlow` 扩容箱（容器 #1+）翻页判定中补充 `page >= 2 && sigOverlap >= 0.92` 早停条件，消除触及右侧边缘压暗格后因滚动条像素微扰导致的末尾冗余空翻。
- **上架按钮打开稳定等待、移出再悬停点击与超时现场留证**：2026-11-28 18:47 实机自动上架「LA-3C绿色激光镭指」时，点击主仓库第 8 行目标格后弹窗在原光标正下方弹出且 <1 秒内直接点击绿色「上架」被游戏 UI 忽略。现新增弹窗打开后 `850ms` 稳定等待并重截帧复核、先移至弹窗下方空白安全点 `(0.684, 0.785)` 再移入「上架」按钮 `150ms` 悬停点击（`InputBrick.ClickAtWithHover` / `ScreenProbe.ClickPointWithFreshHover`）、单帧原子化的关闭等待，以及 `ExecuteSingleListAttemptAsync` 显式区分「点击前复核未通过」与「已点击但 6s 未关闭」，后一种情况在按 ESC 前自动落盘现场截图与弹窗快照日志（仍严守单次不可重复点击，绝不双卖）。
- **验证**：Release x64 零警告零错误，单元测试 **885 通过、0 失败、0 跳过**（新增 11 项回归用例覆盖 5 轮滚动白名单、`A → B` 利润轮换放行与贵重品拦截、助手开工记录跨 6 轮保底、自定义模式严锁、护甲 `（全新）`/`（全新的` 放行与 `轻微磨损`/`破损` 拒识，以及单次上架事务状态区分与移出中转点安全几何约束）。

### 2026-11-28 修复生产页绿色「生产」按钮因外框干扰导致 OCR 读空超时

- **根因**：2026-11-28 09:24 实机购买补齐材料成功后，右下角按钮变为暗绿底亮绿框「生产」；既有 `action-button` ROI（`y=0.85..0.912`）包含了上下亮绿外框（`y=0.854` / `0.907`），导致 Windows OCR 在 `2x / 1x / 1.5x` 全部读空，触发 `确认购买缺料` 15 秒超时。
- **修复**：`ScreenProbe` 新增纯几何去边框内部区域 `InnerActionButtonRoi` 与单帧多区域多倍率读取器 `ReadActionButtonLabelFromFrameAsync`（`原区域 2x → 去边框 2x → 原区域 1x/1.5x → 去边框 1.5x/3x → 原区域 3x`），并统一接入 `CraftStartFlow`、`AbortFlow` 与 `CollectFlow`，同时省去每次轮询 3 次重复截帧。
- **主仓库深滚扫全与滚动条触底判定加固**：将主仓库（容器#0）最大下翻上限由 3 页提升至 **25 页**（扩容箱 12 页）、单页步进由 `-6` 提至 `-10` 档；`IsGridRegionUnchanged` 扩展覆盖右侧滚动条区域并将噪点容限调至 5%（吸收单格悬停高亮与大红收藏品闪光），且主仓库要求连续 2 次下滚画面与滚动条均无变化（第 1 次无变化后补拉 `-12` 档复核）才判见底，彻底解决大仓库只拉 3 页未滑到底的问题。
- **单遍多目标跨箱扫描与闪光箱触底优化**：将 `MarketSellFlow` 升级为容器优先的单遍多目标匹配（每页窄行 OCR 仅执行 1 次即可同时匹配本轮全部待上架物品，多件批量上架提速 3–4 倍，同页命中即核验并自动刷新残余网格）；新增独立滚动条轨道帧差 `IsGridScrollbarUnchanged` 与 `ComputePageSignatureOverlap`，防止大红/纯金收藏品闪光动画导致扩容箱重复空翻。
- **验证**：Release x64 零警告零错误，单元测试 **874 通过、0 失败、0 跳过**；离线回放 2026-11-28 09:24 真实失败原图成功在去边框内部区稳定读出「生产」；2026-11-28 09:37 实机「开始制造」四个空闲工位全部顺利补料开工，09:54 实机验证主仓库深滚 7 页完全触底并清晰读出「重型突击背心」。

### 2026-11-27 新增「领取后自动上架交易行」功能（非绑定双保险 + 零军需处误卖）

- **配置与开关体系**：
  - `AppSettings` 新增 `AutoSellCraftedItems`（默认 `false`，升级后绝不擅自上架）与 `AutoSellPriceAdjustSteps`（`0..3`，默认 `0`）；
  - `FacilityPlan` 新增向后兼容字段 `AutoSell`（默认 `true`，缺失旧 JSON 自动按 `true` 反序列化，`CreateExecutionSnapshot` 同步隔离）；
  - `PlanPage` 新增全局总开关「领取后自动上架交易行」、降价档位 `NumberBox(0–3)` 与四张设施卡各自的「领取后自动上架此设施产物」勾选框。
- **锚点表升级与像素级非绑定校验**：
  - `AnchorTable` 与 `Data/anchors.json` 升至 `rev 11`（启动自动备份旧表并升级），新增 `market-sell`（交易行「出售/请选择要上架的道具」）与 `market-listing`（「△ 上架物品」弹窗）全量 16:9 归一化锚点；
  - 新增纯像素模块 `ItemBindingBadgeDetector`，支持左下角白色斜线绑定角标检测、交易行亮/暗可售格高亮评分与左侧容器栏（主仓库 + 玩家实际装备的 0–9 个扩容箱）动态探测。
- **交易行安全上架流程与总编排集成**：
  - 新增 `ScreenProbe.Market.cs` 与 `MarketSellFlow`：顶栏词级定位「交易行」→ 二级栏定位「出售」，彻底绕开仓库「军需处回收」弹窗；先核对 `上架数量 X/Y` 售位余量，再通过 3 带高分辨率逐词簇 OCR 跨箱定位候选格（兼容截断标签如 `精密护甲` / `视点3倍`），于「△ 上架物品」严格用 `TextMatch.MatchesRecipeName` 复核完整名称、可用售位与预期收入，按配置点击价格 `-` 按钮 `0..3` 次后执行**单次不可重复**「上架」点击（每件刚领取物品仅挂 1 份 / 1 组子弹，不触碰自用库存）。
  - `AutomationCoordinator` 在全部工位领取、续造并落盘倒计时后再统一执行上架，非取消异常与栏位已满均优雅记录并隔离，绝不影响已保存的制造调度；`AutomationCoordinatorDebug` 与总览页「单步调试」新增只读验收项「检查交易行可上架物品（只看不卖）」。
  - **手动制造贵重物品防误卖双层保护**：在 L3（`AutomationCoordinator.TryCreateAutoSellRequest`）与 L2（`MarketSellFlow.IsRequestAllowedByPreset` 及弹窗上架前二次核验）强制校验刚领取物品与当前制造计划预设严格全名一致（`TextMatch.MatchesRecipeName`，保留全部型号与等级后缀差异）；凡用户手动制造的非预设物品、未配置预设或名称未识别清楚的产物，一律保护留仓拒卖并显式记入日志与执行摘要。
  - **窄行标签条 OCR 与性能加固**：实机 1440p 原图基准测试证实下方 3D 物品图标会干扰宽区域 OCR；网格扫描升级为按实机格距 `0.0595H` 裁切顶部无图标窄行标签条（`0.028H` @ `2.5x`，滚动后 `0.032H` / 步距 `0.019H` 全覆盖重叠扫描）并自动跳过空白行与无变化滚动帧；`上架数量 X/15` 改为 `1.0x` 原图优先 + 对比度回退 + 首帧 500ms 复读；`anchors.json` 升至 `rev 12`。
- **验证**：Release x64（含 WinUI XAML 与 `resources.pri`）零警告零错误；单元测试 **870 通过、0 失败、0 跳过**（新增 58 项用例）；离线回放实机样本验证绑定角标 7/7、出售页与 7 容器探测 2/2、上架弹窗安全核验 3/3、军需处出售弹窗硬拒绝 2/2；2560×1440 实机只读联调已验证顶栏词级进交易行 `(950,74)`、子栏切出售 `(445,147)`、7 容器动态识别切换与跨箱 0 误点。

### 2026-11-26 第二批深度优化：紧凑倒计时救回、业务异常细分、WeGame 托盘唤醒与界面可观测性

- **总览倒计时六位紧凑救回与品质图标前缀清洗**：`ScreenProbe.ReadCountdownCandidatesAsync` 在常规严格 `HH:MM:SS` 与主候选归一化均失败后，复用已采集的原图 2x 与备用二值化读数（零额外 OCR 调用），优先以原图 2x 接受严格六位纯 ASCII 数字单分隔紧凑形（`HHMM:SS` / `HH:MMSS`，零字母折叠、拒纯六位无分隔），44 张历史槽位失败原图回放由 119/124 提升至 **123/124**（仅余 1 张真实空白槽位）；`TextMatch` 与 `CleanSlotName` 同步剥离绝不会出现在物品名首位的 `僉` / `※` 品质图标误读前缀。
- **业务流程与场景识别补强**：
  - 仓库空间不足顶部 Toast 容忍单字漏读（`仓空间不足` / `库空间不足`）；新增交易行 `商品已售罄，购买失败` 显式检测与安全退出，一键补齐弹窗开启后增加 450ms 稳定等待避免报价未就绪前误点。
  - 新增 `CraftStartFlow.IsLockedRecipeLabel`（识别 `等级3解锁` / `立等级彐解锁` / `Lv.3解锁`），未解锁配方优雅退出并仅标记该工位「需人工」，不再中止整轮影响其余三个工位。
  - `ScreenProbe.ReadStartupPromoFromFrameAsync` 补充识别「赛季通行证进度」+ 底部「继续」弹窗，改为空格跳过（解决原 ESC 8 次超限失败）；`IsLobbyMenuHeader` 兼容实测顶栏「开始游戏」尾字误读（`开始游观` / `开始游难`），仍强制同框命中「仓库」与「特勤处」。
  - `CraftStartFlow.FindAndSelectItemAsync` 增加首页未命中 350ms 复读保护及触底后有界向上回扫，防止切页渐入或列表残留滚动位置导致漏过顶部配方。
- **WeGame 后台托盘唤醒与前台化加固**：`GameWindowBrick` 还原隐藏态 WeGame 窗口时先发 `SW_SHOW` 再 `SW_RESTORE`；`LaunchFlow.EnsureWeGameFocusOrWakeFromTrayAsync` 在 WeGame 窗口仍处不可见托盘态且首次前台化失败时触发一次单实例唤起重新定位，仅针对隐藏窗、不掩盖真实前台化阻塞。
- **界面可观测性增强**：`ShotRetention` 新增只读目录占用统计 `Inspect` 与计数清理 `TryPruneCount`；设置页新增「诊断截图留存」卡片（后台异步统计当前文件数/组数/占用体积，支持一键清理过期截图与打开目录）；总览页状态卡在上一轮成功时同步展示「上次执行」摘要与悬停全文提示。
- **验证**：Release x64（含 WinUI XAML 与 `resources.pri`）零警告零错误，单元测试 **812 通过、0 失败、0 跳过**，52 张历史故障原图离线回放全部按预期通过。

### 2026-11-26 持久化并发安全、历史显示清洗与目录合并升级

- **JSON 存储并发与临时文件防护**：`JsonStoreBrick` 引入固定 16 槽路径哈希分桶锁串行化同文件读写，写入改用唯一随机临时文件名（`*.<guid>.tmp`），失败时自动清理临时文件并防空目录路径异常，避免 UI 与后台调度/行情并发保存时出现 `.tmp` 冲突或残留。
- **调度引擎线程安全与历史脏名展示清洗**：`ScheduleEngine` 对 `State` 读写、快照复制与落盘全路径加锁，消除 UI 刷新、10 秒调度轮询与自动化线程之间的并发竞争；`AutomationCoordinator.FacilitySnapshot()` 对历史已落盘的 OCR 噪声名称（如 `4 ． 6 × 3 囗 mm A P SX`、`× COG 突 击 3 ． 5 倍 喵 准 镜`）实时走目录解析/清洗，升级重启后无需等待下次上号即可规范显示。
- **物品目录升级保留自定义条目与退出信号补全**：新增 `ItemCatalog.MergeWithNewerDefault`，`AppHost` 在 `items.json` 默认表修订号升级时先备份 `.bak` 再以新版默认表为基准合并保留本机自定义/扫描配方；应用退出时同步触发 `Coordinator.RequestStop()` 通知在途任务及时中止。
- **验证**：Release x64 零警告零错误，753 项单元测试全部通过（0 失败、0 跳过）。

### 2026-11-26 内存、空闲轮询性能与诊断截图自动留存优化

- **消除槽位二值化整帧 LOH 克隆**：新增 `ScreenProbe.CropAndEnhanceContrast`，仅裁剪并二值化目标小 ROI（约数十 KB），替代原先每遍 5–6 次整帧克隆 1440p 图像（每次约 14.75MB）的大对象堆分配；测试验证与原整帧增强逐像素一致。
- **原始三倍率全票一致短路与重采样加速**：`ReadSlotNamesFromFrameAsync` 在原始画面 2x/1x/1.5x 全部一致时直接定案，省去后续二值化增强与 3 次 OCR 并减少阈值抹掉小数点的风险；`OcrBrick.NearestResample` 改用 X 索引预计算与 32 位像素整块拷贝。
- **空闲断线监测减负**：`ScreenProbe.PollIdleNetworkReconnectAsync` 改为单帧复用（原每 10 秒截两帧），且仅刷新可安全重启的场景证据（大厅/特勤处/模式选择/特勤基地），跳过高开销的收藏室多区域 OCR，大幅降低挂机 CPU 与调试日志刷屏。
- **诊断截图自动留存清理**：新增 `ShotRetention`，启动与诊断转储后自动按组（`.png`/`.txt`/`.crop.png`/`.json`）清理 `shots/` 目录内超过 14 天或超过 80 组的旧诊断文件，防止长期运行导致磁盘持续膨胀。

### 2026-11-26 导航词级定位、操作按钮/详情计时 OCR 与列表双倍率补强

- **大厅顶栏「特勤处」词级定位与过渡重试**：`OcrBrick` 新增内部逐词边界框读取（不改变公开接口），当 Windows OCR 把顶栏相邻标签合并为同一行（如「交易行 特勤处 改枪台」）时，`ScreenProbe.SelectSpecOpsEntryFromWords` 仍可精确提取唯一「特勤处」标签中心（排除「进入特勤处」与歧义重名）；`SpecOpsNavFlow` 在过渡渐入期最多重试 3 帧（不回退固定坐标）。
- **操作按钮与补齐结果识别加固**：`CraftStartFlow` 与 `AbortFlow` 统一识别 2x 高频误读「一卜齐」「一补齐」「一健补齐」，并为 `AbortFlow` 补齐多倍率读取；`WaitForReplenishOutcomeAsync` 检测到按钮已处于「中止」态时快速失败，检测到补齐清单含「前去兑换」材料且弹窗停留时安全退出并标记单设施「需人工」，不再空等 15 秒拖垮整轮。
- **配方列表同帧双倍率回退**：`CraftStartFlow` 翻页查找物品时，2x 未命中当前页则复用**同一截帧**追加 1.5x OCR，避免单倍率瞬时误读导致滚过目标配方。
- **详情计时标签容错**：`CountdownParser` 与 `ScreenProbe.TryParseCountdownReadout` 兼容实测标签误读「剩余时尚」（间→尚），仍严格校验完整合法时分秒。

### 2026-11-26 槽位同帧界面护栏与仓库空间不足识别补强

- **观察期同帧特勤处护栏**：`ScreenProbe.IsSpecOpsHomeFrameAsync` 与 `ReadSlotRoisGuardedAsync` 在每遍槽位观察前于**同一原始帧**复核「升级制造」探针且无断线弹窗；若画面已切往仓库/邮件/对局，立即丢弃脏帧且累计 2 遍即中止本轮，并在领取/开工点击槽位前二次确认仍在特勤处总览页，彻底消除画面切换后误判 `ReadyToCollect` 并盲点仓库的风险。
- **碎片化仓库空间不足提示识别**：`ScreenProbe.IsWarehouseFullText` 除「仓库空间不足」外，补充识别游戏实机顶部提示「仓库找不到可以容纳…的位置」与「仓库已满」，避免因大件材料塞不进仓库而被误报为普通缺料或兑换受阻。

### 2026-11-26 修复槽位字符识别、双票合并与常见 OCR 误读

- **去空白后替换中文同形误读**：`TextMatch.RecipeCanonical` 改为在 `Canonical` 去除中文空格后再替换实测误读（`喵准镜` / `描准镜` / `瞄准锯` → `瞄准镜`、`氵敫` → `激`），并新增字母/数字间连字符误读（`PEQ一2` → `PEQ-2`）与前导品质符号 `※` 剥离。
- **框形零与顿号小数点折叠**：`TextMatch.Canonical` 折叠中文 OCR 对 `0` 的框形/圈形误读（`囗`/`〇`/`○` → `0`，保留汉字 `口` 不折叠）与顿号小数点（`、` → `.`），修复 `4．6×3囗mm A P SX`、`× COG 突 击 3．5 倍 喵 准 镜`、`、 300 BLK TAC-TX` 等匹配失败。
- **双票合并保留高置信名称**：`CollectFlow.Merge` 合并两票一致读数时，倒计时取最新一票，物品名优先保留独立标题多候选共识、无已知 OCR 乱码痕迹及更高倍率（2x 优于 1x）的一票，避免第 2 遍 1x 降采样乱码覆盖第 1 遍 2x 清晰读数。
- **空格拆数字不误判为损坏倒计时**：收紧 `CollectFlow.IsTimeLike`，避免 `． 3 0 0 BLK TAC-TX` 等物品编号被误判为损坏倒计时；纯空白分隔的独立计时残片（如 `03 5 34`）仍保持拒识。
- **槽位显示名清洗与默认目录补全**：`ScreenProbe.CleanSlotName` 清理小数点前后多余空格、被拆开的连续数字及已验证符号误读，并作为目录外物品的显示回退；`Data/items.json`（rev 4）补充 `.300 BLK TAC-TX`、`轻语战术消音器`、`PEQ-2红色激光镭指`。
- **验证**：Release x64 零警告零错误，697 项单元测试全部通过（新增 30 项回归用例），8 组历史特勤处原图回放均改善且无回退。

### 2026-11-20 恢复制造利润榜并每 3 小时读取

- 接入 [DFMInfo 公共制造行情](https://github.com/ThelevenFD/zhenxun_plugin_DFMInfo/blob/main/data_source.py)，无需 API Key，分别读取国服四个三级工位的每小时利润榜和单次总利润榜。
- 无读取记录时立即取数，此后每 3 小时一轮。行情和最近取数时间跨重启保留；接口不可用、返回过期行情或工位不齐时沿用最后一份有效行情。
- 仅在两轮制造之间给利润模式工位应用榜单；自定义计划继续使用用户选定的配方。

### 2026-11-16 补强防具台总览倒计时识别

- 常规 OCR 候选均无法还原总览倒计时时，用未二值化的放大画面再识别一次，只接受完整的时、分、秒。

### 2026-11-11 预启动不再还原正在运行的游戏

用户反馈：建造还没完成时，助手还是会提前把游戏窗口拉起来。

#### 根因

调度器的预启动条件用 `FindGameClient(...) is null` 判断“游戏没开”，但最小化到任务栏的窗口
取不到 16:9 客户区几何，同样返回 null——于是助手把“正在运行但已最小化”的游戏当成“已关闭”，
在目标时刻前 120 秒去预启动，实际效果是把用户正在运行的游戏窗口提前还原并抢到前台。

#### 变更

- 新增 `AutomationCoordinator.ShouldPrewarm`：只有**游戏确实已退出**（既没有正常窗口、也没有最小化窗口）
  才预启动；游戏还在运行（含最小化到任务栏）时不再碰窗口，到点后由正式轮自己还原并进入特勤处。
- 预启动时刻仍不早于最早一件制造的完成时刻。

#### 验证

- 单元测试 650 通过、0 失败、0 跳过；公开接口 682 项保持不变。
- 实机：2026-11-11 20:48:43 的预启动还原了最小化窗口（用户看到的那次）；修复部署后 20:52:57
  同步通过，四工位正常，下次执行 01:47。

### 2026-11-11 未知界面 ESC 恢复与计时读数补强

用户要求：遇到没记录的界面（邮件、交易行通知等）先按几次 ESC 回到初始界面，再去特勤处领取；
同时补掉本轮暴露的两类计时读数缺口。

#### 变更

- **未知画面 ESC 恢复**：`LaunchFlow` 对无法分类的画面**最多发送 1 次 ESC**；回到已知页面立即继续。
  对局里 ESC 只会打开暂停菜单，所以按过一次仍认不出时不再重复按键：本轮失败后
  **自动执行暂停 2 小时**（新增 `UnknownScreenStuckException`，这类退避从默认 30 分钟改为 120 分钟），
  期间手动“立即执行/识别当前任务”仍然可用。
- **计时读数**：独立计时 ROI 的六位纯数字按 `HHMMSS` 接受（实测「00:22:57」被读成「002257」）；
  `a/A` 折成 `0`（实测「00:21:18」被读成「0a21：18」）；ASCII 逗号也作为分隔符。
  物品名、价格与清单行仍不会经过该归一化。
- 测试更新：未知画面从“只等待”改为“有限次 ESC，用尽后等待”。

#### 验证

- 单元测试 647 通过、0 失败、0 跳过；公开接口 682 项保持不变。
- 实机：18:29 游戏停在“邮件 → 交易行出售成功”页面，同步第 1 次 ESC 后 2.7 秒到达大厅
  （日志 `未知画面，按 ESC 尝试返回大厅(1/6)` → `已到达大厅`）。
- 实机归一化：`计时区3归一化:021438→2:14:38`、`计时区2归一化:0a2a35→0:20:35`，四工位全部判定；
  工作台随后被领取并重新开工。

### 2026-11-11 收取时间改为倒计时结束后 1–5 分钟随机

用户反馈：旧逻辑会在倒计时结束前后就做准备、按“完成时刻 + 60 秒”去领取。现改为在完成后
1–5 分钟之间的随机时刻再去特勤处领取。

#### 变更

- `ScheduleEngine.ComputeNextRunAt`：制造中的下次执行时刻改为“完成时刻 + 随机收取延迟”，
  延迟区间为 `[执行缓冲, 执行缓冲 + 240 秒]`，默认 60 秒即 1–5 分钟。
  随机值由“设施 + 完成时刻所在分钟”经 FNV-1a 稳定推导：同一单制造在每 10 秒一次的调度轮询中
  得到同一结果，不会来回抖动，也不需要把随机数写进配置文件。
- 预启动游戏不再早于最早一件制造的完成时刻。此前是“目标前 120 秒”，可能早于倒计时结束
  就把游戏窗口拉起来；现在只会在完成后才准备大厅。
- `AppSettings.RunBufferSeconds` 语义由“固定缓冲”改为“随机窗口下限”，设置页“执行缓冲(秒)”不变。

#### 验证

- 单元测试 641 通过、0 失败、0 跳过；公开接口 682 项保持不变。
- 调度轮询稳定性：同一完成时刻连续查询 10 次得到同一结果；24 个不同完成时刻覆盖 60–300 秒区间。
- 实机：部署后“识别当前任务”完成，工作台完成时刻 18:11:32，日志显示“下次执行 18:14”；
  用部署的核心程序集反算随机延迟为 155 秒（18:14:07），与日志一致；旧逻辑会是 18:12:32。

### 2026-11-10 观察读数、部分观察与购买确认修复

源码已同步到本仓库，**尚未重新生成发布 ZIP / Release**；下载区仍是 2026-10-24 的 `v0.4.0-fix.1` 构建。

#### 修复

- **计时区读数归一化**：新增 `SlotTimerCanonicalizer`，只在独立的槽位计时 ROI 上、且原读数解析失败时，
  把实机出现过的形近字折回数字（`J→0`、`&→7`、`O/口/〇→0`、`彐→3` 等），并把各种分隔符折成冒号；
  要求还原成合法 `时:分:秒`（分秒 0–59、小时 0–99），纯六位、丢位和三位小时仍拒绝。
  `Classify`、`TryParseCountdownReadout` 等严格消费者未放宽。
- **单槽位失败不再作废整轮**：`CollectFlow` 增加 `ObserveAllDetailedAsync` 与纯函数 `ResolveSlot`，
  返回“已判定 + 未判定（原因/末次读数）”；协调器先对已确认工位领取/开工，未判定工位保留上次运行态，
  整轮仍按失败上报。一个工位读不出不再让已就绪的其它工位一起被放弃。
- **失败信息分类**：区分“连续读空 / 读到时间形文本但无法解析 / 读到文本但相位不明 / 仅一票 / 多票冲突”，
  不再一律写成“始终读空”。
- **购买“价格变动提醒”金额按钮**：按钮 ROI 由 `0.49/0.68/0.06/0.04` 扩大到 `0.42/0.65/0.16/0.07`；
  金额标签允许已实测形近字折叠（`，/．/》→,`、`彐→3`、`ø→0` 等），仍要求整段为金额且点击点落在 ROI 内；
  读取倍率顺序改为 1.5x → 1.0x → 2.0x，避免 2x 把千分位金额粘成一串数字。

#### 自 v0.4.0-fix.1 以来同分支合入的其他修复

- 确认框统一模型：网络重连、购买、中止三类弹窗共用同一帧证据与点击保护；特勤处入口改为读取当前帧
  “特勤处”标签后点击，不再使用固定坐标。
- 配方详情标题只剥离已验证的前导图标噪声（`0/》/卜` 紧接数字与小数分隔符），保持完整配方匹配。
- 完成态槽位低对比度读空时，复用同帧、已达成多候选共识的独立标题补位；原始计时文本与非空读数仍走原分类器。

#### 验证

- 完整单元测试 636 通过、0 失败、0 跳过；Release/x64 构建 0 警告、0 错误。
- 公开接口 682 项保持不变（新增 0、删除 0），可直接替换核心 DLL。
- 2026-11-10 16:40 真实失败帧新旧核心对照：旧核心制药台/防具台 `Unknown 5/5`，新核心四工位全部有效判定。
- 购买失败帧回放：2026-10-27 与 2026-11-09 两张通过；其余三张经日志确认是售罄、清单未勾选或非购买页，
  不属于金额按钮识别问题。
- 实机：部署后“识别当前任务”与两次定时轮均在两遍内取得四工位一致判定，日志可见
  `计时区1归一化:0J16：26→0:16:26`、`计时区0归一化:07·30：41→7:30:41`。

#### 尚未完成

- 未重新打包 Release，版本号仍为 `0.4.0-fix.1`。
- `商品已售罄，购买失败` 仍按 15 秒超时处理，尚未识别为明确的业务结论。
- 仓库满提示被读成 `仓空间不足`（丢一个“库”字）时未命中关键字，会被误归为“一键补齐后材料仍不足”。
- 部分观察降级路径目前只有单元测试覆盖，实机尚未自然触发。

## [0.4.0-fix.1] - 2026-10-24

### 修复分支发布说明

- 增加 WARRIOR 3S 的稳定 OCR 匹配键，保留显示名、型号约束与匹配阈值。
- 扩大详情标题识别区域，防止长标题截断。
- 带“剩余时间”标签的倒计时支持全角点分隔，非法分秒仍拒绝。
- 隔离应用名、数据目录、单实例与自启任务，停用上游覆盖更新。
- 提供本地测试、锁定依赖、自包含 ZIP、SHA-256 与隐私检查脚本；不启用远端 CI/CD。
- 本版为预发布，尚未完成完整到期领取、续造的无人值守实机验收。

---

以下为上游历史记录，仅保留来源信息，其中旧的安装器、更新和工作流说明不适用于本修复分支。

## [Upstream Unreleased（基于 0.4.0 之后）]

### Release notes

#### 修复与优化

- 更新公告只显示新增功能和修复优化，完整的文档、验证结果与已知问题仍保留在
  `CHANGELOG.md`，不再挤占用户的更新窗口。

### 变更

- 发布工作流改为只导出同版本的「发布说明」小节；缺少摘要时明确失败，避免再次把
  面向维护者的完整版本记录直接发布给用户。

## [0.4.0] - 2026-07-30

### Release notes

#### 新增功能

- 四个制造设施现在可以分别选择「自定义物品」「每小时利润最高」或「总利润最高」。
- 检测到新版本时，更新窗口会直接列出新版本的更新内容。

#### 修复与优化

- 行情会在启动时预先获取并于每个整点更新；缓存为空时切换利润模式会立即获取，
  不再因临时联网而长时间没有变化。
- 从利润模式切回自定义模式时，会恢复该设施上一次手动选择的物品。
- 旧版本的全局制造模式会自动迁移到四个设施，原有物品和启用状态不会丢失。

### 新增

- 应用检测到新版本时，更新窗口直接显示 GitHub Release 中的该版本更新日志。
- 制造中心的四个设施可分别选择「自定义物品」「每小时利润最高」或「总利润最高」；
  利润推荐只接管选择了相应模式的设施，允许四张设施卡使用不同策略。

### 变更

- GitHub Release 正文改为由发布工作流从 `CHANGELOG.md` 的对应版本章节提取，
  不再只生成「Full Changelog」比较链接；缺少对应章节或内容为空时发布失败。
- 主窗口系统标题和自定义标题栏统一显示当前版本号，例如「三角洲特勤助手v0.4.0」。
- 制造模式从设置页移到每张设施卡，并放在「启用」开关左侧；删除设施备注字段。
- 首次升级到 v0.4.0 时，旧版全局制造模式会一次性迁移到四个设施，现有制造物品与
  启用状态保持不变，迁移完成后不再保留全局模式配置。
- kkrb.net 行情改为应用启动后立即预热、随后每个本地整点后台刷新，与设施是否启用
  利润模式无关；切换制造模式优先读取最近成功缓存，不再重复联网等待。刷新失败保留
  旧缓存，并在 10 分钟后或更早到来的下一整点明确重试。
- 若切换到利润模式时行情缓存仍为空，会立即唤醒一次单通道获取；启动预热正在进行时
  复用同一次请求，避免重复并发抓取，成功后自动应用当前所有利润模式设施。
- 每个设施独立保存最后一次自定义物品及其 OCR 匹配名；利润推荐只改当前制造物品，
  从利润模式切回自定义时恢复原选择，利润模式之间切换不会覆盖自定义记忆。
- 制造计划 schema 升至 3；旧计划首次升级时以当下物品初始化自定义记忆。旧版本已经
  覆盖且从未保存的更早自定义选择无法可靠反推，需要用户重新选择一次。

### 文档

- README 按标准开源项目结构重组，补充项目图标、状态徽章、快速入口、目录、制造模式
  对照表、项目结构及更清晰的安装、使用、安全与贡献说明。
- 免责声明只保留非法用途警示，不再限制商业用途，与 MIT 许可证授予的权利保持一致。

### 验证

- Release/x64 构建通过，0 警告、0 错误；核心单元测试 95 项通过，覆盖旧版全局模式
  迁移、混合设施模式保留、新版本配置拒绝降级、执行计划快照隔离，以及成功/失败时
  的整点刷新调度和自定义物品在模式往返后的恢复。
- Inno Setup 6.7.3 成功生成 v0.4.0 Setup、免安装 ZIP 与两份 SHA-256 校验文件；
  payload 和安装程序产品版本均为 0.4.0，两份校验值复算一致。
- 本地 v0.4.0 构建界面检查通过：设置页已移除全局模式；设施卡在普通窗口下单列、
  最大化后 2×2 排列正常；三项模式位于「启用」左侧且文字完整，备注栏已移除。

### 已知问题

- 四个设施混合制造模式已通过模型、迁移、编译与单元测试，尚未使用实时行情完成
  混合组合的整轮制造实机验证；125%/150% 缩放仍需在 v0.4.0 安装包验收时复查。

## [0.3.1] - 2026-07-30

### 变更

- 项目许可证由“保留全部权利”切换为 MIT，README 许可证说明同步更新。

### 新增

- 补齐下级材料或领取制造完成物品时，若游戏提示「仓库空间不足」，立即中止本轮并
  弹出系统通知，提醒用户及时清理仓库；不再重复点击购买或领取。

### 修复

- 1920×1080 模式选择页改用两种卡片样式都稳定存在的「战役模式」判定；大厅
  「行前备战」探针使用实测稳定的 1.5 倍 OCR，修复默认 2 倍下「战」误读为「找」。
- Setup 完成页的「立即运行」显式使用安装程序当前的管理员令牌，修复应用要求提权时
  Windows 返回错误 740。

### 验证

- 14 张 1920×1080 关键页面/状态截图（含一张实际客户区 1919×1080）全部通过生产
  OCR 引擎回放；两张 2560×1440 仓库已满截图均准确识别「仓库空间不足」。
- Release/x64 构建通过，0 警告、0 错误；核心单元测试 81 项通过。
- Inno Setup 6.7.3 成功生成 v0.3.1 Setup、免安装 ZIP 与两份 SHA-256 校验文件。
- v0.3.1 Setup 静默覆盖安装成功，安装日志确认以安装程序当前管理员令牌启动；
  `C:\Program Files\DeltaCrafter\DeltaCrafter.exe` 自动启动成功，未出现错误 740。

### 已知问题

- 1920×1080 当前完成的是关键页面/状态回放，尚未完成该分辨率下的整轮自动制造实机验证；
  其他 16:9 分辨率也仍需扩大样本。

## [0.3.0] - 2026-07-28

### 新增

- 设置「游戏」栏新增「制造模式」:自定义(默认,保持手选物品)/每小时利润优先/
  总利润优先。利润优先模式按 kkrb.net「特勤处制作产物推荐」自动填充四个设施的
  制造物品,每 2 小时刷新一次;此模式下计划页物品锁定为只读,启用开关与备注仍可
  修改,切回自定义即恢复手选。推荐获取失败在计划页横幅亮明原因并自动重试,
  不清空、不回退现有计划;每个设施分别读取总利润最高与每小时利润最高物品,
  两种口径允许给出不同推荐。
- 左侧导航的「Settings」改为中文「设置」(禁用系统内置项,改用自定义底部项,
  文案不再跟随系统语言)。

### 修复

- 托盘菜单退出时先同步隐藏通知区图标、释放应用资源，再显式终止 WinUI
  应用，避免右键退出后图标和进程继续残留数秒。
- 每小时利润模式改为读取 `sphData`,总利润模式读取 `spData`;不再从总利润推荐物品的
  制造档位反推每小时推荐,技术中心等设施在两种口径下可正确选择不同物品。
- 利润推荐等待当前制造轮结束后再整批写入;每轮制造使用隔离的计划快照,避免刷新时
  四个设施混用新旧物品,或出现物品显示名与 OCR 匹配名不一致。
- 剩余时间解析支持实测 OCR 变体 `剩 余 时 间 ： 07 、 59 52`;仅在标签完整且
  恰好存在三个合法时间数字组时采信,仍拒绝越界、残缺或多余数字。

### 文档

- README 增加开源免费、仅供学习交流、禁止非法及商业用途的免责声明。

### 验证

- Release/x64 构建通过,0 警告、0 错误;核心单元测试 81 项通过(覆盖两套推荐
  分流、设施映射、执行计划快照、超时翻译、握手序列与残缺数据拒绝路径)。
- 推荐抓取实网冒烟通过,推荐物品随行情实时变化;站点瞬时超时按显式超时处理并
  自动重试,不影响巡检循环存活。

### 已知问题

- Setup 安装完成页勾选「立即运行」时可能因权限令牌不匹配显示错误 740；安装本身
  已完成，可从开始菜单或安装目录重新启动。该问题留待后续版本修复。

## [0.2.0] - 2026-07-27

### 新增

- 启动链把活动公告页识别为已知界面(判定词取公告框架底部的「继续」提示),识别到
  立即按 ESC 跳过(上限 8 页,超限保存现场明确失败),不再依赖未知画面的兜底 ESC
  节拍慢跳;anchors 升至 rev8,启动时自动迁移本地副本。
- 应用内检查更新:设置「关于」栏最右新增「检查更新」,每次启动自动检查一次。发现新版
  弹窗确认后从 GitHub Release 下载安装包、校验 SHA-256、静默覆盖安装并自动重启;
  制造计划与正在计时的倒计时数据保存在本机数据目录,升级不受影响。下载/安装期间暂停
  自动调度,不会拦腰截断正在进行的制造。校验不符即删除安装包并报错,绝不带病安装。

### 修复

- 全屏/宽窗口下四个页面的内容列改为确定性居中,不再依赖框架对齐退化(实测 125%
  缩放最大化时会偏右)。
- 制造计划页设施卡由竖排 1×4 改为 2×2 网格,顺序与游戏特勤处一致(技术中心、
  工作台、制药台、防具台);窄窗口自动回落为单列。
- 更新流程以原子执行闸门等待正在运行的制造自然结束,并在取得执行锁后再次检查闸门,
  消除“任务已通过检查但尚未拿锁”时被安装程序中断的竞态。
- Release 资产必须与版本标签精确对应且使用 HTTPS,避免同一 Release 中旧安装包与新
  校验文件被错误配对。

### 验证

- Release/x64 构建通过,0 警告、0 错误;核心单元测试 61 项通过。
- 最大化与窄窗口下验证计划页 2×2/单列自适应顺序;总览、计划、日志和设置页居中正常。
- 深色与浅色主题、设置页手动检查更新及状态反馈实机通过。
- v0.2.0 Setup/ZIP 与两份 SHA-256 生成成功;静默安装/卸载退出码为 0,安装目录和
  自启任务清理完成,本机数据哈希不变。
- `/AutoLaunch=1` 安装后成功启动 Program Files 中的 v0.2.0;清理卸载后计划、
  设置和倒计时状态文件仍保留。

## [0.1.0] - 2026-07-27

### 新增

- Windows 11 Fluent/WinUI 3 桌面界面与托盘控制。
- 四设施制造计划、当前任务识别、领取、续造和取消制造。
- Windows 简体中文 OCR、多倍率多遍共识与物品目录规范化。
- 游戏内倒计时驱动的自动调度、失败退避、预启动和近时间衔接。
- 归一化锚点、诊断截图、运行日志、自启、防睡眠与三种收尾行为。
- Windows 安装包与自动卸载程序；卸载会显式停止进程、清理自启任务，并在用户确认后
  删除本机数据，静默卸载默认保留。
- 固定验证 Inno Setup 6.7.3、简体中文语言文件与 payload 版本；Release 工作流同时
  发布 Setup、免安装 ZIP 及其 SHA-256。

### 修复

- 固定编译器安装显式等待 GUI 进程并读取真实退出码，避免 PowerShell 7
  将空的 `$LASTEXITCODE` 误判为安装失败。

### 验证

- Release/x64 构建通过，0 警告、0 错误。
- 核心单元测试 39 项通过。
- 2560×1440 下端到端领取与续造流程实机通过。
- GitHub `main` CI 与 `v0.1.0` Release 工作流通过；Setup、ZIP 和两份校验文件已公开。

### 已知限制

- 预启动、近时间衔接、KeepAtLobby、整夜自动循环与多 DPI 仍需扩大实机验证。
