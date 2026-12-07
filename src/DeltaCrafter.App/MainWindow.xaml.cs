using System.Runtime.InteropServices;
using DeltaCrafter.App.Pages;
using DeltaCrafter.App.Services;
using DeltaCrafter.App.ViewModels;
using DeltaCrafter.Core.L0;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;

namespace DeltaCrafter.App;

/// <summary>
/// 应用壳:Mica 背景 + 自定义标题栏 + 左侧导航。关闭按钮默认最小化到托盘
/// (CloseToTray 设置),真正退出只经 RequestExit(托盘菜单)。
/// </summary>
public sealed partial class MainWindow : Window
{
    private static readonly string RawVersion =
        System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(
            typeof(MainWindow).Assembly)?.InformationalVersion ?? "0.0.0";

    public ShellViewModel Shell { get; }
    public string BrandTitle { get; } = "洲鼠工坊 · DeltaRat Forge";
    public string VersionTag { get; } = $"v{RawVersion}";
    public string WindowTitle { get; } = $"洲鼠工坊 · DeltaRat Forge v{RawVersion}";
    private bool _exitRequested;

    public MainWindow()
    {
        Shell = AppHost.Current.ShellVm;
        InitializeComponent();

        Title = WindowTitle;
        // Mica 云母:Win11 生效;更旧系统框架自动回退纯色背景(仅视觉降级,已记日志)。
        SystemBackdrop = new MicaBackdrop { Kind = Microsoft.UI.Composition.SystemBackdrops.MicaKind.Base };
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
        // AppWindow.Resize 接收物理像素而非逻辑 DIP：按当前窗口实际 DPI 换算并夹紧在显示器工作区内，
        // 避免 125%/150% DPI 下窗口被缩成窄框，同时在 100% DPI 下一次完整展现 2×2 四工位卡片。
        ApplyDpiAwareInitialSize();
        AppWindow.Closing += OnClosing;

        if (Content is FrameworkElement root)
            root.ActualThemeChanged += (_, _) => TitleBarHelper.ApplyButtonColors(this);
        TitleBarHelper.ApplyButtonColors(this);

        Nav.SelectedItem = Nav.MenuItems[0];
    }

    public void RestoreFromTray()
    {
        AppWindow.Show();
        Activate();
    }

    public void RequestExit()
    {
        _exitRequested = true;
        AppHost.Current.Shutdown();
        Application.Current.Exit();
    }

    private void OnClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        if (!_exitRequested && AppHost.Current.Settings.CloseToTray && AppHost.Current.IsTrayAvailable)
        {
            e.Cancel = true;
            sender.Hide();
            return;
        }
        AppHost.Current.Shutdown();
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs e)
    {
        // 设置页走自定义底部项(内置 Settings 项已禁用,其文案会跟随系统语言变英文)。
        Type? page = ((e.SelectedItem as NavigationViewItem)?.Tag as string) switch
        {
            "overview" => typeof(OverviewPage),
            "plan" => typeof(PlanPage),
            "logs" => typeof(LogPage),
            "settings" => typeof(SettingsPage),
            _ => null,
        };
        if (page is not null && ContentFrame.CurrentSourcePageType != page)
            ContentFrame.Navigate(page);
    }

    private void ApplyDpiAwareInitialSize()
    {
        nint hwnd = WindowNative.GetWindowHandle(this);
        uint dpi = hwnd != 0 ? GetDpiForWindow(hwnd) : 96u;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary);
        var (w, h) = DashboardPresentation.ComputeInitialWindowPhysicalSize(
            targetLogicalWidth: 1180,
            targetLogicalHeight: 780,
            dpi: dpi,
            workAreaWidth: area?.WorkArea.Width ?? 0,
            workAreaHeight: area?.WorkArea.Height ?? 0);
        AppWindow.Resize(new SizeInt32(w, h));
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
