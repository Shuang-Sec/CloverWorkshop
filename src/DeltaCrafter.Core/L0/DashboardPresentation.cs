namespace DeltaCrafter.Core.L0;

/// <summary>界面战术鼠鼠伴宠的情绪状态，由当前调度器模式与四工位实况推导。</summary>
public enum RatMood
{
    CozyIdle,
    Watching,
    Working,
    HappyLoot,
    Alert,
}

/// <summary>鼠鼠伴宠的状态标签与对话气泡文案。</summary>
public sealed record RatDialogue(RatMood Mood, string StatusTag, string BubbleText);

/// <summary>持久化待上架队列（断点续卖）的界面展示摘要。</summary>
public sealed record PendingSalesSummary(
    bool HasItems,
    int Count,
    string BadgeText,
    string BannerTitle,
    string BannerDetail);

/// <summary>各特勤处设施的视觉角色标签与图标字形（供总览与制造计划复用）。</summary>
public sealed record FacilityVisualMeta(FacilityKey Key, string RoleTag, string IconGlyph);

/// <summary>
/// 洲鼠工坊（DeltaRat Forge）界面展示纯函数。
/// 保持零 UI 框架依赖，便于单元测试完整覆盖全部状态与边界输入。
/// </summary>
public static class DashboardPresentation
{
    /// <summary>游戏特勤处 2×2 物理排布（左上技术中心、右上工作台、左下制药台、右下防具台）。</summary>
    public static readonly IReadOnlyList<FacilityKey> SpecOpsGridOrder =
        [FacilityKey.TechCenter, FacilityKey.Workbench, FacilityKey.PharmacyLab, FacilityKey.ArmorStation];

    private const double FallbackCraftingWindowHours = 8.0;

    /// <summary>返回四个特勤处设施的战术定位标签与 Segoe Fluent/MDL2 通用图标字形。</summary>
    public static FacilityVisualMeta GetFacilityVisualMeta(FacilityKey key) => key switch
    {
        FacilityKey.TechCenter => new(key, "光学配件 · 战术挂件", "\uE950"),
        FacilityKey.Workbench => new(key, "高穿弹药 · 火力补给", "\uE90F"),
        FacilityKey.PharmacyLab => new(key, "战地医疗 · 强化针剂", "\uE95E"),
        FacilityKey.ArmorStation => new(key, "全新护甲 · 防护头盔", "\uEA18"),
        _ => new(key, "特勤处工位", "\uE950"),
    };

    /// <summary>根据引擎模式、四工位实况与开关状态生成鼠鼠伴宠的情绪与状态提示。</summary>
    public static RatDialogue ResolveRatDialogue(
        EngineMode mode,
        int craftingCount,
        int readyCount,
        int needsManualCount,
        int pendingSaleCount,
        bool autoLoopEnabled,
        bool autoSellEnabled)
    {
        int crafting = Math.Max(0, craftingCount);
        int ready = Math.Max(0, readyCount);
        int manual = Math.Max(0, needsManualCount);
        int pending = Math.Max(0, pendingSaleCount);

        if (mode == EngineMode.Faulted)
        {
            string hint = pending > 0
                ? $"刚遇到点状况已安全撤回，{pending} 件成品已妥善存入待上架队列，点开运行日志看看现场截图吧。"
                : "刚遇到点状况已安全撤回，已暂停避免误操作，点开运行日志看看现场截图吧。";
            return new(RatMood.Alert, "安全撤回", hint);
        }

        if (mode == EngineMode.Running)
        {
            string activeHint = autoSellEnabled
                ? "夜视仪已点亮！鼠鼠正在特勤处收菜续造并准备上架交易行，执行期间请先别移动鼠标哦。"
                : "夜视仪已点亮！鼠鼠正在特勤处全速收菜续造，执行期间请先别移动鼠标哦。";
            return new(RatMood.Working, "全速搓货中", activeHint);
        }

        if (mode == EngineMode.WaitingSchedule)
        {
            if (pending > 0)
            {
                return new(
                    RatMood.Watching,
                    $"蹲点中 · {pending} 件待卖",
                    $"已盯紧下轮收菜时间，货架上还有 {pending} 件成品等待下轮自动上架交易行。");
            }

            if (ready > 0)
            {
                return new(
                    RatMood.HappyLoot,
                    $"{ready} 工位已出货",
                    $"发现 {ready} 个工位已经完工啦！到点鼠鼠立刻进特勤处抱回仓库并续造。");
            }

            if (crafting > 0)
            {
                return new(
                    RatMood.Watching,
                    $"{crafting} 工位运转中",
                    $"{crafting} 台工位稳稳生产中，鼠鼠抱表随机守点、不打扰对局，安心去摸金吧。");
            }

            return new(
                RatMood.Watching,
                "蹲点守候中",
                "自动循环已就位，到点后鼠鼠会自动进特勤处巡检四工位。");
        }

        // EngineMode.Idle
        if (manual > 0)
        {
            return new(
                RatMood.Alert,
                $"{manual} 工位需处理",
                $"有 {manual} 个工位需要指挥官查看（缺料或未解锁），处理好就能继续闷声赚哈夫币。");
        }

        if (ready > 0)
        {
            return new(
                RatMood.HappyLoot,
                $"{ready} 工位可领取",
                $"特勤处有 {ready} 个工位已经出货！点「开始制造」让鼠鼠一键收菜续造。");
        }

        if (pending > 0)
        {
            return new(
                RatMood.Watching,
                $"{pending} 件待上架",
                $"待上架货架里存着 {pending} 件已领取成品，下轮执行时会自动前往交易行补卖。");
        }

        if (autoLoopEnabled)
        {
            return new(
                RatMood.CozyIdle,
                "待命巡检",
                "自动循环已开启，点「识别当前任务」同步特勤处进度，鼠鼠即可按计划自动值守。");
        }

        return new(
            RatMood.CozyIdle,
            "摸鱼待命中",
            "四台工位安静待命。配好制造计划并开启自动循环，就能 24h 离线稳稳攒哈夫币啦。");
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

    /// <summary>汇总持久化待上架队列，供总览页状态胶囊与「待上架货架」提示卡展示。</summary>
    public static PendingSalesSummary SummarizePendingSales(IReadOnlyList<PendingMarketSale>? items)
    {
        if (items is null || items.Count == 0)
        {
            return new(
                HasItems: false,
                Count: 0,
                BadgeText: "待上架：已清空",
                BannerTitle: "",
                BannerDetail: "");
        }

        var labels = new List<string>(items.Count);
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
            BannerTitle: $"鼠鼠待上架货架（断点续卖 · {count} 件）",
            BannerDetail: $"{preview} —— 已随领取检查点原子落盘，下轮自动前往交易行安全上架，绝不重复出售。");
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
}
