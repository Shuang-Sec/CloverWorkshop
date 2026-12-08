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

    [Theory]
    [InlineData(FacilityKey.TechCenter, "TECH-01")]
    [InlineData(FacilityKey.Workbench, "WORK-02")]
    [InlineData(FacilityKey.PharmacyLab, "PHARM-03")]
    [InlineData(FacilityKey.ArmorStation, "ARMOR-04")]
    [InlineData((FacilityKey)999, "SITE-00")]
    public void GetFacilityStationCode_returns_stable_tactical_codes(FacilityKey key, string expected)
    {
        Assert.Equal(expected, DashboardPresentation.GetFacilityStationCode(key));
    }

    [Fact]
    public void RatRadioDispatches_wrap_negative_and_large_indices_without_error()
    {
        var all = DashboardPresentation.GetRatRadioDispatches();
        Assert.True(all.Count >= 8);
        Assert.All(all, d =>
        {
            Assert.False(string.IsNullOrWhiteSpace(d.Tag));
            Assert.False(string.IsNullOrWhiteSpace(d.Text));
        });
        Assert.Equal(all[0], DashboardPresentation.GetRatRadioDispatch(0));
        Assert.Equal(all[0], DashboardPresentation.GetRatRadioDispatch(all.Count));
        Assert.Equal(all[^1], DashboardPresentation.GetRatRadioDispatch(-1));
        Assert.Equal(all[^2], DashboardPresentation.GetRatRadioDispatch(-2 - all.Count));
    }

    [Theory]
    [InlineData(EngineMode.Idle)]
    [InlineData(EngineMode.WaitingSchedule)]
    [InlineData(EngineMode.Running)]
    [InlineData(EngineMode.Faulted)]
    public void ResolveRatDialogue_supports_concise_tactical_tone_and_never_emits_negative_sign(EngineMode mode)
    {
        var d = DashboardPresentation.ResolveRatDialogue(
            mode, craftingCount: -1, readyCount: -2, needsManualCount: -3,
            pendingSaleCount: -4, autoLoopEnabled: true, autoSellEnabled: true, CopyTone.ConciseTactical);
        Assert.False(string.IsNullOrWhiteSpace(d.StatusTag));
        Assert.False(string.IsNullOrWhiteSpace(d.BubbleText));
        Assert.DoesNotContain("-", d.StatusTag);
        Assert.DoesNotContain("-", d.BubbleText);
    }

    [Fact]
    public void ResolveRatDoctrine_classifies_all_playstyles_accurately()
    {
        Assert.Equal("STANDBY", DashboardPresentation.ResolveRatDoctrine(null, false, false, 0).Code);

        var standby = CraftPlanConfig.CreateDefault();
        foreach (var f in standby.Facilities) f.Enabled = false;
        Assert.Equal("STANDBY", DashboardPresentation.ResolveRatDoctrine(standby, true, true, 1).Code);

        // 全部自留（关闭全局上架）→ 卡战备 · 自给流
        var selfSupply = CraftPlanConfig.CreateDefault();
        foreach (var f in selfSupply.Facilities) { f.Enabled = true; f.AutoSell = true; }
        var dSelf = DashboardPresentation.ResolveRatDoctrine(selfSupply, true, autoSellEnabled: false, 0);
        Assert.Equal("SELF-SUPPLY", dSelf.Code);
        Assert.Equal(4, dSelf.SelfKeepCount);
        Assert.Equal(0, dSelf.AutoSellCount);

        // 卖 3 留 1（制药台自留）→ 哈基蜂 · 均衡流
        var balanced = CraftPlanConfig.CreateDefault();
        foreach (var f in balanced.Facilities) { f.Enabled = true; f.AutoSell = f.Key != FacilityKey.PharmacyLab; }
        var dBal = DashboardPresentation.ResolveRatDoctrine(balanced, true, autoSellEnabled: true, 1);
        Assert.Equal("BALANCED", dBal.Code);
        Assert.Equal(3, dBal.AutoSellCount);
        Assert.Equal(1, dBal.SelfKeepCount);

        // 全部利润榜 + 上架 + 降 0/1 档 → 囤囤鼠 · 印钞流
        var tycoon = CraftPlanConfig.CreateDefault();
        foreach (var f in tycoon.Facilities) { f.Enabled = true; f.Mode = CraftMode.HourlyProfit; f.AutoSell = true; }
        Assert.Equal("TYCOON-RAT", DashboardPresentation.ResolveRatDoctrine(tycoon, true, true, 1).Code);

        // 全部上架 + 压 2–3 档 → 跑刀鼠 · 速出回血
        Assert.Equal("FAST-EXTRACT", DashboardPresentation.ResolveRatDoctrine(tycoon, true, true, 2).Code);
        Assert.Equal("FAST-EXTRACT", DashboardPresentation.ResolveRatDoctrine(tycoon, false, true, 9).Code);

        // 自定义 + 全部上架 + 降 0 档 → 倒爷鼠 · 定向出货
        var specialist = CraftPlanConfig.CreateDefault();
        foreach (var f in specialist.Facilities) { f.Enabled = true; f.Mode = CraftMode.Custom; f.AutoSell = true; }
        Assert.Equal("SPECIALIST", DashboardPresentation.ResolveRatDoctrine(specialist, true, true, 0).Code);
    }

    [Theory]
    [InlineData(28156.4, true, false, "+28,156/h")]
    [InlineData(142800.0, false, false, "+142,800")]
    [InlineData(28240.0, true, true, "+28.2k/h")]
    [InlineData(1250000.0, false, true, "+1.25M")]
    [InlineData(0.0, true, false, "0/h")]
    [InlineData(-4500.0, false, false, "-4,500")]
    [InlineData(double.NaN, true, false, "—")]
    [InlineData(double.PositiveInfinity, false, true, "—")]
    public void FormatHavocCoins_handles_normal_compact_and_non_finite_values(
        double amount, bool perHour, bool compact, string expected)
    {
        Assert.Equal(expected, DashboardPresentation.FormatHavocCoins(amount, perHour, compact));
    }

    [Fact]
    public void SummarizeSafeBoxOccupancy_and_chips_handle_boundaries()
    {
        Assert.Equal(9, DashboardPresentation.SummarizeSafeBoxOccupancy(-3).Length);
        Assert.All(DashboardPresentation.SummarizeSafeBoxOccupancy(-3), s => Assert.False(s));
        Assert.Equal(3, DashboardPresentation.SummarizeSafeBoxOccupancy(3).Count(s => s));
        Assert.All(DashboardPresentation.SummarizeSafeBoxOccupancy(99), s => Assert.True(s));

        Assert.Empty(DashboardPresentation.SummarizePendingSaleChips(null));
        var sales = new List<PendingMarketSale>
        {
            new() { DisplayName = "物品A", DesiredQuantity = 150 },
            new() { DisplayName = "物品B", DesiredQuantity = 1 },
            new() { DisplayName = "物品C", DesiredQuantity = 4 },
            new() { DisplayName = " ", MatchName = "" },
        };
        var chips = DashboardPresentation.SummarizePendingSaleChips(sales, maxVisible: 2);
        Assert.Equal(["物品A ×150", "物品B ×1", "+1 件"], chips);
    }

    [Fact]
    public void ProfitHint_board_rows_and_telemetry_work_with_and_without_snapshot()
    {
        var plan = CraftPlanConfig.CreateDefault();
        plan.For(FacilityKey.TechCenter).Enabled = true;
        plan.For(FacilityKey.TechCenter).Mode = CraftMode.HourlyProfit;
        plan.For(FacilityKey.Workbench).Enabled = true;
        plan.For(FacilityKey.Workbench).Mode = CraftMode.TotalProfit;
        plan.For(FacilityKey.PharmacyLab).Enabled = true;
        plan.For(FacilityKey.PharmacyLab).Mode = CraftMode.Custom;
        plan.For(FacilityKey.PharmacyLab).SetCustomSelection("战地医疗箱", "战地医疗箱");
        plan.For(FacilityKey.ArmorStation).Enabled = false;

        // 无行情快照：绝不虚构
        Assert.Empty(DashboardPresentation.BuildProfitBoardRows(null, plan));
        Assert.False(DashboardPresentation.ResolveFacilityProfitHint(FacilityKey.TechCenter, plan.For(FacilityKey.TechCenter), null).HasHint);
        var noSnapKpi = DashboardPresentation.ComputeTelemetryMetrics(null, plan, null, pendingSaleCount: -1);
        Assert.Equal("0 / 4", noSnapKpi.ActiveStationsText);
        Assert.Equal("0 / 9", noSnapKpi.SafeBoxText);
        Assert.False(noSnapKpi.HasHourlyEstimate);
        Assert.Equal("—", noSnapKpi.EstimatedHourlyText);

        var t0 = new DateTimeOffset(2026, 12, 7, 16, 0, 0, TimeSpan.FromHours(8));
        var snapshot = new ProfitMarketSnapshot(
            new ProfitRecommendationSet(
                TotalProfitRecommendations:
                [
                    new(FacilityKey.TechCenter, "LA-3C绿色激光镭指", 118000),
                    new(FacilityKey.Workbench, "4.6×30mm AP SX", 245000),
                    new(FacilityKey.PharmacyLab, "战地医疗箱", 86000),
                    new(FacilityKey.ArmorStation, "重型突击背心", 198000),
                ],
                HourlyProfitRecommendations:
                [
                    new(FacilityKey.TechCenter, "LA-3C绿色激光镭指", 24200),
                    new(FacilityKey.Workbench, "7.62×39mm AP", 31500),
                    new(FacilityKey.PharmacyLab, "战地医疗箱", 18400),
                    new(FacilityKey.ArmorStation, "H09 防暴头盔", 28156),
                ]),
            MarketUpdatedAt: t0.AddMinutes(-15),
            FetchedAt: t0,
            SourceHost: "market.example.test");

        var rows = DashboardPresentation.BuildProfitBoardRows(snapshot, plan);
        Assert.Equal(4, rows.Count);
        Assert.Equal("TECH-01", rows[0].StationCode);
        Assert.Equal("+24,200/h", rows[0].HourlyProfitText);
        Assert.Equal("+245,000", rows[1].TotalProfitText);

        var techHint = DashboardPresentation.ResolveFacilityProfitHint(FacilityKey.TechCenter, plan.For(FacilityKey.TechCenter), snapshot);
        Assert.True(techHint.HasHint);
        Assert.Contains("+24,200/h", techHint.ProfitText);

        var workHint = DashboardPresentation.ResolveFacilityProfitHint(FacilityKey.Workbench, plan.For(FacilityKey.Workbench), snapshot);
        Assert.True(workHint.HasHint);
        Assert.Contains("+245,000", workHint.ProfitText);

        // 自定义模式恰好命中榜首时显示参考利润
        var pharmaHint = DashboardPresentation.ResolveFacilityProfitHint(FacilityKey.PharmacyLab, plan.For(FacilityKey.PharmacyLab), snapshot);
        Assert.True(pharmaHint.HasHint);
        Assert.Equal("榜首参考", pharmaHint.ModeLabel);

        var runtimes = new List<FacilityRuntime>
        {
            new() { Key = FacilityKey.TechCenter, Phase = FacilityPhase.Crafting, ItemName = "LA-3C绿色激光镭指" },
            new() { Key = FacilityKey.Workbench, Phase = FacilityPhase.ReadyToCollect, ItemName = "4.6×30mm AP SX" },
            new() { Key = FacilityKey.PharmacyLab, Phase = FacilityPhase.Crafting, ItemName = "战地医疗箱" },
            new() { Key = FacilityKey.ArmorStation, Phase = FacilityPhase.NeedsManual, ManualReason = "缺料" },
        };
        var kpi = DashboardPresentation.ComputeTelemetryMetrics(runtimes, plan, snapshot, pendingSaleCount: 2);
        Assert.Equal("3 / 4", kpi.ActiveStationsText);
        Assert.Equal("1 工位", kpi.ReadyCountText);
        Assert.True(kpi.HasReady);
        Assert.Equal("2 / 9", kpi.SafeBoxText);
        Assert.True(kpi.HasPending);
        Assert.True(kpi.HasHourlyEstimate);
        // TechCenter (24,200) + PharmacyLab 命中榜首 (18,400) = 42,600/h（ArmorStation 已停用不计入）
        Assert.Equal("+42,600/h", kpi.EstimatedHourlyText);
    }

    [Theory]
    [InlineData("", "上架", "上架")]
    [InlineData("上架", "上架", "")]
    [InlineData("工作台 上架", "上架", "工作台")]
    [InlineData("工作台", "OCR", "工作台 OCR")]
    [InlineData("工作台 ocr", "OCR", "工作台")]
    [InlineData("  工作台  ", "  ", "工作台")]
    public void ToggleLogSearchToken_adds_and_removes_tokens_case_insensitively(
        string current, string token, string expected)
    {
        Assert.Equal(expected, DashboardPresentation.ToggleLogSearchToken(current, token));
    }

    [Theory]
    [InlineData(FacilityPhase.ReadyToCollect, 0.5, "100%")]
    [InlineData(FacilityPhase.Crafting, 0.676, "68%")]
    [InlineData(FacilityPhase.Crafting, double.NaN, "")]
    [InlineData(FacilityPhase.Idle, 0.5, "")]
    public void FormatProgressPercent_formats_safely(FacilityPhase phase, double value, string expected)
    {
        Assert.Equal(expected, DashboardPresentation.FormatProgressPercent(phase, value));
    }

    [Fact]
    public void AppSettings_legacy_json_without_copyTone_defaults_to_RatRadio()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"DeltaCrafter-settings-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        try
        {
            string path = Path.Combine(tempDir, "settings.json");
            File.WriteAllText(path, """{"gamePath":"","autoLoopEnabled":false,"theme":2}""");
            var loaded = new JsonStoreBrick().Load<AppSettings>(path);
            Assert.Equal(ThemeChoice.Dark, loaded.Theme);
            Assert.Equal(CopyTone.RatRadio, loaded.CopyTone);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ResolveFacilityProfitHint_never_misattributes_other_item_profit_to_running_item()
    {
        var plan = CraftPlanConfig.CreateDefault();
        plan.For(FacilityKey.Workbench).Enabled = true;
        plan.For(FacilityKey.Workbench).Mode = CraftMode.HourlyProfit;

        var t0 = new DateTimeOffset(2026, 12, 7, 16, 0, 0, TimeSpan.FromHours(8));
        var snapshot = new ProfitMarketSnapshot(
            new ProfitRecommendationSet(
                TotalProfitRecommendations:
                [
                    new(FacilityKey.TechCenter, "LA-3C绿色激光镭指", 118000),
                    new(FacilityKey.Workbench, "4.6×30mm AP SX", 245000),
                    new(FacilityKey.PharmacyLab, "战地医疗箱", 86000),
                    new(FacilityKey.ArmorStation, "重型突击背心", 198000),
                ],
                HourlyProfitRecommendations:
                [
                    new(FacilityKey.TechCenter, "LA-3C绿色激光镭指", 24200),
                    new(FacilityKey.Workbench, "7.62×39mm AP", 31500),
                    new(FacilityKey.PharmacyLab, "战地医疗箱", 18400),
                    new(FacilityKey.ArmorStation, "H09 防暴头盔", 28156),
                ]),
            MarketUpdatedAt: t0.AddMinutes(-15),
            FetchedAt: t0,
            SourceHost: "market.example.test");

        // 计划页（无 runningItemName）显示配置的时利润榜首
        var planHint = DashboardPresentation.ResolveFacilityProfitHint(
            FacilityKey.Workbench, plan.For(FacilityKey.Workbench), snapshot);
        Assert.True(planHint.HasHint);
        Assert.Equal("7.62×39mm AP", planHint.ReferenceItemName);

        // 总览页正在制造完全不同的手动/旧轮物品（不在榜首）：绝不把 7.62×39mm AP 的利润挂在它名下
        var differentRunning = DashboardPresentation.ResolveFacilityProfitHint(
            FacilityKey.Workbench, plan.For(FacilityKey.Workbench), snapshot, runningItemName: "5.56×45mm M995");
        Assert.False(differentRunning.HasHint);

        // 总览页正在制造总利润榜首 4.6×30mm AP SX：匹配到其真实总利润而非 7.62×39mm AP 的时利润
        var matchedTotalRunning = DashboardPresentation.ResolveFacilityProfitHint(
            FacilityKey.Workbench, plan.For(FacilityKey.Workbench), snapshot, runningItemName: "4.6×30mm AP SX");
        Assert.True(matchedTotalRunning.HasHint);
        Assert.Equal("4.6×30mm AP SX", matchedTotalRunning.ReferenceItemName);
        Assert.Contains("+245,000", matchedTotalRunning.ProfitText);
    }

    [Fact]
    public void ComputeTelemetryMetrics_excludes_needs_manual_and_mismatched_running_items_and_reports_combined_subtext()
    {
        var plan = CraftPlanConfig.CreateDefault();
        foreach (var f in plan.Facilities)
        {
            f.Enabled = true;
            f.Mode = CraftMode.HourlyProfit;
        }

        var t0 = new DateTimeOffset(2026, 12, 7, 16, 0, 0, TimeSpan.FromHours(8));
        var snapshot = new ProfitMarketSnapshot(
            new ProfitRecommendationSet(
                TotalProfitRecommendations:
                [
                    new(FacilityKey.TechCenter, "LA-3C绿色激光镭指", 118000),
                    new(FacilityKey.Workbench, "4.6×30mm AP SX", 245000),
                    new(FacilityKey.PharmacyLab, "战地医疗箱", 86000),
                    new(FacilityKey.ArmorStation, "重型突击背心", 198000),
                ],
                HourlyProfitRecommendations:
                [
                    new(FacilityKey.TechCenter, "LA-3C绿色激光镭指", 24000),
                    new(FacilityKey.Workbench, "7.62×39mm AP", 31000),
                    new(FacilityKey.PharmacyLab, "战地医疗箱", 18000),
                    new(FacilityKey.ArmorStation, "H09 防暴头盔", 28000),
                ]),
            MarketUpdatedAt: t0.AddMinutes(-15),
            FetchedAt: t0,
            SourceHost: "market.example.test");

        var runtimes = new List<FacilityRuntime>
        {
            new() { Key = FacilityKey.TechCenter, Phase = FacilityPhase.Crafting, ItemName = "LA-3C绿色激光镭指" }, // 命中 24000
            new() { Key = FacilityKey.Workbench, Phase = FacilityPhase.ReadyToCollect, ItemName = "5.56×45mm M995" }, // 实际非榜首，不计入 31000
            new() { Key = FacilityKey.PharmacyLab, Phase = FacilityPhase.NeedsManual, ManualReason = "缺料" }, // 受阻，不计入 18000
            new() { Key = FacilityKey.ArmorStation, Phase = FacilityPhase.Idle }, // 空闲按计划预估计入 28000
        };

        var kpi = DashboardPresentation.ComputeTelemetryMetrics(runtimes, plan, snapshot, pendingSaleCount: 0);
        Assert.Equal("2 / 4", kpi.ActiveStationsText);
        Assert.Equal("1 在制 · 1 待领 · 1 需人工", kpi.ActiveStationsSubtext);
        Assert.Equal("+52,000/h", kpi.EstimatedHourlyText);

        // 全部空闲时应明确标注「计划预估」而非在制产出
        var allIdle = FacilityKeys.All.Select(k => new FacilityRuntime { Key = k, Phase = FacilityPhase.Idle }).ToList();
        var idleKpi = DashboardPresentation.ComputeTelemetryMetrics(allIdle, plan, snapshot, pendingSaleCount: 0);
        Assert.Equal("0 / 4", idleKpi.ActiveStationsText);
        Assert.Contains("计划预估", idleKpi.EstimatedHourlySubtext);
    }

    [Fact]
    public void FormatBatchQuantityBadge_guards_phase_bounds_and_mismatched_manual_item()
    {
        Assert.Equal("", DashboardPresentation.FormatBatchQuantityBadge(null));
        Assert.Equal("×150", DashboardPresentation.FormatBatchQuantityBadge(new FacilityRuntime
        {
            Phase = FacilityPhase.Crafting,
            ItemName = "4.6×30mm AP SX",
            LastAssistantCraftedItem = "4.6x30mm AP SX",
            LastAssistantCraftedQuantity = 150,
        }));
        // 玩家手动换了其他物品：禁止残留上一轮助手的 ×150
        Assert.Equal("", DashboardPresentation.FormatBatchQuantityBadge(new FacilityRuntime
        {
            Phase = FacilityPhase.Crafting,
            ItemName = "5.56×45mm M995",
            LastAssistantCraftedItem = "4.6×30mm AP SX",
            LastAssistantCraftedQuantity = 150,
        }));
        Assert.Equal("", DashboardPresentation.FormatBatchQuantityBadge(new FacilityRuntime
        {
            Phase = FacilityPhase.Idle,
            ItemName = "4.6×30mm AP SX",
            LastAssistantCraftedQuantity = 150,
        }));
        Assert.Equal("", DashboardPresentation.FormatBatchQuantityBadge(new FacilityRuntime
        {
            Phase = FacilityPhase.ReadyToCollect,
            ItemName = "重型突击背心",
            LastAssistantCraftedQuantity = 1,
        }));
    }

    [Theory]
    [InlineData("", "上架", false)]
    [InlineData("上架", "上架", true)]
    [InlineData("工作台 ocr 上架", "OCR", true)]
    [InlineData("自动上架", "上架", false)]
    [InlineData("工作台 上架", "  ", false)]
    public void HasLogSearchToken_matches_whole_tokens_case_insensitively(
        string query, string token, bool expected)
    {
        Assert.Equal(expected, DashboardPresentation.HasLogSearchToken(query, token));
    }

    [Fact]
    public void ProfitBoardRow_exposes_active_mode_flags_and_labels()
    {
        var rowHourly = new ProfitBoardRow(FacilityKey.TechCenter, "TECH-01", "技术中心",
            "LA-3C", "+24,000/h", "LA-3C", "+120,000", CraftMode.HourlyProfit, IsEnabled: true);
        Assert.True(rowHourly.IsHourlyActive);
        Assert.False(rowHourly.IsTotalActive);
        Assert.Equal("生效 · 时利", rowHourly.ActiveModeTag);

        var rowTotal = rowHourly with { ActiveMode = CraftMode.TotalProfit };
        Assert.False(rowTotal.IsHourlyActive);
        Assert.True(rowTotal.IsTotalActive);
        Assert.Equal("生效 · 总利", rowTotal.ActiveModeTag);

        var rowDisabled = rowHourly with { IsEnabled = false };
        Assert.False(rowDisabled.IsHourlyActive);
        Assert.False(rowDisabled.IsTotalActive);
        Assert.Equal("已停用", rowDisabled.ActiveModeTag);
    }

    [Theory]
    [InlineData(EngineMode.Idle, 0, 0, 0, 0, false, false)]
    [InlineData(EngineMode.Idle, 0, 1, 0, 0, true, true)]
    [InlineData(EngineMode.WaitingSchedule, 3, 0, 0, 0, true, false)]
    [InlineData(EngineMode.WaitingSchedule, 1, 0, 0, 2, true, true)]
    [InlineData(EngineMode.Running, 2, 0, 0, 0, true, true)]
    [InlineData(EngineMode.Running, 2, 0, 0, 0, true, false)]
    [InlineData(EngineMode.Faulted, 0, 0, 1, 1, true, true)]
    public void ResolveRatDialogue_uses_clover_companion_copy_without_cipher_or_nvg_jargon(
        EngineMode mode, int crafting, int ready, int manual, int pending, bool autoLoop, bool autoSell)
    {
        var d = DashboardPresentation.ResolveRatDialogue(mode, crafting, ready, manual, pending, autoLoop, autoSell);
        Assert.Contains("四叶", d.BubbleText);
        Assert.DoesNotContain("暗号", d.BubbleText);
        Assert.DoesNotContain("夜视仪", d.BubbleText);
        Assert.DoesNotContain("-", d.StatusTag);
        Assert.DoesNotContain("-", d.BubbleText);
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("单行正常日志", "单行正常日志")]
    [InlineData("托盘回退。 | 尚未实现\r\n\r\nSetShownInSwitchers failed.", "托盘回退。 | 尚未实现 SetShownInSwitchers failed.")]
    [InlineData("Line1\nLine2\r\n  Line3\r\n", "Line1 Line2 Line3")]
    [InlineData("\r\n\nLeadingNewlines", "LeadingNewlines")]
    public void SanitizeSingleLineLog_collapses_embedded_newlines_cleanly(string? raw, string expected)
    {
        Assert.Equal(expected, DashboardPresentation.SanitizeSingleLineLog(raw));
    }

    [Fact]
    public void ComputeTrayIconGuid_is_deterministic_case_insensitive_and_isolated_by_path_and_data_dir()
    {
        var g1 = DashboardPresentation.ComputeTrayIconGuid(
            @"C:\Apps\DeltaCrafter-0.5.0-fix.2\DeltaCrafter.Fixed.exe",
            @"C:\Users\demo\AppData\Local\DeltaCrafterFixed");
        var g2 = DashboardPresentation.ComputeTrayIconGuid(
            @"c:\apps\deltacrafter-0.5.0-fix.2\deltacrafter.fixed.exe",
            @"C:\Users\demo\AppData\Local\DeltaCrafterFixed\");
        var gOtherVersion = DashboardPresentation.ComputeTrayIconGuid(
            @"C:\Apps\DeltaCrafter-0.5.0-fix.1\DeltaCrafter.Fixed.exe",
            @"C:\Users\demo\AppData\Local\DeltaCrafterFixed");
        var gSandbox = DashboardPresentation.ComputeTrayIconGuid(
            @"C:\Apps\DeltaCrafter-0.5.0-fix.2\DeltaCrafter.Fixed.exe",
            @"C:\Temp\sandbox-profile");

        Assert.NotEqual(Guid.Empty, g1);
        Assert.Equal(g1, g2);
        Assert.NotEqual(g1, gOtherVersion);
        Assert.NotEqual(g1, gSandbox);
        Assert.NotEqual(gOtherVersion, gSandbox);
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
