using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeltaCrafter.App.Controls;
using DeltaCrafter.App.Services;
using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L3;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Serilog.Events;

namespace DeltaCrafter.App.ViewModels;

/// <summary>
/// 总览页（洲鼠工坊 G.T.I. 指挥台）:战术鼠鼠士气章、运行状态、1·1·3 暗号电台、
/// 四联遥测 KPI、3×3 安全箱待上架断点货架、四张 2×2 设施卡、最近动态与手动/单步操作。
/// 长任务一律 Task.Run 丢后台——流程内部有同步点击延时,不能占 UI 线程。
/// </summary>
public sealed partial class OverviewViewModel : ObservableObject
{
    private readonly AutomationCoordinator _coordinator;
    private readonly AppHost _host;
    private readonly DispatcherQueue _dq = DispatcherQueue.GetForCurrentThread();
    private readonly DispatcherQueueTimer _ticker;
    private int _radioIndex;

    public ObservableCollection<FacilityCardModel> Facilities { get; } = [];
    public ObservableCollection<string> RecentLogs { get; } = [];
    public ObservableCollection<string> PendingSaleChips { get; } = [];

    /// <summary>取消前的二次确认(销毁性操作)。由页面提供:显示 ContentDialog 返回是否确认。</summary>
    public Func<FacilityCardModel, Task<bool>>? ConfirmCancelAsync { get; set; }

    /// <summary>由页面注入，用于点击「查看全部日志」快捷跳转运行日志页。</summary>
    public Action? NavigateToLogs { get; set; }

    [ObservableProperty] private string runStateTitle = "空闲";
    [ObservableProperty] private string runStateDetail = "";
    [ObservableProperty] private string nextRunText = "—";
    [ObservableProperty] private bool isRunning;

    [ObservableProperty] private RatMood ratMood = RatMood.CozyIdle;
    [ObservableProperty] private string ratStatusTag = "蹲坑待命中";
    [ObservableProperty] private string ratBubbleText = "";

    // 自动推导的后勤鼠鼠流派徽章
    [ObservableProperty] private string doctrineTitle = "整备待命";
    [ObservableProperty] private string doctrineSubtitle = "尚未排产";

    // 阿萨拉 1·1·3 暗号电台播报
    [ObservableProperty] private string radioTag = "暗号 1·1·3";
    [ObservableProperty] private string radioText = "";
    [ObservableProperty] private Visibility radioVisibility = Visibility.Visible;

    // 顶部四联遥测 KPI
    [ObservableProperty] private string kpiActiveText = "0 / 4";
    [ObservableProperty] private string kpiActiveSubtext = "特勤处实时工位";
    [ObservableProperty] private string kpiReadyText = "0 工位";
    [ObservableProperty] private string kpiReadySubtext = "暂无完工产物";
    [ObservableProperty] private bool kpiHasReady;
    [ObservableProperty] private string kpiSafeBoxText = "0 / 9";
    [ObservableProperty] private string kpiSafeBoxSubtext = "安全箱货架已清空";
    [ObservableProperty] private bool kpiHasPending;
    [ObservableProperty] private string kpiHourlyText = "—";
    [ObservableProperty] private string kpiHourlySubtext = "等待 3h 行情缓存";

    // 能力状态胶囊
    [ObservableProperty] private string ocrEngineBadgeText = "PP-OCRv5 ONNX";
    [ObservableProperty] private StatusLevel ocrEngineBadgeLevel = StatusLevel.Success;

    [ObservableProperty] private string autoLoopBadgeText = "自动循环 · 关闭";
    [ObservableProperty] private StatusLevel autoLoopBadgeLevel = StatusLevel.Neutral;

    [ObservableProperty] private string autoSellBadgeText = "自动上架 · 关闭";
    [ObservableProperty] private StatusLevel autoSellBadgeLevel = StatusLevel.Neutral;

    [ObservableProperty] private string pendingSalesBadgeText = "待上架：已清空";
    [ObservableProperty] private StatusLevel pendingSalesBadgeLevel = StatusLevel.Neutral;
    [ObservableProperty] private int pendingSaleCount;
    [ObservableProperty] private Visibility pendingSalesVisibility = Visibility.Collapsed;
    [ObservableProperty] private string pendingSalesTitle = "";
    [ObservableProperty] private string pendingSalesDetail = "";

    [ObservableProperty] private Visibility emptyLogsVisibility = Visibility.Visible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LastRunSuccessVisibility))]
    private bool lastRunFailed;
    [ObservableProperty] private string lastRunSummary = "";

    public Visibility LastRunSuccessVisibility =>
        LastRunFailed ? Visibility.Collapsed : Visibility.Visible;

    public OverviewViewModel(AutomationCoordinator coordinator, UiLogSink sink, AppHost host)
    {
        _coordinator = coordinator;
        _host = host;
        foreach (var key in DashboardPresentation.SpecOpsGridOrder)
            Facilities.Add(new FacilityCardModel(key, FacilityKeys.DisplayName(key), HandleCancelAsync));

        ApplyRadioDispatch();

        coordinator.StatusChanged += _ => _dq.TryEnqueue(RefreshAll);
        sink.Emitted += line => _dq.TryEnqueue(() => PushLog(line));
        foreach (var line in sink.Snapshot().TakeLast(4)) PushLog(line);
        RefreshAll();

        _ticker = _dq.CreateTimer();
        _ticker.Interval = TimeSpan.FromSeconds(1);
        _ticker.Tick += (_, _) =>
        {
            var now = DateTimeOffset.Now;
            foreach (var f in Facilities) f.Tick(now);
        };
        _ticker.Start();
    }

    /// <summary>由导航返回或计划/设置/行情更新后触发，跨线程安全同步总览页全部状态。</summary>
    public void RefreshState() => _dq.TryEnqueue(RefreshAll);

    private void ApplyRadioDispatch()
    {
        var item = DashboardPresentation.GetRatRadioDispatch(_radioIndex);
        RadioTag = item.Tag;
        RadioText = item.Text;
    }

    [RelayCommand]
    private void CycleRadioDispatch()
    {
        _radioIndex = (_radioIndex + 1) % DashboardPresentation.GetRatRadioDispatches().Count;
        ApplyRadioDispatch();
    }

    [RelayCommand]
    private void OpenLogsPage() => NavigateToLogs?.Invoke();

    private void RefreshAll()
    {
        var s = _coordinator.Status;
        IsRunning = s.Mode == EngineMode.Running;
        RunStateTitle = s.Mode switch
        {
            EngineMode.Running => "执行中",
            EngineMode.WaitingSchedule => "等待计划",
            EngineMode.Faulted => "上轮失败",
            _ => "空闲",
        };
        string detail = s.Detail?.Trim() ?? "";
        RunStateDetail = string.Equals(detail, RunStateTitle, StringComparison.Ordinal) ? "" : detail;
        NextRunText = s.NextRunAt is { } n ? n.ToString("MM-dd HH:mm:ss") : "—";

        bool globalAutoSell = _host.Settings.AutoSellCraftedItems;
        bool autoLoop = _host.Settings.AutoLoopEnabled;
        int steps = Math.Clamp(_host.Settings.AutoSellPriceAdjustSteps, 0, 3);
        CopyTone tone = _host.Settings.CopyTone;
        var marketSnapshot = _host.ProfitPlan?.LatestSnapshot;

        RadioVisibility = tone == CopyTone.RatRadio ? Visibility.Visible : Visibility.Collapsed;

        // 后勤鼠鼠流派徽章
        var doctrine = DashboardPresentation.ResolveRatDoctrine(_host.Plan, autoLoop, globalAutoSell, steps);
        DoctrineTitle = doctrine.Title;
        DoctrineSubtitle = doctrine.Subtitle;

        var snapshot = _coordinator.FacilitySnapshot();
        int craftingCount = 0, readyCount = 0, needsManualCount = 0;
        foreach (var model in Facilities)
        {
            var rt = snapshot.FirstOrDefault(f => f.Key == model.Key);
            if (rt is not null) model.Update(rt);
            model.UpdatePlan(_host.Plan.For(model.Key), globalAutoSell, marketSnapshot);
            switch (model.Phase)
            {
                case FacilityPhase.Crafting: craftingCount++; break;
                case FacilityPhase.ReadyToCollect: readyCount++; break;
                case FacilityPhase.NeedsManual: needsManualCount++; break;
            }
        }

        // 3×3 安全箱持久化待上架队列（断点续卖）摘要与逐件胶囊
        var pendingItems = _coordinator.PendingSalesSnapshot();
        var pendingSummary = DashboardPresentation.SummarizePendingSales(pendingItems);
        PendingSaleCount = pendingSummary.Count;
        PendingSalesBadgeText = pendingSummary.BadgeText;
        PendingSalesBadgeLevel = pendingSummary.HasItems ? StatusLevel.Caution : StatusLevel.Neutral;
        PendingSalesVisibility = pendingSummary.HasItems ? Visibility.Visible : Visibility.Collapsed;
        PendingSalesTitle = pendingSummary.BannerTitle;
        PendingSalesDetail = pendingSummary.BannerDetail;

        var chips = DashboardPresentation.SummarizePendingSaleChips(pendingItems, maxVisible: 5);
        SyncChips(PendingSaleChips, chips);

        // 四联 G.T.I. 特勤处遥测 KPI
        var kpi = DashboardPresentation.ComputeTelemetryMetrics(snapshot, _host.Plan, marketSnapshot, pendingSummary.Count);
        KpiActiveText = kpi.ActiveStationsText;
        KpiActiveSubtext = kpi.ActiveStationsSubtext;
        KpiReadyText = kpi.ReadyCountText;
        KpiReadySubtext = kpi.ReadySubtext;
        KpiHasReady = kpi.HasReady;
        KpiSafeBoxText = kpi.SafeBoxText;
        KpiSafeBoxSubtext = kpi.SafeBoxSubtext;
        KpiHasPending = kpi.HasPending;
        KpiHourlyText = kpi.EstimatedHourlyText;
        KpiHourlySubtext = kpi.EstimatedHourlySubtext;

        // 顶部能力状态胶囊
        OcrEngineBadgeText = _host.Ocr.IsNeuralEngineActive ? "PP-OCRv5 离线视觉" : "Windows OCR 兜底";
        OcrEngineBadgeLevel = _host.Ocr.IsNeuralEngineActive ? StatusLevel.Success : StatusLevel.Caution;

        AutoLoopBadgeText = autoLoop ? "自动循环 · 开启" : "自动循环 · 关闭";
        AutoLoopBadgeLevel = autoLoop ? StatusLevel.Info : StatusLevel.Neutral;

        AutoSellBadgeText = !globalAutoSell
            ? "交易行上架 · 关闭"
            : steps == 0 ? "交易行上架 · 最低价" : $"交易行上架 · 降 {steps} 档";
        AutoSellBadgeLevel = globalAutoSell ? StatusLevel.Success : StatusLevel.Neutral;

        // 战术鼠鼠情绪与气泡文案
        var dialogue = DashboardPresentation.ResolveRatDialogue(
            s.Mode, craftingCount, readyCount, needsManualCount,
            pendingSummary.Count, autoLoop, globalAutoSell, tone);
        RatMood = dialogue.Mood;
        RatStatusTag = dialogue.StatusTag;
        RatBubbleText = dialogue.BubbleText;

        var (lastAt, summary, failed) = _coordinator.LastRunInfo();
        LastRunFailed = failed;
        LastRunSummary = lastAt is { } t ? $"{t:MM-dd HH:mm} — {summary}" : "尚未执行过，可先点击「识别当前任务」同步特勤处进度";
    }

    private static void SyncChips(ObservableCollection<string> target, IReadOnlyList<string> next)
    {
        if (target.Count == next.Count && target.SequenceEqual(next, StringComparer.Ordinal))
            return;
        target.Clear();
        foreach (string item in next) target.Add(item);
    }

    private void PushLog(UiLogLine line)
    {
        if (line.Level < LogEventLevel.Information) return;
        RecentLogs.Add($"{line.At:HH:mm:ss}  {line.Message}");
        while (RecentLogs.Count > 4) RecentLogs.RemoveAt(0);
        EmptyLogsVisibility = RecentLogs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    [RelayCommand]
    private Task RunNowAsync() =>
        Task.Run(() => _coordinator.RunOnceAsync("手动触发", CancellationToken.None));

    /// <summary>「识别当前任务」:只观察并同步四设施进度,不领取不开工。</summary>
    [RelayCommand]
    private Task SyncNowAsync() =>
        Task.Run(() => _coordinator.SyncFacilitiesAsync("识别当前任务", CancellationToken.None));

    [RelayCommand]
    private void Stop() => _coordinator.RequestStop();

    private async Task HandleCancelAsync(FacilityCardModel model)
    {
        if (IsRunning) return;
        var confirm = ConfirmCancelAsync;
        if (confirm is null || !await confirm(model)) return;
        await Task.Run(() => _coordinator.AbortFacilityAsync(model.Key));
    }

    [RelayCommand]
    private Task DebugLobbyAsync() => Task.Run(() => _coordinator.DebugEnsureLobbyAsync());

    [RelayCommand]
    private Task DebugSpecOpsAsync() => Task.Run(() => _coordinator.DebugEnterSpecOpsAsync());

    [RelayCommand]
    private Task DebugDumpAsync() => Task.Run(() => _coordinator.DebugDumpAsync());

    [RelayCommand]
    private Task DebugScanCatalogAsync() => Task.Run(() => _coordinator.DebugScanCatalogAsync());

    [RelayCommand]
    private Task DebugMarketSellDryRunAsync() => Task.Run(() => _coordinator.DebugInspectMarketSellAsync());

    /// <summary>「单步调试」仅开发者模式显示(设置页最底部开关)。</summary>
    public Visibility DebugVisibility =>
        _host.Settings.DeveloperMode ? Visibility.Visible : Visibility.Collapsed;

    public void NotifyDeveloperModeChanged() => OnPropertyChanged(nameof(DebugVisibility));
}
