using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeltaCrafter.App.Services;
using DeltaCrafter.Core.L0;
using DeltaCrafter.Core.L1;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace DeltaCrafter.App.ViewModels;

/// <summary>
/// 设置页。所有属性即改即存;开机自启走 schtasks,失败原因原样显示在
/// AutostartError(InfoBar),开关状态回弹到真实值——不假装成功。
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly AppHost _host;
    private readonly ThemeService _theme;
    private readonly DispatcherQueue _dq = DispatcherQueue.GetForCurrentThread();
    private bool _autostartEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAutostartError))]
    private string autostartError = "";

    [ObservableProperty] private string gamePath;
    [ObservableProperty] private string windowRuleText;
    [ObservableProperty] private string shotsStorageText = "正在统计诊断截图占用…";
    [ObservableProperty] private bool isCleaningShots;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CheckingRingVisibility))]
    private bool isCheckingUpdate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpdateStatus))]
    private string updateStatus = "";

    [ObservableProperty] private InfoBarSeverity updateSeverity = InfoBarSeverity.Informational;

    [ObservableProperty] private string profitCustomMirrorUrl = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProfitMirrorValidationError))]
    private string profitMirrorValidationError = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TestingProfitRingVisibility))]
    [NotifyPropertyChangedFor(nameof(CanTestProfitSource))]
    private bool isTestingProfitSource;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProfitTestStatus))]
    private string profitTestStatus = "";

    [ObservableProperty] private InfoBarSeverity profitTestSeverity = InfoBarSeverity.Informational;

    public bool HasAutostartError => !string.IsNullOrEmpty(AutostartError);
    public bool HasUpdateStatus => !string.IsNullOrEmpty(UpdateStatus);
    public bool HasProfitMirrorValidationError => !string.IsNullOrEmpty(ProfitMirrorValidationError);
    public bool HasProfitTestStatus => !string.IsNullOrEmpty(ProfitTestStatus);
    public bool CanTestProfitSource => !IsTestingProfitSource;

    /// <summary>检查中才显示按钮内的进度环(项目惯例:VM 直出 Visibility,不引入布尔转换器)。</summary>
    public Visibility CheckingRingVisibility =>
        IsCheckingUpdate ? Visibility.Visible : Visibility.Collapsed;

    public Visibility TestingProfitRingVisibility =>
        IsTestingProfitSource ? Visibility.Visible : Visibility.Collapsed;

    public SettingsViewModel(AppHost host, ThemeService theme)
    {
        _host = host;
        _theme = theme;
        gamePath = S.GamePath;
        profitCustomMirrorUrl = S.ProfitCustomMirrorUrl ?? "";
        ValidateMirrorUrl(profitCustomMirrorUrl);
        windowRuleText = DescribeRule();
        try { _autostartEnabled = host.Autostart.IsEnabled(); }
        catch (Exception ex) { AutostartError = ex.Message; }
        _ = RefreshShotsStorageAsync();
    }

    /// <summary>后台统计诊断截图占用并在 UI 线程刷新文案，不阻塞设置页打开。</summary>
    public async Task RefreshShotsStorageAsync(string? prefix = null)
    {
        var stats = await Task.Run(() => ShotRetention.Inspect(_host.Paths.ShotsDir));
        double mb = stats.TotalBytes / (1024.0 * 1024.0);
        string summary = stats.FileCount == 0
            ? $"当前无诊断截图 · 自动保留最近 {ShotRetention.DefaultMaxAgeDays} 天 / {ShotRetention.DefaultMaxRetainedGroups} 组"
            : $"当前 {stats.FileCount} 个文件（{stats.GroupCount} 组，约 {mb:0.1} MB）· 自动保留最近 {ShotRetention.DefaultMaxAgeDays} 天 / {ShotRetention.DefaultMaxRetainedGroups} 组";
        string text = string.IsNullOrEmpty(prefix) ? summary : prefix + summary;
        _dq.TryEnqueue(() => ShotsStorageText = text);
    }

    [RelayCommand]
    private async Task PruneShotsAsync()
    {
        if (IsCleaningShots) return;
        IsCleaningShots = true;
        try
        {
            int removed = await Task.Run(() => ShotRetention.TryPruneCount(_host.Paths.ShotsDir, _host.Log));
            string prefix = removed > 0 ? $"已清理 {removed} 个过期文件 · " : "无过期截图 · ";
            await RefreshShotsStorageAsync(prefix);
        }
        finally
        {
            IsCleaningShots = false;
        }
    }

    [RelayCommand]
    private void OpenShotsFolder()
    {
        Directory.CreateDirectory(_host.Paths.ShotsDir);
        Process.Start(new ProcessStartInfo { FileName = _host.Paths.ShotsDir, UseShellExecute = true });
    }

    private AppSettings S => _host.Settings;
    private void Save() => _host.SaveSettings();

    partial void OnGamePathChanged(string value)
    {
        S.GamePath = value ?? "";
        Save();
    }

    public double LaunchTimeoutSeconds
    {
        get => S.LaunchTimeoutSeconds;
        set { if (!double.IsNaN(value)) { S.LaunchTimeoutSeconds = Math.Clamp((int)value, 30, 900); Save(); OnPropertyChanged(); } }
    }

    public double LobbyTimeoutSeconds
    {
        get => S.LobbyTimeoutSeconds;
        set { if (!double.IsNaN(value)) { S.LobbyTimeoutSeconds = Math.Clamp((int)value, 30, 900); Save(); OnPropertyChanged(); } }
    }

    public double FailureRetryMinutes
    {
        get => S.FailureRetryMinutes;
        set { if (!double.IsNaN(value)) { S.FailureRetryMinutes = Math.Clamp((int)value, 1, 720); Save(); OnPropertyChanged(); } }
    }

    public int AfterRunIndex
    {
        get => S.AfterRun switch
        {
            AfterRunAction.CloseGame => 0,
            AfterRunAction.KeepRunning => 1,
            _ => 2, // KeepAtLobby
        };
        set
        {
            S.AfterRun = value switch
            {
                0 => AfterRunAction.CloseGame,
                1 => AfterRunAction.KeepRunning,
                _ => AfterRunAction.KeepAtLobby,
            };
            Save();
            OnPropertyChanged();
        }
    }

    public bool PreventSleep
    {
        get => S.PreventSleepWhileWaiting;
        set { S.PreventSleepWhileWaiting = value; Save(); OnPropertyChanged(); }
    }

    public int ProfitSourceModeIndex
    {
        get => S.ProfitSourceMode switch
        {
            ProfitSourceMode.DfmInfoOnly => 1,
            ProfitSourceMode.OrziceOnly => 2,
            _ => 0,
        };
        set
        {
            var mode = value switch
            {
                1 => ProfitSourceMode.DfmInfoOnly,
                2 => ProfitSourceMode.OrziceOnly,
                _ => ProfitSourceMode.Auto,
            };
            if (S.ProfitSourceMode == mode) return;
            S.ProfitSourceMode = mode;
            Save();
            OnPropertyChanged();
            string label = mode switch
            {
                ProfitSourceMode.DfmInfoOnly => "仅 DFMInfo（含自定义镜像）",
                ProfitSourceMode.OrziceOnly => "仅三角洲数据帝开放平台",
                _ => "自动容灾（DFMInfo 优先）",
            };
            _host.Log.Information("利润行情数据源策略已切换为：{Mode}。", label);
        }
    }

    partial void OnProfitCustomMirrorUrlChanged(string value)
    {
        string trimmed = (value ?? "").Trim();
        ValidateMirrorUrl(trimmed);
        if (string.Equals(S.ProfitCustomMirrorUrl, trimmed, StringComparison.Ordinal)) return;
        S.ProfitCustomMirrorUrl = trimmed;
        Save();
        _host.Log.Information(trimmed.Length == 0
            ? "已清除自定义 DFMInfo 行情镜像地址。"
            : "已保存自定义 DFMInfo 行情镜像地址：{Mirror}", trimmed);
    }

    private void ValidateMirrorUrl(string? raw)
    {
        string trimmed = (raw ?? "").Trim();
        if (trimmed.Length == 0)
        {
            ProfitMirrorValidationError = "";
            return;
        }
        ProfitAdvisorBrick.TryNormalizeCustomMirrorBaseUrl(trimmed, out _, out _, out string err);
        ProfitMirrorValidationError = err;
    }

    public int OrziceFacilityLevelIndex
    {
        get => Math.Clamp(S.OrziceFacilityLevel, 1, 3) - 1;
        set
        {
            int level = Math.Clamp(value + 1, 1, 3);
            if (S.OrziceFacilityLevel == level) return;
            S.OrziceFacilityLevel = level;
            Save();
            OnPropertyChanged();
            _host.Log.Information("三角洲数据帝特勤处部门等级已设置为 {Level} 级。", level);
        }
    }

    public string GetOrziceApiToken() => S.OrziceApiToken ?? "";

    public void SetOrziceApiToken(string? token)
    {
        string sanitized = (token ?? "").Trim();
        if (string.Equals(S.OrziceApiToken, sanitized, StringComparison.Ordinal)) return;
        S.OrziceApiToken = sanitized;
        Save();
    }

    [RelayCommand]
    private void OpenOrzicePortal() =>
        Process.Start(new ProcessStartInfo
        {
            FileName = "https://orzice.com/work/",
            UseShellExecute = true,
        });

    [RelayCommand(CanExecute = nameof(CanTestProfitSource))]
    private async Task TestAndRefreshProfitAsync()
    {
        if (!string.IsNullOrWhiteSpace(ProfitCustomMirrorUrl)
            && !ProfitAdvisorBrick.TryNormalizeCustomMirrorBaseUrl(
                ProfitCustomMirrorUrl, out _, out _, out string mirrorError))
        {
            ProfitMirrorValidationError = mirrorError;
            ProfitTestSeverity = InfoBarSeverity.Error;
            ProfitTestStatus = mirrorError;
            return;
        }

        if (S.ProfitSourceMode == ProfitSourceMode.OrziceOnly && string.IsNullOrWhiteSpace(S.OrziceApiToken))
        {
            ProfitTestSeverity = InfoBarSeverity.Error;
            ProfitTestStatus = "当前策略为「仅三角洲数据帝」，请先在上方填写有效的 API Token。";
            return;
        }

        IsTestingProfitSource = true;
        TestAndRefreshProfitCommand.NotifyCanExecuteChanged();
        ProfitTestSeverity = InfoBarSeverity.Informational;
        ProfitTestStatus = "正在连接行情数据源并刷新四个工位排行…";
        try
        {
            var (succeeded, message) = await _host.ProfitPlan.RefreshNowAsync();
            ProfitTestSeverity = succeeded ? InfoBarSeverity.Success : InfoBarSeverity.Error;
            ProfitTestStatus = ProfitAdvisorBrick.SanitizeErrorMessage(message, S.OrziceApiToken);
        }
        catch (Exception ex)
        {
            ProfitTestSeverity = InfoBarSeverity.Error;
            ProfitTestStatus = ProfitAdvisorBrick.SanitizeErrorMessage(ex.Message, S.OrziceApiToken);
        }
        finally
        {
            IsTestingProfitSource = false;
            TestAndRefreshProfitCommand.NotifyCanExecuteChanged();
        }
    }

    public bool CloseToTray
    {
        get => S.CloseToTray;
        set { S.CloseToTray = value; Save(); OnPropertyChanged(); }
    }

    public int ThemeIndex
    {
        get => (int)S.Theme;
        set
        {
            if (value < 0 || !Enum.IsDefined(typeof(ThemeChoice), value)) return;
            var choice = (ThemeChoice)value;
            if (S.Theme == choice) return;
            S.Theme = choice;
            Save();
            _theme.Apply(S.Theme);
            OnPropertyChanged();
        }
    }

    /// <summary>侧边栏一键切换主题后同步下拉框选中态。</summary>
    public void NotifyThemeChanged() => OnPropertyChanged(nameof(ThemeIndex));

    /// <summary>伴宠文案风格：0=四叶萌宠（轻松可爱的伴宠提醒），1=精简直述（纯客观状态）。</summary>
    public int CopyToneIndex
    {
        get => (int)S.CopyTone;
        set
        {
            if (value < 0 || !Enum.IsDefined(typeof(CopyTone), value)) return;
            var tone = (CopyTone)value;
            if (S.CopyTone == tone) return;
            S.CopyTone = tone;
            Save();
            OnPropertyChanged();
        }
    }

    public bool AutostartEnabled
    {
        get => _autostartEnabled;
        set
        {
            if (_autostartEnabled == value) return;
            try
            {
                if (value) _host.Autostart.Enable(Environment.ProcessPath!);
                else _host.Autostart.Disable();
                _autostartEnabled = value;
                AutostartError = "";
            }
            catch (Exception ex)
            {
                AutostartError = ex.Message; // 开关回弹到真实状态
            }
            OnPropertyChanged();
        }
    }

    /// <summary>开发者模式:控制总览页「单步调试」显隐,改动即刻生效。</summary>
    public bool DeveloperMode
    {
        get => S.DeveloperMode;
        set
        {
            if (S.DeveloperMode == value) return;
            S.DeveloperMode = value;
            Save();
            OnPropertyChanged();
            _host.OverviewVm.NotifyDeveloperModeChanged();
        }
    }

    public string VersionText =>
        "v" + (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(SettingsViewModel).Assembly)?.InformationalVersion ?? "0.0.0");

    public string OcrEngineBadgeText => _host.Ocr.IsNeuralEngineActive
        ? "PP-OCRv5 ONNX 本地离线"
        : "Windows OCR 自动兜底";

    public Controls.StatusLevel OcrEngineBadgeLevel => _host.Ocr.IsNeuralEngineActive
        ? Controls.StatusLevel.Success
        : Controls.StatusLevel.Caution;

    public string OcrEngineStatusText => _host.Ocr.IsNeuralEngineActive
        ? $"文字识别引擎：{_host.Ocr.ActiveEngineName}"
        : $"文字识别引擎：{_host.Ocr.ActiveEngineName}（{_host.Ocr.NeuralInitFailureReason}）";

    [RelayCommand]
    private void OpenRepository() =>
        Process.Start(new ProcessStartInfo
        {
            FileName = "https://github.com/Shuang-Sec/CloverWorkshop",
            UseShellExecute = true,
        });

    /// <summary>显示手动更新说明。CanExecute 防并发点击。</summary>
    [RelayCommand(CanExecute = nameof(CanCheckUpdate))]
    private async Task CheckUpdateAsync()
    {
        IsCheckingUpdate = true;
        CheckUpdateCommand.NotifyCanExecuteChanged();
        UpdateSeverity = InfoBarSeverity.Informational;
        UpdateStatus = "正在检查更新…";
        try
        {
            UpdateStatus = await _host.Updater.CheckFromSettingsAsync();
        }
        catch (Exception ex)
        {
            UpdateSeverity = InfoBarSeverity.Error; // 明确失败:红色错误条,不用蓝色信息条弱化
            UpdateStatus = $"检查失败:{ex.Message}";
        }
        finally
        {
            IsCheckingUpdate = false;
            CheckUpdateCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanCheckUpdate() => !IsCheckingUpdate;

    [RelayCommand]
    private void BrowseGamePath()
    {
        nint hwnd = App.MainWindowRef is { } w ? WinRT.Interop.WindowNative.GetWindowHandle(w) : 0;
        var picked = Win32Dialogs.PickExeFile(hwnd);
        if (picked is not null) GamePath = picked; // 属性变更钩子负责落盘
    }

    [RelayCommand]
    private void OpenDataFolder() =>
        Process.Start(new ProcessStartInfo { FileName = _host.Paths.Root, UseShellExecute = true });

    /// <summary>供窗口选择对话框使用:候选窗口(剔除本进程自己)。</summary>
    public IReadOnlyList<GameWindowInfo> ListCandidateWindows()
    {
        int selfPid = Environment.ProcessId;
        return _host.WindowBrick.ListCandidates().Where(w => w.ProcessId != selfPid).ToList();
    }

    public void ApplyWindowChoice(GameWindowInfo chosen)
    {
        S.WindowMatch.ExactTitle = chosen.Title;
        S.WindowMatch.ClassName = chosen.ClassName;
        Save();
        WindowRuleText = DescribeRule();
        _host.Log.Information("窗口匹配规则已绑定:{Title} / {Class}", chosen.Title, chosen.ClassName);
    }

    [RelayCommand]
    private void ResetWindowRule()
    {
        S.WindowMatch.ExactTitle = null;
        S.WindowMatch.ClassName = null;
        Save();
        WindowRuleText = DescribeRule();
    }

    private string DescribeRule() => S.WindowMatch.ExactTitle is { Length: > 0 } t
        ? $"精确标题:{t}"
        : $"标题包含:{S.WindowMatch.TitleContains}";
}
