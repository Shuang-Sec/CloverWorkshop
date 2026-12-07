using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using DeltaCrafter.Core.L2;
using DeltaCrafter.Core.L3;
using Serilog;
using Xunit;

namespace DeltaCrafter.Core.Tests;

public class DashboardPresentationTests
{
    [Fact]
    public void SpecOpsGridOrder_matches_in_game_2x2_layout_and_covers_all_facilities()
    {
        Assert.Equal(
            [FacilityKey.TechCenter, FacilityKey.Workbench, FacilityKey.PharmacyLab, FacilityKey.ArmorStation],
            DashboardPresentation.SpecOpsGridOrder);
        Assert.Equal(FacilityKeys.All.Length, DashboardPresentation.SpecOpsGridOrder.Distinct().Count());
    }

    [Theory]
    [InlineData(FacilityKey.TechCenter)]
    [InlineData(FacilityKey.Workbench)]
    [InlineData(FacilityKey.PharmacyLab)]
    [InlineData(FacilityKey.ArmorStation)]
    [InlineData((FacilityKey)999)]
    public void GetFacilityVisualMeta_returns_non_empty_tag_and_glyph_even_for_unknown_key(FacilityKey key)
    {
        var meta = DashboardPresentation.GetFacilityVisualMeta(key);
        Assert.False(string.IsNullOrWhiteSpace(meta.RoleTag));
        Assert.False(string.IsNullOrWhiteSpace(meta.IconGlyph));
    }

    [Fact]
    public void ResolveRatDialogue_handles_all_engine_modes_and_priorities()
    {
        var faultedWithPending = DashboardPresentation.ResolveRatDialogue(
            EngineMode.Faulted, craftingCount: 2, readyCount: 1, needsManualCount: 1,
            pendingSaleCount: 2, autoLoopEnabled: true, autoSellEnabled: true);
        Assert.Equal(RatMood.Alert, faultedWithPending.Mood);
        Assert.Contains("2 件成品", faultedWithPending.BubbleText);

        var runningWithSell = DashboardPresentation.ResolveRatDialogue(
            EngineMode.Running, craftingCount: 1, readyCount: 2, needsManualCount: 0,
            pendingSaleCount: 0, autoLoopEnabled: true, autoSellEnabled: true);
        Assert.Equal(RatMood.Working, runningWithSell.Mood);
        Assert.Contains("交易行", runningWithSell.BubbleText);

        var waitingPending = DashboardPresentation.ResolveRatDialogue(
            EngineMode.WaitingSchedule, craftingCount: 3, readyCount: 1, needsManualCount: 0,
            pendingSaleCount: 2, autoLoopEnabled: true, autoSellEnabled: true);
        Assert.Equal(RatMood.Watching, waitingPending.Mood);
        Assert.Contains("2 件", waitingPending.StatusTag);

        var waitingReady = DashboardPresentation.ResolveRatDialogue(
            EngineMode.WaitingSchedule, craftingCount: 2, readyCount: 1, needsManualCount: 0,
            pendingSaleCount: 0, autoLoopEnabled: true, autoSellEnabled: false);
        Assert.Equal(RatMood.HappyLoot, waitingReady.Mood);

        var waitingCrafting = DashboardPresentation.ResolveRatDialogue(
            EngineMode.WaitingSchedule, craftingCount: 4, readyCount: 0, needsManualCount: 0,
            pendingSaleCount: 0, autoLoopEnabled: true, autoSellEnabled: false);
        Assert.Equal(RatMood.Watching, waitingCrafting.Mood);
        Assert.Contains("4", waitingCrafting.StatusTag);

        var idleManual = DashboardPresentation.ResolveRatDialogue(
            EngineMode.Idle, craftingCount: 0, readyCount: 2, needsManualCount: 1,
            pendingSaleCount: 3, autoLoopEnabled: false, autoSellEnabled: false);
        Assert.Equal(RatMood.Alert, idleManual.Mood);

        var idleReady = DashboardPresentation.ResolveRatDialogue(
            EngineMode.Idle, craftingCount: 0, readyCount: 2, needsManualCount: 0,
            pendingSaleCount: 1, autoLoopEnabled: false, autoSellEnabled: false);
        Assert.Equal(RatMood.HappyLoot, idleReady.Mood);

        var idleCozy = DashboardPresentation.ResolveRatDialogue(
            EngineMode.Idle, craftingCount: 0, readyCount: 0, needsManualCount: 0,
            pendingSaleCount: 0, autoLoopEnabled: false, autoSellEnabled: false);
        Assert.Equal(RatMood.CozyIdle, idleCozy.Mood);
    }

    [Fact]
    public void ResolveRatDialogue_clamps_negative_counts_safely()
    {
        var dialogue = DashboardPresentation.ResolveRatDialogue(
            EngineMode.Idle, craftingCount: -3, readyCount: -2, needsManualCount: -1,
            pendingSaleCount: -5, autoLoopEnabled: true, autoSellEnabled: false);
        Assert.Equal(RatMood.CozyIdle, dialogue.Mood);
        Assert.DoesNotContain("-", dialogue.BubbleText);
        Assert.DoesNotContain("-", dialogue.StatusTag);
    }

    [Fact]
    public void ComputeCountdownProgress_handles_all_phases_and_clock_boundaries()
    {
        var t0 = new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.FromHours(8));

        Assert.Equal(1.0, DashboardPresentation.ComputeCountdownProgress(FacilityPhase.ReadyToCollect, null, null, t0));
        Assert.Equal(0.0, DashboardPresentation.ComputeCountdownProgress(FacilityPhase.Idle, t0, t0.AddHours(2), t0));
        Assert.Equal(0.0, DashboardPresentation.ComputeCountdownProgress(FacilityPhase.Unknown, t0, t0.AddHours(2), t0));
        Assert.Equal(0.0, DashboardPresentation.ComputeCountdownProgress(FacilityPhase.NeedsManual, t0, t0.AddHours(2), t0));
        Assert.Equal(0.0, DashboardPresentation.ComputeCountdownProgress(FacilityPhase.Crafting, t0, null, t0));

        // 刚观察即启动：保底 0.08 防止不可见空条
        Assert.Equal(0.08, DashboardPresentation.ComputeCountdownProgress(
            FacilityPhase.Crafting, t0, t0.AddHours(4), t0), precision: 4);

        // 过半精确 0.5
        Assert.Equal(0.5, DashboardPresentation.ComputeCountdownProgress(
            FacilityPhase.Crafting, t0, t0.AddHours(4), t0.AddHours(2)), precision: 4);

        // 临近完工封顶 0.98
        Assert.Equal(0.98, DashboardPresentation.ComputeCountdownProgress(
            FacilityPhase.Crafting, t0, t0.AddHours(4), t0.AddHours(4).AddSeconds(-1)), precision: 4);

        // 倒计时已到期归零：1.0
        Assert.Equal(1.0, DashboardPresentation.ComputeCountdownProgress(
            FacilityPhase.Crafting, t0, t0.AddHours(4), t0.AddHours(4)));
        Assert.Equal(1.0, DashboardPresentation.ComputeCountdownProgress(
            FacilityPhase.Crafting, t0, t0.AddHours(4), t0.AddHours(5)));

        // 无观察时间或时钟倒退时回退 8h 参考窗口，绝不抛异常或返回 NaN
        double fallback = DashboardPresentation.ComputeCountdownProgress(
            FacilityPhase.Crafting, observedAt: null, readyAt: t0.AddHours(4), now: t0);
        Assert.Equal(0.5, fallback, precision: 4);

        double skewed = DashboardPresentation.ComputeCountdownProgress(
            FacilityPhase.Crafting, observedAt: t0.AddHours(2), readyAt: t0.AddHours(4), now: t0);
        Assert.InRange(skewed, 0.08, 0.98);
    }

    [Fact]
    public void SummarizePendingSales_handles_empty_corrupt_and_multi_item_truncation()
    {
        var empty = DashboardPresentation.SummarizePendingSales(null);
        Assert.False(empty.HasItems);
        Assert.Equal(0, empty.Count);
        Assert.Equal("待上架：已清空", empty.BadgeText);

        var onlyCorrupt = DashboardPresentation.SummarizePendingSales(
        [
            null!,
            new PendingMarketSale { DisplayName = "  ", MatchName = "" },
        ]);
        Assert.False(onlyCorrupt.HasItems);

        var items = new List<PendingMarketSale>
        {
            new() { Id = "1", Facility = FacilityKey.Workbench, DisplayName = "4.6×30mm AP SX", DesiredQuantity = 150 },
            new() { Id = "2", Facility = FacilityKey.ArmorStation, DisplayName = "", MatchName = "重型突击背心", DesiredQuantity = 1 },
            new() { Id = "3", Facility = FacilityKey.TechCenter, DisplayName = "LA-3C绿色激光镭指", DesiredQuantity = 0 },
            new() { Id = "4", Facility = FacilityKey.PharmacyLab, DisplayName = "战地医疗箱", DesiredQuantity = 1000 },
        };
        var summary = DashboardPresentation.SummarizePendingSales(items);
        Assert.True(summary.HasItems);
        Assert.Equal(4, summary.Count);
        Assert.Equal("待上架：4 件", summary.BadgeText);
        Assert.Contains("4.6×30mm AP SX ×150", summary.BannerDetail);
        Assert.Contains("重型突击背心 ×1", summary.BannerDetail);
        Assert.Contains("LA-3C绿色激光镭指", summary.BannerDetail);
        Assert.DoesNotContain("×0", summary.BannerDetail);
        Assert.DoesNotContain("×1000", summary.BannerDetail);
        Assert.Contains("等 4 件", summary.BannerDetail);
    }

    [Theory]
    [InlineData(false, CraftMode.Custom, true, true, "计划已停用")]
    [InlineData(true, CraftMode.Custom, true, false, "自定义")]
    [InlineData(true, CraftMode.HourlyProfit, true, false, "时利润榜")]
    [InlineData(true, CraftMode.TotalProfit, false, false, "总利润榜")]
    [InlineData(true, CraftMode.HourlyProfit, true, true, "时利润榜 · 自动上架")]
    [InlineData(true, CraftMode.TotalProfit, false, true, "总利润榜 · 留仓自用")]
    [InlineData(true, CraftMode.Custom, true, true, "自定义 · 自动上架")]
    public void DescribeFacilityPlanTag_covers_mode_and_autosell_matrix(
        bool enabled, CraftMode mode, bool facilityAutoSell, bool globalAutoSell, string expected)
    {
        var plan = new FacilityPlan
        {
            Key = FacilityKey.Workbench,
            Enabled = enabled,
            Mode = mode,
            AutoSell = facilityAutoSell,
        };
        Assert.Equal(expected, DashboardPresentation.DescribeFacilityPlanTag(plan, globalAutoSell));
        Assert.Equal("计划已停用", DashboardPresentation.DescribeFacilityPlanTag(null, globalAutoSell));
    }

    [Theory]
    [InlineData("工作台 已上架 4.6x30mm AP SX", "12:30:05", "信息", "", true)]
    [InlineData("工作台 已上架 4.6x30mm AP SX", "12:30:05", "信息", "   ", true)]
    [InlineData("工作台 已上架 4.6x30mm AP SX", "12:30:05", "信息", "ap sx", true)]
    [InlineData("工作台 已上架 4.6x30mm AP SX", "12:30:05", "信息", "工作台 12:30", true)]
    [InlineData("工作台 已上架 4.6x30mm AP SX", "12:30:05", "信息", "工作台 制药台", false)]
    [InlineData(null, null, "错误", "错误", true)]
    [InlineData(null, null, null, "关键词", false)]
    public void MatchesLogSearch_supports_multi_token_case_insensitive_search(
        string? message, string? time, string? level, string? keyword, bool expected)
    {
        Assert.Equal(expected, DashboardPresentation.MatchesLogSearch(message, time, level, keyword));
    }

    [Fact]
    public void Coordinator_PendingSalesSnapshot_returns_defensive_normalized_copy_and_survives_corrupt_entries()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"DeltaCrafter-ui-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string statePath = Path.Combine(tempDir, "state.json");
            var store = new JsonStoreBrick();
            var seed = ScheduleState.CreateDefault();
            seed.PendingSales =
            [
                null!,
                new PendingMarketSale
                {
                    Id = "sale-1",
                    Facility = FacilityKey.TechCenter,
                    DisplayName = "视点3倍喵准镜",
                    MatchName = "视点3倍瞄准镜",
                    DesiredQuantity = 2,
                },
                new PendingMarketSale
                {
                    Id = "sale-bad-enum",
                    Facility = (FacilityKey)99,
                    DisplayName = "未知工位测试品",
                },
            ];
            store.Save(statePath, seed);

            using var log = new LoggerConfiguration().CreateLogger();
            var clock = new FixedClock(new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.FromHours(8)));
            var engine = new ScheduleEngine(store, statePath, clock, log);
            var catalog = new FakeCatalogLookup((key, raw) =>
                key == FacilityKey.TechCenter && raw.Contains("视点3倍") ? "视点3倍瞄准镜" : null);

            using var coordinator = new AutomationCoordinator(
                launch: null!, nav: null!, collect: null!, craft: null!, abort: null!, scan: null!,
                catalogSink: null!, catalogLookup: catalog, windowGuard: null!, shutdown: null!,
                engine: engine, probe: null!, windowBrick: null!, sleepGuard: null!,
                settings: () => new AppSettings(), plan: CraftPlanConfig.CreateDefault,
                notifier: null!, clock: clock, log: log, marketSell: null);

            var snap = coordinator.PendingSalesSnapshot();
            Assert.Equal(2, snap.Count);
            Assert.Equal("视点3倍瞄准镜", snap[0].DisplayName);
            Assert.Equal(2, snap[0].DesiredQuantity);
            Assert.Equal("未知工位测试品", snap[1].DisplayName);

            // 验证防御拷贝：外部篡改快照不会污染引擎状态
            snap[0].DisplayName = "被篡改";
            var snap2 = coordinator.PendingSalesSnapshot();
            Assert.Equal("视点3倍瞄准镜", snap2[0].DisplayName);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void AppDataBrick_supports_optional_isolated_data_dir_without_breaking_default_profile()
    {
        var defaultPaths = new AppDataBrick();
        Assert.Equal("DeltaCrafterFixed", Path.GetFileName(defaultPaths.Root));
        Assert.Equal(AppDataBrick.DefaultSingleInstanceKey, AppDataBrick.ResolveSingleInstanceKey(null));
        Assert.Equal(AppDataBrick.DefaultSingleInstanceKey, AppDataBrick.ResolveSingleInstanceKey("  "));

        string custom = Path.Combine(Path.GetTempPath(), "deltarat-sandbox-test");
        Assert.Equal(Path.GetFullPath(custom), AppDataBrick.ParseDataDirArg(["--data-dir", custom]));
        Assert.Equal(Path.GetFullPath(custom), AppDataBrick.ParseDataDirArg([$"--data-dir={custom}"]));
        Assert.Equal(Path.GetFullPath(custom), AppDataBrick.ParseDataDirArg([$"--data-dir=\"{custom}\""]));
        Assert.Null(AppDataBrick.ParseDataDirArg(["--data-dir"]));
        Assert.Null(AppDataBrick.ParseDataDirArg(["--data-dir", "--minimized"]));
        Assert.Null(AppDataBrick.ParseDataDirArg(["--minimized"]));
        Assert.Throws<ArgumentException>(() => AppDataBrick.ParseDataDirArg(["--data-dir", "bad|path"]));
        Assert.Throws<ArgumentException>(() => AppDataBrick.ParseDataDirArg(["--data-dir=\"\""]));

        var isolated = new AppDataBrick(custom);
        Assert.Equal(Path.GetFullPath(custom), isolated.Root);
        string key1 = AppDataBrick.ResolveSingleInstanceKey(custom);
        string key2 = AppDataBrick.ResolveSingleInstanceKey(custom + Path.DirectorySeparatorChar);
        Assert.NotEqual(AppDataBrick.DefaultSingleInstanceKey, key1);
        Assert.Equal(key1, key2);
    }

    [Theory]
    [InlineData(1180, 780, 96u, 2560, 1400, 1180, 780)]
    [InlineData(1180, 780, 96u, 1920, 1040, 1180, 780)]
    [InlineData(1180, 780, 120u, 1920, 1030, 1475, 975)]
    [InlineData(1180, 780, 144u, 1920, 1020, 1770, 988)]
    [InlineData(1180, 780, 144u, 2560, 1380, 1770, 1170)]
    [InlineData(1180, 780, 96u, 1280, 680, 1180, 648)]
    [InlineData(1180, 780, 0u, 2560, 1400, 1180, 780)]
    public void ComputeInitialWindowPhysicalSize_scales_by_dpi_and_clamps_to_work_area(
        int logicalW, int logicalH, uint dpi, int workW, int workH, int expectedW, int expectedH)
    {
        var (w, h) = DashboardPresentation.ComputeInitialWindowPhysicalSize(logicalW, logicalH, dpi, workW, workH);
        Assert.Equal(expectedW, w);
        Assert.Equal(expectedH, h);
    }

    [Theory]
    [InlineData(0, 0, "共 0 条")]
    [InlineData(12, 12, "共 12 条")]
    [InlineData(0, 18, "显示 0 / 18 条")]
    [InlineData(5, 18, "显示 5 / 18 条")]
    [InlineData(25, 18, "共 18 条")]
    [InlineData(-2, 10, "显示 0 / 10 条")]
    public void FormatLogCountText_formats_visible_and_total_safely(int visible, int total, string expected)
    {
        Assert.Equal(expected, DashboardPresentation.FormatLogCountText(visible, total));
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset Now { get; } = now;
    }

    private sealed class FakeCatalogLookup(Func<FacilityKey, string, string?> resolver) : ICatalogLookup
    {
        public string? ResolveDisplayName(FacilityKey key, string ocrName) => resolver(key, ocrName);
    }
}
