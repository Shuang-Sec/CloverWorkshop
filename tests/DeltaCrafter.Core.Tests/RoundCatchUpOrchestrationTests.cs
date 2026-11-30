using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using DeltaCrafter.Core.L2;
using DeltaCrafter.Core.L3;
using Serilog;
using Xunit;

namespace DeltaCrafter.Core.Tests;

/// <summary>
/// 端到端验证 AutomationCoordinator.RunSpecOpsRoundAsync 完整控制流：
/// 初读 → 主循环领取/续造 → 末尾观察 → 最多 1 次有界补位与复核 →
/// 摘要去重 → 交易行统一上架与防误卖 → 权威末尾缺陷判定与退避收尾互斥。
/// </summary>
public sealed class RoundCatchUpOrchestrationTests : IDisposable
{
    private sealed class FixedClock : IClock
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 30, 17, 59, 0, TimeSpan.FromHours(8));
    }

    private sealed class PassThroughCatalog : ICatalogLookup
    {
        public string? ResolveDisplayName(FacilityKey key, string text) => null;
    }

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "round-catchup-" + Guid.NewGuid());
    private readonly string _statePath;
    private readonly FixedClock _clock = new();
    private readonly ILogger _log = new LoggerConfiguration().CreateLogger();
    private readonly ScheduleEngine _engine;
    private readonly AppSettings _settings;
    private readonly CraftPlanConfig _plan;
    private readonly AutomationCoordinator _coordinator;

    public RoundCatchUpOrchestrationTests()
    {
        Directory.CreateDirectory(_dir);
        _statePath = Path.Combine(_dir, "state.json");
        _engine = new ScheduleEngine(new JsonStoreBrick(), _statePath, _clock, _log);
        _settings = new AppSettings
        {
            AutoLoopEnabled = true,
            AutoReplenishMaterials = true,
            AutoSellCraftedItems = true,
            AutoSellPriceAdjustSteps = 2,
        };
        _plan = CreateFourFacilityPlan();
        _coordinator = new AutomationCoordinator(
            null!, null!, null!, null!, null!, null!, null!, new PassThroughCatalog(), null!, null!,
            _engine, null!, null!, null!, () => _settings, () => _plan, null!, _clock, _log);
    }

    private static CraftPlanConfig CreateFourFacilityPlan()
    {
        var plan = CraftPlanConfig.CreateDefault();
        Configure(plan.For(FacilityKey.Workbench), "7.62x39mm AP", "7.62×39mm AP", ["7.62x39mm AP", "4.6x30mm AP SX"]);
        Configure(plan.For(FacilityKey.PharmacyLab), "战地医疗箱", "战地医疗箱", ["战地医疗箱"]);
        Configure(plan.For(FacilityKey.ArmorStation), "H09 防暴头盔", "H09防暴头盔", ["H09 防暴头盔", "重型突击背心"]);
        Configure(plan.For(FacilityKey.TechCenter), "视点3倍瞄准镜", "视点3倍瞄准镜", ["视点3倍瞄准镜"]);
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

    [Fact]
    public async Task Recovered_initial_unresolved_slot_is_caught_up_respects_self_keep_and_clears_failure()
    {
        // 完整复现 2026-11-30 17:59 场景：
        // 工作台与制药台为助手亲手开工产物，防具台为玩家手动制造的 GN重型头盔(LastAssistantCraftedItem=null)且初读未定；
        // 末尾复核确认防具台可领取 → 有界补位领取(触发防误卖自留)并续造计划物品 → 二次复核全绿 → 仅上架工作台与制药台 → 不进入失败退避。
        _engine.RecordAssistantCraftStarted(FacilityKey.Workbench, "4.6x30mm AP SX", 150);
        _engine.RecordAssistantCraftStarted(FacilityKey.PharmacyLab, "战地医疗箱", 1);

        var observations = new Queue<ObservationBatch>([
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Ready("4.6x30mm AP SX"),
                    [FacilityKey.PharmacyLab] = Ready("战地医疗箱"),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "GN重型头盔"),
                },
                "initial.png", "", ObservedAtMs: 10_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(8)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(8)),
                    [FacilityKey.ArmorStation] = Ready("GN重型头盔"),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 45_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(8)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(8)),
                    [FacilityKey.ArmorStation] = Crafting("H09 防暴头盔", TimeSpan.FromHours(8)),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 60_000),
        ]);

        var collected = new List<FacilityKey>();
        var started = new List<FacilityKey>();
        IReadOnlyList<MarketSellRequest>? soldRequests = null;
        bool? afterRunBackoffFlag = null;
        var report = new RunReport("定时触发");

        await _coordinator.RunSpecOpsRoundAsync(
            report,
            _ => Task.FromResult(observations.Dequeue()),
            (key, _) => { collected.Add(key); return Task.CompletedTask; },
            (fp, _, checkpoint, onQty, _) =>
            {
                started.Add(fp.Key);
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
            default);

        Assert.Empty(observations);
        Assert.Equal([FacilityKey.Workbench, FacilityKey.PharmacyLab, FacilityKey.ArmorStation], collected);
        Assert.Equal([FacilityKey.Workbench, FacilityKey.PharmacyLab, FacilityKey.ArmorStation], started);
        Assert.NotNull(soldRequests);
        Assert.Equal([FacilityKey.Workbench, FacilityKey.PharmacyLab], soldRequests!.Select(r => r.Facility).ToArray());
        Assert.Equal(150, soldRequests[0].DesiredQuantity);
        Assert.False(afterRunBackoffFlag);

        string summary = report.Summary();
        Assert.Contains("防具台已领取「GN重型头盔」", summary);
        Assert.Contains("已保护留仓绝不上架", summary);
        Assert.Contains("防具台已开始「H09 防暴头盔」", summary);
        Assert.Contains("技术中心制造中「视点3倍瞄准镜」", summary);
        Assert.DoesNotContain("读数不确定", summary);

        var persisted = ReloadState();
        Assert.Equal(FacilityPhase.Crafting, persisted.For(FacilityKey.ArmorStation).Phase);
        Assert.Equal("H09防暴头盔", persisted.For(FacilityKey.ArmorStation).ItemName);
    }

    [Fact]
    public async Task Mid_round_completed_crafting_facility_is_caught_up_without_duplicate_crafting_summary()
    {
        _engine.RecordAssistantCraftStarted(FacilityKey.Workbench, "4.6x30mm AP SX", 150);
        _engine.RecordAssistantCraftStarted(FacilityKey.PharmacyLab, "战地医疗箱", 1);

        var observations = new Queue<ObservationBatch>([
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Ready("4.6x30mm AP SX"),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromSeconds(15)),
                    [FacilityKey.ArmorStation] = Crafting("H09 防暴头盔", TimeSpan.FromHours(3)),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 10_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(8)),
                    [FacilityKey.PharmacyLab] = Ready("战地医疗箱"),
                    [FacilityKey.ArmorStation] = Crafting("H09 防暴头盔", TimeSpan.FromHours(3)),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 45_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(8)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(8)),
                    [FacilityKey.ArmorStation] = Crafting("H09 防暴头盔", TimeSpan.FromHours(3)),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 60_000),
        ]);

        var collected = new List<FacilityKey>();
        IReadOnlyList<MarketSellRequest>? soldRequests = null;
        var report = new RunReport("定时触发");

        await _coordinator.RunSpecOpsRoundAsync(
            report,
            _ => Task.FromResult(observations.Dequeue()),
            (key, _) => { collected.Add(key); return Task.CompletedTask; },
            (fp, _, checkpoint, _, _) =>
            {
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
            default);

        Assert.Equal([FacilityKey.Workbench, FacilityKey.PharmacyLab], collected);
        Assert.Equal([FacilityKey.Workbench, FacilityKey.PharmacyLab], soldRequests!.Select(r => r.Facility).ToArray());

        string summary = report.Summary();
        Assert.DoesNotContain("制药台制造中", summary);
        Assert.Contains("制药台已领取「战地医疗箱」", summary);
        Assert.Contains("制药台已开始「战地医疗箱」", summary);
    }

    [Fact]
    public async Task CatchUp_blocked_facility_preserves_NeedsManual_across_second_final_observation()
    {
        var observations = new Queue<ObservationBatch>([
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(4)),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "H09 防暴头盔"),
                },
                "initial.png", "", ObservedAtMs: 10_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(4)),
                    [FacilityKey.ArmorStation] = Ready("H09 防暴头盔"),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 25_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(4)),
                    [FacilityKey.ArmorStation] = Idle(),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 40_000),
        ]);

        bool? afterRunBackoffFlag = null;
        var report = new RunReport("定时触发");

        await _coordinator.RunSpecOpsRoundAsync(
            report,
            _ => Task.FromResult(observations.Dequeue()),
            (_, _) => Task.CompletedTask,
            (_, _, _, _, _) => Task.FromResult(new CraftStartResult(false, null, "含需兑换材料")),
            (items, _, _) => Task.FromResult(new MarketSellBatchResult(
                items.Select(i => new MarketSellItemOutcome(i, MarketSellStatus.Listed, "已上架", 1)).ToList())),
            (willBackoff, _) => { afterRunBackoffFlag = willBackoff; return Task.CompletedTask; },
            default);

        Assert.False(afterRunBackoffFlag);
        var armor = ReloadState().For(FacilityKey.ArmorStation);
        Assert.Equal(FacilityPhase.NeedsManual, armor.Phase);
        Assert.Equal("含需兑换材料", armor.ManualReason);
        Assert.Contains("防具台受阻:含需兑换材料", report.Summary());
    }

    [Fact]
    public async Task Initial_unresolved_recovered_while_different_slot_fails_in_final_reports_final_slot_and_sets_backoff()
    {
        // 初读防具台未定，但末尾复核防具台已恢复为制造中、反而是技术中心未定；
        // 必须上报技术中心及 final.png，绝不能误报已恢复的防具台，且 ApplyAfterRun 必须收到 willEnterFailureBackoff=true。
        var observations = new Queue<ObservationBatch>([
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(4)),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "GN重型头盔"),
                },
                "initial-armor.png", "", ObservedAtMs: 10_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(4)),
                    [FacilityKey.ArmorStation] = Crafting("GN重型头盔", TimeSpan.FromHours(3)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.TechCenter] = new(SlotUnresolvedReason.TimeLikeUnparsed, 0, "0J10:00"),
                },
                "final-tech.png", "ocr-tech", ObservedAtMs: 25_000),
        ]);

        bool? afterRunBackoffFlag = null;
        var report = new RunReport("定时触发");

        var ex = await Assert.ThrowsAsync<StepFailedException>(() => _coordinator.RunSpecOpsRoundAsync(
            report,
            _ => Task.FromResult(observations.Dequeue()),
            (_, _) => Task.CompletedTask,
            (_, _, _, _, _) => Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null)),
            null,
            (willBackoff, _) => { afterRunBackoffFlag = willBackoff; return Task.CompletedTask; },
            default));

        Assert.True(afterRunBackoffFlag);
        Assert.Equal("final-tech.png", ex.ScreenshotPath);
        Assert.Contains("技术中心", ex.Message);
        Assert.DoesNotContain("防具台", ex.Message);
        Assert.Contains("防具台制造中「GN重型头盔」", report.Summary());
        Assert.Equal(FacilityPhase.Crafting, ReloadState().For(FacilityKey.ArmorStation).Phase);
    }

    [Fact]
    public async Task Disabled_facility_unresolved_in_initial_and_final_does_not_fail_enabled_round()
    {
        _plan.For(FacilityKey.TechCenter).Enabled = false;

        var observations = new Queue<ObservationBatch>([
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(4)),
                    [FacilityKey.ArmorStation] = Crafting("H09 防暴头盔", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.TechCenter] = new(SlotUnresolvedReason.NoReads, 0, ""),
                },
                "initial-disabled.png", "", ObservedAtMs: 10_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(4)),
                    [FacilityKey.ArmorStation] = Crafting("H09 防暴头盔", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.TechCenter] = new(SlotUnresolvedReason.NoReads, 0, ""),
                },
                "final-disabled.png", "", ObservedAtMs: 20_000),
        ]);

        bool? afterRunBackoffFlag = null;
        var report = new RunReport("定时触发");

        await _coordinator.RunSpecOpsRoundAsync(
            report,
            _ => Task.FromResult(observations.Dequeue()),
            (_, _) => Task.CompletedTask,
            (_, _, _, _, _) => Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null)),
            null,
            (willBackoff, _) => { afterRunBackoffFlag = willBackoff; return Task.CompletedTask; },
            default);

        Assert.False(afterRunBackoffFlag);
        Assert.DoesNotContain("技术中心", report.Summary());
        Assert.DoesNotContain("读数不确定", report.Summary());
    }

    [Fact]
    public async Task Cancellation_during_catchUp_aborts_cleanly_without_second_final_or_market_sell()
    {
        using var cts = new CancellationTokenSource();
        int observeCount = 0;
        int sellCalls = 0;
        int afterRunCalls = 0;

        var observations = new Queue<ObservationBatch>([
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(4)),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "GN重型头盔"),
                },
                "initial.png", "", ObservedAtMs: 10_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(4)),
                    [FacilityKey.ArmorStation] = Ready("GN重型头盔"),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 25_000),
        ]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _coordinator.RunSpecOpsRoundAsync(
            new RunReport("定时触发"),
            _ => { observeCount++; return Task.FromResult(observations.Dequeue()); },
            (_, _) => { cts.Cancel(); return Task.CompletedTask; },
            (_, _, _, _, _) => Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null)),
            (_, _, _) => { sellCalls++; return Task.FromResult(new MarketSellBatchResult([])); },
            (_, _) => { afterRunCalls++; return Task.CompletedTask; },
            cts.Token));

        Assert.Equal(2, observeCount);
        Assert.Equal(0, sellCalls);
        Assert.Equal(0, afterRunCalls);
        // 领取检查点在取消抛出前已落盘，防止重复领取。
        Assert.Equal(FacilityPhase.Idle, ReloadState().For(FacilityKey.ArmorStation).Phase);
    }

    [Fact]
    public async Task CatchUp_is_strictly_bounded_to_one_pass_and_persists_late_recovered_ready_slot()
    {
        // 初读：防具台未定、制药台剩 15s；第一次末尾：制药台完工(补位)、防具台仍未定；
        // 第二次末尾：防具台才恢复为可领取 → 不再无限套娃补位，落盘可领取并成功收尾，由调度器立即衔接下一轮。
        int observeCount = 0;
        var observations = new Queue<ObservationBatch>([
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromSeconds(15)),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "GN重型头盔"),
                },
                "initial.png", "", ObservedAtMs: 10_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Ready("战地医疗箱"),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "GN重型头盔"),
                },
                "final1.png", "", ObservedAtMs: 35_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(8)),
                    [FacilityKey.ArmorStation] = Ready("GN重型头盔"),
                    [FacilityKey.TechCenter] = Crafting("视点3倍瞄准镜", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>(), "", "", ObservedAtMs: 50_000),
        ]);

        var collected = new List<FacilityKey>();
        bool? afterRunBackoffFlag = null;
        var report = new RunReport("定时触发");

        await _coordinator.RunSpecOpsRoundAsync(
            report,
            _ => { observeCount++; return Task.FromResult(observations.Dequeue()); },
            (key, _) => { collected.Add(key); return Task.CompletedTask; },
            (_, _, checkpoint, _, _) =>
            {
                checkpoint(TimeSpan.FromHours(8), 1);
                return Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null));
            },
            null,
            (willBackoff, _) => { afterRunBackoffFlag = willBackoff; return Task.CompletedTask; },
            default);

        Assert.Equal(3, observeCount);
        Assert.Equal([FacilityKey.PharmacyLab], collected);
        Assert.False(afterRunBackoffFlag);
        Assert.Contains("防具台可领取「GN重型头盔」", report.Summary());
        Assert.Equal(FacilityPhase.ReadyToCollect, ReloadState().For(FacilityKey.ArmorStation).Phase);
        Assert.Equal(_clock.Now, _engine.ComputeNextRunAt(_plan, _settings));
    }

    [Fact]
    public async Task All_slots_unresolved_on_initial_observation_aborts_immediately_without_actions_or_after_run()
    {
        int collectCalls = 0, craftCalls = 0, afterRunCalls = 0;
        var allBad = new ObservationBatch(
            new Dictionary<FacilityKey, FacilityObservation>(),
            FacilityKeys.All.ToDictionary(k => k, _ => new SlotUnresolved(SlotUnresolvedReason.NoReads, 0, "")),
            "all-bad.png", "");

        var ex = await Assert.ThrowsAsync<StepFailedException>(() => _coordinator.RunSpecOpsRoundAsync(
            new RunReport("定时触发"),
            _ => Task.FromResult(allBad),
            (_, _) => { collectCalls++; return Task.CompletedTask; },
            (_, _, _, _, _) => { craftCalls++; return Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null)); },
            null,
            (_, _) => { afterRunCalls++; return Task.CompletedTask; },
            default));

        Assert.Equal("all-bad.png", ex.ScreenshotPath);
        Assert.Equal(0, collectCalls);
        Assert.Equal(0, craftCalls);
        Assert.Equal(0, afterRunCalls);
    }

    [Fact]
    public async Task Mixed_enabled_and_disabled_unresolved_in_final_fails_only_for_enabled_slot()
    {
        _plan.For(FacilityKey.TechCenter).Enabled = false;
        var observations = new Queue<ObservationBatch>([
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "GN重型头盔"),
                    [FacilityKey.TechCenter] = new(SlotUnresolvedReason.NoReads, 0, ""),
                },
                "initial-mixed.png", "", ObservedAtMs: 10_000),
            new ObservationBatch(
                new Dictionary<FacilityKey, FacilityObservation>
                {
                    [FacilityKey.Workbench] = Crafting("7.62x39mm AP", TimeSpan.FromHours(4)),
                    [FacilityKey.PharmacyLab] = Crafting("战地医疗箱", TimeSpan.FromHours(4)),
                },
                new Dictionary<FacilityKey, SlotUnresolved>
                {
                    [FacilityKey.ArmorStation] = new(SlotUnresolvedReason.NoConsensus, 1, "GN重型头盔"),
                    [FacilityKey.TechCenter] = new(SlotUnresolvedReason.NoReads, 0, ""),
                },
                "final-mixed.png", "", ObservedAtMs: 25_000),
        ]);

        bool? afterRunBackoffFlag = null;
        var report = new RunReport("定时触发");

        var ex = await Assert.ThrowsAsync<StepFailedException>(() => _coordinator.RunSpecOpsRoundAsync(
            report,
            _ => Task.FromResult(observations.Dequeue()),
            (_, _) => Task.CompletedTask,
            (_, _, _, _, _) => Task.FromResult(new CraftStartResult(true, TimeSpan.FromHours(8), null)),
            null,
            (willBackoff, _) => { afterRunBackoffFlag = willBackoff; return Task.CompletedTask; },
            default));

        Assert.True(afterRunBackoffFlag);
        Assert.Equal("final-mixed.png", ex.ScreenshotPath);
        Assert.Contains("防具台", ex.Message);
        Assert.DoesNotContain("技术中心", ex.Message);
        Assert.Contains("防具台读数不确定", report.Summary());
        Assert.DoesNotContain("技术中心", report.Summary());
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
        _coordinator.Dispose();
        (_log as IDisposable)?.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }
}
