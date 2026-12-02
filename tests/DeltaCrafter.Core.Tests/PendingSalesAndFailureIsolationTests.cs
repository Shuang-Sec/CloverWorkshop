using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using DeltaCrafter.Core.L2;
using DeltaCrafter.Core.L3;
using Serilog;
using Xunit;

namespace DeltaCrafter.Core.Tests;

/// <summary>
/// 端到端验证：
/// 1) 待上架队列持久化到 state.json（断点续卖、原子领取检查点、跨重启续卖、逐项即时核销、保留/过期/关停清理）；
/// 2) 单设施开工失败隔离（非取消/非失焦/非仓库满的步骤失败不影响已领取产物上架，同时保留失败日志、通知与退避语义）。
/// </summary>
public sealed class PendingSalesAndFailureIsolationTests : IDisposable
{
    private sealed class FixedClock : IClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 2, 3, 34, 0, TimeSpan.FromHours(8));
    }

    private sealed class PassThroughCatalog : ICatalogLookup
    {
        public string? ResolveDisplayName(FacilityKey key, string text) => null;
    }

    private sealed class RecordingNotifier : INotifier
    {
        public List<(string Title, string Body)> Messages { get; } = [];
        public void Notify(string title, string body) => Messages.Add((title, body));
    }

    private sealed class DummyWindowGuard : IAppWindowGuard
    {
        public void MinimizeForRun() { }
        public void RestoreAfterRun() { }
    }

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dc-pending-sales-" + Guid.NewGuid().ToString("N"));
    private readonly string _statePath;
    private readonly FixedClock _clock = new();
    private readonly ILogger _log = new LoggerConfiguration().CreateLogger();
    private readonly RecordingNotifier _notifier = new();
    private readonly AppSettings _settings;
    private readonly CraftPlanConfig _plan;

    public PendingSalesAndFailureIsolationTests()
    {
        Directory.CreateDirectory(_dir);
        _statePath = Path.Combine(_dir, "state.json");
        _settings = new AppSettings
        {
            AutoLoopEnabled = true,
            AutoReplenishMaterials = true,
            AutoSellCraftedItems = true,
            AutoSellPriceAdjustSteps = 2,
            FailureRetryMinutes = 30,
        };
        _plan = CreateFourFacilityPlan();
    }

    private static CraftPlanConfig CreateFourFacilityPlan()
    {
        var plan = CraftPlanConfig.CreateDefault();
        Configure(plan.For(FacilityKey.Workbench), "5.7x28mm SS190", "5.7x28mm SS190", ["5.7x28mm SS190", "4.6x30mm AP SX"]);
        Configure(plan.For(FacilityKey.PharmacyLab), "高级头盔维修组合", "高级头盔维修组合", ["高级头盔维修组合", "战地医疗箱"]);
        Configure(plan.For(FacilityKey.ArmorStation), "重型突击背心", "重型突击背心", ["重型突击背心"]);
        Configure(plan.For(FacilityKey.TechCenter), "XCOG突击3.5倍瞄准镜", "XCOG突击3.5倍瞄准镜", ["XCOG突击3.5倍瞄准镜"]);
        return plan;
    }

    private static void Configure(FacilityPlan fp, string item, string search, string[] recent)
    {
        fp.Enabled = true;
        fp.AutoSell = true;
        fp.Mode = CraftMode.HourlyProfit;
        fp.ItemName = item;
        fp.MatchName = search;
        fp.RecentRecommendedItems = [.. recent];
    }

    private (ScheduleEngine Engine, AutomationCoordinator Coordinator) CreateStack()
    {
        var engine = new ScheduleEngine(new JsonStoreBrick(), _statePath, _clock, _log);
        var anchors = new AnchorTable { Calibrated = true };
        var probe = new ScreenProbe(null!, null!, null!, null!, () => anchors, _dir, _log);
        var coordinator = new AutomationCoordinator(
            launch: null!, nav: null!, collect: null!, craft: null!, abort: null!, scan: null!,
            catalogSink: null!, catalogLookup: new PassThroughCatalog(), windowGuard: new DummyWindowGuard(),
            shutdown: null!, engine: engine, probe: probe, windowBrick: new GameWindowBrick(),
            sleepGuard: new SleepGuardBrick(_log), settings: () => _settings, plan: () => _plan,
            notifier: _notifier, clock: _clock, log: _log, setSleepActive: _ => { });
        return (engine, coordinator);
    }

    [Fact]
    public async Task Overnight_incident_tech_center_craft_failure_is_isolated_so_collected_items_still_sell_and_backoff_is_kept()
    {
        // 完整复现 2026-12-02 03:33–03:35 现场：
        // 工作台/制药台/防具台依次领取并续造成功，技术中心开工抛可恢复的 StepFailedException("确认购买缺料")；
        // 修复后：已领取的 3 件产物立刻送往交易行全部上架并从 state.json 核销，同时仍保留失败异常、通知与 30 分钟退避。
        var (engine, coordinator) = CreateStack();
        using var _ = coordinator;
        engine.RecordAssistantCraftStarted(FacilityKey.Workbench, "4.6x30mm AP SX", 150);
        engine.RecordAssistantCraftStarted(FacilityKey.PharmacyLab, "战地医疗箱", 1);
        engine.RecordAssistantCraftStarted(FacilityKey.ArmorStation, "重型突击背心", 1);

        var observations = new Queue<ObservationBatch>([
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Ready("4.6x30mm AP SX"),
                    [FacilityKey.PharmacyLab] = Ready("战地医疗箱"),
                    [FacilityKey.ArmorStation] = Ready("重型突击背心"),
                    [FacilityKey.TechCenter] = Idle(),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 10_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("5.7x28mm SS190", TimeSpan.FromHours(8)),
                    [FacilityKey.PharmacyLab] = Crafting("高级头盔维修组合", TimeSpan.FromHours(8)),
                    [FacilityKey.ArmorStation] = Crafting("重型突击背心", TimeSpan.FromHours(8)),
                    [FacilityKey.TechCenter] = Idle(),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 45_000),
        ]);

        IReadOnlyList<MarketSellRequest>? soldRequests = null;
        bool? afterRunBackoffFlag = null;
        int recoverCalls = 0;

        var report = await coordinator.ExecuteGuardedAsync("定时触发", affectsSchedule: true, requiresCalibration: true,
            (rep, ct) => coordinator.RunSpecOpsRoundAsync(
                rep,
                _ => Task.FromResult(observations.Dequeue()),
                (_, _) => Task.CompletedTask,
                (fp, _, checkpoint, onQty, _) =>
                {
                    if (fp.Key == FacilityKey.TechCenter)
                        throw new StepFailedException("确认购买缺料", "15s 内未识别到购买结果。", "fail-shot.png");
                    int qty = fp.Key == FacilityKey.Workbench ? 120 : 1;
                    onQty(qty);
                    checkpoint(TimeSpan.FromHours(8), qty);
                    return Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null));
                },
                (items, _, _) =>
                {
                    soldRequests = items.ToList();
                    return Task.FromResult(new MarketSellBatchResult(
                        items.Select(i => new MarketSellItemOutcome(i, MarketSellStatus.Listed, "已上架", 1)).ToList()));
                },
                (willBackoff, _) => { afterRunBackoffFlag = willBackoff; return Task.CompletedTask; },
                ct,
                _ => { recoverCalls++; return Task.FromResult(true); }),
            CancellationToken.None);

        Assert.Equal(1, recoverCalls);
        Assert.NotNull(soldRequests);
        Assert.Equal(
            [FacilityKey.Workbench, FacilityKey.PharmacyLab, FacilityKey.ArmorStation],
            soldRequests!.Select(r => r.Facility).ToArray());
        Assert.Equal([150, 1, 1], soldRequests!.Select(r => r.DesiredQuantity).ToArray());
        Assert.True(afterRunBackoffFlag);

        // 交易行全部上架后，state.json 中的持久化待售队列必须已清空
        var persisted = ReloadState();
        Assert.Empty(persisted.PendingSales);
        Assert.True(persisted.LastRunFailed);
        Assert.Equal(_clock.Now.AddMinutes(30), persisted.FailureBackoffUntil);
        Assert.Equal(FacilityPhase.Idle, persisted.For(FacilityKey.TechCenter).Phase);
        Assert.Equal(FacilityPhase.Crafting, persisted.For(FacilityKey.ArmorStation).Phase);

        // 失败通知与摘要语义完整保留
        Assert.True(report.HasFailure);
        string summary = report.Summary();
        Assert.Contains("交易行已上架「4.6x30mm AP SX」", summary);
        Assert.Contains("交易行已上架「战地医疗箱」", summary);
        Assert.Contains("交易行已上架「重型突击背心」", summary);
        Assert.Contains("技术中心开工失败(确认购买缺料)", summary);
        Assert.Contains("确认购买缺料", summary);
        Assert.Single(_notifier.Messages, m => m.Title == "特勤处执行失败");
    }

    [Fact]
    public async Task Mid_loop_craft_failure_recovers_to_specops_home_continues_other_facilities_and_sells_all()
    {
        // 工作台领取后开工失败 -> 退回总览 -> 制药台与防具台继续领取并续造 -> 3 件产物全部上架
        var (engine, coordinator) = CreateStack();
        using var _ = coordinator;
        engine.RecordAssistantCraftStarted(FacilityKey.Workbench, "4.6x30mm AP SX", 150);
        engine.RecordAssistantCraftStarted(FacilityKey.PharmacyLab, "战地医疗箱", 1);
        engine.RecordAssistantCraftStarted(FacilityKey.ArmorStation, "重型突击背心", 1);

        var observations = new Queue<ObservationBatch>([
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Ready("4.6x30mm AP SX"),
                    [FacilityKey.PharmacyLab] = Ready("战地医疗箱"),
                    [FacilityKey.ArmorStation] = Ready("重型突击背心"),
                    [FacilityKey.TechCenter] = Crafting("XCOG突击3.5倍瞄准镜", TimeSpan.FromHours(3)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 10_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Idle(),
                    [FacilityKey.PharmacyLab] = Crafting("高级头盔维修组合", TimeSpan.FromHours(8)),
                    [FacilityKey.ArmorStation] = Crafting("重型突击背心", TimeSpan.FromHours(8)),
                    [FacilityKey.TechCenter] = Crafting("XCOG突击3.5倍瞄准镜", TimeSpan.FromHours(3)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 40_000),
        ]);

        var collected = new List<FacilityKey>();
        IReadOnlyList<MarketSellRequest>? soldRequests = null;
        var report = new RunReport("定时触发");

        var ex = await Assert.ThrowsAsync<StepFailedException>(() => coordinator.RunSpecOpsRoundAsync(
            report,
            _ => Task.FromResult(observations.Dequeue()),
            (key, _) => { collected.Add(key); return Task.CompletedTask; },
            (fp, _, checkpoint, _, _) =>
            {
                if (fp.Key == FacilityKey.Workbench)
                    throw new StepFailedException("查找物品「5.7x28mm SS190」", "滚动未找到");
                checkpoint(TimeSpan.FromHours(8), 1);
                return Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null));
            },
            (items, _, _) =>
            {
                soldRequests = items.ToList();
                return Task.FromResult(new MarketSellBatchResult(
                    items.Select(i => new MarketSellItemOutcome(i, MarketSellStatus.Listed, "已上架", 1)).ToList()));
            },
            (_, _) => Task.CompletedTask,
            CancellationToken.None,
            _ => Task.FromResult(true)));

        Assert.Contains("5.7x28mm SS190", ex.StepName);
        Assert.Equal([FacilityKey.Workbench, FacilityKey.PharmacyLab, FacilityKey.ArmorStation], collected);
        Assert.NotNull(soldRequests);
        Assert.Equal(3, soldRequests!.Count);
        Assert.Empty(ReloadState().PendingSales);
    }

    [Fact]
    public async Task Persisted_pending_sales_survive_global_abort_and_app_restart_and_auto_sell_on_next_round()
    {
        // 第 1 轮：工作台与制药台已领取，防具台开工时发生「窗口失焦」（不可隔离全局中断）-> 立刻中止，不进交易行；
        // 断言 state.json 已落盘两件待售项；随后重建全新 ScheduleEngine + Coordinator（模拟崩溃重启），
        // 第 2 轮即使四工位全在制造中（本轮 0 新领取），仍自动把上次残留的 2 件产物补卖掉并清空队列。
        var (engine1, coord1) = CreateStack();
        using (coord1)
        {
            engine1.RecordAssistantCraftStarted(FacilityKey.Workbench, "4.6x30mm AP SX", 150);
            engine1.RecordAssistantCraftStarted(FacilityKey.PharmacyLab, "战地医疗箱", 1);

            var initial = new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Ready("4.6x30mm AP SX"),
                    [FacilityKey.PharmacyLab] = Ready("战地医疗箱"),
                    [FacilityKey.ArmorStation] = Idle(),
                    [FacilityKey.TechCenter] = Idle(),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 10_000);

            int round1SellCalls = 0, round1RecoverCalls = 0;
            var startedRound1 = new List<FacilityKey>();
            var ex = await Assert.ThrowsAsync<StepFailedException>(() => coord1.RunSpecOpsRoundAsync(
                new RunReport("第1轮"),
                _ => Task.FromResult(initial),
                (_, _) => Task.CompletedTask,
                (fp, _, checkpoint, _, _) =>
                {
                    startedRound1.Add(fp.Key);
                    if (fp.Key == FacilityKey.ArmorStation)
                        throw new StepFailedException("窗口状态", "游戏窗口已切到后台");
                    checkpoint(TimeSpan.FromHours(8), fp.Key == FacilityKey.Workbench ? 120 : 1);
                    return Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null));
                },
                (_, _, _) => { round1SellCalls++; return Task.FromResult(new MarketSellBatchResult([])); },
                (_, _) => Task.CompletedTask,
                CancellationToken.None,
                _ => { round1RecoverCalls++; return Task.FromResult(true); }));

            Assert.Equal("窗口状态", ex.StepName);
            Assert.Equal(0, round1SellCalls);
            Assert.Equal(0, round1RecoverCalls);
            Assert.DoesNotContain(FacilityKey.TechCenter, startedRound1);

            var diskAfterCrash = ReloadState();
            Assert.Equal(2, diskAfterCrash.PendingSales.Count);
            Assert.Equal("4.6x30mm AP SX", diskAfterCrash.PendingSales[0].DisplayName);
            Assert.Equal(150, diskAfterCrash.PendingSales[0].DesiredQuantity);
            Assert.Equal("战地医疗箱", diskAfterCrash.PendingSales[1].DisplayName);
            Assert.Equal(1, diskAfterCrash.PendingSales[1].DesiredQuantity);
        }

        // 模拟进程重启：全新实例从同一 state.json 恢复
        _clock.Now = _clock.Now.AddMinutes(31);
        var (_, coord2) = CreateStack();
        using (coord2)
        {
            var allCrafting = new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("5.7x28mm SS190", TimeSpan.FromHours(7)),
                    [FacilityKey.PharmacyLab] = Crafting("高级头盔维修组合", TimeSpan.FromHours(7)),
                    [FacilityKey.ArmorStation] = Crafting("重型突击背心", TimeSpan.FromHours(7)),
                    [FacilityKey.TechCenter] = Crafting("XCOG突击3.5倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 50_000);

            IReadOnlyList<MarketSellRequest>? round2Sold = null;
            var report2 = new RunReport("重启后第2轮");
            await coord2.RunSpecOpsRoundAsync(
                report2,
                _ => Task.FromResult(allCrafting),
                (_, _) => throw new InvalidOperationException("本轮不应有领取"),
                (_, _, _, _, _) => throw new InvalidOperationException("本轮不应有开工"),
                (items, _, _) =>
                {
                    round2Sold = items.ToList();
                    return Task.FromResult(new MarketSellBatchResult(
                        items.Select(i => new MarketSellItemOutcome(i, MarketSellStatus.Listed, "已上架", 1)).ToList()));
                },
                (_, _) => Task.CompletedTask,
                CancellationToken.None);

            Assert.NotNull(round2Sold);
            Assert.Equal(["4.6x30mm AP SX", "战地医疗箱"], round2Sold!.Select(r => r.DisplayName).ToArray());
            Assert.Equal([150, 1], round2Sold!.Select(r => r.DesiredQuantity).ToArray());
            Assert.Empty(ReloadState().PendingSales);
            Assert.Contains("交易行已上架「4.6x30mm AP SX」", report2.Summary());
            Assert.Contains("交易行已上架「战地医疗箱」", report2.Summary());
        }
    }

    [Fact]
    public async Task WarehouseFull_and_cancellation_never_isolate_but_preserve_already_collected_pending_sales()
    {
        var (engine, coordinator) = CreateStack();
        using var _ = coordinator;
        engine.RecordAssistantCraftStarted(FacilityKey.Workbench, "4.6x30mm AP SX", 150);

        var initial = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>
            {
                [FacilityKey.Workbench] = Ready("4.6x30mm AP SX"),
                [FacilityKey.PharmacyLab] = Idle(),
                [FacilityKey.ArmorStation] = Crafting("重型突击背心", TimeSpan.FromHours(5)),
                [FacilityKey.TechCenter] = Crafting("XCOG突击3.5倍瞄准镜", TimeSpan.FromHours(5)),
            },
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 10_000);

        int sellCalls = 0;
        await Assert.ThrowsAsync<WarehouseFullException>(() => coordinator.RunSpecOpsRoundAsync(
            new RunReport("仓库满"),
            _ => Task.FromResult(initial),
            (_, _) => Task.CompletedTask,
            (fp, _, checkpoint, _, _) =>
            {
                if (fp.Key == FacilityKey.PharmacyLab)
                    throw new WarehouseFullException("制药台补料");
                checkpoint(TimeSpan.FromHours(8), 120);
                return Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null));
            },
            (_, _, _) => { sellCalls++; return Task.FromResult(new MarketSellBatchResult([])); },
            (_, _) => Task.CompletedTask,
            CancellationToken.None));

        Assert.Equal(0, sellCalls);
        Assert.Single(ReloadState().PendingSales, s => s.DisplayName == "4.6x30mm AP SX" && s.DesiredQuantity == 150);

        // 领取刚完成瞬间触发取消：原子检查点仍须落盘待售项，且不进入开工或交易行
        using var cts = new CancellationTokenSource();
        var cancelBatch = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>
            {
                [FacilityKey.Workbench] = Crafting("5.7x28mm SS190", TimeSpan.FromHours(5)),
                [FacilityKey.PharmacyLab] = Ready("战地医疗箱"),
                [FacilityKey.ArmorStation] = Crafting("重型突击背心", TimeSpan.FromHours(5)),
                [FacilityKey.TechCenter] = Crafting("XCOG突击3.5倍瞄准镜", TimeSpan.FromHours(5)),
            },
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 20_000);

        int craftCallsAfterCancel = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => coordinator.RunSpecOpsRoundAsync(
            new RunReport("领取瞬间取消"),
            _ => Task.FromResult(cancelBatch),
            (_, _) => { cts.Cancel(); return Task.CompletedTask; },
            (_, _, _, _, _) => { craftCallsAfterCancel++; return Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null)); },
            (_, _, _) => { sellCalls++; return Task.FromResult(new MarketSellBatchResult([])); },
            (_, _) => Task.CompletedTask,
            cts.Token));

        Assert.Equal(0, craftCallsAfterCancel);
        Assert.Equal(0, sellCalls);
        var saved = ReloadState();
        Assert.Equal(FacilityPhase.Idle, saved.For(FacilityKey.PharmacyLab).Phase);
        Assert.Equal(2, saved.PendingSales.Count);
        Assert.Contains(saved.PendingSales, s => s.DisplayName == "战地医疗箱");
    }

    [Fact]
    public async Task Failed_screen_recovery_after_craft_error_preserves_failure_scene_and_keeps_pending_sales_for_next_round()
    {
        var (engine, coordinator) = CreateStack();
        using var _ = coordinator;
        engine.RecordAssistantCraftStarted(FacilityKey.Workbench, "4.6x30mm AP SX", 150);

        int observeCalls = 0, sellCalls = 0, afterRunCalls = 0;
        var initial = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>
            {
                [FacilityKey.Workbench] = Ready("4.6x30mm AP SX"),
                [FacilityKey.PharmacyLab] = Idle(),
                [FacilityKey.ArmorStation] = Idle(),
                [FacilityKey.TechCenter] = Idle(),
            },
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 10_000);

        var started = new List<FacilityKey>();
        var ex = await Assert.ThrowsAsync<StepFailedException>(() => coordinator.RunSpecOpsRoundAsync(
            new RunReport("返页失败"),
            _ => { observeCalls++; return Task.FromResult(initial); },
            (_, _) => Task.CompletedTask,
            (fp, _, checkpoint, _, _) =>
            {
                started.Add(fp.Key);
                if (fp.Key == FacilityKey.PharmacyLab)
                    throw new StepFailedException("确认购买缺料", "15s 超时");
                checkpoint(TimeSpan.FromHours(8), 120);
                return Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null));
            },
            (_, _, _) => { sellCalls++; return Task.FromResult(new MarketSellBatchResult([])); },
            (_, _) => { afterRunCalls++; return Task.CompletedTask; },
            CancellationToken.None,
            _ => Task.FromResult(false)));

        Assert.Equal("确认购买缺料", ex.StepName);
        Assert.Equal(1, observeCalls); // 未跑 final 观察覆盖现场
        Assert.Equal(0, sellCalls);    // 未离开未知现场盲点交易行
        Assert.Equal(0, afterRunCalls);
        Assert.DoesNotContain(FacilityKey.ArmorStation, started);
        Assert.Single(ReloadState().PendingSales, s => s.DisplayName == "4.6x30mm AP SX");
    }

    [Fact]
    public async Task Pending_sale_retention_removal_pruning_duplicates_and_legacy_state_compat_work_correctly()
    {
        // 1) 兼容无 pendingSales 字段及 null 字段的旧版 state.json
        await File.WriteAllTextAsync(_statePath, """{"facilities":[],"pendingSales":null}""");
        var (engine, coordinator) = CreateStack();
        using var _ = coordinator;
        Assert.Empty(engine.SnapshotPendingSales());

        // 2) 同名两件产物分属两轮领取，拥有独立 Id；只核销第一件时第二件必须完好保留
        var s1 = engine.EnqueuePendingSale(new MarketSellRequest(FacilityKey.ArmorStation, "重型突击背心", "重型突击背心", "重型突击背心", "重型突击背心", 1));
        var s2 = engine.EnqueuePendingSale(new MarketSellRequest(FacilityKey.ArmorStation, "重型突击背心", "重型突击背心", "重型突击背心", "重型突击背心", 1));
        Assert.NotEqual(s1.Id, s2.Id);
        Assert.True(engine.RemovePendingSale(s1.Id));
        Assert.False(engine.RemovePendingSale(s1.Id)); // 幂等
        Assert.Single(engine.SnapshotPendingSales(), x => x.Id == s2.Id);

        // 3) ShouldRemovePendingSale 规则全覆盖
        var req = new MarketSellRequest(FacilityKey.ArmorStation, "重型突击背心", "重型突击背心", PendingSaleId: s2.Id);
        Assert.True(MarketSellFlow.ShouldRemovePendingSale(new MarketSellItemOutcome(req, MarketSellStatus.Listed, "ok")));
        Assert.True(MarketSellFlow.ShouldRemovePendingSale(new MarketSellItemOutcome(req, MarketSellStatus.SkippedBound, "bound")));
        Assert.True(MarketSellFlow.ShouldRemovePendingSale(new MarketSellItemOutcome(req, MarketSellStatus.SkippedNotFound, "none")));
        Assert.True(MarketSellFlow.ShouldRemovePendingSale(new MarketSellItemOutcome(req, MarketSellStatus.SkippedPresetMismatch, "mismatch")));
        Assert.True(MarketSellFlow.ShouldRemovePendingSale(new MarketSellItemOutcome(req, MarketSellStatus.SkippedSlotsFull, "full")));
        Assert.True(MarketSellFlow.ShouldRemovePendingSale(new MarketSellItemOutcome(req, MarketSellStatus.SkippedSafetyGuard, "modal")));
        Assert.False(MarketSellFlow.ShouldRemovePendingSale(new MarketSellItemOutcome(req, MarketSellStatus.DryRunVerified, "dry")));
        Assert.False(MarketSellFlow.ShouldRemovePendingSale(new MarketSellItemOutcome(req, MarketSellStatus.SkippedSafetyGuard, "nav", RetainForRetry: true)));

        // 4) RetainForRetry=true（未能进入交易行出售页）与交易行异常都必须保留条目待下轮补卖
        var allCrafting = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>
            {
                [FacilityKey.Workbench] = Crafting("5.7x28mm SS190", TimeSpan.FromHours(5)),
                [FacilityKey.PharmacyLab] = Crafting("高级头盔维修组合", TimeSpan.FromHours(5)),
                [FacilityKey.ArmorStation] = Crafting("重型突击背心", TimeSpan.FromHours(5)),
                [FacilityKey.TechCenter] = Crafting("XCOG突击3.5倍瞄准镜", TimeSpan.FromHours(5)),
            },
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 10_000);

        await coordinator.RunSpecOpsRoundAsync(
            new RunReport("进交易行失败"),
            _ => Task.FromResult(allCrafting),
            (_, _) => Task.CompletedTask,
            (_, _, _, _, _) => Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null)),
            (items, _, _) => Task.FromResult(new MarketSellBatchResult(
                items.Select(i => new MarketSellItemOutcome(i, MarketSellStatus.SkippedSafetyGuard, "未能进入出售页", RetainForRetry: true)).ToList())),
            (_, _) => Task.CompletedTask,
            CancellationToken.None);
        Assert.Single(ReloadState().PendingSales, x => x.Id == s2.Id);

        // 5) 用户关闭该设施自动上架，或超过 72 小时留存上限，进入交易行前自动清理不误卖
        var oldSale = engine.EnqueuePendingSale(new MarketSellRequest(FacilityKey.PharmacyLab, "战地医疗箱", "战地医疗箱", "战地医疗箱", "战地医疗箱", 1));
        _plan.For(FacilityKey.ArmorStation).AutoSell = false;
        _clock.Now = _clock.Now.AddHours(73);
        int sellCallsAfterPrune = 0;
        await coordinator.RunSpecOpsRoundAsync(
            new RunReport("关停与过期清理"),
            _ => Task.FromResult(allCrafting),
            (_, _) => Task.CompletedTask,
            (_, _, _, _, _) => Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null)),
            (_, _, _) => { sellCallsAfterPrune++; return Task.FromResult(new MarketSellBatchResult([])); },
            (_, _) => Task.CompletedTask,
            CancellationToken.None);

        Assert.Equal(0, sellCallsAfterPrune);
        Assert.Empty(ReloadState().PendingSales);
        Assert.NotEqual("", oldSale.Id);
    }

    [Fact]
    public async Task Pending_sale_backfills_learned_batch_quantity_and_keeps_items_when_sell_stage_throws_or_master_switch_off()
    {
        var (engine, coordinator) = CreateStack();
        using var _ = coordinator;

        // 模拟一条跨升级/手工开工遗留、尚未记录 DesiredQuantity 的待售项
        var persistedSale = engine.EnqueuePendingSale(new MarketSellRequest(
            FacilityKey.TechCenter, "某新款多产配件", "某新款多产配件", "某新款多产配件", "某新款多产配件", DesiredQuantity: null));
        Assert.Null(persistedSale.DesiredQuantity);

        // 本轮开工实机学到该配方单次产量 *6，且交易行上架中途抛异常 ->
        // 必须已将 *6 回填并持久化到 state.json，且因交易行未成功处理而保留在队列中待下轮补卖。
        var allCrafting = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>
            {
                [FacilityKey.Workbench] = Crafting("5.7x28mm SS190", TimeSpan.FromHours(5)),
                [FacilityKey.PharmacyLab] = Crafting("高级头盔维修组合", TimeSpan.FromHours(5)),
                [FacilityKey.ArmorStation] = Crafting("重型突击背心", TimeSpan.FromHours(5)),
                [FacilityKey.TechCenter] = Idle(),
            },
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 10_000);
        _plan.For(FacilityKey.TechCenter).ItemName = "某新款多产配件";
        _plan.For(FacilityKey.TechCenter).MatchName = "某新款多产配件";

        IReadOnlyList<MarketSellRequest>? observedSellInputs = null;
        await coordinator.RunSpecOpsRoundAsync(
            new RunReport("回填与异常保留"),
            _ => Task.FromResult(allCrafting),
            (_, _) => Task.CompletedTask,
            (_, _, checkpoint, onQty, _) =>
            {
                onQty(6);
                checkpoint(TimeSpan.FromHours(4), 6);
                return Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(4), null));
            },
            (items, _, _) =>
            {
                observedSellInputs = items.ToList();
                throw new StepFailedException("交易行", "模拟瞬时断流");
            },
            (_, _) => Task.CompletedTask,
            CancellationToken.None);

        Assert.NotNull(observedSellInputs);
        Assert.Single(observedSellInputs!);
        Assert.Equal(6, observedSellInputs![0].DesiredQuantity);
        var stillPending = Assert.Single(ReloadState().PendingSales);
        Assert.Equal(persistedSale.Id, stillPending.Id);
        Assert.Equal(6, stillPending.DesiredQuantity);

        // 关闭全局自动上架开关时：零调用交易行且不误清持久化队列
        _settings.AutoSellCraftedItems = false;
        int sellCallsWhenOff = 0;
        await coordinator.RunSpecOpsRoundAsync(
            new RunReport("关闭总开关"),
            _ => Task.FromResult(allCrafting with
            {
                Agreed = new Dictionary<FacilityKey, FacilityObservation>(allCrafting.Agreed)
                {
                    [FacilityKey.TechCenter] = Crafting("某新款多产配件", TimeSpan.FromHours(4)),
                },
            }),
            (_, _) => Task.CompletedTask,
            (_, _, _, _, _) => Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(4), null)),
            (_, _, _) => { sellCallsWhenOff++; return Task.FromResult(new MarketSellBatchResult([])); },
            (_, _) => Task.CompletedTask,
            CancellationToken.None);

        Assert.Equal(0, sellCallsWhenOff);
        Assert.Single(ReloadState().PendingSales, s => s.Id == persistedSale.Id);
    }

    [Fact]
    public async Task Mid_batch_per_item_reconciliation_removes_listed_item_before_later_item_throws_preventing_double_sell()
    {
        // 验证批次内真实协调器回调（onItemResolved）的逐项核销与部分摘要保留语义：
        // 第 1 件刚上架成功即落盘核销并写入报告，第 2 件处理中途断网/抛异常；
        // 重启后仅剩余第 2 件待补卖，绝不重复上架已卖出的第 1 件，且报告仍包含第 1 件已上架记录。
        var (engine, coordinator) = CreateStack();
        using var _ = coordinator;

        var first = engine.EnqueuePendingSale(new MarketSellRequest(
            FacilityKey.Workbench, "4.6x30mm AP SX", "4.6x30mm AP SX", "4.6x30mm AP SX", "4.6x30mm AP SX", 150));
        var second = engine.EnqueuePendingSale(new MarketSellRequest(
            FacilityKey.PharmacyLab, "战地医疗箱", "战地医疗箱", "战地医疗箱", "战地医疗箱", 1));

        var allCrafting = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>
            {
                [FacilityKey.Workbench] = Crafting("5.7x28mm SS190", TimeSpan.FromHours(5)),
                [FacilityKey.PharmacyLab] = Crafting("高级头盔维修组合", TimeSpan.FromHours(5)),
                [FacilityKey.ArmorStation] = Crafting("重型突击背心", TimeSpan.FromHours(5)),
                [FacilityKey.TechCenter] = Crafting("XCOG突击3.5倍瞄准镜", TimeSpan.FromHours(5)),
            },
            new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 10_000);

        var report = new RunReport("批次中途异常");
        await coordinator.RunSpecOpsRoundCoreAsync(
            report,
            _ => Task.FromResult(allCrafting),
            (_, _) => Task.CompletedTask,
            (_, _, _, _, _) => Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null)),
            (items, _, onItemResolved, _) =>
            {
                // 通过协调器注入的真实 onItemResolved 回调触发即时核销与报告记录，随后第 2 件抛异常
                onItemResolved(new MarketSellItemOutcome(items[0], MarketSellStatus.Listed, "已上架", 3));
                throw new StepFailedException("交易行", "处理第 2 件时窗口失焦");
            },
            (_, _) => Task.CompletedTask,
            CancellationToken.None);

        var remaining = ReloadState().PendingSales;
        Assert.Single(remaining);
        Assert.Equal(second.Id, remaining[0].Id);
        Assert.DoesNotContain(remaining, s => s.Id == first.Id);
        Assert.Contains("交易行已上架「4.6x30mm AP SX」", report.Summary());
        Assert.Contains("交易行自动上架未完成", report.Summary());

        // 正常整批完成且既有 onItemResolved 回调又返回 result.Outcomes 时，摘要不得重复记两遍
        var cleanReport = new RunReport("正常整批防重");
        await coordinator.RunSpecOpsRoundCoreAsync(
            cleanReport,
            _ => Task.FromResult(allCrafting),
            (_, _) => Task.CompletedTask,
            (_, _, _, _, _) => Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null)),
            (items, _, onItemResolved, _) =>
            {
                var outcome = new MarketSellItemOutcome(items[0], MarketSellStatus.Listed, "已上架", 1);
                onItemResolved(outcome);
                return Task.FromResult(new MarketSellBatchResult([outcome]));
            },
            (_, _) => Task.CompletedTask,
            CancellationToken.None);

        Assert.Empty(ReloadState().PendingSales);
        int occurrences = cleanReport.Summary().Split("交易行已上架「战地医疗箱」").Length - 1;
        Assert.Equal(1, occurrences);
    }

    [Fact]
    public async Task EnsureOnMarketSellCore_returns_false_when_market_entry_click_fails_so_pending_sales_are_never_wiped()
    {
        // 回归核心缺陷：3 次点击顶栏「交易行」均未命中且不在出售页时，绝不能把 !clickedMarket 误当「已在出售页」返回 true，
        // 否则 SellBatchAsync 会在特勤处页盲扫并把全部持久化待售项误标 SkippedNotFound 永久删除。
        long now = 0;
        int clickEntryCalls = 0;
        bool entered = await MarketSellFlow.EnsureOnMarketSellCoreAsync(
            _ => Task.FromResult(false),
            _ => { clickEntryCalls++; return Task.FromResult(false); },
            _ => Task.FromResult(false),
            (ms, _) => { now += ms; return Task.CompletedTask; },
            () => now,
            CancellationToken.None);

        Assert.False(entered);
        Assert.Equal(3, clickEntryCalls);

        // 若中途已经位于出售页，仍应返回 true 且不重复点顶栏
        int checks = 0;
        bool enteredMidway = await MarketSellFlow.EnsureOnMarketSellCoreAsync(
            _ => Task.FromResult(++checks >= 2),
            _ => Task.FromResult(false),
            _ => Task.FromResult(false),
            (_, _) => Task.CompletedTask,
            () => 0,
            CancellationToken.None);
        Assert.True(enteredMidway);

        // 点击交易行成功但切出售子页超时 12s，必须返回 false 以保留待售队列
        now = 0;
        int subTabClicks = 0;
        bool timedOut = await MarketSellFlow.EnsureOnMarketSellCoreAsync(
            _ => Task.FromResult(false),
            _ => Task.FromResult(true),
            _ => { subTabClicks++; return Task.FromResult(true); },
            (ms, _) => { now += ms; return Task.CompletedTask; },
            () => now,
            CancellationToken.None);
        Assert.False(timedOut);
        Assert.Equal(1, subTabClicks);
        Assert.True(now >= 12_000);
    }

    [Fact]
    public async Task Corrupted_pending_sales_with_null_entry_or_unknown_facility_enum_are_pruned_without_crashing()
    {
        await File.WriteAllTextAsync(_statePath, """
        {
          "facilities": [],
          "pendingSales": [
            null,
            { "id": "", "facility": 99, "displayName": "损坏设施条目", "matchName": "损坏设施条目", "enqueuedAt": "2026-12-02T03:30:00+08:00" },
            { "id": "", "facility": "ArmorStation", "displayName": "重型突击背心", "matchName": "重型突击背心", "enqueuedAt": "2026-12-02T03:30:00+08:00" }
          ]
        }
        """);

        var (engine, coordinator) = CreateStack();
        using var _ = coordinator;

        var pruned = engine.PrunePendingSales(_plan, AutomationCoordinator.PendingSaleMaxAge);
        Assert.Single(pruned);
        Assert.Contains("所属设施无效", pruned[0].Reason);

        var snapshot = engine.SnapshotPendingSales();
        var valid = Assert.Single(snapshot);
        Assert.Equal("重型突击背心", valid.DisplayName);
        Assert.False(string.IsNullOrWhiteSpace(valid.Id));
    }

    [Fact]
    public async Task Combined_isolated_craft_failure_and_incomplete_final_observation_preserves_both_in_report()
    {
        var (engine, coordinator) = CreateStack();
        using var _ = coordinator;
        engine.RecordAssistantCraftStarted(FacilityKey.Workbench, "4.6x30mm AP SX", 150);

        var observations = new Queue<ObservationBatch>([
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Ready("4.6x30mm AP SX"),
                    [FacilityKey.PharmacyLab] = Crafting("高级头盔维修组合", TimeSpan.FromHours(5)),
                    [FacilityKey.ArmorStation] = Crafting("重型突击背心", TimeSpan.FromHours(5)),
                    [FacilityKey.TechCenter] = Idle(),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 10_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("5.7x28mm SS190", TimeSpan.FromHours(8)),
                    [FacilityKey.ArmorStation] = Crafting("重型突击背心", TimeSpan.FromHours(5)),
                    [FacilityKey.TechCenter] = Idle(),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.PharmacyLab] = new(SlotUnresolvedReason.NoReads, 0, ""),
                },
                "obs.png", "", ObservedAtMs: 40_000),
        ]);

        var report = new RunReport("双重异常保留");
        var ex = await Assert.ThrowsAsync<StepFailedException>(() => coordinator.RunSpecOpsRoundAsync(
            report,
            _ => Task.FromResult(observations.Dequeue()),
            (_, _) => Task.CompletedTask,
            (fp, _, checkpoint, _, _) =>
            {
                if (fp.Key == FacilityKey.TechCenter)
                    throw new StepFailedException("确认购买缺料", "测试隔离失败");
                checkpoint(TimeSpan.FromHours(8), 120);
                return Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null));
            },
            (items, _, _) => Task.FromResult(new MarketSellBatchResult(
                items.Select(i => new MarketSellItemOutcome(i, MarketSellStatus.Listed, "已上架", 3)).ToList())),
            (_, _) => Task.CompletedTask,
            CancellationToken.None,
            _ => Task.FromResult(true)));

        Assert.Equal("确认购买缺料", ex.StepName);
        Assert.Contains("交易行已上架「4.6x30mm AP SX」", report.Summary());
        Assert.Contains("技术中心开工失败(确认购买缺料)", report.Summary());
        Assert.Contains("末尾观察不完整", report.Summary());
        Assert.Empty(ReloadState().PendingSales);
    }

    [Fact]
    public async Task MarketSellFlow_SellBatchAsync_invokes_onItemResolved_immediately_for_preset_mismatch()
    {
        var flow = new MarketSellFlow(null!, null!, _log);
        var resolved = new List<MarketSellItemOutcome>();
        var mismatched = new MarketSellRequest(
            FacilityKey.ArmorStation, "AWM狙击步枪", "AWM狙击步枪",
            ExpectedPresetName: "重型突击背心", ExpectedPresetMatchName: "重型突击背心",
            PendingSaleId: "sale-mismatch-1");

        var batch = await flow.SellBatchAsync(
            nint.Zero, [mismatched], priceAdjustSteps: 0, dryRun: false,
            onItemResolved: o => resolved.Add(o),
            ct: CancellationToken.None);

        Assert.Single(batch.Outcomes);
        Assert.Single(resolved);
        Assert.Equal(MarketSellStatus.SkippedPresetMismatch, resolved[0].Status);
        Assert.True(MarketSellFlow.ShouldRemovePendingSale(resolved[0]));
        Assert.Equal("sale-mismatch-1", resolved[0].Request.PendingSaleId);
    }

    private static FacilityObservation Ready(string item) =>
        new(FacilityPhase.ReadyToCollect, null, item, item);

    private static FacilityObservation Crafting(string item, TimeSpan remaining) =>
        new(FacilityPhase.Crafting, remaining, item, item);

    private static FacilityObservation Idle() =>
        new(FacilityPhase.Idle, null, "", "空闲中");

    private ScheduleState ReloadState() => new JsonStoreBrick().Load<ScheduleState>(_statePath);

    public void Dispose()
    {
        (_log as IDisposable)?.Dispose();
        try { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); } catch { }
    }
}
