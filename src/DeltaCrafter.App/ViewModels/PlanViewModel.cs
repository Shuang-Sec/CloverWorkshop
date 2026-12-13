using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeltaCrafter.App.Services;
using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L3;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DeltaCrafter.App.ViewModels;

/// <summary>单个设施的计划行。所有修改即时落盘(plan.json),无草稿态。</summary>
public sealed class PlanFacilityModel : ObservableObject
{
    private readonly FacilityPlan _plan;
    private readonly Action _save;
    private readonly Func<string, string?> _resolveMatchName;
    private readonly Action<FacilityKey, CraftMode> _modeChanged;
    private readonly Action _summaryChanged;

    public FacilityKey Key { get; }
    public string Name { get; }
    public string RoleTag { get; }
    public string StationCode { get; }
    public IReadOnlyList<string> Suggestions { get; }

    private string _profitHintText = "";
    public string ProfitHintText
    {
        get => _profitHintText;
        private set
        {
            if (SetProperty(ref _profitHintText, value))
                OnPropertyChanged(nameof(ProfitHintVisibility));
        }
    }

    public Visibility ProfitHintVisibility =>
        string.IsNullOrEmpty(_profitHintText) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>只有当前设施的自定义模式允许手选物品。</summary>
    public bool ItemEditable => _plan.Mode == CraftMode.Custom;

    public PlanFacilityModel(FacilityPlan plan, IReadOnlyList<string> suggestions,
        Func<string, string?> resolveMatchName, Action save,
        Action<FacilityKey, CraftMode> modeChanged, Action summaryChanged,
        ProfitMarketSnapshot? marketSnapshot)
    {
        _plan = plan;
        _save = save;
        _resolveMatchName = resolveMatchName;
        _modeChanged = modeChanged;
        _summaryChanged = summaryChanged;
        Key = plan.Key;
        Name = FacilityKeys.DisplayName(plan.Key);
        RoleTag = DashboardPresentation.GetFacilityVisualMeta(plan.Key).RoleTag;
        StationCode = DashboardPresentation.GetFacilityStationCode(plan.Key);
        Suggestions = suggestions;
        UpdateProfitHint(marketSnapshot);
    }

    public void UpdateProfitHint(ProfitMarketSnapshot? marketSnapshot)
    {
        var hint = DashboardPresentation.ResolveFacilityProfitHint(Key, _plan, marketSnapshot);
        ProfitHintText = hint.HasHint ? $"{hint.ModeLabel}预估 {hint.ProfitText}" : "";
    }

    public bool Enabled
    {
        get => _plan.Enabled;
        set
        {
            if (_plan.Enabled == value) return;
            _plan.Enabled = value;
            OnPropertyChanged();
            _save();
            _summaryChanged();
        }
    }

    /// <summary>总开关开启时，本设施刚领取的非绑定产物是否自动前往交易行上架。</summary>
    public bool AutoSell
    {
        get => _plan.AutoSell;
        set
        {
            if (_plan.AutoSell == value) return;
            _plan.AutoSell = value;
            OnPropertyChanged();
            _save();
            _summaryChanged();
        }
    }

    public string ItemName
    {
        get => _plan.ItemName;
        set
        {
            if (!ItemEditable) return;
            string itemName = value ?? "";
            string matchName = _resolveMatchName(itemName) ?? "";
            if (_plan.ItemName == itemName
                && _plan.MatchName == matchName
                && _plan.CustomItemName == itemName
                && _plan.CustomMatchName == matchName)
                return;
            _plan.SetCustomSelection(itemName, matchName);
            OnPropertyChanged();
            _save();
            _summaryChanged();
        }
    }

    /// <summary>ComboBox 顺序与 CraftMode 枚举一一对应。</summary>
    public int ModeIndex
    {
        get => (int)_plan.Mode;
        set
        {
            if (value < 0) return;
            if (!Enum.IsDefined(typeof(CraftMode), value))
                throw new ArgumentOutOfRangeException(nameof(value), value, "未知制造模式序号。");

            var mode = (CraftMode)value;
            if (_plan.Mode == mode) return;
            _plan.ChangeMode(mode);
            OnPropertyChanged();
            OnPropertyChanged(nameof(ItemEditable));
            OnPropertyChanged(nameof(ItemName));
            _save();
            _modeChanged(_plan.Key, mode);
            _summaryChanged();
        }
    }

    /// <summary>搜索过滤候选:大小写无关、忽略空白、×/x 等价(输 AP 列出全部 AP 弹)。</summary>
    public IReadOnlyList<string> Filter(string? query)
    {
        string q = SearchKey(query ?? "");
        if (q.Length == 0) return Suggestions;
        return Suggestions.Where(s => SearchKey(s).Contains(q, StringComparison.Ordinal)).ToList();
    }

    private static string SearchKey(string s) =>
        string.Concat(s.Where(c => !char.IsWhiteSpace(c))
                       .Select(c => c == '×' ? 'X' : char.ToUpperInvariant(c)));
}

/// <summary>制造计划页:流派画像、3h 哈夫币行情速览、全局循环/补齐/上架开关 + 四个设施独立配置。</summary>
public sealed partial class PlanViewModel : ObservableObject
{
    private static readonly FacilityKey[] DisplayOrder =
        [FacilityKey.TechCenter, FacilityKey.Workbench, FacilityKey.PharmacyLab, FacilityKey.ArmorStation];

    private readonly AppHost _host;
    private bool _pendingFacilitiesResync;
    private bool _pendingBoardResync;

    public ObservableCollection<PlanFacilityModel> Facilities { get; } = [];
    public ObservableCollection<ProfitBoardRow> ProfitBoardRows { get; } = [];

    [ObservableProperty] private string doctrineTitle = "整备待命";
    [ObservableProperty] private string doctrineSubtitle = "";
    [ObservableProperty] private string profitBoardCaption = "";
    [ObservableProperty] private Visibility profitBoardVisibility = Visibility.Collapsed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RefreshProfitRingVisibility))]
    [NotifyPropertyChangedFor(nameof(CanRefreshProfit))]
    private bool isRefreshingProfit;

    public Visibility RefreshProfitRingVisibility =>
        IsRefreshingProfit ? Visibility.Visible : Visibility.Collapsed;

    public bool CanRefreshProfit => !IsRefreshingProfit;

    public PlanViewModel(AppHost host)
    {
        _host = host;
        RebuildFromCatalog();
        RefreshDoctrineAndBoard();
    }

    /// <summary>切换到计划页时补刷后台未挂载视觉树期间挂起的同步，并更新行情看板。</summary>
    public void OnPageNavigatedTo()
    {
        if (_pendingFacilitiesResync)
        {
            RebuildFromCatalog();
            return;
        }
        RefreshDoctrineAndBoard();
    }

    /// <summary>按当前目录重建设施行(「扫描配方目录」合并完成后调用,下拉候选即时更新)。</summary>
    public void RebuildFromCatalog()
    {
        try
        {
            Facilities.Clear();
            foreach (var key in DisplayOrder)
                Facilities.Add(CreateModel(key));
            _pendingFacilitiesResync = false;
        }
        catch (COMException ex)
        {
            _pendingFacilitiesResync = true;
            _host.Log.Debug(ex, "重建计划卡片时页面未挂载，将在打开制造计划页时补刷。");
        }
        RefreshDoctrineAndBoard();
    }

    /// <summary>利润推荐替换了部分设施的物品后,只重建受影响的卡片。</summary>
    public void RefreshFacilities(IReadOnlyCollection<FacilityKey> keys)
    {
        try
        {
            for (int i = 0; i < DisplayOrder.Length && i < Facilities.Count; i++)
                if (keys.Contains(DisplayOrder[i]))
                    Facilities[i] = CreateModel(DisplayOrder[i]);
            _pendingFacilitiesResync = false;
        }
        catch (COMException ex)
        {
            // 后台自动刷新行情时若计划页从未打开或处于最小化/托盘隐藏态，ItemsRepeater 可能抛 E_FAIL；
            // 此时 plan.json 已落盘，挂起同步等页面可见后再重绘即可，绝不中断后台计划写入。
            _pendingFacilitiesResync = true;
            _host.Log.Debug(ex, "后台刷新计划卡片时页面未挂载，将在打开制造计划页时补刷。");
        }
        RefreshDoctrineAndBoard();
    }

    private PlanFacilityModel CreateModel(FacilityKey key) =>
        new(_host.Plan.For(key), _host.CatalogNamesFor(key),
            display => _host.ResolveCatalogMatchKey(key, display), _host.SavePlan,
            OnFacilityModeChanged, RefreshDoctrineAndBoard, _host.ProfitPlan?.LatestSnapshot);

    /// <summary>至少一个设施启用利润模式时显示说明横幅。</summary>
    public bool IsProfitMode =>
        _host.Plan.Facilities.Any(f => f.Mode != CraftMode.Custom);

    public InfoBarSeverity ProfitBannerSeverity =>
        _host.ProfitPlan?.HasLastError == true ? InfoBarSeverity.Warning : InfoBarSeverity.Informational;

    public string ProfitBannerTitle =>
        _host.ProfitPlan?.HasLastError == true ? "利润行情刷新失败（保留上次可用数据）" : "设施利润推荐已启用";

    public string ProfitBannerMessage
    {
        get
        {
            string baseText = $"助手每 {ProfitPlanCoordinator.RefreshInterval.TotalHours:0} 小时读取一次行情；"
                + "切换利润模式时使用已有行情，推荐用于下次制造。";
            string status = _host.ProfitPlan?.LastStatus ?? "";
            return status.Length > 0 ? baseText + "\n" + status : baseText;
        }
    }

    [RelayCommand(CanExecute = nameof(CanRefreshProfit))]
    private async Task RefreshProfitAsync()
    {
        if (_host.ProfitPlan is not { } profitService) return;
        IsRefreshingProfit = true;
        RefreshProfitCommand.NotifyCanExecuteChanged();
        try
        {
            await profitService.RefreshNowAsync();
        }
        finally
        {
            IsRefreshingProfit = false;
            RefreshProfitCommand.NotifyCanExecuteChanged();
        }
    }

    private void OnFacilityModeChanged(FacilityKey key, CraftMode mode)
    {
        if (mode == CraftMode.Custom)
            RefreshFacilities([key]);
        OnPropertyChanged(nameof(IsProfitMode));
        OnPropertyChanged(nameof(ProfitBannerSeverity));
        OnPropertyChanged(nameof(ProfitBannerTitle));
        OnPropertyChanged(nameof(ProfitBannerMessage));
        _host.ProfitPlan?.OnFacilityModeChanged(key, mode);
    }

    /// <summary>利润推荐服务每次刷新(成功或失败)后调用,更新横幅与行情速览表。</summary>
    public void NotifyProfitStatusChanged()
    {
        OnPropertyChanged(nameof(ProfitBannerSeverity));
        OnPropertyChanged(nameof(ProfitBannerTitle));
        OnPropertyChanged(nameof(ProfitBannerMessage));
        RefreshDoctrineAndBoard();
    }

    /// <summary>同步流派徽章、各设施卡预估利润提示与 3h 哈夫币行情对照表（不重建 AutoSuggestBox）。</summary>
    public void RefreshDoctrineAndBoard()
    {
        var doctrine = DashboardPresentation.ResolveRatDoctrine(
            _host.Plan,
            _host.Settings.AutoLoopEnabled,
            _host.Settings.AutoSellCraftedItems,
            _host.Settings.AutoSellPriceAdjustSteps);
        DoctrineTitle = doctrine.Title;
        DoctrineSubtitle = doctrine.Subtitle;

        var snap = _host.ProfitPlan?.LatestSnapshot;
        foreach (var fm in Facilities)
            fm.UpdateProfitHint(snap);

        var rows = DashboardPresentation.BuildProfitBoardRows(snap, _host.Plan);
        try
        {
            if (!_pendingBoardResync && ProfitBoardRows.Count == rows.Count)
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    if (!ProfitBoardRows[i].Equals(rows[i]))
                        ProfitBoardRows[i] = rows[i];
                }
            }
            else
            {
                ProfitBoardRows.Clear();
                foreach (var row in rows)
                    ProfitBoardRows.Add(row);
            }
            _pendingBoardResync = false;
        }
        catch (COMException ex)
        {
            _pendingBoardResync = true;
            _host.Log.Debug(ex, "后台更新行情速览表时页面未挂载，将在打开制造计划页时补刷。");
        }

        if (snap is not null && rows.Count > 0)
        {
            ProfitBoardVisibility = Visibility.Visible;
            string caption = $"来源 {snap.SourceHost} · 上游更新 {snap.MarketUpdatedAt.ToLocalTime():MM-dd HH:mm} · 本机缓存 {snap.FetchedAt.ToLocalTime():HH:mm}";
            if (_host.ProfitPlan?.HasLastError == true)
                caption += " · 最近刷新失败（展示历史缓存）";
            ProfitBoardCaption = caption;
        }
        else
        {
            ProfitBoardVisibility = Visibility.Collapsed;
            ProfitBoardCaption = "";
        }
    }

    public bool AutoLoopEnabled
    {
        get => _host.Settings.AutoLoopEnabled;
        set
        {
            if (_host.Settings.AutoLoopEnabled == value) return;
            _host.Settings.AutoLoopEnabled = value;
            _host.SaveSettings();
            OnPropertyChanged();
            RefreshDoctrineAndBoard();
            _host.Log.Information(value ? "自动循环已开启。" : "自动循环已关闭。");
        }
    }

    public double RunBufferSeconds
    {
        get => _host.Settings.RunBufferSeconds;
        set
        {
            if (double.IsNaN(value) || (int)value == _host.Settings.RunBufferSeconds) return;
            _host.Settings.RunBufferSeconds = Math.Clamp((int)value, 0, 3600);
            _host.SaveSettings();
            OnPropertyChanged();
        }
    }

    public bool AutoReplenishMaterials
    {
        get => _host.Settings.AutoReplenishMaterials;
        set
        {
            if (_host.Settings.AutoReplenishMaterials == value) return;
            _host.Settings.AutoReplenishMaterials = value;
            _host.SaveSettings();
            OnPropertyChanged();
            _host.Log.Information(value ? "已开启自动一键补齐材料。" : "已关闭自动补齐,缺料将标记需人工。");
        }
    }

    public bool AutoSellCraftedItems
    {
        get => _host.Settings.AutoSellCraftedItems;
        set
        {
            if (_host.Settings.AutoSellCraftedItems == value) return;
            _host.Settings.AutoSellCraftedItems = value;
            _host.SaveSettings();
            OnPropertyChanged();
            RefreshDoctrineAndBoard();
            _host.Log.Information(value
                ? "已开启领取后自动上架交易行(仅上架刚领取且勾选自动上架设施的非绑定产物,降价 {Steps} 档)。"
                : "已关闭领取后自动上架交易行。",
                _host.Settings.AutoSellPriceAdjustSteps);
        }
    }

    public double AutoSellPriceAdjustSteps
    {
        get => _host.Settings.AutoSellPriceAdjustSteps;
        set
        {
            if (double.IsNaN(value)) return;
            int clamped = Math.Clamp((int)Math.Round(value), 0, 3);
            if (clamped == _host.Settings.AutoSellPriceAdjustSteps) return;
            _host.Settings.AutoSellPriceAdjustSteps = clamped;
            _host.SaveSettings();
            OnPropertyChanged();
            RefreshDoctrineAndBoard();
            _host.Log.Information("自动上架交易行降价档位已设置为 {Steps} 档。", clamped);
        }
    }
}
