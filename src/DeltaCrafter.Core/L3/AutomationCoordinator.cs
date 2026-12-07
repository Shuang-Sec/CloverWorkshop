using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using DeltaCrafter.Core.L2;
using Serilog;

namespace DeltaCrafter.Core.L3;

/// <summary>
/// 总编排(L3):定时循环 + 一轮执行 + 单步调试入口(见 partial)。
/// 一轮 = 就绪到大厅 → 进特勤处 → 总览一帧观察四槽位 → 逐设施 领取/开工 →
/// 末尾再观察一帧,以画面为准写调度状态(受阻设施保留「需人工」标记不被覆盖)。
/// 并发约束:同一时刻只允许一轮执行;失败中止整轮、保留游戏现场、通知并退避;
/// 「材料不足/未配置物品」是显式受阻,不算失败、不触发退避。
/// </summary>
public sealed partial class AutomationCoordinator : IDisposable
{
    private readonly LaunchFlow _launch;
    private readonly SpecOpsNavFlow _nav;
    private readonly CollectFlow _collect;
    private readonly CraftStartFlow _craft;
    private readonly AbortFlow _abort;
    private readonly CatalogScanFlow _scan;
    private readonly MarketSellFlow? _marketSell;
    private readonly ICatalogSink _catalogSink;
    private readonly ICatalogLookup _catalog;
    private readonly IAppWindowGuard _windowGuard;
    private readonly ShutdownFlow _shutdown;
    private readonly ScheduleEngine _engine;
    private readonly ScreenProbe _probe;
    private readonly GameWindowBrick _windowBrick;
    private readonly Action<bool> _setSleepActive;
    private readonly Func<AppSettings> _settings;
    private readonly Func<CraftPlanConfig> _plan;
    private readonly INotifier _notifier;
    private readonly IClock _clock;
    private readonly ILogger _log;
    private readonly SemaphoreSlim _runLock = new(1, 1);
    private readonly object _cancellationGate = new();
    private CancellationTokenSource? _runCts;
    // 仅暂停本次应用会话，不改用户保存的自动循环开关；显式执行/识别任务才恢复。
    private volatile bool _autoSchedulePaused;
    private DateTimeOffset? _networkRecoveryBackoffUntil;

    public event Action<CoordinatorStatus>? StatusChanged;
    public CoordinatorStatus Status { get; private set; } = new(EngineMode.Idle, "空闲", null);
    public bool IsRunning => _runLock.CurrentCount == 0;

    public AutomationCoordinator(LaunchFlow launch, SpecOpsNavFlow nav, CollectFlow collect,
        CraftStartFlow craft, AbortFlow abort, CatalogScanFlow scan, ICatalogSink catalogSink,
        ICatalogLookup catalogLookup, IAppWindowGuard windowGuard, ShutdownFlow shutdown,
        ScheduleEngine engine,
        ScreenProbe probe, GameWindowBrick windowBrick, SleepGuardBrick sleepGuard,
        Func<AppSettings> settings, Func<CraftPlanConfig> plan, INotifier notifier,
        IClock clock, ILogger log, MarketSellFlow? marketSell = null)
        : this(launch, nav, collect, craft, abort, scan, catalogSink, catalogLookup,
            windowGuard, shutdown, engine, probe, windowBrick, sleepGuard,
            settings, plan, notifier, clock, log, active => sleepGuard.SetActive(active), marketSell)
    {
    }

    // 把电源动作作为执行边界注入，纯逻辑测试无需创建线程或改变本机电源状态。
    internal AutomationCoordinator(LaunchFlow launch, SpecOpsNavFlow nav, CollectFlow collect,
        CraftStartFlow craft, AbortFlow abort, CatalogScanFlow scan, ICatalogSink catalogSink,
        ICatalogLookup catalogLookup, IAppWindowGuard windowGuard, ShutdownFlow shutdown,
        ScheduleEngine engine, ScreenProbe probe, GameWindowBrick windowBrick, SleepGuardBrick sleepGuard,
        Func<AppSettings> settings, Func<CraftPlanConfig> plan, INotifier notifier,
        IClock clock, ILogger log, Action<bool> setSleepActive, MarketSellFlow? marketSell = null)
    {
        _launch = launch; _nav = nav; _collect = collect; _craft = craft; _abort = abort;
        _scan = scan; _marketSell = marketSell; _catalogSink = catalogSink; _catalog = catalogLookup;
        _windowGuard = windowGuard;
        _shutdown = shutdown;
        _engine = engine; _probe = probe; _windowBrick = windowBrick; _setSleepActive = setSleepActive;
        _settings = settings; _plan = plan; _notifier = notifier; _clock = clock;
        _log = log.ForContext<AutomationCoordinator>();
    }

    /// <summary>UI 读取的设施状态快照(线程安全拷贝，并对历史 state.json 中的遗留 OCR 噪声做展示规范化)。</summary>
    public IReadOnlyList<FacilityRuntime> FacilitySnapshot()
    {
        var snapshot = _engine.SnapshotFacilities();
        foreach (var f in snapshot)
            f.ItemName = DisplayItem(f.Key, f.ItemName);
        return snapshot;
    }

    /// <summary>UI 读取的持久化待上架队列快照（线程安全拷贝并规范化展示名，防御损坏枚举值）。</summary>
    public IReadOnlyList<PendingMarketSale> PendingSalesSnapshot()
    {
        var snapshot = _engine.SnapshotPendingSales();
        foreach (var item in snapshot)
        {
            if (Enum.IsDefined(item.Facility) && !string.IsNullOrWhiteSpace(item.DisplayName))
                item.DisplayName = DisplayItem(item.Facility, item.DisplayName);
        }
        return snapshot;
    }

    public (DateTimeOffset? LastRunAt, string? Summary, bool Failed) LastRunInfo() =>
        _engine.SnapshotLastRunInfo();

    /// <summary>提前量:到点前这么多秒检查游戏是否已开,未开则预启动到大厅,
    /// 把启动器/登录/加载耗时消化在等待期里,到点即可直接收取。</summary>
    private const int PrewarmLeadSeconds = 120;
    /// <summary>未知画面按过一次 ESC 仍认不出时，自动执行暂停的分钟数。</summary>
    internal const int UnknownScreenPauseMinutes = 120;
    private DateTimeOffset? _prewarmedFor;

    /// <summary>执行闸门:更新下载/安装期间置位,拒绝一切新触发(自动调度、预启动、
    /// 手动),避免安装程序在半截制造流程中结束游戏进程。可逆:更新失败即解除。
    /// 已在执行的一轮不受影响——调用方应等其自然结束。</summary>
    private volatile bool _runsBlocked;
    public async Task BlockNewRunsAndWaitAsync(CancellationToken ct)
    {
        _runsBlocked = true;
        try
        {
            // 取得并立即释放执行锁，证明在途任务已经结束。ExecuteGuardedAsync
            // 拿锁后会再次检查闸门，因此抢在本方法之前排队的触发也无法穿透。
            await _runLock.WaitAsync(ct);
            _runLock.Release();
        }
        catch
        {
            _runsBlocked = false;
            throw;
        }
    }

    public void UnblockRuns() => _runsBlocked = false;

    /// <summary>
    /// 在两轮制造之间执行短事务。利润推荐用它等待当前轮结束并阻止新轮插入,
    /// 保证四个设施的推荐作为一个完整批次写入。
    /// </summary>
    public async Task RunBetweenRoundsAsync(Func<Task> action, CancellationToken ct)
    {
        await _runLock.WaitAsync(ct);
        try
        {
            await action();
        }
        finally
        {
            _runLock.Release();
        }
    }

    /// <summary>常驻调度循环。仅此处依据设置开合防睡眠;执行中强制防睡眠。</summary>
    public async Task RunSchedulerLoopAsync(CancellationToken appStop)
    {
        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
            while (await timer.WaitForNextTickAsync(appStop))
            {
                await MonitorIdleNetworkReconnectAsync(appStop);
                TickScheduler(appStop);
            }
        }
        catch (OperationCanceledException) { /* 应用退出 */ }
    }

    /// <summary>一次调度检查；与定时器分离，便于按同一逻辑验证停止及退避。</summary>
    internal void TickScheduler(CancellationToken appStop = default)
    {
        if (appStop.IsCancellationRequested) return;
        var s = _settings();
        bool automaticEnabled = s.AutoLoopEnabled && !_autoSchedulePaused;
        var next = _engine.ComputeNextRunAt(_plan(), s);
        _setSleepActive(IsRunning || (automaticEnabled && s.PreventSleepWhileWaiting));
        if (!IsRunning)
            Publish(_autoSchedulePaused
                ? new CoordinatorStatus(EngineMode.Idle, "自动执行已暂停，手动执行或识别任务后恢复", null)
                : automaticEnabled
                    ? new CoordinatorStatus(EngineMode.WaitingSchedule, "等待下次执行", next)
                    : new CoordinatorStatus(EngineMode.Idle, "自动循环未开启", null));
        if (automaticEnabled && next is { } n && !IsRunning && !_runsBlocked)
        {
            if (_clock.Now >= n)
                _ = ExecuteGuardedAsync("定时触发", true, true, RunRoundAsync, appStop, automaticTrigger: true);
            else if (ShouldPrewarm(_clock.Now, PrewarmAt(n), _prewarmedFor == n,
                         _windowBrick.FindGameClient(s.WindowMatch) is not null,
                         _windowBrick.HasMinimizedCandidate(s.WindowMatch)))
            {
                // 每个目标时刻只尝试一次预启动;失败会通知,正式轮到点仍会自行启动。
                _prewarmedFor = n;
                _ = PrewarmAsync(appStop);
            }
        }
    }

    /// <summary>
    /// 是否值得预启动：只在时间到、本轮还没预启动过、且**游戏已经退出**时。
    /// 游戏还在运行（哪怕最小化到任务栏）时绝不预启动——用户要求领取时间之前不要把
    /// 正在运行的游戏窗口拉起来；到点后正式轮自己会还原窗口并进入特勤处。
    /// </summary>
    internal static bool ShouldPrewarm(DateTimeOffset now, DateTimeOffset prewarmAt,
        bool alreadyPrewarmed, bool gameWindowFound, bool minimizedGameWindowExists) =>
        now >= prewarmAt && !alreadyPrewarmed && !gameWindowFound && !minimizedGameWindowExists;

    /// <summary>
    /// 预启动时刻：目标前 120 秒，但绝不早于最早一件制造的完成时刻。
    /// 预启动只把游戏带到大厅、不进特勤处，但用户要的是“倒计时结束后再去”，
    /// 所以也不应在倒计时结束前就把游戏窗口拉起来。
    /// </summary>
    internal DateTimeOffset PrewarmAt(DateTimeOffset next)
    {
        var at = next.AddSeconds(-PrewarmLeadSeconds);
        if (_engine.EarliestCraftCompletionAt(_plan()) is { } completion && completion > at)
            at = completion;
        return at;
    }

    internal static bool ShouldMonitorIdleNetworkReconnect(bool isRunning, bool runsBlocked) =>
        !isRunning && !runsBlocked;

    private async Task MonitorIdleNetworkReconnectAsync(CancellationToken ct)
    {
        if (!ShouldMonitorIdleNetworkReconnect(IsRunning, _runsBlocked)
            || !_settings().AutoLoopEnabled || _autoSchedulePaused) return;
        if (!await _runLock.WaitAsync(0, ct)) return;
        bool disconnected = false;
        try
        {
            if (_runsBlocked || _autoSchedulePaused || !_settings().AutoLoopEnabled) return;
            var game = _windowBrick.FindGameClient(_settings().WindowMatch);
            if (game is null || !_windowBrick.IsForeground(game.Hwnd)) return;
            disconnected = await _probe.PollIdleNetworkReconnectAsync(game.Hwnd, ct);
        }
        catch (StepFailedException ex)
        {
            _log.Debug("空闲断线观察中断:{Reason}", ex.Message);
        }
        finally { _runLock.Release(); }
        if (!disconnected || (_networkRecoveryBackoffUntil is { } until && until > _clock.Now)) return;
        _networkRecoveryBackoffUntil = _clock.Now.AddMinutes(Math.Max(1, _settings().FailureRetryMinutes));
        // 恢复连接与制造分开：制造的失败退避和材料购买次数不被后台重连清除。
        var report = await ExecuteGuardedAsync("空闲断线恢复", false, true, async (result, token) =>
        {
            await _launch.EnsureLobbyAsync(token);
            result.Add("游戏连接已恢复，制造继续按原定调度执行");
        }, ct, automaticTrigger: true);
        if (!report.HasFailure) _networkRecoveryBackoffUntil = null;
    }

    /// <summary>预启动:只把游戏带到大厅就收手,不进特勤处、不动任何设施。
    /// 占用与正式轮相同的执行闸门——预启动未完成时到点的正式轮会顺延到它结束后立即开始。</summary>
    private Task<RunReport> PrewarmAsync(CancellationToken external) =>
        ExecuteGuardedAsync("预启动游戏", affectsSchedule: false, requiresCalibration: true,
            async (report, ct) =>
            {
                Publish(new CoordinatorStatus(EngineMode.Running, "预启动游戏(提前上号等待到点)…", null));
                await _launch.EnsureLobbyAsync(ct);
                report.Add("游戏已预启动至大厅,等待到点执行");
            }, external, automaticTrigger: true);

    public void RequestStop()
    {
        CancellationTokenSource? running;
        lock (_cancellationGate)
        {
            _autoSchedulePaused = true;
            running = _runCts;
        }
        try { running?.Cancel(); }
        catch (ObjectDisposedException) { /* 本轮恰好已退出，暂停标记仍有效。 */ }
    }

    /// <summary>中止指定设施的当前制造(总览页「取消」)。成功后把该设施置为空闲,
    /// 下一轮会按(修正后的)计划重新开工。不自动关游戏——留给用户核对/改物品。</summary>
    public Task<RunReport> AbortFacilityAsync(FacilityKey key) =>
        ExecuteGuardedAsync($"中止{FacilityKeys.DisplayName(key)}",
            affectsSchedule: false, requiresCalibration: true, async (report, ct) =>
            {
                var launch = await _launch.EnsureLobbyAsync(ct);
                await _nav.EnterSpecOpsAsync(launch.Hwnd, ct);
                var result = await _abort.AbortAsync(launch.Hwnd, key, ct);
                if (result.Aborted)
                    _engine.RecordObservation(key, FacilityPhase.Idle, "", null, null);
                report.Add(result.Message);
            });

    public Task<RunReport> RunOnceAsync(string trigger, CancellationToken external) =>
        ExecuteGuardedAsync(trigger, affectsSchedule: true, requiresCalibration: true,
            RunRoundAsync, external, resumeAutomatic: true);

    /// <summary>「识别当前任务」:上号观察四个设施,把画面上的状态/物品/剩余时间原样写入调度,
    /// 不领取、不开工。面向首次接管——特勤处里已有制造中的任务时,先同步进度再进入循环;
    /// 画面即事实:之前的「需人工」标记也会被本次观察结果覆盖。结束后按设置处置游戏。</summary>
    public Task<RunReport> SyncFacilitiesAsync(string trigger, CancellationToken external) =>
        ExecuteGuardedAsync(trigger, affectsSchedule: true, requiresCalibration: true,
            SyncRoundAsync, external, resumeAutomatic: true);

    private async Task SyncRoundAsync(RunReport report, CancellationToken ct)
    {
        _engine.MarkRunStarted();
        Publish(new CoordinatorStatus(EngineMode.Running, "启动/定位游戏…", null));
        var launch = await _launch.EnsureLobbyAsync(ct);
        Publish(new CoordinatorStatus(EngineMode.Running, "进入特勤处…", null));
        await _nav.EnterSpecOpsAsync(launch.Hwnd, ct);

        Publish(new CoordinatorStatus(EngineMode.Running, "识别设施状态…", null));
        var batch = await _collect.ObserveAllDetailedAsync(launch.Hwnd, ct);
        if (batch.Agreed.Count == 0)
            throw new StepFailedException("观察设施状态", batch.Message, batch.DiagnosticPng, batch.DiagnosticText);
        foreach (var key in FacilityKeys.All)
        {
            string name = FacilityKeys.DisplayName(key);
            if (!batch.Agreed.TryGetValue(key, out var o))
            {
                // 读不准就保留上次状态：空白或猜测会覆盖真实在制任务。
                _log.Warning("{Facility} 观察未判定，保留上次状态:{Reason}",
                    name, batch.Unresolved[key].Reason);
                report.Add($"{name}读数不确定，已保留上次状态");
                continue;
            }
            string item = DisplayItem(key, o.ItemName);
            _engine.RecordObservation(key, o.Phase, item,
                o.Phase == FacilityPhase.Crafting && o.Remaining is { } r ? _clock.Now + r : null,
                null);
            report.Add(o.Phase switch
            {
                FacilityPhase.Crafting =>
                    $"{name}制造中{(item.Length > 0 ? $"「{item}」" : "")}(剩余 {Fmt(o.Remaining!.Value)})",
                FacilityPhase.ReadyToCollect => $"{name}可领取「{item}」",
                _ => $"{name}空闲",
            });
        }

        await ApplyAfterRunAsync(launch.Hwnd, ct, willEnterFailureBackoff: !batch.IsComplete);
        if (!batch.IsComplete)
            throw new StepFailedException("观察设施状态", batch.Message, batch.DiagnosticPng, batch.DiagnosticText);
    }

    /// <summary>
    /// 判定本轮结束时是否应保持游戏打开以直接衔接下一轮。
    /// 若本轮即将抛出失败并进入失败退避（如 30 分钟），下一轮绝不在 90 秒内，
    /// 不得误判“下一轮已在眼前”而跳过收尾处置或输出矛盾日志。
    /// </summary>
    internal static bool ShouldKeepGameOpenForImminentRun(
        bool autoLoopEnabled,
        DateTimeOffset? nextRunAt,
        DateTimeOffset now,
        bool willEnterFailureBackoff) =>
        autoLoopEnabled && !willEnterFailureBackoff && nextRunAt is { } next && next <= now.AddSeconds(90);

    /// <summary>一轮结束时的游戏处置。自动循环开启且下一轮已迫在眉睫(≤90 秒,
    /// 如识别发现有设施可领取)时保持游戏打开直接衔接,避免「刚关就重开」的空转;
    /// 其余情况按「收取后行为」设置处置。</summary>
    private async Task ApplyAfterRunAsync(nint hwnd, CancellationToken ct, bool willEnterFailureBackoff = false)
    {
        var s = _settings();
        var next = _engine.ComputeNextRunAt(_plan(), s);
        if (ShouldKeepGameOpenForImminentRun(s.AutoLoopEnabled, next, _clock.Now, willEnterFailureBackoff))
        {
            _log.Information("下一轮已在眼前({Next:HH:mm:ss}),保持游戏打开直接衔接。", next!.Value);
            return;
        }
        await _shutdown.ApplyAsync(s.AfterRun, hwnd, ct);
    }

    /// <summary>
    /// 计算初读与末尾复核之间的流逝时长：优先采用两次观察内部各自在剩余时间补偿处采集的精确单调时间戳
    /// （规避初读不完整时 DumpAsync 截屏/全文 OCR 耗时引入的基准漂移），若为未填时间戳的合成批次则回退到外部单调时钟。
    /// </summary>
    internal static TimeSpan ComputeElapsedBetweenObservations(
        ObservationBatch initial,
        long fallbackInitialMs,
        ObservationBatch final,
        long fallbackFinalMs)
    {
        long deltaMs = initial.ObservedAtMs > 0 && final.ObservedAtMs > 0
            ? final.ObservedAtMs - initial.ObservedAtMs
            : fallbackFinalMs - fallbackInitialMs;
        return TimeSpan.FromMilliseconds(deltaMs);
    }

    /// <summary>
    /// 在仍在特勤处总览页时，挑选可做一次有界补位处理的启用工位：
    /// 1) 本轮初读未判定、但末尾复核已稳定确认为「可领取/空闲」的工位；
    /// 2) 本轮初读为「制造中」、且按实际流逝时间已自然完工并在末尾复核稳定确认为「可领取」的工位。
    /// 绝不重复处理本轮初读已领取/开工或已受阻的工位，也绝不对仍有较长剩余时间的制造中工位误触发。
    /// </summary>
    internal static IReadOnlyList<(FacilityPlan Plan, FacilityObservation Observation)> SelectCatchUpFacilities(
        CraftPlanConfig plan,
        ObservationBatch initial,
        ObservationBatch final,
        IReadOnlySet<FacilityKey> blocked,
        TimeSpan elapsedSinceInitial)
    {
        var result = new List<(FacilityPlan Plan, FacilityObservation Observation)>();
        foreach (var fp in plan.Facilities)
        {
            if (!fp.Enabled || blocked.Contains(fp.Key)) continue;
            if (!final.Agreed.TryGetValue(fp.Key, out var finalObs)) continue;
            if (initial.Unresolved.ContainsKey(fp.Key))
            {
                if (finalObs.Phase is FacilityPhase.ReadyToCollect or FacilityPhase.Idle)
                    result.Add((fp, finalObs));
                continue;
            }
            if (elapsedSinceInitial >= TimeSpan.Zero &&
                initial.Agreed.TryGetValue(fp.Key, out var initialObs) &&
                initialObs.Phase == FacilityPhase.Crafting &&
                initialObs.Remaining is { } remaining &&
                finalObs.Phase == FacilityPhase.ReadyToCollect &&
                remaining.TotalSeconds <= elapsedSinceInitial.TotalSeconds + CollectFlow.CraftCompletionGraceSeconds)
            {
                result.Add((fp, finalObs));
            }
        }
        return result;
    }

    /// <summary>
    /// 判定本轮最终是否仍存在未恢复的启用工位观察缺陷：
    /// 末尾复核（含补位后复核）即为本轮落盘与现场证据的权威基准；仅当末尾仍存在已启用工位未判定时，
    /// 才返回包含这些未判定启用工位的批次并触发失败退避。绝不因开头瞬态未定（末尾已恢复）误报旧工位，
    /// 也不让未启用工位的未判定拖累已启用工位进入 30 分钟退避。
    /// </summary>
    internal static ObservationBatch? SelectIncompleteObservation(
        CraftPlanConfig plan,
        ObservationBatch final)
    {
        if (final.IsComplete)
            return null;
        var enabledUnresolved = final.Unresolved
            .Where(entry => plan.For(entry.Key).Enabled)
            .ToDictionary(entry => entry.Key, entry => entry.Value);
        if (enabledUnresolved.Count == 0)
            return null;
        if (enabledUnresolved.Count == final.Unresolved.Count)
            return final;
        return final with { Unresolved = enabledUnresolved };
    }

    /// <summary>持久化待上架条目的最大留存时长；超过后在进入交易行前清理，避免长期停机重启误卖陈旧库存。</summary>
    internal static readonly TimeSpan PendingSaleMaxAge = TimeSpan.FromHours(72);

    /// <summary>单设施开工失败隔离判定，委托至 L2 CraftStartFlow 统一规则。</summary>
    internal static bool IsIsolatableCraftStartFailure(Exception ex) =>
        CraftStartFlow.IsIsolatableCraftFailure(ex);

    private async Task<(bool Acted, bool ScreenHealthy)> ProcessActionableFacilityAsync(
        FacilityPlan fp,
        FacilityObservation obs,
        AppSettings currentSettings,
        RunReport report,
        HashSet<FacilityKey> blocked,
        HashSet<FacilityKey> failedFacilities,
        List<(FacilityKey Key, StepFailedException Error)> isolatedCraftFailures,
        Func<FacilityKey, CancellationToken, Task> collectAsync,
        Func<FacilityPlan, bool, Action<TimeSpan?, int?>, Action<int>, CancellationToken, Task<CraftStartResult>> startCraftAsync,
        Func<CancellationToken, Task<bool>> recoverToSpecOpsHomeAsync,
        CancellationToken ct)
    {
        string name = FacilityKeys.DisplayName(fp.Key);
        bool autoReplenishMaterials = currentSettings.AutoReplenishMaterials;
        switch (obs.Phase)
        {
            case FacilityPhase.ReadyToCollect:
                Publish(new CoordinatorStatus(EngineMode.Running, $"处理{name}…", null));
                string? assistantCraftedItem = _engine.GetLastAssistantCraftedItem(fp.Key);
                int? assistantCraftedQty = _engine.GetLastAssistantCraftedQuantity(fp.Key);
                string collectedDisplay = DisplayItem(fp.Key, obs.ItemName);
                MarketSellRequest? pendingSale = null;
                string protectReason = "";
                if (currentSettings.AutoSellCraftedItems && fp.AutoSell)
                {
                    pendingSale = TryCreateAutoSellRequest(fp, collectedDisplay, obs.ItemName,
                        assistantCraftedItem, assistantCraftedQty, out protectReason);
                }

                bool screenHealthyAfterCollect = true;
                await CompleteCollectionAsync(fp.Key,
                    () => collectAsync(fp.Key, ct),
                    pendingSale,
                    async () =>
                    {
                        report.Add($"{name}已领取「{collectedDisplay}」");
                        if (pendingSale is null && protectReason.Length > 0)
                        {
                            _log.Warning("{Facility}自动上架已拦截保护:{Reason}", name, protectReason);
                            report.Add($"{name}{protectReason}");
                        }
                        screenHealthyAfterCollect = await TryStartCraftIsolatedAsync(
                            fp, autoReplenishMaterials, report, blocked, failedFacilities,
                            isolatedCraftFailures, startCraftAsync, recoverToSpecOpsHomeAsync, ct);
                    }, ct);
                return (true, screenHealthyAfterCollect);
            case FacilityPhase.Idle:
                Publish(new CoordinatorStatus(EngineMode.Running, $"处理{name}…", null));
                bool screenHealthy = await TryStartCraftIsolatedAsync(
                    fp, autoReplenishMaterials, report, blocked, failedFacilities,
                    isolatedCraftFailures, startCraftAsync, recoverToSpecOpsHomeAsync, ct);
                return (true, screenHealthy);
            default:
                return (false, true);
        }
    }

    private async Task<bool> TryStartCraftIsolatedAsync(
        FacilityPlan fp,
        bool autoReplenishMaterials,
        RunReport report,
        HashSet<FacilityKey> blocked,
        HashSet<FacilityKey> failedFacilities,
        List<(FacilityKey Key, StepFailedException Error)> isolatedCraftFailures,
        Func<FacilityPlan, bool, Action<TimeSpan?, int?>, Action<int>, CancellationToken, Task<CraftStartResult>> startCraftAsync,
        Func<CancellationToken, Task<bool>> recoverToSpecOpsHomeAsync,
        CancellationToken ct)
    {
        try
        {
            await StartCraftForAsync(fp, autoReplenishMaterials, report, blocked, startCraftAsync, ct);
            return true;
        }
        catch (StepFailedException ex) when (IsIsolatableCraftStartFailure(ex))
        {
            string name = FacilityKeys.DisplayName(fp.Key);
            failedFacilities.Add(fp.Key);
            isolatedCraftFailures.Add((fp.Key, ex));
            report.Add($"{name}开工失败({ex.StepName})");
            _log.Warning(ex, "{Facility}开工发生可隔离步骤失败，尝试退回特勤处总览以便继续其余流程及上架已领取产物。", name);
            bool recovered = await recoverToSpecOpsHomeAsync(ct);
            if (!recovered)
                _log.Warning("{Facility}开工失败后未能安全退回特勤处总览，停止本轮后续操作（已领取产物已持久化，下轮将自动补卖）。", name);
            return recovered;
        }
    }

    private static StepFailedException BuildRoundCraftFailureException(
        IReadOnlyList<(FacilityKey Key, StepFailedException Error)> failures)
    {
        if (failures.Count == 1)
            return failures[0].Error;
        var first = failures[0].Error;
        string details = string.Join("；", failures.Select(f => $"{FacilityKeys.DisplayName(f.Key)}:{f.Error.Message}"));
        return new StepFailedException(first.StepName, $"多个设施开工失败：{details}",
            first.ScreenshotPath, first.OcrDump, first);
    }

    private static List<MarketSellRequest> BuildPendingSaleRequests(IReadOnlyList<PendingMarketSale> sales) =>
        sales.Select(s => new MarketSellRequest(
            s.Facility,
            s.DisplayName,
            s.MatchName,
            ExpectedPresetName: s.ExpectedPresetName,
            ExpectedPresetMatchName: s.ExpectedPresetMatchName,
            DesiredQuantity: s.DesiredQuantity,
            PendingSaleId: s.Id)).ToList();

    private void ReconcilePendingSaleOutcome(MarketSellItemOutcome outcome)
    {
        if (outcome.Request.PendingSaleId is not { Length: > 0 } id)
            return;
        if (!MarketSellFlow.ShouldRemovePendingSale(outcome))
            return;
        _engine.RemovePendingSale(id);
    }

    private void AppendPassiveObservationReport(RunReport report, FacilityKey key, FacilityObservation obs)
    {
        string name = FacilityKeys.DisplayName(key);
        report.Add(obs.Phase switch
        {
            FacilityPhase.Crafting when obs.Remaining is { } rem =>
                $"{name}制造中「{DisplayItem(key, obs.ItemName)}」(剩余 {Fmt(rem)})",
            FacilityPhase.Crafting =>
                $"{name}制造中「{DisplayItem(key, obs.ItemName)}」",
            FacilityPhase.ReadyToCollect =>
                $"{name}可领取「{DisplayItem(key, obs.ItemName)}」",
            FacilityPhase.Idle =>
                $"{name}空闲",
            _ => $"{name}读数不确定，保留上次状态，本轮不动作",
        });
    }

    private async Task RunRoundAsync(RunReport report, CancellationToken ct)
    {
        _engine.MarkRunStarted();
        Publish(new CoordinatorStatus(EngineMode.Running, "启动/定位游戏…", null));
        var launch = await _launch.EnsureLobbyAsync(ct);
        Publish(new CoordinatorStatus(EngineMode.Running, "进入特勤处…", null));
        await _nav.EnterSpecOpsAsync(launch.Hwnd, ct);

        await RunSpecOpsRoundCoreAsync(
            report,
            token => _collect.ObserveAllDetailedAsync(launch.Hwnd, token),
            (key, token) => _collect.CollectAsync(launch.Hwnd, key, token),
            (fp, autoReplenish, checkpoint, onBatchQty, token) => _craft.StartAsync(
                launch.Hwnd, fp.Key, fp.SearchName, fp.ItemName,
                autoReplenish, token, checkpoint, onBatchQuantityObserved: onBatchQty),
            _marketSell is null
                ? null
                : (items, steps, onItemResolved, token) => _marketSell.SellBatchAsync(
                    launch.Hwnd, items, steps, dryRun: false,
                    onItemResolved: onItemResolved,
                    ct: token),
            (willEnterFailureBackoff, token) => ApplyAfterRunAsync(launch.Hwnd, token, willEnterFailureBackoff),
            ct,
            token => _craft.RecoverToSpecOpsHomeAsync(launch.Hwnd, token));
    }

    /// <summary>
    /// 特勤处单轮执行编排边界（初读 → 主循环领取/续造(含单设施开工失败隔离与待售持久化) →
    /// 末尾观察 → 最多 1 次有界补位与复核 → 摘要汇总 → 交易行统一断点续卖 → 失败退避与收尾处置），
    /// 通过依赖注入委托供单元测试端到端回归真实控制流。
    /// </summary>
    internal Task RunSpecOpsRoundAsync(
        RunReport report,
        Func<CancellationToken, Task<ObservationBatch>> observeAsync,
        Func<FacilityKey, CancellationToken, Task> collectAsync,
        Func<FacilityPlan, bool, Action<TimeSpan?, int?>, Action<int>, CancellationToken, Task<CraftStartResult>> startCraftAsync,
        Func<IReadOnlyList<MarketSellRequest>, int, CancellationToken, Task<MarketSellBatchResult>>? sellBatchAsync,
        Func<bool, CancellationToken, Task> applyAfterRunAsync,
        CancellationToken ct,
        Func<CancellationToken, Task<bool>>? recoverToSpecOpsHomeAsync = null) =>
        RunSpecOpsRoundCoreAsync(
            report,
            observeAsync,
            collectAsync,
            startCraftAsync,
            sellBatchAsync is null
                ? null
                : (items, steps, _, token) => sellBatchAsync(items, steps, token),
            applyAfterRunAsync,
            ct,
            recoverToSpecOpsHomeAsync);

    internal async Task RunSpecOpsRoundCoreAsync(
        RunReport report,
        Func<CancellationToken, Task<ObservationBatch>> observeAsync,
        Func<FacilityKey, CancellationToken, Task> collectAsync,
        Func<FacilityPlan, bool, Action<TimeSpan?, int?>, Action<int>, CancellationToken, Task<CraftStartResult>> startCraftAsync,
        Func<IReadOnlyList<MarketSellRequest>, int, Action<MarketSellItemOutcome>, CancellationToken, Task<MarketSellBatchResult>>? sellBatchAsync,
        Func<bool, CancellationToken, Task> applyAfterRunAsync,
        CancellationToken ct,
        Func<CancellationToken, Task<bool>>? recoverToSpecOpsHomeAsync = null)
    {
        var plan = _plan().CreateExecutionSnapshot();
        var currentSettings = _settings();
        var blocked = new HashSet<FacilityKey>();
        var failedFacilities = new HashSet<FacilityKey>();
        var isolatedCraftFailures = new List<(FacilityKey Key, StepFailedException Error)>();
        var acted = new HashSet<FacilityKey>();
        var recoverAsync = recoverToSpecOpsHomeAsync ?? (_ => Task.FromResult(true));

        Publish(new CoordinatorStatus(EngineMode.Running, "观察设施状态…", null));
        var batch = await observeAsync(ct);
        long fallbackInitialMs = Environment.TickCount64;
        if (batch.Agreed.Count == 0)
            throw new StepFailedException("观察设施状态", batch.Message, batch.DiagnosticPng, batch.DiagnosticText);

        // 先保存这一帧已确认的事实；后续某个工位受阻时，其他工位也不再显示旧周期。
        // 未判定工位不写盘：保留上次运行态，避免用空白覆盖真实在制任务。
        foreach (var fp in plan.Facilities.Where(f => f.Enabled && batch.Agreed.ContainsKey(f.Key)))
            RecordFinalObservation(fp, batch.Agreed[fp.Key]);
        if (!batch.IsComplete)
            _log.Warning("观察不完整:{Message}", batch.Message);

        bool screenHealthy = true;
        foreach (var fp in plan.Facilities.Where(f => f.Enabled))
        {
            ct.ThrowIfCancellationRequested();
            if (!batch.Agreed.TryGetValue(fp.Key, out var obs))
                continue; // 未判定：本轮不领取、不开工，绝不按猜测点击
            var (didAct, stillHealthy) = await ProcessActionableFacilityAsync(
                fp, obs, currentSettings, report, blocked, failedFacilities, isolatedCraftFailures,
                collectAsync, startCraftAsync, recoverAsync, ct);
            if (didAct)
                acted.Add(fp.Key);
            if (!stillHealthy)
            {
                screenHealthy = false;
                break;
            }
        }

        ObservationBatch? final = null;
        if (screenHealthy)
        {
            // 末尾统一观察:以画面为准写调度状态;受阻设施跳过,保留 NeedsManual 不被覆盖。
            // 末尾观察不完整的工位同样保留本轮开头的已确认读数之后的运行态，绝不写猜测值。
            final = await observeAsync(ct);
            long fallbackFinalMs = Environment.TickCount64;
            var elapsedSinceInitial = ComputeElapsedBetweenObservations(batch, fallbackInitialMs, final, fallbackFinalMs);
            foreach (var fp in plan.Facilities.Where(f =>
                         f.Enabled && !blocked.Contains(f.Key) && final.Agreed.ContainsKey(f.Key)))
            {
                RecordFinalObservation(fp, final.Agreed[fp.Key]);
            }

            // 仍在特勤处总览页时，对「开头瞬态未定但末尾已确认可领取/空闲」或「本轮处理期间自然完工」的工位
            // 执行最多 1 次有界补位处理，随后复核状态，避免遗留待领取工位或误触发 30 分钟失败退避。
            var skipCatchUp = new HashSet<FacilityKey>(blocked);
            skipCatchUp.UnionWith(failedFacilities);
            var catchUp = SelectCatchUpFacilities(plan, batch, final, skipCatchUp, elapsedSinceInitial);
            if (catchUp.Count > 0)
            {
                _log.Information("特勤处末尾复核发现 {Count} 个待处理工位({Facilities})，直接补位执行。",
                    catchUp.Count, string.Join("、", catchUp.Select(c => FacilityKeys.DisplayName(c.Plan.Key))));
                foreach (var (fp, obs) in catchUp)
                {
                    ct.ThrowIfCancellationRequested();
                    var (didAct, stillHealthy) = await ProcessActionableFacilityAsync(
                        fp, obs, currentSettings, report, blocked, failedFacilities, isolatedCraftFailures,
                        collectAsync, startCraftAsync, recoverAsync, ct);
                    if (didAct)
                        acted.Add(fp.Key);
                    if (!stillHealthy)
                    {
                        screenHealthy = false;
                        break;
                    }
                }
                if (screenHealthy)
                {
                    final = await observeAsync(ct);
                    foreach (var fp in plan.Facilities.Where(f =>
                                 f.Enabled && !blocked.Contains(f.Key) && final.Agreed.ContainsKey(f.Key)))
                    {
                        RecordFinalObservation(fp, final.Agreed[fp.Key]);
                    }
                }
            }
        }

        // 汇总本轮未执行领取/续造动作的启用工位最终状态：
        // 已在主循环或补位处理过的工位不重复汇报“制造中”；优先展示末尾权威复核，末尾未定则回退初读或标明不确定。
        foreach (var fp in plan.Facilities.Where(f => f.Enabled && !acted.Contains(f.Key)))
        {
            string name = FacilityKeys.DisplayName(fp.Key);
            if (final is not null && final.Agreed.TryGetValue(fp.Key, out var finalObs))
            {
                AppendPassiveObservationReport(report, fp.Key, finalObs);
            }
            else if (batch.Agreed.TryGetValue(fp.Key, out var initialObs))
            {
                AppendPassiveObservationReport(report, fp.Key, initialObs);
            }
            else
            {
                report.Add($"{name}读数不确定，保留上次状态，本轮不动作");
            }
        }

        // 全部工位领取、续造并落盘完成后，从持久化待售队列（state.json）统一拉取本轮刚领取及历史未完成上架的产物；
        // 即便某个设施本轮开工发生可隔离异常（且已安全退回总览），也不影响立刻把已领取产物送去交易行上架。
        // 若画面未能安全恢复则保留失败现场供人工核对，持久化队列会在下一轮自动补卖。
        if (screenHealthy && sellBatchAsync is not null && currentSettings.AutoSellCraftedItems)
        {
            var pruned = _engine.PrunePendingSales(plan, PendingSaleMaxAge);
            foreach (var (sale, reason) in pruned)
            {
                _log.Information("已从持久化待售队列清理 {Facility}「{Item}」:{Reason}。",
                    FacilityKeys.DisplayName(sale.Facility), sale.DisplayName, reason);
            }

            var pendingRequests = BuildPendingSaleRequests(_engine.SnapshotPendingSales());
            if (pendingRequests.Count > 0)
            {
                BackfillSaleRequestQuantities(pendingRequests, (display, match) =>
                {
                    int? resolved = _engine.ResolveKnownRecipeBatchQuantity(display, match);
                    if (resolved is > 0)
                        _log.Information("已为待上架「{Item}」补齐单次制造目标数量:*{Qty}。", display, resolved.Value);
                    return resolved;
                });
                foreach (var req in pendingRequests)
                {
                    if (req.PendingSaleId is { Length: > 0 } id && req.DesiredQuantity is >= 1 and <= 999)
                        _engine.UpdatePendingSaleQuantity(id, req.DesiredQuantity.Value);
                }
                await RunAutoSellStageAsync(sellBatchAsync, pendingRequests, report, ct);
            }
        }

        var incomplete = screenHealthy && final is not null ? SelectIncompleteObservation(plan, final) : null;
        bool hasRoundFailure = isolatedCraftFailures.Count > 0 || incomplete is not null;
        if (screenHealthy)
            await applyAfterRunAsync(hasRoundFailure, ct);
        if (isolatedCraftFailures.Count > 0)
        {
            if (incomplete is not null)
            {
                _log.Warning("本轮同时存在末尾观察未判定工位:{Message}", incomplete.Message);
                report.Add($"末尾观察不完整({incomplete.Message})");
            }
            throw BuildRoundCraftFailureException(isolatedCraftFailures);
        }
        // 若末尾复核仍存在未判定的启用工位，保留退避与通知语义，避免"有空闲工位但状态读不准"时陷入密集重试。
        if (incomplete is not null)
            throw new StepFailedException("观察设施状态", incomplete.Message,
                incomplete.DiagnosticPng, incomplete.DiagnosticText);
    }

    /// <summary>将末尾真实观察落盘；未读到名称时保留未知，不能用下次计划冒充在制品。</summary>
    internal void RecordFinalObservation(FacilityPlan plan, FacilityObservation observation)
    {
        string item = DisplayItem(plan.Key, observation.ItemName);
        _engine.RecordObservation(plan.Key, observation.Phase, item,
            observation.Phase == FacilityPhase.Crafting && observation.Remaining is { } remaining
                ? _clock.Now + remaining : null,
            null);
    }

    /// <summary>领取与后续开工之间的实际事务边界，供落盘失败和取消回归验证。</summary>
    internal Task CompleteCollectionAsync(FacilityKey key, Func<Task> collect,
        Func<Task> continueCraft, CancellationToken ct) =>
        CompleteCollectionAsync(key, collect, pendingSale: null, continueCraft, ct);

    internal async Task CompleteCollectionAsync(FacilityKey key, Func<Task> collect,
        MarketSellRequest? pendingSale, Func<Task> continueCraft, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await collect();
        // 领取成功不可回滚：原子保存空闲状态、清空旧开工记录并持久化通过白名单核验的待上架项，
        // 再做可能因仓库、材料、异常或取消而失败的后续开工动作。
        var savedSale = _engine.RecordCollectionCheckpoint(key, pendingSale);
        if (savedSale is not null)
        {
            _log.Information("{Facility}领取检查点已保存:当前空闲，待上架「{Item}」{QtyHint}已写入持久化队列。",
                FacilityKeys.DisplayName(key), savedSale.DisplayName,
                savedSale.DesiredQuantity is > 0 ? $"(*{savedSale.DesiredQuantity})" : "");
        }
        else
        {
            _log.Information("{Facility}领取检查点已保存:当前空闲，等待下一次开工。", FacilityKeys.DisplayName(key));
        }
        ct.ThrowIfCancellationRequested();
        await continueCraft();
    }

    /// <summary>
    /// 手动制造贵重物品防误卖红线（纯函数，L3 第一道预设白名单闸门）：
    /// - 自定义模式：仅允许上架与当前手选预设（ItemName / SearchName）严格全名一致的产物；
    /// - 利润推荐模式：允许上架与「当前推荐 ∪ 最近 5 轮推荐历史 ∪ 本轮助手亲手开工物品」任一严格全名一致的产物，
    ///   解决「开工时推荐 A、制造完成时榜单已切为 B」的场景；凡与上述白名单均不符的产物（如用户手动制造的贵重品）
    ///   或名称未识别清楚的产物，一律保护留仓拒卖并显式记录原因。
    /// </summary>
    internal static MarketSellRequest? TryCreateAutoSellRequest(
        FacilityPlan plan,
        string collectedDisplay,
        string collectedRaw,
        out string protectReason) =>
        TryCreateAutoSellRequest(plan, collectedDisplay, collectedRaw, lastAssistantCraftedItem: null, out protectReason);

    internal static MarketSellRequest? TryCreateAutoSellRequest(
        FacilityPlan plan,
        string collectedDisplay,
        string collectedRaw,
        string? lastAssistantCraftedItem,
        out string protectReason) =>
        TryCreateAutoSellRequest(plan, collectedDisplay, collectedRaw, lastAssistantCraftedItem,
            lastAssistantCraftedQuantity: null, out protectReason);

    internal static MarketSellRequest? TryCreateAutoSellRequest(
        FacilityPlan plan,
        string collectedDisplay,
        string collectedRaw,
        string? lastAssistantCraftedItem,
        int? lastAssistantCraftedQuantity,
        out string protectReason)
    {
        protectReason = "";
        if (!plan.AutoSell)
            return null;

        if (string.IsNullOrWhiteSpace(collectedDisplay) && string.IsNullOrWhiteSpace(collectedRaw))
        {
            protectReason = "刚领取物品名称未识别清楚，已保护留仓未上架";
            return null;
        }

        // 构建允许自动上架的白名单条目（DisplayName, MatchName）。
        var allowedEntries = new List<(string Display, string Match)>();
        if (!string.IsNullOrWhiteSpace(plan.ItemName))
            allowedEntries.Add((plan.ItemName, plan.SearchName));

        if (plan.Mode != CraftMode.Custom)
        {
            if (!string.IsNullOrWhiteSpace(lastAssistantCraftedItem))
                allowedEntries.Add((lastAssistantCraftedItem.Trim(), lastAssistantCraftedItem.Trim()));
            foreach (string recent in plan.RecentRecommendedItems.Take(FacilityPlan.MaxRecentRecommendedItems))
            {
                if (!string.IsNullOrWhiteSpace(recent))
                    allowedEntries.Add((recent.Trim(), recent.Trim()));
            }
        }

        if (allowedEntries.Count == 0)
        {
            protectReason = "未配置制造预设，刚领取物品已保护留仓未上架";
            return null;
        }

        // 仅当刚领取物品确实匹配最近一次由助手亲手开工的物品时，附带其记录的单次制造产量（如 *150 / *4）。
        int? resolvedBatchQty = null;
        if (lastAssistantCraftedQuantity is > 0 && !string.IsNullOrWhiteSpace(lastAssistantCraftedItem) &&
            ((!string.IsNullOrWhiteSpace(collectedDisplay) &&
              ScreenProbe.MatchesTargetItemName(collectedDisplay, lastAssistantCraftedItem, lastAssistantCraftedItem)) ||
             (!string.IsNullOrWhiteSpace(collectedRaw) &&
              ScreenProbe.MatchesTargetItemName(collectedRaw, lastAssistantCraftedItem, lastAssistantCraftedItem))))
        {
            resolvedBatchQty = lastAssistantCraftedQuantity;
        }

        foreach (var (display, match) in allowedEntries)
        {
            bool matched =
                (!string.IsNullOrWhiteSpace(collectedDisplay) &&
                 ScreenProbe.MatchesTargetItemName(collectedDisplay, display, match)) ||
                (!string.IsNullOrWhiteSpace(collectedRaw) &&
                 ScreenProbe.MatchesTargetItemName(collectedRaw, display, match));
            if (matched)
            {
                return new MarketSellRequest(
                    plan.Key,
                    display,
                    match,
                    ExpectedPresetName: display,
                    ExpectedPresetMatchName: match,
                    DesiredQuantity: resolvedBatchQty);
            }
        }

        string shown = string.IsNullOrWhiteSpace(collectedDisplay) ? collectedRaw : collectedDisplay;
        protectReason = plan.Mode == CraftMode.Custom
            ? $"刚领取的「{shown}」与计划预设「{plan.ItemName}」不一致(疑似手动制造)，已保护留仓绝不上架"
            : $"刚领取的「{shown}」与当前及近 {FacilityPlan.MaxRecentRecommendedItems} 轮推荐物品均不一致(疑似手动制造)，已保护留仓绝不上架";
        return null;
    }

    /// <summary>
    /// 交易行自动上架阶段隔离边界：
    /// 总开关关闭时零调用；每件产物在回调时即刻核销持久化队列并记入摘要（批次中途中断也不丢前序已上架记录且不双卖）；
    /// 任何非取消异常仅记录日志并写入摘要，绝不拖垮已落盘的制造续造调度。
    /// </summary>
    internal Task RunAutoSellStageAsync(
        Func<IReadOnlyList<MarketSellRequest>, int, CancellationToken, Task<MarketSellBatchResult>> sellBatch,
        IReadOnlyList<MarketSellRequest> items,
        RunReport report,
        CancellationToken ct) =>
        RunAutoSellStageAsync(
            (batchItems, steps, _, token) => sellBatch(batchItems, steps, token),
            items, report, ct);

    internal async Task RunAutoSellStageAsync(
        Func<IReadOnlyList<MarketSellRequest>, int, Action<MarketSellItemOutcome>, CancellationToken, Task<MarketSellBatchResult>> sellBatch,
        IReadOnlyList<MarketSellRequest> items,
        RunReport report,
        CancellationToken ct)
    {
        var s = _settings();
        if (!s.AutoSellCraftedItems || items.Count == 0)
            return;

        ct.ThrowIfCancellationRequested();
        int adjustSteps = Math.Clamp(s.AutoSellPriceAdjustSteps, 0, 3);
        Publish(new CoordinatorStatus(EngineMode.Running, $"自动上架交易行({items.Count} 件)…", null));
        var recordedOutcomes = new HashSet<MarketSellItemOutcome>(ReferenceEqualityComparer.Instance);
        void HandleItemResolved(MarketSellItemOutcome outcome)
        {
            ReconcilePendingSaleOutcome(outcome);
            if (recordedOutcomes.Add(outcome))
                AppendMarketSellOutcome(outcome, report);
        }
        try
        {
            var result = await sellBatch(items, adjustSteps, HandleItemResolved, ct);
            foreach (var outcome in result.Outcomes)
                HandleItemResolved(outcome);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "交易行自动上架阶段异常，已保留本轮制造结果。");
            report.Add($"交易行自动上架未完成({ex.Message})，不影响本轮制造调度");
        }
    }

    internal static void AppendMarketSellOutcomes(MarketSellBatchResult result, RunReport report)
    {
        foreach (var o in result.Outcomes)
            AppendMarketSellOutcome(o, report);
    }

    private static void AppendMarketSellOutcome(MarketSellItemOutcome o, RunReport report)
    {
        string line = o.Status switch
        {
            MarketSellStatus.Listed => $"交易行已上架「{o.Request.DisplayName}」({o.Detail})",
            MarketSellStatus.DryRunVerified => $"交易行只读核验「{o.Request.DisplayName}」({o.Detail})",
            _ => $"交易行跳过「{o.Request.DisplayName}」({o.Detail})",
        };
        report.Add(line);
    }

    /// <summary>
    /// 用已学到的配方单次产量（含同轮重造刚读出的 *4/*150、state.json 持久化缓存及实机截图标定默认表）
    /// 回填尚未携带 DesiredQuantity 的待上架请求；已有明确 DesiredQuantity 的请求绝不覆盖。
    /// </summary>
    internal static void BackfillSaleRequestQuantities(
        IList<MarketSellRequest> requests,
        Func<string, string, int?> resolveKnownBatchQty)
    {
        for (int i = 0; i < requests.Count; i++)
        {
            var req = requests[i];
            if (req.DesiredQuantity is > 0) continue;
            int? resolved = resolveKnownBatchQty(req.DisplayName, req.MatchName);
            if (resolved is >= 1 and <= 999)
                requests[i] = req with { DesiredQuantity = resolved.Value };
        }
    }

    private async Task StartCraftForAsync(
        FacilityPlan fp,
        bool autoReplenishMaterials,
        RunReport report,
        HashSet<FacilityKey> blocked,
        Func<FacilityPlan, bool, Action<TimeSpan?, int?>, Action<int>, CancellationToken, Task<CraftStartResult>> startCraftAsync,
        CancellationToken ct)
    {
        string name = FacilityKeys.DisplayName(fp.Key);
        if (string.IsNullOrWhiteSpace(fp.ItemName))
        {
            _engine.RecordObservation(fp.Key, FacilityPhase.NeedsManual, "", null, "未配置制造物品");
            blocked.Add(fp.Key);
            report.Add($"{name}未配置物品,等待人工设置");
            return;
        }
        // SearchName = 目录里的 OCR 原文(若从下拉选中),显示与匹配分离,抗识别误差。
        var result = await startCraftAsync(fp, autoReplenishMaterials,
            CreateCraftStartedCheckpointWithQuantity(fp),
            qty => _engine.RecordKnownRecipeBatchQuantity(fp.ItemName, qty), ct);
        if (result.Started)
        {
            report.Add(result.Remaining is { } remaining
                ? $"{name}已开始「{fp.ItemName}」(剩余 {Fmt(remaining)})"
                : $"{name}已确认开始「{fp.ItemName}」，计时待总览校正");
        }
        else
        {
            _engine.RecordObservation(fp.Key, FacilityPhase.NeedsManual, fp.ItemName, null, result.BlockReason);
            blocked.Add(fp.Key);
            report.Add($"{name}受阻:{result.BlockReason},等待人工处理");
        }
    }

    /// <summary>闭包固定本轮实际配方；开工及准确读时各自立即写盘，不等整轮完成。</summary>
    internal Action<TimeSpan?> CreateCraftStartedCheckpoint(FacilityPlan plan)
    {
        var withQty = CreateCraftStartedCheckpointWithQuantity(plan);
        return remaining => withQty(remaining, null);
    }

    internal Action<TimeSpan?, int?> CreateCraftStartedCheckpointWithQuantity(FacilityPlan plan)
    {
        var key = plan.Key;
        string item = plan.ItemName;
        return (remaining, batchQuantity) =>
        {
            _engine.RecordAssistantCraftStarted(key, item, batchQuantity);
            _engine.RecordObservation(key, FacilityPhase.Crafting, item,
                remaining is { } r ? _clock.Now + r : null,
                remaining is null ? "已确认开工，剩余时间待核对" : null);
            _log.Information("{Facility}开工检查点已保存:{Item}{QtyHint}，计时{Timer}",
                FacilityKeys.DisplayName(key), item,
                batchQuantity is > 1 ? $"(*{batchQuantity})" : "",
                remaining is { } t ? Fmt(t) : "待核对");
        };
    }

    internal async Task<RunReport> ExecuteGuardedAsync(string trigger, bool affectsSchedule,
        bool requiresCalibration, Func<RunReport, CancellationToken, Task> body,
        CancellationToken external = default, bool resumeAutomatic = false, bool automaticTrigger = false)
    {
        var report = new RunReport(trigger);
        if (external.IsCancellationRequested)
        {
            report.AddFailure("执行请求已取消");
            return report;
        }
        if (_runsBlocked)
        {
            _log.Warning("触发[{Trigger}]被忽略:更新安装进行中。", trigger);
            report.Add("更新安装进行中,本次触发被忽略");
            return report;
        }
        if (!await _runLock.WaitAsync(0, CancellationToken.None))
        {
            _log.Warning("触发[{Trigger}]被忽略:已有任务在执行。", trigger);
            report.Add("已有任务在执行,本次触发被忽略");
            return report;
        }
        CancellationTokenSource? running = null;
        bool executionStarted = false, windowTouched = false, powerTouched = false, resumedSchedule = false;
        try
        {
            if (_runsBlocked || (automaticTrigger && (_autoSchedulePaused || !_settings().AutoLoopEnabled)))
            {
                report.Add("自动执行已暂停或更新安装进行中,本次触发被忽略");
                return report;
            }
            // 取得执行锁后再次检查；预取消不触碰窗口、电源，也不覆盖既有调度记录。
            external.ThrowIfCancellationRequested();
            running = CancellationTokenSource.CreateLinkedTokenSource(external);
            lock (_cancellationGate)
            {
                // 停止可能发生在调度检查之后，拿到取消源发布锁时再次拦住自动触发。
                if (automaticTrigger && (_autoSchedulePaused || !_settings().AutoLoopEnabled))
                {
                    report.Add("自动执行已暂停,本次触发被忽略");
                    return report;
                }
                running.Token.ThrowIfCancellationRequested();
                _runCts = running;
                if (resumeAutomatic)
                {
                    resumedSchedule = _autoSchedulePaused;
                    _autoSchedulePaused = false;
                }
            }
            running.Token.ThrowIfCancellationRequested();
            executionStarted = true;
            powerTouched = true;
            _setSleepActive(true);
            windowTouched = true;
            _windowGuard.MinimizeForRun(); // 防止助手窗口盖住游戏,污染屏幕拷贝识别
            _log.Information("开始执行[{Trigger}]。", trigger);
            if (requiresCalibration && !_probe.Anchors.Calibrated)
                throw new StepFailedException("前置检查",
                    "锚点尚未校准(anchors.json calibrated=false)。请先按《构建与校准指南》完成校准。");
            await body(report, running.Token);

            if (affectsSchedule)
                _engine.MarkRunFinished(report.Summary(), failed: false, _settings().FailureRetryMinutes);
            var next = _engine.ComputeNextRunAt(_plan(), _settings());
            _log.Information("[{Trigger}]完成:{Summary}", trigger, report.Summary());
            if (affectsSchedule)
                NotifySafely("特勤处执行完成",
                    report.Summary() + (next is { } n ? $"。下次执行 {n:HH:mm}" : ""));
            Publish(new CoordinatorStatus(
                _settings().AutoLoopEnabled ? EngineMode.WaitingSchedule : EngineMode.Idle,
                "上次执行成功", next));
        }
        catch (OperationCanceledException)
        {
            report.AddFailure(executionStarted ? "执行已停止，自动循环已暂停" : "执行请求已取消");
            // 恢复意图与实际执行之间若被取消，必须还原先前暂停，不能被取消请求偷偷恢复。
            if (executionStarted || resumedSchedule) _autoSchedulePaused = true;
            _log.Information("[{Trigger}]已取消。", trigger);
            if (affectsSchedule && executionStarted) // 不进入失败退避，保留会话暂停直到显式恢复。
                _engine.MarkRunFinished(report.Summary(), failed: false, _settings().FailureRetryMinutes);
            if (executionStarted) Publish(new CoordinatorStatus(EngineMode.Idle, "自动执行已暂停", null));
        }
        catch (WarehouseFullException ex)
        {
            report.AddFailure(ex.Message);
            _log.Error(ex, "[{Trigger}]因仓库空间不足中止。", trigger);
            if (affectsSchedule)
                _engine.MarkRunFinished(report.Summary(), failed: true, _settings().FailureRetryMinutes);
            NotifySafely("仓库空间不足",
                "补齐材料或领取制造物品失败，请及时清理游戏仓库后再运行。");
            Publish(new CoordinatorStatus(EngineMode.Faulted, ex.Message,
                _engine.ComputeNextRunAt(_plan(), _settings())));
        }
        catch (Exception ex)
        {
            report.AddFailure(ex.Message);
            _log.Error(ex, "[{Trigger}]执行失败。", trigger);
            if (affectsSchedule)
            {
                // 未知界面（对局、邮件页等）不是普通失败：用户要求这种情况下暂停两小时，
                // 不要每 30 分钟把游戏拉起来一次。
                int retryMinutes = ex is UnknownScreenStuckException
                    ? UnknownScreenPauseMinutes
                    : _settings().FailureRetryMinutes;
                _engine.MarkRunFinished(report.Summary(), failed: true, retryMinutes);
                if (retryMinutes != _settings().FailureRetryMinutes)
                    _log.Warning("[{Trigger}]界面无法识别，自动执行暂停 {Minutes} 分钟。",
                        trigger, retryMinutes);
            }
            NotifySafely("特勤处执行失败", ex.Message);
            // 故意不关游戏:保留失败现场供人工检查。
            Publish(new CoordinatorStatus(EngineMode.Faulted, ex.Message,
                _engine.ComputeNextRunAt(_plan(), _settings())));
        }
        finally
        {
            // 恢复窗口/电源属于外围清理；任何一个失败都不能跳过取消源释放和执行锁释放。
            try
            {
                if (windowTouched)
                    try { _windowGuard.RestoreAfterRun(); }
                    catch (Exception ex) { _log.Warning(ex, "恢复助手窗口失败，执行结果保留。"); }
                if (powerTouched)
                    try
                    {
                        var s = _settings();
                        _setSleepActive(s.AutoLoopEnabled && !_autoSchedulePaused && s.PreventSleepWhileWaiting);
                    }
                    catch (Exception ex) { _log.Warning(ex, "恢复等待期电源状态失败。"); }
            }
            finally
            {
                lock (_cancellationGate)
                {
                    if (ReferenceEquals(_runCts, running)) _runCts = null;
                    running?.Dispose();
                }
                _runLock.Release();
            }
        }
        return report;
    }

    /// <summary>槽位 OCR 物品名 → 目录规范显示名;解析不出时清洗空白与已验证 OCR 误读符号
    /// 并保留原型号身份(可能是目录外物品,不猜)。总览卡片与通知里不再出现「4 ． 6 × 3 囗 mm」类原文。</summary>
    private string DisplayItem(FacilityKey key, string ocrName) =>
        ocrName.Length == 0 ? "" : _catalog?.ResolveDisplayName(key, ocrName) ?? ScreenProbe.CleanSlotName(ocrName);

    private void Publish(CoordinatorStatus status)
    {
        Status = status;
        if (StatusChanged is not { } listeners) return;
        foreach (Action<CoordinatorStatus> listener in listeners.GetInvocationList())
        {
            try { listener(status); }
            catch (Exception ex) { _log.Warning(ex, "界面状态通知失败，保留实际执行结果。"); }
        }
    }

    private void NotifySafely(string title, string message)
    {
        try { _notifier.Notify(title, message); }
        catch (Exception ex) { _log.Warning(ex, "发送通知失败，保留实际执行结果:{Title}", title); }
    }

    private static string Fmt(TimeSpan t) =>
        $"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00}";

    public void Dispose() => _runCts?.Dispose();
}
