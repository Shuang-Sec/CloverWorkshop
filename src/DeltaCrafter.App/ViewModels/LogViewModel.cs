using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeltaCrafter.App.Services;
using DeltaCrafter.Core.L0;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Serilog.Events;

namespace DeltaCrafter.App.ViewModels;

/// <summary>日志行。Level 交由 XAML 转换器在绑定时解析颜色,VM 不持有 Brush。</summary>
public sealed record LogRow(string TimeText, string LevelText, string Message, LogEventLevel Level, long Seq);

/// <summary>运行日志页:内存环形缓冲的过滤与关键字搜索视图。完整历史在日志文件里,这里只管快速浏览。</summary>
public sealed partial class LogViewModel : ObservableObject
{
    private const int Capacity = 2000;
    private readonly AppHost _host;
    private readonly DispatcherQueue _dq = DispatcherQueue.GetForCurrentThread();
    private readonly List<(long Seq, UiLogLine Line)> _all = [];
    private long _nextSeq;

    public ObservableCollection<LogRow> Rows { get; } = [];

    /// <summary>0=全部 1=信息+ 2=警告+ 3=错误+</summary>
    [ObservableProperty] private int levelFilterIndex = 1;

    /// <summary>关键字搜索（支持空格分隔多词 AND 过滤）。</summary>
    [ObservableProperty] private string searchQuery = "";

    [ObservableProperty] private string visibleCountText = "共 0 条";
    [ObservableProperty] private Visibility emptyStateVisibility = Visibility.Visible;
    [ObservableProperty] private string emptyStateText = "";
    [ObservableProperty] private Visibility resetFilterVisibility = Visibility.Collapsed;

    partial void OnLevelFilterIndexChanged(int value)
    {
        Rebuild();
        OnPropertyChanged(nameof(IsWarningsOnlyActive));
    }

    partial void OnSearchQueryChanged(string value)
    {
        Rebuild();
        NotifyQuickTokenStates();
    }

    public bool? IsQuickSellActive
    {
        get => DashboardPresentation.HasLogSearchToken(SearchQuery, "上架");
        set => SetQuickToken("上架", value == true);
    }

    public bool? IsQuickOcrActive
    {
        get => DashboardPresentation.HasLogSearchToken(SearchQuery, "OCR");
        set => SetQuickToken("OCR", value == true);
    }

    public bool? IsQuickProfitActive
    {
        get => DashboardPresentation.HasLogSearchToken(SearchQuery, "行情");
        set => SetQuickToken("行情", value == true);
    }

    public bool? IsQuickPlanActive
    {
        get => DashboardPresentation.HasLogSearchToken(SearchQuery, "计划");
        set => SetQuickToken("计划", value == true);
    }

    public bool? IsWarningsOnlyActive
    {
        get => LevelFilterIndex == 2;
        set
        {
            int next = value == true ? 2 : 1;
            if (LevelFilterIndex != next)
                LevelFilterIndex = next;
        }
    }

    private void SetQuickToken(string token, bool shouldInclude)
    {
        bool currently = DashboardPresentation.HasLogSearchToken(SearchQuery, token);
        if (currently != shouldInclude)
            SearchQuery = DashboardPresentation.ToggleLogSearchToken(SearchQuery, token);
    }

    private void NotifyQuickTokenStates()
    {
        OnPropertyChanged(nameof(IsQuickSellActive));
        OnPropertyChanged(nameof(IsQuickOcrActive));
        OnPropertyChanged(nameof(IsQuickProfitActive));
        OnPropertyChanged(nameof(IsQuickPlanActive));
    }

    public LogViewModel(AppHost host)
    {
        _host = host;
        foreach (var line in host.UiSink.Snapshot())
            _all.Add((++_nextSeq, line));
        host.UiSink.Emitted += line => _dq.TryEnqueue(() =>
        {
            long seq = ++_nextSeq;
            _all.Add((seq, line));
            if (_all.Count > Capacity)
            {
                long evictedSeq = _all[0].Seq;
                _all.RemoveAt(0);
                if (Rows.Count > 0 && Rows[0].Seq == evictedSeq)
                    Rows.RemoveAt(0);
            }
            if (Passes(line))
                Rows.Add(ToRow(seq, line));
            // 无论新日志是否命中当前筛选条件，总数都已变化，必须无条件刷新计数与空态。
            UpdateVisibleCount();
        });
        Rebuild();
    }

    private void Rebuild()
    {
        Rows.Clear();
        foreach (var (seq, line) in _all)
        {
            if (Passes(line))
                Rows.Add(ToRow(seq, line));
        }
        UpdateVisibleCount();
    }

    private void UpdateVisibleCount()
    {
        VisibleCountText = DashboardPresentation.FormatLogCountText(Rows.Count, _all.Count);
        bool isEmpty = Rows.Count == 0;
        EmptyStateVisibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
        bool filteredToEmpty = isEmpty && _all.Count > 0;
        ResetFilterVisibility = filteredToEmpty ? Visibility.Visible : Visibility.Collapsed;
        EmptyStateText = filteredToEmpty
            ? "当前筛选条件下没有匹配的日志记录，试试清空关键字或放宽日志等级。"
            : "四叶值班日志为空，执行制造或识别任务后动态会实时出现在这里。";
    }

    private bool Passes(UiLogLine line)
    {
        var threshold = LevelFilterIndex switch
        {
            1 => LogEventLevel.Information,
            2 => LogEventLevel.Warning,
            3 => LogEventLevel.Error,
            _ => LogEventLevel.Verbose,
        };
        if (line.Level < threshold) return false;

        return DashboardPresentation.MatchesLogSearch(
            line.Message,
            line.At.ToString("HH:mm:ss"),
            FormatLevelText(line.Level),
            SearchQuery);
    }

    private static string FormatLevelText(LogEventLevel level) => level switch
    {
        LogEventLevel.Fatal or LogEventLevel.Error => "错误",
        LogEventLevel.Warning => "警告",
        LogEventLevel.Information => "信息",
        _ => "调试",
    };

    private static LogRow ToRow(long seq, UiLogLine line) =>
        new(line.At.ToString("HH:mm:ss"), FormatLevelText(line.Level), line.Message, line.Level, seq);

    [RelayCommand]
    private void ToggleQuickToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return;
        SearchQuery = DashboardPresentation.ToggleLogSearchToken(SearchQuery, token);
    }

    [RelayCommand]
    private void FilterWarningsOnly()
    {
        LevelFilterIndex = LevelFilterIndex == 2 ? 1 : 2;
    }

    [RelayCommand]
    private void ResetFilter()
    {
        SearchQuery = "";
        LevelFilterIndex = 0;
    }

    [RelayCommand]
    private void OpenLogsFolder() =>
        Process.Start(new ProcessStartInfo { FileName = _host.Paths.LogsDir, UseShellExecute = true });

    [RelayCommand]
    private void OpenShotsFolder() =>
        Process.Start(new ProcessStartInfo { FileName = _host.Paths.ShotsDir, UseShellExecute = true });

    [RelayCommand]
    private void ClearView()
    {
        _all.Clear();
        Rows.Clear();
        UpdateVisibleCount();
        // 仅清屏;日志文件原样保留在 logs 目录。
    }
}
