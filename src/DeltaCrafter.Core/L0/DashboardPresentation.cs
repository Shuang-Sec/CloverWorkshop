using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace DeltaCrafter.Core.L0;

/// <summary>界面战术鼠鼠徽章的情绪状态，由当前调度器模式与四工位实况推导。</summary>
public enum RatMood
{
    CozyIdle,
    Watching,
    Working,
    HappyLoot,
    Alert,
}

/// <summary>战术鼠鼠徽章的状态标签与电台播报文案。</summary>
public sealed record RatDialogue(RatMood Mood, string StatusTag, string BubbleText);

/// <summary>持久化待上架队列（3×3 安全箱断点续卖）的界面展示摘要。</summary>
public sealed record PendingSalesSummary(
    bool HasItems,
    int Count,
    string BadgeText,
    string BannerTitle,
    string BannerDetail);

/// <summary>各特勤处设施的视觉角色标签与图标字形（供总览与制造计划复用）。</summary>
public sealed record FacilityVisualMeta(FacilityKey Key, string RoleTag, string IconGlyph);

/// <summary>根据玩家真实四工位排产与上架开关推导的后勤鼠鼠流派画像。</summary>
public sealed record RatDoctrine(
    string Code,
    string Title,
    string Subtitle,
    int EnabledCount,
    int AutoSellCount,
    int SelfKeepCount,
    int ProfitModeCount);

/// <summary>单工位基于本地 3h 行情缓存的预估利润提示（无缓存时 HasHint=false，绝不虚构数值）。</summary>
public sealed record FacilityProfitHint(
    bool HasHint,
    string ProfitText,
    string ReferenceItemName,
    string ModeLabel);

/// <summary>制造计划页「特勤处哈夫币行情速览」单行数据。</summary>
public sealed record ProfitBoardRow(
    FacilityKey Key,
    string StationCode,
    string FacilityName,
    string HourlyItem,
    string HourlyProfitText,
    string TotalItem,
    string TotalProfitText,
    CraftMode ActiveMode,
    bool IsEnabled)
{
    public bool IsHourlyActive => IsEnabled && ActiveMode == CraftMode.HourlyProfit;
    public bool IsTotalActive => IsEnabled && ActiveMode == CraftMode.TotalProfit;
    public string ActiveModeTag => !IsEnabled
        ? "已停用"
        : ActiveMode switch
        {
            CraftMode.HourlyProfit => "生效 · 时利",
            CraftMode.TotalProfit => "生效 · 总利",
            _ => "自定义",
        };
}

/// <summary>总览页顶部四联 G.T.I. 特勤处遥测 KPI 摘要。</summary>
public sealed record BlackSiteTelemetry(
    string ActiveStationsText,
    string ActiveStationsSubtext,
    string ReadyCountText,
    string ReadySubtext,
    bool HasReady,
    string SafeBoxText,
    string SafeBoxSubtext,
    bool HasPending,
    string EstimatedHourlyText,
    string EstimatedHourlySubtext,
    bool HasHourlyEstimate);

/// <summary>阿萨拉后勤鼠鼠电台单条播报（兼具三角洲社区鼠鼠文化与特勤处实用技巧）。</summary>
public sealed record RatRadioDispatch(string Tag, string Text);

/// <summary>
/// 四叶工坊（DeltaCrafter-Fixed）界面展示纯函数。
/// 保持零 UI 框架依赖，便于单元测试完整覆盖全部状态与边界输入。
/// </summary>
public static class DashboardPresentation
{
    /// <summary>游戏特勤处 2×2 物理排布（左上技术中心、右上工作台、左下制药台、右下防具台）。</summary>
    public static readonly IReadOnlyList<FacilityKey> SpecOpsGridOrder =
        [FacilityKey.TechCenter, FacilityKey.Workbench, FacilityKey.PharmacyLab, FacilityKey.ArmorStation];

    /// <summary>3×3 顶级安全箱格数常量。</summary>
    public const int SafeBoxSlotCount = 9;

    private const double FallbackCraftingWindowHours = 8.0;

    private static readonly IReadOnlyList<RatRadioDispatch> RadioDispatches =
    [
        new("暗号 1·1·3", "局内遇同行对「哒 · 哒 · 哒哒哒」，局外开同帧护栏与双票共识——绝不乱点、绝不误伤。"),
        new("3×3 安全箱", "已领取待卖成品会随检查点原子落盘，就像塞进 3×3 安全箱：断网重启也不丢、下轮断点续卖。"),
        new("囤囤鼠经", "深夜材料往往偏低、晚高峰改枪配件更抢手；善用 3h 利润榜「时利润 / 总利润」双口径切换。"),
        new("哈基蜂守则", "医疗针剂与急救箱取消勾选自动上架可留仓自用，金弹与全新护甲自动挂行回血，续航赚钱两不误。"),
        new("拒卖军需处", "自动上架直入交易行「出售」页并硬拒含「军需处 / 回收 / 绑定」文案的弹窗，守住每枚哈夫币。"),
        new("卡战备哲学", "不跟六套猛攻队硬刚，也别去航天桥头陪乌鲁鲁喝茶；特勤处四台印钞机 24h 闷声稳产更安心。"),
        new("随机防抖", "倒计时结束后按设施与完成分钟推导 1–5 分钟随机收取窗口，不卡死整秒、对局运行中绝不打扰。"),
        new("大金守护", "交易行只放行预设或近 5 轮推荐且未压暗的全新产物；手造大金、磨损护甲与绑定格一律跳过留仓。"),
        new("麦小鼠提醒", "首次开启交易行自动上架前，建议在开发者模式先跑一次「只看不卖」核验，稳妥得吃再放手。"),
        new("单站隔离", "遇交易行缺料价格变动「(已售罄)」会自动 ESC 优雅退回并隔离单工位，其余三台照常收菜上架。"),
    ];

    /// <summary>返回四个特勤处设施的战术定位标签与 Segoe Fluent/MDL2 通用图标字形。</summary>
    public static FacilityVisualMeta GetFacilityVisualMeta(FacilityKey key) => key switch
    {
        FacilityKey.TechCenter => new(key, "光学配件 · 战术挂件", "\uE950"),
        FacilityKey.Workbench => new(key, "高穿弹药 · 火力补给", "\uE90F"),
        FacilityKey.PharmacyLab => new(key, "战地医疗 · 强化针剂", "\uE95E"),
        FacilityKey.ArmorStation => new(key, "全新护甲 · 防护头盔", "\uEA18"),
        _ => new(key, "特勤处工位", "\uE950"),
    };

    /// <summary>返回设施对应的 G.T.I. 特勤处等宽战术编号（如 TECH-01）。</summary>
    public static string GetFacilityStationCode(FacilityKey key) => key switch
    {
        FacilityKey.TechCenter => "TECH-01",
        FacilityKey.Workbench => "WORK-02",
        FacilityKey.PharmacyLab => "PHARM-03",
        FacilityKey.ArmorStation => "ARMOR-04",
        _ => "SITE-00",
    };

    /// <summary>返回阿萨拉后勤电台全部播报条目。</summary>
    public static IReadOnlyList<RatRadioDispatch> GetRatRadioDispatches() => RadioDispatches;

    /// <summary>按任意整数索引安全循环取一条阿萨拉后勤电台播报（支持负数与越界回绕）。</summary>
    public static RatRadioDispatch GetRatRadioDispatch(int index)
    {
        int count = RadioDispatches.Count;
        int normalized = ((index % count) + count) % count;
        return RadioDispatches[normalized];
    }

    /// <summary>根据引擎模式、四工位实况与开关状态生成战术鼠鼠情绪与默认鼠鼠电台文案。</summary>
    public static RatDialogue ResolveRatDialogue(
        EngineMode mode,
        int craftingCount,
        int readyCount,
        int needsManualCount,
        int pendingSaleCount,
        bool autoLoopEnabled,
        bool autoSellEnabled) =>
        ResolveRatDialogue(mode, craftingCount, readyCount, needsManualCount,
            pendingSaleCount, autoLoopEnabled, autoSellEnabled, CopyTone.RatRadio);

    /// <summary>
    /// 根据引擎模式、四工位实况、开关与文案风格生成状态标签与播报内容。
    /// 注意：状态标签与文案中避免使用 ASCII 连字符，以保证负值钳制检测清晰且排版统一。
    /// </summary>
    public static RatDialogue ResolveRatDialogue(
        EngineMode mode,
        int craftingCount,
        int readyCount,
        int needsManualCount,
        int pendingSaleCount,
        bool autoLoopEnabled,
        bool autoSellEnabled,
        CopyTone tone)
    {
        int crafting = Math.Max(0, craftingCount);
        int ready = Math.Max(0, readyCount);
        int manual = Math.Max(0, needsManualCount);
        int pending = Math.Max(0, pendingSaleCount);
        bool concise = tone == CopyTone.ConciseTactical;

        if (mode == EngineMode.Faulted)
        {
            if (concise)
            {
                string cHint = pending > 0
                    ? $"上轮执行异常已安全中止，{pending} 件成品保留在待上架队列中，请查阅运行日志与现场截图。"
                    : "上轮执行异常已安全中止并暂停操作，请查阅运行日志与现场截图。";
                return new(RatMood.Alert, "异常撤回", cHint);
            }

            string hint = pending > 0
                ? $"四叶嗅到一点异常，已先安全撤回不乱点！{pending} 件成品已锁进 3×3 安全箱待上架队列，去运行日志看看现场留证吧。"
                : "四叶发现一点异常，已按安全红线先撤回暂停，绝不乱点，去运行日志看看现场截图吧。";
            return new(RatMood.Alert, "安全撤回", hint);
        }

        if (mode == EngineMode.Running)
        {
            if (concise)
            {
                string cActive = autoSellEnabled
                    ? "正在执行特勤处收取、续造与交易行安全上架流程，期间请勿移动鼠标或切换窗口。"
                    : "正在执行特勤处收取与续造流程，期间请勿移动鼠标或切换窗口。";
                return new(RatMood.Working, "自动执行中", cActive);
            }

            string activeHint = autoSellEnabled
                ? "四叶出发值勤啦！正在特勤处乖乖收菜续造并前往交易行安全变现，期间请暂勿动鼠标。"
                : "四叶出发值勤啦！正在特勤处全速收菜续造，期间请暂勿动鼠标。";
            return new(RatMood.Working, "四叶值勤中", activeHint);
        }

        if (mode == EngineMode.WaitingSchedule)
        {
            if (pending > 0)
            {
                return concise
                    ? new(RatMood.Watching, $"等待调度 · {pending} 件待卖",
                        $"已锁定下次执行时间，待上架队列暂存 {pending} 件成品，下轮自动前往交易行处理。")
                    : new(RatMood.Watching, $"乖乖守点 · {pending} 件在箱",
                        $"四叶正盯着随机收菜窗口，3×3 安全箱货架锁存着 {pending} 件成品，下轮直入交易行安全变现。");
            }

            if (ready > 0)
            {
                return concise
                    ? new(RatMood.HappyLoot, $"{ready} 工位可领取",
                        $"检测到 {ready} 个工位已完工，到达随机窗口后将自动收取并续造。")
                    : new(RatMood.HappyLoot, $"{ready} 工位得吃就绪",
                        $"出货啦！四叶闻到 {ready} 个工位完工的香味，到点立刻进特勤处抱回仓库并续造下一轮。");
            }

            if (crafting > 0)
            {
                return concise
                    ? new(RatMood.Watching, $"{crafting} 工位制造中",
                        $"{crafting} 个工位运行中，调度器将在完工后随机窗口内自动巡检，不打扰运行中游戏。")
                    : new(RatMood.Watching, $"{crafting} 工位稳产中",
                        $"四叶正在帮你看护 {crafting} 台制造工位，随机窗口守点、绝不打扰对局，放心去摸金吧。");
            }

            return concise
                ? new(RatMood.Watching, "等待巡检", "自动循环已开启，到点后将自动巡检特勤处四工位。")
                : new(RatMood.Watching, "四叶守候中", "自动循环已就位，四叶正乖乖趴着等时间，到点自动进特勤处巡检四工位。");
        }

        // EngineMode.Idle
        if (manual > 0)
        {
            return concise
                ? new(RatMood.Alert, $"{manual} 工位需人工",
                    $"有 {manual} 个工位标记为需人工处理（缺料或未解锁），处理后可恢复自动排产。")
                : new(RatMood.Alert, $"{manual} 工位需处理",
                    $"四叶发现有 {manual} 个工位缺料或暂未解锁，等指挥官补齐整备后继续攒哈夫币。");
        }

        if (ready > 0)
        {
            return concise
                ? new(RatMood.HappyLoot, $"{ready} 工位可领取",
                    $"当前有 {ready} 个工位产物就绪，点击「开始制造」可立即收取并续造。")
                : new(RatMood.HappyLoot, $"{ready} 工位可领取",
                    $"特勤处有 {ready} 个工位出货得吃！点「开始制造」让四叶一键收取续造，稳稳落袋哈夫币。");
        }

        if (pending > 0)
        {
            return concise
                ? new(RatMood.Watching, $"{pending} 件待上架",
                    $"待上架队列存有 {pending} 件已领取成品，下轮执行时将自动前往交易行补卖。")
                : new(RatMood.Watching, $"安全箱 · {pending} 件待卖",
                    $"3×3 安全箱货架锁存着 {pending} 件已领取成品，下轮执行让四叶直入交易行补卖变现。");
        }

        if (autoLoopEnabled)
        {
            return concise
                ? new(RatMood.CozyIdle, "待命同步",
                    "自动循环已开启，点击「识别当前任务」同步特勤处状态后即可自动值守。")
                : new(RatMood.CozyIdle, "待命巡检",
                    "自动循环已开启，先点「识别当前任务」同步四工位倒计时，四叶立刻接班值守。");
        }

        return concise
            ? new(RatMood.CozyIdle, "空闲待命",
                "四工位待命中。完成制造计划配置并开启自动循环即可按时自动收取与续造。")
            : new(RatMood.CozyIdle, "趴窝待命中",
                "配好制造计划并开启自动循环，让四叶在局外 24h 乖乖帮你稳稳攒哈夫币吧！");
    }

    /// <summary>
    /// 计算设施卡片的制造进度（严格收敛在 [0, 1]）。
    /// ReadyToCollect 返回 1；Crafting 返回 [0.08, 0.98] 或到期 1；其余阶段返回 0。
    /// </summary>
    public static double ComputeCountdownProgress(
        FacilityPhase phase,
        DateTimeOffset? observedAt,
        DateTimeOffset? readyAt,
        DateTimeOffset now)
    {
        if (phase == FacilityPhase.ReadyToCollect)
            return 1.0;

        if (phase != FacilityPhase.Crafting || readyAt is not { } target)
            return 0.0;

        var left = target - now;
        if (left <= TimeSpan.Zero)
            return 1.0;

        double raw;
        if (observedAt is { } obs && target > obs && now >= obs)
        {
            double totalSeconds = (target - obs).TotalSeconds;
            double elapsedSeconds = (now - obs).TotalSeconds;
            raw = totalSeconds > 0 ? elapsedSeconds / totalSeconds : 0.0;
        }
        else
        {
            raw = 1.0 - Math.Clamp(left.TotalHours / FallbackCraftingWindowHours, 0.0, 1.0);
        }

        if (!double.IsFinite(raw))
            return 0.08;

        return Math.Clamp(raw, 0.08, 0.98);
    }

    /// <summary>格式化进度条右侧紧凑百分比文案。</summary>
    public static string FormatProgressPercent(FacilityPhase phase, double progressValue)
    {
        if (phase == FacilityPhase.ReadyToCollect)
            return "100%";
        if (phase != FacilityPhase.Crafting || !double.IsFinite(progressValue))
            return "";
        int pct = (int)Math.Round(Math.Clamp(progressValue, 0.0, 1.0) * 100.0);
        return $"{pct}%";
    }

    /// <summary>
    /// 提取工位卡单次批量标签（如 ×150 / ×4）。
    /// 仅在工位处于制造中/可领取、批量位于 [2, 999] 且与当前实际在制物品一致时显示，
    /// 防止玩家在游戏内手动改造单件物品后仍残留上一轮助手开工的旧批量。
    /// </summary>
    public static string FormatBatchQuantityBadge(FacilityRuntime? rt)
    {
        if (rt is null
            || rt.Phase is not (FacilityPhase.Crafting or FacilityPhase.ReadyToCollect)
            || rt.LastAssistantCraftedQuantity is not (>= 2 and <= 999))
            return "";

        if (!string.IsNullOrWhiteSpace(rt.LastAssistantCraftedItem)
            && !string.IsNullOrWhiteSpace(rt.ItemName)
            && TextMatch.Canonical(rt.LastAssistantCraftedItem) != TextMatch.Canonical(rt.ItemName))
            return "";

        return $"×{rt.LastAssistantCraftedQuantity.Value}";
    }

    /// <summary>汇总持久化待上架队列，供总览页状态胶囊与「3×3 安全箱待上架货架」提示卡展示。</summary>
    public static PendingSalesSummary SummarizePendingSales(IReadOnlyList<PendingMarketSale>? items)
    {
        var labels = ExtractPendingSaleLabels(items);
        if (labels.Count == 0)
        {
            return new(
                HasItems: false,
                Count: 0,
                BadgeText: "待上架：已清空",
                BannerTitle: "",
                BannerDetail: "");
        }

        int count = labels.Count;
        string preview = count <= 3
            ? string.Join(" · ", labels)
            : $"{string.Join(" · ", labels.Take(3))} 等 {count} 件";

        return new(
            HasItems: true,
            Count: count,
            BadgeText: $"待上架：{count} 件",
            BannerTitle: $"3×3 安全箱待上架货架（断点续卖 · {count} 件）",
            BannerDetail: $"{preview} —— 已随领取检查点原子落盘，下轮直入交易行安全上架，绝不卖军需处、绝不重复出售。");
    }

    /// <summary>将待上架队列转为逐件展示的紧凑物品胶囊文本，超出 maxVisible 时追加「+N 件」。</summary>
    public static IReadOnlyList<string> SummarizePendingSaleChips(
        IReadOnlyList<PendingMarketSale>? items,
        int maxVisible = 6)
    {
        var labels = ExtractPendingSaleLabels(items);
        if (labels.Count == 0) return [];
        int cap = Math.Max(1, maxVisible);
        if (labels.Count <= cap) return labels;

        var result = new List<string>(cap + 1);
        result.AddRange(labels.Take(cap));
        result.Add($"+{labels.Count - cap} 件");
        return result;
    }

    /// <summary>将待上架件数映射为 3×3 安全箱 9 格占用状态（安全钳制负值与溢出）。</summary>
    public static bool[] SummarizeSafeBoxOccupancy(int pendingCount)
    {
        int filled = Math.Clamp(pendingCount, 0, SafeBoxSlotCount);
        var slots = new bool[SafeBoxSlotCount];
        for (int i = 0; i < filled; i++)
            slots[i] = true;
        return slots;
    }

    private static List<string> ExtractPendingSaleLabels(IReadOnlyList<PendingMarketSale>? items)
    {
        var labels = new List<string>();
        if (items is null || items.Count == 0) return labels;

        foreach (var item in items)
        {
            if (item is null) continue;
            string name = !string.IsNullOrWhiteSpace(item.DisplayName)
                ? item.DisplayName.Trim()
                : (item.MatchName ?? "").Trim();
            if (name.Length == 0) continue;

            labels.Add(item.DesiredQuantity is >= 1 and <= 999
                ? $"{name} ×{item.DesiredQuantity.Value}"
                : name);
        }
        return labels;
    }

    /// <summary>根据玩家实际四工位配置推导当前《三角洲行动》后勤鼠鼠流派徽章。</summary>
    public static RatDoctrine ResolveRatDoctrine(
        CraftPlanConfig? plan,
        bool autoLoopEnabled,
        bool autoSellEnabled,
        int priceAdjustSteps)
    {
        if (plan is null)
            return new("STANDBY", "整备待命", "尚未加载制造计划", 0, 0, 0, 0);

        int enabled = 0, sell = 0, keep = 0, profit = 0;
        foreach (var key in SpecOpsGridOrder)
        {
            var fp = plan.Facilities?.FirstOrDefault(f => f is not null && f.Key == key);
            if (fp is null || !fp.Enabled) continue;
            enabled++;
            if (fp.Mode != CraftMode.Custom) profit++;
            if (autoSellEnabled && fp.AutoSell) sell++;
            else keep++;
        }

        if (enabled == 0)
            return new("STANDBY", "整备待命", "四工位均已停用 · 暂未排产", 0, 0, 0, 0);

        int steps = Math.Clamp(priceAdjustSteps, 0, 3);
        string loopSuffix = autoLoopEnabled ? "24h 自动值守" : "手动触发";

        if (!autoSellEnabled || sell == 0)
            return new("SELF-SUPPLY", "卡战备 · 自给流", $"{enabled} 台自产留仓 · {loopSuffix}", enabled, sell, keep, profit);

        if (sell > 0 && keep > 0)
            return new("BALANCED", "哈基蜂 · 均衡流", $"{sell} 卖 {keep} 留 · {loopSuffix}", enabled, sell, keep, profit);

        // 全部启用工位均开启自动上架
        if (steps >= 2)
            return new("FAST-EXTRACT", "跑刀鼠 · 速出回血", $"{sell} 台压 {steps} 档快出 · {loopSuffix}", enabled, sell, keep, profit);

        if (profit == enabled)
            return new("TYCOON-RAT", "囤囤鼠 · 印钞流", $"{enabled} 台利润榜全自动 · {loopSuffix}", enabled, sell, keep, profit);

        return new("SPECIALIST", "倒爷鼠 · 定向出货", $"{sell} 台定点挂行 · {loopSuffix}", enabled, sell, keep, profit);
    }

    /// <summary>格式化哈夫币（Tekniq Alloy）预估收益，自动防御 NaN/Infinity。</summary>
    public static string FormatHavocCoins(double amount, bool perHour = false, bool compact = false)
    {
        if (!double.IsFinite(amount))
            return "—";

        string suffix = perHour ? "/h" : "";
        double abs = Math.Abs(amount);
        string sign = amount > 0 ? "+" : (amount < 0 ? "-" : "");

        if (compact)
        {
            if (abs >= 1_000_000)
                return $"{sign}{(abs / 1_000_000.0).ToString("0.00", CultureInfo.InvariantCulture)}M{suffix}";
            if (abs >= 10_000)
                return $"{sign}{(abs / 1_000.0).ToString("0.0", CultureInfo.InvariantCulture)}k{suffix}";
        }

        long rounded = (long)Math.Round(abs, MidpointRounding.AwayFromZero);
        return rounded == 0
            ? $"0{suffix}"
            : $"{sign}{rounded.ToString("N0", CultureInfo.InvariantCulture)}{suffix}";
    }

    /// <summary>
    /// 按本地 3h 行情缓存推导单工位预估利润提示。
    /// 当传入 runningItemName（总览页实际在制/可领物品）时，严格按该物品与缓存榜首匹配，绝不把下一轮榜首利润张冠李戴到不同物品上；
    /// 未传 runningItemName（计划页选品预估）时，利润模式显示对应口径推荐利润，自定义模式仅在命中榜首时显示参考利润。
    /// </summary>
    public static FacilityProfitHint ResolveFacilityProfitHint(
        FacilityKey key,
        FacilityPlan? plan,
        ProfitMarketSnapshot? snapshot,
        string? runningItemName = null)
    {
        if (snapshot?.Recommendations is not { } recs)
            return new(false, "", "", "");

        var hourly = recs.HourlyProfitRecommendations?.FirstOrDefault(r => r is not null && r.Facility == key);
        var total = recs.TotalProfitRecommendations?.FirstOrDefault(r => r is not null && r.Facility == key);

        if (!string.IsNullOrWhiteSpace(runningItemName))
        {
            string canon = TextMatch.Canonical(runningItemName);
            bool hitHourly = hourly is not null && double.IsFinite(hourly.Profit) && TextMatch.Canonical(hourly.ItemName) == canon;
            bool hitTotal = total is not null && double.IsFinite(total.Profit) && TextMatch.Canonical(total.ItemName) == canon;

            if (plan is { Mode: CraftMode.TotalProfit } && hitTotal)
                return new(true, $"{FormatHavocCoins(total!.Profit)} 哈夫币/轮", total.ItemName, plan.Enabled ? "总利润榜" : "榜首参考");
            if (hitHourly)
                return new(true, $"{FormatHavocCoins(hourly!.Profit, perHour: true)} 哈夫币", hourly.ItemName,
                    plan is { Enabled: true, Mode: CraftMode.HourlyProfit } ? "时利润榜" : "榜首参考");
            if (hitTotal)
                return new(true, $"{FormatHavocCoins(total!.Profit)} 哈夫币/轮", total.ItemName,
                    plan is { Enabled: true, Mode: CraftMode.TotalProfit } ? "总利润榜" : "榜首参考");

            return new(false, "", "", "");
        }

        if (plan is { Enabled: true, Mode: CraftMode.HourlyProfit } && hourly is not null && double.IsFinite(hourly.Profit))
            return new(true, $"{FormatHavocCoins(hourly.Profit, perHour: true)} 哈夫币", hourly.ItemName, "时利润榜");

        if (plan is { Enabled: true, Mode: CraftMode.TotalProfit } && total is not null && double.IsFinite(total.Profit))
            return new(true, $"{FormatHavocCoins(total.Profit)} 哈夫币/轮", total.ItemName, "总利润榜");

        if (!string.IsNullOrWhiteSpace(plan?.ItemName))
        {
            string canon = TextMatch.Canonical(plan.ItemName);
            if (hourly is not null && double.IsFinite(hourly.Profit) && TextMatch.Canonical(hourly.ItemName) == canon)
                return new(true, $"{FormatHavocCoins(hourly.Profit, perHour: true)} 哈夫币", hourly.ItemName, "榜首参考");
            if (total is not null && double.IsFinite(total.Profit) && TextMatch.Canonical(total.ItemName) == canon)
                return new(true, $"{FormatHavocCoins(total.Profit)} 哈夫币/轮", total.ItemName, "榜首参考");
        }

        return new(false, "", "", "");
    }

    /// <summary>生成制造计划页「特勤处哈夫币行情速览」四工位对照行。</summary>
    public static IReadOnlyList<ProfitBoardRow> BuildProfitBoardRows(
        ProfitMarketSnapshot? snapshot,
        CraftPlanConfig? plan)
    {
        if (snapshot?.Recommendations is not { } recs)
            return [];

        var rows = new List<ProfitBoardRow>(SpecOpsGridOrder.Count);
        foreach (var key in SpecOpsGridOrder)
        {
            var h = recs.HourlyProfitRecommendations?.FirstOrDefault(r => r is not null && r.Facility == key);
            var t = recs.TotalProfitRecommendations?.FirstOrDefault(r => r is not null && r.Facility == key);
            var fp = plan?.Facilities?.FirstOrDefault(f => f is not null && f.Key == key);
            rows.Add(new(
                Key: key,
                StationCode: GetFacilityStationCode(key),
                FacilityName: FacilityKeys.DisplayName(key),
                HourlyItem: !string.IsNullOrWhiteSpace(h?.ItemName) ? h!.ItemName : "—",
                HourlyProfitText: h is not null && double.IsFinite(h.Profit) ? FormatHavocCoins(h.Profit, perHour: true) : "—",
                TotalItem: !string.IsNullOrWhiteSpace(t?.ItemName) ? t!.ItemName : "—",
                TotalProfitText: t is not null && double.IsFinite(t.Profit) ? FormatHavocCoins(t.Profit) : "—",
                ActiveMode: fp?.Mode ?? CraftMode.Custom,
                IsEnabled: fp?.Enabled ?? false));
        }
        return rows;
    }

    /// <summary>汇总总览页四联 G.T.I. 特勤处遥测 KPI。</summary>
    public static BlackSiteTelemetry ComputeTelemetryMetrics(
        IReadOnlyList<FacilityRuntime>? runtimes,
        CraftPlanConfig? plan,
        ProfitMarketSnapshot? snapshot,
        int pendingSaleCount)
    {
        int totalStations = SpecOpsGridOrder.Count;
        int crafting = 0, ready = 0, manual = 0;
        if (runtimes is not null)
        {
            foreach (var key in SpecOpsGridOrder)
            {
                var rt = runtimes.FirstOrDefault(r => r is not null && r.Key == key);
                if (rt is null) continue;
                switch (rt.Phase)
                {
                    case FacilityPhase.Crafting: crafting++; break;
                    case FacilityPhase.ReadyToCollect: ready++; break;
                    case FacilityPhase.NeedsManual: manual++; break;
                }
            }
        }

        int active = crafting + ready;
        string activeSub = (ready > 0, manual > 0) switch
        {
            (true, true) => $"{crafting} 在制 · {ready} 待领 · {manual} 需人工",
            (false, true) => $"{crafting} 在制 · {manual} 需人工",
            (true, false) => $"{crafting} 在制 · {ready} 待领",
            _ => "特勤处实时工位",
        };

        int pending = Math.Max(0, pendingSaleCount);
        string safeBoxText = pending <= SafeBoxSlotCount
            ? $"{pending} / {SafeBoxSlotCount}"
            : $"{pending} 件";
        string safeBoxSub = pending > 0
            ? "原子检查点已锁存"
            : "安全箱货架已清空";

        // 仅汇总未受阻且当前在制/计划命中时利润榜首的有效正收益工位，绝不虚构或计入需人工阻塞工位
        double hourlySum = 0;
        int hourlyMatched = 0;
        if (snapshot?.Recommendations?.HourlyProfitRecommendations is { } hourlyList)
        {
            foreach (var key in SpecOpsGridOrder)
            {
                var fp = plan?.Facilities?.FirstOrDefault(f => f is not null && f.Key == key);
                if (fp is null || !fp.Enabled) continue;
                var h = hourlyList.FirstOrDefault(r => r is not null && r.Facility == key);
                if (h is null || !double.IsFinite(h.Profit) || h.Profit <= 0) continue;

                var rt = runtimes?.FirstOrDefault(r => r is not null && r.Key == key);
                if (rt?.Phase == FacilityPhase.NeedsManual) continue;

                bool matchesHourly;
                if (rt is { Phase: FacilityPhase.Crafting or FacilityPhase.ReadyToCollect }
                    && !string.IsNullOrWhiteSpace(rt.ItemName))
                {
                    matchesHourly = TextMatch.Canonical(rt.ItemName) == TextMatch.Canonical(h.ItemName);
                }
                else
                {
                    matchesHourly = fp.Mode == CraftMode.HourlyProfit
                        || (!string.IsNullOrWhiteSpace(fp.ItemName)
                            && TextMatch.Canonical(fp.ItemName) == TextMatch.Canonical(h.ItemName));
                }

                if (matchesHourly)
                {
                    hourlySum += h.Profit;
                    hourlyMatched++;
                }
            }
        }

        bool hasHourly = hourlyMatched > 0;
        string hourlyText = hasHourly ? FormatHavocCoins(hourlySum, perHour: true) : "—";
        string hourlySub = hasHourly
            ? (active > 0 ? $"哈夫币 · 计入 {hourlyMatched} 台榜首" : $"计划预估 · {hourlyMatched} 台榜首")
            : snapshot is null ? "等待 3h 行情缓存" : "自定义 / 总利润排产";

        return new(
            ActiveStationsText: $"{active} / {totalStations}",
            ActiveStationsSubtext: activeSub,
            ReadyCountText: ready > 0 ? $"{ready} 工位" : "0 工位",
            ReadySubtext: ready > 0 ? "出货得吃 · 等待收取" : "暂无完工产物",
            HasReady: ready > 0,
            SafeBoxText: safeBoxText,
            SafeBoxSubtext: safeBoxSub,
            HasPending: pending > 0,
            EstimatedHourlyText: hourlyText,
            EstimatedHourlySubtext: hourlySub,
            HasHourlyEstimate: hasHourly);
    }

    /// <summary>生成总览页设施卡底部的计划模式与自动上架微标签。</summary>
    public static string DescribeFacilityPlanTag(FacilityPlan? plan, bool globalAutoSellEnabled)
    {
        if (plan is null || !plan.Enabled)
            return "计划已停用";

        string modeText = plan.Mode switch
        {
            CraftMode.HourlyProfit => "时利润榜",
            CraftMode.TotalProfit => "总利润榜",
            _ => "自定义",
        };

        if (!globalAutoSellEnabled)
            return modeText;

        return plan.AutoSell ? $"{modeText} · 自动上架" : $"{modeText} · 留仓自用";
    }

    /// <summary>日志快速筛选：支持空格分隔的多关键字 AND 匹配（忽略大小写）。</summary>
    public static bool MatchesLogSearch(string? message, string? timeText, string? levelText, string? keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            return true;

        var tokens = keyword.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            return true;

        string msg = message ?? "";
        string time = timeText ?? "";
        string level = levelText ?? "";

        foreach (string token in tokens)
        {
            bool hit = msg.Contains(token, StringComparison.OrdinalIgnoreCase)
                || time.Contains(token, StringComparison.OrdinalIgnoreCase)
                || level.Contains(token, StringComparison.OrdinalIgnoreCase);
            if (!hit) return false;
        }
        return true;
    }

    /// <summary>切换日志搜索框中的单个快捷筛选关键词（已包含则移除，未包含则追加）。</summary>
    public static string ToggleLogSearchToken(string? currentQuery, string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            return (currentQuery ?? "").Trim();

        string cleanToken = token.Trim();
        var parts = (currentQuery ?? "")
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .ToList();

        int existing = parts.FindIndex(p => string.Equals(p, cleanToken, StringComparison.OrdinalIgnoreCase));
        if (existing >= 0)
            parts.RemoveAt(existing);
        else
            parts.Add(cleanToken);

        return string.Join(' ', parts);
    }

    /// <summary>判断日志搜索框中是否已包含指定完整快捷筛选词（大小写无关）。</summary>
    public static bool HasLogSearchToken(string? currentQuery, string token)
    {
        if (string.IsNullOrWhiteSpace(currentQuery) || string.IsNullOrWhiteSpace(token))
            return false;

        string cleanToken = token.Trim();
        return currentQuery
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Any(p => string.Equals(p, cleanToken, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 将期望的逻辑 DIP 窗口尺寸按窗口实际 DPI 换算为 WinUI AppWindow.Resize 所需的物理像素，
    /// 并夹紧在当前显示器工作区（扣除任务栏与安全留白）内，确保 100%/125%/150%/200% DPI 均不缩成窄窗也不越界。
    /// </summary>
    public static (int Width, int Height) ComputeInitialWindowPhysicalSize(
        int targetLogicalWidth,
        int targetLogicalHeight,
        uint dpi,
        int workAreaWidth,
        int workAreaHeight,
        int marginPx = 32)
    {
        double scale = (dpi >= 96 ? dpi : 96u) / 96.0;
        int desiredW = Math.Max(320, (int)Math.Round(Math.Max(320, targetLogicalWidth) * scale));
        int desiredH = Math.Max(240, (int)Math.Round(Math.Max(240, targetLogicalHeight) * scale));

        int safeMargin = Math.Max(0, marginPx);
        int maxW = workAreaWidth > safeMargin * 2 ? workAreaWidth - safeMargin : workAreaWidth;
        int maxH = workAreaHeight > safeMargin * 2 ? workAreaHeight - safeMargin : workAreaHeight;

        int finalW = maxW > 0 ? Math.Min(desiredW, maxW) : desiredW;
        int finalH = maxH > 0 ? Math.Min(desiredH, maxH) : desiredH;
        return (Math.Max(1, finalW), Math.Max(1, finalH));
    }

    /// <summary>生成运行日志页的可见条数胶囊文案，自动收敛负值并保证显示数不超过总数。</summary>
    public static string FormatLogCountText(int visibleCount, int totalCount)
    {
        int total = Math.Max(0, totalCount);
        int visible = Math.Clamp(visibleCount, 0, total);
        return visible == total ? $"共 {total} 条" : $"显示 {visible} / {total} 条";
    }

    /// <summary>
    /// 将包含多行换行（如 WinRT/COM 异常中的 \r\n\r\n）的界面日志文本压平为单行，
    /// 避免总览动态截断或运行日志页出现空白行撕裂；原始磁盘日志文件不受影响。
    /// </summary>
    public static string SanitizeSingleLineLog(string? message)
    {
        if (string.IsNullOrEmpty(message))
            return "";
        if (!message.Contains('\r') && !message.Contains('\n'))
            return message;

        var sb = new StringBuilder(message.Length);
        bool prevWasSpace = false;
        foreach (char c in message)
        {
            if (c is '\r' or '\n')
            {
                if (sb.Length > 0 && !prevWasSpace)
                {
                    sb.Append(' ');
                    prevWasSpace = true;
                }
                continue;
            }
            if (c == ' ' && prevWasSpace)
                continue;
            sb.Append(c);
            prevWasSpace = c == ' ';
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// 按可执行文件路径与数据目录生成确定性托盘 GUID（RFC 4122 v5 风格）。
    /// Windows Shell_NotifyIcon 会将托盘 GUID 绑定到首次注册的可执行文件路径：
    /// 并排升级目录（如 0.5.0-fix.1 → 0.5.0-fix.2）或使用 --data-dir 沙盒时，
    /// 若复用固定程序集 GUID 会导致 Shell_NotifyIcon 拒绝注册（TryCreate failed）。
    /// 同一目录重复启动始终返回相同 GUID，保留系统托盘固定偏好。
    /// </summary>
    public static Guid ComputeTrayIconGuid(string? processPath, string? dataRoot)
    {
        string normExe = NormalizePathKey(processPath);
        string normData = NormalizePathKey(dataRoot);
        string seed = $"DeltaCrafterFixed.Tray|{normExe}|{normData}";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed));
        byte[] guidBytes = new byte[16];
        Array.Copy(hash, guidBytes, 16);
        guidBytes[6] = (byte)((guidBytes[6] & 0x0F) | 0x50); // version 5
        guidBytes[8] = (byte)((guidBytes[8] & 0x3F) | 0x80); // RFC 4122 variant
        return new Guid(guidBytes);
    }

    private static string NormalizePathKey(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "";
        string trimmed = path.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        try { trimmed = Path.GetFullPath(trimmed).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch { /* 保持原样归一化，绝不因异常路径阻断托盘初始化 */ }
        return trimmed.ToUpperInvariant();
    }
}
