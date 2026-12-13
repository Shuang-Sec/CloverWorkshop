using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L3;
using Microsoft.UI.Dispatching;
using Serilog;

namespace DeltaCrafter.App.Services;

/// <summary>
/// 行情时间与缓存由核心管理，本服务将已验证的快照显示在计划页。
/// 计划写入回到 UI 线程，并等待当前制造轮结束。
/// </summary>
public sealed class ProfitPlanService
{
    private readonly AppHost _host;
    private readonly ProfitPlanCoordinator _coordinator;
    private readonly ILogger _log;
    private readonly DispatcherQueue _dispatcher;
    private readonly ProfitPlanApplier _applier;
    private int _manualRefreshing;

    public string LastStatus { get; private set; } = "";
    public bool HasLastError => !string.IsNullOrWhiteSpace(_coordinator.State.LastError);
    public string LastError => _coordinator.State.LastError ?? "";

    /// <summary>最近一次已落盘验证的 3h 公共利润行情快照（只读内存引用，不触发网络请求）。</summary>
    public ProfitMarketSnapshot? LatestSnapshot => _coordinator.State.Latest;

    public ProfitPlanService(AppHost host, ProfitPlanCoordinator coordinator, ILogger log)
    {
        _host = host;
        _coordinator = coordinator;
        _log = log;
        _applier = new ProfitPlanApplier(host, log);
        _dispatcher = DispatcherQueue.GetForCurrentThread();
    }

    public async Task RunLoopAsync(CancellationToken ct)
    {
        try
        {
            bool startup = true;
            while (true)
            {
                bool attempted = await _coordinator.RefreshIfDueAsync(ct);
                var state = _coordinator.State;
                var next = _coordinator.NextAttemptAt.ToLocalTime();
                if (attempted)
                {
                    LogRefreshOutcome(state, next, manual: false);
                }
                else if (startup)
                {
                    _log.Information("利润行情未到刷新时间，沿用本机记录；下次尝试 {Next:yyyy-MM-dd HH:mm:ss}。",
                        next);
                }

                if (startup || attempted)
                {
                    if (state.Latest is not null && state.LastError is null && HasProfitFacilities())
                        await ApplyLatestCacheBetweenRoundsAsync(targetKeys: null, ct);
                    else
                        await RunOnUiAsync(() => SetStatus(DescribeMarketState(state)));
                }
                startup = false;

                // 分段等待，电脑睡眠唤醒或本地时间改变时也会重新核对到期时间。
                var delay = _coordinator.NextAttemptAt - DateTimeOffset.UtcNow;
                if (delay > TimeSpan.Zero)
                    await Task.Delay(delay < TimeSpan.FromMinutes(1) ? delay : TimeSpan.FromMinutes(1), ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { /* 应用退出 */ }
        catch (Exception ex)
        {
            _log.Error(ex, "利润行情循环异常终止；重启助手可恢复。");
        }
    }

    /// <summary>用户手动立即刷新利润行情（跳过 3h 间隔限制），并按新设置实时生效。</summary>
    public async Task<(bool Succeeded, string Message)> RefreshNowAsync(CancellationToken ct = default)
    {
        if (Interlocked.CompareExchange(ref _manualRefreshing, 1, 0) != 0)
            return (false, "正在刷新行情，请稍候…");

        try
        {
            await Task.Run(() => _coordinator.ForceRefreshAsync(ct), ct);
            var state = _coordinator.State;
            var next = _coordinator.NextAttemptAt.ToLocalTime();
            LogRefreshOutcome(state, next, manual: true);

            await RunOnUiAsync(() => SetStatus(DescribeMarketState(state)));

            if (state.Latest is { } latest && state.LastError is null)
            {
                if (HasProfitFacilities())
                    await ApplyLatestCacheBetweenRoundsAsync(targetKeys: null, ct);
                return (true,
                    $"刷新成功（来源 {latest.SourceHost} · 上游 {latest.MarketUpdatedAt.ToLocalTime():MM-dd HH:mm} 更新 · 本机 {latest.FetchedAt.ToLocalTime():HH:mm:ss} 读取）。");
            }

            string err = state.LastError ?? "行情接口未返回可用数据。";
            string cacheHint = state.Latest is null
                ? "当前暂无本地缓存。"
                : $"已保留 {state.Latest.FetchedAt.ToLocalTime():MM-dd HH:mm} 的上次可用行情。";
            return (false, $"{err} {cacheHint}");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "手动刷新利润行情异常。");
            return (false, ex.Message);
        }
        finally
        {
            Interlocked.Exchange(ref _manualRefreshing, 0);
        }
    }

    private void LogRefreshOutcome(ProfitMarketState state, DateTimeOffset nextLocal, bool manual)
    {
        if (state.LastError is { } error)
        {
            string template = manual
                ? "手动刷新利润行情失败：{Reason}；{Cache}下次尝试 {Next:yyyy-MM-dd HH:mm:ss}。"
                : "利润行情获取失败：{Reason}；{Cache}下次尝试 {Next:yyyy-MM-dd HH:mm:ss}。";
            _log.Warning(template, error, state.Latest is null ? "保留当前配方。" : "保留上次行情与当前配方。", nextLocal);
        }
        else if (state.Latest is { } latest)
        {
            string template = manual
                ? "手动刷新利润行情已更新：{Source} 更新于 {MarketAt:yyyy-MM-dd HH:mm:ss}，本机读取 {FetchedAt:HH:mm:ss}；下次尝试 {Next:yyyy-MM-dd HH:mm:ss}（{IntervalHours:0} 小时后）。"
                : "利润行情已更新：{Source} 更新于 {MarketAt:yyyy-MM-dd HH:mm:ss}，本机读取 {FetchedAt:HH:mm:ss}；下次尝试 {Next:yyyy-MM-dd HH:mm:ss}（{IntervalHours:0} 小时后）。";
            _log.Information(template,
                latest.SourceHost, latest.MarketUpdatedAt.ToLocalTime(), latest.FetchedAt.ToLocalTime(),
                nextLocal, ProfitPlanCoordinator.RefreshInterval.TotalHours);
        }
    }

    /// <summary>切换利润模式直接使用当前快照；所有网络读取均由同一个刷新循环执行。</summary>
    public void OnFacilityModeChanged(FacilityKey key, CraftMode mode)
    {
        if (mode == CraftMode.Custom)
        {
            _log.Information("{Facility} 已切换为自定义物品，恢复原先的选择。", FacilityKeys.DisplayName(key));
            if (!HasProfitFacilities()) SetStatus("");
            else SetStatus(DescribeMarketState(_coordinator.State));
            return;
        }

        var state = _coordinator.State;
        if (state.Latest is null)
        {
            SetStatus(DescribeMarketState(state));
            return;
        }

        SetStatus($"正在应用行情缓存…\n{DescribeMarketState(state)}");
        _ = Task.Run(() => ApplyLatestCacheBetweenRoundsAsync([key], CancellationToken.None));
    }

    private bool HasProfitFacilities() => _host.Plan.Facilities.Any(f => f.Mode != CraftMode.Custom);

    private string DescribeMarketState(ProfitMarketState state)
    {
        if (state.LastAttemptAt is null) return "正在读取首次行情；取得推荐前保留当前配方。";
        string next = $"下次读取：{_coordinator.NextAttemptAt.ToLocalTime():MM-dd HH:mm}。";
        if (state.Latest is not { } latest)
            return $"当前无可用行情：{state.LastError} 保留当前配方。{next}";

        string times = $"行情来源：{latest.SourceHost}；上游 {latest.MarketUpdatedAt.ToLocalTime():MM-dd HH:mm} 更新"
            + $"，本机 {latest.FetchedAt.ToLocalTime():MM-dd HH:mm} 读取。{next}";
        return state.LastError is null
            ? times
            : $"最近刷新失败：{state.LastError} 以下为上次可用行情。\n{times}";
    }

    private async Task ApplyLatestCacheBetweenRoundsAsync(
        IReadOnlyCollection<FacilityKey>? targetKeys, CancellationToken ct)
    {
        try
        {
            await _host.Coordinator.RunBetweenRoundsAsync(
                () => RunOnUiAsync(() =>
                {
                    // 取得闸门后读取当前快照和模式，避免较早排队的操作覆盖新行情或自定义选择。
                    var state = _coordinator.State;
                    if (!HasProfitFacilities() || state.Latest is not { } latest) return;
                    string applied = _applier.Apply(latest.Recommendations, latest.FetchedAt.ToLocalTime(),
                        targetKeys, refreshError: null);
                    SetStatus(string.IsNullOrEmpty(applied)
                        ? DescribeMarketState(state)
                        : $"{DescribeMarketState(state)}\n{applied}");
                }), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Error(ex, "行情缓存已取得，但写入制造计划失败。");
            _dispatcher.TryEnqueue(() => SetStatus($"行情缓存已取得，但写入制造计划失败：{ex.Message}"));
        }
    }

    private Task RunOnUiAsync(Action action)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_dispatcher.TryEnqueue(() =>
            {
                try
                {
                    action();
                    completion.SetResult();
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
            }))
            throw new InvalidOperationException("应用界面派发队列不可用，利润推荐未写入计划。");
        return completion.Task;
    }

    private void SetStatus(string status)
    {
        LastStatus = status;
        _host.PlanVm.NotifyProfitStatusChanged();
        _host.OverviewVm.RefreshState();
    }
}
