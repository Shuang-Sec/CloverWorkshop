using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeltaCrafter.App.Controls;
using DeltaCrafter.Core.L0;
using Microsoft.UI.Xaml;

namespace DeltaCrafter.App.ViewModels;

/// <summary>总览页单个设施卡的展示模型。倒计时与制造进度条由 1s 定时器驱动 Tick 刷新。</summary>
public sealed partial class FacilityCardModel : ObservableObject
{
    public FacilityKey Key { get; }
    public string Name { get; }
    public string RoleTag { get; }
    public string StationCode { get; }

    private readonly Func<FacilityCardModel, Task> _cancel;
    private FacilityPhase _phase = FacilityPhase.Unknown;
    private DateTimeOffset? _readyAt;
    private DateTimeOffset? _observedAt;

    public FacilityPhase Phase => _phase;

    [ObservableProperty] private string itemName = "—";
    [ObservableProperty] private string batchQtyText = "";
    [ObservableProperty] private Visibility batchQtyVisibility = Visibility.Collapsed;
    [ObservableProperty] private string phaseText = "未观察";
    [ObservableProperty] private StatusLevel badgeLevel = StatusLevel.Neutral;
    [ObservableProperty] private string countdownText = "—";
    [ObservableProperty] private string readyAtText = "等待同步";
    [ObservableProperty] private string planTag = "计划已停用";
    [ObservableProperty] private string profitHintText = "";
    [ObservableProperty] private Visibility profitHintVisibility = Visibility.Collapsed;
    [ObservableProperty] private double progressValue;
    [ObservableProperty] private string progressPercentText = "";
    [ObservableProperty] private Visibility progressVisibility = Visibility.Collapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CancelVisibility))]
    private bool canCancel;

    public FacilityCardModel(FacilityKey key, string name, Func<FacilityCardModel, Task> cancel)
    {
        Key = key;
        Name = name;
        RoleTag = DashboardPresentation.GetFacilityVisualMeta(key).RoleTag;
        StationCode = DashboardPresentation.GetFacilityStationCode(key);
        _cancel = cancel;
    }

    /// <summary>仅"制造中"才允许取消(取消=游戏内点「中止」,会销毁材料)。</summary>
    public Visibility CancelVisibility => CanCancel ? Visibility.Visible : Visibility.Collapsed;

    [RelayCommand]
    private Task CancelAsync() => _cancel(this);

    public void UpdatePlan(FacilityPlan? plan, bool globalAutoSellEnabled, ProfitMarketSnapshot? marketSnapshot = null)
    {
        PlanTag = DashboardPresentation.DescribeFacilityPlanTag(plan, globalAutoSellEnabled);
        if (_phase is FacilityPhase.Crafting or FacilityPhase.ReadyToCollect
            && ItemName is not ("—" or "待分配产物"))
        {
            var hint = DashboardPresentation.ResolveFacilityProfitHint(Key, plan, marketSnapshot, ItemName);
            ProfitHintText = hint.HasHint ? hint.ProfitText : "";
            ProfitHintVisibility = hint.HasHint ? Visibility.Visible : Visibility.Collapsed;
        }
        else
        {
            ProfitHintText = "";
            ProfitHintVisibility = Visibility.Collapsed;
        }
    }

    public void Update(FacilityRuntime rt)
    {
        bool phaseChanged = _phase != rt.Phase;
        _phase = rt.Phase;
        _readyAt = rt.ReadyAt;
        _observedAt = rt.ObservedAt;
        ItemName = string.IsNullOrEmpty(rt.ItemName) ? "待分配产物" : rt.ItemName;

        string badge = DashboardPresentation.FormatBatchQuantityBadge(rt);
        BatchQtyText = badge;
        BatchQtyVisibility = badge.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        CanCancel = rt.Phase == FacilityPhase.Crafting;

        (PhaseText, BadgeLevel) = rt.Phase switch
        {
            FacilityPhase.Crafting => ("制造中", StatusLevel.Info),
            FacilityPhase.ReadyToCollect => ("得吃 · 可领", StatusLevel.Success),
            FacilityPhase.NeedsManual => ("需人工", StatusLevel.Caution),
            FacilityPhase.Idle => ("空闲", StatusLevel.Neutral),
            _ => ("未观察", StatusLevel.Neutral),
        };

        ReadyAtText = rt.Phase switch
        {
            FacilityPhase.Crafting when rt.ReadyAt is { } r => $"预计完成 {r:MM-dd HH:mm}",
            FacilityPhase.ReadyToCollect => "产物已就绪，等待收取入仓",
            FacilityPhase.NeedsManual when rt.ManualReason is { Length: > 0 } reason => reason,
            FacilityPhase.Idle => "工位空闲，等待下轮排产",
            _ => "尚未同步，可点击「识别当前任务」",
        };
        ProgressVisibility = rt.Phase is FacilityPhase.Crafting or FacilityPhase.ReadyToCollect
            ? Visibility.Visible
            : Visibility.Collapsed;
        Tick(DateTimeOffset.Now);

        if (phaseChanged)
            OnPropertyChanged(nameof(Phase));
    }

    public void Tick(DateTimeOffset now)
    {
        if (_phase == FacilityPhase.Crafting && _readyAt is { } r)
        {
            var left = r - now;
            CountdownText = left <= TimeSpan.Zero
                ? "已完工 · 待收"
                : $"{(int)left.TotalHours:00}:{left.Minutes:00}:{left.Seconds:00}";
        }
        else
        {
            CountdownText = _phase == FacilityPhase.ReadyToCollect ? "可领取" : "—";
        }

        ProgressValue = DashboardPresentation.ComputeCountdownProgress(_phase, _observedAt, _readyAt, now);
        ProgressPercentText = DashboardPresentation.FormatProgressPercent(_phase, ProgressValue);
    }
}
