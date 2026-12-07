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
/// 总览页（洲鼠工坊指挥台）:鼠鼠伴宠实况、运行状态、能力胶囊、待上架断点货架、
/// 四张 2×2 设施卡、最近动态与手动/单步操作。
/// 长任务一律 Task.Run 丢后台——流程内部有同步点击延时,不能占 UI 线程。
/// </summary>
public sealed partial class OverviewViewModel : ObservableObject
{
    private readonly AutomationCoordinator _coordinator;
    private readonly AppHost _host;
    private readonly DispatcherQueue _dq = DispatcherQueue.GetForCurrentThread();
    private readonly DispatcherQueueTimer _ticker;

    public ObservableCollection<FacilityCardModel> Facilities { get; } = [];
    public ObservableCollection<string> RecentLogs { get; } = [];

    /// <summary>取消前的二次确认(销毁性操作)。由页面提供:显示 ContentDialog 返回是否确认。
    /// 未设置(理论上不会)时保守返回 false,即不执行中止。</summary>
    public Func<FacilityCardModel, Task<bool>>? ConfirmCancelAsync { get; set; }

    [ObservableProperty] private string runStateTitle = "空闲";
    [ObservableProperty] private string runStateDetail = "";
    [ObservableProperty] private string nextRunText = "—";
    [ObservableProperty] private bool isRunning;

    [ObservableProperty] private RatMood ratMood = RatMood.CozyIdle;
    [ObservableProperty] private string ratStatusTag = "摸鱼待命中";
    [ObservableProperty] private string ratBubbleText = "";

    [ObservableProperty] private string ocrEngineBadgeText = "PP-OCRv5 ONNX";
    [ObservableProperty] private StatusLevel ocrEngineBadgeLevel = StatusLevel.Success;

    [ObservableProperty] private string autoLoopBadgeText = "自动循环 · 关闭";
    [ObservableProperty] private StatusLevel autoLoopBadgeLevel = StatusLevel.Neutral;

    [ObservableProperty] private string autoSellBadgeText = "自动上架 · 关闭";
    [ObservableProperty] private StatusLevel autoSellBadgeLevel = StatusLevel.Neutral;

    [ObservableProperty] private string pendingSalesBadgeText = "待上架：已清空";
    [ObservableProperty] private StatusLevel pendingSalesBadgeLevel = StatusLevel.Neutral;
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

        coordinator.StatusChanged += _ => _dq.TryEnqueue(RefreshAll);
        sink.Emitted += line => _dq.TryEnqueue(() => PushLog(line));
        foreach (var line in sink.Snapshot().TakeLast(6)) PushLog(line);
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

    /// <summary>由导航返回或计划/设置保存后触发，跨线程安全同步总览页全部状态。</summary>
    public void RefreshState() => _dq.TryEnqueue(RefreshAll);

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
        var snapshot = _coordinator.FacilitySnapshot();
        int craftingCount = 0, readyCount = 0, needsManualCount = 0;
        foreach (var model in Facilities)
        {
            var rt = snapshot.FirstOrDefault(f => f.Key == model.Key);
            if (rt is not null) model.Update(rt);
            model.UpdatePlan(_host.Plan.For(model.Key), globalAutoSell);
            switch (model.Phase)
            {
                case FacilityPhase.Crafting: craftingCount++; break;
                case FacilityPhase.ReadyToCollect: readyCount++; break;
                case FacilityPhase.NeedsManual: needsManualCount++; break;
            }
        }

        // 持久化待上架队列（断点续卖）摘要
        var pendingSummary = DashboardPresentation.SummarizePendingSales(_coordinator.PendingSalesSnapshot());
        PendingSalesBadgeText = pendingSummary.BadgeText;
        PendingSalesBadgeLevel = pendingSummary.HasItems ? StatusLevel.Caution : StatusLevel.Neutral;
        PendingSalesVisibility = pendingSummary.HasItems ? Visibility.Visible : Visibility.Collapsed;
        PendingSalesTitle = pendingSummary.BannerTitle;
        PendingSalesDetail = pendingSummary.BannerDetail;

        // 顶部能力状态胶囊
        OcrEngineBadgeText = _host.Ocr.IsNeuralEngineActive ? "PP-OCRv5 离线视觉" : "Windows OCR 兜底";
        OcrEngineBadgeLevel = _host.Ocr.IsNeuralEngineActive ? StatusLevel.Success : StatusLevel.Caution;

        bool autoLoop = _host.Settings.AutoLoopEnabled;
        AutoLoopBadgeText = autoLoop ? "自动循环 · 开启" : "自动循环 · 关闭";
        AutoLoopBadgeLevel = autoLoop ? StatusLevel.Info : StatusLevel.Neutral;

        int steps = Math.Clamp(_host.Settings.AutoSellPriceAdjustSteps, 0, 3);
        AutoSellBadgeText = !globalAutoSell
            ? "交易行上架 · 关闭"
            : steps == 0 ? "交易行上架 · 最低价" : $"交易行上架 · 降 {steps} 档";
        AutoSellBadgeLevel = globalAutoSell ? StatusLevel.Success : StatusLevel.Neutral;

        // 战术鼠鼠情绪与气泡文案
        var dialogue = DashboardPresentation.ResolveRatDialogue(
            s.Mode, craftingCount, readyCount, needsManualCount,
            pendingSummary.Count, autoLoop, globalAutoSell);
        RatMood = dialogue.Mood;
        RatStatusTag = dialogue.StatusTag;
        RatBubbleText = dialogue.BubbleText;

        var (lastAt, summary, failed) = _coordinator.LastRunInfo();
        LastRunFailed = failed;
        LastRunSummary = lastAt is { } t ? $"{t:MM-dd HH:mm} — {summary}" : "尚未执行过，可先点击「识别当前任务」同步特勤处进度";
    }

    private void PushLog(UiLogLine line)
    {
        if (line.Level < LogEventLevel.Information) return;
        RecentLogs.Add($"{line.At:HH:mm:ss}  {line.Message}");
        while (RecentLogs.Count > 6) RecentLogs.RemoveAt(0);
        EmptyLogsVisibility = RecentLogs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    [RelayCommand]
    private Task RunNowAsync() =>
        Task.Run(() => _coordinator.RunOnceAsync("手动触发", CancellationToken.None));

    /// <summary>「识别当前任务」:只观察并同步四设施进度,不领取不开工。
    /// 面向首次使用时特勤处里已经在制造的场景。</summary>
    [RelayCommand]
    private Task SyncNowAsync() =>
        Task.Run(() => _coordinator.SyncFacilitiesAsync("识别当前任务", CancellationToken.None));

    [RelayCommand]
    private void Stop() => _coordinator.RequestStop();

    /// <summary>取消某设施的制造:先二次确认,再后台执行中止(执行中不重复触发)。</summary>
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
